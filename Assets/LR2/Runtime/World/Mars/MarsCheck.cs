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
            CheckRest();
            CheckCorners();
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
                        else if (i == 0) Debug.Log($"[LR2] MARS CHECK no path: {name}[{i}] {pts[i]} -> {flag}");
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

        private void CheckRest()
        {
            var a = new (string n, Vector3[] p)[] { ("TeamA", MarsPlan.TeamA), ("BackA", MarsPlan.BackA), ("FlankA", MarsPlan.FlankA) };
            var b = new (string n, Vector3[] p)[] { ("TeamB", MarsPlan.TeamB), ("BackB", MarsPlan.BackB), ("FlankB", MarsPlan.FlankB) };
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

        // how far from the arc centre a chest-high walk gets in each rounded corner
        private void CheckCorners()
        {
            int mask = LR2Layers.EnvironmentMask | (1 << LR2Layers.PlayerClip);
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    var o = new Vector3(sx * 34.6f, 0f, sz * 32.6f);
                    o.y = MarsPlan.GroundY(o.x, o.z) + 1.1f;
                    string got = "";
                    for (int i = 1; i < 6; i++)
                    {
                        var d = new Vector3(sx * Mathf.Cos(i * 15f * Mathf.Deg2Rad), 0f, sz * Mathf.Sin(i * 15f * Mathf.Deg2Rad));
                        got += Physics.Raycast(o, d, out var h, 16f, mask, QueryTriggerInteraction.Ignore) ? $" {h.distance:F1}" : " open";
                    }
                    Say(got.Contains("open"), $"corner {sx},{sz} first hit at 1.1 m:{got}");
                }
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
