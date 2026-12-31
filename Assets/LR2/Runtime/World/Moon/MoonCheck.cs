using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using UnityEngine;
using UnityEngine.AI;

namespace LR2.World.Moon
{
    /// <summary>B434: automated sanity check enabled by <c>-lr2MoonCheck</c>.</summary>
    public sealed class MoonCheck : MonoBehaviour
    {
        private readonly StringBuilder _log = new StringBuilder();
        private readonly Dictionary<Combatant, (Vector3 pos, float since, bool reported)> _still =
            new Dictionary<Combatant, (Vector3, float, bool)>();
        private int _faults;
        private float _nextWatch;

        private void Say(bool bad, string msg)
        {
            if (bad) _faults++;
            _log.AppendLine((bad ? "BAD  " : "ok   ") + msg);
            Debug.Log("[LR2] MOON CHECK " + (bad ? "BAD " : "ok ") + msg);
        }

        private IEnumerator Start()
        {
            yield return null;
            yield return null;
            CheckPaths();
            CheckSight();
            CheckHash();
            Flush();
        }

        private void CheckPaths()
        {
            var path = new NavMeshPath();
            var sets = new (string name, Vector3[] pts)[]
            {
                ("TeamA", MoonPlan.TeamA), ("TeamB", MoonPlan.TeamB),
                ("BackA", MoonPlan.BackA), ("BackB", MoonPlan.BackB),
                ("FlankA", MoonPlan.FlankA), ("FlankB", MoonPlan.FlankB),
                ("Duel", MoonPlan.Duel), ("Ffa", MoonPlan.Ffa),
            };
            int ok = 0, total = 0;
            foreach (var (name, pts) in sets)
                for (int i = 0; i < pts.Length; i++)
                {
                    if (!NavMesh.SamplePosition(pts[i], out var from, 1.2f, NavMesh.AllAreas))
                    {
                        Say(true, $"spawn {name}[{i}] off navmesh at {pts[i]}");
                        continue;
                    }
                    foreach (var flag in MoonPlan.Flags)
                    {
                        total++;
                        if (NavMesh.SamplePosition(flag, out var to, 1.4f, NavMesh.AllAreas)
                            && NavMesh.CalculatePath(from.position, to.position, NavMesh.AllAreas, path)
                            && path.status == NavMeshPathStatus.PathComplete) ok++;
                        else Say(false, $"no path: {name}[{i}] {pts[i]} -> {flag}");
                    }
                }
            Say(ok < total, $"navmesh paths: {ok}/{total} spawn->flag routes complete");
        }

        private void CheckSight()
        {
            int hits = 0;
            for (int i = 0; i < MoonPlan.TeamA.Length; i++)
                for (int j = 0; j < MoonPlan.TeamB.Length; j++)
                    if (!Physics.Linecast(MoonPlan.TeamA[i] + Vector3.up * 1.6f, MoonPlan.TeamB[j] + Vector3.up * 1.6f,
                        LR2Layers.VisionMask, QueryTriggerInteraction.Ignore))
                    {
                        hits++;
                        Say(false, $"clear: A[{i}] {MoonPlan.TeamA[i]} B[{j}] {MoonPlan.TeamB[j]}");
                    }
            Say(hits > 0, $"team spawn-to-spawn clear LOS count: {hits}");
            var a = new (string n, Vector3[] p)[] { ("TeamA", MoonPlan.TeamA), ("BackA", MoonPlan.BackA), ("FlankA", MoonPlan.FlankA) };
            var b = new (string n, Vector3[] p)[] { ("TeamB", MoonPlan.TeamB), ("BackB", MoonPlan.BackB), ("FlankB", MoonPlan.FlankB) };
            foreach (var (an, ap) in a)
                foreach (var (bn, bp) in b)
                {
                    int n = 0;
                    foreach (var p in ap)
                        foreach (var q in bp)
                            if (!Physics.Linecast(p + Vector3.up * 1.6f, q + Vector3.up * 1.6f, LR2Layers.VisionMask, QueryTriggerInteraction.Ignore)) n++;
                    Say(false, $"clear sight {an}-{bn}: {n}/{ap.Length * bp.Length}");
                }
        }

        private void CheckHash()
        {
            unchecked
            {
                uint h = 2166136261u;
                int count = 0;
                if (LR2Moon.Root != null)
                {
                    foreach (var col in LR2Moon.Root.GetComponentsInChildren<Collider>(true))
                    {
                        if (col.gameObject.layer != LR2Layers.Default && col.gameObject.layer != LR2Layers.PlayerClip) continue;
                        foreach (char ch in col.name) h = (h ^ ch) * 16777619u;
                        Vector3 p = col.transform.position;
                        h = (h ^ (uint)Mathf.RoundToInt(p.x * 100f)) * 16777619u;
                        h = (h ^ (uint)Mathf.RoundToInt(p.z * 100f)) * 16777619u;
                        count++;
                    }
                }
                Say(false, $"{count} colliders, hash {h:X8}");
            }
        }

        private void Update()
        {
            if (Time.time < _nextWatch) return;
            _nextWatch = Time.time + 0.5f;
            var mm = MatchManager.Instance;
            if (mm == null || mm.State != MatchState.Playing) return;
            foreach (var c in Combatant.All)
            {
                if (c == null || !c.IsAlive || !c.IsBot) continue;
                Vector3 p = c.Position;
                if (p.y < MoonPlan.KillHeight + 2f) Say(true, $"{c.DisplayName} fell low at {p}");
                if (!_still.TryGetValue(c, out var st) || (st.pos - p).sqrMagnitude > 1.0f)
                {
                    _still[c] = (p, Time.time, false);
                    continue;
                }
                if (!st.reported && Time.time - st.since > 10f)
                {
                    _still[c] = (st.pos, st.since, true);
                    var bot = c.GetComponent<LR2.AI.BotController>();
                    var ag = bot != null ? bot.Agent : null;
                    string why = bot == null ? "" : $" goal {bot.CurrentGoalName} stuck {bot.StuckTimer:F1} sees {bot.Blackboard.targetVisible} " +
                        $"at {bot.Blackboard.targetDistance:F0} m, under fire {bot.Blackboard.underFire}, path {(ag != null && ag.isOnNavMesh ? ag.hasPath + " " + ag.destination.ToString("F1") : "off mesh")}";
                    Say(false, $"bot stuck >10 s: {c.DisplayName} at {p}{why}");
                }
            }
        }

        private void OnDestroy() => Flush();

        private void Flush()
        {
            if (_log.Length == 0) return;
            _log.AppendLine(_faults == 0 ? "MOON CHECK OK" : $"MOON CHECK: {_faults} faults");
            try { File.WriteAllText(Path.Combine(LR2RunFlags.Text("-lr2OutDir", "."), "moon_check.txt"), _log.ToString()); }
            catch (IOException e) { Debug.LogWarning("[LR2] MOON CHECK write failed: " + e.Message); }
        }
    }
}
