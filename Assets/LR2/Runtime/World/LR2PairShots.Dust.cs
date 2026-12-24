using System.Collections;
using System.Linq;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using UnityEngine;

namespace LR2.World
{
    internal sealed partial class LR2PairShots
    {
        /// <summary>
        /// 12-23, <c>-lr2PairParts dust</c> (with <c>-lr2DustSim -lr2Breach -lr2Collapse -lr2Bricks -lr2Look</c>; <c>-lr2DarkAt 0.55</c> for the dark; the same with
        /// <c>-lr2NoDustSim</c> shows the old puffs): the simulated dust. A brick wall and a plastered one of this map each take a grenade: pictures 0.2, 0.6,
        /// 1.5, 4, 8, 15, 30 and 60 s after it from the side of the grenade (<c>_a</c>) and from behind the wall (<c>_b</c>, in the room when there is one).
        /// Then the first kind once more on another wall: a burst of rounds passes through the cloud at 2.5 s and a soldier walks through it at 5 s.
        /// The log has what the eye sees through the cloud at each of the times, and what the simulation costs the main thread.
        /// </summary>
        private IEnumerator DustFilm(Vector3 outside, float outsideYaw)
        {
            for (int i = 0; i < 600 && LR2DustSim.Enabled && !LR2DustSim.IsReady; i++) yield return null;
            Alone(null);
            At(outside, outsideYaw);
            BoxCollider used = null;
            foreach (string kind in new[] { "Brick", "Render" })
            {
                string id = kind == "Brick" ? "dust_brick" : "dust_plaster";
                if (!FindWall(kind, outside, used, null, out var wall, out Vector3 stand, out Vector3 face)) { Debug.Log($"[LR2] PAIR SHOTS {id}: no such wall with a clear place in front on this map"); continue; }
                used = wall;
                DustViews(wall, stand, face, out Pose a, out Pose b, out Vector3 foot);
                At(stand - face * 3f, Mathf.Atan2(face.x, face.z) * Mathf.Rad2Deg);
                _drawer.pose = a;
                yield return Frames(60);
                yield return Shot(id + "_before_a", 0f);
                Vector3 blast = foot - face * 0.55f + Vector3.up * 0.35f;
                float start = Time.time, slowest = 0f;
                WallBreach.OnBlast(blast, 1f);
                LR2Blast.Frag(blast);
                foreach (float when in new[] { 0.2f, 0.6f, 1.5f, 4f, 8f, 15f, 30f, 60f })
                {
                    while (Time.time - start < when)
                    {
                        float from = Time.realtimeSinceStartup;
                        yield return null;
                        slowest = Mathf.Max(slowest, Time.realtimeSinceStartup - from);
                    }
                    // time stands still while both sides are taken
                    float speed = Time.timeScale;
                    Time.timeScale = 0f;
                    for (int i = 0; i < 2; i++)
                    {
                        _drawer.pose = i == 0 ? a : b;
                        for (int f = 0; f < 8; f++) yield return null;
                        yield return Shot($"{id}_{Mathf.RoundToInt(when * 10f):000}_{(i == 0 ? 'a' : 'b')}", 0f);
                    }
                    _drawer.pose = a;
                    Time.timeScale = speed;
                    Vector3 before = foot - face * 2.5f, behind = foot + face * 2.5f;
                    float low = LR2DustSim.Through(before + Vector3.up * 0.8f, behind + Vector3.up * 0.8f), high = LR2DustSim.Through(before + Vector3.up * 1.6f, behind + Vector3.up * 1.6f);
                    Debug.Log(System.FormattableString.Invariant($"[LR2] PAIR SHOTS {id} {when:0.0} s: seen through the hole {low * 100f:0.0} % at 0.8 m, {high * 100f:0.0} % at 1.6 m, slowest frame so far {slowest * 1000f:0} ms, {LR2DustSim.Describe()}"));
                }
            }

            // a soldier and rounds
            var other = _others.Concat(Combatant.All).FirstOrDefault(c => c != null && c.IsAlive && !c.IsLocalPlayer && c.GetComponent<SoldierController>() != null);
            if (other == null || !FindWall("Brick", outside, used, null, out var second, out Vector3 stand2, out Vector3 face2) && !FindWall("Render", outside, used, null, out second, out stand2, out face2))
            {
                Debug.Log("[LR2] PAIR SHOTS dust: no soldier or no further wall for the walk through the cloud");
                _drawer.pose = null;
                yield break;
            }
            var sc = other.GetComponent<SoldierController>();
            Alone(other);
            var bot = other.GetComponent<LR2.AI.BotController>();
            if (bot != null) bot.enabled = false;
            var puppet = new Puppet();
            sc.InputSource = puppet;
            DustViews(second, stand2, face2, out Pose view, out _, out Vector3 foot2);
            Vector3 across = Vector3.Cross(Vector3.up, face2);
            Vector3 lane = foot2 - face2 * 1.6f - across * 3.2f;
            float yaw = Mathf.Atan2(across.x, across.z) * Mathf.Rad2Deg;
            sc.Teleport(lane + Vector3.up * 0.05f, yaw);
            puppet.now.absoluteLook = true;
            puppet.now.aimYaw = yaw;
            _drawer.pose = view;
            yield return Frames(60);
            Vector3 at = foot2 - face2 * 0.55f + Vector3.up * 0.35f;
            WallBreach.OnBlast(at, 0.95f);
            LR2Blast.Frag(at);
            float begun = Time.time;
            while (Time.time - begun < 2.5f) yield return null;       // the cloud is still thick
            Vector3 gun = foot2 - face2 * 5f - across * 1.5f + Vector3.up * 1.4f, mark = foot2 + face2 * 3f + across * 0.6f + Vector3.up * 1.2f;
            for (int i = 0; i < 8; i++)
            {
                LR2DustSim.Shot(gun, mark + Vector3.up * (0.05f * (i % 3)), false);
                yield return Frames(5);
                if (i == 0 || i == 3 || i == 7) yield return HoleShot($"dust_rounds_{i}", 0f);
            }
            yield return Shot("dust_rounds_after", 0.6f);
            // the shooter's own view, along the way of his rounds
            _drawer.pose = Toward(gun - (mark - gun).normalized * 0.35f + Vector3.up * 0.13f, mark);
            for (int i = 0; i < 6; i++)
            {
                LR2DustSim.Shot(gun, mark + across * (0.12f * (i % 3 - 1)), false);
                yield return Frames(5);
                if (i == 0 || i == 5) yield return HoleShot($"dust_ahead_{i}", 0f);
            }
            for (int i = 0; i < 4; i++) yield return Shot($"dust_ahead_shut_{i}", 0.5f);
            _drawer.pose = view;
            while (Time.time - begun < 6.5f) yield return null;
            puppet.now.move = new Vector2(0f, 1f);
            for (int i = 0; i < 6; i++) yield return Shot($"dust_walk_{i}", 0.3f);
            puppet.now.move = Vector2.zero;
            _drawer.pose = null;
        }

