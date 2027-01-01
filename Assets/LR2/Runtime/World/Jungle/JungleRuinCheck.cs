using System.Collections;
using LR2.Core;
using UnityEngine;

namespace LR2.World.Jungle
{
    /// <summary><c>-lr2JungleCheck</c>: names the pairs of spawns of the two teams that see each other, so they can be covered.</summary>
    public sealed class JungleRuinCheck : MonoBehaviour
    {
        private IEnumerator Start()
        {
            yield return null;
            yield return null;
            foreach (var a in JunglePlan.TeamA)
                foreach (var b in JunglePlan.TeamB)
                {
                    Vector3 pa = new Vector3(a.x, JunglePlan.GroundY(a.x, a.z) + 1.6f, a.z);
                    Vector3 pb = new Vector3(b.x, JunglePlan.GroundY(b.x, b.z) + 1.6f, b.z);
                    if (!Physics.Linecast(pa, pb, LR2Layers.VisionMask, QueryTriggerInteraction.Ignore)) Debug.Log($"[LR2] JUNGLE ruin sight A({a.x},{a.z}) B({b.x},{b.z})");
                }
        }
    }
}
