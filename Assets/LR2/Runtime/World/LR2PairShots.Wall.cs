using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Text;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.Weapons;
using UnityEngine;

namespace LR2.World
{
    internal sealed partial class LR2PairShots
    {
        /// <summary>
        /// User 12-22 ("while hitting walls ... it takes the weapon back way too much"), <c>-lr2PairParts wall</c>: a wall comes nearer to the
        /// player's gun and stands at an angle, he aims and fires at it, walks and sprints into it, slides along it and passes posts; then another
        /// soldier at the wall, seen from the side. Run it with <c>-lr2GunAtWall</c> and again with <c>-lr2OldWallTuck</c>. One line in the log for each step, <c>wall.tsv</c> has one
        /// row a frame. <c>-lr2CheckGun n</c> or <c>-lr2CheckSlot 1</c> choose the gun, <c>-lr2GunEvery n</c> takes pictures of the moving steps.
        /// </summary>
        private IEnumerator WallFilm(Vector3 outside, float yaw)
        {
            const float Touch = 0.43f;                       // from the middle of the body to the wall when he leans on it
            var stone = UnityEngine.Object.FindObjectsByType<MeshRenderer>().Select(r => r.sharedMaterial).FirstOrDefault(m => m != null && m.name.IndexOf("Concrete", StringComparison.OrdinalIgnoreCase) >= 0);
            var root = new GameObject("[LR2 wall stage]");
            GameObject Block(Transform under, Vector3 at, Vector3 size)
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
                g.layer = LayerMask.NameToLayer("Default");
                g.transform.SetParent(under, false);
                g.transform.localPosition = at;
                g.transform.localScale = size;
                if (stone != null) g.GetComponent<MeshRenderer>().sharedMaterial = stone;
                return g;
            }
            Vector3 feet = outside + Vector3.up * 60f;
            Quaternion ahead = Quaternion.Euler(0f, yaw, 0f);
            Block(root.transform, feet - Vector3.up * 0.5f, new Vector3(80f, 1f, 80f));
            var wall = Block(root.transform, feet, new Vector3(8f, 4f, 0.3f)).transform;
            var posts = new GameObject("posts").transform;
            posts.SetParent(root.transform, false);
            for (int i = 0; i < 14; i++) Block(posts, new Vector3(0.3f + i * 0.33f, 1.5f, 0f), new Vector3(0.08f, 3f, 0.08f));
            feet += Vector3.up * 0.05f;

