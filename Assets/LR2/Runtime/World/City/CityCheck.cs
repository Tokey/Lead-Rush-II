using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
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
    /// <c>[LR2] CITY CHECK</c> in the log. <see cref="Paths"/> can be called again after an event.
    /// </summary>
    public sealed class CityCheck : MonoBehaviour
    {
        private readonly StringBuilder _out = new StringBuilder();
        private int _bad;
        private readonly Dictionary<Combatant, (Vector3 at, float since, bool told)> _still = new Dictionary<Combatant, (Vector3, float, bool)>();
        private readonly Dictionary<string, int> _deaths = new Dictionary<string, int>(), _seen = new Dictionary<string, int>();
        private readonly HashSet<Combatant> _dead = new HashSet<Combatant>();
        private int _stuck, _fell, _kills;
        private float _lowest;

        private void Say(bool bad, string s)
        {
            if (bad) _bad++;
            _out.AppendLine((bad ? "BAD  " : "ok   ") + s);
            Debug.Log("[LR2] CITY CHECK " + (bad ? "BAD " : "ok ") + s);
        }

        private IEnumerator Start()
        {
            yield return null;
            yield return null;
            Paths("start");
            Sight();
            Hash();
            Write();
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

        private void OnDestroy() => Write();

        public void Paths(string when)
        {
            var lists = new (string name, Vector3[] at)[] { ("A", CityPlan.TeamA), ("B", CityPlan.TeamB), ("back A", CityPlan.BackA), ("back B", CityPlan.BackB), ("duel", CityPlan.Duel), ("ffa", CityPlan.Ffa) };
            var goals = new List<(string, Vector3)>();
            for (int i = 0; i < CityPlan.Flags.Length; i++) goals.Add(("flag " + CityPlan.FlagNames[i], CityPlan.Flags[i]));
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
                    if (Physics.CheckCapsule(p + Vector3.up * 0.46f, p + Vector3.up * 1.44f, 0.36f, LR2Layers.EnvironmentMask | (1 << LR2Layers.PlayerClip), QueryTriggerInteraction.Ignore))
                        Say(true, $"{when}: spawn {name} {p} is blocked");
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
            int t = Seen(CityPlan.TeamA, CityPlan.TeamB, false) + Seen(CityPlan.BackA, CityPlan.TeamB, false) + Seen(CityPlan.TeamA, CityPlan.BackB, false) + Seen(CityPlan.BackA, CityPlan.BackB, false);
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
                _dead.Remove(c);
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
            s.AppendLine("half seconds spent: " + List(_seen));
            s.AppendLine(_bad == 0 ? "CITY CHECK OK" : $"CITY CHECK: {_bad} FAULTS");
            try { File.WriteAllText(Path.Combine(LR2RunFlags.Text("-lr2OutDir", "."), "city_check.txt"), s.ToString()); }
            catch (IOException e) { Debug.LogWarning("[LR2] CITY CHECK " + e.Message); }
        }
    }
}
