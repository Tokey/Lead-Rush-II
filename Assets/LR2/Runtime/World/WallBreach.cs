using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using LR2.Weapons;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    /// <summary>
    /// B324 (user 12-18 12:19: "Break some of the walls a bit more ( maybe holes and stuff) but dont make it jumpable. So the bg
    /// is seen more. Also, maybe shooting the same place a lot puts holes too"):
    /// <list type="bullet">
    /// <item>When a map loads, each outer wall gets two to four breaches between 1.05 m and about 2.5 m above the floor, ragged
    /// along its blocks, with steel bars across concrete ones and rubble below. A breach is only cut where the map's invisible
    /// player wall (layer PlayerClip, with its ceiling) stands between the floor and the hole, so nobody can climb or jump through.</item>
    /// <item>Shots into one place of a wall (15 cm) open a hole after about 15 to 25 hits (more for thicker and harder walls); later
    /// shots at its edge tear it up to 40 cm across, never wide enough to pass. In a network match the server spends the hits and
    /// the others show its holes (<see cref="NetWorld"/>). Not in the killcam.</item>
    /// </list>
    /// A wall that gets a hole is rebuilt as a grid of 5 cm cells (<see cref="CellWall"/>). Live play only; <c>-lr2Breach</c> in
    /// scripted runs, <c>-lr2NoBreach</c> off, <c>-lr2NoShotHoles</c> keeps the breaches but no shot holes.
    /// </summary>
    public static class WallBreach
    {
        public static bool Enabled => NetWorld.On || !LR2RunFlags.HasFlag("-lr2NoBreach") && (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2Breach"));
        /// <summary>Rounds that land here count. In a network match only on the server, and there also while its own player watches a killcam.</summary>
        public static bool ShotHolesOn => LR2.Net.NetGame.Instance != null ? NetWorld.Decides
            : Enabled && !LR2RunFlags.HasFlag("-lr2NoShotHoles") && !KillcamDirector.IsPlaying && !TelemetryMatchReplayer.IsPlaying;
        public static string Last { get; private set; } = "";
        public static int HolesOpened { get; internal set; }

        /// <summary>The breaches of the loaded map: centre, direction into the map, floor height (for pictures).</summary>
        public static readonly List<(Vector3 centre, Vector3 inward, float floorY)> Breaches = new List<(Vector3, Vector3, float)>();

        internal static readonly Dictionary<Collider, CellWall> Owners = new Dictionary<Collider, CellWall>();
        private static readonly Dictionary<BoxCollider, List<Vector3>> s_pending = new Dictionary<BoxCollider, List<Vector3>>();
        private static Dictionary<string, List<(string path, float[] tops)>> s_tops;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Hook()
        {
            Owners.Clear();
            s_pending.Clear();
            Breaches.Clear();
            s_tops = null;
            Last = "";
            HolesOpened = 0;
            SceneManager.sceneLoaded -= OnLoaded;
            SceneManager.sceneLoaded += OnLoaded;
        }

        private static void OnLoaded(Scene scene, LoadSceneMode mode)
        {
            Prune();
            LR2SheetCheck.Ensure();      // B424 pictures, only with -lr2SheetCheck
            if (mode == LoadSceneMode.Single) { Breaches.Clear(); LR2WallDust.Clear(); CellWall.NewMap(); }
            if (!Enabled) { LR2SheetWalls.OnLoaded(scene, mode); return; }
            string n = City.LR2City.Key(scene);
            if (n != "LR2_Saltworks" && n != "LR2_Foundry" && n != "LR2_Deadsector" && n != "LR2_TestRange" && n != "LR2_Manhattan" && n != "LR2_Mars" && n != "LR2_Moon" && n != "LR2_Jungle" && n != "LR2_Desert") return;
            // B426/B433/B434: run-time maps are not built yet at this moment; they call SetUpBuilt once standing
            if ((n == City.CityPlan.SceneName || n == Mars.MarsPlan.SceneName || n == Moon.MoonPlan.SceneName) && scene.name != n) return;
            if (n == Jungle.JunglePlan.SceneName && !Jungle.LR2Jungle.Baked(scene) || n == Desert.DesertPlan.SceneName && !Desert.LR2Desert.Baked(scene)) return;
            try { BreachBoundary(scene); }
            catch (System.Exception e) { Debug.LogWarning("[LR2] B324 wall breaches failed: " + e); }
            WarmWalls(scene, mode);
        }

        /// <summary>B426: the walls of a map that was made at run time, once it stands: lintels and warm-up. It has no outer walls to breach.</summary>
        internal static void SetUpBuilt(Scene scene)
        {
            if (Enabled) WarmWalls(scene, LoadSceneMode.Single);
            else LR2SheetWalls.OnLoaded(scene, LoadSceneMode.Single);
        }

        private static void WarmWalls(Scene scene, LoadSceneMode mode)
        {
            CellWall.FindLintels(scene);
            if (CellWall.CollapseOn || NetWorld.Shows)
            {
                LR2BreakSounds.WarmCrumble();
                CellWall.WarmRebar();
                if (CellWall.BricksOn) LR2BrickFall.WarmForMap();
                _ = LR2WallDust.Enabled;     // makes its systems
            }
            LR2SheetWalls.OnLoaded(scene, mode);      // B424: after the breaches, whose openings show in the sheets
        }

        private static void Prune()
        {
            var dead = new List<Collider>();
            foreach (var kv in Owners) if (kv.Key == null || kv.Value == null) dead.Add(kv.Key);
            foreach (var k in dead) Owners.Remove(k);
            var deadBoxes = new List<BoxCollider>();
            foreach (var kv in s_pending) if (kv.Key == null) deadBoxes.Add(kv.Key);
            foreach (var k in deadBoxes) s_pending.Remove(k);
        }

        private static void BreachBoundary(Scene scene)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            Breaches.Clear();
            Transform boundary = null;
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                    if (t.name == "Boundary" && t.parent != null && t.parent.name == "Structures") { boundary = t; break; }
                if (boundary != null) break;
            }
            if (boundary == null) { Last = scene.name + ": no boundary"; Debug.Log("[LR2] B324 " + Last); return; }

            var walls = new List<BoxCollider>();
            Vector3 mid = Vector3.zero;
            foreach (Transform c in boundary)
            {
                if (!c.name.StartsWith("Wall")) continue;
                var box = c.GetComponent<BoxCollider>();
                if (box == null || !CellWall.IsWallShape(c, box, out _)) continue;
                walls.Add(box);
                mid += c.position;
            }
            if (walls.Count == 0) { Last = scene.name + ": no outer walls"; Debug.Log("[LR2] B324 " + Last); return; }
            mid /= walls.Count;

            var rnd = new System.Random(StableHash(scene.name));
            int made = 0, holes = 0, flat = 0;
            foreach (var box in walls)
            {
                var cw = CellWall.Make(box, scene);
                if (cw == null) continue;
                made++;
                if (!cw.HasTopOutline) flat++;
                holes += cw.CutBreaches(rnd, mid);
                cw.ForgetGone();   // cut while the map loads, the same every match: no rows for the match log
                cw.RebuildAll();
            }
            Last = $"{scene.name}: {made} of {walls.Count} outer walls rebuilt ({flat} without a stored top), {holes} breaches, {sw.Elapsed.TotalMilliseconds:F0} ms";
            Debug.Log("[LR2] B324 " + Last);
        }

        internal static int StableHash(string s)
        {
            unchecked
            {
                int h = 17;
                foreach (char ch in s) h = h * 31 + ch;
                return h & 0x7fffffff;
            }
        }

        private static readonly Collider[] s_blast = new Collider[48];
        private static readonly HashSet<CellWall> s_blasted = new HashSet<CellWall>();

        /// <summary>B329: a grenade or a burning drum went off at <paramref name="at"/>: building walls it reaches get a hole.
        /// <paramref name="by"/> (who set it off, may be null) is only for the match log.</summary>
        public static void OnBlast(Vector3 at, float power, Combatant by = null)
        {
            LR2SheetWalls.Blast(at, by);
            bool shows = NetWorld.Shows;
            if (!shows && !CellWall.CollapseOn) return;
            LR2WallDust.Shaken(at, power);
            if (shows) return;       // what it opens comes from the server
            int n = Physics.OverlapSphereNonAlloc(at, CellWall.BlastReach + 0.1f, s_blast, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore);
            s_blasted.Clear();
            // nothing else between the blast and a wall; settled for all of them before the first one opens
            for (int i = 0; i < n; i++)
            {
                var col = s_blast[i];
                if (col == null) continue;
                Vector3 way = col.bounds.ClosestPoint(at) - at;
                if (way.magnitude > 0.06f && Physics.Raycast(at, way.normalized, out var first, way.magnitude - 0.05f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) && first.collider != col) s_blast[i] = null;
            }
            for (int i = 0; i < n; i++)
            {
                var col = s_blast[i];
                if (col == null) continue;
                CellWall wall = null;
                bool made = false;
                if (Owners.TryGetValue(col, out var owned)) wall = owned;
                else if (col is BoxCollider box && box.attachedRigidbody == null && box.GetComponent<MeshRenderer>() != null
                         && CellWall.IsWallShape(box.transform, box, out _) && !CellWall.IsOuterWall(box.transform) && (!NetWorld.On || NetWorld.Names(box)))
                {
                    long from = LR2.Core.LR2HitchLog.Begin;
                    wall = CellWall.Make(box, box.gameObject.scene);
                    LR2.Core.LR2HitchLog.Took("wall made breakable", from);
                    if (wall != null) { made = true; s_pending.Remove(box); }
                }
                long hit = LR2.Core.LR2HitchLog.Begin;
                if (wall != null && (!NetWorld.On || wall.NetNamed) && s_blasted.Add(wall)) wall.OnBlast(at, power, by);
                LR2.Core.LR2HitchLog.Took("wall blasted", hit);
                hit = LR2.Core.LR2HitchLog.Begin;
                if (made) wall.RebuildAll();     // once, with the hole in it
                LR2.Core.LR2HitchLog.Took("wall built anew", hit);
            }
        }

        /// <summary>Called by Ballistics for a bullet that stopped in the world.</summary>
        public static void OnBulletHit(Collider col, Vector3 point, Vector3 normal, Vector3 dir, SurfaceType surface, Combatant by = null)
        {
            if (col == null || !ShotHolesOn) return;
            if (surface == SurfaceType.Glass || surface == SurfaceType.Water || surface == SurfaceType.Fabric || surface == SurfaceType.Flesh) return;
            if (Owners.TryGetValue(col, out var owned) && owned != null)
            {
                if (!NetWorld.On || owned.NetNamed) owned.OnBulletHit(point, normal, dir, surface, by);
                return;
            }

            var box = col as BoxCollider;
            if (box == null || box.attachedRigidbody != null || box.GetComponent<MeshRenderer>() == null) return;
            if (!CellWall.IsWallShape(box.transform, box, out bool lenZ) || NetWorld.On && !NetWorld.Names(box)) return;
            if (!s_pending.TryGetValue(box, out var hits))
            {
                if (s_pending.Count > 256) s_pending.Clear();
                hits = new List<Vector3>();
                s_pending[box] = hits;
            }
            Vector2 p = CellWall.PlanePoint(box.transform, lenZ, point);
            float now = Time.time;
            hits.RemoveAll(h => now - h.z > CellWall.HitMemorySeconds);
            hits.Add(new Vector3(p.x, p.y, now));
            Vector3 s = box.transform.lossyScale;
            int need = CellWall.HitsToOpen(surface, lenZ ? s.x : s.z);
            Vector2 centre;
            var boards = LR2SheetWalls.BoardsAt(box, p);       // B424: boards break one by one
            if (!(boards != null ? CellWall.BoardCluster(boards, hits, p, out centre) : CellWall.Cluster(hits, p, out centre, need))) return;
            long from = LR2.Core.LR2HitchLog.Begin;
            var wall = CellWall.Make(box, box.gameObject.scene);
            if (wall == null) { s_pending.Remove(box); return; }
            wall.HitBy(by);
            wall.OpenShotHole(centre, point, normal, dir);
            wall.RebuildAll();       // once, with the hole in it
            s_pending.Remove(box);
            LR2.Core.LR2HitchLog.Took("wall made breakable", from);
        }

        // ------------------------------------------------------------------------------------------------ wall tops

        /// <summary>The broken top of a wall as written by LR2WallTopExport (unit-box heights along the length), or null.</summary>
        internal static float[] TopsFor(Scene scene, Transform t)
        {
            if (s_tops == null) LoadTops();
            string indexed = PathOf(t, true), plain = PathOf(t, false);
            if (!s_tops.TryGetValue(scene.name + "|" + plain, out var list)) return null;
            if (list.Count == 1) return list[0].tops;
            foreach (var e in list) if (e.path == indexed) return e.tops;
            return null;
        }

        private static void LoadTops()
        {
            s_tops = new Dictionary<string, List<(string, float[])>>();
            var ta = Resources.Load<TextAsset>("LR2WallTops");
            if (ta == null) { Debug.Log("[LR2] B324 no wall tops file: rebuilt walls get flat tops"); return; }
            foreach (var raw in ta.text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                var p = line.Split('|');
                if (p.Length < 4) continue;
                var parts = p[3].Split(',');
                var tops = new float[parts.Length];
                for (int i = 0; i < parts.Length; i++) float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out tops[i]);
                string plain = StripIndexes(p[1]);
                string key = p[0] + "|" + plain;
                if (!s_tops.TryGetValue(key, out var list)) s_tops[key] = list = new List<(string, float[])>();
                list.Add((p[1], tops));
            }
        }

        internal static string PathOf(Transform t, bool indexes)
        {
            var parts = new List<string>();
            for (var c = t; c != null; c = c.parent) parts.Add(indexes ? c.name + "#" + c.GetSiblingIndex() : c.name);
            parts.Reverse();
            return string.Join("/", parts);
        }

        private static string StripIndexes(string path)
        {
            var parts = path.Split('/');
            for (int i = 0; i < parts.Length; i++)
            {
                int k = parts[i].LastIndexOf('#');
                if (k >= 0) parts[i] = parts[i].Substring(0, k);
            }
            return string.Join("/", parts);
        }

        // ------------------------------------------------------------------------------------------------ checks in pictures

        /// <summary>Picture runs (<c>-lr2HoleShots n</c>): n rounds from the camera at what it looks at, a few per frame.</summary>
        public static IEnumerator TestFire(int shots)
        {
            var cam = Camera.main;
            if (cam == null) yield break;
            for (int k = 0; k < shots; k++)
            {
                float a = k * 2.399963f, r = 0.12f * Mathf.Sqrt((k % 9) / 9f);
                Vector3 dir = Quaternion.AngleAxis(r * Mathf.Cos(a), cam.transform.up) * Quaternion.AngleAxis(r * Mathf.Sin(a), cam.transform.right) * cam.transform.forward;
                // from in front of the camera, so the picture-taker's own arms are never in the way
                Vector3 from = cam.transform.position + dir * 0.7f;
                Ballistics.Fire(null, null, from, dir, from, false, null);
                if (k % 3 == 2) yield return null;
            }
            yield return new WaitForSecondsRealtime(0.4f);
            Debug.Log($"[LR2] B324 test fire: {shots} rounds, holes opened so far {HolesOpened}");
        }
    }

    /// <summary>
    /// B324: a wall box rebuilt as a grid of 5 cm cells, each solid through the whole thickness, so that holes can be cut. The
    /// original renderer and box collider are switched off (in the player the maps are static-batched, so the wall's own mesh is
    /// gone); the wall is drawn by parts of about 6 m, each with its own mesh collider, children of the wall with its scale. The
    /// map materials use world triplanar mapping, so the surface looks as before; texture coordinates follow the map builder's
    /// (0 to 1 over each face) for any other material.
    /// </summary>
    public sealed partial class CellWall : MonoBehaviour
    {
        public const float Cell = 0.05f;
        public const float SegmentLength = 6f;
        public const float MaxHoleRadius = 0.20f;
        public const float HitMemorySeconds = 60f;
        private const float ClusterRadius = 0.15f;
        /// <summary>Shot holes keep this far apart (centres) and stay few, so no row of them opens a gap a soldier fits through.</summary>
        public const float MinHoleGap = 0.65f;
        public const int MaxShotHoles = 24;

        private struct Segment { public GameObject go; public MeshFilter mf; public MeshRenderer mr; public MeshCollider mc; public int c0, c1; public bool dirty, skin; }
        private struct Hole { public Vector2 c; public float r; public int seed; }

        private BoxCollider _box;
        private MeshRenderer _orig;
        private bool _lenZ;
        private float _len, _height, _thick, _cu, _cv;
        private int _nu, _nv, _segCols;
        private bool[] _solid;
        /// <summary>Per column the cell that carries the broken top (-1: none); per column edge the height of that top.</summary>
        private int[] _crown;
        private float[] _topAt;
        private Segment[] _segs;
        private SurfaceType _surface;
        private readonly List<Hole> _holes = new List<Hole>();
        private readonly List<Vector3> _hits = new List<Vector3>();
        private float _nextRebuild;
        private bool _anyDirty, _anySkin;
        public bool HasTopOutline { get; private set; }

        private static Material s_rebar;
        private static Mesh s_cylinder;

        // ------------------------------------------------------------------------------------------------ shape tests

        /// <summary>An upright box (its collider is the unit box of its transform) thin enough to be a wall.</summary>
        public static bool IsWallShape(Transform t, BoxCollider box, out bool lengthOnZ)
        {
            lengthOnZ = false;
            if (t == null || box == null || box.isTrigger) return false;
            if ((box.size - Vector3.one).sqrMagnitude > 0.01f || box.center.sqrMagnitude > 0.0025f) return false;
            if (Vector3.Dot(t.up, Vector3.up) < 0.97f) return false;
            Vector3 s = t.lossyScale;
            if (s.x <= 0f || s.y <= 0f || s.z <= 0f) return false;
            lengthOnZ = s.z > s.x;
            float len = Mathf.Max(s.x, s.z), thick = Mathf.Min(s.x, s.z);
            return thick >= 0.02f && thick <= 0.65f && len >= 0.8f && s.y >= 0.8f && len * s.y <= 450f;
        }

        /// <summary>Hits in one place (15 cm) before a hole opens: wood and plastic soon, metal and concrete later, thicker later.</summary>
        public static int HitsToOpen(SurfaceType s, float thickness)
        {
            switch (s)
            {
                case SurfaceType.Wood: return Mathf.RoundToInt(5f + 10f * thickness);
                case SurfaceType.Plastic: return 5;
                case SurfaceType.Metal: return Mathf.RoundToInt(8f + 20f * thickness);
                default: return Mathf.RoundToInt(10f + 25f * thickness);
            }
        }

        /// <summary>A point on the wall in metres: x along its length from one end, y up from its foot.</summary>
        public static Vector2 PlanePoint(Transform t, bool lenZ, Vector3 world)
        {
            Vector3 l = t.InverseTransformPoint(world);
            Vector3 s = t.lossyScale;
            return lenZ ? new Vector2((l.z + 0.5f) * s.z, (l.y + 0.5f) * s.y) : new Vector2((l.x + 0.5f) * s.x, (l.y + 0.5f) * s.y);
        }

        /// <summary>True when at least <paramref name="need"/> recent hits lie within 15 cm of <paramref name="p"/>; their centre.</summary>
        public static bool Cluster(List<Vector3> hits, Vector2 p, out Vector2 centre, int need)
        {
            centre = p;
            int n = 0;
            Vector2 sum = Vector2.zero;
            foreach (var h in hits)
            {
                if ((new Vector2(h.x, h.y) - p).sqrMagnitude > ClusterRadius * ClusterRadius) continue;
                n++;
                sum += new Vector2(h.x, h.y);
            }
            if (n < need) return false;
            centre = sum / n;
            hits.RemoveAll(h => (new Vector2(h.x, h.y) - p).sqrMagnitude <= ClusterRadius * ClusterRadius);
            return true;
        }

        public static CellWall Make(BoxCollider box, Scene scene)
        {
            if (box == null) return null;
            var have = box.GetComponent<CellWall>();
            if (have != null) return have;
            if (!IsWallShape(box.transform, box, out bool lenZ)) return null;
            var mr = box.GetComponent<MeshRenderer>();
            if (mr == null || mr.sharedMaterials == null || mr.sharedMaterials.Length == 0) return null;
            // the drawn wall must fill its box: a prop with a box collider of its own is left alone
            var rb = mr.bounds;
            var cb = box.bounds;
            if ((rb.size - cb.size).magnitude > 0.35f || (rb.center - cb.center).magnitude > 0.25f) return null;
            var cw = box.gameObject.AddComponent<CellWall>();
            cw.Init(box, mr, lenZ, scene);
            LR2SheetWalls.Became(cw, box);
            return cw;
        }

        // ------------------------------------------------------------------------------------------------ set up

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
        private void Init(BoxCollider box, MeshRenderer mr, bool lenZ, Scene scene)
        {
            _box = box;
            _orig = mr;
            _lenZ = lenZ;
            Vector3 s = transform.lossyScale;
            _len = lenZ ? s.z : s.x;
            _thick = lenZ ? s.x : s.z;
            _height = s.y;
            _nu = Mathf.Max(1, Mathf.RoundToInt(_len / Cell));
            _nv = Mathf.Max(1, Mathf.RoundToInt(_height / Cell));
            _cu = _len / _nu;
            _cv = _height / _nv;
            _solid = new bool[_nu * _nv];
            float[] tops = WallBreach.TopsFor(scene, transform);
            HasTopOutline = tops != null && tops.Length > 1;
            for (int i = 0; i < _nu; i++)
            {
                float top = 0.5f;
                if (HasTopOutline)
                {
                    float f = (i + 0.5f) / _nu * (tops.Length - 1);
                    int k = Mathf.Clamp(Mathf.FloorToInt(f), 0, tops.Length - 2);
                    top = Mathf.Lerp(tops[k], tops[k + 1], f - k);
                }
                float topV = (top + 0.5f) * _height;
                for (int j = 0; j < _nv; j++) _solid[j * _nu + i] = (j + 0.5f) * _cv < topV;
            }
            // the top cell of each column is drawn up to the stored outline, so the broken top keeps its line instead of 5 cm steps
            if (HasTopOutline)
            {
                _topAt = new float[_nu + 1];
                for (int k = 0; k <= _nu; k++)
                {
                    float f = k / (float)_nu * (tops.Length - 1);
                    int q = Mathf.Clamp(Mathf.FloorToInt(f), 0, tops.Length - 2);
                    _topAt[k] = (Mathf.Lerp(tops[q], tops[q + 1], f - q) + 0.5f) * _height;
                }
                _crown = new int[_nu];
                for (int i = 0; i < _nu; i++)
                {
                    int j = _nv - 1;
                    while (j >= 0 && !S(i, j)) j--;
                    _crown[i] = j;
                }
            }
            // the crest the places drew over this wall (a bite with its slab) stays as it was: what is drawn is held under it
            _crestLine = LR2Places.DrawnTops.TryGetValue(transform, out var line) ? line : null;
            // what lies above the broken top was never there: no break, so nothing is chipped or bared along it
            if (HasTopOutline)
            {
                _never = new bool[_solid.Length];
                for (int i = 0; i < _solid.Length; i++) _never[i] = !_solid[i];
            }
            _surface = SurfaceDetector.Detect(box);
            InitJagged();

            _segCols = Bricked ? _nu : Mathf.Max(1, Mathf.RoundToInt(SegmentLength / _cu));
            int nSeg = (_nu + _segCols - 1) / _segCols;
            _segs = new Segment[nSeg];
            for (int k = 0; k < nSeg; k++)
            {
                var go = new GameObject("B324 wall part " + k) { layer = gameObject.layer };
                go.transform.SetParent(transform, false);
                var part = new Segment
                {
                    go = go,
                    mf = go.AddComponent<MeshFilter>(),
                    mr = go.AddComponent<MeshRenderer>(),
                    mc = go.AddComponent<MeshCollider>(),
                    c0 = k * _segCols,
                    c1 = Mathf.Min(_nu, (k + 1) * _segCols),
                    dirty = true
                };
                part.mc.cookingOptions = MeshColliderCookingOptions.EnableMeshCleaning
                    | MeshColliderCookingOptions.WeldColocatedVertices
                    | MeshColliderCookingOptions.UseFastMidphase;
                part.mr.sharedMaterials = _drawMats;
                part.mr.shadowCastingMode = mr.shadowCastingMode;
                part.mr.receiveShadows = mr.receiveShadows;
                part.mr.lightProbeUsage = mr.lightProbeUsage;
                part.mr.reflectionProbeUsage = mr.reflectionProbeUsage;
                part.mr.renderingLayerMask = mr.renderingLayerMask;
                part.mr.motionVectorGenerationMode = MotionVectorGenerationMode.Camera;
                _segs[k] = part;
                WallBreach.Owners[part.mc] = this;
            }
            _anyDirty = true;
            mr.enabled = false;
            box.enabled = false;
            InitCollapse();
            InitNet();
            if (Bricked) StartBricks();
        }

        private void OnDestroy()
        {
            DropBricks();
            DestroyStubs();
            DropStanding();
            DropSkin();
            DropWays();
            if (_barMesh != null)
                for (int k = 0; k < _barMesh.Length; k++) if (_barMesh[k] != null) Destroy(_barMesh[k]);
            if (_segs == null) return;
            foreach (var s in _segs)
            {
                if (s.mc != null) WallBreach.Owners.Remove(s.mc);
                if (_dressed && s.mc != null && s.mc.sharedMesh != null) Destroy(s.mc.sharedMesh);
                if (s.mf != null && s.mf.sharedMesh != null) Destroy(s.mf.sharedMesh);
            }
        }

        private bool S(int i, int j) => i >= 0 && i < _nu && j >= 0 && j < _nv && _solid[j * _nu + i];

        /// <summary>The row of the column's top cell that follows the outline, or -1.</summary>
        private int CrownOf(int i) => _crown != null && i >= 0 && i < _nu && _crown[i] >= 0 && S(i, _crown[i]) ? _crown[i] : -1;

        private bool IsCrown(int i, int j) => j >= 0 && CrownOf(i) == j;

        /// <summary>Height of the broken top at the edge between columns b-1 and b; never below the top cells' floors.</summary>
        private float BoundaryTop(int b)
        {
            if (_topAt == null) return _height;
            int c = Mathf.Max(CrownOf(b - 1), CrownOf(b));
            return Mathf.Max(_topAt[Mathf.Clamp(b, 0, _nu)], c * _cv + 0.01f);
        }

        private void SetEmpty(int i, int j)
        {
            if (!S(i, j)) return;
            _solid[j * _nu + i] = false;
            if (_tryOut) return;      // only worked out ahead (WorkOutStanding)
            SheetCellGone(i, j);
            _emptied++;
            s_goneAnywhere++;
            if (NetWorld.On) NetNote(j * _nu + i);
            if (_dustOn) _dustCells.Add(j * _nu + i);
            if (GameEvents.WorldLogWanted || Bricked) NoteGone(j * _nu + i);
            if (_chunkSolid != null) _chunkSolid[_chunk[j * _nu + i]]--;
            if (_crown != null && _crown[i] == j) _crown[i] = -1;
            int k = i / _segCols;
            MarkDirty(k);
            if (i % _segCols < 1) MarkDirty(k - 1);
            if (i % _segCols >= _segCols - 1) MarkDirty(k + 1);
            if (!_jagged && !_dressed || !HasCore) return;
            // the skin comes off up to SkinReach cells round a hole, also across the joint to the next part: looks only, so it may wait
            if (i % _segCols < SkinReach) MarkSkin(k - 1);
            if (i % _segCols >= _segCols - SkinReach) MarkSkin(k + 1);
        }

        private void MarkDirty(int k)
        {
            if (k < 0 || k >= _segs.Length) return;
            _segs[k].dirty = true;
            _anyDirty = true;
            if (k == _skinOf) _skinStale = true;
        }

        private void MarkSkin(int k)
        {
            if (k < 0 || k >= _segs.Length || _segs[k].dirty) return;
            _segs[k].skin = true;
            _anySkin = true;
        }

        // ------------------------------------------------------------------------------------------------ match log
        // A replay cannot work out which cells went (spread, hit counts and random launches decide it), so the cells are logged.

        /// <summary>Cells removed since the last WALL_CELLS row.</summary>
        private List<int> _gone;
        /// <summary>Who is behind what is removed now (null: not known, as for bullets), and behind the waiting cells.</summary>
        private Combatant _cause, _goneBy;
        /// <summary>Who hit this wall last, with a round or a blast: what falls out of it and hurts somebody is his. Not in the log's rows.</summary>
        private Combatant _lastBy;
        internal void HitBy(Combatant by) => _lastBy = by;
        private bool _goneMixed;
        private float _nextCellsLog;
        private string _logPath;

        private string LogPath => _logPath ??= WallBreach.PathOf(transform, true);

        private void NoteGone(int k)
        {
            _gone ??= new List<int>(64);
            if (_gone.Count == 0)
            {
                _goneBy = _cause;
                _goneMixed = false;
                _ = LogPath;      // read now: the row may be written while the map is being taken down
            }
            else if (_cause != _goneBy) _goneMixed = true;
            _gone.Add(k);
        }

        internal void ForgetGone() { _gone?.Clear(); NetForget(); }

        /// <summary>The match log is about to close: write the cells that still wait for their row.</summary>
        internal static void FlushAllCells()
        {
            foreach (var wall in FindObjectsByType<CellWall>(FindObjectsInactive.Include)) wall.FlushCells();
        }

        /// <summary>One WALL_CELLS row: the removed cells (index = row * nu + column) as runs, "start-count" joined by dots.</summary>
        private void FlushCells()
        {
            if (_gone == null || _gone.Count == 0) return;
            if (NetWorld.RowsWait)
            {
                // a client that came in: its match log does not run yet. The rows wait, the bricks do not: rounds and feet meet them
                if (Bricked && _lastRowGone != _emptied) BrickRowOut();
                return;
            }
            if (GameEvents.WorldLogWanted)
            {
                _gone.Sort();
                var text = new System.Text.StringBuilder(64);
                text.Append("nu=").Append(_nu).Append(";nv=").Append(_nv).Append(";exit=").Append(_exitFace);
                // which way the blow went (1 the wall's front): a wall of bricks throws its pieces that way in a replay too
                if (Bricked) text.Append(";side=").Append(BlowSide);
                text.Append(";cells=");
                float u = 0f, v = 0f;
                for (int a = 0; a < _gone.Count;)
                {
                    int b = a + 1;
                    while (b < _gone.Count && _gone[b] == _gone[b - 1] + 1) b++;
                    if (a > 0) text.Append('.');
                    text.Append(_gone[a]);
                    if (b - a > 1) text.Append('-').Append(b - a);
                    for (; a < b; a++) { u += (_gone[a] % _nu + 0.5f) * _cu; v += (_gone[a] / _nu + 0.5f) * _cv; }
                }
                GameEvents.RaiseWorldLog(new WorldLogEvent
                {
                    type = "WALL_CELLS", actor = _goneMixed ? null : _goneBy, position = PlaneToWorld(u / _gone.Count, v / _gone.Count, 0f),
                    size = _gone.Count, item = LogPath, extra = text.ToString()
                });
            }
            _gone.Clear();
            _nextCellsLog = Time.time + 0.08f;
            if (Bricked) BrickRowOut();
        }

        private void LogHole(Vector3 at, float radius, string source)
        {
            if (Bricked && source == "src=blast") NoteHole(at, radius);
            if (!GameEvents.WorldLogWanted) return;
            // through NetWorld: on a client that came in it waits until the match log runs
            NetWorld.Row(new WorldLogEvent { type = "WALL_HOLE", actor = _cause, position = at, size = radius, item = LogPath, extra = source });
        }

        private void OnDisable() => FlushCells();

        private Vector3 PlaneToWorld(float u, float v, float t) => transform.TransformPoint(Unit(u, v, t));

        private Vector3 Unit(float u, float v, float t)
        {
            float a = u / _len - 0.5f, b = v / _height - 0.5f, c = t / _thick;
            return _lenZ ? new Vector3(c, b, a) : new Vector3(a, b, c);
        }

        private Vector3 UnitDir(int axis)
        {
            // 0 = along the length, 1 = up, 2 = through the thickness
            if (axis == 1) return Vector3.up;
            bool z = (axis == 0) == _lenZ;
            return z ? Vector3.forward : Vector3.right;
        }

        private Vector3 WorldAxisT => (_lenZ ? transform.right : transform.forward).normalized;
        private Vector3 WorldAxisL => (_lenZ ? transform.forward : transform.right).normalized;

        // ------------------------------------------------------------------------------------------------ breaches of the outer walls

        private static float F(System.Random r, float a, float b) => a + (float)r.NextDouble() * (b - a);

        /// <summary>Cuts two to four breaches; returns how many were cut.</summary>
        public int CutBreaches(System.Random rnd, Vector3 mapMiddle)
        {
            if (_len < 8f) return 0;
            Vector3 tAxis = WorldAxisT;
            float inner = Vector3.Dot(mapMiddle - transform.position, tAxis) >= 0f ? 1f : -1f;
            int want = Mathf.Clamp(Mathf.RoundToInt(_len / 18f), 2, 4);
            var used = new List<float>();
            int made = 0;
            for (int attempt = 0; attempt < want * 8 && made < want; attempt++)
            {
                float u = F(rnd, 3f, _len - 3f);
                bool close = false;
                foreach (var q in used) close |= Mathf.Abs(q - u) < 7f;
                if (close) continue;
                if (!FloorAt(u, inner, out float floorV)) continue;
                float cy = floorV + F(rnd, 1.55f, 1.85f);
                float rx = F(rnd, 0.55f, 1.25f);
                float ry = Mathf.Min(F(rnd, 0.38f, 0.62f), cy - floorV - 1.05f);
                float topV = LowestTop(u - rx * 1.3f, u + rx * 1.3f);
                if (cy + ry > topV - 0.35f) ry = topV - 0.35f - cy;
                if (ry < 0.25f) continue;
                // the ragged edge reaches past the ellipse: keep 1.05 m of wall above the floor and 0.2 m below the broken top
                float minV = floorV + 1.05f;
                float maxV = LowestTop(u - rx * 1.8f - 0.2f, u + rx * 1.8f + 0.2f) - 0.2f;
                if (maxV - minV < 0.5f) continue;
                if (!ClipCovers(u, rx, floorV, Mathf.Min(cy + ry * 1.4f, maxV), inner)) continue;
                bool masonry = _surface != SurfaceType.Metal && _surface != SurfaceType.Wood;
                CutBlob(u, cy, rx, ry, rnd.Next(), masonry, minV, maxV);
                Rubble(u, rx, ry, floorV, inner, rnd, masonry);
                if (masonry) Rebar(u, cy, rx, ry, inner, rnd);
                used.Add(u);
                made++;
                WallBreach.Breaches.Add((PlaneToWorld(u, cy, 0f), tAxis * inner, transform.position.y - _height * 0.5f + floorV));
            }
            return made;
        }

        /// <summary>The floor on the map's side of the wall, as height above the wall's foot.</summary>
        private bool FloorAt(float u, float inner, out float floorV)
        {
            floorV = 0f;
            Vector3 top = PlaneToWorld(u, _height, inner * (_thick * 0.5f + 1.0f)) + Vector3.up * 3f;
            if (!Physics.Raycast(top, Vector3.down, out var hit, _height + 12f, LR2Layers.GroundMask, QueryTriggerInteraction.Ignore)) return false;
            floorV = hit.point.y - (transform.position.y - _height * 0.5f);
            return floorV > -0.5f && floorV < _height - 2.6f;
        }

        private float LowestTop(float u0, float u1)
        {
            int i0 = Mathf.Clamp(Mathf.FloorToInt(u0 / _cu), 0, _nu - 1), i1 = Mathf.Clamp(Mathf.CeilToInt(u1 / _cu), 0, _nu - 1);
            float low = _height;
            for (int i = i0; i <= i1; i++)
            {
                int j = _nv - 1;
                while (j >= 0 && !S(i, j)) j--;
                low = Mathf.Min(low, (j + 1) * _cv);
            }
            return low;
        }

        /// <summary>The invisible player wall must stand between the map and the whole hole, from the floor up.</summary>
        private bool ClipCovers(float u, float rx, float floorV, float topV, float inner)
        {
            Vector3 toWall = -WorldAxisT * inner;
            int mask = 1 << LR2Layers.PlayerClip;
            float wide = rx * 1.6f + 0.2f;                                          // the ragged edge's reach
            foreach (float du in new[] { -wide, -rx, 0f, rx, wide })
                foreach (float v in new[] { floorV + 0.3f, (floorV + topV) * 0.5f, topV })
                {
                    Vector3 from = PlaneToWorld(u + du, v, inner * (_thick * 0.5f + 2.5f));
                    if (!Physics.Raycast(from, toWall, 2.5f + _thick, mask, QueryTriggerInteraction.Collide)) return false;
                }
            return true;
        }

        /// <summary>
        /// A ragged hole: blocks of 40 x 20 cm in staggered rows on masonry, the blocks at its edge broken across along a crack
        /// at a slant; single cells elsewhere. Nothing is cut below <paramref name="minV"/> or above <paramref name="maxV"/>.
        /// </summary>
        private void CutBlob(float cu, float cv, float rx, float ry, int seed, bool masonry, float minV, float maxV)
        {
            float s = (seed % 1000) * 0.731f;
            float Reach(float ang) => 1f + 0.42f * (Mathf.PerlinNoise(s + Mathf.Cos(ang) * 1.1f + 3f, s * 0.5f + Mathf.Sin(ang) * 1.1f + 3f) - 0.5f);
            var rnd = new System.Random(seed);
            if (masonry)
            {
                const float bw = 0.40f, bh = 0.20f;
                int r0 = Mathf.FloorToInt((cv - ry * 1.5f) / bh), r1 = Mathf.CeilToInt((cv + ry * 1.5f) / bh);
                for (int row = r0; row <= r1; row++)
                {
                    float off = (row & 1) * bw * 0.5f;
                    int k0 = Mathf.FloorToInt((cu - rx * 1.5f - off) / bw), k1 = Mathf.CeilToInt((cu + rx * 1.5f - off) / bw);
                    for (int k = k0; k <= k1; k++)
                    {
                        float bu = off + (k + 0.5f) * bw, bv = (row + 0.5f) * bh;
                        float du = (bu - cu) / rx, dv = (bv - cv) / ry;
                        float d = Mathf.Sqrt(du * du + dv * dv) / Reach(Mathf.Atan2(dv, du));
                        double roll = rnd.NextDouble(), crackAt = rnd.NextDouble(), crackTurn = rnd.NextDouble();
                        if (d <= 0.92f) { EmptyRect(bu - bw * 0.5f, bv - bh * 0.5f, bu + bw * 0.5f, bv + bh * 0.5f, minV, maxV); continue; }
                        if (d > 1.35f || roll < 0.22) continue;
                        // an edge block broken across: the part towards the hole is gone, less of it further out
                        Vector2 toHole = new Vector2(cu - bu, cv - bv).normalized;
                        float turn = ((float)crackTurn - 0.5f) * 1.2f;                     // up to 34 degrees of slant
                        Vector2 dir = new Vector2(toHole.x * Mathf.Cos(turn) - toHole.y * Mathf.Sin(turn), toHole.x * Mathf.Sin(turn) + toHole.y * Mathf.Cos(turn));
                        float keep = Mathf.Lerp(-0.10f, 0.13f, (d - 0.92f) / 0.43f) + ((float)crackAt - 0.5f) * 0.08f;
                        BreakBlock(bu, bv, bw, bh, dir, keep, seed + row * 131 + k, minV, maxV);
                    }
                }
            }
            else
            {
                int i0 = Mathf.FloorToInt((cu - rx * 1.4f) / _cu), i1 = Mathf.CeilToInt((cu + rx * 1.4f) / _cu);
                int j0 = Mathf.FloorToInt((cv - ry * 1.4f) / _cv), j1 = Mathf.CeilToInt((cv + ry * 1.4f) / _cv);
                for (int i = i0; i <= i1; i++)
                    for (int j = j0; j <= j1; j++)
                    {
                        if (j * _cv < minV - 1e-4f || (j + 1) * _cv > maxV + 1e-4f) continue;
                        float du = ((i + 0.5f) * _cu - cu) / rx, dv = ((j + 0.5f) * _cv - cv) / ry;
                        float d = Mathf.Sqrt(du * du + dv * dv) / Reach(Mathf.Atan2(dv, du));
                        if (d <= 1f + (Hash01(i, j, seed) - 0.5f) * 0.12f) SetEmpty(i, j);
                    }
            }
        }

        private void EmptyRect(float u0, float v0, float u1, float v1, float minV, float maxV)
        {
            int i0 = Mathf.RoundToInt(u0 / _cu), i1 = Mathf.RoundToInt(u1 / _cu);
            int j0 = Mathf.Max(Mathf.RoundToInt(v0 / _cv), Mathf.CeilToInt(minV / _cv - 1e-3f));
            int j1 = Mathf.Min(Mathf.RoundToInt(v1 / _cv), Mathf.FloorToInt(maxV / _cv + 1e-3f));
            for (int i = i0; i < i1; i++)
                for (int j = j0; j < j1; j++)
                    SetEmpty(i, j);
        }

        /// <summary>Removes the part of one block on the hole's side of a crack through it, with a rough crack edge.</summary>
        private void BreakBlock(float bu, float bv, float bw, float bh, Vector2 dir, float keep, int seed, float minV, float maxV)
        {
            int i0 = Mathf.RoundToInt((bu - bw * 0.5f) / _cu), i1 = Mathf.RoundToInt((bu + bw * 0.5f) / _cu);
            int j0 = Mathf.Max(Mathf.RoundToInt((bv - bh * 0.5f) / _cv), Mathf.CeilToInt(minV / _cv - 1e-3f));
            int j1 = Mathf.Min(Mathf.RoundToInt((bv + bh * 0.5f) / _cv), Mathf.FloorToInt(maxV / _cv + 1e-3f));
            for (int i = i0; i < i1; i++)
                for (int j = j0; j < j1; j++)
                {
                    float x = (i + 0.5f) * _cu - bu, y = (j + 0.5f) * _cv - bv;
                    float along = x * dir.x + y * dir.y + (Hash01(i, j, seed) - 0.5f) * 0.045f;
                    if (along > keep) SetEmpty(i, j);
                }
        }

        internal static float Hash01(int i, int j, int seed)
        {
            unchecked
            {
                uint h = (uint)(i * 73856093) ^ (uint)(j * 19349663) ^ (uint)(seed * 83492791);
                h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
                return (h & 0xffffff) / 16777215f;
            }
        }

        /// <summary>What fell out of the breach: chunks below it, most of them outside, a few close to the wall inside.</summary>
        private void Rubble(float u, float rx, float ry, float floorV, float inner, System.Random rnd, bool blocks)
        {
            var mat = _orig.sharedMaterials[0];
            int pieces = Mathf.Clamp(Mathf.RoundToInt(rx * ry * 22f), 6, 18);
            for (int n = 0; n < pieces; n++)
            {
                bool inside = n % 4 == 3;
                float side = inside ? inner : -inner;
                float far = inside ? F(rnd, 0.02f, 0.22f) : Mathf.Pow((float)rnd.NextDouble(), 1.6f) * 1.4f;
                float big = Mathf.Lerp(0.05f, blocks ? 0.30f : 0.18f, Mathf.Pow((float)rnd.NextDouble(), 2f)) * (1f - 0.4f * Mathf.Clamp01(far));
                if (inside) big = Mathf.Min(big, 0.14f);
                Vector3 at = PlaneToWorld(u + F(rnd, -1.1f, 1.1f) * rx, floorV + 0.5f, side * (_thick * 0.5f + 0.03f + big * 0.5f + far));
                if (!Physics.Raycast(at + Vector3.up * 1.5f, Vector3.down, out var g, 4f, LR2Layers.GroundMask, QueryTriggerInteraction.Ignore)) continue;
                var go = new GameObject("B324 rubble") { layer = LR2Layers.Debris };
                go.transform.SetParent(transform.parent, true);
                go.transform.SetPositionAndRotation(g.point + Vector3.up * big * F(rnd, 0.18f, 0.32f),
                    Quaternion.Euler(F(rnd, -25f, 25f), F(rnd, 0f, 360f), F(rnd, -25f, 25f)));
                go.transform.localScale = blocks && n % 3 == 0 ? new Vector3(big * 1.6f, big * 0.8f, big * 0.8f) : new Vector3(big * F(rnd, 0.8f, 1.3f), big * F(rnd, 0.6f, 0.95f), big * F(rnd, 0.8f, 1.2f));
                go.AddComponent<MeshFilter>().sharedMesh = ChunkMesh(rnd.Next(6));
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = mat;
                r.shadowCastingMode = ShadowCastingMode.On;
            }
        }

        private static readonly Mesh[] s_chunks = new Mesh[6];
        /// <summary>B329: the broken block mesh for rubble of a fallen piece.</summary>
        internal static Mesh RubbleMesh(int k) => ChunkMesh(Mathf.Clamp(k, 0, 5));

        /// <summary>A broken block: a cube with its corners pushed about, flat-shaded.</summary>
        private static Mesh ChunkMesh(int k)
        {
            if (s_chunks[k] != null) return s_chunks[k];
            var rnd = new System.Random(911 + k * 37);
            var c = new Vector3[8];
            for (int i = 0; i < 8; i++)
                c[i] = new Vector3(((i & 1) == 0 ? -0.5f : 0.5f) * F(rnd, 0.65f, 1.1f), ((i & 2) == 0 ? -0.5f : 0.5f) * F(rnd, 0.6f, 1.05f), ((i & 4) == 0 ? -0.5f : 0.5f) * F(rnd, 0.65f, 1.1f));
            int[][] faces = { new[] { 0, 2, 3, 1 }, new[] { 4, 5, 7, 6 }, new[] { 0, 1, 5, 4 }, new[] { 2, 6, 7, 3 }, new[] { 0, 4, 6, 2 }, new[] { 1, 3, 7, 5 } };
            var v = new List<Vector3>();
            var t = new List<int>();
            foreach (var f in faces)
            {
                int b = v.Count;
                foreach (int i in f) v.Add(c[i]);
                t.Add(b); t.Add(b + 1); t.Add(b + 2);
                t.Add(b); t.Add(b + 2); t.Add(b + 3);
            }
            var m = new Mesh { name = "B324 chunk " + k };
            m.SetVertices(v);
            m.SetTriangles(t, 0);
            // the corners were chosen so the faces wind outwards; keep them so whatever the jitter did
            FixWinding(m);
            m.RecalculateNormals();
            var uv = new Vector2[v.Count];
            for (int i = 0; i < uv.Length; i++) uv[i] = new Vector2(v[i].x + v[i].z + 0.5f, v[i].y + 0.5f);
            m.uv = uv;
            m.RecalculateTangents();
            m.RecalculateBounds();
            s_chunks[k] = m;
            return m;
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
        private static void FixWinding(Mesh m)
        {
            var v = m.vertices;
            var t = m.triangles;
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
                Vector3 n = Vector3.Cross(b - a, c - a);
                if (Vector3.Dot(n, (a + b + c) / 3f) < 0f) { int x = t[i + 1]; t[i + 1] = t[i + 2]; t[i + 2] = x; }
            }
            m.triangles = t;
        }

        /// <summary>Steel bars of the concrete across the breach, bent outwards by whatever broke it.</summary>
        private void Rebar(float u, float cv, float rx, float ry, float inner, System.Random rnd)
        {
            if (s_cylinder == null)
            {
                var tmp = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                tmp.SetActive(false);   // never drawn, nothing hits it
                s_cylinder = tmp.GetComponent<MeshFilter>().sharedMesh;
                Destroy(tmp);
            }
            if (s_rebar == null)
            {
                var sh = Shader.Find("HDRP/Lit");
                if (sh == null) return;
                s_rebar = new Material(sh) { name = "M_LR2_B324_Rebar", hideFlags = HideFlags.DontSave };
                // rusted mild steel: brown, little metal sheen left
                s_rebar.SetColor("_BaseColor", new Color(0.34f, 0.18f, 0.10f));
                s_rebar.SetFloat("_Metallic", 0.3f);
                s_rebar.SetFloat("_Smoothness", 0.22f);
            }
            // bars run up through the block cores: across the hole from the solid wall below to the solid wall above, pushed
            // out by the blast in the middle; where the wall above is gone, or by chance, a bent stub sticks out of the edge
            int bars = rnd.Next(2, 5);
            for (int b = 0; b < bars; b++)
            {
                float bu = u + F(rnd, -0.8f, 0.8f) * rx;
                float t = F(rnd, -0.25f, 0.25f) * _thick;
                int col = Mathf.Clamp(Mathf.FloorToInt(bu / _cu), 0, _nu - 1);
                int jc = Mathf.Clamp(Mathf.FloorToInt(cv / _cv), 0, _nv - 1);
                if (S(col, jc)) continue;                                           // not in the hole here
                int jb = jc; while (jb >= 0 && !S(col, jb)) jb--;
                int jt = jc; while (jt < _nv && !S(col, jt)) jt++;
                if (jb < 0) continue;
                float v0 = (jb + 1) * _cv, v1 = jt < _nv ? jt * _cv : -1f;
                float d = F(rnd, 0.012f, 0.02f);
                Vector3 outward = -WorldAxisT * inner;
                if (v1 > 0f && rnd.NextDouble() < 0.7)
                {
                    Vector3 a = PlaneToWorld(bu, v0 - 0.08f, t), e = PlaneToWorld(bu + F(rnd, -0.05f, 0.05f), v1 + 0.08f, t);
                    float bow = F(rnd, 0.06f, 0.28f);
                    Vector3 k1 = Vector3.Lerp(a, e, F(rnd, 0.25f, 0.4f)) + outward * bow * F(rnd, 0.5f, 0.8f);
                    Vector3 k2 = Vector3.Lerp(a, e, F(rnd, 0.6f, 0.75f)) + outward * bow;
                    Bar(a, k1, d); Bar(k1, k2, d); Bar(k2, e, d);
                }
                else
                {
                    bool fromTop = v1 > 0f && rnd.Next(2) == 0;
                    float at = fromTop ? v1 + 0.08f : v0 - 0.08f, dirV = fromTop ? -1f : 1f;
                    float len = F(rnd, 0.15f, 0.42f);
                    Vector3 a = PlaneToWorld(bu, at, t);
                    Vector3 k = PlaneToWorld(bu, at + dirV * (0.08f + len * 0.4f), t);
                    Vector3 e = k + (Vector3.up * dirV * F(rnd, 0.2f, 0.7f) + outward * F(rnd, 0.4f, 1f) + WorldAxisL * F(rnd, -0.4f, 0.4f)).normalized * len;
                    Bar(a, k, d); Bar(k, e, d);
                }
            }
        }

        private void Bar(Vector3 a, Vector3 b, float d)
        {
            Vector3 dv = b - a;
            if (dv.sqrMagnitude < 1e-6f) return;
            var go = new GameObject("B324 rebar") { layer = LR2Layers.Debris };
            go.transform.SetParent(transform.parent, true);
            go.transform.SetPositionAndRotation((a + b) * 0.5f, Quaternion.FromToRotation(Vector3.up, dv.normalized));
            go.transform.localScale = new Vector3(d, dv.magnitude * 0.5f, d);
            go.AddComponent<MeshFilter>().sharedMesh = s_cylinder;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = s_rebar;
            r.shadowCastingMode = ShadowCastingMode.On;
        }

        // ------------------------------------------------------------------------------------------------ shot holes

        internal void OnBulletHit(Vector3 point, Vector3 normal, Vector3 dir, SurfaceType surface, Combatant by = null)
        {
            _cause = null;   // the rows of the log name nobody for rounds
            _lastBy = by;
            Vector2 p = PlanePoint(transform, _lenZ, point);
            // B329: a building's wall (not an outer wall) has no cap on its holes; they widen with every hit at their edge and join
            bool grow = Building && CollapseOn;
            if (grow) _lastShotNormal = normal;
            if (dir.sqrMagnitude > 1e-6f) SetThrough(dir);
            _dustOn = LR2WallDust.Enabled;
            HitWall(p, point, normal, dir, surface, grow);
            _dustOn = false;
        }

        private void HitWall(Vector2 p, Vector3 point, Vector3 normal, Vector3 dir, SurfaceType surface, bool grow)
        {
            if (_sheets != null && BoardHit(p, point, normal, dir)) return;      // B424
            // where they shoot: the chunk under the hit counts it, and one at a free edge breaks off when it has had enough
            if (grow && ChunksOn && ChunkHit(p, dir)) { _supportDue = true; _supportBy = null; }
            for (int h = 0; h < _holes.Count; h++)
            {
                var hole = _holes[h];
                if (Vector2.Distance(p, hole.c) > hole.r + 0.10f) continue;
                float limit = grow ? 2.6f : MaxHoleRadius;
                if (hole.r < limit)
                {
                    hole.r = Mathf.Min(limit, hole.r + (grow ? Grow(hole.r) : 0.018f));
                    _holes[h] = hole;
                    if (_jagged) CarveFacets(hole.c, hole.r, hole.seed, hole.c, grow ? 99f : MaxHoleRadius);
                    else Carve(hole.c, hole.r, hole.seed, hole.c, grow ? hole.r + 0.05f : MaxHoleRadius);
                    if (grow && hole.r > BiggestHole) BiggestHole = hole.r;
                }
                if (_jagged) FacetHit(p, hole.c, grow ? hole.r + 0.25f : MaxHoleRadius - FacetSize * 0.4f);
                else Carve(p, 0.035f, hole.seed + 7, hole.c, grow ? hole.r + 0.12f : MaxHoleRadius);
                Opened(PlaneToWorld(hole.c.x, hole.c.y, 0f), hole.r, point, normal, dir, false);
                NetHoleAt(hole.c, hole.r, NetHoleKind.Wider);
                if (grow) { _supportDue = true; _supportBy = null; }
                return;
            }
            // close to a hole but not at its edge: wall that must stay, so holes never join into a gap a soldier fits through
            if (!grow && (_holes.Count >= MaxShotHoles || TooCloseToHole(p))) return;
            float now = Time.time;
            _hits.RemoveAll(x => now - x.z > HitMemorySeconds);
            _hits.Add(new Vector3(p.x, p.y, now));
            if (Cluster(_hits, p, out Vector2 centre, HitsToOpen(surface, _thick)) && !TooCloseToHole(centre)) OpenShotHole(centre, point, normal, dir);
        }

        private bool TooCloseToHole(Vector2 p)
        {
            foreach (var hole in _holes) if (Vector2.Distance(p, hole.c) < MinHoleGap) return true;
            return false;
        }

        internal void OpenShotHole(Vector2 centre, Vector3 point, Vector3 normal, Vector3 dir)
        {
            var hole = new Hole { c = centre, r = 0.06f, seed = WallBreach.StableHash(name) ^ (_holes.Count * 7919) };
            _holes.Add(hole);
            if (dir.sqrMagnitude > 1e-6f) SetThrough(dir);
            bool was = _dustOn;
            _dustOn = LR2WallDust.Enabled;
            if (_sheets != null && BreakBoard(hole.c)) { }
            else if (_jagged) CarveFacets(hole.c, hole.r, hole.seed, hole.c, MaxHoleRadius);
            else Carve(hole.c, hole.r, hole.seed, hole.c, MaxHoleRadius);
            _dustOn = was;
            // the hole is at least as wide as the facet that went
            BiggestHole = Mathf.Max(BiggestHole, _jagged ? Mathf.Max(hole.r, FacetSize * 0.5f) : hole.r);
            WallBreach.HolesOpened++;
            LogHole(PlaneToWorld(centre.x, centre.y, 0f), hole.r, "src=bullet");
            NetHoleAt(centre, hole.r, NetHoleKind.Shots);
            Opened(PlaneToWorld(centre.x, centre.y, 0f), hole.r, point, normal, dir, true);
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
        private void Carve(Vector2 c, float r, int seed, Vector2 limitC, float limitR)
        {
            float s = (seed & 1023) * 0.613f;
            int i0 = Mathf.Max(0, Mathf.FloorToInt((c.x - r * 1.3f) / _cu)), i1 = Mathf.Min(_nu - 1, Mathf.CeilToInt((c.x + r * 1.3f) / _cu));
            int j0 = Mathf.Max(0, Mathf.FloorToInt((c.y - r * 1.3f) / _cv)), j1 = Mathf.Min(_nv - 1, Mathf.CeilToInt((c.y + r * 1.3f) / _cv));
            for (int i = i0; i <= i1; i++)
                for (int j = j0; j <= j1; j++)
                {
                    if (!_solid[j * _nu + i]) continue;   // B329: big holes are carved again on every hit at their edge
                    Vector2 q = new Vector2((i + 0.5f) * _cu, (j + 0.5f) * _cv);
                    Vector2 d = q - c;
                    float ang = Mathf.Atan2(d.y, d.x);
                    float reach = r * (0.78f + 0.44f * Mathf.PerlinNoise(s + Mathf.Cos(ang) * 1.3f + 5f, s * 0.3f + Mathf.Sin(ang) * 1.3f + 5f))
                                  + (Hash01(i, j, seed) - 0.5f) * 0.6f * _cu;
                    if (d.magnitude <= reach && (q - limitC).magnitude <= limitR) SetEmpty(i, j);
                }
        }

        private void Opened(Vector3 centre, float r, Vector3 point, Vector3 normal, Vector3 dir, bool first)
        {
            ImpactSystem.ClearDecalsNear(centre, r + 0.06f, WorldAxisT, _thick * 0.5f + 0.25f);
            if (!first || LR2WallDust.Enabled) return;    // B352: what left the wall makes the dust (FlushDust)
            // dust out of the far side
            Vector3 t = WorldAxisT;
            float through = Mathf.Abs(Vector3.Dot(dir.normalized, t));
            Vector3 far = point + dir.normalized * (_thick / Mathf.Max(0.3f, through));
            ImpactSystem.SpawnBulletImpact(far, -normal, dir, _surface, true, null, false);
        }

        // ------------------------------------------------------------------------------------------------ meshes

        private void LateUpdate()
        {
            PathsLate();      // has a mark of its own
            long from = LR2.Core.LR2HitchLog.Begin;
            if (_dustCells.Count > 0) FlushDust();
            LR2.Core.LR2HitchLog.Took("wall dust", from);
            from = LR2.Core.LR2HitchLog.Begin;
            if (Building) { if (NetWorld.Shows) ShowLate(); else CollapseLate(); }
            LR2.Core.LR2HitchLog.Took("wall support", from);
            if (Bricked) { BricksLate(); return; }
            // cells that had to wait for the 0.08 s spacing and have no rebuild coming
            if (!_anyDirty && _gone != null && _gone.Count > 0 && Time.time >= _nextCellsLog) FlushCells();
            if (!_anyDirty || Time.time < _nextRebuild) { SkinLater(); return; }
            from = LR2.Core.LR2HitchLog.Begin;
            RebuildDirty();
            LR2.Core.LR2HitchLog.Took("wall mesh", from);
            _nextRebuild = Time.time + 0.08f;
        }

        public void RebuildAll()
        {
            for (int k = 0; k < _segs.Length; k++) _segs[k].dirty = true;
            _skinStale = true;
            RebuildDirty();
        }

        private void RebuildDirty()
        {
            if (Bricked) return;       // drawn when its row is out (BricksLate)
            if (_jagged || _dressed) SkinStepNow();
            _anyDirty = false;
            for (int k = 0; k < _segs.Length; k++)
            {
                if (!_segs[k].dirty) continue;
                var seg = _segs[k];
                seg.dirty = false;
                seg.skin = false;
                _segs[k] = seg;
                PutMesh(k, TakeStanding(k) ?? BuildSegment(seg.c0, seg.c1));
            }
            if (_stubs.Count > 0) PruneStubs();
            SayRedrawn();      // WallBreach.Detail.cs
            if (_gone != null && _gone.Count > 0 && Time.time >= _nextCellsLog) FlushCells();
        }

        private readonly List<Vector3> _v = new List<Vector3>();
        private readonly List<Vector3> _n = new List<Vector3>();
        private readonly List<Vector2> _uv = new List<Vector2>();
        private readonly List<Vector4> _tan = new List<Vector4>();
        private readonly List<int> _t = new List<int>();
        private readonly Dictionary<long, int> _open = new Dictionary<long, int>(32);
        private readonly HashSet<long> _runs = new HashSet<long>();
        private readonly List<long> _closing = new List<long>(32);

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
        private Mesh BuildSegment(int c0, int c1, int r0 = 0, int r1 = -1, bool piece = false)
        {
            int row0 = Mathf.Max(0, r0);
            int row1 = r1 < 0 ? _nv : Mathf.Min(_nv, r1);
            // a dressed wall's cells stay squares (its collider); what falls out of it is only drawn and boxed, so it is broken too
            if (_jagged || piece && _dressed) return BuildJagged(c0, c1, row0, row1, piece);
            _v.Clear(); _n.Clear(); _uv.Clear(); _tan.Clear(); _t.Clear();
            _open.Clear(); _runs.Clear(); _closing.Clear();
            float h = _thick * 0.5f;

            // the two big faces: runs of solid cells, merged upwards while the same run repeats
            for (int j = row0; j <= row1; j++)
            {
                _runs.Clear();
                if (j < row1)
                {
                    int i = c0;
                    while (i < c1)
                    {
                        if (!S(i, j) || IsCrown(i, j)) { i++; continue; }
                        int a = i;
                        while (i < c1 && S(i, j) && !IsCrown(i, j)) i++;
                        _runs.Add(((long)a << 20) | (long)i);
                    }
                }
                _closing.Clear();
                foreach (var kv in _open) if (!_runs.Contains(kv.Key)) _closing.Add(kv.Key);
                foreach (var key in _closing)
                {
                    int a = (int)(key >> 20), b = (int)(key & 0xFFFFF), j0 = _open[key];
                    float u0 = a * _cu, u1 = b * _cu, v0 = j0 * _cv, v1 = j * _cv;
                    Quad(Unit(u0, v0, h), Unit(u0, v1, h), Unit(u1, v1, h), Unit(u1, v0, h), UnitDir(2), 2, +1);
                    Quad(Unit(u0, v0, -h), Unit(u0, v1, -h), Unit(u1, v1, -h), Unit(u1, v0, -h), -UnitDir(2), 2, -1);
                    _open.Remove(key);
                }
                foreach (var key in _runs) if (!_open.ContainsKey(key)) _open[key] = j;
            }

            // the top cells: up to the broken top's line on both faces, a sloped top between them
            if (_crown != null)
                for (int i = c0; i < c1; i++)
                {
                    int c = CrownOf(i);
                    if (c < row0 || c >= row1) continue;
                    float u0 = i * _cu, u1 = (i + 1) * _cu, v0 = c * _cv, hl = BoundaryTop(i), hr = BoundaryTop(i + 1);
                    Quad(Unit(u0, v0, h), Unit(u0, hl, h), Unit(u1, hr, h), Unit(u1, v0, h), UnitDir(2), 2, +1);
                    Quad(Unit(u0, v0, -h), Unit(u0, hl, -h), Unit(u1, hr, -h), Unit(u1, v0, -h), -UnitDir(2), 2, -1);
                    // the normal in the wall's unit space: the slope's normal in metres, scaled by the box (normals are drawn
                    // with the inverse of the scale)
                    Vector3 sn = (UnitDir(0) * (-(hr - hl) * _len) + Vector3.up * (_cu * _height)).normalized;
                    Quad(Unit(u0, hl, -h), Unit(u0, hl, h), Unit(u1, hr, h), Unit(u1, hr, -h), sn, 1, 1);
                }

            // tops and bottoms of solid cells next to empty ones
            for (int j = row0; j < row1; j++)
            {
                RowFaces(c0, c1, j, true, h);
                if (j > 0) RowFaces(c0, c1, j, false, h);
            }
            // the sides along the length: at a hole's edge or the wall's end
            for (int i = c0; i < c1; i++)
            {
                ColumnFaces(i, -1, h, row0, row1);
                ColumnFaces(i, +1, h, row0, row1);
            }

            var m = new Mesh();
            if (_v.Count > 65000) m.indexFormat = IndexFormat.UInt32;
            m.SetVertices(_v);
            m.SetNormals(_n);
            m.SetUVs(0, _uv);
            m.SetTangents(_tan);
            m.SetTriangles(_t, 0);
            m.RecalculateBounds();
            return m;
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
        private void RowFaces(int c0, int c1, int j, bool up, float h)
        {
            int jn = up ? j + 1 : j - 1;
            float v = up ? (j + 1) * _cv : j * _cv;
            int i = c0;
            while (i < c1)
            {
                if (!Faces(i, j, jn, up)) { i++; continue; }
                int a = i;
                while (i < c1 && Faces(i, j, jn, up)) i++;
                float u0 = a * _cu, u1 = i * _cu;
                Vector3 n = up ? Vector3.up : Vector3.down;
                Quad(Unit(u0, v, -h), Unit(u0, v, h), Unit(u1, v, h), Unit(u1, v, -h), n, 1, up ? 1 : -1);
            }
        }

        /// <summary>A flat top or bottom face: a solid cell with an empty one above or below; top cells have their own sloped top.</summary>
        private bool Faces(int i, int j, int jn, bool up) => S(i, j) && !S(i, jn) && !(up && IsCrown(i, j));

        private readonly List<Vector2> _ivOwn = new List<Vector2>(), _ivNext = new List<Vector2>();

        /// <summary>The solid stretches of column x at one of its side edges, bottom to top; its top cell reaches up to <paramref name="top"/>.</summary>
        private void Stretches(int x, float top, List<Vector2> into, int row0, int row1)
        {
            into.Clear();
            if (x < 0 || x >= _nu) return;
            int c = CrownOf(x);
            int end = c >= 0 ? Mathf.Min(c, row1) : row1;
            int j = row0;
            while (j < end)
            {
                if (!S(x, j)) { j++; continue; }
                int a = j;
                while (j < end && S(x, j)) j++;
                into.Add(new Vector2(a * _cv, j * _cv));
            }
            if (c < row0 || c >= row1) return;
            float lo = c * _cv;
            if (into.Count > 0 && Mathf.Abs(into[into.Count - 1].y - lo) < 1e-5f) into[into.Count - 1] = new Vector2(into[into.Count - 1].x, top);
            else into.Add(new Vector2(lo, top));
        }

        /// <summary>The side faces of column i towards column i + side: where it is solid and the other column is not.</summary>
        private void ColumnFaces(int i, int side, float h, int row0, int row1)
        {
            int edge = side < 0 ? i : i + 1;
            float u = edge * _cu, top = BoundaryTop(edge);
            Stretches(i, top, _ivOwn, row0, row1);
            Stretches(i + side, top, _ivNext, row0, row1);
            Vector3 n = UnitDir(0) * side;
            foreach (var a in _ivOwn)
            {
                float lo = a.x;
                foreach (var q in _ivNext)
                {
                    if (q.y <= lo) continue;
                    if (q.x >= a.y) break;
                    if (q.x > lo) SideQuad(u, lo, Mathf.Min(q.x, a.y), h, n, side);
                    lo = Mathf.Max(lo, q.y);
                    if (lo >= a.y) break;
                }
                if (lo < a.y) SideQuad(u, lo, a.y, h, n, side);
            }
        }

        private void SideQuad(float u, float v0, float v1, float h, Vector3 n, int side)
        {
            if (v1 - v0 < 1e-4f) return;
            Quad(Unit(u, v0, -h), Unit(u, v1, -h), Unit(u, v1, h), Unit(u, v0, h), n, 0, side);
        }

        /// <summary>One quad, wound to face <paramref name="n"/>; texture coordinates 0..1 over the face, as the map builder's.</summary>
        private void Quad(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 n, int axis, int sign)
        {
            int b = _v.Count;
            _v.Add(p0); _v.Add(p1); _v.Add(p2); _v.Add(p3);
            Vector3 tanDir, bitanDir;
            if (axis == 2) { tanDir = UnitDir(0) * sign; bitanDir = Vector3.up; }
            else if (axis == 1)
            {
                Vector3 u0Dir = UnitDir(0);
                tanDir = u0Dir - n * Vector3.Dot(u0Dir, n);
                tanDir = tanDir.sqrMagnitude > 1e-8f ? tanDir.normalized : u0Dir;
                bitanDir = UnitDir(2) * (-sign);
            }
            else { tanDir = UnitDir(2) * (-sign); bitanDir = Vector3.up; }
            Vector4 tan = new Vector4(tanDir.x, tanDir.y, tanDir.z, Vector3.Dot(Vector3.Cross(n, tanDir), bitanDir) >= 0f ? 1f : -1f);
            for (int k = 0; k < 4; k++) { _n.Add(n); _tan.Add(tan); }
            AddUv(p0, axis, sign); AddUv(p1, axis, sign); AddUv(p2, axis, sign); AddUv(p3, axis, sign);
            // Unity draws a triangle seen from the side its cross product points to
            if (Vector3.Dot(Vector3.Cross(p1 - p0, p2 - p0), n) >= 0f)
            {
                _t.Add(b); _t.Add(b + 1); _t.Add(b + 2);
                _t.Add(b); _t.Add(b + 2); _t.Add(b + 3);
            }
            else
            {
                _t.Add(b); _t.Add(b + 2); _t.Add(b + 1);
                _t.Add(b); _t.Add(b + 3); _t.Add(b + 2);
            }
        }

        private void AddUv(Vector3 p, int axis, int sign)
        {
            // unit coordinates along (length, up, thickness)
            float a = _lenZ ? p.z : p.x, b = p.y, c = _lenZ ? p.x : p.z;
            switch (axis)
            {
                case 2: _uv.Add(new Vector2(sign > 0 ? a + 0.5f : 0.5f - a, b + 0.5f)); break;
                case 1: _uv.Add(new Vector2(a + 0.5f, sign > 0 ? 0.5f - c : c + 0.5f)); break;
                default: _uv.Add(new Vector2(sign > 0 ? 0.5f - c : c + 0.5f, b + 0.5f)); break;
            }
        }
    }
}