            // distance from the middle of the body to the wall (0 none, below 0 as it stands), degrees it is turned out of the look (90 = along
            // the wall on the right), pitch of the look (down is positive)
            var steps = new (string name, float body, float angle, float pitch, Vector2 move, bool aim, bool fire, float seconds)[]
            {
                ("open", 0f, 0f, 0f, default, false, false, 1.5f), ("open_aim", 0f, 0f, 0f, default, true, false, 1f), ("open_let_go", 0f, 0f, 0f, default, false, false, 1f),
                ("ahead_100cm", 1f, 0f, 0f, default, false, false, 1f), ("ahead_75cm", 0.75f, 0f, 0f, default, false, false, 1f), ("ahead_60cm", 0.6f, 0f, 0f, default, false, false, 1f),
                ("ahead_50cm", 0.5f, 0f, 0f, default, false, false, 1f), ("touch", Touch, 0f, 0f, default, false, false, 1f),
                ("touch_look_up", Touch, 0f, -3f, default, false, false, 1f), ("touch_look_down", Touch, 0f, 3f, default, false, false, 1f),
                ("touch_aim", Touch, 0f, 0f, default, true, false, 1f), ("touch_let_go", Touch, 0f, 0f, default, false, false, 1f),
                ("right_45", Touch, 45f, 0f, default, false, false, 1f), ("left_45", Touch, -45f, 0f, default, false, false, 1f), ("along_right", Touch, 85f, 0f, default, false, false, 1f),
                ("rest", 0f, 0f, 0f, default, false, false, 1f), ("open_aim_fire", 0f, 0f, 0f, default, true, true, 0.4f), ("rest", 0f, 0f, 0f, default, false, false, 1.5f),
                ("touch_rest", Touch, 0f, 0f, default, false, false, 1f), ("touch_aim_fire", Touch, 0f, 0f, default, true, true, 0.4f), ("touch_rest", Touch, 0f, 0f, default, false, false, 1.5f),
                ("touch_fire_hip", Touch, 0f, 0f, default, false, true, 0.3f), ("rest", 0f, 0f, 0f, default, false, false, 1f),
                // close enough for the pose, too far to be blocked: fired at, the gun comes back on the line
                ("near_rest", 0.65f, 0f, 0f, default, false, false, 1f), ("near_aim_fire", 0.65f, 0f, 0f, default, true, true, 0.4f),
                ("near_rest", 0.65f, 0f, 0f, default, false, false, 1f), ("rest", 0f, 0f, 0f, default, false, false, 1f),
                ("walk_in", 2.2f, 0f, 0f, new Vector2(0f, 1f), false, false, 1.2f), ("walk_back", -1f, 0f, 0f, new Vector2(0f, -1f), false, false, 0.8f),
                ("sprint_in", 4f, 0f, 0f, new Vector2(0f, 1f), false, false, 1.6f),
                // view-6: down to prone and up again while the eye is held off the wall
                ("at_wall_prone", -1f, 0f, 0f, new Vector2(0f, 1f), false, false, 2.6f),
                ("slide_45", Touch, 45f, 0f, new Vector2(0f, 1f), false, false, 1.2f),
                ("past_posts", 0f, 0f, 0f, new Vector2(1f, 0f), false, false, 1.2f),
                // a door frame just right of the bore, a waist high wall, another soldier close ahead (no wall)
                ("rest", 0f, 0f, 0f, default, false, false, 1f), ("door_edge", Touch, 0f, 0f, default, false, false, 1f),
                ("rest", 0f, 0f, 0f, default, false, false, 1f), ("low_wall", Touch, 0f, 0f, default, false, false, 1f),
                ("rest", 0f, 0f, 0f, default, false, false, 1f), ("soldier_ahead", 0f, 0f, 0f, default, false, false, 2f),
                ("rest", 0f, 0f, 0f, default, false, false, 1f),
            };
            var table = new StringBuilder("who\tstep\tframe\tads\tdegrees\tright\tup\tahead\tqx\tqy\tqz\tqw\tin_wall\thands\tu\tblocked\tshare\trounds\n");
            Vector3 face = default, normal = Vector3.zero, openAt = default;
            Quaternion openTurn = Quaternion.identity, lastTurn = Quaternion.identity;
            SoldierController sc = _player;
            LR2Firearm gun = null;
            Transform[] hands = null, grips = null;
            string doing = "", who = "own";
            const float LowHeight = 1f;                      // of the low wall, below the gun of a standing soldier
            Vector3 edge = default;
            float fastest = 0f, slip = 0f, deg = 0f, back = 0f, deep = 0f, off = 0f, worstLine = 0f, worstPlace = 0f, most = 0f, mostInSight = 0f;
            int k = 0, shot = 0, rounds = 0;
            void Use(SoldierController holder)
            {
                sc = holder;
                gun = sc.ActiveFirearm;
                hands = new[] { LR2Bones.Get(sc.Animator, HumanBodyBones.LeftHand), LR2Bones.Get(sc.Animator, HumanBodyBones.RightHand) };
                grips = gun != null && gun.transform.parent != null ? new[] { gun.transform.parent.Find("IK LeftHand"), gun.transform.parent.Find("IK RightHand") } : new Transform[2];
            }
            void Put(Vector3 at, float body, float angle)
            {
                if (body < 0f) return;
                wall.gameObject.SetActive(body > 0f);
                Quaternion to = ahead * Quaternion.Euler(0f, angle, 0f);
                normal = body > 0f ? to * Vector3.back : Vector3.zero;
                face = at - normal * body;
                wall.localScale = new Vector3(8f, 4f, 0.3f);
                wall.SetPositionAndRotation(face - normal * 0.15f + Vector3.up * 2f, to);
                Physics.SyncTransforms();
            }
            void Measure()
            {
                if (doing.Length == 0 || gun == null) return;
                bool own = sc == _player;
                if (own && gun.CheckWeight(out float lineOff, out float placeOff, out float turned))
                {
                    worstLine = Mathf.Max(worstLine, lineOff); worstPlace = Mathf.Max(worstPlace, placeOff); most = Mathf.Max(most, turned);
                    if (sc.AimBlend > 0.12f) mostInSight = Mathf.Max(mostInSight, turned);
                }
                Quaternion look = own ? _drawer.view.transform.rotation : Quaternion.Euler(sc.Pitch, sc.Yaw, 0f), inv = Quaternion.Inverse(look);
                Vector3 at = inv * (gun.transform.position - (own ? _drawer.view.transform.position : sc.transform.position + Vector3.up * 1.5f));
                Quaternion turn = inv * gun.transform.rotation;
                if (doing == "open") { openAt = at; openTurn = turn; }
                deg = Quaternion.Angle(openTurn, turn);
                back = (openAt.z - at.z) * 100f;
                if (k > 0) fastest = Mathf.Max(fastest, Quaternion.Angle(lastTurn, turn) / Step);
                lastTurn = turn;
                deep = normal != Vector3.zero ? Vector3.Dot(face - gun.Muzzle.position, normal) * 100f : 0f;
                // a muzzle that passes above the low wall or beside the door frame is in nothing
                if (doing == "low_wall" && gun.Muzzle.position.y > face.y + LowHeight) deep = 0f;
                if (doing == "door_edge" && Vector3.Dot(gun.Muzzle.position - edge, ahead * Vector3.right) < 0f) deep = 0f;
                float loose = 0f;
                for (int i = 0; i < 2; i++) if (hands[i] != null && grips[i] != null) loose = Mathf.Max(loose, Vector3.Distance(hands[i].position, grips[i].position) * 1000f);
                slip = Mathf.Max(slip, loose);
                table.Append(FormattableString.Invariant($"{who}\t{doing}\t{k}\t{gun.AdsEased:0.000}\t{deg:0.00}\t{at.x:0.0000}\t{at.y:0.0000}\t{at.z:0.0000}\t{turn.x:0.00000}\t{turn.y:0.00000}\t{turn.z:0.00000}\t{turn.w:0.00000}\t{deep:0.0}\t{loose:0.0}\t{(gun.AtWall != null ? gun.AtWall.ready.Weight : 0f):0.000}\t{(sc.WallBlocked ? 1 : 0)}\t{(gun.AtWall != null ? gun.AtWall.Share : 0f):0.000}\t{rounds}\n"));
            }
            void Tell()
            {
                string sight = "";
                if (gun.AdsEased > 0.99f && gun.TryGetDrawnSightLine(out _, out Vector3 line, out _)) sight = FormattableString.Invariant($", sight {Vector3.Angle(line, _drawer.view.transform.forward):0.00} deg off the look");
                string fired = rounds > 0 ? FormattableString.Invariant($", {rounds} rounds up to {off:0.000} deg off the look") : "";
                string probe = gun.AtWall != null ? FormattableString.Invariant($", layer {gun.AtWall.weight:0.00} {(gun.AtWall.hit ? $"wall {gun.AtWall.free * 100f:0} cm ahead of the bone" : "no wall")}") : ", old layer";
                Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS wall {who} {gun.DisplayName} {doing}: {deg:0.0} deg from the open pose, {back:0.0} cm back, muzzle {(normal != Vector3.zero ? $"{deep:0.0} cm in the wall" : "free")}, fastest {fastest:0} deg/s, hands up to {slip:0.0} mm off the grips") + sight + fired + probe);
                fastest = slip = off = 0f;
                k = rounds = 0;
            }

