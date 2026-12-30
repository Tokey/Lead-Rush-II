using System.Collections.Generic;
using LR2.AI;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using LR2.UI;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

namespace LR2.World.City
{
    /// <summary>Lane A: spawns, flags, crates, tactical points, ways down, cover points and the map picture, from <see cref="CityPlan"/>.</summary>
    public static class CityGameplay
    {
        public static void Build(CityContext c)
        {
            Physics.SyncTransforms();
            var home = CityContext.Child(c.Gameplay, "Spawns");
            var sets = home.gameObject.AddComponent<CitySpawnSet>();
            sets.team = Set(home, "Team", (CityPlan.TeamA, TeamId.Alpha), (CityPlan.TeamB, TeamId.Bravo));
            sets.back = Set(home, "TeamBack", (CityPlan.BackA, TeamId.Alpha), (CityPlan.BackB, TeamId.Bravo));
            sets.flank = Set(home, "TeamFlank", (CityPlan.FlankA, TeamId.Alpha), (CityPlan.FlankB, TeamId.Bravo));
            sets.duel = Set(home, "Duel", (CityPlan.Duel, TeamId.None));
            sets.ffa = Set(home, "FreeForAll", (CityPlan.Ffa, TeamId.None));

            var flags = CityContext.Child(c.Gameplay, "Flags");
            for (int i = 0; i < CityPlan.Flags.Length; i++)
            {
                var go = new GameObject("FlagAnchor_" + CityPlan.FlagNames[i].Replace(" ", ""));
                go.transform.SetParent(flags, false);
                go.transform.position = CityPlan.Flags[i];
                go.AddComponent<FlagAnchor>().sectorName = CityPlan.FlagNames[i];
            }

            var tac = CityContext.Child(c.Gameplay, "Tactical");
            void Tac(float x, float y, float z, TacticalPointType type, float weight)
            {
                for (int k = 0; k < 2; k++)
                {
                    var go = new GameObject("Tac_" + type);
                    go.transform.SetParent(tac, false);
                    go.transform.position = k == 0 ? new Vector3(x, y, z) : new Vector3(-x, y, -z);
                    var t = go.AddComponent<TacticalPoint>();
                    t.type = type;
                    t.weight = weight;
                }
            }
            float g = CityPlan.Kerb, f2 = CityPlan.Floor2, f3 = CityPlan.Floor3, low = CityPlan.Station;
            // A bot walks to the point with the most of 20 x weight + half a point per second nobody was there + a little luck. So the street,
            // which everybody crosses anyway, counts little, and what lies above and below it counts much (12-29: without this nobody went up).
            // It also counts 0.45 per metre north or south: with heavy points in the K blocks both teams ran past each other, one on each side
            // of the avenue (first death after 31 s). The heavy ones are therefore the crossing and the upper floors of the corner blocks.
            Tac(-16.4f, f3, -15f, TacticalPointType.Overlook, 1.1f);      // floor 3 of the corner block, over the avenue
            Tac(-17f, f3, -10.4f, TacticalPointType.Overlook, 1f);       // and over the crossing
            Tac(-28f, f3, -14f, TacticalPointType.Patrol, 0.3f);
            Tac(-16.4f, f2, -16f, TacticalPointType.Overlook, 1.25f);
            Tac(-29.5f, f2, -10.6f, TacticalPointType.Overlook, 0.9f);     // over the street and the deck stair
            Tac(-28.5f, f2, -22.5f, TacticalPointType.Patrol, 0.35f);
            Tac(-18.4f, f2, 1.4f, TacticalPointType.Overlook, 1.3f);         // broken end of the deck
            Tac(-34f, f2, -1.2f, TacticalPointType.Patrol, 0.55f);
            Tac(16.4f, f2, -20f, TacticalPointType.Overlook, 0.7f);       // the diner's upper floor
            Tac(25.5f, f2, -14.4f, TacticalPointType.Overlook, 0.55f);
            Tac(25.6f, f2, -35.5f, TacticalPointType.Overlook, 0.45f);      // the frame's block walls
            Tac(36.5f, f2, -32f, TacticalPointType.Sniper, 0.25f);
            Tac(-25f, f2, -35.6f, TacticalPointType.Overlook, 0.35f);       // the depot's upper floor
            // bots that roam widely count the distance from the centre most: something above for them too
            Tac(-39.5f, f2, -42f, TacticalPointType.Patrol, 0.25f);
            Tac(38f, f2, -44.5f, TacticalPointType.Patrol, 0.25f);
            Tac(28f, f2, -44f, TacticalPointType.Overlook, 0.25f);
            Tac(-41f, f2, 1.4f, TacticalPointType.Overlook, 0.4f);
            Tac(-11.5f, low, -25.6f, TacticalPointType.Choke, 0.85f);       // foot of the cellar way
            Tac(11.9f, low, -26.8f, TacticalPointType.Choke, 0.6f);
            Tac(0.5f, low, -10f, TacticalPointType.Patrol, 1.15f);
            Tac(-4.1f, low, -14f, TacticalPointType.Patrol, 0.6f);         // in the car
            Tac(11.9f, g, -15.5f, TacticalPointType.Choke, 0.6f);
            Tac(-21f, 0f, 0f, TacticalPointType.Choke, 0.5f);              // the lane under the deck
            Tac(-6f, 0f, -9.5f, TacticalPointType.Patrol, 0.65f);
            Tac(12f, g, -11f, TacticalPointType.Patrol, 0.6f);
            Tac(-12f, g, -24f, TacticalPointType.Patrol, 0.45f);
            Tac(0f, 0f, -30f, TacticalPointType.Patrol, 0.35f);
            Tac(25f, g, -10.5f, TacticalPointType.Patrol, 0.4f);
            Tac(23.6f, g, -20f, TacticalPointType.Patrol, 0.45f);           // inside the diner
            Tac(-39f, g, -12f, TacticalPointType.Patrol, 0.35f);
            Tac(33f, g, -20f, TacticalPointType.Patrol, 0.35f);
            Tac(28f, g, -43f, TacticalPointType.Patrol, 0.2f);
            Tac(-28f, g, -40f, TacticalPointType.Patrol, 0.2f);

            var links = CityContext.Child(c.Gameplay, "Drops");
            for (int i = 0; i + 1 < CityPlan.Drops.Length; i += 2)
            {
                var go = new GameObject("DropLink");
                go.transform.SetParent(links, false);
                var l = go.AddComponent<NavMeshLink>();
                l.startPoint = CityPlan.Drops[i];
                l.endPoint = CityPlan.Drops[i + 1];
                l.bidirectional = false;
                l.width = 1f;
            }
            // crates and grenade stations are prefabs: the bake places them (CityPlan.Crates, CityPlan.GrenadeStations), the trial borrows the
            // two crates of the Aim Lab (LR2CityHost)
        }

