using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World.Jungle
{
    /// <summary>
    /// Draws every plant of the jungle instanced: one mesh per kind and distance step, one material, instances kept in 16 m cells.
    /// Near plants sway and give way to soldiers by a shear of their matrix. Nothing is allocated per frame once the buckets exist.
    /// </summary>
    public sealed class JungleFoliageRenderer : MonoBehaviour
    {
        private sealed class Cell
        {
            public Bounds bounds;
            public int kind;
            public Matrix4x4[] matrices;
        }

        private struct Kind
        {
            public float near, far, cull, sway;
            public int shadowSteps;   // distance steps that throw a shadow
            public bool leafLayer, fronds;   // fronds: their backs have their own light (JungleGreenAtlas.OwnBacks)
        }

        private const int Kinds = (int)Plant.Count, Steps = 3, Batch = 1023, Tints = 3;
        private const float CellSize = 16f, ShadowReach = 13f;

        private readonly Mesh[] _meshes = new Mesh[Kinds * Steps];
        private readonly Matrix4x4[][] _buckets = new Matrix4x4[Kinds * Steps * Tints][];
        private readonly int[] _fill = new int[Kinds * Steps * Tints];
        // where the plants of a bucket stand: the sun's maps leave out a bucket that does not reach into them
        private readonly Vector3[] _lo = new Vector3[Kinds * Steps * Tints], _hi = new Vector3[Kinds * Steps * Tints];
        private readonly float[] _reach = new float[Kinds];
        // one patch of the jungle is yellower, the next deeper: cells and kinds take turns
        private static readonly Color[] Tone = { new Color(1f, 0.93f, 0.66f), new Color(0.82f, 0.86f, 0.8f), new Color(0.6f, 0.73f, 0.62f) };
        private readonly Material[] _tinted = new Material[Tints], _fronds = new Material[Tints];
        private Light _sun;
        private static readonly int Glow = Shader.PropertyToID("_EmissiveColor");
        private readonly Kind[] _kinds = new Kind[Kinds];
        private readonly Dictionary<(int, int, int), List<Matrix4x4>> _pending = new Dictionary<(int, int, int), List<Matrix4x4>>();
        private Cell[] _cells = System.Array.Empty<Cell>();
        private readonly int[] _kindTris = new int[Kinds];
        private readonly Plane[] _planes = new Plane[6];
        private readonly Vector3[] _bodies = new Vector3[16];
        private RenderParams[] _params;
        private Material _material;
        private bool _report;
        private float _nextReport;

        /// <summary>For measuring (<see cref="LR2MapCost"/>).</summary>
        internal static bool Hide, NoShadows;

        public int Instances { get; private set; }

        public void Init(Material mat)
        {
            _material = mat;
            for (int i = 0; i < Tints; i++)
            {
                var m = new Material(mat) { name = "M_Jungle_Green" + i, enableInstancing = true, hideFlags = HideFlags.DontSave };
                m.SetColor("_BaseColor", Tone[i]);
                m.SetFloat("_AlbedoAffectEmissive", 1f);
                _tinted[i] = m;
                _fronds[i] = new Material(m) { name = m.name + " fronds", hideFlags = HideFlags.DontSave };
                JungleGreenAtlas.OwnBacks(_fronds[i]);
            }
            var shapes = new GreenMesh();
            for (int k = 0; k < Kinds; k++)
            {
                for (int s = 0; s < Steps; s++)
                {
                    shapes.Clear();
                    JungleGreenShapes.Build(shapes, (Plant)k, s);
                    _meshes[k * Steps + s] = shapes.ToMesh("J_" + (Plant)k + s);
                }
                _kinds[k] = Of((Plant)k);
                _kinds[k].fronds = (Plant)k is Plant.Palm or Plant.PalmB or Plant.TreeFern or Plant.Thicket or Plant.ThicketB;
            }
            _report = LR2RunFlags.HasFlag("-lr2JungleCheck");
            if (_report)
            {
                var s = new System.Text.StringBuilder("[LR2] JUNGLE green triangles per plant:");
                for (int k = 0; k < Kinds; k++) s.Append($" {(Plant)k} {_meshes[k * Steps].GetIndexCount(0) / 3}/{_meshes[k * Steps + 1].GetIndexCount(0) / 3}/{_meshes[k * Steps + 2].GetIndexCount(0) / 3};");
                Debug.Log(s.ToString());
            }
        }

        private static Kind Of(Plant p)
        {
            switch (p)
            {
                case Plant.Grass:
                case Plant.GrassDry: return new Kind { near = 7f, far = 18f, cull = 40f, sway = 0.07f };
                case Plant.Litter: return new Kind { near = 9f, far = 20f, cull = 26f };
                case Plant.Moss: return new Kind { near = 8f, far = 28f, cull = 45f };
                case Plant.Mushrooms: return new Kind { near = 8f, far = 16f, cull = 18f };
                case Plant.Fern:
                case Plant.FernB:
                case Plant.Heliconia: return new Kind { near = 9f, far = 23f, cull = 90f, sway = 0.035f, shadowSteps = 1 };
                case Plant.Shrub:
                case Plant.ShrubOld:
                case Plant.Ear: return new Kind { near = 8f, far = 22f, cull = 110f, sway = 0.03f, shadowSteps = 1 };
                case Plant.Reeds: return new Kind { near = 9f, far = 24f, cull = 110f, sway = 0.06f, shadowSteps = 1 };
                case Plant.Banana:
                case Plant.BananaB:
                case Plant.BananaC:
                case Plant.Fan:
                case Plant.TreeFern:
                case Plant.Sapling: return new Kind { near = 11f, far = 28f, cull = 200f, sway = 0.016f, shadowSteps = 1, leafLayer = true };
                case Plant.Bamboo: return new Kind { near = 10f, far = 25f, cull = 200f, sway = 0.011f, shadowSteps = 1, leafLayer = true };
                case Plant.Thicket:
                case Plant.ThicketB: return new Kind { near = 8f, far = 24f, cull = 230f, sway = 0.008f, shadowSteps = 1, leafLayer = true };
                case Plant.Palm:
                case Plant.PalmB:
                case Plant.Tree:
                case Plant.TreeB: return new Kind { near = 12f, far = 34f, cull = 400f, sway = 0.006f, shadowSteps = 2, leafLayer = true };
                case Plant.Crown:
                case Plant.CrownB: return new Kind { near = 15f, far = 40f, cull = 400f, sway = 0.008f, shadowSteps = 2, leafLayer = true };
                case Plant.Ivy: return new Kind { near = 5f, far = 15f, cull = 80f };
                default: return new Kind { near = 6f, far = 16f, cull = 90f, sway = 0.035f };
            }
        }

        public void Add(Plant p, Matrix4x4 at)
        {
            var key = (Mathf.FloorToInt(at.m03 / CellSize), Mathf.FloorToInt(at.m23 / CellSize), (int)p);
            if (!_pending.TryGetValue(key, out var list)) _pending[key] = list = new List<Matrix4x4>(16);
            list.Add(at);
            Instances++;
        }

        public void BuildCells()
        {
            var cells = new List<Cell>(_pending.Count);
            foreach (var kv in _pending)
            {
                var list = kv.Value;
                int kind = kv.Key.Item3;
                var mb = _meshes[kind * Steps].bounds;
                float reach = mb.extents.magnitude + mb.center.magnitude;
                var b = new Bounds((Vector3)list[0].GetColumn(3), Vector3.zero);
                float big = 1f;
                foreach (var m in list) { b.Encapsulate((Vector3)m.GetColumn(3)); big = Mathf.Max(big, m.GetColumn(1).magnitude); }
                b.Expand(reach * big * 2f);
                _reach[kind] = Mathf.Max(_reach[kind], reach * big);
                cells.Add(new Cell { bounds = b, kind = kind, matrices = list.ToArray() });
            }
            _cells = cells.ToArray();
            _pending.Clear();
        }

        private void MakeParams()
        {
            _params = new RenderParams[8 * Tints];
            for (int j = 0; j < 8 * Tints; j++)
            {
                int i = j % 4;
                _params[j] = new RenderParams(j < 4 * Tints ? _tinted[j / 4] : _fronds[j / 4 - Tints])
                {
                    layer = i >= 2 ? LR2RtPlants.LeafLayer : LR2RtPlants.GroundLayer,
                    shadowCastingMode = (i & 1) != 0 ? ShadowCastingMode.On : ShadowCastingMode.Off,
                    receiveShadows = true,
                    lightProbeUsage = LightProbeUsage.BlendProbes,
                    worldBounds = new Bounds(Vector3.zero, Vector3.one * 900f),
                };
            }
        }

        // looking against the sun the leaves let its light through: a glow tinted by each leaf's own picture
        private void ThroughLight(Camera cam)
        {
            if (_sun == null) _sun = RenderSettings.sun;
            if (_sun == null)
                foreach (var l in Light.GetLights(LightType.Directional, 0)) if (l.name == "Sun") _sun = l;
            if (_sun == null) return;
            Vector3 to = -_sun.transform.forward, look = cam.transform.forward;
            to.y = 0f; look.y = 0f;
            float facing = Mathf.Clamp01(Vector3.Dot(to.normalized, look.normalized));
            float lit = Mathf.Clamp01(_sun.intensity / 15000f);
            var glow = new Color(0.45f, 1f, 0.08f) * ((60f + 950f * facing * facing * facing) * lit);
            var through = new Color(0.45f, 1f, 0.08f) * ((170f + 620f * facing * facing) * lit);
            for (int i = 0; i < Tints; i++) { _tinted[i].SetColor(Glow, glow * 0.4f); _fronds[i].SetColor(Glow, through); }
        }

        private void Flush(int b)
        {
            int mesh = b / Tints, kind = mesh / Steps, step = mesh % Steps;
            var k = _kinds[kind];
            int p = (k.leafLayer ? 2 : 0) + (step < k.shadowSteps && !NoShadows ? 1 : 0) + 4 * (b % Tints + (k.fronds ? Tints : 0));
            var rp = _params[p];
            var box = new Bounds();
            box.SetMinMax(_lo[b], _hi[b]);
            box.Expand(_reach[kind] * 2f + 0.5f);
            rp.worldBounds = box;
            Graphics.RenderMeshInstanced(rp, _meshes[mesh], 0, _buckets[b], _fill[b]);
            _fill[b] = 0;
        }

        private void LateUpdate()
        {
            if (_cells.Length == 0 || _material == null || Hide) return;
            Camera cam = LR2Math.CachedMainCamera();
            if (cam == null) return;
            if (_params == null) MakeParams();
            ThroughLight(cam);
            GeometryUtility.CalculateFrustumPlanes(cam, _planes);
            Vector3 eye = cam.transform.position;
            // a scope brings far plants close
            float zoom = Mathf.Clamp(Mathf.Tan(cam.fieldOfView * Mathf.Deg2Rad * 0.5f) / 0.7f, 0.35f, 1f);
            float t = Time.time;
            float wind = WeatherSystem.Instance != null ? 0.35f + WeatherSystem.Wind : 0.65f;

            int bodies = 0;
            var all = Combatant.All;
            for (int i = 0; i < all.Count && bodies < _bodies.Length; i++)
                if (all[i] != null) _bodies[bodies++] = all[i].transform.position;

            long tris = 0; int drawn = 0;
            System.Array.Clear(_kindTris, 0, Kinds);
            bool report = _report && t >= _nextReport;
            for (int c = 0; c < _cells.Length; c++)
            {
                var cell = _cells[c];
                var k = _kinds[cell.kind];
                float closest = cell.bounds.SqrDistance(eye);
                if (closest > k.cull * k.cull) continue;
                // cells close by are drawn behind the back too, for their shadows
                float reach = k.shadowSteps > 1 ? 30f : ShadowReach;   // tall things throw long shadows
                if ((k.shadowSteps == 0 || closest > reach * reach) && !GeometryUtility.TestPlanesAABB(_planes, cell.bounds)) continue;

                float near = k.near * k.near, far = k.far * k.far, cull = k.cull * k.cull, z2 = zoom * zoom;
                var mats = cell.matrices;
                int tint = (cell.kind + Mathf.FloorToInt(cell.bounds.center.x / CellSize) * 2 + Mathf.FloorToInt(cell.bounds.center.z / CellSize) * 5) % Tints;
                if (tint < 0) tint += Tints;
                for (int i = 0; i < mats.Length; i++)
                {
                    float dx = mats[i].m03 - eye.x, dz = mats[i].m23 - eye.z;
                    float sq = (dx * dx + dz * dz) * z2;
                    if (sq > cull) continue;
                    int step = sq < near ? 0 : sq < far ? 1 : 2;
                    int mesh = cell.kind * Steps + step, b = mesh * Tints + tint;
                    var bucket = _buckets[b] ?? (_buckets[b] = new Matrix4x4[Batch]);
                    var m = mats[i];
                    if (step == 0 && k.sway > 0f)
                    {
                        float phase = m.m03 * 0.7f + m.m23 * 0.45f;
                        float sx = (Mathf.Sin(t * 1.35f + phase) + 0.4f * Mathf.Sin(t * 3.1f + phase * 1.9f)) * k.sway * wind;
                        float sz = Mathf.Cos(t * 1.05f + phase * 1.3f) * k.sway * wind * 0.7f;
                        if (k.sway >= 0.03f)
                            for (int s = 0; s < bodies; s++)
                            {
                                float ox = m.m03 - _bodies[s].x, oz = m.m23 - _bodies[s].z, d = ox * ox + oz * oz;
                                if (d > 1.2f || Mathf.Abs(m.m13 - _bodies[s].y) > 1.5f) continue;
                                float inv = 0.34f * (1f - d / 1.2f) / Mathf.Sqrt(d + 0.02f);
                                sx += ox * inv; sz += oz * inv;
                            }
                        // the up axis leans, so a point moves the more the higher it sits
                        float up = m.m11;
                        m.m01 += sx * up; m.m21 += sz * up;
                    }
                    var foot = new Vector3(m.m03, m.m13, m.m23);
                    if (_fill[b] == 0) { _lo[b] = foot; _hi[b] = foot; }
                    else { _lo[b] = Vector3.Min(_lo[b], foot); _hi[b] = Vector3.Max(_hi[b], foot); }
                    bucket[_fill[b]++] = m;
                    if (report) { uint n = _meshes[mesh].GetIndexCount(0) / 3; tris += n; _kindTris[cell.kind] += (int)n; drawn++; }
                    if (_fill[b] == Batch) Flush(b);
                }
            }
            for (int b = 0; b < _fill.Length; b++) if (_fill[b] > 0) Flush(b);
            if (report)
            {
                _nextReport = t + 5f;
                var most = "";
                for (int i = 0; i < Kinds; i++) if (_kindTris[i] > 25000) most += $" {(Plant)i} {_kindTris[i] / 1000}k";
                Debug.Log($"[LR2] JUNGLE green: {drawn} of {Instances} plants drawn, {tris} triangles ({most} )");
            }
        }

        private void OnDestroy()
        {
            foreach (var m in _meshes) if (m != null) Destroy(m);
            foreach (var m in _tinted) if (m != null) Destroy(m);
            foreach (var m in _fronds) if (m != null) Destroy(m);
            JungleGreenAtlas.Forget();
        }
    }
}
