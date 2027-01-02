using System;
using System.Collections;
using System.IO;
using System.Text;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using UnityEngine;

namespace LR2.World
{
    internal sealed partial class LR2PairShots
    {
        /// <summary>
        /// <c>-lr2PairParts falls</c>: the player walks off platforms of 0.3 to 5.2 m, jumps on the flat, and dies in the air and
        /// jumps again in his next life, on an empty stage. Pictures from his eye and, in a second pass, from the side (every fourth
        /// frame of the fall and the landing, <c>-lr2FallEvery n</c>, 0 none). <c>falls.tsv</c> has one row a frame, falls_info.txt
        /// what the run was; Tools/anim/falls_report.py reads them. Run it with <c>-lr2BodyAnim -lr2BodyMotion</c>, with and without
        /// <c>-lr2NoFalls</c>; <c>-lr2FallFps 144</c> (60 without) is the frame rate of the game in it. The roll's cases (SPEC_FALLS
        /// T5 to T10): he sprints off (or starts in the air, without a speed) and the crouch key is pressed so long before the
        /// touch-down, or after it (a minus); the three settings of "Roll view"; the ways out of a roll.
        /// </summary>
        private IEnumerator FallsFilm(Vector3 outside, float outsideYaw)
        {
            Vector3 feet = outside + Vector3.up * 60f;
            var stage = new MoveStage(feet, outsideYaw);
            Quaternion ahead = Quaternion.Euler(0f, outsideYaw, 0f);
            float floorY = feet.y;
            var before = _player.InputSource;
            var puppet = new Puppet();
            int every = (int)LR2RunFlags.Number("-lr2FallEvery", 4f);
            float fps = Mathf.Clamp(LR2RunFlags.Number("-lr2FallFps", 60f), 30f, 240f), step = 1f / fps;
            Time.captureDeltaTime = step;
            var mirror = _player.GetComponent<GenericBoneMirror>();
            var animator = _player.Animator;
            Transform hips = LR2Bones.Get(animator, HumanBodyBones.Hips), head = LR2Bones.Get(animator, HumanBodyBones.Head);
            Transform footL = LR2Bones.Get(animator, HumanBodyBones.LeftFoot), footR = LR2Bones.Get(animator, HumanBodyBones.RightFoot);
            Transform handL = mirror != null && mirror.VisualLeftHand != null ? mirror.VisualLeftHand : LR2Bones.Get(animator, HumanBodyBones.LeftHand);

            var table = new StringBuilder("case\tframe\ttime\tstate\tgrade\tdrop\tage\tx\ty\tz\tground\tex\tey\tez\tyaw\tpitch\tviewpitch\tbank\tspeed\tusable\thealth\thipsy\theady\tfootly\tfootry\thandy\thanddown\tgx\tgy\tgz\tair\treach\tcapsule\trollage\tview\n");
            var capsule = _player.GetComponent<CharacterController>();
            string doing = "";
            int frame = 0, shot = 0, at = 0;
            bool side = false;
            _drawer.each = () =>
            {
                if (doing.Length == 0 || side) return;
                var eye = _drawer.view.transform;
                var move = _player.Movement;
                var falls = _player.Falls;
                var gun = _player.ActiveFirearm;
                Vector3 p = _player.transform.position, e = eye.position, g = gun != null ? Quaternion.Inverse(eye.rotation) * (gun.transform.position - e) : default;
                table.Append(FormattableString.Invariant($"{doing}\t{at}\t{at * step:0.0000}\t{move.State}\t{move.LandGrade}\t{move.LandHeight:0.000}\t{Mathf.Min(move.LandAge, 99f):0.0000}\t{p.x:0.0000}\t{p.y:0.0000}\t{p.z:0.0000}\t{floorY:0.0000}\t{e.x:0.0000}\t{e.y:0.0000}\t{e.z:0.0000}\t{_player.Yaw:0.000}\t{_player.Pitch:0.000}\t{(falls != null ? falls.ViewPitch : 0f):0.000}\t{(falls != null ? falls.ViewBank : 0f):0.000}\t{move.Speed:0.000}\t{(_player.CanShootNow ? 1 : 0)}\t{_player.Health.Current:0.0}\t{hips.position.y:0.0000}\t{head.position.y:0.0000}\t{footL.position.y:0.0000}\t{footR.position.y:0.0000}\t{handL.position.y:0.0000}\t{(falls != null ? falls.HandDown : 0f):0.000}\t{g.x:0.0000}\t{g.y:0.0000}\t{g.z:0.0000}\t{(falls != null ? falls.Air : 0f):0.000}\t{(falls != null ? falls.Reach : 0f):0.000}\t{capsule.height:0.000}\t{move.RollAge:0.0000}\t{LR2Settings.RollView}\n"));
            };

            // name, platform height (0: the floor), how he leaves it (0 walks off, 1 jumps standing, 2 jumps walking), dies on the way;
            // for the roll: how 3 sprints off and 4 starts in the air without a speed, the crouch so many seconds before the
            // touch-down (below 0 after it, NaN none), the setting "Roll view", what is held (0 nothing, 1 sprint, 2 crouch)
            const float no = float.NaN;
            var cases = new (string name, float height, int how, bool dies, float crouch, int view, int exit)[]
            {
                ("t1_h030", 0.3f, 0, false, no, 0, 0),
                ("t2_jump", 0f, 1, false, no, 0, 0), ("t2_jump_walk", 0f, 2, false, no, 0, 0),
                ("t3_h160", 1.6f, 0, false, no, 0, 0), ("t3_h230", 2.3f, 0, false, no, 0, 0), ("t3_h245", 2.45f, 0, false, no, 0, 0),
                ("t3_h520", 5.2f, 0, false, no, 0, 0),
                ("t4_h300", 3f, 0, false, no, 0, 0),
                ("t11_die_then_jump", 12f, 0, true, no, 0, 0),
                ("t5_roll", 3f, 3, false, 0.2f, 0, 0),
                ("t6_early", 3f, 3, false, 0.5f, 0, 0), ("t6_still", 3f, 4, false, 0.2f, 0, 0), ("t6_low", 1.5f, 3, false, 0.2f, 0, 0),
                ("t6_late", 3f, 3, false, -0.15f, 0, 0),
                ("t7_late", 3f, 3, false, -0.08f, 0, 0),
                ("t8_full", 3f, 3, false, 0.2f, 0, 0), ("t8_reduced", 3f, 3, false, 0.2f, 1, 0), ("t8_off", 3f, 3, false, 0.2f, 2, 0),
                ("t10_sprint", 3f, 3, false, 0.2f, 0, 1), ("t10_crouch", 3f, 3, false, 0.2f, 0, 2), ("t10_walk", 3f, 3, false, 0.2f, 0, 0),
            };
            int viewBefore = LR2Settings.RollView;
            // -lr2FallCases t5_roll,t3_h520 : only these; -lr2FallViews side | own : only this way of looking
            string onlyCases = LR2PresenterProbe.Arg("-lr2FallCases"), onlyView = LR2PresenterProbe.Arg("-lr2FallViews");
            string[] chosen = string.IsNullOrEmpty(onlyCases) ? null : onlyCases.Split(',');
            foreach (bool fromSide in new[] { false, true })
            {
                side = fromSide;
                if (!string.IsNullOrEmpty(onlyView) && onlyView != (side ? "side" : "own")) continue;
                foreach (var c in cases)
                {
                    if (chosen != null && Array.IndexOf(chosen, c.name) < 0) continue;
                    doing = "";
                    var things = stage.Group(c.name);
                    // the edge at z 0: he starts a metre and a half behind it
                    bool runs = c.how == 3, still = c.how == 4;
                    if (c.height > 0f && !still) stage.Block(things, new Vector3(0f, c.height * 0.5f, runs ? -4f : -3f), new Vector3(3f, c.height, runs ? 8f : 6f));
                    Physics.SyncTransforms();
                    LR2Settings.RollView = c.view;
                    Vector3 start = stage.World(new Vector3(0f, c.height + 0.05f, runs ? -5f : still ? 1f : c.height > 0f ? -1.5f : 0f));
                    puppet.now = SoldierInput.Empty;
                    puppet.now.absoluteLook = true;
                    puppet.now.aimYaw = outsideYaw;
                    // (without a speed he stands on the floor first and is put in the air when the case begins)
                    At(still ? stage.World(new Vector3(0f, 0.05f, 1f)) : start, outsideYaw);
                    _player.InputSource = puppet;
                    yield return Frames(90);
                    if (still) At(start, outsideYaw);
                    bool jumps = c.how == 1 || c.how == 2, jumpNow = jumps, pressed = false;
                    float off = -1f;
                    if (c.dies)
                    {
                        // dead 4 m over the floor, at more than the speed that hurts; the next life then jumps once
                        for (int f = 0; f < 6f * fps && _player.transform.position.y > floorY + 4f; f++)
                        {
                            puppet.now.move = new Vector2(0f, 1f);
                            yield return null;
                        }
                        _player.Health.SetInvulnerable(0f);
                        _drawer.keep = null;
                        var info = new DamageInfo { amount = 9999f, type = DamageType.Environment, point = _player.transform.position, direction = Vector3.down };
                        _player.Health.ApplyDamage(ref info);
                        puppet.now = SoldierInput.Empty;
                        yield return Frames(30);
                        _player.Respawn(stage.World(new Vector3(0f, 0.05f, 2f)), outsideYaw);
                        At(stage.World(new Vector3(0f, 0.05f, 2f)), outsideYaw);
                        _player.InputSource = puppet;
                        puppet.now.absoluteLook = true;
                        puppet.now.aimYaw = outsideYaw;
                        yield return Frames(150);
                        jumps = jumpNow = true;
                    }
                    float landed = -1f, left = -1f;
                    int count = _player.Movement.LandCount;
                    bool wasAir = false;
                    for (at = 0; at < 4f * fps; at++, frame++)
                    {
                        float time = at * step;
                        if (landed < 0f && wasAir && _player.Movement.State != SoldierMoveState.InAir) landed = time;
                        if (_player.Movement.State == SoldierMoveState.InAir) { wasAir = true; if (left < 0f) left = time; }
                        if (landed >= 0f && time > landed + 1.2f) break;
                        if (c.height > 0f && c.height < 0.5f && time > 1.5f) break;
                        doing = c.name;
                        puppet.now.absoluteLook = true;
                        puppet.now.aimYaw = outsideYaw;
                        puppet.now.aimPitch = 0f;
                        puppet.now.move = !still && (!jumps || c.how == 2 && !c.dies) ? new Vector2(0f, 1f) : default;
                        puppet.now.sprint = runs && (landed < 0f || c.exit == 1);
                        if (!float.IsNaN(c.crouch) && !pressed)
                        {
                            var move = _player.Movement;
                            Vector3 p = _player.transform.position;
                            if (off < 0f && (still || !move.IsGrounded && stage.Local(p).z > 0f)) off = time;
                            bool now = false;
                            if (c.crouch < 0f) now = landed >= 0f && move.LandAge >= -c.crouch - step - 0.001f;
                            else if (off >= 0f && landed < 0f)
                            {
                                // the time to the floor; gravity starts 0.12 s after the edge
                                float below = Mathf.Max(0f, p.y - floorY), g = LR2World.ScaleSoldierGravity(move.Settings != null ? move.Settings.gravity : 17f);
                                float vy = Mathf.Min(0f, move.Velocity.y);
                                float ti = move.State == SoldierMoveState.InAir ? (vy + Mathf.Sqrt(vy * vy + 2f * g * below)) / g
                                    : Mathf.Max(0f, 0.12f - (time - off)) + Mathf.Sqrt(2f * below / g);
                                now = ti <= c.crouch + step;
                            }
                            if (now)
                            {
                                pressed = true;
                                if (c.exit == 2) puppet.now.crouchHold = true;
                                else puppet.now.crouch = true;
                            }
                        }
                        if (jumpNow && time >= 0.6f) { puppet.now.jump = true; jumpNow = false; }
                        bool picture = every > 0 && (left >= 0f || time > 0.55f) && at % every == 0;
                        if (side)
                        {
                            Vector3 middle = _player.transform.position + Vector3.up * 0.8f, from = middle + ahead * new Vector3(3.4f, 0.3f, 0f);
                            _drawer.pose = new Pose(from, Quaternion.LookRotation(middle - from));
                        }
                        if (picture) _drawer.path = Path.Combine(_folder, $"falls_{shot++:0000}_{c.name}_{(side ? "side" : "own")}_{at:000}.png");
                        yield return null;
                        _drawer.pose = null;
                    }
                    doing = "";
                    Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS falls {c.name} ({(side ? "side" : "own")}): {_player.Movement.LandCount - count} landings, the last {_player.Movement.LandGrade} from {_player.Movement.LandHeight:0.00} m, health {_player.Health.Current:0}"));
                    things.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(things.gameObject);
                }
            }
            LR2Settings.RollView = viewBefore;
            _drawer.each = null;
            _drawer.pose = null;
            Time.captureDeltaTime = Step;
            _player.InputSource = before;
            File.WriteAllText(Path.Combine(_folder, "falls.tsv"), table.ToString());
            File.WriteAllText(Path.Combine(_folder, "falls_info.txt"),
                FormattableString.Invariant($"fps {fps:0}\nfalls {(LR2MoveRules.Falls && _player.Falls != null && _player.Falls.enabled ? 1 : 0)}\nroll {(LR2FallData.Ready ? 1 : 0)}\n"));
            Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS falls: {(LR2MoveRules.Falls ? "on" : "off")}, {frame} frames, {shot} pictures, {LR2Falls.MeanMicroseconds:0.0} us a soldier's frame with a pose"));
            UnityEngine.Object.Destroy(stage.root);
            At(outside, outsideYaw);
        }
    }
}
