using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    /// <summary>
    /// B424 (user 12-29: "Some of the walls in all the maps, should have tin walls, or wood walls, and shooting through them should poke a
    /// hole, where light would come as godrays, through fog and smoke."). The walls of <c>LR2SheetWalls.Data</c> are drawn at map load as
    /// corrugated tin or boards (two skins on the faces of the wall's box). Rounds and grenade fragments pass through and cut real openings
    /// in the drawn skins; the light through them is <see cref="LR2HoleLight"/>. Colliders are untouched, so paths, spawns and what bots
    /// see do not change. Live play and network matches; <c>-lr2Sheets</c> in scripted runs, <c>-lr2NoSheets</c> off.
    /// </summary>
    public static partial class LR2SheetWalls
    {
        public static bool Enabled => !LR2RunFlags.HasFlag("-lr2NoSheets")
            // a network match whose lobby switched breakable walls off has no holes to agree on: the walls stay as they were
            && (LR2.Net.NetGame.Instance != null ? NetWorld.On
                : !LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2Sheets") || LR2RunFlags.HasFlag("-lr2SheetCheck"));

        /// <summary>Holes are made here: on the server of a network match, else unless a replay runs. A killcam replays pictures only; the
        /// rounds that fly meanwhile are the live ones and leave their holes (it shows them only up to its own moment, <see cref="ShowUntil"/>).</summary>
        private static bool Makes => LR2.Net.NetGame.Instance != null ? NetWorld.Decides : !TelemetryMatchReplayer.IsPlaying;

        public const int MaxPerPanel = 250, MaxHoles = 1500;
        public const byte Bullet = 0, Fragment = 1, Dent = 2;

        public sealed class Hole
        {
            public int panel;
            public float u, v, du, dv, r;   // (u, v) on the entry skin, (du, dv) to where the line leaves the other one, radius of the entry
            public sbyte face;              // the skin it went in through: +1 or -1 along the wall's thickness
            public byte kind;
            public int seed;
            internal float su, sv;          // where the line meets the sheet
            internal int order;
            internal float born;             // Time.time when it was made
            internal LR2HoleLight.Lit lit;
        }

        public sealed partial class Panel
        {
            public int index;
            public string path;
            public bool wood, gone;
            public BoxCollider box;
            public bool lenZ;
            public float len, height, thick, u0, v0, u1, v1;
            public Vector3 origin, along, normal;       // origin: the wall's foot at u = 0, middle of the thickness
            public readonly List<Hole> holes = new List<Hole>();
            public CellWall cells;
            public bool Whole => u0 <= 0.01f && v0 <= 0.01f && u1 >= len - 0.01f && v1 >= height - 0.01f;
            public Vector3 At(float u, float v, float t) => origin + along * u + Vector3.up * v + normal * t;
            public Vector3 Centre => At((u0 + u1) * 0.5f, (v0 + v1) * 0.5f, 0f);
        }

        public static readonly List<Panel> Panels = new List<Panel>(40);
        private static readonly Dictionary<Collider, List<Panel>> s_by = new Dictionary<Collider, List<Panel>>();
        public static int HoleCount { get; private set; }
        private static int s_order;
        public static string Last { get; private set; } = "";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { Panels.Clear(); s_by.Clear(); HoleCount = 0; s_order = 0; s_until = float.PositiveInfinity; s_tin = s_woodMat = s_timber = s_painted = s_soot = s_tinHole = s_woodHole = null; }

        /// <summary>Called by <see cref="WallBreach"/> when a map is loaded, after the outer walls got their breaches.</summary>
        internal static void OnLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Single) { Panels.Clear(); s_by.Clear(); HoleCount = 0; s_until = float.PositiveInfinity; }
            LR2SheetCheck.Ensure();
            if (!Enabled) return;
            BeginHolePictures();
            if (!scene.name.StartsWith("LR2_")) return;
            if (City.LR2City.Key(scene) == City.CityPlan.SceneName) { InCity(scene); return; }     // B426
            var clock = System.Diagnostics.Stopwatch.StartNew();
            MakeMs = PutMs = 0;
            string map = scene.name.Substring(4);
            Dictionary<string, BoxCollider> boxes = null;
            int rows = 0, missing = 0;
            Took = 0; TookWhat = "";
            foreach (var raw in Table.Split('\n'))
            {
                var p = raw.Trim().Split('|');
                if (p.Length < 7 || p[0] != map) continue;
                if (boxes == null)
                {
                    boxes = new Dictionary<string, BoxCollider>();
                    foreach (var root in scene.GetRootGameObjects())
                        foreach (var b in root.GetComponentsInChildren<BoxCollider>(false)) boxes[WallBreach.PathOf(b.transform, true)] = b;
                }
                rows++;
                if (!boxes.TryGetValue(p[1], out var box) || !CellWall.IsWallShape(box.transform, box, out bool lenZ) || box.GetComponent<MeshRenderer>() == null)
                {
                    missing++;
                    Debug.LogWarning("[LR2] SHEET no wall " + p[1]);
                    continue;
                }
                // a thing that breaks by itself (a barricade that takes damage) would leave its sheet standing in the air
                if (box.GetComponentInParent<IDamageable>() != null) { missing++; Debug.LogWarning("[LR2] SHEET breaks by itself, left as it is: " + p[1]); continue; }
                try { Add(scene, box, lenZ, p[1], p[2] == "w", F(p[3]), F(p[4]), F(p[5]), F(p[6])); }
                catch (System.Exception e) { Debug.LogException(e); }
            }
            if (rows == 0) return;
            LR2HoleLight.Ensure(scene);
            LR2SheetCheck.Ensure();
            LR2SheetHost.Ensure(scene);
            Last = $"{map}: {Panels.Count} panels of {rows} rows, {missing} missing, {clock.Elapsed.TotalMilliseconds:F0} ms (pictures {Took:F0}: {TookWhat}, squares {MakeMs:F0}, upload {PutMs:F0})";
            Debug.Log("[LR2] SHEET " + Last);
        }

        private static double Took; private static string TookWhat = "";
        private static float F(string s) => float.Parse(s, CultureInfo.InvariantCulture);

        private static void Add(Scene scene, BoxCollider box, bool lenZ, string path, bool wood, float u0, float v0, float u1, float v1)
        {
            var t = box.transform;
            Vector3 s = t.lossyScale;
            var p = new Panel
            {
                index = Panels.Count, path = path, wood = wood, box = box, lenZ = lenZ,
                len = lenZ ? s.z : s.x, thick = lenZ ? s.x : s.z, height = s.y,
                along = (lenZ ? t.forward : t.right).normalized, normal = (lenZ ? t.right : t.forward).normalized
            };
            p.origin = t.position - p.along * p.len * 0.5f - Vector3.up * p.height * 0.5f;
            p.u0 = Mathf.Max(0f, u0); p.v0 = Mathf.Max(0f, v0); p.u1 = Mathf.Min(p.len, u1); p.v1 = Mathf.Min(p.height, v1);
            if (p.u1 - p.u0 < 0.3f || p.v1 - p.v0 < 0.3f) return;
            Panels.Add(p);
            if (!s_by.TryGetValue(box, out var list)) s_by[box] = list = new List<Panel>(1);
            list.Add(p);
            p.cells = box.GetComponent<CellWall>();
            p.Build(scene);
            var mr = box.GetComponent<MeshRenderer>();
            if (p.cells != null) p.cells.SheetOver(p);
            else mr.enabled = false;
        }

        /// <summary>Whether a face of something (its middle, its outward normal, its run) has a tin or plank panel on it: nothing is painted or
        /// stuck there, it would lie over the holes.</summary>
        internal static bool Covers(Vector3 mid, Vector3 normal, Vector3 right, float wide, float bottom, float top)
        {
            foreach (var p in Panels)
            {
                if (Mathf.Abs(Vector3.Dot(normal, p.normal)) < 0.9f) continue;
                Vector3 d = mid - p.origin;
                if (Mathf.Abs(Vector3.Dot(d, p.normal)) > p.thick * 0.5f + 0.25f) continue;
                float u = Vector3.Dot(d, p.along), half = wide * 0.5f * Mathf.Abs(Vector3.Dot(right, p.along));
                if (Mathf.Min(u + half, p.u1) - Mathf.Max(u - half, p.u0) < 0.05f) continue;
                if (Mathf.Min(top, p.origin.y + p.v1) - Mathf.Max(bottom, p.origin.y + p.v0) < 0.05f) continue;
                return true;
            }
            return false;
        }

        /// <summary>Whether a thing made of these points (in the world) would stand or hang in front of a panel: three or more of them close
        /// before a face, above the height of what lies at its foot and below its head.</summary>
        internal static bool Hides(List<Vector3> points, List<int> corners)
        {
            foreach (var p in Panels)
            {
                int n = 0;
                float near = p.thick * 0.5f + 0.35f, low = p.v0 + 0.35f, high = p.v1 - 0.06f;
                // points in and on the triangles: a long beam has corners only at its ends
                for (int i = 0; i + 2 < corners.Count; i += 3)
                for (int k = 0; k < 10; k++)
                {
                    float a = k % 4 / 3f, b = Mathf.Min(1f - a, k / 4 * 0.5f);
                    Vector3 q = points[corners[i]];
                    Vector3 d = q + (points[corners[i + 1]] - q) * a + (points[corners[i + 2]] - q) * b - p.origin;
                    if (d.y < low || d.y > high) continue;
                    float u = Vector3.Dot(d, p.along);
                    if (u < p.u0 + 0.03f || u > p.u1 - 0.03f || Mathf.Abs(Vector3.Dot(d, p.normal)) > near) continue;
                    if (++n >= 8) return true;
                }
            }
            return false;
        }

        /// <summary>A wall of the table became breakable during play: its cells are drawn round the panels from here on.</summary>
        internal static List<Panel> Over(BoxCollider box) => box != null && s_by.TryGetValue(box, out var l) ? l : null;

        /// <summary>The panel of boards at a point (metres along, metres up) of a wall, or null.</summary>
        internal static Panel BoardsAt(BoxCollider box, Vector2 at)
        {
            var list = Over(box);
            if (list != null) foreach (var p in list) if (p.wood && at.x > p.u0 && at.x < p.u1 && at.y > p.v0 && at.y < p.v1) return p;
            return null;
        }

        internal static void Became(CellWall wall, BoxCollider box)
        {
            var list = Over(box);
            if (list == null) return;
            foreach (var p in list) { p.cells = wall; p.DropSurround(); wall.SheetOver(p); }
        }

        /// <summary>Cells of a wall under a panel left or came back.</summary>
        internal static void CellsChanged(Panel p, float u, float v) => p.TouchCells(u, v);
        internal static void CellsChangedAll(Panel p) { p.FrameAgain(); p.Touch(p.u0, p.v0, p.u1, p.v1); }

        private static List<Panel> Of(Collider col)
        {
            if (col == null) return null;
            if (s_by.TryGetValue(col, out var list)) return list;
            if (WallBreach.Owners.TryGetValue(col, out var wall) && wall != null && wall.TryGetComponent(out BoxCollider box) && s_by.TryGetValue(box, out list)) return list;
            return null;
        }

        /// <summary>The panel at a point of a wall's face, and the point moved in to its sheet; null (and the point as it was) elsewhere.</summary>
        internal static Panel SheetAt(Collider col, ref Vector3 point, Vector3 faces)
        {
            var p = PanelAt(col, point);
            if (p == null || Mathf.Abs(Vector3.Dot(faces, p.normal)) < 0.7f) return null;
            Vector3 d = point - p.origin;
            point = p.Surface(Vector3.Dot(d, p.along), d.y, Vector3.Dot(faces, p.normal) > 0f ? 1 : -1, 0f);
            return p;
        }

        internal static Panel PanelAt(Collider col, Vector3 point)
        {
            var list = Of(col);
            if (list == null) return null;
            foreach (var p in list)
            {
                Vector3 d = point - p.origin;
                float u = Vector3.Dot(d, p.along);
                if (u >= p.u0 && u <= p.u1 && d.y >= p.v0 && d.y <= p.v1) return p;
            }
            return null;
        }

        /// <summary>
        /// A round struck <paramref name="col"/> at <paramref name="hit"/>. True inside a panel: it goes through (the caller spends the
        /// penetration), and where holes are made here one is left in both skins.
        /// </summary>
        public static bool TryPierce(Collider col, in RaycastHit hit, Vector3 dir, Combatant by, float radius, out Vector3 at, out Vector3 exit, out SurfaceType surface)
        {
            at = exit = default; surface = SurfaceType.Metal;
            if (Panels.Count == 0) return false;
            var list = Of(col);
            if (list == null) return false;
            foreach (var p in list)
            {
                Vector3 d = hit.point - p.origin;
                float u = Vector3.Dot(d, p.along), v = d.y;
                if (u < p.u0 || u > p.u1 || v < p.v0 || v > p.v1) continue;
                float dn = Vector3.Dot(dir, p.normal);
                if (Mathf.Abs(dn) < 0.08f) continue;                                             // grazing, or into the wall's end
                if (Mathf.Abs(Vector3.Dot(hit.normal, p.normal)) < 0.7f) continue;
                surface = p.wood ? SurfaceType.Wood : SurfaceType.Metal;
                p.Struck(hit.point, dir, out at, out exit);
                if (Makes) MakeHole(p, hit.point, dir, radius, Bullet, by);
                return true;
            }
            return false;
        }

        /// <summary>Where the line meets the two skins, and the hole there.</summary>
        private static Hole MakeHole(Panel p, Vector3 point, Vector3 dir, float radius, byte kind, Combatant by)
        {
            float dn = Vector3.Dot(dir, p.normal);
            if (Mathf.Abs(dn) < 0.08f) return null;
            bool dent = kind == Dent;
            sbyte face = (sbyte)(dn < 0f ? 1 : -1);
            float t = face * p.SkinAt;
            float k = (t - Vector3.Dot(point - p.origin, p.normal)) / dn;
            Vector3 a = point + dir * k - p.origin;
            float run = 2f * p.SkinAt / Mathf.Abs(dn);
            float du = Mathf.Clamp(Vector3.Dot(dir, p.along) * run, -1f, 1f), dv = Mathf.Clamp(dir.y * run, -1f, 1f);
            // on the wall (a slanted line can meet the other skin past its end) and in the steps the network message carries, so every PC
            // holds the same numbers
            var h = new Hole { panel = p.index, u = Mm(Mathf.Clamp(Vector3.Dot(a, p.along), 0f, p.len)), v = Mm(Mathf.Clamp(a.y, 0f, p.height)),
                du = dent ? 0f : Mm(du), dv = dent ? 0f : Mm(dv), face = face, r = Mathf.RoundToInt(radius * 10000f) * 0.0001f, kind = kind };
            Put(h);
            NetSend(h);
            Log(h, by);
            return h;
        }

        private static float Mm(float x) => Mathf.RoundToInt(x * 1000f) * 0.001f;

        /// <summary>Entry radius by what was fired: 9 mm and 7.62 leave 11 mm across, 5.45 and 5.56 9 mm.</summary>
        public static float RadiusFor(WeaponRadius w) => w == WeaponRadius.Rifle ? 0.0046f : 0.0056f;
        public enum WeaponRadius { Pistol, Rifle, Heavy }

        public static float RadiusFor(LR2.Weapons.WeaponDefinition def)
        {
            if (def == null) return RadiusFor(WeaponRadius.Rifle);
            string n = def.shortName ?? "";
            float nom = def.DamageAtDistance(5f);
            return RadiusFor(def.name.Contains("Pistol") || n.Contains("P9") || n.Contains("G17") || n.Contains("1911") ? WeaponRadius.Pistol : nom >= 38f ? WeaponRadius.Heavy : WeaponRadius.Rifle);
        }

        /// <summary>A hole into the lists, and everything that shows it.</summary>
        private static void Put(Hole h)
        {
            if (h.panel < 0 || h.panel >= Panels.Count) return;
            var p = Panels[h.panel];
            h.seed = (Mathf.RoundToInt(h.u * 1000f) * 73856093) ^ (Mathf.RoundToInt(h.v * 1000f) * 19349663) ^ (h.panel * 83492791);
            h.order = ++s_order;
            float f = Mathf.Clamp01((h.face * p.SkinAt - p.mid) / (2f * h.face * p.SkinAt));
            h.su = Mathf.Clamp(h.u + h.du * f, p.u0, p.u1); h.sv = Mathf.Clamp(h.v + h.dv * f, p.v0, p.v1);
            h.born = Time.time;
            if (p.holes.Count >= MaxPerPanel) Take(p, 0);
            else if (HoleCount >= MaxHoles)
            {
                Panel old = null;
                foreach (var q in Panels) if (q.holes.Count > 0 && (old == null || q.holes[0].order < old.holes[0].order)) old = q;
                if (old != null) Take(old, 0);
            }
            p.holes.Add(h);
            HoleCount++;
            p.TouchHole(h);
            if (h.kind != Dent) LR2HoleLight.Added(p, h);
        }

        private static void Take(Panel p, int i)
        {
            var h = p.holes[i];
            p.holes.RemoveAt(i);
            HoleCount--;
            p.TouchHole(h);
            LR2HoleLight.Removed(h);
        }

        /// <summary>Holes younger than this moment are not drawn: the wall as it was at the moment a killcam replays. Infinity: all.</summary>
        private static float s_until = float.PositiveInfinity;

        internal static bool Shown(Hole h) => h.born <= s_until;

        internal static void ShowUntil(float time)
        {
            if (time == s_until) return;
            foreach (var p in Panels)
                foreach (var h in p.holes)
                    if (h.born <= time != h.born <= s_until) p.TouchHole(h);
            s_until = time;
        }

        public static void Clear()
        {
            foreach (var p in Panels)
                while (p.holes.Count > 0) Take(p, p.holes.Count - 1);
        }

        // ------------------------------------------------------------------------------------------------ grenades

        private const int Rays = 60, MostFragments = 30;

        /// <summary>A grenade or a drum went off: its fragments go through the panels they reach. Deciding PC only.</summary>
        internal static void Blast(Vector3 at, Combatant by)
        {
            if (Panels.Count == 0 || !Makes) return;
            bool near = false;
            foreach (var p in Panels) near |= (p.Centre - at).sqrMagnitude < (7f + p.len) * (7f + p.len);
            if (!near) return;
            var rnd = new System.Random(Mathf.RoundToInt(at.x * 100f) * 73856093 ^ Mathf.RoundToInt(at.y * 100f) * 19349663 ^ Mathf.RoundToInt(at.z * 100f) * 83492791);
            int made = 0;
            for (int i = 0; i < Rays && made < MostFragments; i++)
            {
                float a = (float)rnd.NextDouble() * Mathf.PI * 2f, y = (float)rnd.NextDouble() * 1.4f - 0.55f;
                Vector3 dir = new Vector3(Mathf.Cos(a), y, Mathf.Sin(a)).normalized;
                if (!Physics.Raycast(at, dir, out var hit, 7f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
                var list = Of(hit.collider);
                if (list == null) continue;
                foreach (var p in list)
                {
                    Vector3 d = hit.point - p.origin;
                    float u = Vector3.Dot(d, p.along);
                    if (u < p.u0 || u > p.u1 || d.y < p.v0 || d.y > p.v1) continue;
                    float big = (float)rnd.NextDouble();
                    // mostly small, 3 to 25 mm; some only dent the tin
                    bool dent = !p.wood && rnd.Next(4) == 0;
                    if (MakeHole(p, hit.point, dir, Mathf.Lerp(0.0015f, 0.0125f, big * big * big), dent ? Dent : Fragment, by) != null) made++;
                    break;
                }
            }
        }

        // ------------------------------------------------------------------------------------------------ network, log, replay

        private static void NetSend(Hole h)
        {
            if (!NetWorld.On || !NetWorld.Decides) return;
            var w = NetWorld.Begin(NetWorld.Sheet, 0);
            Write(w, h);
            NetWorld.End();             // a player who joins later gets the holes from the panels (NetWorld.State)
        }

        internal static void Write(LR2.Net.NetWriter w, Hole h)
        {
            w.Var((uint)h.panel);
            w.U16((ushort)Mathf.RoundToInt(h.u * 1000f)); w.U16((ushort)Mathf.Max(0, Mathf.RoundToInt(h.v * 1000f)));
            w.I16((short)Mathf.RoundToInt(h.du * 1000f)); w.I16((short)Mathf.RoundToInt(h.dv * 1000f));
            w.SByte(h.face); w.Byte(h.kind); w.U16((ushort)Mathf.RoundToInt(h.r * 10000f));
        }

        internal static void NetRead(ref LR2.Net.NetReader r)
        {
            var h = new Hole { panel = (int)r.Var(), u = r.U16() * 0.001f, v = r.U16() * 0.001f, du = r.I16() * 0.001f, dv = r.I16() * 0.001f,
                face = r.SByte(), kind = r.Byte(), r = r.U16() * 0.0001f };
            if (!r.Ok || h.panel >= Panels.Count) return;
            Put(h);
            Log(h, null);
        }

        private static void Log(Hole h, Combatant by)
        {
            if (!GameEvents.WorldLogWanted) return;
            var p = Panels[h.panel];
            NetWorld.Row(new WorldLogEvent
            {
                type = "SHEET_HOLE", actor = by, position = p.At(h.u, h.v, h.face * p.SkinAt), size = h.r, item = p.path,
                extra = string.Format(CultureInfo.InvariantCulture, "p={0};u={1:0.000};v={2:0.000};du={3:0.000};dv={4:0.000};f={5};k={6}", h.panel, h.u, h.v, h.du, h.dv, h.face, h.kind)
            });
        }

        /// <summary>A SHEET_HOLE row of the match log shown again (the size is the row's).</summary>
        internal static void ReplayAdd(string extra, float radius)
        {
            float N(string key) => float.TryParse(TelemetryMatchReplayer.ExtraField(extra, key), NumberStyles.Float, CultureInfo.InvariantCulture, out float x) ? x : 0f;
            var h = new Hole { panel = (int)N("p"), u = N("u"), v = N("v"), du = N("du"), dv = N("dv"), face = (sbyte)N("f"), kind = (byte)N("k"), r = radius };
            if (h.face != 0) Put(h);
        }
    }

    /// <summary>Rebuilds what changed, a little each frame.</summary>
    internal sealed class LR2SheetHost : MonoBehaviour
    {
        private static LR2SheetHost s_it;
        public static float WorstMs, TotalMs;
        public static int Rebuilds;

        internal static void Ensure(Scene scene)
        {
            if (s_it != null) return;
            var go = new GameObject("[LR2 Sheet Walls]");
            SceneManager.MoveGameObjectToScene(go, scene);
            s_it = go.AddComponent<LR2SheetHost>();
        }

        private IEnumerator Start()
        {
            // what the map and the war dressing hang on these faces would hide the holes
            yield return new WaitForSecondsRealtime(2f);
            LR2SheetWalls.ClearDressing();
            yield return new WaitForSecondsRealtime(6f);
            LR2SheetWalls.ClearDressing();
        }

        private void LateUpdate()
        {
            LR2SheetWalls.FillHolePictures();
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            foreach (var p in LR2SheetWalls.Panels)
            {
                if (!p.Dirty || p.gone) continue;
                long a = System.Diagnostics.Stopwatch.GetTimestamp();
                p.Rebuild(1.2);
                float ms = (float)NetWorld.Ms(a);
                Rebuilds++; TotalMs += ms; WorstMs = Mathf.Max(WorstMs, ms);
                if (NetWorld.Ms(start) > 1.0) break;
            }
        }
    }
}
