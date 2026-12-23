using System.Collections;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using UnityEngine;

namespace LR2.World
{
    internal sealed partial class LR2PairShots
    {
        /// <summary>
        /// 12-22, <c>-lr2PairParts bricks</c> (with <c>-lr2Breach -lr2Collapse -lr2Bricks -lr2Look</c>; the same with <c>-lr2NoBricks</c>
        /// shows the old look): a brick wall and a plastered one of this map. Each takes a grenade; pictures before it and 0.1, 0.4, 1 and 3 s after
        /// it from both sides (<c>_a</c> where the grenade lay, <c>_b</c> behind the wall; time stands still while both are taken), then the
        /// rim and the heap from close by. Then a burst of rifle rounds at one place of the next wall of that kind.
        /// </summary>
        private IEnumerator BrickFilm(Vector3 outside, float outsideYaw)
        {
            Alone(null);
            At(outside, outsideYaw);
            foreach (string kind in new[] { "Brick", "Render" })
            {
                string id = kind == "Brick" ? "bricks_bare" : "bricks_coat";
                BoxCollider wall = null, second = null;
                Vector3 stand = default, face = default, stand2 = default, face2 = default;
                foreach (var box in WallsByDistance(outside, 3.4f, 2.4f, null))
                {
                    var mat = box.GetComponent<MeshRenderer>().sharedMaterial;
                    if (mat == null || !mat.name.Contains(kind)) continue;
                    if (wall == null) { if (ClearStand(box, outside, 5f, out stand, out face)) wall = box; }
                    else if (ClearStand(box, outside, 4f, out stand2, out face2)) { second = box; break; }
                }
                if (wall == null) { Debug.Log($"[LR2] PAIR SHOTS {id}: no such wall with a clear place in front on this map"); continue; }

                Vector3 scale = wall.transform.lossyScale, across = Vector3.Cross(Vector3.up, face);
                Vector3 foot = wall.bounds.center - Vector3.up * scale.y * 0.5f, aim = foot + Vector3.up * 1.1f;
                Vector3 eyeA = stand + Vector3.up * 1.6f + across * 0.9f, eyeB = foot + face * 4.2f - across * 1.2f + Vector3.up * 1.7f;
                // behind the wall as far back as the room lets it
                Vector3 back = foot + face * 0.5f + Vector3.up * 1.7f;
                if (Physics.Raycast(back, (eyeB - back).normalized, out var stop, (eyeB - back).magnitude + 0.3f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                    eyeB = back + (eyeB - back).normalized * Mathf.Max(0.5f, stop.distance - 0.3f);
                At(stand, Mathf.Atan2(face.x, face.z) * Mathf.Rad2Deg);
                Pose a = Toward(eyeA, aim), b = Toward(eyeB, aim);

                IEnumerator Both(string name)
                {
                    float speed = Time.timeScale;
                    Time.timeScale = 0f;
                    for (int i = 0; i < 2; i++)
                    {
                        _drawer.pose = i == 0 ? a : b;
                        for (int f = 0; f < 8; f++) yield return null;
                        yield return Shot($"{id}_{name}_{(i == 0 ? 'a' : 'b')}", 0f);
                    }
                    _drawer.pose = a;
                    Time.timeScale = speed;
                }

                _drawer.pose = a;
                yield return Frames(60);
                yield return Both("before");
                Vector3 blast = foot - face * 0.55f + Vector3.up * 0.35f;
                int holes = WallBreach.HolesOpened, falls = CellWall.Collapses;
                float start = Time.time, slowest = 0f;
                WallBreach.OnBlast(blast, 1f);
                LR2Blast.Frag(blast);
                foreach (float when in new[] { 0.1f, 0.4f, 1f, 3f })
                {
                    while (Time.time - start < when)
                    {
                        float from = Time.realtimeSinceStartup;
                        yield return null;
                        slowest = Mathf.Max(slowest, Time.realtimeSinceStartup - from);
                    }
                    yield return Both(Mathf.RoundToInt(when * 10f).ToString("00"));
                }
                var cells = wall.GetComponent<CellWall>();
                float big = cells != null ? cells.BiggestHole : 0f;
                Debug.Log(System.FormattableString.Invariant($"[LR2] PAIR SHOTS {id}: wall {wall.transform.parent?.name}/{wall.name} {scale} at {foot}, holes {WallBreach.HolesOpened - holes}, biggest {big:0.00} m, falls {CellWall.Collapses - falls}, loose masonry in the air {LR2BrickFall.Flying}, lying {LR2BrickFall.Lying}, slowest frame {slowest * 1000f:0} ms"));
                // the rim at a slant, and what lies under it on both sides
                Vector3 rim = foot + Vector3.up * 1.2f + across * Mathf.Clamp(big * 0.9f, 0.4f, 1.2f);
                _drawer.pose = Toward(rim - face * 0.8f - across * 0.8f + Vector3.up * 0.1f, rim);
                yield return Shot(id + "_rim", 0.5f);
                _drawer.pose = Toward(foot + face * 2.2f + across * 0.7f + Vector3.up * 1.15f, foot + face * 0.7f + Vector3.up * 0.1f);
                yield return Shot(id + "_heap", 0.3f);
                _drawer.pose = Toward(foot - face * 2.4f + across * 0.7f + Vector3.up * 1.3f, foot - face * 0.6f + Vector3.up * 0.1f);
                yield return Shot(id + "_heap_front", 0.3f);
                _drawer.pose = null;
                if (second == null) { Debug.Log($"[LR2] PAIR SHOTS {id}: no second wall for the rounds"); continue; }

                // a rifle: 30 rounds within a hand's breadth, then 30 more
                At(stand2, Mathf.Atan2(face2.x, face2.z) * Mathf.Rad2Deg);
                Vector3 mark = second.bounds.center - Vector3.up * (second.transform.lossyScale.y * 0.5f - 1.4f), eye = stand2 + Vector3.up * 1.6f, side = Vector3.Cross(Vector3.up, face2);
                _drawer.pose = Toward(mark - face2 * 1.5f + side * 0.5f + Vector3.up * 0.1f, mark);
                yield return Frames(50);
                yield return Shot(id + "_rounds_0", 0f);
                for (int n = 1; n <= 60; n++)
                {
                    float turn = n * 2.39996f, off = 0.09f * Mathf.Sqrt((n % 30) / 30f);
                    Vector3 dir = (mark + side * (Mathf.Cos(turn) * off) + Vector3.up * (Mathf.Sin(turn) * off) - eye).normalized;
                    if (Physics.Raycast(eye, dir, out var hit, 30f, LR2Layers.BulletMask, QueryTriggerInteraction.Ignore))
                    {
                        var surface = SurfaceDetector.Detect(hit.collider);
                        ImpactSystem.SpawnBulletImpact(hit.point, hit.normal, dir, surface, false, hit.collider.transform, true);
                        WallBreach.OnBulletHit(hit.collider, hit.point, hit.normal, dir, surface);
                    }
                    yield return Frames(Mathf.Max(1, Mathf.RoundToInt(0.085f / Step)));
                    if (n == 10 || n == 30 || n == 60) yield return Shot($"{id}_rounds_{n}", n == 10 ? 0.1f : 1.5f);
                }
                _drawer.pose = null;
            }
        }

        private static Pose Toward(Vector3 eye, Vector3 at) => new Pose(eye, Quaternion.LookRotation(at - eye));
    }
}
