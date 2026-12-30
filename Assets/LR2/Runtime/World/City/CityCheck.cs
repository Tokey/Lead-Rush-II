using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using LR2.AI;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace LR2.World.City
{
    /// <summary>
    /// <c>-lr2CityCheck</c>: is the map playable? Whole nav mesh paths from every spawn to every flag, every enemy spawn and every room; no spawn
    /// that sees the other side's; spawns that are clear; a hash of every collider's name and place, the same in every run and on every PC. Then it
    /// watches the match: who stands still for 10 s, who falls through a floor, where people die. <c>&lt;-lr2OutDir&gt;/city_check.txt</c>, and
    /// <c>[LR2] CITY CHECK</c> in the log. city_kills.csv and city_walk.csv hold every death and where everybody was each half second, for
    /// <c>Tools/city/heat.py</c>. <see cref="Paths"/> can be called again after an event.
    /// </summary>
    public sealed class CityCheck : MonoBehaviour
    {
        /// <summary>Another map, for comparison.</summary>
        public bool OnlyWatch;
        private readonly StringBuilder _out = new StringBuilder();
        private int _bad;
        private readonly Dictionary<Combatant, (Vector3 at, float since, bool told)> _still = new Dictionary<Combatant, (Vector3, float, bool)>();
        private readonly Dictionary<string, int> _deaths = new Dictionary<string, int>(), _seen = new Dictionary<string, int>();
        private readonly HashSet<Combatant> _dead = new HashSet<Combatant>();
        private int _stuck, _fell, _kills;
        private float _lowest, _firstKill = -1f;
        private readonly StringBuilder _killRows = new StringBuilder("t,killer,kx,ky,kz,victim,vx,vy,vz,distance,weapon,life\n"), _walkRows = new StringBuilder("t,who,team,x,y,z,goal,post,sees,wall,shot\n");
        private readonly List<float> _reach = new List<float>(), _lives = new List<float>();
        private readonly Dictionary<Combatant, float> _born = new Dictionary<Combatant, float>();
        private readonly Dictionary<string, int> _killsFrom = new Dictionary<string, int>();

        private void Say(bool bad, string s)
        {
            if (bad) _bad++;
            _out.AppendLine((bad ? "BAD  " : "ok   ") + s);
            Debug.Log("[LR2] CITY CHECK " + (bad ? "BAD " : "ok ") + s);
        }

        private IEnumerator Start()
        {
            // -lr2CityStep 60: every frame is a sixtieth of a second of the match, however busy the PC is (12-30: at 5 frames a second bots miss stairs and each other)
            int step = (int)LR2RunFlags.Number("-lr2CityStep", 0f);
            if (step > 0) { Time.captureFramerate = step; UnityEngine.Rendering.OnDemandRendering.renderFrameInterval = 30; }
            yield return null;
            yield return null;
            if (!OnlyWatch)
            {
                Paths("start");
                Sight();
                Views();
                Hash();
            }
            Write();
            if (!OnlyWatch && LR2RunFlags.HasFlag("-lr2CityWallTest")) StartCoroutine(WallTest());
            float next = 0f, write = Time.time + 20f;
            while (true)
            {
                yield return null;
                if (Time.time < next) continue;
                next = Time.time + 0.5f;
                Watch();
                if (Time.time < write) continue;
                write = Time.time + 20f;
                Write();
            }
        }

        private void OnEnable() => GameEvents.Killed += OnKilled;
        private void OnDisable() => GameEvents.Killed -= OnKilled;
        private void OnDestroy() => Write();

        private static string N(float v) => v.ToString("F1", System.Globalization.CultureInfo.InvariantCulture);
        private static float Played => MatchManager.Instance != null ? MatchManager.Instance.ElapsedPlayingSeconds : 0f;

        private void OnKilled(KillEvent e)
        {
            if (e.victim == null) return;
            Vector3 v = e.victimPosition, k = e.killer != null ? e.killer.Position : v;
            float life = _born.TryGetValue(e.victim, out float b) ? Played - b : Played;
            _lives.Add(life);
            if (_firstKill < 0f) _firstKill = Played;
            if (e.killer != null && e.killer != e.victim)
            {
                _reach.Add(Vector3.Distance(k, v));
                string a = Area(k);
                _killsFrom.TryGetValue(a, out int n);
                _killsFrom[a] = n + 1;
            }
            _killRows.AppendLine($"{N(Played)},{(e.killer != null ? e.killer.DisplayName : "")},{N(k.x)},{N(k.y)},{N(k.z)},{e.victim.DisplayName},{N(v.x)},{N(v.y)},{N(v.z)},{N(Vector3.Distance(k, v))},{e.weaponName},{N(life)}");
        }

        /// <summary>How far one sees from each level, over the nav mesh: standing eye to standing chest, colliders of the real map.</summary>
        private void Views()
        {
            var tri = NavMesh.CalculateTriangulation();
            var rnd = new System.Random(426);
            var sum = new float[tri.indices.Length / 3];
            float all = 0f;
            var way = new NavMeshPath();
            for (int i = 0; i < sum.Length; i++)
                sum[i] = all += !NavMesh.CalculatePath(CityPlan.TeamA[0], (tri.vertices[tri.indices[i * 3]] + tri.vertices[tri.indices[i * 3 + 1]] + tri.vertices[tri.indices[i * 3 + 2]]) / 3f, NavMesh.AllAreas, way)
                    || way.status != NavMeshPathStatus.PathComplete ? 0f : Vector3.Cross(tri.vertices[tri.indices[i * 3 + 1]] - tri.vertices[tri.indices[i * 3]], tri.vertices[tri.indices[i * 3 + 2]] - tri.vertices[tri.indices[i * 3]]).magnitude;
            Vector3 Any()
            {
                int i = System.Array.BinarySearch(sum, (float)rnd.NextDouble() * all);
                if (i < 0) i = ~i;
                i = Mathf.Min(i, sum.Length - 1) * 3;
                float a = (float)rnd.NextDouble(), b = (float)rnd.NextDouble();
                if (a + b > 1f) { a = 1f - a; b = 1f - b; }
                Vector3 p = tri.vertices[tri.indices[i]], q = tri.vertices[tri.indices[i + 1]], r = tri.vertices[tri.indices[i + 2]];
                return p + (q - p) * a + (r - p) * b;
            }
            var seen = new Dictionary<string, (List<float> d, int tried, float x, Vector3 from, Vector3 to)>();
            for (int k = 0; k < 60000; k++)
            {
                Vector3 a = Any(), b = Any();
                string level = a.y < -2f ? "station" : a.y > 8f ? "floor 3" : a.y > 4f ? (Mathf.Abs(a.z) < 3.2f ? "deck" : "floor 2") : "street";
                if (!seen.TryGetValue(level, out var l)) l = (new List<float>(), 0, 0f, a, b);
                l.tried++;
                float d = Vector3.Distance(a, b);
                if (!Physics.Linecast(a + Vector3.up * 1.6f, b + Vector3.up * 1.4f, LR2Layers.VisionMask, QueryTriggerInteraction.Ignore))
                {
                    l.d.Add(d);
                    if (d > l.x) { l.x = d; l.from = a; l.to = b; }
                }
                seen[level] = l;
            }
            foreach (var kv in seen)
            {
                var d = kv.Value.d;
                if (d.Count < 5) continue;
                d.Sort();
                int near = d.FindAll(v => v >= 8f && v <= 40f).Count, wide = d.FindAll(v => v > 60f).Count;
                Say(false, $"sight from {kv.Key}: {100f * d.Count / kv.Value.tried:F0} % of the map open, median {d[d.Count / 2]:F0} m, 95 % under {d[(int)(d.Count * 0.95f)]:F0} m, 8 to 40 m {100f * near / d.Count:F0} %, over 60 m {100f * wide / d.Count:F1} %, longest {kv.Value.x:F0} m {kv.Value.from} to {kv.Value.to}");
            }
        }

        /// <summary><c>-lr2CityWallTest</c> (with -lr2Breach -lr2Collapse): one blast in the shop of C1 and one before its front, for a look at
        /// a wall with a lining that has a hole.</summary>
        private IEnumerator WallTest()
        {
            yield return new WaitForSeconds(3f);
            foreach (var at in new[] { new Vector3(-16.1f, 1.3f, -19.7f), new Vector3(-20f, 1.3f, -27.7f) })
            {
                WallBreach.OnBlast(at, 1f);
                yield return new WaitForSeconds(0.5f);
            }
            Say(WallBreach.Owners.Count == 0, $"wall test: {WallBreach.Owners.Count} wall parts broken, holes by rounds {WallBreach.HolesOpened}");
        }

        public void Paths(string when)
        {
            var lists = new (string name, Vector3[] at)[] { ("A", CityPlan.TeamA), ("B", CityPlan.TeamB), ("back A", CityPlan.BackA), ("back B", CityPlan.BackB), ("flank A", CityPlan.FlankA), ("flank B", CityPlan.FlankB), ("duel", CityPlan.Duel), ("ffa", CityPlan.Ffa) };
            var goals = new List<(string, Vector3)>();
            // where the flags stand now: that of the crossing moves when the tower has come down
            var anchors = FindObjectsByType<FlagAnchor>();
            for (int i = 0; i < CityPlan.Flags.Length; i++)
            {
                Vector3 at = CityPlan.Flags[i];
                foreach (var a in anchors) if (string.Equals(a.sectorName, CityPlan.FlagNames[i], System.StringComparison.OrdinalIgnoreCase)) at = a.transform.position;
                goals.Add(("flag " + CityPlan.FlagNames[i], at));
            }
            goals.Add(("spawn A", CityPlan.TeamA[0]));
            goals.Add(("spawn B", CityPlan.TeamB[0]));
            for (int i = 0; i < CityPlan.Probes.Length; i++) goals.Add((CityPlan.ProbeNames[i], CityPlan.Probes[i]));
            var path = new NavMeshPath();
            int all = 0, whole = 0;
            var bad = new SortedDictionary<string, int>();
            foreach (var (name, at) in lists)
                foreach (var p in at)
                {
                    if (!NavMesh.SamplePosition(p, out var from, 0.6f, NavMesh.AllAreas)) { Say(true, $"{when}: spawn {name} {p} is off the nav mesh"); continue; }
                    foreach (var o in Physics.OverlapCapsule(p + Vector3.up * 0.46f, p + Vector3.up * 1.44f, 0.36f, LR2Layers.EnvironmentMask | (1 << LR2Layers.PlayerClip), QueryTriggerInteraction.Ignore))
                        if (o.GetComponentInParent<Combatant>() == null) { Say(true, $"{when}: spawn {name} {p} is blocked by {o.name}"); break; }
                    foreach (var (goal, to) in goals)
                    {
                        all++;
                        // there and back: a way that only goes down is not a way
                        bool ok = NavMesh.SamplePosition(to, out var t, 0.8f, NavMesh.AllAreas) && NavMesh.CalculatePath(from.position, t.position, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete
                            && NavMesh.CalculatePath(t.position, from.position, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete;
                        if (ok) whole++; else { bad.TryGetValue(goal, out int n); bad[goal] = n + 1; }
                    }
                }
            foreach (var kv in bad) Say(true, $"{when}: no way to and from {kv.Key} for {kv.Value} spawns");
            Say(false, $"{when}: {whole} of {all} ways whole");
            float sum = 0f; int count = 0;
            foreach (var a in CityPlan.TeamA) foreach (var b in CityPlan.TeamB)
            {
                if (!NavMesh.CalculatePath(a, b, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete) continue;
                float l = 0f;
                var c = path.corners;
                for (int i = 1; i < c.Length; i++) l += Vector3.Distance(c[i - 1], c[i]);
                sum += l; count++;
            }
            if (count > 0) Say(sum / count > 75f, $"{when}: team to team on the nav mesh {sum / count:F0} m, they meet after {sum / count / 12.2f:F1} s of sprint");
            Say(false, $"{when}: {NavMesh.CalculateTriangulation().indices.Length / 3} nav mesh triangles");
        }

        private void Sight()
        {
            int Seen(Vector3[] a, Vector3[] b, bool same)
            {
                int n = 0;
                for (int i = 0; i < a.Length; i++)
                    for (int k = same ? i + 1 : 0; k < b.Length; k++)
                        foreach (float h in new[] { 1.6f, 1f })
                            if (!Physics.Linecast(a[i] + Vector3.up * 1.6f, b[k] + Vector3.up * h, LR2Layers.VisionMask, QueryTriggerInteraction.Ignore)
                                || !Physics.Linecast(b[k] + Vector3.up * 1.6f, a[i] + Vector3.up * h, LR2Layers.VisionMask, QueryTriggerInteraction.Ignore)) { n++; break; }
                return n;
            }
            int t = 0;
            foreach (var a in new[] { CityPlan.TeamA, CityPlan.BackA, CityPlan.FlankA }) foreach (var b in new[] { CityPlan.TeamB, CityPlan.BackB, CityPlan.FlankB }) t += Seen(a, b, false);
            Say(t > 0, "team spawns that see the other side's: " + t);
            int f = Seen(CityPlan.Ffa, CityPlan.Ffa, true), d = Seen(CityPlan.Duel, CityPlan.Duel, true);
            Say(f + d > 0, $"free for all spawns that see each other: {f}, duel: {d}");
        }

        private void Hash()
        {
            unchecked
            {
                uint h = 2166136261;
                int n = 0;
                void Add(string s) { foreach (char ch in s) h = (h ^ ch) * 16777619; }
                foreach (var b in LR2City.Root.GetComponentsInChildren<Collider>(true))
                {
                    if (b.gameObject.layer != LR2Layers.Default && b.gameObject.layer != LR2Layers.PlayerClip) continue;
                    var t = b.transform;
                    Add(b.name);
                    foreach (var v in new[] { t.position, t.eulerAngles, t.lossyScale }) for (int i = 0; i < 3; i++) Add(Mathf.RoundToInt(v[i] * 1000f).ToString());
                    n++;
                }
                Say(false, $"{n} colliders, hash {h:X8}");
            }
        }

        private static string Area(Vector3 p)
        {
            if (p.y < -2f) return "station";
            if (p.y > 4f) return p.y > 8f ? "floor 3" : Mathf.Abs(p.z) < 3.2f ? "deck" : "floor 2";
            foreach (var b in CityPlan.Blocks) if (b.Holds(p)) return "in " + b.name;
            if (Mathf.Abs(p.x) < 15f && Mathf.Abs(p.z) < 12f) return "crossing";
            if (Mathf.Abs(p.x) < 15f) return p.z > 0f ? "avenue north" : "avenue south";
            if (Mathf.Abs(p.z) < 9f) return p.x > 0f ? "street east" : "street west";
            return (p.z > 0f ? "yards north" : "yards south") + (p.x > 0f ? "east" : "west");
        }

        private float _firstSight = -1f, _up, _upSeen, _held;
        private BotController _brain;
        private readonly Dictionary<Combatant, BotController> _brains = new Dictionary<Combatant, BotController>();

        /// <summary>What a bot is about: his goal and his job away from the street.</summary>
        private string Doing(Combatant c)
        {
            if (!_brains.TryGetValue(c, out _brain)) _brains[c] = _brain = c.GetComponent<BotController>();
            if (_brain == null) return ",,0,0,0";
            string post = _brain.Brain is TacticalBotBrain t ? t.PostName : "";
            Vector3 p = c.Position;
            if (p.y < -2f || p.y > 4f) { _up++; if (_brain.Blackboard.targetVisible) _upSeen++; }
            if (post.StartsWith("at ")) _held++;
            return _brain.CurrentGoalName + "," + post.Replace(",", "") + (_brain.Blackboard.targetVisible ? ",1" : ",0") + (_brain.Soldier != null && _brain.Soldier.WallBlocked ? ",1" : ",0") + (_brain.TimeSinceLastShot < 0.6f ? ",1" : ",0");
        }

        private void Watch()
        {
            if (MatchManager.Instance == null || MatchManager.Instance.State != MatchState.Playing) return;
            foreach (var c in Combatant.All)
            {
                if (c == null || c.Team == TeamId.Hostile) continue;
                Vector3 p = c.Position;
                if (!c.IsAlive)
                {
                    if (_dead.Add(c)) { _kills++; string a = Area(p); _deaths.TryGetValue(a, out int n); _deaths[a] = n + 1; }
                    _still.Remove(c);
                    continue;
                }
                if (_dead.Remove(c) || !_born.ContainsKey(c)) _born[c] = Played;
                _walkRows.AppendLine($"{N(Played)},{c.DisplayName},{c.Team},{N(p.x)},{N(p.y)},{N(p.z)},{Doing(c)}");
                if (_firstSight < 0f && _brain != null && _brain.Blackboard.targetVisible) _firstSight = Played;
                if (p.y < CityPlan.Station - 1f) { _fell++; if (_fell < 10) Say(true, $"{c.DisplayName} fell through at {p}"); }
                _lowest = Mathf.Min(_lowest, p.y);
                string where = Area(p);
                _seen.TryGetValue(where, out int s);
                _seen[where] = s + 1;
                if (!c.IsBot) continue;
                if (!_still.TryGetValue(c, out var was) || (was.at - p).sqrMagnitude > 1f) { _still[c] = (p, Time.time, false); continue; }
                if (was.told || Time.time - was.since < 10f) continue;
                _stuck++;
                _still[c] = (was.at, was.since, true);
                _out.AppendLine($"     stood 10 s: {c.DisplayName} at {p} ({where})");
            }
        }

        private void Write()
        {
            var s = new StringBuilder(_out.ToString());
            string List(Dictionary<string, int> d)
            {
                var l = new List<KeyValuePair<string, int>>(d);
                l.Sort((a, b) => b.Value.CompareTo(a.Value));
                var t = new StringBuilder();
                foreach (var kv in l) t.Append(kv.Key).Append(' ').Append(kv.Value).Append(", ");
                return t.ToString();
            }
            float played = MatchManager.Instance != null ? MatchManager.Instance.ElapsedPlayingSeconds : 0f;
            s.AppendLine($"\nmatch {played:F0} s: {_kills} deaths, {_stuck} times somebody stood 10 s, {_fell} below the station floor, lowest {_lowest:F1} m");
            s.AppendLine("deaths: " + List(_deaths));
            s.AppendLine("killed from: " + List(_killsFrom));
            s.AppendLine("half seconds spent: " + List(_seen));
            float Mid(List<float> l, float at) { if (l.Count == 0) return 0f; var c = new List<float>(l); c.Sort(); return c[Mathf.Min(c.Count - 1, (int)(c.Count * at))]; }
            float all = 0f;
            foreach (var kv in _seen) all += kv.Value;
            s.AppendLine($"off the street {100f * _up / Mathf.Max(1f, all):F0} % of the time (an enemy in view in {100f * _upSeen / Mathf.Max(1f, _up):F0} % of it), at a post {100f * _held / Mathf.Max(1f, all):F0} %; jobs taken {BotPosts.Taken}, posts reached {BotPosts.Held}; deaths per minute {60f * _kills / Mathf.Max(1f, played):F1}; first enemy in view after {_firstSight:F1} s");
            s.AppendLine($"first death after {_firstKill:F1} s; reach of the kills: median {Mid(_reach, 0.5f):F0} m, 90 % under {Mid(_reach, 0.9f):F0} m; a life: median {Mid(_lives, 0.5f):F0} s, under 4 s {_lives.FindAll(v => v < 4f).Count}");
            s.AppendLine(_bad == 0 ? "CITY CHECK OK" : $"CITY CHECK: {_bad} FAULTS");
            try { File.WriteAllText(Path.Combine(LR2RunFlags.Text("-lr2OutDir", "."), "city_check.txt"), s.ToString());
                File.WriteAllText(Path.Combine(LR2RunFlags.Text("-lr2OutDir", "."), "city_kills.csv"), _killRows.ToString());
                File.WriteAllText(Path.Combine(LR2RunFlags.Text("-lr2OutDir", "."), "city_walk.csv"), _walkRows.ToString()); }
            catch (IOException e) { Debug.LogWarning("[LR2] CITY CHECK " + e.Message); }
        }
    }
}
