using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using LR2.Core;
using LR2.FX;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World
{
    /// <summary>
    /// 12-23 (owner: "Have some realistic pile of fire. ... Like rubble of a missile blast of something. Make the map bigger to accomodate."): the
    /// place where a missile came down. Everything one sees and hears of it is made here when the map loads, from the plan
    /// <see cref="LR2BlastSiteShape"/>: the crater, the rubble in five levels (<see cref="LR2BlastSiteMesh"/>, drawn on a worker thread, one mesh per
    /// corner with own levels inside), glowing cracks, soot, flames, the black column, embers, light, sound and the small heat that burns a
    /// soldier (<see cref="LR2Burning"/>). The part of the map that carries it (walls, floor, solid boxes, nav mesh) is not made here.
    /// <para>The object stands in the middle of the crater on the floor, rotation zero, scale one; the turn is in the plan.</para>
    /// <para>Off with <c>-lr2NoBlastSite</c>; scripted runs show it only with <c>-lr2BlastSite</c>.</para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LR2BlastSite : MonoBehaviour
    {
        public int seed = 7;
        [Range(1.6f, 6f)] public float craterRadius = 2.8f;
        public float yaw;
        [Tooltip("How deep the floor may go under the site: 0.6 where the floor has a hole of the size of Reach, 0 where it stays.")]
        public float floorDrop = 0.6f;
        [Tooltip("The floor of the map, for the ground of the disc where the floor has a hole. Empty: concrete.")]
        public Material ground;

        /// <summary>Whether a match has the site at all is decided by LR2SiteGate, which switches the object on or off (scripted runs, old
        /// replays, guests). Here only the order to draw nothing counts.</summary>
        public static bool Enabled => s_enabled ??= !LR2RunFlags.HasFlag("-lr2NoBlastSite");
        private static bool? s_enabled;
        public static readonly List<LR2BlastSite> All = new List<LR2BlastSite>();
        /// <summary>For a comparison of what the site costs (LR2CompareRun "site").</summary>
        internal static bool Hidden;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { s_enabled = null; Hidden = false; SmokeElsewhere = null; All.Clear(); }

        // ================================================================ THE PLACE WHERE THE SMOKE SIMULATION CAN TAKE OVER
        /// <summary>One source of black smoke, for whoever simulates it.</summary>
        public struct SmokeSource
        {
            public Vector3 at;          // over the flames, where the smoke leaves them (world)
            public float radius;        // metres
            public float speed;         // m/s upwards when it leaves
            public float dense;         // 0 to 1
            public float candela;       // light of the fire under it, colour (1, 0.47, 0.17), at <see cref="lamp"/>
            public Vector3 lamp;
        }
        /// <summary>Set by a simulation (LR2DustSim): it answers true while it draws the smoke of this site itself, and the cards of the column
        /// are then not drawn. It reads the sources from <see cref="Smokes"/> each frame. Nobody sets it yet.</summary>
        public static Func<LR2BlastSite, bool> SmokeElsewhere;
        public void Smokes(List<SmokeSource> into)
        {
            into.Clear();
            if (_shape == null) return;
            foreach (var f in _shape.Fires)
                if (f.height > 1f)
                    into.Add(new SmokeSource { at = transform.position + f.position + Vector3.up * (f.height * 0.8f), radius = 0.45f * f.width, speed = 2.6f, dense = f.strength, candela = _show != null ? _show.Candela : 0f, lamp = transform.position + f.position + Vector3.up * (f.height * 0.4f) });
        }
        // ================================================================

        private LR2BlastSiteShape _shape;
        private Task<LR2BlastSitePack> _work;
        private LR2BlastSitePack _pack;
        private int _next;
        private readonly List<UnityEngine.Object> _made = new List<UnityEngine.Object>();
        private readonly List<GameObject> _parts = new List<GameObject>();
        private LR2FireShow _show;
        /// <summary>For the picture run.</summary>
        internal LR2FireShow Show => _show;
        private MeshRenderer _glow;
        private MaterialPropertyBlock _glowBlock;
        private readonly Vector4[] _glowRoof = new Vector4[LR2FireShow.MostFires];
        private float _glowCover;
        private bool _hidden;
        private static readonly Material[] s_mats = new Material[(int)LR2SiteMat.Count];

        public LR2BlastSiteShape Shape => _shape ??= LR2BlastSiteShape.Make(seed, craterRadius, yaw, floorDrop);
        /// <summary>All meshes are there.</summary>
        public bool Ready { get; private set; }

        private void Awake()
        {
            if (!Enabled) { enabled = false; return; }
            var shape = Shape;
            // a server without a picture draws nothing, but what burns there still hurts and bots still go round it
            if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null || !Application.isBatchMode)
            {
                _work = Task.Run(() => LR2BlastSitePack.Make(LR2BlastSiteMesh.Draw(shape)));
                LR2FireSounds.Warm();
                Fire();
                Soot();
            }
            foreach (var f in shape.Fires)
                if (f.hurts > 0f)
                {
                    // bots go round what burns high; the low flames cost them so little that a way round would be worse
                    if (f.height < 1f) continue;
                    var go = Child("Too hot");
                    go.transform.localPosition = f.position;
                    var o = go.AddComponent<NavMeshObstacle>();
                    o.shape = NavMeshObstacleShape.Capsule;
                    o.radius = 0.45f;
                    o.height = 2f;
                    o.center = Vector3.up * 0.5f;
                    o.carving = true;
                    o.carveOnlyStationary = true;
                }
        }

        // the gate can close the site again when a replay opens its log: then nothing may burn there any more
        private void OnEnable()
        {
            if (!Enabled || All.Contains(this)) return;
            All.Add(this);
            foreach (var f in Shape.Fires) if (f.hurts > 0f) LR2Burning.Add(this, transform.position + f.position, f.hurts, f.height);
        }
        private void OnDisable()
        {
            All.Remove(this);
            LR2Burning.Remove(this);
        }

        private void OnDestroy()
        {
            _show?.Drop();
            foreach (var o in _made) if (o != null) Destroy(o);
        }

        private GameObject Child(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.layer = gameObject.layer;
            return go;
        }

        private void Update()
        {
            if (!Ready) Upload();
            if (Hidden != _hidden)
            {
                _hidden = Hidden;
                foreach (var p in _parts) if (p != null) p.SetActive(!_hidden);
                _show?.Visible(!_hidden);
            }
            if (_show == null || _hidden) return;
            _show.Tick();
            // the glow in the cracks is one mesh: it takes the rain by the share of the fires that stand in the open
            if (_glow != null && Mathf.Abs(_show.Cover - _glowCover) > 0.01f)
            {
                _glowCover = _glowRoof[0].x = _show.Cover;
                _glowBlock ??= new MaterialPropertyBlock();
                _glowBlock.SetVectorArray(LR2FireShow.RoofId, _glowRoof);
                _glow.SetPropertyBlock(_glowBlock);
            }
            _show.OwnSmoke = SmokeElsewhere == null || !SmokeElsewhere(this);
        }

        // ------------------------------------------------------------------------------------------------ rubble
        private static Material Of(LR2SiteMat m)
        {
            ref Material o = ref s_mats[(int)m];
            if (o == null) o = Resources.Load<Material>("LR2/Site/M_LR2_Site_" + m);
            if (o == null) Debug.LogWarning("[LR2] Blast site: material " + m + " is missing");
            return o;
        }

        private static readonly VertexAttributeDescriptor[] s_layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm16, 4),
            new VertexAttributeDescriptor(VertexAttribute.Tangent, VertexAttributeFormat.SNorm16, 4)
        };
        private const MeshUpdateFlags Quiet = MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontResetBoneBounds;

        /// <summary>One mesh a frame, so a map that opens the site while one plays does not stall.</summary>
        private void Upload()
        {
            if (_work == null && _pack == null) return;
            if (_pack == null)
            {
                if (!_work.IsCompleted) return;
                if (_work.IsFaulted) { Debug.LogError("[LR2] Blast site: " + _work.Exception); _work = null; return; }
                _pack = _work.Result;
                _work = null;
                if (_shape.Depth > 0f) Disc();
                return;
            }
            if (_next < _pack.Cells.Count) { int n = _next++; Cell(_pack.Cells[n], n); return; }      // counted first: a cell that fails is not tried again every frame
            Glow();
            _pack = null;
            _work = null;
            Ready = true;
            _show?.ShadowAgain();      // the lamp drew its shadow map before the rubble was there
        }

        private void Cell(LR2BlastSitePack.Cell c, int number)
        {
            int levels = LR2BlastSiteMesh.Levels, subs = c.Mats.Length;
            var mesh = new Mesh { name = "LR2 rubble " + number, hideFlags = HideFlags.DontSave };
            _made.Add(mesh);
            mesh.SetVertexBufferParams(c.V.Length, s_layout);
            mesh.SetVertexBufferData(c.V, 0, 0, c.V.Length, 0, Quiet);
            mesh.SetIndexBufferParams(c.I.Length, IndexFormat.UInt32);
            mesh.SetIndexBufferData(c.I, 0, 0, c.I.Length, Quiet);
            var bounds = new Bounds((c.Min + c.Max) * 0.5f, c.Max - c.Min);
            mesh.subMeshCount = subs;
            var mats = new Material[subs];
            for (int s = 0; s < subs; s++)
            {
                mats[s] = Of(c.Mats[s]);
                int all = 0;
                for (int l = 0; l < levels; l++) all += c.Count[s * levels + l];
                mesh.SetSubMesh(s, new SubMeshDescriptor(c.Start[s * levels], all) { bounds = bounds, firstVertex = 0, vertexCount = c.V.Length }, Quiet);
            }
            mesh.lodCount = levels;
            for (int s = 0; s < subs; s++)
            {
                var ranges = new MeshLodRange[levels];
                for (int l = 0; l < levels; l++) ranges[l] = new MeshLodRange((uint)(c.Start[s * levels + l] - c.Start[s * levels]), (uint)c.Count[s * levels + l]);      // counted from the start of the part
                mesh.SetLods(ranges, s, Quiet);
            }
            // the first change is where the nearest corner of the cell is as far away as the level is made for; then at every doubling
            float across = bounds.size.magnitude, first = LR2BlastSiteMesh.From[1] + across * 0.22f;
            mesh.lodSelectionCurve = new Mesh.LodSelectionCurve(1f, 1f - Mathf.Log(first / (1247f * across), 2f));
            mesh.bounds = bounds;
            mesh.UploadMeshData(true);
            Put("Rubble " + number, mesh, mats, false);
            Shadow(c, number, bounds);
        }

        /// <summary>The shadow of a cell: a simpler mesh of its own, so the sun's shadow maps cost a fifth of the draws.</summary>
        private void Shadow(LR2BlastSitePack.Cell c, int number, Bounds bounds)
        {
            int levels = c.ShadowStart.Length;
            if (c.ShadowI.Length == 0) return;
            var mesh = new Mesh { name = "LR2 rubble shadow " + number, hideFlags = HideFlags.DontSave };
            _made.Add(mesh);
            mesh.SetVertexBufferParams(c.ShadowP.Length, new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3));
            mesh.SetVertexBufferData(c.ShadowP, 0, 0, c.ShadowP.Length, 0, Quiet);
            mesh.SetIndexBufferParams(c.ShadowI.Length, IndexFormat.UInt32);
            mesh.SetIndexBufferData(c.ShadowI, 0, 0, c.ShadowI.Length, Quiet);
            mesh.subMeshCount = 1;
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, c.ShadowI.Length) { bounds = bounds, firstVertex = 0, vertexCount = c.ShadowP.Length }, Quiet);
            mesh.lodCount = levels;
            var ranges = new MeshLodRange[levels];
            for (int l = 0; l < levels; l++) ranges[l] = new MeshLodRange((uint)c.ShadowStart[l], (uint)c.ShadowCount[l]);
            mesh.SetLods(ranges, 0, Quiet);
            float across = bounds.size.magnitude, first = LR2BlastSiteMesh.From[2] + across * 0.22f;
            mesh.lodSelectionCurve = new Mesh.LodSelectionCurve(1f, 1f - Mathf.Log(first / (1247f * across), 2f));
            mesh.bounds = bounds;
            mesh.UploadMeshData(true);
            Put("Rubble shadow " + number, mesh, new[] { Of(LR2SiteMat.Steel) }, true).shadowCastingMode = ShadowCastingMode.ShadowsOnly;
        }

        private MeshRenderer Put(string name, Mesh mesh, Material[] mats, bool shadow)
        {
            var go = Child(name);
            _parts.Add(go);
            go.SetActive(!_hidden);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = mats;
            r.shadowCastingMode = shadow ? ShadowCastingMode.On : ShadowCastingMode.Off;
            r.motionVectorGenerationMode = MotionVectorGenerationMode.Camera;
            r.lightProbeUsage = LightProbeUsage.BlendProbes;
            return r;
        }

        /// <summary>The floor of the disc, where the map has a hole.</summary>
        private void Disc()
        {
            _shape.Ground(34, 84, out var at, out var tri);
            var n = new Vector3[at.Length];
            var uv = new Vector2[at.Length];
            var t = new Vector4[at.Length];
            for (int i = 0; i < at.Length; i++)
            {
                n[i] = _shape.Normal(at[i].x, at[i].z);
                uv[i] = new Vector2(at[i].x, at[i].z);
                t[i] = new Vector4(1f, 0f, 0f, -1f);
            }
            var mesh = new Mesh { name = "LR2 crater floor", hideFlags = HideFlags.DontSave, vertices = at, normals = n, uv = uv, tangents = t, triangles = tri };
            _made.Add(mesh);
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            Put("Crater floor", mesh, new[] { ground != null ? ground : Of(LR2SiteMat.Concrete) }, false);
        }

        private void Glow()
        {
            if (_pack.GlowI.Length == 0 || !LR2FireKit.Ready()) return;
            var mesh = new Mesh { name = "LR2 embers", hideFlags = HideFlags.DontSave, indexFormat = _pack.GlowP.Length > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            _made.Add(mesh);
            mesh.vertices = _pack.GlowP;
            mesh.uv = _pack.GlowHeat;
            mesh.triangles = _pack.GlowI;
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            var r = Put("Embers", mesh, new[] { LR2FireKit.Embers }, false);
            r.receiveShadows = false;
            _glow = r;
            _glowCover = -1f;
        }

        // ------------------------------------------------------------------------------------------------ fire
        private void Fire()      // the number of a fire in _shape.Fires is its number in the show (both count in order)
        {
            if (!LR2FireKit.Ready()) return;
            _show = new LR2FireShow(transform, seed);
            int first = -1, second = -1;
            for (int i = 0; i < _shape.Fires.Count; i++)
            {
                var f = _shape.Fires[i];
                switch (f.kind)
                {
                    case LR2BlastSiteShape.FireKind.Big:
                    case LR2BlastSiteShape.FireKind.Fuel:
                        _show.Tall(f.position, f.height, f.width, f.strength, f.kind == LR2BlastSiteShape.FireKind.Fuel, f.seed & 0xffff, f.hurts > 0f);
                        if (first < 0 || f.height > _shape.Fires[first].height) { second = first; first = i; } else second = i;
                        break;
                    case LR2BlastSiteShape.FireKind.Edge: _show.Row(f.position, f.height, f.width, f.turn, f.strength, f.seed & 0xffff, f.hurts > 0f); break;
                    default: _show.Gap(f.position, f.height, f.width, f.strength, f.seed & 0xffff, f.hurts > 0f); break;
                }
                // thin grey smoke over everything that burns low; steam when it rains into the embers
                if (f.height < 1f && f.kind == LR2BlastSiteShape.FireKind.Edge)
                    _show.Smoke.Stream(f.position + Vector3.up * (f.height * 0.7f), 5, 0.20f, 3.4f, 1.0f, 0.30f, (f.seed & 1023) / 1024f, 0, 0, 0.1f, i);
                // steam when rain falls on what is hot (nothing is drawn when dry): uneven puffs, more of them over the large fires
                if (f.height >= 1f)
                {
                    _show.Smoke.Stream(f.position + Vector3.up * 0.1f, 6, 0.24f, 2.4f, 1.2f, 0.34f, (f.seed & 511) / 512f, 2, 0, 0.1f, i);
                    _show.Smoke.Stream(f.position + Vector3.up * (0.3f * f.height), 4, 0.18f, 1.7f, 0.9f, 0.34f, (f.seed & 255) / 256f, 2, 0, 0.1f, i);
                }
                else _show.Smoke.Stream(f.position + Vector3.up * 0.05f, 3, 0.13f, 1.9f, 0.7f, 0.36f, (f.seed & 127) / 128f, 2, 0, 0.1f, i);
            }
            if (first >= 0)
            {
                var f = _shape.Fires[first];
                // the black column: 18 cards, 11 seconds, about 20 m
                _show.Smoke.Stream(f.position + Vector3.up * (f.height * 0.75f), 18, 0.52f * f.width, 11f, 2.75f, 0.92f, (f.seed & 1023) / 1024f, 0, 0, -0.45f * f.height, first);
                _show.InTheDark = 0.7f;
                _show.Lamp(Clear(f, 0.72f), f.width, Candela, 20f, true, first);
                _show.Sound(f.position + Vector3.up * 0.5f, 0.85f, 2.6f, 48f);
                Shimmer(f.position + Vector3.up * (0.55f * f.height), new Vector2(1.5f * f.width + 0.5f, 1.35f * f.height), 0.22f);
            }
            if (second >= 0)
            {
                var f = _shape.Fires[second];
                _show.Smoke.Stream(f.position + Vector3.up * (f.height * 0.75f), 14, 0.50f * f.width, 7f, 2.3f, 0.80f, (f.seed & 1023) / 1024f, 0, 0, -0.45f * f.height, second);
                _show.Lamp(Clear(f, 0.5f), f.width, 0.35f * Candela, 10f, false, second);
                Shimmer(f.position + Vector3.up * (0.5f * f.height), new Vector2(1.3f * f.width + 0.4f, 1.3f * f.height), 0.2f);
            }
            // the low fires of the other two corners: a small lamp each, without a shadow map
            for (int more = 0; more < 2; more++)
            {
                int best = -1;
                for (int i = 0; i < _shape.Fires.Count; i++)
                {
                    var f = _shape.Fires[i];
                    if (f.height >= 1f || f.kind != LR2BlastSiteShape.FireKind.Edge || best >= 0 && f.height * f.width <= _shape.Fires[best].height * _shape.Fires[best].width) continue;
                    bool lit = false;
                    foreach (var at in _lit) lit |= (at - f.position).sqrMagnitude < 2.6f * 2.6f;
                    if (!lit) best = i;
                }
                if (best < 0) break;
                var low = _shape.Fires[best];
                _show.Lamp(Clear(low, 0.8f), low.height, 0.13f * Candela, 6f, false, best);
            }
            float reach = _shape.Reach;
            _show.Build(new Bounds(Vector3.up * 2.5f, new Vector3(reach * 2f + 4f, 9f, reach * 2f + 4f)), new Bounds(Vector3.up * 13f, new Vector3(56f, 30f, 56f)), 180f, true);
        }

        /// <summary>The large fire. 2600 stood here, what a real fire of this size gives; but the picture is exposed for EV 9.5 to 10
        /// in the dark and 11.5 by day, and the lamps of the maps have up to 100000 lumen in a cone for it. Beside them the fire gave nothing one could see
        /// (12-23, measured in the game: eight times the light was the first step that showed on the walls).</summary>
        private const float Candela = 125000f;
        private readonly List<Vector3> _lit = new List<Vector3>(4);

        /// <summary>A place for the lamp of a fire inside its flames from where the light gets out: of 27 places the one with the fewest pieces of rubble close
        /// round it. In the middle of the flame the slab, the wall end or the case of the missile stood right beside the lamp and took half of its light.</summary>
        private Vector3 Clear(in LR2BlastSiteShape.Fire f, float up)
        {
            _lit.Add(f.position);
            Vector3 best = f.position + Vector3.up * (up * f.height + 0.12f);
            float most = -1f;
            for (int k = 0; k < 27; k++)
            {
                float a = k * 2.39996f, r = 0.42f * f.width * Mathf.Sqrt((k % 9) / 8f), h = (up + 0.16f * (k / 9)) * f.height + 0.12f;
                Vector3 at = f.position + new Vector3(Mathf.Cos(a) * r, h, Mathf.Sin(a) * r);
                float open = 0f;
                for (int d = 0; d < 48; d++)
                {
                    // even directions, more of them level and a little down: there is what one sees
                    float y = 1f - 1.7f * (d + 0.5f) / 48f, w = Mathf.Sqrt(1f - y * y), t = d * 2.39996f;
                    open += Free(at, new Vector3(Mathf.Cos(t) * w, y, Mathf.Sin(t) * w)) / 3f * (y > 0.6f ? 0.4f : 1f);
                }
                open -= 2f * r + 1.5f * (k / 9);       // the middle of the flame unless another place is really better
                if (open > most) { most = open; best = at; }
            }
            return best;
        }

        /// <summary>How far one sees from here before a piece of rubble is in the way, at most 3 m.</summary>
        private float Free(Vector3 from, Vector3 way)
        {
            float free = 3f;
            foreach (var p in _shape.Pieces)
            {
                if ((p.position - from).sqrMagnitude > 16f || p.size.x * p.size.y * p.size.z < 0.02f) continue;
                Quaternion back = Quaternion.Inverse(p.rotation);
                Vector3 o = back * (from - p.position), d = back * way, half = p.size * 0.5f;
                float near = -1e9f, far = 1e9f;
                for (int i = 0; i < 3; i++)
                {
                    float v = Mathf.Abs(d[i]) < 1e-5f ? 1e-5f : d[i], t1 = (-half[i] - o[i]) / v, t2 = (half[i] - o[i]) / v;
                    near = Mathf.Max(near, Mathf.Min(t1, t2));
                    far = Mathf.Min(far, Mathf.Max(t1, t2));
                }
                if (far >= Mathf.Max(near, 0f)) free = Mathf.Min(free, Mathf.Max(near, 0f));
            }
            return free;
        }

        // Bends what is behind it. Pixels that are bent must carry the stencil bit "no temporal anti-aliasing", or the smoothing over time wipes the
        // waves out again: LR2/HeatShimmer sets it (_StencilBits 6), so nothing is needed here but the emitter.
        private void Shimmer(Vector3 at, Vector2 size, float strength)
        {
            var go = Child("Heat");
            go.transform.localPosition = at;
            go.AddComponent<HeatHazeEmitter>().Configure(size, strength);
            _parts.Add(go);
        }

        // ------------------------------------------------------------------------------------------------ soot
        private void Soot()
        {
            var lib = LR2FxLibrary.Instance;
            if (lib == null) return;
            Material wide = lib.blastScorch != null ? lib.blastScorch : lib.fuelScorch, spot = lib.fuelScorch != null ? lib.fuelScorch : wide;
            if (wide == null) return;
            // a star of soot round the crater, further than the dirt lies, and a black place under each larger fire
            Mark(wide, Vector3.zero, _shape.Reach * 2.35f, seed * 37 % 360, 0.75f, 2.2f);
            foreach (var f in _shape.Fires)
                if (f.kind != LR2BlastSiteShape.FireKind.Gap)
                    Mark(spot, f.position, 1.1f + 1.5f * f.width, f.seed % 360, 0.7f, 0.5f);      // not deeper: it drew a straight line across the wall behind the fire
        }

        private void Mark(Material mat, Vector3 at, float size, float turn, float strength, float deep)
        {
            // made inactive first: a projector that wakes without a material registers an empty set
            var go = new GameObject("Soot");
            go.SetActive(false);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = at + Vector3.up * (deep * 0.5f);
            go.transform.localRotation = Quaternion.LookRotation(Vector3.down, Quaternion.Euler(0f, turn, 0f) * Vector3.forward);
            var d = go.AddComponent<DecalProjector>();
            d.material = mat;
            d.pivot = new Vector3(0f, 0f, deep * 0.5f);
            d.size = new Vector3(size, size, deep);
            d.drawDistance = 90f;
            d.fadeScale = 0.85f;
            d.fadeFactor = strength;
            go.SetActive(true);
            _parts.Add(go);
        }
    }
}
