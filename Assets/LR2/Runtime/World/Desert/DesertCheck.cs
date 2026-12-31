using System.Collections;
using LR2.Core;
using UnityEngine;
using UnityEngine.AI;

namespace LR2.World.Desert
{
    /// <summary>
    /// <c>-lr2DesertCheck</c>: verifies NavMesh spawn-to-flag reachability, 0 spawn-to-spawn LOS, and sandstorm
    /// <see cref="DesertSandstorm.Through"/> opacity check.
    /// </summary>
    public sealed class DesertCheck : MonoBehaviour
    {
        private IEnumerator Start()
        {
            yield return null;
            yield return null;
            int bad = 0;
            var path = new NavMeshPath();
            int whole = 0, total = 0;
            foreach (var sp in DesertPlan.TeamA)
            {
                Vector3 from = new Vector3(sp.x, DesertPlan.GroundY(sp.x, sp.z), sp.z);
                foreach (var fl in DesertPlan.Flags)
                {
                    total++;
                    if (NavMesh.SamplePosition(from, out var sHit, 1.5f, NavMesh.AllAreas)
                        && NavMesh.SamplePosition(fl, out var fHit, 1.5f, NavMesh.AllAreas)
                        && NavMesh.CalculatePath(sHit.position, fHit.position, NavMesh.AllAreas, path)
                        && path.status == NavMeshPathStatus.PathComplete) whole++;
                }
            }
            if (whole < total) { bad++; Debug.LogWarning($"[LR2] DESERT CHECK BAD paths {whole}/{total}"); }
            else Debug.Log($"[LR2] DESERT CHECK ok paths {whole}/{total}");

            int los = 0;
            foreach (var a in DesertPlan.TeamA)
            {
                Vector3 pa = new Vector3(a.x, DesertPlan.GroundY(a.x, a.z) + 1.6f, a.z);
                foreach (var b in DesertPlan.TeamB)
                {
                    Vector3 pb = new Vector3(b.x, DesertPlan.GroundY(b.x, b.z) + 1.6f, b.z);
                    if (!Physics.Linecast(pa, pb, LR2Layers.VisionMask, QueryTriggerInteraction.Ignore)) los++;
                }
            }
            if (los > 0) { bad++; Debug.LogWarning($"[LR2] DESERT CHECK BAD spawn LOS {los}"); }
            else Debug.Log("[LR2] DESERT CHECK ok spawn LOS 0");

            bad += Places();

            float vis20 = DesertSandstorm.Through(Vector3.zero, new Vector3(20f, 0f, 0f));
            Debug.Log($"[LR2] DESERT CHECK storm={DesertSandstorm.Strength:F2}, through20m={vis20:F3}, bad={bad}");
            if (LR2RunFlags.HasFlag("-lr2DesertQuit")) Application.Quit(bad > 0 ? 1 : 0);
        }

        /// <summary>Every fixed point: room for a body, on the NavMesh, and a whole way to the market flag.</summary>
        private static int Places()
        {
            int bad = 0, seen = 0;
            var path = new NavMeshPath();
            if (!NavMesh.SamplePosition(DesertPlan.Flags[1], out var home, 1.5f, NavMesh.AllAreas)) return 1;
            void One(string kind, Vector3 p)
            {
                seen++;
                float y = p.y > 0.1f || p.y < -0.5f ? p.y : DesertPlan.GroundY(p.x, p.z);
                var at = new Vector3(p.x, y, p.z);
                string what = "";
                foreach (var col in Physics.OverlapCapsule(at + Vector3.up * 0.75f, at + Vector3.up * 1.5f, 0.4f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                    what += " inside " + col.name + " " + col.bounds.center;
                if (!NavMesh.SamplePosition(at, out var hit, 1.2f, NavMesh.AllAreas)) what += " no NavMesh";
                // the crates and stations are things themselves: near a way is enough
                else if (!NavMesh.CalculatePath(hit.position, home.position, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete)
                    what += " no way to the market (stops at " + (path.corners.Length > 0 ? path.corners[path.corners.Length - 1].ToString() : "once") + ")";
                if (what.Length == 0) return;
                bad++;
                Debug.LogWarning($"[LR2] DESERT CHECK BAD {kind} {p}:{what}");
            }
            void All(string kind, Vector3[] list) { foreach (var p in list) One(kind, p); }
            All("teamA", DesertPlan.TeamA); All("backA", DesertPlan.BackA); All("teamB", DesertPlan.TeamB); All("backB", DesertPlan.BackB);
            All("duel", DesertPlan.Duel); All("ffa", DesertPlan.Ffa); All("flag", DesertPlan.Flags); All("station", DesertPlan.GrenadeStations);
            All("drop", DesertPlan.Drops);
            All("post", new[] { new Vector3(-24f, 0.2f, -6f), new Vector3(26f, 0.2f, -10f), new Vector3(-4.5f, DesertPlan.WadiY, -16f), new Vector3(-2f, DesertPlan.WadiY, 1f), new Vector3(-2f, DesertPlan.WadiY, 20f) });
            if (bad == 0) Debug.Log($"[LR2] DESERT CHECK ok {seen} places free and reachable");
            return bad > 0 ? 1 : 0;
        }
    }
}
