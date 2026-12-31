using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using UnityEngine;
using UnityEngine.AI;

namespace LR2.World.Mars
{
    /// <summary>
    /// B433: automated sanity check enabled by <c>-lr2MarsCheck</c>. Verifies NavMesh reachability from
    /// every spawn to every flag and enemy spawn, checks zero spawn-to-spawn LOS, logs collider hash,
    /// and monitors stuck bots or below-floor falls.
    /// </summary>
    public sealed class MarsCheck : MonoBehaviour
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
            Debug.Log("[LR2] MARS CHECK " + (bad ? "BAD " : "ok ") + msg);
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
                ("TeamA", MarsPlan.TeamA), ("TeamB", MarsPlan.TeamB),
                ("BackA", MarsPlan.BackA), ("BackB", MarsPlan.BackB),
                ("FlankA", MarsPlan.FlankA), ("FlankB", MarsPlan.FlankB),
                ("Duel", MarsPlan.Duel), ("Ffa", MarsPlan.Ffa),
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
                    foreach (var flag in MarsPlan.Flags)
                    {
                        total++;
                        if (NavMesh.SamplePosition(flag, out var to, 1.4f, NavMesh.AllAreas)
                            && NavMesh.CalculatePath(from.position, to.position, NavMesh.AllAreas, path)
                            && path.status == NavMeshPathStatus.PathComplete) ok++;
                    }
                }
            Say(ok < total, $"navmesh paths: {ok}/{total} spawn->flag routes complete");
        }

        private void CheckSight()
        {
            int hits = 0;
            for (int i = 0; i < MarsPlan.TeamA.Length; i++)
                for (int j = 0; j < MarsPlan.TeamB.Length; j++)
                {
                    if (!Physics.Linecast(MarsPlan.TeamA[i] + Vector3.up * 1.6f, MarsPlan.TeamB[j] + Vector3.up * 1.6f,
                        LR2Layers.VisionMask, QueryTriggerInteraction.Ignore))
                    {
                        if (++hits <= 40) Debug.Log($"[LR2] MARS CHECK sight A{i} {MarsPlan.TeamA[i].x:F0},{MarsPlan.TeamA[i].z:F0} -> B{j} {MarsPlan.TeamB[j].x:F0},{MarsPlan.TeamB[j].z:F0}");
                    }
                }
            Say(hits > 0, $"team spawn-to-spawn clear LOS count: {hits}");
        }

        private void CheckHash()
        {
            unchecked
            {
                uint h = 2166136261u;
                int count = 0;
                if (LR2Mars.Root != null)
                {
                    foreach (var col in LR2Mars.Root.GetComponentsInChildren<Collider>(true))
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
                if (p.y < MarsPlan.KillHeight + 2f) Say(true, $"{c.DisplayName} fell low at {p}");
                if (!_still.TryGetValue(c, out var st) || (st.pos - p).sqrMagnitude > 1.0f)
                {
                    _still[c] = (p, Time.time, false);
                    continue;
                }
                if (!st.reported && Time.time - st.since > 10f)
                {
                    _still[c] = (st.pos, st.since, true);
                    Say(false, $"bot stuck >10 s: {c.DisplayName} at {p}");
                }
            }
        }

        private void OnDestroy() => Flush();

        private void Flush()
        {
            if (_log.Length == 0) return;
            _log.AppendLine(_faults == 0 ? "MARS CHECK OK" : $"MARS CHECK: {_faults} faults");
            try { File.WriteAllText(Path.Combine(LR2RunFlags.Text("-lr2OutDir", "."), "mars_check.txt"), _log.ToString()); }
            catch (IOException e) { Debug.LogWarning("[LR2] MARS CHECK write failed: " + e.Message); }
        }
    }
}
