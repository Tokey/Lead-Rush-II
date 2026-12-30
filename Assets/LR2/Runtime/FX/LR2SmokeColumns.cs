using System.Collections.Generic;
using LR2.Core;
using LR2.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.FX
{
    /// <summary>
    /// B420: the far and middle smoke columns, from the simulated looping sheet of the black column (<see cref="LR2BlastSheets"/>, the one the
    /// drum's column uses too). Each is one upright card turned to the viewer, drawn by LR2/FireSheet: six-way light from the sun and the sky,
    /// two pictures mixed along the motion of the gas, torn edges. It leans with the map's wind, its top bends further, thins and tears away
    /// down the wind, and it is paler the farther it stands. A tall one goes on in a second, wider and thinner card out of its upper part, so
    /// that it reaches into the sky. A fire at its foot lights its underside orange; lightning lights all of it. For the eye only: no
    /// collider, bots see nothing of it, no number of the game is drawn. One of these for each owner; gone with it. <c>-lr2NoSmokeColumns</c>:
    /// the old puffs.
    /// </summary>
    internal sealed class LR2SmokeColumns : MonoBehaviour
    {
        public static bool Enabled => !LR2RunFlags.HasFlag("-lr2NoSmokeColumns") && LR2BlastSheets.Available;

        public sealed class Column
        {
            /// <summary>0 = gone, 1 = as made. For a column that comes and goes.</summary>
            public float Strength = 1f;
            /// <summary>Steam: white water, thinner than smoke, no fire below it.</summary>
            public bool Pale;
            internal bool grey, tall, decided, mirrored;
            internal Vector3 foot;
            internal float height, wide, alpha, fire, phase, pace, shade, shear, shown, seed01;
            internal Bounds room;
            internal int seed;
            internal Transform[] card;
            internal Renderer[] draw;
            internal Mesh[] mesh;
            internal Material[] material;
        }

        /// <summary>How far the smoke in the sheet itself goes to the side for each metre it rises.</summary>
        private const float Lean = 0.33f;
        private const int Across = 4, Up = 12, Points = Across * Up;
        private readonly List<Column> _columns = new List<Column>();
        private readonly Color _soot = new Color(0.055f, 0.05f, 0.046f), _ash = new Color(0.115f, 0.108f, 0.1f), _steam = new Color(0.36f, 0.36f, 0.365f);
        private float _black = 1f, _grey = 1f;
        private bool _dressed;
        // shared work arrays: a column's mesh takes what is in them (no garbage in a frame)
        private readonly Vector3[] _v = new Vector3[Points];
        private readonly Vector2[] _uv = new Vector2[Points];
        private readonly Color[] _c = new Color[Points];
        // the rows of a card, closer together at the foot
        private static readonly float[] Rows = { 0f, 0.035f, 0.09f, 0.17f, 0.27f, 0.38f, 0.5f, 0.62f, 0.73f, 0.83f, 0.92f, 1f };

        private static readonly int PlusId = Shader.PropertyToID("_Plus"), MinusId = Shader.PropertyToID("_Minus"), MoveId = Shader.PropertyToID("_Move"),
            DetailId = Shader.PropertyToID("_Detail"), CellAId = Shader.PropertyToID("_CellA"), CellBId = Shader.PropertyToID("_CellB"), StepId = Shader.PropertyToID("_Step"),
            RightId = Shader.PropertyToID("_AxisR"), UpId = Shader.PropertyToID("_AxisU"), FrontId = Shader.PropertyToID("_AxisF"), AlbedoId = Shader.PropertyToID("_Albedo"),
            ShapeId = Shader.PropertyToID("_Shape"), LookId = Shader.PropertyToID("_Look"), FadeId = Shader.PropertyToID("_Fade"), ExtraId = Shader.PropertyToID("_Extra");

        public static Column Add(Transform owner, Vector3 foot, float height, bool grey, float alpha, float fire, int seed)
        {
            var it = owner.GetComponentInChildren<LR2SmokeColumns>(true);
            if (it == null)
            {
                var go = new GameObject("LR2 smoke columns");
                go.transform.SetParent(owner, false);
                it = go.AddComponent<LR2SmokeColumns>();
            }
            return it.Make(foot, height, grey, alpha, fire, seed);
        }

        public void Remove(Column c)
        {
            if (!_columns.Remove(c)) return;
            Free(c);
            foreach (var t in c.card) if (t != null) Destroy(t.gameObject);
        }

        private static void Free(Column c)
        {
            foreach (var m in c.mesh) if (m != null) Destroy(m);
            foreach (var m in c.material) if (m != null) Destroy(m);
        }

        public static void Drop(Transform owner, Column c)
        {
            var it = owner != null ? owner.GetComponentInChildren<LR2SmokeColumns>(true) : null;
            if (it != null && c != null) it.Remove(c);
        }

        private static float Hash(int a, int b)
        {
            uint h = (uint)(a * 374761393 + b * 668265263);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xffffff) / 16777216f;
        }

        private Column Make(Vector3 foot, float height, bool grey, float alpha, float fire, int seed)
        {
            LR2BlastSheets.Begin();
            LR2ParticleLightSync.Ensure();
            bool tall = height >= 14f;
            int parts = tall ? 2 : 1;
            var c = new Column
            {
                foot = foot, height = height, grey = grey, alpha = alpha, fire = fire, seed = seed, tall = tall, seed01 = Hash(seed, 8),
                wide = 0.62f + 0.42f * Hash(seed, 1), phase = 64f * Hash(seed, 2), pace = 0.85f + 0.3f * Hash(seed, 3), shade = 0.8f + 0.45f * Hash(seed, 4),
                card = new Transform[parts], draw = new Renderer[parts], mesh = new Mesh[parts], material = new Material[parts],
            };
            // all it can ever cover, whichever way it turns: for the test whether anybody sees it
            c.room = new Bounds(foot + Vector3.up * (height * (c.tall ? 0.95f : 0.65f)), new Vector3(height * 2.6f, height * (c.tall ? 2.3f : 1.6f), height * 2.6f));
            var shader = LR2BlastSheets.Shader;
            for (int i = 0; i < parts; i++)
            {
                c.mesh[i] = New("smoke column");
                (c.card[i], c.draw[i]) = Card("column", foot, c.mesh[i]);
                var m = c.material[i] = new Material(shader) { name = "LR2 smoke column", hideFlags = HideFlags.DontSave };
                // behind the lamps' halos, the rain and all near smoke; the second part over the first
                m.renderQueue = (int)RenderQueue.Transparent - 3 + i;
                c.draw[i].sharedMaterial = m;
            }
            _columns.Add(c);
            if (LR2RunFlags.HasFlag("-lr2ColumnLog")) Debug.Log($"[LR2] smoke column at {foot.x:F1} {foot.y:F1} {foot.z:F1}, {height:F0} m, {(grey ? "grey" : "black")}, fire {fire:F1}");
            return c;
        }

        private static Mesh New(string name)
        {
            var mesh = new Mesh { name = "LR2 " + name, hideFlags = HideFlags.DontSave };
            mesh.MarkDynamic();
            var t = new int[(Across - 1) * (Up - 1) * 6];
            int k = 0;
            for (int y = 0; y < Up - 1; y++)
                for (int x = 0; x < Across - 1; x++)
                {
                    int a = y * Across + x, b = a + Across;
                    t[k++] = a; t[k++] = b; t[k++] = b + 1;
                    t[k++] = a; t[k++] = b + 1; t[k++] = a + 1;
                }
            mesh.vertices = new Vector3[Points];
            mesh.triangles = t;
            return mesh;
        }

        private (Transform, Renderer) Card(string name, Vector3 at, Mesh mesh)
        {
            var go = new GameObject(name) { layer = LR2Layers.Debris };
            go.transform.SetParent(transform, false);
            go.transform.position = at;
            go.transform.rotation = Quaternion.identity;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
            r.enabled = false;      // until the pictures are loaded
            return (go.transform, r);
        }

        /// <summary>The harbour's water is see-through and drawn with the other such things: it would be painted over a column that
        /// stands in front of it. It goes first now.</summary>
        private static void WaterFirst()
        {
            var water = GameObject.Find("Water");
            if (water == null || !water.TryGetComponent<Renderer>(out var r) || r.sharedMaterial == null) return;
            int first = (int)RenderQueue.Transparent - 10;
            if (r.sharedMaterial.renderQueue > first) r.sharedMaterial.renderQueue = first;
        }

        private void Dress()
        {
            WaterFirst();
            _black = LR2RunFlags.Number("-lr2ColumnBlack", 1f);
            _grey = LR2RunFlags.Number("-lr2ColumnGrey", 1f);
            _dressed = true;
        }

        private void LateUpdate()
        {
            var sheet = LR2BlastSheets.Column;
            if (_columns.Count == 0 || !sheet.Ready || LR2BlastSheets.Detail == null) return;
            if (!_dressed) Dress();
            LR2FireKit.Tick();
            float now = LR2FireKit.Now;
            var weather = WeatherSystem.Instance;
            float night = WeatherSystem.Night, flash = weather != null ? weather.LightningFlash : 0f;
            // the sun does not reach the smoke round a viewer who stands under a roof; this smoke stands in the open all the same
            float sun = 1f / Mathf.Max(0.1f, LR2ParticleLightSync.SunShare);
            // against the cloud of a storm the smoke has to stay darker than the cloud, or it is gone; but not a flat black hole in
            // it either: the light of the sky shows its folds
            float soot = _black * Mathf.Lerp(LR2.World.City.LR2City.Built ? 0.5f : 1f, 0.75f, night), ash = _grey * Mathf.Lerp(1f, 0.55f, night);
            float sky = Mathf.Lerp(1.1f, LR2RunFlags_Sky, night * (1f - Mathf.Clamp01(flash * 1.5f)));      // a flash brings its own light; both together turn black smoke pale
            var cam = WeatherSystem.s_shotCamera != null ? WeatherSystem.s_shotCamera : Camera.main;
            Vector3 eye = cam != null ? cam.transform.position : LR2ParticleLightSync.ViewPosition;
            Vector2 wind = LR2FireKit.WindNow;
            // only what is in the picture is written anew; two halves side by side have two eyes, then all of it
            bool cull = cam != null && !LR2.Game.SideBySideView.TryRightEye(out _);
            if (cull) GeometryUtility.CalculateFrustumPlanes(cam, _planes);
            foreach (var c in _columns)
            {
                c.shown = Mathf.Min(1f, c.shown + Time.deltaTime * 0.5f);
                if (cull && !GeometryUtility.TestPlanesAABB(_planes, c.room)) continue;
                Draw(c, eye, wind, now, night, flash, c.Pale ? _steam * Mathf.Lerp(1f, 1.3f, night) : c.grey ? _ash * ash : _soot * soot, sun, sky);
            }
        }

        private readonly Plane[] _planes = new Plane[6];

        private void Draw(Column c, Vector3 eye, Vector2 wind, float now, float night, float flash, Color albedo, float sun, float sky)
        {
            if (c.card[0] == null) return;
            bool on = c.Strength > 0.01f;
            foreach (var r in c.draw) r.enabled = on;
            if (!on) return;
            Vector3 to = c.foot - eye;
            to.y = 0f;
            float far = to.magnitude;
            to = far > 0.1f ? to / far : Vector3.forward;
            var right = new Vector3(to.z, 0f, -to.x);

            // which way it leans is set once, from the wind and the side of the map it stands on: it never flips while it is seen
            if (!c.decided)
            {
                c.decided = true;
                Vector3 out_ = new Vector3(c.foot.x, 0f, c.foot.z).normalized;
                Vector2 n = wind.sqrMagnitude > 1e-4f ? wind.normalized : new Vector2(0.8f, 0.6f);
                float across = n.x * out_.z - n.y * out_.x;
                c.mirrored = across < 0f;
                // the sheet itself leans 0.33 m for each metre of height; the wind takes it up or down to what it should be
                float lean = Mathf.Max(0.1f + 0.24f * Hash(c.seed, 6), Mathf.Abs(across) * Mathf.Clamp(0.2f + 0.22f * wind.magnitude, 0.25f, 0.8f)) * (0.7f + 0.65f * Hash(c.seed, 5));
                c.shear = lean - Lean;
                for (int i = 0; i < c.material.Length; i++)
                {
                    var m = c.material[i];
                    var s = LR2BlastSheets.Column;
                    m.SetTexture(PlusId, s.Plus); m.SetTexture(MinusId, s.Minus); m.SetTexture(MoveId, s.Move); m.SetTexture(DetailId, LR2BlastSheets.Detail);
                }
            }

            var sheet = LR2BlastSheets.Column;
            // large smoke rolls slower
            float height = c.height, scale = height / (sheet.Height[0] * 0.93f);
            float fps = sheet.Frames / sheet.Seconds * c.pace / Mathf.Sqrt(Mathf.Clamp(scale, 0.6f, 4f));
            float at = c.phase + now * fps;
            float width = sheet.Width[0] * scale * c.wide * 1.12f, tileHigh = sheet.Height[0] * scale;
            // haze takes the far ones: paler and thinner against the sky. One close by is thinner too, it must not rule the picture
            float haze = 1f - Mathf.Exp(-Mathf.Max(0f, far - 45f) / 260f);
            float near = Mathf.Lerp(0.45f, 1f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(5f, 30f, far)));
            float alpha = c.alpha * (c.grey ? 0.8f : 1f) * c.Strength * c.shown * near * (1f - 0.3f * haze) * (1f + 0.15f * night);
            float lit = (c.shade + 2.5f * haze * (1f - 0.7f * night)) * (1f + 4f * flash);
            float side = c.mirrored ? -1f : 1f, low = -0.035f * tileHigh;
            // it bends a little, slowly, each at its own pace
            float shear = c.shear + 0.05f * Mathf.Sin(now * (0.11f + 0.07f * Hash(c.seed, 7)) + c.phase);
            // the fire below it: orange on the underside, restless; faint by day, strong in the dark
            float beat = 0.7f + 0.6f * Mathf.PerlinNoise(now * 2.3f, c.seed % 97 * 0.37f);
            float glow = c.grey || c.Pale ? 0f : LR2RunFlags_Glow * c.fire * beat * Mathf.Lerp(0.16f, 1f, night) * (1f - 0.6f * haze);

            float frame = Mathf.Repeat(at, sheet.Frames);
            for (int part = 0; part < c.mesh.Length; part++)
            {
                // the second part comes out of the upper half of the first and goes on into the sky
                float grow = part == 0 ? 1f : 1.35f, dense = part == 0 ? 1f : height >= 22f ? 0.82f : 0.55f, run = part == 0 ? frame : Mathf.Repeat(at * 0.72f + 23f, sheet.Frames);
                bool top = part == c.mesh.Length - 1;
                Vector3 from = Vector3.up * low;
                if (part == 1)
                {
                    const float h = 0.47f;
                    // middle on middle: where the first one's smoke is at that height, the second one's smoke begins
                    float over = (Lean * h * tileHigh + shear * Mathf.Pow(h, 1.5f) * tileHigh) - Lean * 0.14f * tileHigh * grow;
                    from = right * (side * over) + Vector3.up * (low + h * tileHigh) + to * 0.5f;
                }
                Vector3 min = Vector3.zero, max = Vector3.zero;
                int v = 0;
                for (int y = 0; y < Up; y++)
                {
                    float tv = Rows[y];
                    float fade = part == 0 ? Mathf.SmoothStep(0f, 1f, tv / 0.09f) : Mathf.SmoothStep(0f, 1f, (tv - 0.01f) / 0.34f);
                    float lean = shear * Mathf.Pow(tv, 1.5f) * tileHigh * grow * (part == 0 ? 1f : 1.3f);
                    // narrow and black where it leaves the fire, wider as it takes in air
                    float wider = part == 0 ? Mathf.Lerp(0.82f, 1.22f, tv) : Mathf.Lerp(1.05f, 1.45f, tv);
                    float rise = (tv - sheet.PivotV) * tileHigh * grow;
                    float extra = 0f;
                    if (top)
                    {
                        // the head stands higher, bends over with the wind, gets torn and thins out
                        float head = Mathf.SmoothStep(0f, 1f, (tv - 0.45f) / 0.55f);
                        rise *= 1f + 0.16f * head;
                        lean += head * head * 0.42f * tileHigh * grow;
                        wider *= 1f + 0.22f * head;
                        extra = 0.34f * head;
                        fade *= 1f - 0.55f * head * head;
                    }
                    float middle = Lean * tv * tileHigh * grow;
                    for (int x = 0; x < Across; x++, v++)
                    {
                        float tu = x / (float)(Across - 1);
                        Vector3 p = from + right * (side * (middle + ((tu - sheet.PivotU) * width * grow - middle) * wider + lean)) + Vector3.up * rise;
                        _v[v] = p;
                        _uv[v] = new Vector2(tu, tv);
                        _c[v] = new Color(extra, 0f, 1f, alpha * dense * fade);
                        min = Vector3.Min(min, p); max = Vector3.Max(max, p);
                    }
                }
                var mesh = c.mesh[part];
                mesh.SetVertices(_v);
                mesh.SetUVs(0, _uv);
                mesh.SetColors(_c);
                mesh.bounds = new Bounds((min + max) * 0.5f, max - min);

                int a = (int)run, b = (a + 1) % sheet.Frames;
                var m = c.material[part];
                m.SetVector(CellAId, new Vector4((a % sheet.Columns) / (float)sheet.Columns, 1f - (a / sheet.Columns + 1f) / sheet.Rows, 1f / sheet.Columns, 1f / sheet.Rows));
                m.SetVector(CellBId, new Vector4((b % sheet.Columns) / (float)sheet.Columns, 1f - (b / sheet.Columns + 1f) / sheet.Rows, 1f / sheet.Columns, 1f / sheet.Rows));
                m.SetVector(StepId, new Vector4(run - a, sheet.Motion, 0f, 1f));
                m.SetVector(RightId, right * side);
                m.SetVector(UpId, Vector3.up);
                m.SetVector(FrontId, -to);
                m.SetVector(AlbedoId, new Vector4(albedo.r * lit, albedo.g * lit, albedo.b * lit * (1f + 0.06f * haze), 1f));
                m.SetVector(ShapeId, new Vector4(0.015f, 0.35f, 0.42f, 5f));
                m.SetVector(LookId, new Vector4(1.6f, sun, sky, 0.01f));
                m.SetVector(FadeId, new Vector4(3f, 0f, now * 0.12f, c.seed01 * 9f + part));
                m.SetVector(ExtraId, new Vector4(0f, part == 0 ? 0.1f : 0f, part == 0 ? glow : 0f, 0f));
            }
        }

        private static float? s_glow, s_sky;
        private static float LR2RunFlags_Glow => s_glow ??= LR2RunFlags.Number("-lr2ColumnGlow", 0.75f);
        private static float LR2RunFlags_Sky => s_sky ??= LR2RunFlags.Number("-lr2ColumnSky", 3f);

        private void OnDestroy()
        {
            foreach (var c in _columns) Free(c);
            _columns.Clear();
        }
    }
}
