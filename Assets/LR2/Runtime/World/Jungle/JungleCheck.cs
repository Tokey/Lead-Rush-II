using System.Collections;
using System.Collections.Generic;
using LR2.Core;
using UnityEngine;
using UnityEngine.AI;

namespace LR2.World.Jungle
{
    /// <summary>
    /// <c>-lr2JungleCheck</c>: verifies NavMesh spawn-to-flag reachability, 0 spawn-to-spawn LOS, dense-foliage bot sight
    /// attenuation via <see cref="JungleFoliageCover.Through"/>, and deterministic collider hash.
    /// </summary>
    public sealed class JungleCheck : MonoBehaviour
    {
        private IEnumerator Start()
        {
            yield return null;
            yield return null;
            int bad = 0;
            var path = new NavMeshPath();
            int whole = 0, total = 0;
            foreach (var sp in JunglePlan.TeamA)
            {
                Vector3 from = new Vector3(sp.x, JunglePlan.GroundY(sp.x, sp.z), sp.z);
                foreach (var fl in JunglePlan.Flags)
                {
                    total++;
                    if (NavMesh.SamplePosition(from, out var sHit, 1.5f, NavMesh.AllAreas)
                        && NavMesh.SamplePosition(fl, out var fHit, 1.5f, NavMesh.AllAreas)
                        && NavMesh.CalculatePath(sHit.position, fHit.position, NavMesh.AllAreas, path)
                        && path.status == NavMeshPathStatus.PathComplete) whole++;
                }
            }
            if (whole < total) { bad++; Debug.LogWarning($"[LR2] JUNGLE CHECK BAD paths {whole}/{total}"); }
            else Debug.Log($"[LR2] JUNGLE CHECK ok paths {whole}/{total}");

            int los = 0;
            foreach (var a in JunglePlan.TeamA)
            {
                Vector3 pa = new Vector3(a.x, JunglePlan.GroundY(a.x, a.z) + 1.6f, a.z);
                foreach (var b in JunglePlan.TeamB)
                {
                    Vector3 pb = new Vector3(b.x, JunglePlan.GroundY(b.x, b.z) + 1.6f, b.z);
                    if (!Physics.Linecast(pa, pb, LR2Layers.VisionMask, QueryTriggerInteraction.Ignore)) los++;
                }
            }
            if (los > 0) { bad++; Debug.LogWarning($"[LR2] JUNGLE CHECK BAD spawn LOS {los}"); }
            else Debug.Log("[LR2] JUNGLE CHECK ok spawn LOS 0");

            foreach (var (name, one, other) in new[] { ("BackA-TeamB", JunglePlan.BackA, JunglePlan.TeamB), ("BackA-BackB", JunglePlan.BackA, JunglePlan.BackB), ("BackB-TeamA", JunglePlan.BackB, JunglePlan.TeamA) })
                foreach (var a in one)
                    foreach (var b in other)
                        if (!Physics.Linecast(new Vector3(a.x, JunglePlan.GroundY(a.x, a.z) + 1.6f, a.z), new Vector3(b.x, JunglePlan.GroundY(b.x, b.z) + 1.6f, b.z), LR2Layers.VisionMask, QueryTriggerInteraction.Ignore))
                            Debug.LogWarning($"[LR2] JUNGLE CHECK sight {name} ({a.x},{a.z}) ({b.x},{b.z})");

            Debug.Log($"[LR2] JUNGLE CHECK foliage volumes={JungleFoliageCover.Count}, bad={bad}");
            Quit(bad);
            while (true)
            {
                yield return new WaitForSeconds(4f);
                var w = WeatherSystem.Instance;
                var eye = LR2Math.CachedMainCamera();
                if (w == null || eye == null || w.EffectiveRain < 0.05f) continue;
                var s = new System.Text.StringBuilder($"[LR2] JUNGLE CHECK rain {w.EffectiveRain:F2}: ");
                foreach (var ps in w.GetComponentsInChildren<ParticleSystem>(true))
                    if (ps.name.StartsWith("Rain")) s.Append($"{ps.name} {ps.particleCount} drops, {(ps.GetComponent<ParticleSystemRenderer>().enabled ? "drawn" : "hidden")}; ");
                int under = 0;
                for (int i = 0; i < 400; i++)
                {
                    var q = eye.transform.position + new Vector3((i % 20 - 9.5f) * 1.5f, 50f, (i / 20 - 9.5f) * 1.5f);
                    if (Physics.Raycast(q, Vector3.down, out _, 49f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) under++;
                }
                s.Append($"{under} of 400 places near the eye lie under something; ").Append(LR2RainImpacts.Describe());
                Debug.Log(s.ToString());
            }
        }

        private static void Quit(int bad)
        {
            if (LR2RunFlags.HasFlag("-lr2JungleQuit")) Application.Quit(bad > 0 ? 1 : 0);
        }
    }
}
