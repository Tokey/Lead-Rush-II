using System.Collections;
using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using LR2.Weapons;
using LR2.World;
using UnityEngine;

namespace LR2.Net
{
    /// <summary>
    /// B329: <c>-lr2NetWallShots [n]</c> on the server of a scripted match brings n building walls down (4), spread over the map: 40 rounds
    /// into one place, three blasts side by side, more rounds while it falls. Then it breaks props, a dumpster and lamps, and at the end two large roofs. Nobody has
    /// to stand there. Whether the clients end up with the same map is in the logs of both (Tools/compare_net_walls.py).
    /// </summary>
    internal static class NetWallTest
    {
        public static IEnumerator Run(int count)
        {
            while (MatchManager.Instance == null || MatchManager.Instance.State != MatchState.Playing) yield return null;
            yield return new WaitForSecondsRealtime(3f);
            var boxes = new List<BoxCollider>();
            var props = new List<IDamageable>();
            var parts = new List<IDamageable>();
            var lamps = new List<IDamageable>();
            NetWorld.ForTest(boxes, props, parts, lamps);
            var low = boxes.FindAll(b => Place(b, out _, out _, out _, 1f));
            boxes.RemoveAll(b => !Place(b, out _, out _, out _));
            if (boxes.Count == 0) boxes = low;     // Mars has only breast-high plates
            Say($"{boxes.Count} walls with a free side, {props.Count} props, {parts.Count} dumpster parts, {lamps.Count} lamps");

            for (int n = 0; n < count && n < boxes.Count; n++)
            {
                var box = boxes[count >= boxes.Count ? n : n * boxes.Count / count];
                if (box == null || !Place(box, out Vector3 foot, out Vector3 along, out Vector3 side, 1f)) continue;
                float tall = Mathf.Min(1f, box.transform.lossyScale.y / 2.2f);
                int holes = WallBreach.HolesOpened, falls = CellWall.Collapses;
                yield return Rounds(foot + Vector3.up * (1.4f * tall), along, side, 40);
                int shot = WallBreach.HolesOpened - holes;
                yield return new WaitForSecondsRealtime(1f);
                for (int k = -1; k <= 1; k++)
                {
                    Vector3 at = foot + Vector3.up * (0.8f * tall) + along * (0.9f * k) + side * 0.3f;
                    WallBreach.OnBlast(at, 1f);
                    GameEvents.RaiseNoise(null, at, 48f, NoiseType.Explosion, "test");
                    yield return null;
                }
                yield return Rounds(foot + Vector3.up * (1.7f * tall) + along * 1.6f, along, side, 30);
                yield return new WaitForSecondsRealtime(4f);
                Say(System.FormattableString.Invariant($"wall {n + 1} of {count}: holes by rounds {shot}, by blasts {WallBreach.HolesOpened - holes - shot}, falls {CellWall.Collapses - falls}, {WallBreach.PathOf(box.transform, true)}"));
            }

            props.Sort((a, b) => ((DestructibleProp)b).explosive.CompareTo(((DestructibleProp)a).explosive));     // a drum with its chain first
            yield return Things("props", props, 4, 0.7f);
            yield return Things("dumpster parts", parts, 8, 0.2f);
            yield return Things("lamps, the glass", lamps, 4, 0.3f, 1f, DamageType.Bullet);
            yield return Things("lamps, the fixture", lamps, 2, 0.3f);
            yield return Roofs(2);
            Say("done");
        }

