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

            float vis20 = DesertSandstorm.Through(Vector3.zero, new Vector3(20f, 0f, 0f));
            Debug.Log($"[LR2] DESERT CHECK storm={DesertSandstorm.Strength:F2}, through20m={vis20:F3}, bad={bad}");
            if (LR2RunFlags.HasFlag("-lr2DesertQuit")) Application.Quit(bad > 0 ? 1 : 0);
        }
    }
}
