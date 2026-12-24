using System.Collections.Generic;
using LR2.AI;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    /// <summary>
    /// B329 stage 4, the large roofs: a roof of a building is cut into panels of about 2.4 m, and a panel comes down when what stood
    /// under it is gone: the nearest standing place of a wall or a column is then clearly farther off than when the map was whole, or no
    /// row of standing panels links it to one that still rests on something. It sags, lets go, and breaks where it lands like a piece of
    /// wall. What stood on it (parapets) falls by the walls' own rule.
    ///
    /// The whole state of a roof is one mask of the panels gone (<see cref="Set"/>), used alike by live play, a network client, whoever
    /// joins and the replay. Decided where the walls are decided; off with <c>-lr2NoRoofFall</c>; automated runs only with
    /// <c>-lr2Collapse</c>. Nothing changes in the scene until the first panel goes.
    /// </summary>
    internal sealed partial class LR2RoofPanels : MonoBehaviour
    {
        private const float PanelSize = 2.4f, LookEvery = 0.25f, SagTime = 1.2f, SagTilt = 7f, ReleaseGap = 0.07f;
        private const float ProbeDepth = 0.08f, AlongStep = 0.3f, Past = 0.25f;

        private sealed class Roof
        {
            public BoxCollider box;
            public MeshRenderer drawn;
            public SurfaceType surface;
            public Vector3 origin, size;          // middle of the box in the world; its sides in metres
            public Quaternion turn;
            public int nx, nz, count;
            public float dx, dz, under, top, reach;
            public Cut cut;
            public readonly List<(Collider part, bool wall, Vector3 at)> on = new List<(Collider, bool, Vector3)>();
            public bool[] stood;                   // which of them stood at the last look
            public float[] was;                    // per panel: how far the nearest of them was with the map whole
            public ulong all, never, gone, released;
            public Hidden whole;                   // the map's own box, hidden from the first fall on
            public GameObject rest;
            /// <summary>The walls on it, with their bounds as built: a parapet that was hit has its box off, and that has no bounds.</summary>
            public readonly List<(BoxCollider box, Bounds at)> parapets = new List<(BoxCollider, Bounds)>();
            public bool parapetsDue;
            public Combatant by;
            public Hidden corner, hanging;         // the corner stones of the parapets; the Warehouse's loose sheet
        }

        private sealed class Slab
        {
            public Roof roof;
            public int panel;
            public GameObject go;
            public BoxCollider box;
            public Vector3 place, pivot, axis, side;
            public Quaternion turn;
            public float born;
            public Combatant by;
        }

        /// <summary>Something of the scene that goes and comes back with a rewind: only what was on is switched on again.</summary>
        private sealed class Hidden
        {
            public Transform of;
            public Bounds bounds;
            private List<Renderer> _drawn;
            private List<Collider> _solid;

            public void Set(bool hide)
            {
                if (of == null || hide == (_drawn != null)) return;
                if (hide)
                {
                    _drawn = new List<Renderer>();
                    _solid = new List<Collider>();
                    foreach (var r in of.GetComponentsInChildren<Renderer>()) if (r.enabled) { r.enabled = false; _drawn.Add(r); }
                    foreach (var c in of.GetComponentsInChildren<Collider>()) if (c.enabled) { c.enabled = false; _solid.Add(c); }
                    return;
                }
                foreach (var r in _drawn) if (r != null) r.enabled = true;
                foreach (var c in _solid) if (c != null) c.enabled = true;
                _drawn = null;
                _solid = null;
            }
        }

        private static LR2RoofPanels s_here;
        private static Scene s_scene;
        private static float s_nextCrumble;

        private readonly List<Roof> _roofs = new List<Roof>();
        private readonly List<BoxCollider> _boxes = new List<BoxCollider>();
        private readonly List<Slab> _sagging = new List<Slab>();
        private readonly List<Hidden> _bits = new List<Hidden>();
        private readonly Queue<(BoxCollider wall, Combatant by)> _feet = new Queue<(BoxCollider, Combatant)>();
        private int _seen;
        private float _next, _released;

        internal static IReadOnlyList<BoxCollider> Boxes => s_here != null ? s_here._boxes : (IReadOnlyList<BoxCollider>)System.Array.Empty<BoxCollider>();
        /// <summary>How long the last <see cref="Set"/> that changed something took.</summary>
        internal static float SetMs { get; private set; }

        internal static bool AnyGone
        {
            get
            {
                if (s_here != null) foreach (var r in s_here._roofs) if (r.released != 0) return true;
                return false;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Hook()
        {
            s_here = null;
            s_scene = default;
            SceneManager.sceneLoaded -= OnLoaded;
            SceneManager.sceneLoaded += OnLoaded;
        }

        // whoever decides records the supports while the map is whole; a client and a replay ask through Ensure themselves
        private static void OnLoaded(Scene scene, LoadSceneMode mode)
        {
            if (WallBreach.Enabled && Wanted && !NetWorld.Shows) Ensure(scene);
        }

        private static bool Wanted => !LR2RunFlags.HasFlag("-lr2NoRoofFall")
                                      && (NetWorld.Decides || !LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2Collapse") || LR2RunFlags.ServesPeople);

        private static bool Deciding => !NetWorld.Shows && CellWall.CollapseOn && Wanted;

        // ------------------------------------------------------------------------------------------------ which roofs, and what carries them

        /// <summary>Finds the large roofs of a map, once; only records, nothing of the map is changed.</summary>
        internal static void Ensure(Scene scene)
        {
            if (scene == s_scene) return;
            s_scene = scene;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var roots = scene.GetRootGameObjects();
            var taken = new List<Vector3>();
            foreach (var root in roots)
            {
                foreach (var p in root.GetComponentsInChildren<CoverPoint>(true)) taken.Add(p.transform.position);
                foreach (var p in root.GetComponentsInChildren<TacticalPoint>(true)) taken.Add(p.transform.position);
            }
            var found = new List<(string path, BoxCollider box)>();
            foreach (var root in roots)
                foreach (var box in root.GetComponentsInChildren<BoxCollider>())
                    if (LargeRoof(box, taken)) found.Add((WallBreach.PathOf(box.transform, true), box));
            s_here = null;
            if (found.Count == 0) return;
            found.Sort((a, b) => string.CompareOrdinal(a.path, b.path));      // the same order on every PC
            var go = new GameObject("[LR2 Roof panels]");
            SceneManager.MoveGameObjectToScene(go, scene);
            s_here = go.AddComponent<LR2RoofPanels>();
            s_here.Setup(found, roots, clock);
        }

        private static bool LargeRoof(BoxCollider box, List<Vector3> taken)
        {
            if (box.name != "Roof" && box.name != "RoofWest" && box.name != "RoofEast") return false;
            var t = box.transform;
            if (box.isTrigger || !box.enabled || t.up.y <= 0.97f || !box.TryGetComponent(out MeshRenderer _)) return false;
            Vector3 size = Sides(box);
            if (size.y >= 0.5f || size.x * size.z <= 8f) return false;
            bool structures = false;
            for (var p = t.parent; p != null; p = p.parent)
            {
                // a scripted fall of the map breaks these two
                if (p.name == "NorthPumpHall" || p.name == "TransitDepot_NW") return false;
                structures |= p.name == "Structures" && p.parent != null && p.parent.name == "Environment";
            }
            if (!structures) return false;
            // soldiers are meant to stand on a roof with places on it, and the floor they walk on is never made anew
            Vector3 mid = t.TransformPoint(box.center);
            var inverse = Quaternion.Inverse(t.rotation);
            foreach (var at in taken)
            {
                Vector3 l = inverse * (at - mid);
                if (Mathf.Abs(l.x) <= size.x * 0.5f && Mathf.Abs(l.z) <= size.z * 0.5f && l.y > size.y * 0.5f - 0.1f && l.y < size.y * 0.5f + 2f) return false;
            }
            return true;
        }

        private static Vector3 Sides(BoxCollider box)
        {
            Vector3 s = Vector3.Scale(box.size, box.transform.lossyScale);
            return new Vector3(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
        }

        private void Setup(List<(string path, BoxCollider box)> found, GameObject[] roots, System.Diagnostics.Stopwatch clock)
        {
            Physics.SyncTransforms();
            var scene = gameObject.scene;
            var own = new HashSet<Collider>();
            foreach (var f in found) own.Add(f.box);
            int panels = 0, points = 0;
            foreach (var (path, box) in found)
            {
                Vector3 size = Sides(box);
                var r = new Roof { box = box, drawn = box.GetComponent<MeshRenderer>(), surface = SurfaceDetector.Detect(box), origin = box.transform.TransformPoint(box.center), turn = box.transform.rotation, size = size };
                r.under = r.origin.y - size.y * 0.5f;
                r.top = r.origin.y + size.y * 0.5f;
                r.reach = r.surface == SurfaceType.Metal ? 1.2f : 1f;
                float panel = PanelSize;
                do
                {
                    r.nx = Mathf.Max(1, Mathf.RoundToInt(size.x / panel));
                    r.nz = Mathf.Max(1, Mathf.RoundToInt(size.z / panel));
                    panel *= 1.1f;
                } while (r.nx * r.nz > 64);
                r.count = r.nx * r.nz;
                r.dx = size.x / r.nx;
                r.dz = size.z / r.nz;
                r.all = r.count == 64 ? ulong.MaxValue : (1UL << r.count) - 1UL;
                r.cut = CutOf(r, WallBreach.StableHash(path));
                r.whole = new Hidden { of = box.transform };
                Supports(r, scene, own);
                Parapets(r);
                r.stood = new bool[r.on.Count];
                Look(r);
                r.was = new float[r.count];
                for (int k = 0; k < r.count; k++) r.was[k] = Nearest(r, k);
                // what would fall of the whole map stands as built
                r.never = Falls(r, 0UL);
                for (int k = 0; k < r.count; k++) if (float.IsPositiveInfinity(r.was[k])) r.never |= 1UL << k;
                var house = box.transform.parent;
                r.corner = Beside(house, "RS_ParapetCorner");
                r.hanging = Beside(house, "RoofPanelCollapsed");
                _roofs.Add(r);
                _boxes.Add(box);
                panels += r.count;
                points += r.on.Count;
            }
            // the debris that the build cut out of the map's merged heaps, over these roofs (LR2SplitRoofBits)
            foreach (var root in roots)
                foreach (var t in root.GetComponentsInChildren<Transform>())
                    if (t.name.StartsWith("RS_RoofBits", System.StringComparison.Ordinal) && BoundsOf(t, out var b)) _bits.Add(new Hidden { of = t, bounds = b });
            _seen = CellWall.GoneAnywhere;
            Debug.Log(System.FormattableString.Invariant($"[LR2] B329 large roofs: {_roofs.Count} can come down, {panels} panels, {points} support points, {clock.Elapsed.TotalMilliseconds:0.0} ms"));
        }

        private static bool BoundsOf(Transform t, out Bounds bounds)
        {
            bounds = default;
            bool any = false;
            foreach (var r in t.GetComponentsInChildren<Renderer>())
            {
                if (any) bounds.Encapsulate(r.bounds);
                else bounds = r.bounds;
                any = true;
            }
            return any;
        }

        private static Hidden Beside(Transform house, string name)
        {
            var t = house != null ? house.Find(name) : null;
            return t != null && BoundsOf(t, out var b) ? new Hidden { of = t, bounds = b } : null;
        }

        /// <summary>The places just under a roof that hold it: every 30 cm along a wall, the middle of a column or a short pier.</summary>
        private static void Supports(Roof r, Scene scene, HashSet<Collider> roofs)
        {
            float probe = r.under - ProbeDepth;
            var half = new Vector3(r.size.x * 0.5f + 0.05f, 0.02f, r.size.z * 0.5f + 0.05f);
            foreach (var c in Physics.OverlapBox(new Vector3(r.origin.x, probe, r.origin.z), half, r.turn, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
            {
                if (roofs.Contains(c) || c.GetComponentInParent<LR2Lamp>() != null) continue;
                if (!(c is BoxCollider box) || !CellWall.IsWallShape(box.transform, box, out bool lenZ))
                {
                    r.on.Add((c, false, new Vector3(c.bounds.center.x, probe, c.bounds.center.z)));
                    continue;
                }
                var t = box.transform;
                Vector3 s = t.lossyScale;
                int n = Mathf.Max(2, Mathf.RoundToInt((lenZ ? s.z : s.x) / AlongStep));
                float[] tops = WallBreach.TopsFor(scene, t);
                for (int i = 0; i < n; i++)
                {
                    float a = (i + 0.5f) / n - 0.5f;
                    Vector3 at = t.TransformPoint(lenZ ? new Vector3(0f, 0f, a) : new Vector3(a, 0f, 0f));
                    at.y = probe;
                    // under a broken top the probe goes below the outline, or the first hole anywhere would take this place away
                    if (tops != null && tops.Length > 1)
                    {
                        float f = (a + 0.5f) * (tops.Length - 1);
                        int k = Mathf.Clamp(Mathf.FloorToInt(f), 0, tops.Length - 2);
                        at.y = Mathf.Min(probe, t.position.y + Mathf.Lerp(tops[k], tops[k + 1], f - k) * s.y - 0.06f);
                        if (at.y < r.under - 0.6f) continue;
                    }
                    Vector3 l = Quaternion.Inverse(r.turn) * (at - r.origin);
                    if (Mathf.Abs(l.x) <= r.size.x * 0.5f + 0.25f && Mathf.Abs(l.z) <= r.size.z * 0.5f + 0.25f) r.on.Add((c, true, at));
                }
            }
        }

        /// <summary>The walls that stand on a roof.</summary>
        private static void Parapets(Roof r)
        {
            var half = new Vector3(r.size.x * 0.5f, 0.03f, r.size.z * 0.5f);
            foreach (var c in Physics.OverlapBox(new Vector3(r.origin.x, r.top + 0.05f, r.origin.z), half, r.turn, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                if (c is BoxCollider box && box != r.box && CellWall.IsWallShape(box.transform, box, out _) && !CellWall.IsOuterWall(box.transform)
                    && box.bounds.min.y > r.under - 0.1f && box.GetComponent<MeshRenderer>() != null) r.parapets.Add((box, box.bounds));
        }

        // ------------------------------------------------------------------------------------------------ the rule

        private static bool Stands(in (Collider part, bool wall, Vector3 at) s)
        {
            if (s.part == null) return false;
            if (s.wall && s.part.TryGetComponent(out CellWall w)) return w.gameObject.activeInHierarchy && w.Carries(s.at);
            return s.part.enabled && s.part.gameObject.activeInHierarchy;
        }

        /// <summary>Which supports stand now; true when that changed.</summary>
        private static bool Look(Roof r)
        {
            bool changed = false;
            for (int i = 0; i < r.on.Count; i++)
            {
                bool stands = Stands(r.on[i]);
                changed |= stands != r.stood[i];
                r.stood[i] = stands;
            }
            return changed;
        }

        private static Vector3 Middle(Roof r, int panel) =>
            r.origin + r.turn * new Vector3((panel % r.nx + 0.5f) * r.dx - r.size.x * 0.5f, 0f, (panel / r.nx + 0.5f) * r.dz - r.size.z * 0.5f);

        /// <summary>How far a flat rectangle of the roof's own x and z reaches along the world's x and z.</summary>
        private static Vector3 Spread(Roof r, float x, float z)
        {
            Vector3 a = r.turn * new Vector3(x, 0f, 0f), b = r.turn * new Vector3(0f, 0f, z);
            return new Vector3(Mathf.Abs(a.x) + Mathf.Abs(b.x), 0f, Mathf.Abs(a.z) + Mathf.Abs(b.z));
        }

        private static float Nearest(Roof r, int panel)
        {
            Vector3 mid = Middle(r, panel);
            float best = float.PositiveInfinity;
            for (int i = 0; i < r.on.Count; i++)
            {
                if (!r.stood[i]) continue;
                float x = r.on[i].at.x - mid.x, z = r.on[i].at.z - mid.z, d = x * x + z * z;
                if (d < best) best = d;
            }
            return Mathf.Sqrt(best);
        }

        /// <summary>The panels that nothing holds any more, beside those in <paramref name="gone"/>.</summary>
        private static ulong Falls(Roof r, ulong gone)
        {
            ulong fall = 0UL;
            for (int k = 0; k < r.count; k++)
                if ((gone >> k & 1UL) == 0 && Nearest(r, k) > r.was[k] + r.reach) fall |= 1UL << k;
            ulong left = r.all & ~gone & ~fall, rests = 0UL;
            for (int i = 0; i < r.on.Count; i++)
            {
                if (!r.stood[i]) continue;
                Vector3 l = Quaternion.Inverse(r.turn) * (r.on[i].at - r.origin);
                float x = l.x + r.size.x * 0.5f, z = l.z + r.size.z * 0.5f;
                for (int pz = -1; pz <= 1; pz += 2)
                    for (int px = -1; px <= 1; px += 2)
                        rests |= 1UL << Mathf.Clamp(Mathf.FloorToInt((z + pz * 0.25f) / r.dz), 0, r.nz - 1) * r.nx + Mathf.Clamp(Mathf.FloorToInt((x + px * 0.25f) / r.dx), 0, r.nx - 1);
            }
            ulong held = left & rests;
            for (bool grew = true; grew;)
            {
                grew = false;
                for (int k = 0; k < r.count; k++)
                {
                    if ((left >> k & 1UL) == 0 || (held >> k & 1UL) != 0) continue;
                    int i = k % r.nx;
                    if (i > 0 && (held >> (k - 1) & 1UL) != 0 || i < r.nx - 1 && (held >> (k + 1) & 1UL) != 0
                        || k >= r.nx && (held >> (k - r.nx) & 1UL) != 0 || k + r.nx < r.count && (held >> (k + r.nx) & 1UL) != 0)
                    {
                        held |= 1UL << k;
                        grew = true;
                    }
                }
            }
            return (fall | left & ~held) & ~r.never;
        }

        private void Update()
        {
            if (_sagging.Count > 0) Sag();
            else if (_feet.Count > 0) LoseFeet();
            if (Time.time < _next) return;
            _next = Time.time + LookEvery;
            bool walls = _seen != CellWall.GoneAnywhere, feet = false;
            foreach (var r in _roofs) feet |= r.parapetsDue;
            if (!walls && !feet || s_here != this || !Deciding) return;
            _seen = CellWall.GoneAnywhere;
            foreach (var r in _roofs)
            {
                if (!walls) break;
                // a wall under the edge of what is left may go after the roof over it did
                if (r.released != 0) r.parapetsDue = true;
                if (NetWorld.On && !NetWorld.Names(r.box) || !Look(r)) continue;
                ulong fall = Falls(r, r.gone);
                if (fall != 0) Fall(r, fall);
            }
            // the pieces that sagged are loose bodies by then and count as nothing under a foot
            if (_sagging.Count == 0) QueueFeet();
        }

        private void Fall(Roof r, ulong fall)
        {
            Combatant by = null;
            for (int i = 0; i < r.on.Count; i++)
                if (!r.stood[i] && r.on[i].wall && r.on[i].part != null && r.on[i].part.TryGetComponent(out CellWall w) && w.LastBy != null) by = w.LastBy;
            Set(r.box, r.gone | fall, false, by);
            NetWorld.RoofFell(r.box, fall, by);
            if (GameEvents.WorldLogWanted) GameEvents.RaiseWorldLog(LogRow(r.box, fall, by));
            int lost = 0, left = 0;
            for (ulong m = fall; m != 0; m &= m - 1) lost++;
            for (ulong m = r.all & ~r.gone; m != 0; m &= m - 1) left++;
            Debug.Log(System.FormattableString.Invariant($"[LR2] B329 roof {WallBreach.PathOf(r.box.transform, false)} loses {lost} panels, {left} left ({SetMs:0.0} ms)"));
        }

        /// <summary>The ROOF_FALL row for these newly gone panels.</summary>
        internal static WorldLogEvent LogRow(BoxCollider box, ulong fresh, Combatant by)
        {
            var r = Of(box);
            Vector3 mid = default;
            int n = 0;
            if (r != null)
                for (int k = 0; k < r.count; k++)
                    if ((fresh >> k & 1UL) != 0) { mid += Middle(r, k); n++; }
            return new WorldLogEvent
            {
                type = "ROOF_FALL", actor = by, position = n > 0 ? mid / n : box.transform.position, size = r != null ? n * r.dx * r.dz : 0f,
                item = WallBreach.PathOf(box.transform, true), extra = "mask=" + fresh.ToString("x")
            };
        }

        // ------------------------------------------------------------------------------------------------ the state

        private static Roof Of(BoxCollider box)
        {
            if (s_here != null) foreach (var r in s_here._roofs) if (r.box == box) return r;
            return null;
        }

        internal static ulong GoneOf(BoxCollider roof) => Of(roof)?.gone ?? 0UL;

        /// <summary>
        /// The panels of a roof that are gone, all of them. New ones sag and let go (<paramref name="quiet"/>: they are simply away);
        /// ones that are no longer in the mask come back (a replay went back).
        /// </summary>
        internal static void Set(BoxCollider roof, ulong gone, bool quiet, Combatant by)
        {
            var r = Of(roof);
            if (r != null) s_here.Apply(r, gone & r.all, quiet, by);
        }

        private void Apply(Roof r, ulong gone, bool quiet, Combatant by)
        {
            if (quiet) DropSagging(null);
            bool back = (r.gone & ~gone) != 0;
            ulong fresh = back ? gone : gone & ~r.gone;
            if (!back && fresh == 0) return;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            long mark = LR2HitchLog.Begin;
            if (back) Restore(r);
            r.gone |= fresh;
            r.by = by;
            if (fresh != 0)
            {
                Rebuild(r);
                if (quiet) Released(r, fresh, true);
                else Loosen(r, fresh, by);
            }
            SetMs = (float)clock.Elapsed.TotalMilliseconds;
            LR2HitchLog.Took("roof panels", mark);
        }

        /// <summary>Pieces that still sag are away at once.</summary>
        private void DropSagging(Roof only)
        {
            for (int i = _sagging.Count - 1; i >= 0; i--)
            {
                var s = _sagging[i];
                if (only != null && s.roof != only) continue;
                _sagging.RemoveAt(i);
                Scrap(s.go);
            }
            if (only != null) return;
            // a panel that is gone and not released is one that sagged
            foreach (var r in _roofs) if ((r.gone & ~r.released) != 0) Released(r, r.gone & ~r.released, true);
        }

        private static void Scrap(GameObject go)
        {
            if (go == null) return;
            var mf = go.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null) Destroy(mf.sharedMesh);
            Destroy(go);
        }

        private void Restore(Roof r)
        {
            DropSagging(r);
            ulong was = r.released;
            r.gone = r.released = 0UL;
            r.parapetsDue = false;
            _feet.Clear();
            Scrap(r.rest);
            r.rest = null;
            r.whole.Set(false);
            if (was != 0) Changed(r, was, true);
        }

        /// <summary>The panels that stand, as one mesh with its own collider in place of the map's box.</summary>
        private void Rebuild(Roof r)
        {
            r.whole.Set(true);
            MeshBegin();
            for (int k = 0; k < r.count; k++) if ((r.gone >> k & 1UL) == 0) AddPanel(r, k, r.gone, Vector3.zero);
            if (s_v.Count == 0) { Scrap(r.rest); r.rest = null; return; }
            var mesh = MeshEnd("B329 standing roof");
            Physics.BakeMesh(mesh.GetEntityId(), false);
            if (r.rest == null)
            {
                r.rest = new GameObject("B329 standing roof") { layer = r.box.gameObject.layer };
                r.rest.transform.SetParent(transform, false);
                r.rest.transform.SetPositionAndRotation(r.origin, r.turn);
                Draw(r, r.rest, Looks(r, false));
                r.rest.AddComponent<MeshCollider>();
                r.rest.AddComponent<SurfaceIdentifier>().surface = r.surface;
            }
            var filter = r.rest.GetComponent<MeshFilter>();
            if (filter.sharedMesh != null) Destroy(filter.sharedMesh);
            filter.sharedMesh = mesh;
            r.rest.GetComponent<MeshCollider>().sharedMesh = mesh;
        }

        private static void Draw(Roof r, GameObject go, Material[] mats)
        {
            go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = mats;
            mr.renderingLayerMask = r.drawn.renderingLayerMask;
            mr.shadowCastingMode = ShadowCastingMode.On;
        }

        /// <summary>The roof's own material and that of a break; <paramref name="moving"/>: the copies for something that moves.</summary>
        private static Material[] Looks(Roof r, bool moving)
        {
            Material skin = r.drawn.sharedMaterial, core = skin;
            var lib = LR2FxLibrary.Instance;
            if (r.surface == SurfaceType.Concrete && lib != null && lib.wallCoreGrey != null) core = WeatherSystem.WetVersionOf(lib.wallCoreGrey, r.drawn.bounds);
            return moving ? new[] { CellWall.MovingVersionOf(skin), CellWall.MovingVersionOf(core) } : new[] { skin, core };
        }

        // ------------------------------------------------------------------------------------------------ sag and let go

        private void Loosen(Roof r, ulong fresh, Combatant by)
        {
            var mats = Looks(r, true);
            for (int k = 0; k < r.count; k++)
            {
                if ((fresh >> k & 1UL) == 0) continue;
                Vector3 mid = Middle(r, k), local = Quaternion.Inverse(r.turn) * (mid - r.origin);
                MeshBegin();
                AddPanel(r, k, r.all, local);
                var go = new GameObject("B329 falling roof") { layer = r.box.gameObject.layer };
                go.transform.SetPositionAndRotation(mid, r.turn);
                Draw(r, go, mats);
                var mesh = MeshEnd("B329 roof panel");
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                var box = go.AddComponent<BoxCollider>();
                box.center = mesh.bounds.center;
                box.size = mesh.bounds.size;
                go.AddComponent<SurfaceIdentifier>().surface = r.surface;
                Vector3 held = HeldSide(r, k, out float out_);
                _sagging.Add(new Slab
                {
                    roof = r, panel = k, go = go, box = box, place = mid, turn = r.turn, pivot = mid + held * out_,
                    axis = Vector3.Cross(held, Vector3.up).normalized, side = -held, born = Time.time, by = by
                });
            }
        }

        /// <summary>Where a sagging panel still hangs: towards its standing neighbours, or else the nearest support.</summary>
        private static Vector3 HeldSide(Roof r, int panel, out float half)
        {
            int i = panel % r.nx, j = panel / r.nx;
            bool Has(int x, int z) => x >= 0 && x < r.nx && z >= 0 && z < r.nz && (r.gone >> (z * r.nx + x) & 1UL) == 0;
            Vector3 sum = new Vector3((Has(i + 1, j) ? 1f : 0f) - (Has(i - 1, j) ? 1f : 0f), 0f, (Has(i, j + 1) ? 1f : 0f) - (Has(i, j - 1) ? 1f : 0f));
            if (sum == Vector3.zero)
            {
                Vector3 mid = Middle(r, panel);
                float best = float.PositiveInfinity;
                for (int k = 0; k < r.on.Count; k++)
                {
                    float d = (r.on[k].at - mid).sqrMagnitude;
                    if (d >= best || !r.stood[k]) continue;
                    best = d;
                    sum = Quaternion.Inverse(r.turn) * (r.on[k].at - mid);
                }
            }
            bool alongX = Mathf.Abs(sum.x) >= Mathf.Abs(sum.z);
            half = (alongX ? r.dx : r.dz) * 0.5f;
            return r.turn * (alongX ? new Vector3(sum.x < 0f ? -1f : 1f, 0f, 0f) : new Vector3(0f, 0f, sum.z < 0f ? -1f : 1f));
        }

        private void Sag()
        {
            int due = -1;
            for (int i = 0; i < _sagging.Count; i++)
            {
                var s = _sagging[i];
                if (s.go == null) { due = i; break; }
                float k = Mathf.Clamp01((Time.time - s.born) / SagTime);
                if (k >= 1f && due < 0) due = i;
                var tip = Quaternion.AngleAxis(SagTilt * k * k, s.axis);
                s.go.transform.SetPositionAndRotation(s.pivot + tip * (s.place - s.pivot), tip * s.turn);
            }
            if (due < 0 || Time.time - _released < ReleaseGap) return;
            _released = Time.time;
            var slab = _sagging[due];
            _sagging.RemoveAt(due);
            if (slab.go != null) LetGo(slab);
            Released(slab.roof, 1UL << slab.panel, false);
        }

        private static void LetGo(Slab s)
        {
            var r = s.roof;
            float area = r.dx * r.dz;
            s.go.layer = LR2Layers.Debris;
            s.box.size *= 0.75f;
            var body = s.go.AddComponent<Rigidbody>();
            body.mass = Mathf.Clamp(area * r.size.y * 160f, 20f, 400f);
            body.maxDepenetrationVelocity = 1.5f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.linearVelocity = s.side * 0.2f + Vector3.down * 0.5f;
            body.angularVelocity = s.axis * Random.Range(0.6f, 1.2f);
            var mats = s.go.GetComponent<MeshRenderer>().sharedMaterials;
            var fall = s.go.AddComponent<LR2FallingWall>();
            fall.Setup(mats[1], r.surface, area, r.size.y, Mathf.Max(r.dx, r.dz));
            fall.MaxBits = 6;       // a whole roof of slabs would empty the rubble pool
            var kind = r.surface == SurfaceType.Metal ? LR2WallDust.Kind.Metal : LR2WallDust.Kind.Concrete;
            fall.Dust = kind;
            fall.By = s.by;
            if (LR2WallDust.Enabled)
            {
                LR2WallDust.Places.Clear();
                var ring = Ring(r, s.panel % r.nx, s.panel / r.nx);
                for (int k = 0; k < 8; k++)
                    for (int m = 0; m < 3; m++)
                    {
                        Vector2 p = Vector2.Lerp(ring[k], ring[(k + 1) % 8], m / 3f);
                        LR2WallDust.Places.Add(r.origin + r.turn * new Vector3(p.x, 0f, p.y));
                    }
                LR2WallDust.Seam(kind, s.side, r.size.y, area);
            }
            if (Time.time >= s_nextCrumble || s_nextCrumble - Time.time > 1f)
            {
                s_nextCrumble = Time.time + 0.25f;
                LR2BreakSounds.Crumble(s.place, area, r.surface);
            }
        }

        // ------------------------------------------------------------------------------------------------ what goes with a panel

        /// <summary>These panels are away now: what was on or under them goes too.</summary>
        private void Released(Roof r, ulong panels, bool quiet)
        {
            r.released |= panels;
            Changed(r, panels, quiet);
            if (!quiet) r.parapetsDue = true;
        }

        private void Changed(Roof r, ulong panels, bool quiet)
        {
            Bounds slab = default;
            bool any = false;
            for (int k = 0; k < r.count; k++)
            {
                if ((panels >> k & 1UL) == 0) continue;
                var one = new Bounds(Middle(r, k), Spread(r, r.dx + CornerPush, r.dz + CornerPush) + new Vector3(0f, r.size.y, 0f));
                if (any) slab.Encapsulate(one);
                else slab = one;
                any = true;
            }
            if (!any) return;
            LR2RainImpacts.Invalidate(slab);
            ImpactSystem.ClearDecalsUnder(null, slab);
            Dress();
            var area = slab;
            area.SetMinMax(new Vector3(slab.min.x, r.under - 1.6f, slab.min.z), new Vector3(slab.max.x, r.top + 1.2f, slab.max.z));
            Detail.LR2Detail.RoofChanged(area, quiet);
        }

        /// <summary>The share of the ground plan of these bounds that lies over panels that are away; 0 when they are far above or below.
        /// Up to <see cref="Past"/> beyond a roof counts as its edge panel: the gutters of the halls hang there.</summary>
        internal static float Over(Bounds b)
        {
            if (!AnyGone) return 0f;
            int nx = Mathf.Clamp(Mathf.CeilToInt(b.size.x / 0.8f), 3, 7), nz = Mathf.Clamp(Mathf.CeilToInt(b.size.z / 0.8f), 3, 7);
            int over = 0;
            for (int j = 0; j < nz; j++)
                for (int i = 0; i < nx; i++)
                {
                    var at = new Vector3(b.min.x + (i + 0.5f) * b.size.x / nx, 0f, b.min.z + (j + 0.5f) * b.size.z / nz);
                    bool gone = false;
                    foreach (var r in s_here._roofs)
                    {
                        if (b.max.y < r.under - 1.6f || b.min.y > r.top + 1.2f) continue;
                        at.y = r.origin.y;
                        Vector3 l = Quaternion.Inverse(r.turn) * (at - r.origin);
                        float x = l.x + r.size.x * 0.5f, z = l.z + r.size.z * 0.5f;
                        if (x < -Past || z < -Past || x > r.size.x + Past || z > r.size.z + Past) continue;
                        bool away = (r.released >> Mathf.Clamp((int)(z / r.dz), 0, r.nz - 1) * r.nx + Mathf.Clamp((int)(x / r.dx), 0, r.nx - 1) & 1UL) != 0;
                        // a roof that the place is really on or under has the say over one that it only lies beside
                        if (x >= 0f && z >= 0f && x <= r.size.x && z <= r.size.z) { gone = away; break; }
                        gone |= away;
                    }
                    if (gone) over++;
                }
            return over / (float)(nx * nz);
        }

        /// <summary>The merged debris, the corner stones and the loose sheet, as the panels that are away have it.</summary>
        private void Dress()
        {
            foreach (var bit in _bits) bit.Set(Over(bit.bounds) >= 0.3f);
            foreach (var r in _roofs)
            {
                r.corner?.Set(AnyOn(r.corner, true));
                r.hanging?.Set(AnyOn(r.hanging, false));
            }
        }

        /// <summary>Is a panel away that carries this thing of the same house: a corner panel under a corner of it, or one right beside it.</summary>
        private bool AnyOn(Hidden thing, bool corners)
        {
            Bounds b = thing.bounds;
            foreach (var r in _roofs)
            {
                if (r.box.transform.parent != thing.of.parent) continue;
                for (int k = 0; k < r.count; k++)
                {
                    if ((r.released >> k & 1UL) == 0) continue;
                    if (!corners)
                    {
                        Vector3 d = Middle(r, k) - b.center, half = Spread(r, r.dx, r.dz) * 0.5f;
                        if (Mathf.Abs(d.x) < b.extents.x + half.x + 0.5f && Mathf.Abs(d.z) < b.extents.z + half.z + 0.5f) return true;
                        continue;
                    }
                    int i = k % r.nx, j = k / r.nx;
                    if (i != 0 && i != r.nx - 1 || j != 0 && j != r.nz - 1) continue;
                    Vector3 c = r.origin + r.turn * new Vector3((i == 0 ? -0.5f : 0.5f) * r.size.x, 0f, (j == 0 ? -0.5f : 0.5f) * r.size.z);
                    if (Mathf.Min(Mathf.Abs(c.x - b.min.x), Mathf.Abs(c.x - b.max.x)) < 1.2f && Mathf.Min(Mathf.Abs(c.z - b.min.z), Mathf.Abs(c.z - b.max.z)) < 1.2f) return true;
                }
            }
            return false;
        }

        private void QueueFeet()
        {
            foreach (var r in _roofs)
            {
                if (!r.parapetsDue) continue;
                r.parapetsDue = false;
                foreach (var (box, at) in r.parapets) if (box != null && Over(at) > 0f) _feet.Enqueue((box, r.by));
            }
        }

        /// <summary>One parapet in a frame tries its feet again; what it then loses falls, and travels and is logged, as any wall.</summary>
        private void LoseFeet()
        {
            var (box, by) = _feet.Dequeue();
            if (box == null || NetWorld.On && !NetWorld.Names(box)) return;
            bool made = !box.TryGetComponent(out CellWall wall);
            if (made) wall = CellWall.Make(box, box.gameObject.scene);
            if (wall == null) return;
            wall.LoseFeet(by);
            if (made) wall.RebuildAll();
        }

        private void OnDestroy()
        {
            foreach (var s in _sagging) Scrap(s.go);
            foreach (var r in _roofs) Scrap(r.rest);
            if (s_here == this) s_here = null;
        }
    }
}
