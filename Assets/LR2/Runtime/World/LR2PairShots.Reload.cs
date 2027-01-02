using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.Weapons;
using LR2.Weapons.Roster;
using LR2.Weapons.Special;
using Unity.Collections;
using UnityEngine;

namespace LR2.World
{
    internal sealed partial class LR2PairShots
    {
        /// <summary>
        /// Owner 1 January ("Some of the new weapon reloads are HORRIBLE"), <c>-lr2PairParts reload</c>: the reload of every gun, with rounds left
        /// (tac) and empty, through the player's own eyes (own) and on another soldier from his left front (side), standing still.
        /// <c>-lr2ReloadGuns 0,7,16</c>: 0 MK18, 1 AK-12, 2 AK-74N, 3 FAL, 4 SVD, 5 to 10 the roster, 11 to 15 the special guns (they need
        /// <c>-lr2SpecialWeapons 2</c>), 16 the MK23. <c>-lr2ReloadKinds tac,empty</c>, <c>-lr2ReloadViews own,side</c>, <c>-lr2ReloadEvery n</c>
        /// (every n-th frame becomes a picture, 0 none). <c>-lr2ReloadTimes n</c>: each case n times, to see the variations.
        /// <c>reload_times.tsv</c>: what must not change, one row a case: seconds after the key. <c>reload.tsv</c>: every frame.
        /// <c>-lr2ReloadVariation a|b|c|all</c>: which one of a written reload. <c>-lr2ReloadBreak</c>, <c>-lr2ReloadStance</c>: further down.
        /// Other frame rates with <c>-lr2PairFps</c>. Frame 0 is the first one in which the gun reloads.
        /// <c>-lr2ReloadSound</c>: the game's mix of the same frames in <c>snd_*.f32</c> (float32, for a clip with sound).
        /// </summary>
        private IEnumerator ReloadFilm(Vector3 outside, float yaw)
        {
            var near = _others.Concat(Combatant.All).FirstOrDefault(c => c != null && c.IsAlive && !c.IsLocalPlayer && c.GetComponent<SoldierController>() != null);
            string guns = LR2PresenterProbe.Arg("-lr2ReloadGuns") ?? "0,1,2,3,4,16,5,6,7,8,9,10,11,12,13,14,15";
            string kinds = LR2PresenterProbe.Arg("-lr2ReloadKinds") ?? "tac,empty", views = LR2PresenterProbe.Arg("-lr2ReloadViews") ?? "own,side";
            int every = Mathf.Max(0, (int)LR2RunFlags.Number("-lr2ReloadEvery", 1f)), times = Mathf.Max(1, (int)LR2RunFlags.Number("-lr2ReloadTimes", 1f));
            string[] breaks = LR2PresenterProbe.Arg("-lr2ReloadBreak")?.Split(',');
            if (breaks != null) times = breaks.Length;
            string stance = LR2PresenterProbe.Arg("-lr2ReloadStance");
            if (near == null && views.Contains("side")) { Debug.Log("[LR2] PAIR SHOTS reload: no other soldier"); views = "own"; }
            Alone(near);
            // the sun from behind his left shoulder: it lights the side of the gun that both views look at
            var weather = WeatherSystem.Instance;
            if (weather != null && weather.SunLight != null)
            {
                Vector3 way = weather.SunLight.transform.forward; way.y = 0f;
                if (way.sqrMagnitude > 0.01f) yaw = Quaternion.LookRotation(way).eulerAngles.y + 40f;
            }

            // the weather goes by the clock of the match: it is set to clear once more and then held
            if (weather != null)
            {
                if (weather.ForceWeatherNow(WeatherKind.DuskClear)) weather.EndThunderRain();
                yield return Frames(200);
                weather.enabled = false;
            }
            bool lasers = WeaponLaser.Hidden;
            WeaponLaser.Hidden = true;          // the one of the soldier behind crossed the picture

            Vector3 home = outside, ahead = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward, right = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
            outside += Vector3.up * 60f;
            var stage = GameObject.CreatePrimitive(PrimitiveType.Cube);
            stage.name = "[LR2 reload stage]";
            stage.layer = LayerMask.NameToLayer("Default");
            stage.transform.localScale = new Vector3(80f, 1f, 80f);
            stage.transform.position = outside - Vector3.up * 0.5f;
            Concrete(stage);
            Physics.SyncTransforms();
            outside += Vector3.up * 0.05f;

            string rowsAt = Path.Combine(_folder, "reload.tsv"), timesAt = Path.Combine(_folder, "reload_times.tsv");
            File.WriteAllText(rowsAt, "gun\tview\tkind\tframe\tt\treloading\tprogress\tammo\tcan_fire\tgun_x\tgun_y\tgun_z\tgun_pitch\tgun_yaw\tgun_roll\tleft_x\tleft_y\tleft_z\tright_x\tright_y\tright_z" +
                "\tmag_cm\tmag_deg\tmag_shown\tpart_cm\tpart_deg\tleft_to_mag_cm\tleft_to_part_cm\tright_to_part_cm\tleft_wrist_deg\tright_wrist_deg\tleft_reach\tright_reach\tleft_u\tleft_v\n");
            File.WriteAllText(timesAt, "index\tgun\tview\tkind\tmagazine_size\tammo_before\tammo_after\tscripted\tcue_mag_out_s\tcue_mag_in_s\tcue_bolt_s\tsound_out_from_s\tsound_in_from_s\tsound_bolt_from_s\tmag_leaves_s\tmag_home_s\tpart_moves_s\tpart_home_s\trounds_count_s\tready_s\tframes\n");

            SoldierController player = _player, other = near != null ? near.GetComponent<SoldierController>() : null;
            ISoldierInputSource before = player.InputSource, otherBefore = other != null ? other.InputSource : null;
            foreach (string one in guns.Split(','))
            {
                int index = int.Parse(one);
                foreach (string view in views.Split(','))
                {
                    bool own = view == "own";
                    var sc = own ? player : other;
                    var puppet = new Puppet { now = StateKeys("-", yaw, out _) };
                    sc.InputSource = puppet;
                    if (!own) player.InputSource = new Puppet { now = StateKeys("-", yaw, out _) };
                    // the one who is not filmed stands out of the picture
                    At(own ? outside : outside + ahead * 9f, yaw);
                    if (other != null)
                    {
                        if (other.IsDead) other.Respawn(own ? outside - ahead * 9f : outside, yaw); else other.Teleport(own ? outside - ahead * 9f : outside, yaw);
                        other.Health.SetInvulnerable(600f);
                    }
                    bool pistol = index == 16;
                    if (!pistol) sc.CheckGiveGun(index);
                    yield return Frames(30);
                    if (pistol) puppet.now.weaponSlot = 1;
                    yield return Frames(110);
                    var gun = sc.ActiveFirearm;
                    if (gun == null) { Debug.Log($"[LR2] PAIR SHOTS reload: no gun {index}"); continue; }
                    string tag = $"{index:00}_{gun.DisplayName.Replace(" ", "").Replace(".", "")}";
                    if (own) { if (index < 5) gun.SetConfiguredScopeChoice(1); yield return Frames(10); }

                    foreach (string kind in kinds.Split(','))
                        for (int turn = 0; turn < times; turn++)
                        {
                            _reloadBreak = breaks?[turn];
                            if (sc.IsDead)
                            {
                                sc.Respawn(outside, yaw);
                                yield return Frames(30);
                                if (!pistol) sc.CheckGiveGun(index);
                                yield return Frames(110);
                                gun = sc.ActiveFirearm;
                            }
                            puppet.now.crouchHold = stance == "crouch";
                            puppet.now.move = stance == "walk" ? new Vector2(0f, 1f) : Vector2.zero;
                            if (stance == "prone" && turn == 0 && kind == kinds.Split(',')[0]) { puppet.now.prone = true; yield return Frames(90); }
                            yield return ReloadCase(sc, gun, puppet, index, tag + (times > 1 ? $"_{turn}" : ""), view, kind, every, outside, ahead, right, yaw, rowsAt, timesAt);
                        }
                    _drawer.pose = null;
                }
            }
            if (weather != null) weather.enabled = true;
            WeaponLaser.Hidden = lasers;
            player.InputSource = before;
            if (other != null) other.InputSource = otherBefore;
            UnityEngine.Object.Destroy(stage);
            At(home, yaw);
            Debug.Log("[LR2] PAIR SHOTS reload: done");
        }