        private static GameObject Set(Transform home, string name, params (Vector3[] at, TeamId team)[] lists)
        {
            var t = CityContext.Child(home, name);
            foreach (var (at, team) in lists)
                foreach (var p in at)
                {
                    var go = new GameObject("Spawn_" + name + "_" + team);
                    go.transform.SetParent(t, false);
                    go.transform.SetPositionAndRotation(p + Vector3.up * 0.02f, Quaternion.Euler(0f, OpenYaw(p), 0f));
                    var s = go.AddComponent<SpawnPoint>();
                    s.team = team;
                    s.allowFreeForAll = true;
                    s.allowDrones = p.y >= 0f;
                }
            return t.gameObject;
        }

        /// <summary>Looks to where the way is open, rather to the crossing than away from it.</summary>
        private static float OpenYaw(Vector3 p)
        {
            Vector3 mid = -new Vector3(p.x, 0f, p.z).normalized;
            float best = float.MinValue, yaw = 0f;
            for (int i = 0; i < 24; i++)
            {
                Vector3 d = Quaternion.Euler(0f, i * 15f, 0f) * Vector3.forward;
                float open = Physics.Raycast(p + Vector3.up * 1.4f, d, out var hit, 14f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) ? hit.distance : 14f;
                float score = open + 5f * Vector3.Dot(d, mid);
                if (score > best) { best = score; yaw = i * 15f; }
            }
            return yaw;
        }

