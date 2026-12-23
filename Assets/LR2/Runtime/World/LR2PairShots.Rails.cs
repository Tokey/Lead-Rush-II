using System.Collections;
using System.Collections.Generic;
using LR2.Core;
using LR2.FX;
using UnityEngine;

namespace LR2.World
{
    internal sealed partial class LR2PairShots
    {
        /// <summary>
        /// 12-22, <c>-lr2PairParts rails</c> (with <c>-lr2BentMetal -lr2Look -lr2WeaponFxV2</c>): railings under fire. For a rail of a deck, of
        /// a stair and (Saltworks) of the quay: whole, after 1, 3, 6 and 12 rounds of 5.45 from 7 m, each from close by, from the other side and
        /// from 6 m; then a grenade 2 m from the next rail, and one right beside it.
        /// </summary>
        private IEnumerator RailsFilm(Vector3 outside, float outsideYaw)
        {
            var metal = LR2BentMetal.Instance;
            if (metal == null) { Debug.Log("[LR2] PAIR SHOTS rails: off (needs -lr2BentMetal)"); yield break; }
            var spots = metal.Spots();
            Debug.Log("[LR2] PAIR SHOTS rails: " + LR2BentMetal.Last + $"; {spots.Count} top rails");
            Alone(null);
            At(outside, outsideYaw);
            var kinds = new List<(string name, LR2BentMetal.Spot spot, float side)>();
            void Pick(string name, System.Predicate<LR2BentMetal.Spot> like, int skip)
            {
                foreach (var s in spots)
                {
                    if (!like(s)) continue;
                    float side = FreeSide(s);
                    if (side == 0f || skip-- > 0) continue;
                    kinds.Add((name, s, side));
                    return;
                }
                Debug.Log($"[LR2] PAIR SHOTS rails: no free view of a rail for {name}");
            }
            Pick("deck", s => !s.stairs && !s.quay, 0);
            Pick("stair", s => s.stairs, 0);
            Pick("quay", s => s.quay, 6);
            foreach (var (name, spot, side) in kinds)
            {
                Vector3 mid = spot.middle, n = spot.normal * side;
                Vector3 from = mid + n * 7f + Vector3.up * 0.9f + spot.along * 0.8f;
                var random = new System.Random(4);
                float J(float r) => (float)(random.NextDouble() - 0.5) * r;
                int fired = 0;
                foreach (int upTo in new[] { 0, 1, 3, 6, 12 })
                {
                    while (fired < upTo)
                    {
                        Vector3 aim = mid + Vector3.up * J(0.026f) + spot.along * J(0.05f);
                        metal.TestRound(from, aim + (aim - from).normalized * 2.5f, "AK-12");
                        fired++;
                        yield return Frames(6);
                    }
                    yield return Views($"rails_{name}_{upTo:00}", mid, n, spot.along);
                    Debug.Log($"[LR2] PAIR SHOTS rails: {name} after {upTo} rounds: {metal.Describe()}");
                }
            }
            int blasts = 0;
            for (int i = 0; i < spots.Count && blasts < 2; i++)
            {
                var s = spots[i];
                float side = FreeSide(s);
                if (s.stairs || side == 0f || kinds.Exists(k => (k.spot.middle - s.middle).magnitude < 3f)) continue;
                Vector3 n = s.normal * side;
                Vector3 at = s.middle + n * (blasts == 0 ? 2f : 0.5f) - Vector3.up * (blasts == 0 ? 0.85f : 0.4f);
                string name = blasts == 0 ? "rails_blast_2m" : "rails_blast_near";
                yield return Views(name + "_before", s.middle, n, s.along);
                metal.TestBlast(at);
                LR2Blast.Frag(at);
                yield return Frames(300);       // smoke and dust go
                yield return Views(name + "_after", s.middle, n, s.along);
                Debug.Log($"[LR2] PAIR SHOTS rails: {name} at {at}: {metal.Describe()}");
                blasts++;
            }
            _drawer.pose = null;
            At(outside, outsideYaw);
            yield return Frames(4);
        }

        private IEnumerator Views(string name, Vector3 mid, Vector3 n, Vector3 along)
        {
            Pose Eye(Vector3 at, Vector3 look) => new Pose(at, Quaternion.LookRotation(look - at));
            _drawer.pose = Eye(mid + n * 0.45f + Vector3.up * 0.14f - along * 0.2f, mid);
            yield return Shot(name + "_close", 0.6f);
            _drawer.pose = Eye(mid - n * 0.45f + Vector3.up * 0.14f - along * 0.2f, mid);
            yield return Shot(name + "_back", 0.2f);
            _drawer.pose = Eye(mid + n * 5.6f + Vector3.up * 0.7f - along * 2f, mid - Vector3.up * 0.35f);
            yield return Shot(name + "_6m", 0.2f);
        }

        /// <summary>1 or -1: the side of the rail with 7 m of free view, 0: none.</summary>
        private static float FreeSide(LR2BentMetal.Spot s)
        {
            foreach (float side in new[] { 1f, -1f })
            {
                Vector3 n = s.normal * side, up = Vector3.up * 0.1f;
                if (!Physics.Raycast(s.middle + n * 0.15f + up, n * 7f + Vector3.up * 0.8f + s.along * 0.8f, 7.1f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)
                    && !Physics.Raycast(s.middle + n * 0.15f + up, n * 5.6f + Vector3.up * 0.6f - s.along * 2f, 6f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) return side;
            }
            return 0f;
        }
    }
}