        private static object Hidden(object of, string name) => of.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(of);

        /// <summary>A part of the gun as a box in its own space.</summary>
        private struct ReloadPart
        {
            public Transform at;
            public Bounds box;
            public bool Shown => at != null && at.gameObject.activeInHierarchy && at.lossyScale.x > 0.01f;

            /// <summary>Metres from the point to the box (0 inside).</summary>
            public float From(Vector3 p)
            {
                Vector3 l = at.InverseTransformPoint(p);
                return at.TransformVector(box.ClosestPoint(l) - l).magnitude;
            }
        }

        private static readonly string[] MagNames = { "Mag" }, OwnMagNames = { "Magazine" }, LoaderNames = { "SpeedLoader" }, PartNames = { "Moving", "Cover", "DrumCylinder", "Bolt", "Charge", "ChargingHandle", "Slider" };

        private static List<ReloadPart> ReloadParts(Transform gun, string[] names)
        {
            var found = new List<ReloadPart>();
            foreach (var bone in gun.GetComponentsInChildren<Transform>(true))
            {
                if (Array.IndexOf(names, bone.name) < 0) continue;
                Bounds box = default;
                bool any = false;
                void Add(Vector3 p) { if (any) box.Encapsulate(p); else { box = new Bounds(p, Vector3.zero); any = true; } }
                foreach (var f in bone.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (f.sharedMesh == null) continue;
                    var b = f.sharedMesh.bounds;
                    for (int i = 0; i < 8; i++)
                        Add(bone.InverseTransformPoint(f.transform.TransformPoint(b.center + Vector3.Scale(b.extents, new Vector3((i & 1) * 2 - 1, (i >> 1 & 1) * 2 - 1, (i >> 2 & 1) * 2 - 1)))));
                }
                foreach (var skin in gun.GetComponentsInChildren<SkinnedMeshRenderer>(false))
                {
                    var mesh = skin.sharedMesh;
                    if (mesh == null || !mesh.isReadable || !skin.enabled) continue;
                    var bones = skin.bones;
                    var mine = bones.Select(b => b != null && b.IsChildOf(bone)).ToArray();
                    if (!mine.Contains(true)) continue;
                    var weights = mesh.boneWeights;
                    var points = mesh.vertices;
                    var bind = mesh.bindposes;
                    for (int i = 0; i < weights.Length; i++)
                        if (weights[i].weight0 > 0.5f && mine[weights[i].boneIndex0])
                            Add(bone.InverseTransformPoint(bones[weights[i].boneIndex0].TransformPoint(bind[weights[i].boneIndex0].MultiplyPoint3x4(points[i]))));
                }
                if (any) found.Add(new ReloadPart { at = bone, box = box });
            }
            return found;
        }

