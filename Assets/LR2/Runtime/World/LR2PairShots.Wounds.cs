using System;
using System.Collections;
using System.IO;
using System.Linq;
using LR2.AI;
using LR2.Characters;
using LR2.Combat;
using LR2.FX;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// <c>-lr2PairParts wounds</c>: blood in the clothes from hits. A man on a stage is hit once in the arm, three times in the chest and twice
    /// in the leg (pictures from the front, the back and close), heals, is killed by three hits in one arm; then the player is hit and looks at
    /// his own arms and legs. Pictures wounds_*.png. <c>-lr2WoundOwnOnly</c>: the own body only.
    /// <c>-lr2WoundKillcam</c> with the killcam part: both are wounded before the kill.
    /// </summary>
    internal sealed partial class LR2PairShots
    {
        private IEnumerator WoundBoth(SoldierController enemy, Vector3 ahead)
        {
            foreach (var (who, way) in new[] { (enemy, -ahead), (_player, ahead) })
            {
                var chest = LR2Bones.Get(who.Animator, HumanBodyBones.Chest);
                var leg = LR2Bones.Get(who.Animator, HumanBodyBones.RightUpperLeg);
                foreach (var (bone, zone) in new[] { (chest, HitZone.UpperTorso), (leg, HitZone.Leg) })
                {
                    who.Health.CancelSpawnProtection();
                    var info = new DamageInfo { amount = 30f, type = DamageType.Bullet, zone = zone, point = bone.position - way * 0.1f, normal = -way, direction = way, weaponName = "wound test" };
                    who.Health.ApplyDamage(ref info);
                }
            }
            yield return new WaitForSeconds(5f);
        }

        private IEnumerator WoundsFilm(Vector3 outside, float yaw)
        {
            var other = _others.Concat(Combatant.All).FirstOrDefault(c => c != null && c.IsAlive && !c.IsLocalPlayer && c.GetComponent<SoldierController>() != null);
            if (other == null) { Debug.Log("[LR2] PAIR SHOTS wounds: no live soldier"); yield break; }
            var man = other.GetComponent<SoldierController>();
            Alone(other);
            if (other.TryGetComponent(out BotController brain)) brain.enabled = false;
            Vector3 home = outside;
            var stage = GameObject.CreatePrimitive(PrimitiveType.Cube);
            stage.name = "[LR2 wound stage]";
            stage.layer = LayerMask.NameToLayer("Default");
            stage.transform.localScale = new Vector3(60f, 1f, 60f);
            outside += Vector3.up * 60f;
            stage.transform.position = outside - Vector3.up * 0.5f;
            Concrete(stage);
            Physics.SyncTransforms();
            outside += Vector3.up * 0.05f;
            var puppet = new Puppet();
            var before = man.InputSource;
            man.InputSource = puppet;
            float face = yaw + 180f;
            Vector3 ahead = Quaternion.Euler(0f, face, 0f) * Vector3.forward;
            At(outside - Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * 8f, yaw);
            float fov = _drawer.view.fieldOfView;
            var hp = man.Health;
            float armourWas = hp.MaxArmor, ownArmour = _player.Health.MaxArmor;

            IEnumerator Fresh()
            {
                puppet.now = SoldierInput.Empty;
                puppet.now.absoluteLook = true;
                puppet.now.aimYaw = face;
                if (man.IsDead) man.Respawn(outside, face); else hp.Revive();
                man.Teleport(outside, face);
                man.SyncPositionImmediate(outside, face, 0f);
                hp.MaxArmor = 0f;
                hp.Regenerate = false;
                LR2Dismember.ClearWounds(man);
                yield return Frames(150);
                // the match's own respawn of a dead man comes late and takes him to a spawn point: back on the stage
                if ((man.transform.position - outside).sqrMagnitude > 4f) { man.Teleport(outside, face); yield return Frames(60); }
            }

            void HitAt(SoldierController who, HumanBodyBones a, HumanBodyBones b, float t, HitZone zone, float amount, Vector3 way)
            {
                var mirror = who.GetComponent<GenericBoneMirror>();
                Transform Bone(HumanBodyBones h) => mirror != null && mirror.GetVisualBone(h) != null ? mirror.GetVisualBone(h) : LR2Bones.Get(who.Animator, h);
                Vector3 at = Vector3.Lerp(Bone(a).position, Bone(b).position, t) - way * 0.1f;
                who.Health.CancelSpawnProtection();
                var info = new DamageInfo { amount = amount, type = DamageType.Bullet, zone = zone, point = at, normal = -way, direction = way, force = 30f, weaponName = "wound test" };
                who.Health.ApplyDamage(ref info);
            }

            IEnumerator Look(string name, float turn, float height, float range, float angle, Vector3? spot = null)
            {
                Vector3 middle = (spot ?? man.transform.position) + Vector3.up * height;
                Vector3 eye = middle + Quaternion.Euler(0f, man.Yaw + turn, 0f) * Vector3.forward * range + Vector3.up * 0.15f;
                _drawer.pose = new Pose(eye, Quaternion.LookRotation(middle - eye));
                _drawer.view.fieldOfView = angle;
                yield return Frames(3);
                yield return Shot("wounds_" + name, 0f);
                _drawer.pose = null;
                _drawer.view.fieldOfView = fov;
            }

            IEnumerator Round(string name)
            {
                yield return Look(name + "_front", 15f, 1.05f, 2.4f, 40f);
                yield return Look(name + "_back", 195f, 1.05f, 2.4f, 40f);
                yield return Look(name + "_left", -75f, 1.05f, 2.4f, 40f);
                yield return Look(name + "_right", 80f, 1.05f, 2.4f, 40f);
            }

            // -lr2WoundFilm: a moving picture instead (30 frames a second, film/f_####.png): hits, growth, healing, the arm coming off
            if (Core.LR2RunFlags.HasFlag("-lr2WoundFilm"))
            {
                yield return Fresh();
                Directory.CreateDirectory(Path.Combine(_folder, "film"));
                Time.captureFramerate = 30;
                int frame = 0;
                IEnumerator Take(float seconds, float turnFrom, float turnTo, float height, float range, Vector3? spot = null)
                {
                    int count = Mathf.RoundToInt(seconds * 30f);
                    for (int i = 0; i < count; i++)
                    {
                        float k = Mathf.SmoothStep(0f, 1f, i / (float)count);
                        Vector3 middle = (spot ?? outside) + Vector3.up * height;
                        Vector3 eye = middle + Quaternion.Euler(0f, face + Mathf.Lerp(turnFrom, turnTo, k), 0f) * Vector3.forward * range + Vector3.up * 0.15f;
                        _drawer.pose = new Pose(eye, Quaternion.LookRotation(middle - eye));
                        _drawer.path = Path.Combine(_folder, "film", $"f_{frame++:0000}.png");
                        yield return null;
                        while (_drawer.path != null) yield return null;
                    }
                }
                void Mark(string what) => Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS film: {what} at {frame / 30f:0.00} s"));

                yield return Take(1f, -28f, -20f, 1.2f, 1.45f);
                Mark("arm");
                HitAt(man, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, 0.5f, HitZone.Arm, 24f, -ahead);
                yield return Take(2.6f, -20f, -8f, 1.2f, 1.25f);
                Mark("chest");
                for (int i = 0; i < 3; i++)
                {
                    HitAt(man, HumanBodyBones.Chest, HumanBodyBones.Neck, 0.2f + i * 0.02f, HitZone.UpperTorso, 16f, -ahead);
                    yield return Take(0.45f, -8f + i * 4f, -4f + i * 4f, 1.25f, 1.65f);
                }
                yield return Take(1.8f, 4f, 16f, 1.25f, 1.65f);
                Mark("leg");
                for (int i = 0; i < 2; i++)
                {
                    HitAt(man, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, 0.55f + i * 0.06f, HitZone.Leg, 10f, -ahead);
                    yield return Take(0.4f, 16f, 16f, 0.9f, 1.75f);
                }
                yield return Take(2.2f, 16f, 6f, 0.9f, 1.75f);
                Mark("heal");
                hp.Regenerate = true;
                yield return Take(5f, 6f, -18f, 1.05f, 1.75f);
                Mark("three");
                yield return Fresh();
                Time.captureFramerate = 30;
                for (int i = 0; i < 3; i++)
                {
                    HitAt(man, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, 0.35f + i * 0.05f, HitZone.Arm, 22f, -ahead);
                    yield return Take(0.6f, -24f, -24f, 1.2f, 1.25f);
                }
                yield return Take(1.2f, -24f, -24f, 1.2f, 1.25f);
                Mark("kill");
                Vector3 fell = man.transform.position;
                HitAt(man, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, 0.4f, HitZone.Arm, 90f, -ahead);
                yield return Take(3f, -55f, -70f, 0.55f, 2.3f, fell);
                // the player's own sleeve: clean for a moment, then hit
                Mark("own");
                var self = _player.Health;
                self.MaxArmor = 0f;
                self.Regenerate = false;
                At(outside - Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * 8f, yaw);
                _drawer.pose = null;
                _drawer.view.fieldOfView = fov;
                for (int i = 0; i < 114; i++)
                {
                    if (i == 30) HitAt(_player, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, 0.45f, HitZone.Arm, 30f, -(Quaternion.Euler(0f, yaw, 0f) * Vector3.forward));
                    _drawer.path = Path.Combine(_folder, "film", $"f_{frame++:0000}.png");
                    yield return null;
                    while (_drawer.path != null) yield return null;
                }
                self.MaxArmor = ownArmour;
                self.Regenerate = true;
                self.Revive();
                Time.captureFramerate = 0;
                Debug.Log($"[LR2] PAIR SHOTS film: {frame} frames, dead {man.IsDead}, dismembered {LR2Dismember.Dismembered}");
                _drawer.pose = null;
                _drawer.view.fieldOfView = fov;
                hp.MaxArmor = armourWas;
                hp.Regenerate = true;
                man.InputSource = before;
                UnityEngine.Object.Destroy(stage);
                Alone(null);
                At(home, yaw);
                yield break;
            }

            // -lr2WoundOwnOnly: only the pictures of the own body
            if (!Core.LR2RunFlags.HasFlag("-lr2WoundOwnOnly"))
            {
                yield return Fresh();
                yield return Round("0clean");
                // once in the left arm, from the front
                HitAt(man, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, 0.5f, HitZone.Arm, 24f, -ahead);
                yield return Frames(20);
                yield return Look("1arm_early", 15f, 1.25f, 1.3f, 40f);
                yield return Frames(280);
                yield return Look("1arm_close", -20f, 1.25f, 1.3f, 40f);
                yield return Round("1arm");
                yield return Fresh();
                HitAt(man, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, 0.5f, HitZone.Arm, 24f, -ahead);
                yield return Frames(300);
                yield return Look("1rightarm_close", 20f, 1.25f, 1.3f, 40f);
                yield return Look("1rightarm_otherside", -20f, 1.25f, 1.3f, 40f);
                // three times in the same place of the chest
                yield return Fresh();
                for (int i = 0; i < 3; i++)
                {
                    HitAt(man, HumanBodyBones.Chest, HumanBodyBones.Neck, 0.25f + i * 0.02f, HitZone.UpperTorso, 18f, -ahead);
                    yield return Frames(30);
                    if (i == 0) yield return Look("2chest_one", 10f, 1.3f, 1.3f, 40f);
                }
                yield return Frames(300);
                yield return Look("2chest_close", 10f, 1.3f, 1.3f, 40f);
                yield return Round("2chest");
                // three times from behind: the back is in plain view
                yield return Fresh();
                for (int i = 0; i < 3; i++)
                {
                    HitAt(man, HumanBodyBones.Chest, HumanBodyBones.Neck, 0.2f + i * 0.02f, HitZone.UpperTorso, 18f, ahead);
                    yield return Frames(30);
                }
                yield return Frames(300);
                yield return Look("2back_close", 180f, 1.25f, 1.4f, 40f);
                // twice in the right leg
                yield return Fresh();
                for (int i = 0; i < 2; i++)
                {
                    HitAt(man, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, 0.5f + i * 0.06f, HitZone.Leg, 25f, -ahead);
                    yield return Frames(30);
                }
                yield return Frames(300);
                yield return Look("3leg_close", 5f, 0.7f, 1.6f, 40f);
                yield return Round("3leg");
                // heal: the same man with all of it, then dried
                HitAt(man, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, 0.5f, HitZone.Arm, 12f, -ahead);
                HitAt(man, HumanBodyBones.Chest, HumanBodyBones.Neck, 0.2f, HitZone.UpperTorso, 30f, -ahead);
                yield return Frames(300);
                yield return Look("4before_heal", 15f, 1.05f, 2.4f, 40f);
                yield return Look("4before_close", 12f, 1.15f, 1.5f, 40f);
                hp.Regenerate = true;
                for (int f = 0; f < 900 && hp.Current < hp.Max; f++) yield return null;
                yield return Frames(420);
                Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS wounds: healed to {hp.Current:0}"));
                yield return Round("4healed");
                yield return Look("4healed_close", 12f, 1.15f, 1.5f, 40f);
                // three hits in one arm, the fourth kills there
                yield return Fresh();
                for (int i = 0; i < 3; i++)
                {
                    HitAt(man, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, 0.35f + i * 0.05f, HitZone.Arm, 22f, -ahead);
                    yield return Frames(40);
                }
                yield return Frames(200);
                yield return Look("5arm_three", -20f, 1.15f, 1.3f, 40f);
                Vector3 spot = man.transform.position;
                HitAt(man, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, 0.4f, HitZone.Arm, 90f, -ahead);
                yield return Frames(40);
                Debug.Log($"[LR2] PAIR SHOTS wounds: dead {man.IsDead}, dismembered {LR2Dismember.Dismembered}, gore {Core.LR2Settings.Gore}");
                yield return Look("6death_early", -25f, 0.5f, 3.2f, 45f, spot);
                yield return Frames(60);
                yield return Look("6death_late", -30f, 0.3f, 2.4f, 45f, spot);
                yield return Look("6death_other", 90f, 0.3f, 2.4f, 45f, spot);
                yield return Fresh();
                yield return Look("7respawn", 15f, 1.05f, 2.4f, 40f);
            }

            // the own body: hits into both forearms and the legs, then look at them
            var me = _player.Health;
            At(outside - Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * 8f, yaw);
            me.MaxArmor = 0f;
            me.Regenerate = false;
            yield return Frames(60);
            yield return Shot("wounds_8own_clean_gun", 0.2f);
            At(_player.transform.position, yaw, 65f);
            yield return Frames(60);
            yield return Shot("wounds_8own_clean_down", 0.2f);
            At(_player.transform.position, yaw);
            yield return Frames(30);
            Vector3 toMe = -(Quaternion.Euler(0f, yaw, 0f) * Vector3.forward);
            HitAt(_player, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, 0.4f, HitZone.Arm, 15f, toMe);
            HitAt(_player, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, 0.3f, HitZone.Arm, 15f, toMe);
            HitAt(_player, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, 0.5f, HitZone.Leg, 25f, toMe);
            HitAt(_player, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, 0.6f, HitZone.Leg, 12f, toMe);
            yield return Frames(360);
            yield return Shot("wounds_9own_hit_gun", 0.2f);
            _steer(default, false, true, false);
            yield return Frames(60);
            yield return Shot("wounds_9own_hit_aim", 0.2f);
            _steer(default, false, false, false);
            At(_player.transform.position, yaw, 65f);
            yield return Frames(60);
            yield return Shot("wounds_9own_hit_down", 0.2f);
            // from the side, and heavy: what the player sees of his own sleeve
            At(_player.transform.position, yaw);
            Vector3 fromLeft = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
            me.Revive();
            me.MaxArmor = 0f;
            HitAt(_player, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, 0.5f, HitZone.Arm, 45f, Vector3.down);
            yield return Frames(360);
            yield return Shot("wounds_9own_heavy_gun", 0.2f);
            me.MaxArmor = ownArmour;
            me.Regenerate = true;
            me.Revive();

            // many at once: what it costs
            hp.MaxArmor = armourWas;
            hp.Regenerate = true;
            man.InputSource = before;
            UnityEngine.Object.Destroy(stage);
            Alone(null);
            At(home, yaw);
        }
    }
}
