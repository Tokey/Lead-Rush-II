using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using KINEMATION.FPSAnimationFramework.Runtime.Core;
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
        /// The switches from one state to another. Keys of a stretch: W A S D walk, R sprint, a aim, f fire, c crouch (held), q e lean, J jump,
        /// L slide, P prone, G grenade, k quick knife, 0 1 2 the gun of that slot, - nothing; after them its seconds. The switch is where the second stretch
        /// begins; every later one is a further switch. A first stretch without seconds runs until he is over the edge of a block of
        /// <c>edge</c> metres. <c>window</c>: seconds after a switch in which jolts count.
        /// </summary>
        private static readonly (string name, string keys, float edge, float window)[] StateCases =
        {
            ("sprint_walk", "WR 1.2 | W 1.0", 0f, 0.5f),
            ("sprint_stop", "WR 1.2 | - 1.1", 0f, 0.5f),
            ("sprint_fire", "WR 1.2 | Wf 0.8", 0f, 0.3f),
            ("sprint_aim", "WR 1.2 | Wa 0.8", 0f, 0.5f),
            ("sprint_in", "W 1.0 | WR 1.0", 0f, 0.5f),
            ("sprint_in_stand", "- 0.4 | WR 1.0", 0f, 0.5f),
            ("step_run", "WR | WR 1.0", 0.54f, 1f),
            ("step_walk", "W | W 1.0", 0.54f, 1f),
            ("fall", "WR | WR 1.4", 3f, 1.4f),
            ("key_gap", "W 1.0 | - 0.067 | W 0.9", 0f, 0.5f),
            ("stop", "W 1.0 | - 1.1", 0f, 1.1f),
            ("walk_in", "- 0.4 | W 0.9", 0f, 0.5f),
            ("turn_side", "A 1.0 | D 0.8 | A 0.8", 0f, 0.5f),
            ("turn_side_aimed", "Aa 1.0 | Da 0.8 | Aa 0.8", 0f, 0.5f),
            ("turn_back", "W 1.0 | S 0.8 | W 0.8", 0f, 0.5f),
            ("to_pistol", "- 0.4 | 1 1.5", 0f, 1.5f),
            ("to_rifle", "1 1.4 | 0 1.5", 0f, 1.5f),
            ("to_knife", "- 0.4 | 2 1.5", 0f, 1.5f),
            ("knife_stab", "2 1.4 | f 1.2", 0f, 1.2f),
            ("lean", "- 0.4 | e 0.7 | - 0.6 | q 0.7 | - 0.6", 0f, 0.6f),
            ("sprint_slide", "WR 1.2 | WRL 1.2", 0f, 1.2f),
            ("crouch_turn", "cW 1.2 | cS 0.7 | cD 0.7 | cA 0.7", 0f, 0.5f),
            ("jump", "W 1.0 | WJ 1.4", 0f, 1.4f),
            ("prone", "- 0.4 | P 1.6 | P 1.4", 0f, 1.4f),
            ("aim", "- 0.4 | a 0.6 | - 0.7", 0f, 0.6f),
            ("melee", "- 0.4 | k 1.5", 0f, 1.5f),
            ("melee_sprint", "WR 1.2 | WRk 1.5", 0f, 1.5f),
            // B421/B422: a reload, a round that passes close, rounds at the hip, a hit taken in the sight and the sight let down after it
            ("reload", "- 0.4 | o 1.0 | - 2.4", 0f, 3.4f),
            ("near_miss", "- 0.4 | N 1.2", 0f, 1.2f),
            ("hip_fire", "- 0.4 | f 0.5 | - 1.0", 0f, 1.5f),
            ("fire_aimed", "a 0.6 | af 0.5 | a 1.0", 0f, 1.5f),
            ("hit_aimed", "a 0.6 | aH 0.5 | aH 0.5 | aH 1.2 | - 0.8", 0f, 0.5f),
            ("sprint_long", "WR 4.0 | W 1.5", 0f, 1.5f),
            // 01-01: one thing cut short by the next
            ("sprint_swap", "WR 1.2 | WR1 1.5", 0f, 1.5f),
            ("reload_swap", "- 0.4 | o 0.7 | 1 1.5", 0f, 1.5f),
            ("swap_back", "- 0.4 | 1 0.2 | 0 1.5", 0f, 1.5f),
            ("swap_knife", "- 0.4 | 1 0.5 | k 1.6", 0f, 1.5f),
            ("knife_swap", "- 0.4 | k 0.3 | 1 1.8", 0f, 1.5f),
            ("swap_aim", "- 0.4 | 1 0.45 | a 1.2", 0f, 1.5f),
            ("knife_aim", "- 0.4 | k 0.4 | a 1.5", 0f, 1.5f),
            ("prone_swap", "P 1.6 | 1 1.5", 0f, 1.5f),
            ("getup_aim", "P 1.6 | P 0.2 | a 1.3", 0f, 1.5f),
            ("getup_fire", "P 1.6 | P 0.2 | f 1.3", 0f, 1.5f),
            ("getup_reload", "P 1.6 | P 0.2 | o 2.6", 0f, 1.5f),
            ("getup_swap", "P 1.6 | P 0.25 | 1 1.5", 0f, 1.5f),
            ("getup_sprint", "P 1.6 | P 0.2 | WR 1.3", 0f, 1.5f),
            ("getup_nade", "P 1.6 | P 0.2 | G 1.3 | - 2.5", 0f, 1.5f),
            // 01-01: the knife in the hand: still, walking, sprinting, crouched, lying, put away, and two quick knives one after the other
            ("melee_twice", "- 0.4 | k 1.5 | k 1.5", 0f, 1.5f),
            ("knife_walk", "2 1.4 | W 1.6 | WR 1.8 | - 0.8", 0f, 1.5f),
            ("knife_stance", "2 1.4 | c 0.8 | cW 1.0 | P 1.6 | W 1.0", 0f, 1.5f),
            ("knife_away", "2 1.4 | 0 1.5", 0f, 1.5f),
            ("knife_hold", "2 1.4 | - 4.0", 0f, 1.5f),
            ("death", "- 0.4 | X 2.5", 0f, 1.5f),          // only when asked for; with -lr2DeathVision as a player sees it
            ("knife_pistol", "1 1.2 | 2 1.2 | 1 1.2", 0f, 1.5f),
            ("grenade_swap", "- 0.4 | G 0.3 | 1 1.6 | - 2.5", 0f, 1.5f),
            ("grenade", "- 0.4 | G 1.6", 0f, 0.2f),         // last: it goes off a while later
        };

        /// <summary>
        /// 12-22, <c>-lr2PairParts state</c>: the player's own gun, view and body through every switch of <see cref="StateCases"/>, with the
        /// same keys each time. For each one a sheet of pictures (<c>state_&lt;gun&gt;_&lt;case&gt;.png</c>, every second frame,
        /// <c>-lr2StateEvery n</c>; green edge: first picture after the keys, red edge: the first one in which a round is possible again), one row
        /// a frame in <c>state.tsv</c>, one row of numbers in <c>state_summary.tsv</c> and in the log. <c>-lr2StateGuns 0,2</c> takes these guns
        /// (0 MK18 alone without the flag, 1 AK-12, 2 AK-74N, 3 FAL, 4 SVD, 5 MK23), <c>-lr2StateCases a,b</c> these cases, <c>-lr2StateMovie</c>
        /// saves every frame. Run it with <c>-lr2BodyAnim -lr2BodyMotion</c> and again with <c>-lr2NoStateFlow</c> added, then
        /// Tools/anim/state_report.py: the way walked, the time to a round and the time to the sight must be the same.
        /// </summary>
        private IEnumerator StateFilm(Vector3 outside, float yaw)
        {
            var sc = _player;
            var drawn = sc.GetComponentInChildren<GenericBoneMirror>(true);        // the body as it is seen, the same one the match log keeps
            Transform Bone(HumanBodyBones b) => (drawn != null ? drawn.GetVisualBone(b) : null) ?? LR2Bones.Get(sc.Animator, b);
            Transform hand = Bone(HumanBodyBones.LeftHand), hips = Bone(HumanBodyBones.Hips), chest = Bone(HumanBodyBones.UpperChest) ?? Bone(HumanBodyBones.Chest), head = Bone(HumanBodyBones.Head);
            if (hand == null || hips == null || chest == null || head == null) { Debug.Log("[LR2] PAIR SHOTS state: no body"); yield break; }

            var turn = Quaternion.Euler(0f, yaw, 0f);
            Vector3 home = outside, ahead = turn * Vector3.forward, right = turn * Vector3.right;
            outside += Vector3.up * 60f;
            GameObject Block(string name, Vector3 middle, Vector3 size)
            {
                var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
                b.name = name;
                b.layer = LayerMask.NameToLayer("Default");
                b.transform.SetPositionAndRotation(middle, turn);
                b.transform.localScale = size;
                Concrete(b);
                return b;
            }
            var stages = new List<GameObject> { Block("[LR2 state stage]", outside - Vector3.up * 0.5f, new Vector3(80f, 1f, 80f)) };
            // blocks to run off, 6 m wide and 16 m long: low ones to the right, high ones to the left
            foreach (var c in StateCases)
                if (c.edge > 0f && !stages.Exists(b => Mathf.Approximately(b.transform.localScale.y, c.edge)))
                    stages.Add(Block("[LR2 state block]", outside + right * (c.edge < 1f ? 20f : -20f) + Vector3.up * c.edge * 0.5f, new Vector3(6f, c.edge, 16f)));
            Physics.SyncTransforms();

            string some = LR2PresenterProbe.Arg("-lr2StateCases"), arms = LR2PresenterProbe.Arg("-lr2StateGuns") ?? "0";
            bool movie = LR2RunFlags.HasFlag("-lr2StateMovie");
            var film = new TacSheet(_rt, Mathf.Max(1, (int)LR2RunFlags.Number("-lr2StateEvery", 2f)));
            string rowsAt = Path.Combine(_folder, "state.tsv"), sumsAt = Path.Combine(_folder, "state_summary.tsv");
            File.WriteAllText(rowsAt, "gun\tcase\tt\tstate\tstance\tsteps_down\tanimator_air\tcan_shoot\tads\tsprint_share\tanimator_sprint\tfull_body\tarms\tgx\tgy\tgz\tgqx\tgqy\tgqz\tgqw\tex\tey\tez\teqx\teqy\teqz\teqw\thx\thy\thz\thqx\thqy\thqz\thqw\tpx\tpy\tpz\tpqx\tpqy\tpqz\tpqw\tcx\tcy\tcz\tcqx\tcqy\tcqz\tcqw\tnx\tny\tnz\tnqx\tnqy\tnqz\tnqw\tmotion\tdmx\tdmy\tdmz\tdtx\tdty\tdtz\n");
            File.WriteAllText(sumsAt, "gun\tcase\teye_cm_s\teye_deg_s\teye_hop_cm\teye_lift_cm_s\tgun_cm_s\tgun_deg_s\tgun_at_s\thand_cm_s\thand_deg_s\thips_cm_s\tchest_deg_s\thead_deg_s\tswing_deg\tleft_100ms_deg\tleft_167ms_deg\tleft_167ms_cm\tthere_s\trun_least\tair_frames\tfall_frames\tway_m\tshoot_s\taimed_s\tround_s\tswap_s\tswap_seen_pct\tmotions\n");
            At(outside, yaw);
            var before = sc.InputSource;
            var puppet = new Puppet { now = StateKeys("-", yaw, out _) };
            sc.InputSource = puppet;
            float weight = LR2RunFlags.Number("-lr2StateGravity", 0f);      // 01-01: 1.6 as on the moon, for the long way through the air
            if (weight > 0f && sc.Movement.Settings != null) sc.Movement.Settings.gravity = weight;
            yield return Frames(60);

            var r = new List<StateRow>(400);
            var parts = new List<Renderer>(64);
            foreach (string one in arms.Split(','))
            {
                int choice = int.Parse(one, CultureInfo.InvariantCulture), slot = choice < 5 ? 0 : 1;
                if (choice < 5) sc.CheckGiveGun(choice);
                else puppet.now.weaponSlot = 1;
                yield return Frames(100);
                var main = sc.ActiveFirearm;
                if (main == null) { Debug.Log("[LR2] PAIR SHOTS state: no gun"); continue; }
                string tag = main.DisplayName.Replace(" ", "");
                bool fired = false, on = false;
                Action onFired = () => fired = true;
                main.Fired += onFired;
                foreach (var (name, keys, edge, window) in MoreStateCases())
                {
                    if (some == null && (name == "death" || name == "knife_hold")) continue;
                    if (some != null ? Array.IndexOf(some.Split(','), name) < 0 : choice == 5 && name.StartsWith("to_")) continue;
                    var stretches = keys.Split('|');
                    puppet.now = StateKeys("-", yaw, out _);
                    if (sc.ActiveFirearm != main) { puppet.now.weaponSlot = slot; yield return Frames(110); }
                    Vector3 lip = outside + right * (edge < 1f ? 20f : -20f) + ahead * 8f + Vector3.up * edge;
                    At((edge > 0f ? lip - ahead * (stretches[0].Contains("R") ? 10f : 6f) : outside - ahead * 25f) + Vector3.up * 0.05f, yaw);
                    sc.RefillAmmo();
                    yield return Frames(50);

                    r.Clear();
                    film.Begin();
                    int mark = int.MaxValue, last = int.MaxValue;       // rows in which the keys of the first and of the latest switch are read
                    float linked = sc.LastIkMotionTime;
                    bool ready = true;
                    fired = false;
                    var eyeRig = sc.ViewCamera != null ? sc.ViewCamera.GetComponent<BodycamRig>() : null;
                    _drawer.each = () =>
                    {
                        if (!on) return;
                        var item = sc.ActiveItem;
                        var move = sc.Movement;
                        Transform cam = _drawer.view.transform, g = item.transform;
                        int i = r.Count;
                        Vector3 root = sc.transform.position;
                        Quaternion inEye = Quaternion.Inverse(cam.rotation), inBody = Quaternion.Inverse(Quaternion.Euler(0f, sc.Yaw, 0f)), onGun = Quaternion.Inverse(g.rotation);
                        Pose Part(Transform bone) => new Pose(inBody * (bone.position - root), inBody * bone.rotation);
                        bool played = sc.LastIkMotionTime > linked;
                        linked = sc.LastIkMotionTime;
                        r.Add(new StateRow
                        {
                            item = item, counts = i >= last && (i - last) * Step <= window + 0.001f, root = root, state = move.State, stance = move.Stance,
                            steps = move.StepsDown, animatorAir = sc.Animator.GetBool("InAir"), can = sc.CanShootNow, fired = fired,
                            ads = item is LR2Firearm arm ? arm.AdsEased : 0f, share = sc.SprintShare, run = sc.Animator.GetFloat("Sprinting"),
                            body = sc.FullBodyWeightEffective, arms = sc.UserInput != null ? sc.UserInput.GetValue<float>(FPSANames.PlayablesWeight) : 0f,
                            seen = name.StartsWith("to_") ? InPicture(_drawer.view, g, parts) : 0f, motion = played ? sc.LastIkMotion : null,
                            gun = new Pose(inEye * (g.position - cam.position), inEye * g.rotation),
                            eye = new Pose(inBody * (cam.position - root), Quaternion.Inverse(Quaternion.Euler(sc.Pitch, sc.Yaw, 0f)) * cam.rotation),
                            hand = new Pose(onGun * (hand.position - g.position), onGun * hand.rotation),
                            hips = Part(hips), chest = Part(chest), head = Part(head),
                            drawnMove = eyeRig != null ? Quaternion.Inverse(Quaternion.Euler(0f, sc.Yaw, 0f)) * eyeRig.DrawnMove : Vector3.zero,
                            drawnTurn = eyeRig != null ? eyeRig.DrawnTurn : Vector3.zero
                        });
                        if (item is LR2Melee blade && blade.Way != null && LR2RunFlags.HasFlag("-lr2KnifeLog"))
                            Debug.Log(FormattableString.Invariant($"[LR2] KNIFE {name} {(i - mark) * Step:0.000} way {blade.Way.place:0.000} keep {blade.Way.keep:0.00} wrist {blade.Way.wrist:0.000} shoulder {blade.Way.shoulder:0.000} bend {blade.Way.bend:0} stretch {blade.Way.stretch:0.00} eye off {blade.Way.eyeOff:0.0}"));
                        if (item is LR2Melee && LR2RunFlags.HasFlag("-lr2KnifeLog"))
                            Debug.Log(KnifeGrip(sc, drawn, g, name, (i - mark) * Step));
                        if (LR2RunFlags.HasFlag("-lr2KnifeChain"))
                        {
                            var line = new StringBuilder(FormattableString.Invariant($"[LR2] CHAIN {name} {(i - mark) * Step:0.000}"));
                            for (var bone = LR2Bones.Get(sc.Animator, HumanBodyBones.RightHand); bone != null && bone != sc.transform; bone = bone.parent)
                                line.Append(FormattableString.Invariant($" {bone.name.Replace(' ', '_')} {bone.localPosition.x:0.000},{bone.localPosition.y:0.000},{bone.localPosition.z:0.000},{bone.localRotation.x:0.0000},{bone.localRotation.y:0.0000},{bone.localRotation.z:0.0000},{bone.localRotation.w:0.0000}"));
                            Debug.Log(line.ToString());
                        }
                        film.Take(i, (i + 1) / 120f, sc.CanShootNow && !ready, i == mark);
                        ready = sc.CanShootNow;
                    };
                    const int Lead = 8;             // frames kept before the switch
                    for (int s = 0; s < stretches.Length; s++)
                    {
                        UnityEngine.Random.InitState(1234 + s);
                        puppet.now = StateKeys(stretches[s], yaw, out float seconds);
                        if (s > 0)
                        {
                            last = r.Count + 1;     // this frame is still drawn with the old keys
                            if (s == 1) mark = last;
                        }
                        int n = seconds > 0f ? Mathf.RoundToInt(seconds / Step) : 400;
                        // N: a round passes half a metre right of his head. H: he is hit from the right
                        if (stretches[s].Trim().Split(' ')[0].Contains("N"))
                            GameEvents.RaiseNearMiss(new NearMissEvent { listener = sc.Combatant, distance = 0.5f, closestPoint = sc.AimOrigin + right * 0.5f });
                        if (stretches[s].Trim().Split(' ')[0].Contains("H"))
                        {
                            var hit = new DamageInfo { amount = 9f, direction = -right, point = sc.AimOrigin, type = DamageType.Bullet, weaponName = "test" };
                            sc.Health.SetInvulnerable(0f);
                            sc.Health.ApplyDamage(ref hit);
                        }
                        if (stretches[s].Trim().Split(' ')[0].Contains("X"))
                        {
                            var end = new DamageInfo { amount = 900f, direction = -ahead, point = sc.AimOrigin, type = DamageType.Bullet, weaponName = "test" };
                            _drawer.keep = null;
                            sc.Health.SetInvulnerable(0f);
                            sc.Health.ApplyDamage(ref end);
                        }
                        for (int f = 0; f < n; f++)
                        {
                            float left = Vector3.Dot(lip - sc.transform.position, ahead);
                            if (s == 0 && seconds <= 0f && left <= 0f) break;
                            on |= s > 0 || (seconds > 0f ? f >= n - Lead : left < sc.Movement.Speed * Lead * Step);
                            if (movie && on) _drawer.path = Path.Combine(_folder, $"st_{tag}_{name}_{r.Count:000}.png");
                            yield return null;
                            puppet.now.grenade = false;         // the puppet lets go of the other one-shots itself
                        }
                    }
                    yield return null;                          // the last frame of the last stretch
                    on = false;
                    _drawer.each = null;

                    // after every case: the time limit of a batch run may end it
                    var table = new StringBuilder(r.Count * 700);
                    for (int i = 0; i < r.Count; i++) r[i].Print(table, $"{main.DisplayName}\t{name}", (i - mark) * Step);
                    File.AppendAllText(rowsAt, table.ToString());
                    string numbers = StateNumbers(r, mark), file = $"state_{tag}_{name}.png";
                    File.AppendAllText(sumsAt, $"{main.DisplayName}\t{name}\t{numbers}\n");
                    film.Save(Path.Combine(_folder, file));
                    Debug.Log($"[LR2] PAIR SHOTS state {main.DisplayName} {name}: {numbers.Replace('\t', ' ')} -> {file}");
                    if (name == "grenade") yield return Frames(240);
                }
                main.Fired -= onFired;
            }
            film.Close();
            sc.InputSource = before;
            Debug.Log($"[LR2] PAIR SHOTS state: {(LR2Anim.StateFlow ? "on" : "off")}; columns: largest change of the speed in one frame of the eye (cm/s, deg/s), how far it goes up or down within 0.27 s and how fast (cm, cm/s), of the gun in the view (cm/s, deg/s, when), " +
                      "of the left hand on the gun, hips, chest and head; degrees the gun first went the wrong way; what it was still off its end after 0.1 and 0.167 s; when it was there; the least of the run in the body; frames in the air for the Animator; " +
                      "then what must not change: frames in the air, way walked, first moment a round is possible, sight up, first round, guns changed; last, percent of the old gun in the picture when it went, and the motions played");
            foreach (var b in stages) UnityEngine.Object.Destroy(b);
            At(home, yaw);
        }

        // 01-01: -lr2StateMore "name=keys;name=keys": further cases without a build; with -lr2StateCases their names have to be in that list too
        private static List<(string name, string keys, float edge, float window)> MoreStateCases()
        {
            var all = new List<(string name, string keys, float edge, float window)>(StateCases);
            string more = LR2PresenterProbe.Arg("-lr2StateMore");
            if (more != null)
                foreach (string one in more.Split(';'))
                    if (one.Contains("=")) all.Add((one.Substring(0, one.IndexOf('=')).Trim(), one.Substring(one.IndexOf('=') + 1).Trim(), 0f, 1.5f));
            return all;
        }

        private static SoldierInput StateKeys(string stretch, float yaw, out float seconds)
        {
            var words = stretch.Trim().Split(' ');
            seconds = words.Length > 1 ? float.Parse(words[1], CultureInfo.InvariantCulture) : 0f;
            var now = SoldierInput.Empty;
            now.absoluteLook = true;
            now.aimYaw = yaw;
            foreach (char key in words[0])
                switch (key)
                {
                    case 'W': now.move.y += 1f; break;
                    case 'S': now.move.y -= 1f; break;
                    case 'D': now.move.x += 1f; break;
                    case 'A': now.move.x -= 1f; break;
                    case 'R': now.sprint = true; break;
                    case 'a': now.aim = true; break;
                    case 'f': now.fire = true; break;
                    case 'c': now.crouchHold = true; break;
                    case 'q': now.lean = -1f; break;
                    case 'e': now.lean = 1f; break;
                    case 'u': now.aimPitch -= 40f; break;
                    case 'd': now.aimPitch += 40f; break;
                    case 'J': now.jump = true; break;
                    case 'L': now.slide = true; break;
                    case 'P': now.prone = true; break;
                    case 'G': now.grenade = true; break;
                    case 'o': now.reload = true; break;
                    case 'k': now.melee = true; break;
                    case '0': case '1': case '2': now.weaponSlot = key - '0'; break;
                }
            return now;
        }

        private struct StateRow
        {
            public LR2Item item;
            public bool counts, steps, animatorAir, can, fired;
            public SoldierMoveState state;
            public SoldierStance stance;
            public float ads, share, run, body, arms, seen;
            public string motion;
            public Vector3 root;
            public Vector3 drawnMove, drawnTurn;    // what BodycamRig adds to the picture only: metres (facing frame), degrees
            /// <summary>The gun as the eye sees it, the eye in the body and against the look, the left hand on the gun, the rest in the body.</summary>
            public Pose gun, eye, hand, hips, chest, head;

            public void Print(StringBuilder to, string who, float t)
            {
                to.Append(FormattableString.Invariant($"{who}\t{t:0.0000}\t{state}\t{stance}\t{(steps ? 1 : 0)}\t{(animatorAir ? 1 : 0)}\t{(can ? 1 : 0)}\t{ads:0.0000}\t{share:0.0000}\t{run:0.0000}\t{body:0.0000}\t{arms:0.0000}"));
                foreach (var p in new[] { gun, eye, hand, hips, chest, head })
                    to.Append(FormattableString.Invariant($"\t{p.position.x:0.00000}\t{p.position.y:0.00000}\t{p.position.z:0.00000}\t{p.rotation.x:0.000000}\t{p.rotation.y:0.000000}\t{p.rotation.z:0.000000}\t{p.rotation.w:0.000000}"));
                to.Append('\t').Append(motion ?? "-");
                to.Append(FormattableString.Invariant($"\t{drawnMove.x:0.0000}\t{drawnMove.y:0.0000}\t{drawnMove.z:0.0000}\t{drawnTurn.x:0.000}\t{drawnTurn.y:0.000}\t{drawnTurn.z:0.000}\n"));
            }
        }

        /// <summary>The turn from one to the other as a vector in degrees.</summary>
        private static Vector3 Between(Quaternion from, Quaternion to)
        {
            (Quaternion.Inverse(from) * to).ToAngleAxis(out float a, out Vector3 axis);
            if (a > 180f) a -= 360f;
            return float.IsNaN(axis.x) || float.IsInfinity(axis.x) ? Vector3.zero : axis * a;
        }

        /// <summary>Largest change of speed from one frame to the next, as it was measured in the logs of the matches (cm/s and deg/s inside 1/60 s).</summary>
        private static void Jolt(List<StateRow> r, int mark, Func<StateRow, Pose> of, bool onGun, out float cm, out float deg, out float at)
        {
            cm = deg = at = 0f;
            for (int i = 2; i < r.Count; i++)
            {
                if (!r[i].counts || (onGun && (r[i].item != r[i - 1].item || r[i - 1].item != r[i - 2].item))) continue;       // another gun is no movement
                Pose a = of(r[i - 2]), b = of(r[i - 1]), c = of(r[i]);
                cm = Mathf.Max(cm, (c.position - 2f * b.position + a.position).magnitude * 100f / Step);
                float turn = (Between(b.rotation, c.rotation) - Between(a.rotation, b.rotation)).magnitude / Step;
                if (turn > deg) { deg = turn; at = (i - mark) * Step; }
            }
        }

        /// <summary>For a check of the grip: where hand and arm are in the space of the knife, in centimetres, once for the driver and once as drawn.</summary>
        private static string KnifeGrip(SoldierController sc, GenericBoneMirror drawn, Transform knife, string name, float t)
        {
            var rig = sc.GetComponentInChildren<KINEMATION.Shared.KAnimationCore.Runtime.Rig.KRigComponent>(true);
            Transform Rig(string n) => rig != null ? rig.GetRigTransform(new KINEMATION.Shared.KAnimationCore.Runtime.Rig.KRigElement(-1, n)) : null;
            Transform Seen(HumanBodyBones b) => drawn != null ? drawn.GetVisualBone(b) : null;
            Transform Driver(HumanBodyBones b) => LR2Bones.Get(sc.Animator, b);
            string On(Transform x)
            {
                if (x == null) return "-";
                Vector3 p = Quaternion.Inverse(knife.rotation) * (x.position - knife.position) * 100f;
                return FormattableString.Invariant($"{p.x:0.0},{p.y:0.0},{p.z:0.0}");
            }
            float Arm(Func<HumanBodyBones, Transform> of)
            {
                Transform a = of(HumanBodyBones.RightUpperArm), b = of(HumanBodyBones.RightLowerArm), c = of(HumanBodyBones.RightHand);
                return a == null || b == null || c == null ? -1f : Vector3.Distance(a.position, c.position) / Mathf.Max(0.01f, Vector3.Distance(a.position, b.position) + Vector3.Distance(b.position, c.position));
            }
            return FormattableString.Invariant($"[LR2] GRIP {name} {t:0.000} bone {On(Rig(FPSANames.IkWeaponBone))} ik {On(Rig(FPSANames.IkRightHand))} driver {On(Driver(HumanBodyBones.RightHand))} seen {On(Seen(HumanBodyBones.RightHand))} knuckle {On(Seen(HumanBodyBones.RightMiddleProximal))} arm {Arm(Driver):0.000} {Arm(Seen):0.000} gap {(drawn != null ? drawn.HandErrorRight * 100f : -1f):0.0}");
        }

        private static string StateNumbers(List<StateRow> r, int mark)
        {
            int n = r.Count;
            if (mark < 3 || n - mark < 20) return "too short";
            Jolt(r, mark, x => x.eye, false, out float eye, out float eyeTurn, out _);
            Jolt(r, mark, x => x.gun, true, out float gun, out float gunTurn, out float gunAt);
            Jolt(r, mark, x => x.hand, true, out float hand, out float handTurn, out _);
            Jolt(r, mark, x => x.hips, false, out float hips, out _, out _);
            Jolt(r, mark, x => x.chest, false, out _, out float chest, out _);
            Jolt(r, mark, x => x.head, false, out _, out float head, out _);

            // how far within 0.27 s, and how fast, the whole picture goes up or down
            float hop = 0f, lift = 0f;
            for (int i = mark; i < n; i++)
            {
                if (!r[i].counts) continue;
                float y = r[i].eye.position.y, low = y, high = y;
                for (int k = Mathf.Max(i - 16, mark - 1); k < i; k++) { low = Mathf.Min(low, r[k].eye.position.y); high = Mathf.Max(high, r[k].eye.position.y); }
                hop = Mathf.Max(hop, (high - low) * 100f);
                lift = Mathf.Max(lift, Mathf.Abs(y - r[i - 1].eye.position.y) * 100f / Step);
            }

            // where the gun comes to rest: the middle of the last quarter of a second, because a walk never stands still
            const int Tail = 15;
            Vector3 rest = Vector3.zero;
            var sum = Vector4.zero;
            Quaternion end = r[n - 1].gun.rotation;
            for (int i = n - Tail; i < n; i++)
            {
                Quaternion q = r[i].gun.rotation;
                rest += r[i].gun.position / Tail;
                sum += (Quaternion.Dot(q, end) < 0f ? -1f : 1f) * new Vector4(q.x, q.y, q.z, q.w);
            }
            sum.Normalize();
            end = new Quaternion(sum.x, sum.y, sum.z, sum.w);
            Vector3 came = Between(end, r[mark - 1].gun.rotation), way = came.normalized;
            float Off(int i) => Quaternion.Angle(end, r[Mathf.Min(i, n - 1)].gun.rotation);
            float swing = 0f, least = 1f;
            int air = 0, falls = 0, canAt = -1, aimedAt = -1, roundAt = -1, swapAt = -1, there = n - 1;
            var motions = new StringBuilder();
            for (int i = mark; i < n; i++)
            {
                swing = Mathf.Max(swing, Vector3.Dot(Between(end, r[i].gun.rotation), way) - came.magnitude);
                least = Mathf.Min(least, r[i].run);
                if (r[i].animatorAir) air++;
                if (r[i].state == SoldierMoveState.InAir) falls++;
                if (!r[i].can) canAt = i + 1;
                if (aimedAt < 0 && r[i].ads > 0.99f) aimedAt = i;
                if (roundAt < 0 && r[i].fired) roundAt = i;
                if (swapAt < 0 && r[i].item != r[i - 1].item) swapAt = i;
                if (r[i].motion != null) motions.Append(FormattableString.Invariant($"{(motions.Length > 0 ? ", " : "")}{r[i].motion} {(i - mark) * Step:0.00}"));
            }
            while (there > mark && r[there - 1].item == r[n - 1].item && Off(there - 1) < 4f && (r[there - 1].gun.position - rest).magnitude < 0.025f) there--;
            float When(int i) => i < 0 ? -1f : (i - mark) * Step;
            Vector3 walked = r[n - 1].root - r[mark].root;
            return FormattableString.Invariant($"{eye:0}\t{eyeTurn:0}\t{hop:0.0}\t{lift:0}\t{gun:0}\t{gunTurn:0}\t{gunAt:0.00}\t{hand:0}\t{handTurn:0}\t{hips:0}\t{chest:0}\t{head:0}\t{swing:0.0}\t{Off(mark + 6):0.0}\t{Off(mark + 10):0.0}\t{(r[Mathf.Min(mark + 10, n - 1)].gun.position - rest).magnitude * 100f:0.0}\t{When(there):0.000}\t{least:0.00}\t{air}\t{falls}\t{new Vector2(walked.x, walked.z).magnitude:0.000}\t{When(canAt):0.000}\t{When(aimedAt):0.000}\t{When(roundAt):0.000}\t{When(swapAt):0.000}\t{(swapAt > 0 ? r[swapAt - 1].seen : 0f):0}\t{(motions.Length > 0 ? motions.ToString() : "-")}");
        }

        /// <summary>How much of a gun is in the picture: percent of the corners of the boxes round its parts.</summary>
        private static float InPicture(Camera view, Transform gun, List<Renderer> parts)
        {
            int all = 0, seen = 0;
            gun.GetComponentsInChildren(false, parts);
            foreach (var part in parts)
            {
                if (!part.enabled || part is ParticleSystemRenderer) continue;
                Bounds b = part.localBounds;
                for (int k = 0; k < 8; k++)
                {
                    Vector3 corner = b.center + Vector3.Scale(b.extents, new Vector3((k & 1) * 2 - 1, (k & 2) - 1, (k >> 1 & 2) - 1));
                    Vector3 p = view.WorldToViewportPoint(part.localToWorldMatrix.MultiplyPoint3x4(corner));
                    all++;
                    if (p.z > 0.02f && p.x > 0f && p.x < 1f && p.y > 0f && p.y < 1f) seen++;
                }
            }
            return all > 0 ? 100f * seen / all : 0f;
        }
    }
}