        /// <summary><c>-lr2ReloadBreak sprint:.3,knife:.5,grenade:.2,swap:.6,death:.4</c>: each case is broken off so at that share.
        /// <c>-lr2ReloadStance crouch|prone|walk</c>.</summary>
        private string _reloadBreak;

        private static void BreakOff(SoldierController sc, Puppet puppet, string how)
        {
            switch (how)
            {
                case "sprint": puppet.now.move = new Vector2(0f, 1f); puppet.now.sprint = true; break;
                case "knife": puppet.now.melee = true; break;
                case "grenade": puppet.now.grenade = true; break;
                case "swap": puppet.now.weaponSlot = 1; break;
                case "aim": puppet.now.aim = true; break;
                default: sc.Health.SetInvulnerable(0f); sc.Health.Kill(); break;
            }
        }

        private IEnumerator ReloadCase(SoldierController sc, LR2Firearm gun, Puppet puppet, int index, string tag, string view, string kind, int every,
            Vector3 outside, Vector3 ahead, Vector3 right, float yaw, string rowsAt, string timesAt)
        {
            bool own = view == "own", empty = kind == "empty";
            sc.RefillAmmo();
            gun.NetSetAmmo(empty ? 1 : Mathf.Max(1, gun.MagazineSize / 2), gun.MagazineSize * 3);
            yield return Frames(20);
            UnityEngine.Random.InitState(4321);
            if (empty && (gun.Special == null || gun.Special.Kind != SpecialWeaponKind.RailRifle))
            {
                // the last round leaves as in play, so that the bolt stands as it would; a gun that needs a charge is emptied by hand
                puppet.now.fire = true;
                for (int i = 0; i < 20 && gun.AmmoInMagazine > 0; i++) yield return null;
                puppet.now.fire = false;
                if (gun.AmmoInMagazine > 0) gun.NetSetAmmo(0, gun.MagazineSize * 3);
            }
            for (int i = 0; i < 400 && gun.IsReloading; i++) yield return null;     // the gun began by itself
            // the rail rifle reloads by itself once it is empty: it is emptied in the moment the key is pressed
            bool itself = gun.Special != null && gun.Special.Kind == SpecialWeaponKind.RailRifle;
            if (empty && !itself && gun.AmmoInMagazine > 0) gun.NetSetAmmo(0, gun.MagazineSize * 3);
            yield return Frames((int)LR2RunFlags.Number("-lr2ReloadRest", 110f));
            if (empty && itself) gun.NetSetAmmo(0, gun.MagazineSize * 3);

            var mirror = sc.GetComponentInChildren<GenericBoneMirror>(true);
            Transform Seen(HumanBodyBones b) => (mirror != null ? mirror.GetVisualBone(b) : null) ?? LR2Bones.Get(sc.Animator, b);
            Transform lHand = Seen(HumanBodyBones.LeftHand), rHand = Seen(HumanBodyBones.RightHand), lLow = Seen(HumanBodyBones.LeftLowerArm), rLow = Seen(HumanBodyBones.RightLowerArm),
                lUp = Seen(HumanBodyBones.LeftUpperArm), rUp = Seen(HumanBodyBones.RightUpperArm), lMid = Seen(HumanBodyBones.LeftMiddleProximal), rMid = Seen(HumanBodyBones.RightMiddleProximal);
            Transform[] Tips(bool left) => (left
                ? new[] { HumanBodyBones.LeftThumbDistal, HumanBodyBones.LeftIndexDistal, HumanBodyBones.LeftMiddleDistal, HumanBodyBones.LeftRingDistal, HumanBodyBones.LeftMiddleIntermediate }
                : new[] { HumanBodyBones.RightThumbDistal, HumanBodyBones.RightIndexDistal, HumanBodyBones.RightMiddleDistal, HumanBodyBones.RightRingDistal, HumanBodyBones.RightMiddleIntermediate })
                .Select(Seen).Where(t => t != null).ToArray();
            Transform[] lTips = Tips(true), rTips = Tips(false);
            var mags = ReloadParts(gun.transform, OwnMagNames);              // a new gun's magazine is a piece of its own under that bone
            if (mags.Count == 0) mags = ReloadParts(gun.transform, MagNames);
            var parts = ReloadParts(gun.transform, PartNames);
            Transform g = gun.transform;
            Pose On(Transform t) => new Pose(Quaternion.Inverse(g.rotation) * (t.position - g.position), Quaternion.Inverse(g.rotation) * t.rotation);
            var magRest = mags.Select(m => On(m.at)).ToArray();
            var partRest = parts.Select(m => On(m.at)).ToArray();
            string boxes = string.Join(", ", mags.Concat(parts).Select(p => $"{p.at.name} {(Vector3.Scale(p.box.size, p.at.lossyScale) * 100f).ToString("F1")}"));

            // one number for the fingers: thumb and the nearest other finger both at the thing
            float Gap(Transform[] tips, List<ReloadPart> things)
            {
                float best = 9.99f;
                foreach (var thing in things)
                {
                    if (!thing.Shown) continue;
                    float thumb = tips.Length > 0 ? thing.From(tips[0].position) : 9.99f, finger = 9.99f;
                    for (int i = 1; i < tips.Length; i++) finger = Mathf.Min(finger, thing.From(tips[i].position));
                    best = Mathf.Min(best, Mathf.Max(thumb, finger));
                }
                return best * 100f;
            }
            float Bend(Transform low, Transform hand, Transform mid) => low == null || hand == null || mid == null ? 0f : Vector3.Angle(hand.position - low.position, mid.position - hand.position);
            float Reach(Transform up, Transform low, Transform hand) => up == null || low == null || hand == null ? 0f
                : Vector3.Distance(up.position, hand.position) / (Vector3.Distance(up.position, low.position) + Vector3.Distance(low.position, hand.position));

            float pressed = Time.time, magLeaves = -1f, magHome = -1f, partMoves = -1f, partHome = -1f, counts = -1f, ready = -1f;
            int ammo = gun.AmmoInMagazine, size = gun.MagazineSize, frame = -1, after = 0;
            bool started = false;
            var rows = new StringBuilder(200000);
            string cues = null;
            var loader = mags;

            void Side()
            {
                Vector3 middle = sc.transform.position + Vector3.up * 1.30f + ahead * 0.34f, eye = middle - right * 0.72f + ahead * 0.52f + Vector3.up * 0.06f;
                _drawer.pose = own ? (Pose?)null : new Pose(eye, Quaternion.LookRotation(middle - eye));
            }
            int broken = 0;
            float breakAt = _reloadBreak != null ? float.Parse(_reloadBreak.Split(':')[1], System.Globalization.CultureInfo.InvariantCulture) : 2f;
            Side();
            // the sound of each filmed frame; while AudioRenderer runs nothing goes to the speakers, so a muted run stays muted
            FileStream pcm = null;
            if (LR2RunFlags.HasFlag("-lr2ReloadSound"))
            {
                pcm = File.Create(Path.Combine(_folder, $"snd_{tag}_{kind}_{view}.f32"));
                AudioRenderer.Start();
                AudioListener.volume = 1f;
                Debug.Log($"[LR2] PAIR SHOTS reload sound: {AudioSettings.outputSampleRate} Hz, {LR2FilmCapture.Channels()} channels");
            }
            void Hear(bool keep)
            {
                if (pcm == null) return;
                AudioListener.volume = 1f;
                int n = AudioRenderer.GetSampleCountForCaptureFrame() * LR2FilmCapture.Channels();
                if (n <= 0) return;
                var buf = new NativeArray<float>(n, Allocator.Temp);
                if (AudioRenderer.Render(buf) && keep) pcm.Write(buf.Reinterpret<byte>(4).ToArray(), 0, n * 4);
                buf.Dispose();
            }
            puppet.now.reload = true;
            _drawer.each = () =>
            {
                Hear(started || gun.IsReloading);
                if (!started && !gun.IsReloading) return;
                if (!started)
                {
                    started = true;
                    float all = Hidden(gun, "_reloadDuration") is float d ? d : 0f;
                    string from = "";
                    if (Hidden(gun, "_reloadCues") is Array list)
                        foreach (object cue in list)
                        {
                            var clip = cue.GetType().GetField("clip")?.GetValue(cue) as AudioClip;
                            from += "\t" + (clip != null && cue.GetType().GetField("startAt")?.GetValue(cue) is float s ? s.ToString("0.000") : "-");
                        }
                    cues = FormattableString.Invariant($"{(gun.ScriptedReload && own ? 1 : 0)}\t{gun.ReloadMagOutAt * all:0.000}\t{gun.ReloadMagInAt * all:0.000}\t{(gun.ReloadBoltAt < 1.5f ? gun.ReloadBoltAt * all : -1f):0.000}") + from;
                    pressed = Time.time;
                }
                frame++;
                // the loader of the revolver is made in its first reload; it stands in the columns of the magazine
                if (mags.Count == 0 && frame % 5 == 0) loader = ReloadParts(gun.transform, LoaderNames);
                float t = Time.time - pressed;
                var cam = _drawer.view.transform;
                Quaternion inEye = own ? Quaternion.Inverse(cam.rotation) : Quaternion.Inverse(Quaternion.Euler(0f, sc.Yaw, 0f));
                Vector3 zero = own ? cam.position : sc.transform.position, e = (inEye * g.rotation).eulerAngles, p = inEye * (g.position - zero);
                float magCm = 0f, magDeg = 0f, partCm = 0f, partDeg = 0f;
                for (int i = 0; i < mags.Count; i++)
                {
                    var at = On(mags[i].at);
                    magCm = Mathf.Max(magCm, (at.position - magRest[i].position).magnitude * 100f);
                    magDeg = Mathf.Max(magDeg, Quaternion.Angle(at.rotation, magRest[i].rotation));
                }
                for (int i = 0; i < parts.Count; i++)
                {
                    if (!parts[i].Shown) continue;
                    var at = On(parts[i].at);
                    partCm = Mathf.Max(partCm, (at.position - partRest[i].position).magnitude * 100f);
                    partDeg = Mathf.Max(partDeg, Quaternion.Angle(at.rotation, partRest[i].rotation));
                }
                bool magOff = magCm > 0.5f || magDeg > 4f, partOff = partCm > 0.4f || partDeg > 3f;
                if (magOff && magLeaves < 0f) magLeaves = t;
                if (magOff) magHome = -1f; else if (magLeaves >= 0f && magHome < 0f) magHome = t;
                if (partOff && partMoves < 0f) partMoves = t;
                if (partOff) partHome = -1f; else if (partMoves >= 0f && partHome < 0f) partHome = t;
                if (counts < 0f && gun.AmmoInMagazine > ammo) counts = t;
                if (ready < 0f && gun.CanFire) ready = t;
                if (!gun.IsReloading) after++;
                Vector3 l = On(lHand).position, r = On(rHand).position, onScreen = _drawer.view.WorldToViewportPoint(lHand.position);
                rows.Append(FormattableString.Invariant($"{tag}\t{view}\t{kind}\t{frame}\t{t:0.0000}\t{(gun.IsReloading ? 1 : 0)}\t{gun.ReloadDisplayProgress:0.0000}\t{gun.AmmoInMagazine}\t{(gun.CanFire ? 1 : 0)}"));
                rows.Append(FormattableString.Invariant($"\t{p.x:0.0000}\t{p.y:0.0000}\t{p.z:0.0000}\t{-Mathf.DeltaAngle(0f, e.x):0.0}\t{Mathf.DeltaAngle(0f, e.y):0.0}\t{Mathf.DeltaAngle(0f, e.z):0.0}"));
                rows.Append(FormattableString.Invariant($"\t{l.x:0.0000}\t{l.y:0.0000}\t{l.z:0.0000}\t{r.x:0.0000}\t{r.y:0.0000}\t{r.z:0.0000}\t{magCm:0.0}\t{magDeg:0}\t{(mags.Exists(m => m.Shown) ? 1 : 0)}\t{partCm:0.0}\t{partDeg:0}"));
                rows.Append(FormattableString.Invariant($"\t{Gap(lTips, mags.Count > 0 ? mags : loader):0.0}\t{Gap(lTips, parts):0.0}\t{Gap(rTips, parts):0.0}\t{Bend(lLow, lHand, lMid):0}\t{Bend(rLow, rHand, rMid):0}\t{Reach(lUp, lLow, lHand):0.000}\t{Reach(rUp, rLow, rHand):0.000}\t{onScreen.x:0.000}\t{onScreen.y:0.000}\n"));
                if (every > 0 && frame % every == 0) ReloadPicture(Path.Combine(_folder, $"rl_{tag}_{kind}_{view}_{frame:000}.jpg"));
            };
            for (int i = 0; i < 620 && after < 42; i++)
            {
                UnityEngine.Random.InitState(1234 + i);
                Side();
                if (broken == 0 && _reloadBreak != null && started && gun.IsReloading && gun.ReloadDisplayProgress >= breakAt)
                {
                    broken = 1;
                    BreakOff(sc, puppet, _reloadBreak.Split(':')[0]);
                }
                yield return null;
                if (i > 30 && !started) break;
            }
            if (broken > 0)
            {
                _drawer.each = null;
                puppet.now.sprint = puppet.now.aim = false;
                puppet.now.move = Vector2.zero;
                yield return Frames(60);
                if (!sc.IsDead) { puppet.now.weaponSlot = index == 16 ? 1 : 0; yield return Frames(110); }
                sc.Health.SetInvulnerable(600f);
            }
            _drawer.each = null;
            if (pcm != null) { AudioListener.volume = 0f; AudioRenderer.Stop(); pcm.Dispose(); }
            File.AppendAllText(rowsAt, rows.ToString());
            string line = started
                ? FormattableString.Invariant($"{index}\t{gun.DisplayName}\t{view}\t{kind}\t{size}\t{ammo}\t{gun.AmmoInMagazine}\t{cues}\t{magLeaves:0.000}\t{magHome:0.000}\t{partMoves:0.000}\t{partHome:0.000}\t{counts:0.000}\t{ready:0.000}\t{frame + 1}")
                : $"{index}\t{gun.DisplayName}\t{view}\t{kind}\t{size}\t{ammo}\tNO RELOAD";
            File.AppendAllText(timesAt, line + "\n");
            Debug.Log($"[LR2] PAIR SHOTS reload {line.Replace('\t', ' ')}; boxes cm: {boxes}");
        }

        private Texture2D _reloadShot;

        private void ReloadPicture(string path)
        {
            if (_reloadShot == null) _reloadShot = new Texture2D(_rt.width, _rt.height, TextureFormat.RGB24, false);
            var old = RenderTexture.active;
            RenderTexture.active = _rt;
            _reloadShot.ReadPixels(new Rect(0, 0, _rt.width, _rt.height), 0, 0, false);
            RenderTexture.active = old;
            File.WriteAllBytes(path, _reloadShot.EncodeToJPG(88));
        }
    }
}
