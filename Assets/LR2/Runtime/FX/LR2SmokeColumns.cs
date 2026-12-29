using System.Collections.Generic;
using LR2.Core;
using LR2.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.FX
{
    /// <summary>
    /// B420: the far and middle smoke columns, from the simulated looping sheets (<see cref="LR2SmokeSheet"/>). Each is one upright
    /// card turned to the viewer that plays the 64 pictures, two of them crossed into each other, lit by the sun from the right side
    /// (LR2/ParticleLit: a bright and a dark side), leaning with the map's wind, paler the farther it stands. A tall one goes on in a
    /// second, wider and thinner card out of its upper part, so that it reaches into the sky. A fire at its foot lights its underside
    /// orange; lightning lights all of it. For the eye only: no collider, bots see nothing of it, no number of the game is drawn.
    /// One of these for each owner; gone with it. <c>-lr2NoSmokeColumns</c>: the old puffs.
    /// </summary>
    internal sealed class LR2SmokeColumns : MonoBehaviour
    {
        public static bool Enabled => !LR2RunFlags.HasFlag("-lr2NoSmokeColumns") && LR2SmokeSheet.Available && LR2FxLibrary.Instance != null && LR2FxLibrary.Instance.smokeLit != null;

        public sealed class Column
        {
            /// <summary>0 = gone, 1 = as made. For a column that comes and goes.</summary>
            public float Strength = 1f;
            internal bool grey, tall, decided, mirrored;
            internal Vector3 foot;
            internal float height, wide, alpha, fire, phase, pace, shade, shear, shown;
            internal Bounds room;
            internal int seed;
            internal Transform card, glow;
            internal Renderer draw, drawGlow;
            internal Mesh mesh, glowMesh;
        }

        /// <summary>How far the smoke in the sheet itself goes to the side for each metre it rises.</summary>
        private const float Lean = 0.33f;
        private const int Across = 3, Up = 10, Points = Across * Up, GlowUp = 6, GlowPoints = Across * GlowUp;
        private readonly List<Column> _columns = new List<Column>();
        private Material _black, _blackMirrored, _grey, _greyMirrored, _glow;      // grey: the same pictures, paler
        private Color _soot, _ash;
        // shared work arrays: a column's mesh takes what is in them (no garbage in a frame)
        private readonly Vector3[] _v = new Vector3[Points * 4];
        private readonly Vector2[] _uv = new Vector2[Points * 4];
        private readonly Color[] _c = new Color[Points * 4];
        private readonly Vector3[] _gv = new Vector3[GlowPoints * 2];
        private readonly Vector2[] _guv = new Vector2[GlowPoints * 2];
        private readonly Color[] _gc = new Color[GlowPoints * 2];
        // the rows of a card, closer together at the foot
        private static readonly float[] Rows = { 0f, 0.025f, 0.07f, 0.14f, 0.24f, 0.37f, 0.52f, 0.68f, 0.84f, 1f };
        private static readonly float[] GlowRows = { 0f, 0.025f, 0.09f, 0.18f, 0.32f, 0.52f };

        private static readonly int ColorId = Shader.PropertyToID("_Color"), SunId = Shader.PropertyToID("_SunScale"), SkyId = Shader.PropertyToID("_AmbientScale");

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
            if (c.mesh != null) Destroy(c.mesh);
            if (c.glowMesh != null) Destroy(c.glowMesh);
            if (c.card != null) Destroy(c.card.gameObject);
            if (c.glow != null) Destroy(c.glow.gameObject);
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
            LR2SmokeSheet.Begin();
            LR2ParticleLightSync.Ensure();
            var c = new Column
            {
                foot = foot, height = height, grey = grey, alpha = alpha, fire = fire, seed = seed, tall = height >= 14f,
                wide = 0.62f + 0.42f * Hash(seed, 1), phase = 64f * Hash(seed, 2), pace = 0.85f + 0.3f * Hash(seed, 3), shade = 0.8f + 0.45f * Hash(seed, 4),
            };
            // all it can ever cover, whichever way it turns: for the test whether anybody sees it
            c.room = new Bounds(foot + Vector3.up * (height * (c.tall ? 0.85f : 0.55f)), new Vector3(height * 2.2f, height * (c.tall ? 2f : 1.3f), height * 2.2f));
            c.mesh = New("smoke column", c.tall ? 4 : 2, Up);
            (c.card, c.draw) = Card("column", foot, c.mesh);
            if (fire > 0f && !grey)      // a grey one is a fire nearly out
            {
                c.glowMesh = New("smoke column glow", 2, GlowUp);
                (c.glow, c.drawGlow) = Card("column glow", foot, c.glowMesh);
            }
            _columns.Add(c);
            if (LR2RunFlags.HasFlag("-lr2ColumnLog")) Debug.Log($"[LR2] smoke column at {foot.x:F1} {foot.y:F1} {foot.z:F1}, {height:F0} m, {(grey ? "grey" : "black")}, fire {fire:F1}");
            return c;
        }

        /// <summary>A mesh of <paramref name="layers"/> grids, the first drawn first.</summary>
        private static Mesh New(string name, int layers, int up)
        {
            var mesh = new Mesh { name = "LR2 " + name, hideFlags = HideFlags.DontSave };
            mesh.MarkDynamic();
            int points = Across * up;
            var t = new int[layers * (Across - 1) * (up - 1) * 6];
            for (int l = 0, k = 0; l < layers; l++)
                for (int y = 0; y < up - 1; y++)
                    for (int x = 0; x < Across - 1; x++)
                    {
                        int a = l * points + y * Across + x, b = a + Across;
                        t[k++] = a; t[k++] = b; t[k++] = b + 1;
                        t[k++] = a; t[k++] = b + 1; t[k++] = a + 1;
                    }
            mesh.vertices = new Vector3[layers * points];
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

        private Material Smoke(Texture2D picture, Color albedo)
        {
            var m = new Material(LR2FxLibrary.Instance.smokeLit) { name = "LR2 smoke column", hideFlags = HideFlags.DontSave };
            m.SetTexture("_MainTex", picture);
            m.SetTextureScale("_MainTex", Vector2.one);
            m.SetTextureOffset("_MainTex", Vector2.zero);
            m.SetColor(ColorId, albedo);
            m.SetFloat("_AlphaScale", 1.6f);       // two pictures crossed into each other must not thin out half way
            m.SetFloat("_SoftFade", 3f);
            m.SetFloat("_NearFade", 0f);
            m.SetFloat("_LampScale", 0f);
            m.SetFloat("_Cull", 0f);
            m.renderQueue = (int)RenderQueue.Transparent - 3;       // behind the lamps' halos, the rain and all near smoke
            return m;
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

        private void MakeMaterials()
        {
            WaterFirst();
            float black = LR2RunFlags.Number("-lr2ColumnBlack", 0.23f), grey = LR2RunFlags.Number("-lr2ColumnGrey", 0.24f);
            var b = _soot = new Color(black, black * 0.95f, black * 0.9f, 1f);
            var g = _ash = new Color(grey, grey * 0.97f, grey * 0.94f, 1f);
            _black = Smoke(LR2SmokeSheet.Black.Body, b);
            _blackMirrored = Smoke(LR2SmokeSheet.Black.Mirrored, b);
            _grey = Smoke(LR2SmokeSheet.Black.Body, g);
            _greyMirrored = Smoke(LR2SmokeSheet.Black.Mirrored, g);
            var unlit = Shader.Find("LR2/ParticleUnlit");
            if (unlit == null || LR2SmokeSheet.Black.Below == null) return;
            _glow = new Material(unlit) { name = "LR2 smoke column glow", hideFlags = HideFlags.DontSave };
            _glow.SetTexture("_MainTex", LR2SmokeSheet.Black.Below);
            _glow.SetColor(ColorId, Color.white);
            _glow.SetFloat("_SrcBlend", (float)BlendMode.One);
            _glow.SetFloat("_DstBlend", (float)BlendMode.One);
            _glow.SetFloat("_PremultiplyAlpha", 1f);
            _glow.SetFloat("_SoftFade", 2f);
            _glow.renderQueue = (int)RenderQueue.Transparent - 3 + 1;
        }

        private void LateUpdate()
        {
            if (_columns.Count == 0 || !LR2SmokeSheet.Ready) return;
            if (_black == null) MakeMaterials();
            LR2FireKit.Tick();
            float now = LR2FireKit.Now;
            var weather = WeatherSystem.Instance;
            float night = WeatherSystem.Night, flash = weather != null ? weather.LightningFlash : 0f;
            // the sun does not reach the smoke round a viewer who stands under a roof; this smoke stands in the open all the same
            float sun = 1f / Mathf.Max(0.1f, LR2ParticleLightSync.SunShare);
            // against the cloud of a storm the smoke has to stay darker than the cloud, or it is gone; but not a flat black hole in
            // it either: the light of the sky shows its folds
            Color soot = _soot * Mathf.Lerp(1f, 0.7f, night), ash = _ash * Mathf.Lerp(1f, 0.55f, night);
            float sky = Mathf.Lerp(1f, LR2RunFlags_Sky, night * (1f - Mathf.Clamp01(flash * 1.5f)));      // a flash brings its own light; both together turn black smoke pale
            soot.a = ash.a = 1f;
            _black.SetColor(ColorId, soot); _blackMirrored.SetColor(ColorId, soot); _grey.SetColor(ColorId, ash); _greyMirrored.SetColor(ColorId, ash);
            _black.SetFloat(SunId, sun); _blackMirrored.SetFloat(SunId, sun); _grey.SetFloat(SunId, sun); _greyMirrored.SetFloat(SunId, sun);
            _black.SetFloat(SkyId, sky); _blackMirrored.SetFloat(SkyId, sky); _grey.SetFloat(SkyId, sky); _greyMirrored.SetFloat(SkyId, sky);
            var cam = Camera.main;
            Vector3 eye = cam != null ? cam.transform.position : LR2ParticleLightSync.ViewPosition;
            Vector2 wind = LR2FireKit.WindNow;
            // only what is in the picture is written anew; two halves side by side have two eyes, then all of it
            bool cull = cam != null && !LR2.Game.SideBySideView.TryRightEye(out _);
            if (cull) GeometryUtility.CalculateFrustumPlanes(cam, _planes);
            foreach (var c in _columns)
            {
                c.shown = Mathf.Min(1f, c.shown + Time.deltaTime * 0.5f);
                if (cull && !GeometryUtility.TestPlanesAABB(_planes, c.room)) continue;
                Draw(c, eye, wind, now, night, flash);
            }
        }

        private readonly Plane[] _planes = new Plane[6];

        private void Draw(Column c, Vector3 eye, Vector2 wind, float now, float night, float flash)
        {
            if (c.card == null) return;
            bool on = c.Strength > 0.01f;
            c.draw.enabled = on;
            if (c.drawGlow != null) c.drawGlow.enabled = on && _glow != null;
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
                c.draw.sharedMaterial = c.grey ? (c.mirrored ? _greyMirrored : _grey) : (c.mirrored ? _blackMirrored : _black);
                if (c.drawGlow != null) c.drawGlow.sharedMaterial = _glow;
            }

            var sheet = LR2SmokeSheet.Black;
            // large smoke rolls slower
            float height = c.height, scale = height / (sheet.Height[0] * 0.93f);
            float fps = sheet.Frames / sheet.Seconds * c.pace / Mathf.Sqrt(Mathf.Clamp(scale, 0.6f, 4f));
            float at = c.phase + now * fps;
            float width = sheet.Width[0] * scale * c.wide, tileHigh = sheet.Height[0] * scale;
            // haze takes the far ones: paler and thinner against the sky. One close by is thinner too, it must not rule the picture
            float haze = 1f - Mathf.Exp(-Mathf.Max(0f, far - 45f) / 260f);
            float near = Mathf.Lerp(0.45f, 1f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(5f, 30f, far)));
            float alpha = c.alpha * (c.grey ? 0.8f : 1f) * c.Strength * c.shown * near * (1f - 0.3f * haze) * (1f + 0.15f * night);
            float lit = (c.shade + 3f * haze * (1f - 0.7f * night)) * (1f + 4f * flash);
            float side = c.mirrored ? -1f : 1f, low = -0.035f * tileHigh;
            // it bends a little, slowly, each at its own pace
            float shear = c.shear + 0.05f * Mathf.Sin(now * (0.11f + 0.07f * Hash(c.seed, 7)) + c.phase);

            Vector3 min = Vector3.zero, max = Vector3.zero;
            int layers = c.tall ? 4 : 2, v = 0;
            float frame = Mathf.Repeat(at, sheet.Frames);
            for (int part = 0; part < layers / 2; part++)
            {
                // the second part comes out of the upper half of the first and goes on into the sky
                float grow = part == 0 ? 1f : 1.35f, dense = part == 0 ? 1f : height >= 22f ? 0.78f : 0.5f, run = part == 0 ? frame : Mathf.Repeat(at * 0.72f + 23f, sheet.Frames);
                Vector3 from = Vector3.up * low;
                if (part == 1)
                {
                    const float h = 0.47f;
                    // middle on middle: where the first one's smoke is at that height, the second one's smoke begins
                    float over = (Lean * h * tileHigh + shear * Mathf.Pow(h, 1.5f) * tileHigh) - Lean * 0.14f * tileHigh * grow;
                    from = right * (side * over) + Vector3.up * (low + h * tileHigh) + to * 0.5f;
                }
                int a = (int)run;
                float f = run - a;
                for (int k = 0; k < 2; k++)
                {
                    int i = (a + k) % sheet.Frames, col = i % sheet.Columns, row = i / sheet.Columns;
                    float weight = k == 0 ? 1f - f : f;
                    weight += 0.5f * f * (1f - f);
                    for (int y = 0; y < Up; y++)
                    {
                        float tv = Rows[y];
                        float fade = part == 0 ? Mathf.SmoothStep(0f, 1f, tv / 0.09f) : Mathf.SmoothStep(0f, 1f, (tv - 0.01f) / 0.34f);
                        float lean = shear * Mathf.Pow(tv, 1.5f) * tileHigh * grow * (part == 0 ? 1f : 1.3f);
                        // narrow and black where it leaves the fire, wider and greyer as it takes in air
                        float wider = part == 0 ? Mathf.Lerp(0.82f, 1.22f, tv) : Mathf.Lerp(1.05f, 1.45f, tv);
                        float up = lit * (part == 0 ? 0.8f + 0.45f * tv * tv : 1.15f + 0.35f * tv);
                        var colour = new Color(up, up, up * (1f + 0.04f * haze), alpha * dense * weight * fade);
                        float middle = Lean * tv * tileHigh * grow;
                        for (int x = 0; x < Across; x++, v++)
                        {
                            float tu = x / (float)(Across - 1);
                            Vector3 p = from + right * (side * (middle + ((tu - sheet.PivotU) * width * grow - middle) * wider + lean)) + Vector3.up * ((tv - sheet.PivotV) * tileHigh * grow);
                            _v[v] = p;
                            _uv[v] = new Vector2((col + Mathf.Clamp(tu, 0.004f, 0.996f)) / sheet.Columns, 1f - (row + 1 - Mathf.Clamp(tv, 0.004f, 0.996f)) / sheet.Rows);
                            _c[v] = colour;
                            min = Vector3.Min(min, p); max = Vector3.Max(max, p);
                        }
                    }
                }
            }
            c.mesh.SetVertices(_v, 0, v);
            c.mesh.SetUVs(0, _uv, 0, v);
            c.mesh.SetColors(_c, 0, v);
            var box = new Bounds((min + max) * 0.5f, max - min);
            c.mesh.bounds = box;

            if (c.glowMesh == null || _glow == null) return;
            // the fire below it: orange on the underside, restless; faint by day, strong in the dark
            float beat = 0.7f + 0.6f * Mathf.PerlinNoise(now * 2.3f, c.seed % 97 * 0.37f);
            float power = LR2RunFlags_Glow * c.fire * beat * Mathf.Lerp(0.16f, 1f, night) * c.Strength * c.shown * near * (1f - 0.6f * haze);
            var warm = new Color(1f * power, 0.30f * power, 0.055f * power);
            int b = (int)frame;
            float g = frame - b;
            int w = 0;
            for (int k = 0; k < 2; k++)
            {
                int i = (b + k) % sheet.Frames, col = i % sheet.Columns, row = i / sheet.Columns;
                float weight = k == 0 ? 1f - g : g;
                for (int y = 0; y < GlowUp; y++)
                {
                    float tv = GlowRows[y];
                    float fall = Mathf.SmoothStep(0f, 1f, tv / 0.05f) * Mathf.Exp(-tv / 0.17f) * (y == GlowUp - 1 ? 0f : 1f);
                    float lean = shear * Mathf.Pow(tv, 1.5f) * tileHigh, middle = Lean * tv * tileHigh, wider = Mathf.Lerp(0.82f, 1.22f, tv);
                    for (int x = 0; x < Across; x++, w++)
                    {
                        float tu = x / (float)(Across - 1);
                        _gv[w] = Vector3.up * low + right * (side * (middle + ((tu - sheet.PivotU) * width - middle) * wider + lean)) + Vector3.up * ((tv - sheet.PivotV) * tileHigh);
                        _guv[w] = new Vector2((col + Mathf.Clamp(tu, 0.004f, 0.996f)) / sheet.Columns, 1f - (row + 1 - Mathf.Clamp(tv, 0.004f, 0.996f)) / sheet.Rows);
                        _gc[w] = new Color(warm.r * weight, warm.g * weight, warm.b * weight, fall * c.alpha);
                    }
                }
            }
            c.glowMesh.SetVertices(_gv, 0, w);
            c.glowMesh.SetUVs(0, _guv, 0, w);
            c.glowMesh.SetColors(_gc, 0, w);
            c.glowMesh.bounds = box;
        }

        private static float? s_glow, s_sky;
        private static float LR2RunFlags_Glow => s_glow ??= LR2RunFlags.Number("-lr2ColumnGlow", 0.6f);
        private static float LR2RunFlags_Sky => s_sky ??= LR2RunFlags.Number("-lr2ColumnSky", 3.5f);

        private void OnDestroy()
        {
            foreach (var c in _columns)
            {
                if (c.mesh != null) Destroy(c.mesh);
                if (c.glowMesh != null) Destroy(c.glowMesh);
            }
            _columns.Clear();
            foreach (var m in new[] { _black, _blackMirrored, _grey, _greyMirrored, _glow }) if (m != null) Destroy(m);
        }
    }
}