            var before = _player.InputSource;
            var puppet = new Puppet();
            At(feet, yaw);
            _player.InputSource = puppet;
            puppet.now.absoluteLook = true;
            puppet.now.aimYaw = yaw;
            Put(feet, 0f, 0f);
            posts.gameObject.SetActive(false);
            yield return Frames(60);
            int slot = (int)LR2RunFlags.Number("-lr2CheckSlot", -1f), every = (int)LR2RunFlags.Number("-lr2GunEvery", 0f);
            if (slot >= 0) puppet.now.weaponSlot = slot;
            yield return Frames(120);
            Use(_player);
            if (gun == null) Debug.Log("[LR2] PAIR SHOTS wall: no gun");
            else
            {
                Action onFired = () => { rounds++; off = Mathf.Max(off, Vector3.Angle(_player.AimDirection, Quaternion.Euler(_player.Pitch, _player.Yaw, 0f) * Vector3.forward)); };
                gun.Fired += onFired;
                _drawer.each = Measure;
                var near = _others.Concat(Combatant.All).FirstOrDefault(c => c != null && c.IsAlive && !c.IsLocalPlayer && c.GetComponent<SoldierController>() != null);
                float bore = 0.1f;                           // metres the barrel is right of the middle of the body
                bool moved = false;                          // he left his place in the step before
                bool stood = false;                          // the other soldier has been put on the stage
                foreach (var m in steps)
                {
                    bool moves = m.move != default;
                    if (moves ? m.body >= 0f : moved)
                    {
                        doing = "";
                        puppet.now.move = default;
                        puppet.now.sprint = false;
                        At(feet, yaw);
                        yield return Frames(30);
                    }
                    moved = moves;
                    Put(feet, m.body, m.angle);
                    posts.gameObject.SetActive(m.name == "past_posts");
                    posts.SetPositionAndRotation(feet + ahead * new Vector3(0f, 0f, 0.55f), ahead);
                    if (m.name == "open") bore = 0.1f;
                    if (m.name == "door_edge")
                    {
                        // the left end of the wall 5 cm right of where the barrel was in the open: the bore misses it, the ray beside does not
                        edge = face + ahead * new Vector3(bore + 0.05f, 0f, 0f);
                        wall.position += ahead * new Vector3(bore + 0.05f + 4f, 0f, 0f);
                    }
                    if (m.name == "low_wall")
                    {
                        wall.localScale = new Vector3(8f, LowHeight, 0.3f);
                        wall.position = face - normal * 0.15f + Vector3.up * (LowHeight * 0.5f);
                    }
                    if (m.name == "soldier_ahead")
                    {
                        if (near == null) { Debug.Log("[LR2] PAIR SHOTS wall: no live soldier to stand ahead"); continue; }
                        Alone(near);
                        var there = near.GetComponent<SoldierController>();
                        there.InputSource = new Puppet();
                        doing = "";
                        yield return Frames(30);   // switched on and moved in one frame he did not stay there
                        there.Teleport(feet + ahead * new Vector3(0f, 0f, 0.8f), yaw + 180f);
                        stood = true;
                    }
                    else if (m.name == "rest" && stood)
                    {
                        near.GetComponent<SoldierController>().Teleport(feet - ahead * new Vector3(0f, 0f, 8f), yaw);
                    }
                    Physics.SyncTransforms();
                    int n = Mathf.RoundToInt(m.seconds / Step);
                    for (int f = 0; f < n; f++, k++)
                    {
                        doing = m.name;
                        if (m.name == "soldier_ahead" && f < n / 2)
                        {
                            Vector3 his = near.transform.position, spot = feet + ahead * new Vector3(0f, 0f, 0.8f);
                            if ((his - spot).magnitude > 0.15f)
                            {
                                Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS wall: frame {f}, the other soldier is {(his - spot).x:0.00}, {(his - spot).y:0.00}, {(his - spot).z:0.00} m off his spot, {near.GetComponent<SoldierController>().Movement.State}"));
                                near.GetComponent<SoldierController>().Teleport(spot, yaw + 180f);
                            }
                        }
                        puppet.now.absoluteLook = true;
                        puppet.now.aimYaw = yaw; puppet.now.aimPitch = m.pitch;
                        if (m.name == "at_wall_prone" && (f == 0 || f == n * 2 / 3 || f == n * 2 / 3 + 20)) puppet.now.prone = true;
                        puppet.now.move = m.move; puppet.now.sprint = m.name == "sprint_in" || m.name == "at_wall_prone" && f < 12; puppet.now.aim = m.aim; puppet.now.fire = m.fire;
                        bool keep = moves || m.fire ? every > 0 && f % every == 0 : f == n - 1 && m.name != "rest" && m.name != "touch_rest" && m.name != "near_rest";
                        if (keep) _drawer.path = Path.Combine(_folder, $"wall_{shot++:00}_{m.name}{(moves || m.fire ? $"_{f:000}" : "")}.png");
                        yield return null;
                        // view-6: the eye's offset off the wall, frame by frame
                        if ((m.name == "sprint_in" || m.name == "at_wall_prone") && _player.EyeWall != null)
                            Debug.Log(FormattableString.Invariant($"[LR2] EYEWALL {m.name} {f} shift {_player.EyeWall.Shift.magnitude * 100f:0.0} cm {_player.Movement.Stance} sprint {(_player.IsSprinting ? 1 : 0)}"));
                    }
                    Tell();
                    if (m.name == "soldier_ahead")
                        Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS wall: the other soldier stands {Vector3.Distance(near.transform.position, _player.transform.position):0.00} m away, contact {near.GetComponent<SoldierController>().Contact != null}, dead {near.GetComponent<SoldierController>().IsDead}"));
                    if (m.name == "open") bore = Vector3.Dot(gun.Muzzle.position - _player.transform.position, ahead * Vector3.right);
                }
                doing = "";
                gun.Fired -= onFired;
                Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS wall check: wall and weight turned the gun by up to {most:0.00} deg ({mostInSight:0.00} deg while rounds follow the sight); the line of the round is off by {worstLine:0.00000} deg and {worstPlace * 1000f:0.000} mm"));
            }
            _player.InputSource = before;

