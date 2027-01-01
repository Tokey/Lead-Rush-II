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
            Vector3 Eye(Vector3 p) => new Vector3(p.x, (p.y < -0.5f ? p.y : DesertPlan.GroundY(p.x, p.z)) + 1.6f, p.z);
            void Sight(Vector3 a, Vector3 b, string pair)
            {
                if (Physics.Linecast(Eye(a), Eye(b), LR2Layers.VisionMask, QueryTriggerInteraction.Ignore)) return;
                los++;
                Debug.Log($"[LR2] DESERT CHECK sees {pair} {a} {b}");
            }
            // the back spawns open too, so they count as well as the front ones
            foreach (var one in new[] { DesertPlan.TeamA, DesertPlan.BackA })
                foreach (var two in new[] { DesertPlan.TeamB, DesertPlan.BackB })
                    foreach (var a in one)
                        foreach (var b in two) Sight(a, b, "team");
            for (int i = 0; i + 1 < DesertPlan.Duel.Length; i += 2) Sight(DesertPlan.Duel[i], DesertPlan.Duel[i + 1], "duel");
            if (los > 0) { bad++; Debug.LogWarning($"[LR2] DESERT CHECK BAD spawn LOS {los}"); }
            else Debug.Log("[LR2] DESERT CHECK ok spawn LOS 0");

            bad += Places();

            float vis20 = DesertSandstorm.Through(Vector3.zero, new Vector3(20f, 0f, 0f));
            Debug.Log($"[LR2] DESERT CHECK storm={DesertSandstorm.Strength:F2}, through20m={vis20:F3}, bad={bad}");
            if (LR2RunFlags.HasFlag("-lr2DesertFoes")) yield return Statues();
            if (LR2RunFlags.HasFlag("-lr2DesertQuit")) Application.Quit(bad > 0 ? 1 : 0);
        }

        /// <summary>For pictures: the two soldiers of the round as still figures in the oil field, so that views with and without a change can be compared.</summary>
        private static IEnumerator Statues()
        {
            // along the road: 9, 15, 20 and 27 m before a camera at (22.5, -18), on the tar and on the sand beside it
            var at = new[] { new Vector3(21.3f, 0f, -9f), new Vector3(24.2f, 0f, -3f), new Vector3(26.4f, 0f, 2f), new Vector3(22.6f, 0f, 9f) };
            var all = new Combat.Combatant[0];
            for (float end = Time.time + 40f; all.Length < 2 && Time.time < end;)
            {
                yield return new WaitForSeconds(0.5f);
                all = Object.FindObjectsByType<Combat.Combatant>(FindObjectsInactive.Exclude);
            }
            yield return new WaitForSeconds(1f);
            int put = 0;
            foreach (var who in all)
            {
                if (who == Combat.Combatant.FindLocalPlayer()) continue;
                foreach (var p in at)
                {
                    var home = new GameObject("Statue").transform;
                    home.SetPositionAndRotation(who.transform.position, who.transform.rotation);
                    foreach (var s in who.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    {
                        if (s.sharedMesh == null) continue;
                        var m = new Mesh();
                        s.BakeMesh(m, true);
                        var go = new GameObject(s.name);
                        go.transform.SetParent(home, false);
                        go.transform.SetPositionAndRotation(s.transform.position, s.transform.rotation);
                        go.transform.localScale = s.transform.lossyScale;
                        go.AddComponent<MeshFilter>().sharedMesh = m;
                        go.AddComponent<MeshRenderer>().sharedMaterials = s.sharedMaterials;
                    }
                    home.SetPositionAndRotation(new Vector3(p.x + put * 1.1f, DesertPlan.GroundY(p.x, p.z), p.z), Quaternion.Euler(0f, 180f, 0f));
                }
                put++;
            }
            Debug.Log($"[LR2] DESERT CHECK statues of {put} soldiers");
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
