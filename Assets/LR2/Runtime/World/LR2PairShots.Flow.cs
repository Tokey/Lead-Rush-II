using System;
using System.Collections;
using System.IO;
using System.Text;
using LR2.Characters;
using LR2.Core;
using UnityEngine;

namespace LR2.World
{
    internal sealed partial class LR2PairShots
    {
        /// <summary>
        /// B354 follow-on, <c>-lr2PairParts flow</c>: one course through all the movements on a stage above the map: start, strafe,
        /// cut, reversals, sprint, slide, sprint into a wall, turn, stairs up, stop, turn, stairs down, a door frame. First the player
        /// (his own view), then another soldier (third person). <c>flow.tsv</c> has pelvis, eye, gun, joints and weights of every frame
        /// (Tools/anim/flow_report.py). <c>-lr2FlowFps n</c> sets the frame rate (60; run it at 144 too), <c>-lr2FlowEvery n</c>
        /// takes a picture every n frames (a tenth of a second; 0 none).
        /// </summary>
        private IEnumerator FlowFilm(Vector3 outside, float outsideYaw)
        {
            var second = Somebody();
            if (second == null) { Debug.Log("[LR2] PAIR SHOTS flow: no live soldier"); yield break; }
            Alone(second.Combatant);
            second.Health.SetInvulnerable(600f);
            float fps = Mathf.Clamp(LR2RunFlags.Number("-lr2FlowFps", 60f), 20f, 360f), step = 1f / fps;
            int every = (int)LR2RunFlags.Number("-lr2FlowEvery", Mathf.Round(fps / 10f));
            Time.captureDeltaTime = step;
            Vector3 feet = outside + Vector3.up * 60f;
            var stage = new MoveStage(feet, outsideYaw);

            const float WallAt = 30f, Lane = WallAt - 1.8f, Foot = 8f, Run = 2.4f, Rise = 1.8f;
            // the wall the sprint ends at
            stage.Block(stage.root.transform, new Vector3(2f, 1.5f, WallAt + 0.15f), new Vector3(14f, 3f, 0.3f));
            // one flight to the right (+x) and a platform, built as LR2MapBuilder.Stairs builds them: steps without colliders and
            // an invisible ramp, so that LR2Stairs finds it
            var stairs = stage.Group("[LR2 stage stairs]");
            int count = Mathf.Max(2, Mathf.RoundToInt(Rise / 0.18f));
            for (int s = 0; s < count; s++)
            {
                var tread = stage.Block(stairs, new Vector3(Foot + Run / count * (s + 0.5f), Rise / count * (s + 0.5f), Lane), new Vector3(Run / count * 1.02f, Rise / count, 1.8f));
                var box = tread.GetComponent<Collider>();
                box.enabled = false;
                UnityEngine.Object.Destroy(box);
            }
            var ramp = new GameObject("RampCollider");
            ramp.transform.SetParent(stairs, false);
            ramp.transform.localPosition = new Vector3(Foot + Run * 0.5f, Rise * 0.5f + 0.02f, Lane);
            ramp.transform.localRotation = Quaternion.Euler(-Mathf.Atan2(Rise, Run) * Mathf.Rad2Deg, 90f, 0f);
            ramp.AddComponent<BoxCollider>().size = new Vector3(1.8f, 0.1f, Mathf.Sqrt(Run * Run + Rise * Rise) + 0.2f);
            ramp.layer = LR2Layers.PlayerClip;
            stage.Block(stairs, new Vector3(Foot + Run + 1.5f, Rise - 0.1f, Lane), new Vector3(3f, 0.2f, 1.8f));
            // the door frame, off the middle of the way through it, so that a shoulder catches
            const float Door = -1f, Gap = 1.0f, Off = 0.12f;
            stage.Block(stage.root.transform, new Vector3(Door, 1.25f, Lane + Off + Gap * 0.5f + 0.4f), new Vector3(0.2f, 2.5f, 0.8f));
            stage.Block(stage.root.transform, new Vector3(Door, 1.25f, Lane + Off - Gap * 0.5f - 0.4f), new Vector3(0.2f, 2.5f, 0.8f));
            Physics.SyncTransforms();
            LR2Stairs.Forget();

            // name; kind: k = keys held for 'seconds', w = walk to the point, y = stand and turn; seconds (w: at most); the look from the stage's ahead
            var course = new (string name, char kind, Vector2 keys, Vector3 to, float yaw, float seconds, bool sprint, bool slide)[]
            {
                ("stand", 'k', default, default, 0f, 1.0f, false, false),
                ("start", 'k', new Vector2(0f, 1f), default, 0f, 1.6f, false, false),
                ("strafe", 'k', new Vector2(1f, 0f), default, 0f, 1.4f, false, false),
                ("cut", 'k', new Vector2(-0.707f, 0.707f), default, 0f, 1.2f, false, false),
                ("reverse", 'k', new Vector2(0.707f, -0.707f), default, 0f, 0.9f, false, false),
                ("tap_left", 'k', new Vector2(-1f, 0f), default, 0f, 0.45f, false, false),
                ("tap_right", 'k', new Vector2(1f, 0f), default, 0f, 0.45f, false, false),
                ("tap_left", 'k', new Vector2(-1f, 0f), default, 0f, 0.45f, false, false),
                ("stop", 'k', default, default, 0f, 0.8f, false, false),
                ("sprint", 'k', new Vector2(0f, 1f), default, 0f, 1.6f, true, false),
                ("slide", 'k', new Vector2(0f, 1f), default, 0f, 1.3f, true, true),
                ("sprint_wall", 'k', new Vector2(0f, 1f), default, 0f, 4.5f, true, false),
                ("at_wall", 'k', default, default, 0f, 1.0f, false, false),
                ("step_back", 'w', default, new Vector3(2f, 0f, Lane), 0f, 3f, false, false),
                ("turn", 'y', default, default, 90f, 1.0f, false, false),
                ("to_stairs", 'w', default, new Vector3(Foot - 0.8f, 0f, Lane), 90f, 5f, false, false),
                ("stairs_up", 'w', default, new Vector3(Foot + Run + 1.6f, 0f, Lane), 90f, 4f, false, false),
                ("on_top", 'k', default, default, 90f, 1.0f, false, false),
                ("turn_back", 'y', default, default, 270f, 1.2f, false, false),
                ("stairs_down", 'w', default, new Vector3(Foot - 1.5f, 0f, Lane), 270f, 4f, false, false),
                ("to_door", 'w', default, new Vector3(0.6f, 0f, Lane), 270f, 4f, false, false),
                ("door", 'w', default, new Vector3(-3.5f, 0f, Lane), 270f, 3f, false, false),
                ("end", 'k', default, default, 270f, 1.5f, false, false),
            };

            var names = new[] { HumanBodyBones.Hips, HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg,
                HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot, HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.UpperChest };
            var table = new StringBuilder("who\tleg\tframe\tt\tx\ty\tz\tpx\tpy\tpz\tex\tey\tez\tgqx\tgqy\tgqz\tgqw\tlegs\twall\tads\tsprint\tslide\tblocked\tknocks");
            foreach (var b in names) table.Append($"\t{b}x\t{b}y\t{b}z\t{b}w");
            table.Append('\n');
            var joints = new Transform[names.Length];
            var mine = new Puppet();
            var his = new Puppet();
            var playerBefore = _player.InputSource;
            var secondBefore = second.InputSource;
            _player.InputSource = mine;
            second.InputSource = his;
            SoldierController sc = null;
            string doing = "", who = "own";
            int frame = 0, shot = 0;
            float time = 0f;
            void Measure()
            {
                if (doing.Length == 0) return;
                Vector3 at = stage.Local(sc.transform.position);
                Vector3 pelvis = joints[0] != null ? stage.Local(joints[0].position) : at;
                var view = sc == _player ? _drawer.view.transform : sc.EyeTransform;
                Vector3 eye = stage.Local(view.position);
                var gun = sc.ActiveFirearm;
                Quaternion held = gun != null ? Quaternion.Inverse(view.rotation) * gun.transform.rotation : Quaternion.identity;
                float legs = sc.Legs != null ? sc.Legs.Weight : 0f;
                // the ready pose as it is in the gun (the layer's own weight stays at 1); with the old tuck the layer's
                var atWall = gun != null ? gun.AtWall : null;
                float wall = atWall == null ? 0f : LR2Anim.ReadyPose ? atWall.ready.Weight * atWall.Share : atWall.weight;
                table.Append(FormattableString.Invariant($"{who}\t{doing}\t{frame}\t{time:0.0000}\t{at.x:0.0000}\t{at.y:0.0000}\t{at.z:0.0000}\t{pelvis.x:0.0000}\t{pelvis.y:0.0000}\t{pelvis.z:0.0000}\t{eye.x:0.0000}\t{eye.y:0.0000}\t{eye.z:0.0000}\t{held.x:0.00000}\t{held.y:0.00000}\t{held.z:0.00000}\t{held.w:0.00000}\t{legs:0.000}\t{wall:0.000}\t{sc.AimBlend:0.000}\t{(sc.IsSprinting ? 1 : 0)}\t{(sc.Movement.State == SoldierMoveState.Sliding ? 1 : 0)}\t{(sc.WallBlocked ? 1 : 0)}\t{(sc.Contact != null ? sc.Contact.Count : 0)}"));
                foreach (var j in joints)
                {
                    Quaternion q = j != null ? j.localRotation : Quaternion.identity;
                    table.Append(FormattableString.Invariant($"\t{q.x:0.00000}\t{q.y:0.00000}\t{q.z:0.00000}\t{q.w:0.00000}"));
                }
                table.Append('\n');
            }

            for (int pass = 0; pass < 2; pass++)
            {
                sc = pass == 0 ? _player : second;
                var puppet = pass == 0 ? mine : his;
                who = pass == 0 ? "own" : "other";
                for (int i = 0; i < names.Length; i++) joints[i] = LR2Bones.Get(sc.Animator, names[i]);
                var idle = pass == 0 ? second : _player;
                (pass == 0 ? his : mine).now = SoldierInput.Empty;
                if (idle == _player) At(stage.World(new Vector3(-12f, 0f, -8f)), outsideYaw);
                else idle.Teleport(stage.World(new Vector3(-12f, 0f, -8f)), outsideYaw);
                puppet.now = SoldierInput.Empty;
                puppet.now.absoluteLook = true;
                puppet.now.aimYaw = outsideYaw;
                if (sc == _player) At(stage.World(Vector3.zero), outsideYaw);
                else sc.Teleport(stage.World(Vector3.zero), outsideYaw);
                yield return Frames(Mathf.RoundToInt(2f * fps));
                int knocks = sc.Contact != null ? sc.Contact.Count : 0;
                float yaw = 0f;
                time = 0f;
                _drawer.each = Measure;
                foreach (var leg in course)
                {
                    float from = yaw, spent = 0f;
                    doing = leg.name;
                    for (int f = 0; spent < leg.seconds; f++, frame++, spent += step, time += step)
                    {
                        Vector2 keys = leg.keys;
                        if (leg.kind == 'y') yaw = from + Mathf.DeltaAngle(from, leg.yaw) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((spent + step) / leg.seconds));
                        else yaw = Mathf.MoveTowardsAngle(yaw, leg.yaw, 360f * step);
                        if (leg.kind == 'w')
                        {
                            Vector3 to = leg.to - stage.Local(sc.transform.position);
                            to.y = 0f;
                            if (to.magnitude < 0.25f) break;
                            Vector3 local = Quaternion.Euler(0f, -yaw, 0f) * to.normalized;
                            keys = new Vector2(local.x, local.z);
                        }
                        puppet.now.absoluteLook = true;
                        puppet.now.aimYaw = outsideYaw + yaw;
                        puppet.now.move = keys;
                        puppet.now.sprint = leg.sprint;
                        if (f == 0) puppet.now.slide = leg.slide;
                        // from the side and a little behind, so that the way ahead is in the picture
                        Vector3 middle = sc.transform.position + Vector3.up * 0.9f, eye = middle + Quaternion.Euler(0f, outsideYaw + yaw + 115f, 0f) * Vector3.forward * 3.2f + Vector3.up * 0.45f;
                        _drawer.pose = pass == 0 ? null : new Pose(eye, Quaternion.LookRotation(middle - eye));
                        if (every > 0 && frame % every == 0) _drawer.path = Path.Combine(_folder, $"flow_{shot++:0000}_{who}_{leg.name}.png");
                        yield return null;
                    }
                }
                doing = "";
                _drawer.each = null;
                Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS flow {who}: {time:0.0} s at {fps:0} frames a second, {(sc.Contact != null ? sc.Contact.Count - knocks : 0)} knocks, ends at {stage.Local(sc.transform.position)}, stairs found {LR2Stairs.Count}"));
            }
            _drawer.pose = null;
            File.WriteAllText(Path.Combine(_folder, "flow.tsv"), table.ToString());
            Debug.Log($"[LR2] PAIR SHOTS flow: {frame} frames, {shot} pictures{(_player.Legs != null ? FormattableString.Invariant($", legs {LR2Legs.MeanMicroseconds:0} us") : "")}{(_player.Contact != null ? FormattableString.Invariant($", contact {LR2Contact.MeanMicroseconds:0.0} us a soldier's frame") : "")}");
            _player.InputSource = playerBefore;
            second.InputSource = secondBefore;
            Time.captureDeltaTime = Step;
            stage.root.SetActive(false);
            UnityEngine.Object.Destroy(stage.root);
            LR2Stairs.Forget();
            Alone(null);
            At(outside, outsideYaw);
        }
    }
}