        private static bool FindWall(string kind, Vector3 outside, BoxCollider but, BoxCollider also, out BoxCollider wall, out Vector3 stand, out Vector3 face)
        {
            wall = null;
            stand = face = default;
            foreach (var box in WallsByDistance(outside, 3f, 2.4f, but))
            {
                if (box == also || but != null && (box.bounds.center - but.bounds.center).sqrMagnitude < 36f) continue;
                var mat = box.GetComponent<MeshRenderer>().sharedMaterial;
                if (mat == null || !mat.name.Contains(kind) || !ClearStand(box, outside, 5f, out stand, out face)) continue;
                wall = box;
                return true;
            }
            return false;
        }

        private static void DustViews(BoxCollider wall, Vector3 stand, Vector3 face, out Pose a, out Pose b, out Vector3 foot)
        {
            Vector3 across = Vector3.Cross(Vector3.up, face);
            foot = wall.bounds.center - Vector3.up * wall.transform.lossyScale.y * 0.5f;
            Vector3 aim = foot + Vector3.up * 1.3f, eyeA = stand - face * 2.5f + Vector3.up * 1.65f + across * 1.6f, eyeB = foot + face * 5.5f - across * 1.4f + Vector3.up * 1.7f;
            // as far back as there is room
            if (Physics.Raycast(stand + Vector3.up * 1.65f, (eyeA - stand - Vector3.up * 1.65f).normalized, out var wallA, (eyeA - stand - Vector3.up * 1.65f).magnitude + 0.3f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                eyeA = stand + Vector3.up * 1.65f + (eyeA - stand - Vector3.up * 1.65f).normalized * Mathf.Max(0f, wallA.distance - 0.3f);
            Vector3 back = foot + face * 0.5f + Vector3.up * 1.7f;
            if (Physics.Raycast(back, (eyeB - back).normalized, out var wallB, (eyeB - back).magnitude + 0.3f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                eyeB = back + (eyeB - back).normalized * Mathf.Max(0.5f, wallB.distance - 0.3f);
            a = Toward(eyeA, aim);
            b = Toward(eyeB, aim);
        }
    }
}