            // somebody else at the wall: the same rule, seen from the side
            var other = _others.Concat(Combatant.All).FirstOrDefault(c => c != null && c.IsAlive && !c.IsLocalPlayer && c.GetComponent<SoldierController>() != null);
            if (other == null) Debug.Log("[LR2] PAIR SHOTS wall: no live soldier");
            else
            {
                Alone(other);
                Put(feet, 0f, 0f);
                At(feet - ahead * Vector3.forward * 6f, yaw);
                var his = other.GetComponent<SoldierController>();
                his.InputSource = puppet;
                puppet.now = SoldierInput.Empty;
                puppet.now.absoluteLook = true;
                puppet.now.aimYaw = yaw;
                his.Teleport(feet, yaw);
                _drawer.pose = new Pose(feet + ahead * new Vector3(2.0f, 1.45f, -0.35f), Quaternion.Euler(3f, yaw - 80f, 0f));
                yield return Frames(120);
                Use(his);
                who = "other";
                _drawer.each = Measure;
                if (gun != null)
                    foreach (var (name, body) in new[] { ("open", 0f), ("ahead_100cm", 1f), ("ahead_75cm", 0.75f), ("ahead_60cm", 0.6f), ("touch", Touch) })
                    {
                        Put(feet, body, 0f);
                        for (int f = 0; f < 60; f++, k++)
                        {
                            doing = name;
                            if (f == 59) _drawer.path = Path.Combine(_folder, $"wall_{shot++:00}_other_{name}.png");
                            yield return null;
                        }
                        Tell();
                    }
                doing = "";
                _drawer.pose = null;
                Alone(null);
            }
            _drawer.each = null;
            File.WriteAllText(Path.Combine(_folder, "wall.tsv"), table.ToString());
            Debug.Log($"[LR2] PAIR SHOTS wall: {(LR2GunAtWall.Enabled ? "new way" : "old layer")}, {shot} pictures");
            UnityEngine.Object.Destroy(root);
            At(outside, yaw);
        }
    }
}