        /// <summary>Blasts along the feet of both long sides of a large roof until a panel of it comes down.</summary>
        private static IEnumerator Roofs(int count)
        {
            var boxes = new List<BoxCollider>(LR2RoofPanels.Boxes);
            for (int n = 0; n < count && n < boxes.Count; n++)
            {
                var box = boxes[n * boxes.Count / count];
                var t = box.transform;
                Vector3 mid = t.TransformPoint(box.center), size = Vector3.Scale(box.size, t.lossyScale);
                bool longX = size.x >= size.z;
                Vector3 along = longX ? t.right : t.forward, across = longX ? t.forward : t.right;
                float half = (longX ? size.x : size.z) * 0.5f, deep = (longX ? size.z : size.x) * 0.5f;
                int blasts = 0;
                for (int pass = 0; pass < 6; pass++)
                {
                    Vector3 foot = mid + across * ((deep + 0.35f) * (pass % 2 == 0 ? 1f : -1f));
                    float floor = Physics.Raycast(foot, Vector3.down, out var under, 30f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) ? under.point.y : 0f;
                    for (float x = -half + 0.8f; x < half && blasts < 60 && LR2RoofPanels.GoneOf(box) == 0UL; x += 1.6f)
                    {
                        Vector3 at = foot + along * x;
                        at.y = floor + 0.8f + 1.1f * (pass / 2);
                        WallBreach.OnBlast(at, 1f);
                        blasts++;
                        yield return new WaitForSecondsRealtime(0.25f);
                    }
                }
                yield return new WaitForSecondsRealtime(3f);
                Say($"roof {n + 1} of {count}: {blasts} blasts, panels gone {LR2RoofPanels.GoneOf(box):x}, {WallBreach.PathOf(t, true)}");
            }
        }

        private static void Say(string what) => Debug.Log("[LR2] B329 net walls test: " + what);

        /// <summary>A wall with room for three blasts, and the side from which it is free. False: not one for this test.</summary>
        private static bool Place(BoxCollider box, out Vector3 foot, out Vector3 along, out Vector3 side, float least = 2.2f)
        {
            foot = along = side = default;
            var t = box != null ? box.transform : null;
            if (t == null || !box.enabled || !CellWall.IsWallShape(t, box, out bool lenZ)) return false;
            Vector3 s = t.lossyScale;
            if (Mathf.Max(s.x, s.z) < 4.4f || s.y < least) return false;
            var surface = SurfaceDetector.Detect(box);
            if (surface == SurfaceType.Glass || surface == SurfaceType.Fabric) return false;
            foot = t.position - Vector3.up * (s.y * 0.5f);
            along = lenZ ? t.forward : t.right;
            Vector3 across = lenZ ? t.right : t.forward;
            float half = Mathf.Min(s.x, s.z) * 0.5f;
            foot += across * half;
            float tall = Mathf.Min(1f, s.y / 2.2f);
            if (Free(box, foot, along, across, tall)) { side = across; return true; }
            foot -= across * (2f * half);
            side = -across;
            return Free(box, foot, along, side, tall);
        }

        private static bool Free(BoxCollider box, Vector3 foot, Vector3 along, Vector3 side, float tall)
        {
            for (int k = -1; k <= 2; k++)
            {
                Vector3 from = foot + Vector3.up * ((k == 2 ? 1.4f : 0.8f) * tall) + along * (k == 2 ? 0f : 0.9f * k) + side * 1.2f;
                if (Physics.CheckSphere(from, 0.1f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) return false;
                if (!Physics.Raycast(from, -side, out var hit, 1.4f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) || hit.collider != box) return false;
            }
            return true;
        }

        private static IEnumerator Rounds(Vector3 mark, Vector3 along, Vector3 side, int rounds)
        {
            for (int k = 0; k < rounds; k++)
            {
                float a = k * 2.399963f, r = 0.07f * Mathf.Sqrt((k % 9) / 9f);
                Vector3 from = mark + side * 1.2f + along * (r * Mathf.Cos(a)) + Vector3.up * (r * Mathf.Sin(a));
                Ballistics.Fire(null, null, from, -side, from, false, null);
                if (k % 2 == 1) yield return null;
            }
        }

        private static IEnumerator Things(string what, List<IDamageable> list, int count, float wait, float amount = 999f, DamageType type = DamageType.Explosion)
        {
            int broken = 0;
            for (int i = 0; i < list.Count && broken < count; i++)
            {
                if (!(list[i] is Component c) || c == null || !c.gameObject.activeInHierarchy || !list[i].CanBeDamaged) continue;
                var info = new DamageInfo { amount = amount, type = type, point = c.transform.position, normal = Vector3.up, direction = Vector3.down, force = 40f };
                list[i].ApplyDamage(ref info);
                broken++;
                yield return new WaitForSecondsRealtime(wait);
            }
            Say(what + ": " + broken);
        }
    }
}