        /// <summary>After the nav mesh: cover points beside everything one can stand behind, as the other maps have them.</summary>
        public static int CoverPoints(CityContext c)
        {
            var home = CityContext.Child(c.Gameplay, "Cover");
            var done = new Dictionary<(int, int, int), List<Vector3>>();
            Vector3[] dirs = { Vector3.forward, Vector3.back, Vector3.left, Vector3.right, new Vector3(1, 0, 1).normalized, new Vector3(-1, 0, 1).normalized, new Vector3(1, 0, -1).normalized, new Vector3(-1, 0, -1).normalized };
            int made = 0;
            for (float x = -CityPlan.HalfX + 1f; x < CityPlan.HalfX; x += 2.2f)
                for (float z = -CityPlan.HalfZ + 1f; z < CityPlan.HalfZ; z += 2.2f)
                    foreach (float level in new[] { 0f, CityPlan.Floor2, CityPlan.Floor3, CityPlan.Station })
                    {
                        if (!NavMesh.SamplePosition(new Vector3(x, level, z), out var hit, 1.3f, NavMesh.AllAreas)) continue;
                        Vector3 p = hit.position;
                        if (Mathf.Abs(p.y - level) > 1.4f || Near(done, p)) continue;
                        foreach (var d in dirs)
                        {
                            if (!Physics.Raycast(p + Vector3.up * 0.9f, d, out var wall, 1.3f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
                            bool high = Physics.Raycast(p + Vector3.up * 1.6f, d, 1.4f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore);
                            Vector3 away = Vector3.ProjectOnPlane(-wall.normal, Vector3.up);
                            if (away.sqrMagnitude < 0.2f) continue;
                            var go = new GameObject("Cover");
                            go.transform.SetParent(home, false);
                            go.transform.SetPositionAndRotation(p, Quaternion.LookRotation(away));
                            go.AddComponent<CoverPoint>().crouchCover = !high;
                            var key = Key(p);
                            if (!done.TryGetValue(key, out var l)) done[key] = l = new List<Vector3>();
                            l.Add(p);
                            made++;
                            break;
                        }
                    }
            return made;
        }
        private static (int, int, int) Key(Vector3 p) => (Mathf.FloorToInt(p.x / 2.5f), Mathf.FloorToInt(p.y / 2.5f), Mathf.FloorToInt(p.z / 2.5f));
        private static bool Near(Dictionary<(int, int, int), List<Vector3>> all, Vector3 p)
        {
            var (a, b, c) = Key(p);
            for (int x = a - 1; x <= a + 1; x++) for (int y = b - 1; y <= b + 1; y++) for (int z = c - 1; z <= c + 1; z++)
                if (all.TryGetValue((x, y, z), out var l)) foreach (var q in l) if ((q - p).sqrMagnitude < 6f) return true;
            return false;
        }
    }

    /// <summary>Which spawns a match uses: teams start near each other, a duel in the inner part, free for all everywhere. The second line of a team
    /// opens some seconds after the start, so that nobody begins at the back. In a duel the bots' points outside the inner part go. Before MatchManager's Start.</summary>
    [DefaultExecutionOrder(-900)]
    public sealed class CitySpawnSet : MonoBehaviour
    {
        public GameObject team, back, flank, duel, ffa;
        /// <summary>The match is a duel.</summary>
        public static bool Two { get; private set; }
        private const float BackAfter = 12f, Turn = 40f;
        private bool _team, _open, _applied;
        private float _nextLook;
        private readonly bool[] _away = new bool[2];
        private readonly System.Collections.Generic.List<SpawnPoint>[] _home = { new System.Collections.Generic.List<SpawnPoint>(), new System.Collections.Generic.List<SpawnPoint>() },
            _other = { new System.Collections.Generic.List<SpawnPoint>(), new System.Collections.Generic.List<SpawnPoint>() };

        private void Start() => Apply();

        /// <summary>The run-time city calls it itself: a component made during the Start round has no sure turn before the match manager's.</summary>
        public void Apply()
        {
            if (_applied) return;
            _applied = true;
            var s = LR2Session.PendingSettings != null ? LR2Session.PendingSettings : LR2Session.ActiveSettings;
            bool own = SkirmishSetup.Active || SkirmishSetup.PlayerSpectates;
            _team = own ? SkirmishSetup.IsTeamGame : s == null || s.IsTeamMode;
            int extra = 0;
            if (own) foreach (var b in SkirmishSetup.Bots) if (b.team == TeamId.Charlie || b.team == TeamId.Delta) extra++;
            int people = own ? SkirmishSetup.Bots.Count + (SkirmishSetup.PlayerSpectates ? 0 : 1) : s != null && s.mode == GameModeType.Duel ? 2 : 12;
            bool two = !_team && (people <= 2 || (own ? SkirmishSetup.Mode : s != null ? s.mode : GameModeType.TeamDeathmatch) == GameModeType.Duel);
            Two = two;
            team.SetActive(_team);
            back.SetActive(false);
            flank.SetActive(false);
            duel.SetActive(two);
            ffa.SetActive(!two && (!_team || extra > 0));      // a third and a fourth team have no side of their own
            if (two)
            {
                // two people look for each other on the crossing and at its edges, on the street and on the ends of the deck (12-30:
                // two bots met after 92 s with points everywhere, after 38 to 90 s with the blocks round the crossing; Saltworks 23 s)
                foreach (var t in transform.parent.GetComponentsInChildren<TacticalPoint>(true))
                {
                    Vector3 p = t.transform.position;
                    if (Mathf.Abs(p.x) > 22f || Mathf.Abs(p.z) > 17f || p.y < -1f || p.y > 1f && Mathf.Abs(p.z) > 3f) t.gameObject.SetActive(false);
                }
            }
            Debug.Log($"[LR2] CITY spawns: {(_team ? "teams" : two ? "duel" : "free for all")}{(extra > 0 ? " and more teams" : "")}, {SpawnPoint.All.Count} points");
        }

        private void Update()
        {
            if (!_team) { enabled = false; return; }
            if (_open) { Turns(); return; }
            var m = MatchManager.Instance;
            if (m == null || m.State != MatchState.Playing || m.ElapsedPlayingSeconds < BackAfter) return;
            back.SetActive(true);
            flank.SetActive(true);
            foreach (var g in new[] { team, back }) foreach (var s in g.GetComponentsInChildren<SpawnPoint>(true)) _home[s.team == TeamId.Alpha ? 0 : 1].Add(s);
            foreach (var s in flank.GetComponentsInChildren<SpawnPoint>(true)) { _other[s.team == TeamId.Alpha ? 0 : 1].Add(s); s.gameObject.SetActive(false); }
            _open = true;
        }

        /// <summary>Respawns change sides of the avenue every 80 s, the two teams 40 s apart, so that all four corners see fights. A side with
        /// an enemy among its points is not used. Only who decides the respawns (here, or the server) makes use of it.</summary>
        private void Turns()
        {
            if (Time.time < _nextLook) return;
            _nextLook = Time.time + 0.5f;
            var m = MatchManager.Instance;
            if (m == null || m.State != MatchState.Playing) return;
            int phase = (int)(m.ElapsedPlayingSeconds / Turn) & 3;       // home home, away home, away away, home away
            for (int t = 0; t < 2; t++)
            {
                bool away = t == 0 ? phase == 1 || phase == 2 : phase >= 2;
                if (Crowded(away ? _other[t] : _home[t], t == 0 ? TeamId.Alpha : TeamId.Bravo) && !Crowded(away ? _home[t] : _other[t], t == 0 ? TeamId.Alpha : TeamId.Bravo)) away = !away;
                if (away == _away[t]) continue;
                _away[t] = away;
                foreach (var s in _home[t]) s.gameObject.SetActive(!away);
                foreach (var s in _other[t]) s.gameObject.SetActive(away);
            }
        }

        private static bool Crowded(System.Collections.Generic.List<SpawnPoint> at, TeamId own)
        {
            int near = 0;
            foreach (var s in at)
                foreach (var c in Combatant.All)
                    if (c != null && c.IsAlive && TeamUtil.AreHostile(own, c.Team) && (c.Position - s.transform.position).sqrMagnitude < 144f) { near++; break; }
            return near * 3 >= at.Count;
        }
    }

    /// <summary>The picture of the minimap, drawn from the plan: open ground light, rooms darker, cover grey, walls dark with a bright edge (the
    /// colours of the other maps' bake). The rays of that bake would look through the street into the station.</summary>
    public static class CityMinimap
    {
        private const int Width = 600;
        private const float Margin = 3f;

        public static MinimapData Place(CityContext c)
        {
            var go = new GameObject("MinimapData");
            go.transform.SetParent(c.Root, false);
            var d = go.AddComponent<MinimapData>();
            d.worldMin = new Vector2(-CityPlan.HalfX - Margin, -CityPlan.HalfZ - Margin);
            d.worldMax = -d.worldMin;
            d.mapTexture = Paint(d.worldMin, d.worldMax);
            return d;
        }

        public static Texture2D Paint(Vector2 min, Vector2 max)
        {
            Color outside = new Color(0.07f, 0.085f, 0.095f), open = new Color(0.56f, 0.57f, 0.54f), road = new Color(0.49f, 0.50f, 0.48f), room = new Color(0.39f, 0.40f, 0.39f),
                low = new Color(0.28f, 0.29f, 0.29f), solid = new Color(0.10f, 0.11f, 0.12f), line = new Color(0.90f, 0.91f, 0.87f), stair = new Color(0.46f, 0.43f, 0.36f), hole = new Color(0.17f, 0.18f, 0.19f);
            int w = Width, h = Mathf.RoundToInt(w * (max.y - min.y) / (max.x - min.x));
            float per = w / (max.x - min.x);
            var px = new Color[w * h];
            var hard = new bool[w * h];
            void Fill(float x0, float z0, float x1, float z1, Color col, bool isHard = false)
            {
                int a = Mathf.Clamp(Mathf.RoundToInt((x0 - min.x) * per), 0, w), b = Mathf.Clamp(Mathf.RoundToInt((x1 - min.x) * per), 0, w);
                int q = Mathf.Clamp(Mathf.RoundToInt((z0 - min.y) * per), 0, h), r = Mathf.Clamp(Mathf.RoundToInt((z1 - min.y) * per), 0, h);
                if (b == a && b < w) b++;
                if (r == q && r < h) r++;
                for (int y = q; y < r; y++) for (int x = a; x < b; x++) { px[y * w + x] = col; hard[y * w + x] = isHard; }
            }
            Fill(min.x, min.y, max.x, max.y, outside);
            float X = CityPlan.HalfX, Z = CityPlan.HalfZ;
            Fill(-X, -Z, X, Z, open);
            Fill(-CityPlan.AvenueKerb, -Z, CityPlan.AvenueKerb, Z, road);
            Fill(-X, -CityPlan.StreetKerb, X, CityPlan.StreetKerb, road);
            foreach (var b in CityPlan.Solids) if (b.kind == CityPlan.Kind.Slab && b.min.y > 3f && b.min.y < 6f) Fill(b.min.x, b.min.z, b.max.x, b.max.z, room);
            foreach (var s in CityPlan.Stairs)
            {
                float hw = s.width * 0.5f;
                bool alongX = Mathf.Abs(s.head.x - s.foot.x) > 0.1f, down = s.foot.y < -1f;
                Vector3 lo = Vector3.Min(s.foot, s.head) - (alongX ? new Vector3(0f, 0f, hw) : new Vector3(hw, 0f, 0f)), hi = Vector3.Max(s.foot, s.head) + (alongX ? new Vector3(0f, 0f, hw) : new Vector3(hw, 0f, 0f));
                if (s.foot.y < 1f) Fill(lo.x, lo.z, hi.x, hi.z, down ? hole : stair);
            }
            foreach (var b in CityPlan.Solids)
            {
                if (b.kind == CityPlan.Kind.Ground || b.kind == CityPlan.Kind.Lid || b.kind == CityPlan.Kind.Slab || b.max.y < 0.6f || b.min.y > 1.8f) continue;
                bool tall = b.max.y > 1.8f;
                Fill(b.min.x, b.min.z, b.max.x, b.max.z, tall ? solid : low, tall);
            }
            foreach (var b in CityPlan.Sheets) if (b.min.y >= 0f && b.min.y < 1f) Fill(b.min.x - 0.1f, b.min.z - 0.1f, b.max.x + 0.1f, b.max.z + 0.1f, solid, true);
            // a bright edge round everything solid, two pixels wide, so that thin walls read when the map is small
            var outPx = (Color[])px.Clone();
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    if (!hard[i]) continue;
                    bool edge = false;
                    for (int dy = -2; dy <= 2 && !edge; dy++)
                        for (int dx = -2; dx <= 2 && !edge; dx++)
                        {
                            int u = x + dx, v = y + dy;
                            edge = u < 0 || v < 0 || u >= w || v >= h || !hard[v * w + u];
                        }
                    if (edge) outPx[i] = line;
                }
            var t = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = "Manhattan_Minimap", filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp };
            t.SetPixels(outPx);
            t.Apply(true, false);
            return t;
        }
    }
}
