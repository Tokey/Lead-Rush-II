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
            CheckGlass();
            CheckHash();
            Flush();
            if (LR2Edition.Research && LR2RunFlags.HasFlag("-lr2MoonTrailShot")) StartCoroutine(TrailShot(LR2RunFlags.Text("-lr2OutDir", ".")));
            // pictures of a running match, one every few seconds, as the player sees it
            if (!LR2RunFlags.HasFlag("-lr2MoonShots")) yield break;
            string dir = LR2RunFlags.Text("-lr2OutDir", ".");
            for (int i = 0; i < 40; i++)
            {
                yield return new WaitForSeconds(2.5f);
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, $"live_{i:00}.png"));
            }
        }

        // the same eight rounds into the black sky twice: as now (trail_now) and with the smoke trails of air (trail_before)
        private IEnumerator TrailShot(string dir)
        {
            yield return new WaitForSeconds(20f);
            var go = new GameObject("TrailCamera");
            go.transform.SetPositionAndRotation(new Vector3(-30f, 2.5f, -24f), Quaternion.Euler(-20f, 35f, 0f));
            var cam = go.AddComponent<Camera>();
            cam.depth = 90f;
            cam.fieldOfView = 75f;
            for (int f = 0; f < 40; f++) yield return null;
            var t = go.transform;
            for (int pass = 0; pass < 2; pass++)
            {
                LR2.FX.LR2TracerFx.QaVacuumSmoke = pass == 1;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 from = t.position + t.forward * 5f + t.right * (i - 3.5f) * 1.4f - t.up * 2f;
                    Vector3 to = t.position + t.forward * 45f + t.right * (i - 3.5f) * 3f + t.up * (8f + i);
                    LR2.FX.LR2TracerFx.Launch(from, to, null, null, default, false);
                }
                yield return new WaitForSeconds(0.5f);
                Debug.Log($"[LR2] MOON trail shot {pass}: {LR2.FX.LR2TracerFx.Describe()}");
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, pass == 0 ? "trail_now.png" : "trail_before.png"));
                yield return new WaitForSeconds(3f);
            }
            LR2.FX.LR2TracerFx.QaVacuumSmoke = false;
            Destroy(go);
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

        // a soldier's body flying at a dome from outside, above the doors, must be stopped before it reaches the glass
        private void CheckGlass()
        {
            int open = 0, tried = 0;
            int mask = (1 << LR2Layers.PlayerClip) | (1 << LR2Layers.Default);
            foreach (var d in MoonStructures.Domes)
                for (int a = 0; a < 360; a += 3)
                    foreach (float y in new[] { 3.4f, 4.6f, 6f, 7.5f, 9f, 12f, 16f })
                    {
                        if (d.isAtrium && y < 5.9f && Mathf.Abs(Mathf.DeltaAngle(a, 14f)) < 22f) continue;     // the walkway to the hangar
                        var way = new Vector3(Mathf.Cos(a * Mathf.Deg2Rad), 0f, Mathf.Sin(a * Mathf.Deg2Rad));
                        Vector3 from = d.center + way * (d.radius + 2.5f) + Vector3.up * y;
                        if (Mathf.Abs(from.x) > MoonPlan.HalfX - 1f || Mathf.Abs(from.z) > MoonPlan.HalfZ - 1f) continue;
                        if (Physics.CheckCapsule(from + Vector3.up * 0.3f, from + Vector3.up * 1.4f, 0.3f, mask, QueryTriggerInteraction.Ignore)) continue;
                        tried++;
                        if (!Physics.CapsuleCast(from + Vector3.up * 0.3f, from + Vector3.up * 1.4f, 0.3f, -way, 2.6f, mask, QueryTriggerInteraction.Ignore))
                        {
                            open++;
                            if (open < 6) Say(false, $"open way to {d.domeName} at angle {a}, height {y}");
                        }
                    }
            Say(open > 0, $"ways onto the dome glass from outside: {open} of {tried}");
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
