using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using KINEMATION.ProceduralRecoilAnimationSystem.Runtime;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using LR2.Weapons;
using UnityEngine;

namespace LR2.World
{
    internal sealed partial class LR2PairShots
    {
        // ------------------------------------------------------------------ actions
        // A segment: seconds after the action starts, seconds it is held, keys. Held: W S walk, R sprint, f fire, a aim, q e lean.
        // Pressed once, on the first frame: r reload, k knife, G grenade, I inspect, B fire mode, V sight, c crouch toggle,
        // L slide, P prone toggle, J jump, o the other gun, m the own gun again, H a bullet hits him.
        private sealed class ComboAct
        {
            public string name;
            public float length;
            public (float at, float hold, string keys)[] parts;
            public int ammo = -1;       // rounds in the magazine before the case (-1: enough for everything)
            public bool wall;
        }

        private static ComboAct Act(string name, float length, params (float, float, string)[] parts) => new ComboAct { name = name, length = length, parts = parts };

        private static readonly ComboAct[] ComboActs =
        {
            Act("fire", 0.9f, (0f, 0.9f, "f")),
            Act("tap", 0.7f, (0f, 0.05f, "f"), (0.25f, 0.05f, "f"), (0.5f, 0.05f, "f")),
            Act("ads", 0.8f, (0f, 0.8f, "a")),
            Act("adsout", 0.8f, (0f, 0.4f, "a")),
            new ComboAct { name = "reload", length = 2.2f, parts = new[] { (0f, 0.05f, "r") }, ammo = 18 },
            new ComboAct { name = "reloadempty", length = 2.8f, parts = new[] { (0f, 0.05f, "r") }, ammo = 0 },
            Act("swap", 1.5f, (0f, 0.05f, "o"), (0.75f, 0.05f, "m")),
            Act("knife", 1.0f, (0f, 0.05f, "k")),
            Act("grenade", 1.2f, (0f, 0.05f, "G")),
            Act("inspect", 1.2f, (0f, 0.05f, "I")),
            Act("firemode", 0.5f, (0f, 0.05f, "B")),
            Act("sight", 1.1f, (0f, 1.1f, "a"), (0.45f, 0.05f, "V")),
            Act("sprint", 1.0f, (0f, 1.0f, "WR")),
            Act("slide", 1.5f, (0f, 1.1f, "WR"), (0.7f, 0.05f, "L")),
            Act("crouch", 1.2f, (0f, 0.05f, "c"), (0.8f, 0.05f, "c")),
            Act("prone", 2.6f, (0f, 0.05f, "P"), (1.7f, 0.05f, "P")),
            Act("jump", 1.1f, (0f, 1.0f, "W"), (0.15f, 0.05f, "J")),
            Act("lean", 1.1f, (0f, 0.55f, "e"), (0.55f, 0.55f, "q")),
            new ComboAct { name = "wall", length = 1.6f, parts = new[] { (0f, 1.1f, "W") }, wall = true },
            Act("hit", 0.4f, (0f, 0.05f, "H")),
        };

        private static ComboAct Of(string name) => Array.Find(ComboActs, a => a.name == name);

        private sealed class ComboCase
        {
            public string name;
            public readonly List<(float at, float hold, string keys)> parts = new List<(float, float, string)>();
            public int ammo = -1;
            public bool wall;
            public float End => parts.Count > 0 ? parts.Max(p => p.at + p.hold) : 0f;

            public ComboCase Add(ComboAct a, float at)
            {
                foreach (var p in a.parts) parts.Add((p.at + at, p.hold, p.keys));
                if (a.ammo >= 0 && ammo < 0) ammo = a.ammo;
                wall |= a.wall;
                return this;
            }
        }

        private static List<ComboCase> ComboCases(string sets, float[] phases, int chains, int seed)
        {
            var all = new List<ComboCase>();
            // each action alone: what a combination shows that this does not is the combination's own
            if (sets.Contains("solo"))
                foreach (var a in ComboActs)
                    all.Add(new ComboCase { name = "only:" + a.name }.Add(a, 0f));
            // one action begun while another is running
            if (sets.Contains("pairs"))
            {
                string[] firsts = { "fire", "reload", "reloadempty", "swap", "knife", "grenade", "sprint", "slide", "jump", "ads", "inspect", "prone" };
                string[] seconds = { "fire", "ads", "reload", "sprint", "swap", "knife", "grenade", "hit", "jump", "crouch", "inspect", "firemode" };
                foreach (float phase in phases)
                    foreach (string a in firsts)
                        foreach (string b in seconds)
                        {
                            if (a == b) continue;
                            var c = new ComboCase { name = $"{a}+{b}@{phase.ToString("0.00", CultureInfo.InvariantCulture)}" }.Add(Of(a), 0f).Add(Of(b), phase * Of(a).length);
                            all.Add(c);
                        }
                foreach (var (a, b) in new[] { ("fire", "lean"), ("fire", "wall"), ("fire", "sight"), ("fire", "adsout"), ("fire", "slide"), ("fire", "prone"), ("wall", "fire"), ("wall", "ads"), ("wall", "reload"),
                                               ("wall", "swap"), ("wall", "knife"), ("sight", "fire"), ("sight", "reload"), ("lean", "fire"), ("crouch", "fire"), ("firemode", "fire"), ("hit", "ads"), ("adsout", "fire") })
                    foreach (float phase in phases)
                        all.Add(new ComboCase { name = $"{a}+{b}@{phase.ToString("0.00", CultureInfo.InvariantCulture)}" }.Add(Of(a), 0f).Add(Of(b), phase * Of(a).length));
            }
            // every action with the trigger worked the whole way through it, and with the trigger held from the middle of it
            if (sets.Contains("fired"))
                foreach (var a in ComboActs)
                {
                    if (a.name == "fire" || a.name == "tap") continue;
                    var taps = new ComboCase { name = a.name + "+taps" }.Add(a, 0.2f);
                    for (float t = 0f; t < a.length + 0.6f; t += 0.17f) taps.parts.Add((t, 0.05f, "f"));
                    all.Add(taps);
                    var held = new ComboCase { name = a.name + "+held" }.Add(a, 0f);
                    held.parts.Add((a.length * 0.4f, a.length * 0.6f + 0.5f, "f"));
                    all.Add(held);
                    var aimed = new ComboCase { name = a.name + "+adsfire" }.Add(a, 0.45f);
                    aimed.parts.Add((0f, 0.45f + a.length * 0.5f, "a"));
                    aimed.parts.Add((0.3f, a.length + 0.6f, "f"));
                    all.Add(aimed);
                }
            // random chains of 4 to 6 inputs with the trigger held or tapped
            if (sets.Contains("chains"))
                for (int k = 0; k < chains; k++)
                {
                    var dice = new System.Random(seed + k);
                    var c = new ComboCase { name = $"chain{seed + k}" };
                    float t = 0f;
                    var words = new StringBuilder();
                    int n = 4 + dice.Next(3);
                    for (int i = 0; i < n; i++)
                    {
                        var a = ComboActs[2 + dice.Next(ComboActs.Length - 2)];
                        if (a.wall) a = Of("hit");
                        c.Add(a, t);
                        words.Append(i > 0 ? ">" : "").Append(a.name);
                        t += Mathf.Max(0.12f, a.length * (0.1f + 0.8f * (float)dice.NextDouble()));
                    }
                    bool held = dice.Next(2) == 0;
                    if (held) c.parts.Add((t * 0.2f, t * 0.8f + 0.3f, "f"));
                    else for (float s = 0f; s < t + 0.5f; s += 0.14f + 0.2f * (float)dice.NextDouble()) c.parts.Add((s, 0.05f, "f"));
                    c.name += (held ? "_held:" : "_taps:") + words;
                    all.Add(c);
                }
            return all;
        }

        private sealed class ComboPuppet : ISoldierInputSource
        {
            public SoldierInput now = SoldierInput.Empty;
            public void GetInput(SoldierController soldier, ref SoldierInput input)
            {
                input = now;
                now.jump = now.crouch = now.reload = now.slide = now.prone = now.melee = now.grenade = now.inspect = now.fireMode = now.cycleScope = false;
                now.weaponSlot = -1;
            }
        }

        // ------------------------------------------------------------------ one frame of a case
        private struct ComboRow
        {
            public LR2Item item;
            public bool fired, ads1, reloading, switching, throwing, stabbing, editing, can, muzzleSeen, sparks, flashOn;
            public SoldierMoveState state;
            public SoldierStance stance;
            public float ads, inPicture, muzzleZ, muzzleWall, lineOff, barrelOff, gapL, gapR, kickDeg, kickCm;
            public int magAmmo;
            public Vector3 parts;           // where magazine, bolt and handle of the gun are, in the gun
            public Pose gun, eye, right, left;
            public string layers, keys;
            public float hipsUp, headBoxUp;
            public Vector3 hipsAt, headBoxAt, aimAt, feet;    // over the feet in the body's frame; the last is the body itself in the world
            public string chain;                            // the bones above the hips: where each is in its parent
        }

        private sealed class ComboRef
        {
            public Pose gun, left, right;
            public string layers;
            public Vector3 parts;
            public bool set;
        }

        private sealed class ComboProblem
        {
            public string gun, name, what;
            public int frame;
            public float score, value, limit;
        }

        private const float LimitEye = 154f, LimitGun = 140f, LimitGunDeg = 116f, LimitHand = 64f, LimitHandDeg = 197f;
        private const int After = 12;       // frames after a round in which the calm shot says what is normal

        // largest change of speed by frames since the last round of a calm stand: [aimed, frames][eye, gun, gun deg, hand, hand deg]
        private readonly float[,,] _calmShot = new float[2, After + 1, 5];
        private readonly float[] _calmKickDeg = new float[2], _calmKickCm = new float[2], _calmLine = new float[2], _calmBarrel = new float[2];
        private readonly ComboRef[] _rest = { new ComboRef(), new ComboRef(), new ComboRef() };

        /// <summary>
        /// Audit 12-28, <c>-lr2PairParts combo</c>: actions begun while another one runs and while firing, through the normal input path.
        /// <c>-lr2ComboGun n</c> (0 MK18, 1 AK-12, 2 AK-74N, 3 FAL, 4 SVD, 5 MK23), <c>-lr2ComboSets solo,pairs,fired,chains</c>,
        /// <c>-lr2ComboPhases 0.15,0.5,0.85</c>, <c>-lr2ComboFilter text,text</c> (cases whose name holds one of them), <c>-lr2ComboFrom n</c>,
        /// <c>-lr2ComboSeconds s</c> (real time for the cases; the log says from which number to go on), <c>-lr2ComboStrips n</c> (the worst
        /// cases are played again and saved as strips), <c>-lr2ComboFrames</c> (every frame of every case into combo.tsv),
        /// <c>-lr2ComboFull</c> (full pictures round the worst frame of a strip), <c>-lr2ComboProbe</c> (every frame's hit boxes, drawn arms
        /// and line of a shot into probe.tsv), <c>-lr2ComboFilm a-b,c-d</c> (those frames of every case as pictures, own view and from the left side).
        /// </summary>
        private IEnumerator ComboFilm(Vector3 outside, float yaw)
        {
            var sc = _player;
            var mirror = sc.GetComponentInChildren<GenericBoneMirror>(true);
            var proxy = sc.GetComponentInChildren<RetargetProxy>(true);
            Transform Seen(HumanBodyBones b) => (mirror != null ? mirror.GetVisualBone(b) : null) ?? LR2Bones.Get(sc.Animator, b);
            Transform rHand = Seen(HumanBodyBones.RightHand), lHand = Seen(HumanBodyBones.LeftHand);
            if (rHand == null || lHand == null) { Debug.Log("[LR2] COMBO: no hands"); yield break; }

            var turn = Quaternion.Euler(0f, yaw, 0f);
            Vector3 ahead = turn * Vector3.forward, right = turn * Vector3.right, home = outside;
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
            var stages = new List<GameObject> { Block("[LR2 combo stage]", outside - Vector3.up * 0.5f, new Vector3(90f, 1f, 90f)) };
            Vector3 wallAt = outside + right * 25f;
            stages.Add(Block("[LR2 combo wall]", wallAt + ahead * 0.25f + Vector3.up * 1.5f, new Vector3(6f, 3f, 0.5f)));
            Physics.SyncTransforms();

            int choice = (int)LR2RunFlags.Number("-lr2ComboGun", 0f), slot = choice < 5 ? 0 : 1;
            string sets = LR2PresenterProbe.Arg("-lr2ComboSets") ?? "solo,pairs,fired,chains", filter = LR2PresenterProbe.Arg("-lr2ComboFilter");
            var phases = (LR2PresenterProbe.Arg("-lr2ComboPhases") ?? "0.15,0.5,0.85").Split(',').Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToArray();
            var cases = ComboCases(sets, phases, (int)LR2RunFlags.Number("-lr2ComboChains", 80f), (int)LR2RunFlags.Number("-lr2ComboSeed", 7000f));
            if (filter != null) cases = cases.Where(c => filter.Split(',').Any(f => c.name.Contains(f))).ToList();
            // cases given by hand instead of the matrix: -lr2ComboKeys "name=c@0+0.05 o@1+0.05;other=..." (keys@seconds+held)
            string byHand = LR2PresenterProbe.Arg("-lr2ComboKeys");
            if (byHand != null)
            {
                cases = byHand.Split(';').Select(one =>
                {
                    var halves = one.Split('=');
                    // "name#18": that many rounds in the magazine when the case begins
                    string[] named = halves[0].Split('#');
                    var hand = new ComboCase { name = named[0], ammo = named.Length > 1 ? int.Parse(named[1]) : -1, wall = named[0].StartsWith("wall") };
                    foreach (string word in halves[1].Split(' ', StringSplitOptions.RemoveEmptyEntries))
                    {
                        string[] w = word.Split('@', '+');
                        hand.parts.Add((float.Parse(w[1], CultureInfo.InvariantCulture), float.Parse(w[2], CultureInfo.InvariantCulture), w[0]));
                    }
                    return hand;
                }).ToList();
                filter = "";
            }
            int from = (int)LR2RunFlags.Number("-lr2ComboFrom", 0f), strips = (int)LR2RunFlags.Number("-lr2ComboStrips", 8f);
            float budget = LR2RunFlags.Number("-lr2ComboSeconds", 150f);
            bool everyFrame = LR2RunFlags.HasFlag("-lr2ComboFrames");

            bool probes = LR2RunFlags.HasFlag("-lr2ComboProbe");
            var filmed = (LR2PresenterProbe.Arg("-lr2ComboFilm") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(x => x.Split('-')).Select(x => (from: int.Parse(x[0]), to: int.Parse(x[x.Length - 1]))).ToList();
            var boxes = sc.GetComponentsInChildren<Hitbox>(true).Select(h => h.GetComponent<Collider>()).Where(x => x != null).ToArray();
            var arms = new[] { HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand }.Select(Seen).ToArray();
            var probe = new StringBuilder();
            string probeAt = Path.Combine(_folder, "probe.tsv");
            if (probes)
                File.WriteAllText(probeAt, "case\tframe\tfired\tox\toy\toz\tdx\tdy\tdz" + string.Concat(boxes.Select((x, i) => $"\tbox{i}_{x.name.Replace('\t', ' ')}.x\tbox{i}.y\tbox{i}.z")) +
                    string.Concat(new[] { "lup", "llo", "lha", "rup", "rlo", "rha" }.Select(n => $"\t{n}.x\t{n}.y\t{n}.z")) + "\n");

            var puppet = new ComboPuppet();
            var before = sc.InputSource;
            sc.InputSource = puppet;
            At(outside, yaw);
            yield return Frames(30);
            if (choice > 0 && choice < 5) sc.CheckGiveGun(choice);      // 0 is the gun he has: nothing is built anew
            else if (choice == 5) puppet.now.weaponSlot = 1;
            yield return Frames(120);
            var main = sc.ActiveFirearm;
            if (main == null) { Debug.Log("[LR2] COMBO: no gun"); yield break; }
            string tag = main.DisplayName.Replace(" ", "");
            bool fired = false, flashed = false;
            ParticleSystem[] sparks = null;
            Light flashLight = null;
            // a round: what the flash has in this moment, right after it was told to show
            Action onFired = () =>
            {
                fired = true;
                if (flashLight != null && flashLight.enabled) flashed = true;
                if (sparks != null) foreach (var p in sparks) if (p != null && p.particleCount > 0) flashed = true;
            };
            main.Fired += onFired;

            var rows = new List<ComboRow>(900);
            var problems = new List<ComboProblem>();
            var partList = new List<Renderer>(64);
            string rowsAt = Path.Combine(_folder, "combo.tsv"), casesAt = Path.Combine(_folder, "combo_cases.tsv"), problemsAt = Path.Combine(_folder, "combo_problems.tsv");
            if (everyFrame || filter != null) File.WriteAllText(rowsAt, "gun\tcase\tframe\tkeys\tfired\tads\treloading\tswitching\tthrowing\tstabbing\tediting\tstate\tstance\tgx\tgy\tgz\tgqx\tgqy\tgqz\tgqw\trx\try\trz\tlx\tly\tlz\tex\tey\tez\tin_picture\tmuzzle_z\tline_off\tbarrel_off\tgap_l\tgap_r\tkick_deg\tkick_cm\tsparks\tmag\tlayers\thips_up\thead_box_up\tlqx\tlqy\tlqz\tlqw\trqx\trqy\trqz\trqw\tpmag\tpbolt\tpcharge\thips_x\thips_z\thead_box_x\thead_box_z\taim_x\taim_y\taim_z\tfeet_x\tfeet_y\tfeet_z\tchain\n");
            File.WriteAllText(casesAt, "index\tgun\tcase\tframes\trounds\tscore\tworst\tinputs\n");
            File.WriteAllText(problemsAt, "gun\tcase\twhat\tframe\tt\tvalue\tlimit\tscore\n");

            Transform[] GunParts(Transform g) => new[] { "Mag", "Bolt", "Charge" }.Select(n => g.GetComponentsInChildren<Transform>(false).FirstOrDefault(t => t.name.Contains(n))).ToArray();
            var gunParts = GunParts(main.transform);
            sparks = main.GetComponentsInChildren<ParticleSystem>(true).Where(p => p.GetComponentInParent<MuzzleFlash>(true) != null).ToArray();
            var flash = main.GetComponentInChildren<MuzzleFlash>(true);
            flashLight = flash != null ? flash.GetComponentInChildren<Light>(true) : null;
            Debug.Log($"[LR2] COMBO {main.DisplayName}: {cases.Count} cases, from {from}; flash {(flash != null ? flash.name : "none")}, {sparks.Length} particle systems; mirror {(mirror != null)} proxy {(proxy != null)}; {main.DescribeMuzzleFlash()}");

            // hands: what the others see and can hit (hips and head hit box over the feet)
            Transform hipsSeen = Seen(HumanBodyBones.Hips);
            var headBox = sc.GetComponentsInChildren<Hitbox>(true).FirstOrDefault(h => h.Zone == HitZone.Head);

            void Record(string keys)
            {
                var item = sc.ActiveItem;
                if (item == null) return;
                var gun = item as LR2Firearm;
                Transform cam = _drawer.view.transform, g = item.transform;
                Quaternion inEye = Quaternion.Inverse(cam.rotation), onGun = Quaternion.Inverse(g.rotation), inBody = Quaternion.Inverse(Quaternion.Euler(0f, sc.Yaw, 0f));
                var row = new ComboRow
                {
                    item = item, keys = keys, fired = fired, reloading = sc.IsReloading, switching = sc.IsSwitchingWeapon, throwing = sc.IsThrowingGrenade,
                    stabbing = sc.IsStabbing, editing = sc.IsEditingAttachments, can = sc.CanShootNow, state = sc.Movement.State, stance = sc.Movement.Stance,
                    ads = gun != null ? gun.AdsEased : 0f, magAmmo = gun != null ? gun.AmmoInMagazine : -1,
                    gun = new Pose(inEye * (g.position - cam.position), inEye * g.rotation),
                    eye = new Pose(inBody * (cam.position - sc.transform.position), Quaternion.Inverse(Quaternion.Euler(sc.Pitch, sc.Yaw, 0f)) * cam.rotation),
                    right = new Pose(onGun * (rHand.position - g.position), onGun * rHand.rotation),
                    left = new Pose(onGun * (lHand.position - g.position), onGun * lHand.rotation),
                    gapL = mirror != null ? mirror.HandErrorLeft : proxy != null ? proxy.HandErrorLeft : 0f,
                    gapR = mirror != null ? mirror.HandErrorRight : proxy != null ? proxy.HandErrorRight : 0f,
                    inPicture = InPicture(_drawer.view, g, partList), muzzleWall = -1f, lineOff = -1f, barrelOff = -1f
                };
                row.ads1 = row.ads > 0.98f;
                if (item == main)
                    for (int i = 0; i < gunParts.Length; i++)
                        if (gunParts[i] != null) row.parts[i] = (Quaternion.Inverse(g.rotation) * (gunParts[i].position - g.position)).magnitude;
                if (gun != null)
                {
                    Vector3 muzzle = gun.Muzzle.position, v = _drawer.view.WorldToViewportPoint(muzzle);
                    row.muzzleZ = v.z;
                    row.muzzleSeen = v.z > _drawer.view.nearClipPlane && v.x > 0f && v.x < 1f && v.y > 0f && v.y < 1f;
                    Vector3 eyeAt = sc.AimOrigin;
                    if (Physics.Linecast(eyeAt, muzzle, out var hit, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) row.muzzleWall = Vector3.Distance(hit.point, muzzle);
                    row.barrelOff = Vector3.Angle(gun.Muzzle.forward, sc.AimDirection);
                    if (row.ads1)
                    {
                        DrawnLine(gun, _drawer.view, out _, out Vector3 line, out _);
                        row.lineOff = Vector3.Angle(line, sc.AimDirection);
                    }
                    gun.ReadMotion(out _, out Vector3 turned, out float back);
                    row.kickDeg = Quaternion.Angle(Quaternion.identity, gun.RecoilKickRotation) + turned.magnitude;
                    row.kickCm = gun.RecoilKickPlace.magnitude * 100f + Mathf.Abs(back) * 100f;
                }
                row.sparks = flashed;
                flashed = false;
                row.flashOn = flashLight != null && flashLight.enabled;
                var layers = new StringBuilder();
                var a = sc.Animator;
                for (int l = 0; l < a.layerCount; l++)
                {
                    var s = a.GetCurrentAnimatorStateInfo(l);
                    layers.Append(s.shortNameHash).Append(a.IsInTransition(l) ? "t" : "").Append('|');
                }
                row.layers = layers.ToString();
                row.hipsUp = hipsSeen != null ? hipsSeen.position.y - sc.transform.position.y : 0f;
                var box = headBox != null ? headBox.GetComponent<Collider>() : null;
                row.headBoxUp = box != null ? box.bounds.center.y - sc.transform.position.y : 0f;
                row.hipsAt = hipsSeen != null ? inBody * (hipsSeen.position - sc.transform.position) : Vector3.zero;
                row.headBoxAt = box != null ? inBody * (box.bounds.center - sc.transform.position) : Vector3.zero;
                row.aimAt = inBody * (sc.AimOrigin - sc.transform.position);
                row.feet = sc.transform.position;
                var chain = new StringBuilder();
                for (var b = LR2Bones.Get(sc.Animator, HumanBodyBones.Hips); b != null && b != sc.transform; b = b.parent)
                    chain.Append(FormattableString.Invariant($"{b.name}:{b.localPosition.x:0.000},{b.localPosition.y:0.000},{b.localPosition.z:0.000}|{b.localEulerAngles.x:0},{b.localEulerAngles.y:0},{b.localEulerAngles.z:0};"));
                chain.Append(FormattableString.Invariant($"full_body:{sc.FullBodyWeightEffective:0.00};prone:{sc.ProneWeightEffective:0.00}"));
                row.chain = chain.ToString();
                fired = false;
                rows.Add(row);
            }

            // ---------------- what he is brought back to before every case
            IEnumerator Reset(bool wall, int ammo)
            {
                puppet.now = SoldierInput.Empty;
                puppet.now.absoluteLook = true;
                puppet.now.aimYaw = yaw;
                foreach (var g in UnityEngine.Object.FindObjectsByType<LR2Grenade>()) UnityEngine.Object.Destroy(g.gameObject);
                if (sc.IsEditingAttachments) sc.SetAttachmentEditingForChecks(false);
                for (int i = 0; i < 400 && (sc.IsReloading || sc.IsSwitchingWeapon || sc.IsThrowingGrenade || sc.IsStabbing || sc.Movement.State == SoldierMoveState.Sliding || sc.Movement.State == SoldierMoveState.Rolling || sc.Movement.State == SoldierMoveState.InAir); i++) yield return null;
                for (int k = 0; k < 4 && sc.Movement.Stance != SoldierStance.Standing; k++)
                {
                    if (sc.Movement.Stance == SoldierStance.Prone) puppet.now.prone = true;
                    else puppet.now.crouch = true;
                    yield return Frames(90);
                }
                At((wall ? wallAt - ahead * 1.9f : outside - ahead * 30f) + Vector3.up * 0.03f, yaw);
                if (sc.ActiveFirearm != main) { puppet.now.weaponSlot = slot; yield return Frames(90); }
                sc.RefillAmmo();
                sc.SetGrenadesLeft(2);
                for (int k = 0; k < 3 && main.CanFireAuto && main.FireMode != FireMode.Auto; k++) main.OnChangeFireMode();
                main.SetConfiguredScopeChoice(1);
                yield return Frames(45);
                if (ammo >= 0) main.NetSetAmmo(ammo, main.MagazineSize * 3);
                else main.NetSetAmmo(main.MagazineSize, main.MagazineSize * 3);
            }

            // ---------------- the case itself: inputs, then 1.5 s with nothing pressed after all is done
            TacSheet film = null;
            int[] marks = null;
            string fullName = null;
            string sideNext = null;
            IEnumerator Play(ComboCase c)
            {
                yield return Reset(c.wall, c.ammo);
                rows.Clear();
                film?.Begin();
                fired = flashed = false;
                UnityEngine.Random.InitState(4321);
                string keys = "-";
                bool ready = true;
                _drawer.each = () =>
                {
                    Record(keys);
                    if (probes && film == null && rows.Count > 0)
                    {
                        Quaternion inBody = Quaternion.Inverse(Quaternion.Euler(0f, yaw, 0f));
                        Vector3 foot = sc.transform.position, o = sc.AimOrigin - foot, d = sc.AimDirection;
                        probe.Append(FormattableString.Invariant($"{c.name}\t{rows.Count - 1}\t{(rows[rows.Count - 1].fired ? 1 : 0)}\t{o.x:0.0000}\t{o.y:0.0000}\t{o.z:0.0000}\t{d.x:0.00000}\t{d.y:0.00000}\t{d.z:0.00000}"));
                        foreach (var box in boxes) { Vector3 v = inBody * (box.bounds.center - foot); probe.Append(FormattableString.Invariant($"\t{v.x:0.0000}\t{v.y:0.0000}\t{v.z:0.0000}")); }
                        foreach (var bone in arms) { Vector3 v = bone != null ? inBody * (bone.position - foot) : Vector3.zero; probe.Append(FormattableString.Invariant($"\t{v.x:0.0000}\t{v.y:0.0000}\t{v.z:0.0000}")); }
                        probe.Append('\n');
                    }
                    if (film == null) return;
                    int i = rows.Count - 1;
                    if (i >= _stripFrom) film.Take(i - _stripFrom, (i % 60 + 1) / 60f, rows[i].fired, marks != null && Array.IndexOf(marks, i) >= 0);
                };
                float end = c.End;
                int quiet = 0;
                var started = new bool[c.parts.Count];
                float backAt = -1f;
                Vector3 backTo = default;
                if (film == null && filmed.Count > 0)
                    _drawer.after = () =>
                    {
                        // the same frame from his left side
                        if (_drawer.path == null && sideNext != null)
                        {
                            Transform cam = _drawer.view.transform;
                            Vector3 was = cam.position;
                            Quaternion wasTurn = cam.rotation;
                            Vector3 middle = sc.transform.position + Vector3.up * (sc.IsProning ? 0.45f : 1.25f) + turn * Vector3.forward * 0.3f;
                            Vector3 stand = middle - turn * Vector3.right * 1.7f;
                            cam.SetPositionAndRotation(stand, Quaternion.LookRotation(middle - stand));
                            _drawer.view.Render();
                            var old = RenderTexture.active;
                            RenderTexture.active = _drawer.rt;
                            var tex = new Texture2D(_drawer.rt.width, _drawer.rt.height, TextureFormat.RGB24, false);
                            tex.ReadPixels(new Rect(0, 0, _drawer.rt.width, _drawer.rt.height), 0, 0);
                            RenderTexture.active = old;
                            File.WriteAllBytes(sideNext, tex.EncodeToPNG());
                            UnityEngine.Object.Destroy(tex);
                            cam.SetPositionAndRotation(was, wasTurn);
                            sideNext = null;
                        }
                    };
                for (int f = 0; f < 900; f++)
                {
                    float t = f * Step;
                    var now = SoldierInput.Empty;
                    now.absoluteLook = true;
                    now.aimYaw = yaw;
                    var word = new StringBuilder();
                    for (int p = 0; p < c.parts.Count; p++)
                    {
                        var (at, hold, k) = c.parts[p];
                        if (t + 1e-4f < at || t + 1e-4f >= at + hold) continue;
                        bool first = !started[p];
                        started[p] = true;
                        word.Append(k);
                        foreach (char key in k)
                            switch (key)
                            {
                                case 'W': now.move.y = 1f; break;
                                case 'S': now.move.y = -1f; break;
                                case 'R': now.sprint = true; break;
                                case 'a': now.aim = true; break;
                                case 'f': now.fire = true; break;
                                case 'q': now.lean = -1f; break;
                                case 'e': now.lean = 1f; break;
                                case 'r': now.reload |= first; break;
                                case 'k': now.melee |= first; break;
                                case 'G': now.grenade |= first; break;
                                case 'I': now.inspect |= first; break;
                                case 'B': now.fireMode |= first; break;
                                case 'V': now.cycleScope |= first; break;
                                case 'c': now.crouch |= first; break;
                                case 'L': now.slide |= first; break;
                                case 'P': now.prone |= first; break;
                                case 'J': now.jump |= first; break;
                                case 'o': if (first) now.weaponSlot = slot == 0 ? 1 : 0; break;
                                case 'm': if (first) now.weaponSlot = slot; break;
                                case 'K':       // he dies now and is back 1 s later, where he stood
                                    if (first)
                                    {
                                        var kill = new DamageInfo { amount = 900f, type = DamageType.Bullet, zone = HitZone.UpperTorso, point = sc.AimOrigin - Vector3.up * 0.3f, direction = -ahead, weaponName = "combo" };
                                        sc.Health.SetInvulnerable(0f);
                                        sc.Health.ApplyDamage(ref kill);
                                        backAt = t + 1f;
                                        backTo = sc.transform.position;
                                    }
                                    break;
                                case 'H':
                                    if (first)
                                    {
                                        var hurt = new DamageInfo { amount = 9f, type = DamageType.Bullet, zone = HitZone.UpperTorso, point = sc.AimOrigin - Vector3.up * 0.3f, direction = -ahead + right * 0.3f, weaponName = "combo" };
                                        sc.Health.SetInvulnerable(0f);
                                        sc.Health.ApplyDamage(ref hurt);
                                        sc.Health.SetInvulnerable(60f);
                                    }
                                    break;
                            }
                    }
                    if (backAt >= 0f && t >= backAt)
                    {
                        backAt = -1f;
                        sc.Respawn(backTo, yaw);
                        sc.Health.SetInvulnerable(60f);
                        word.Append("respawn");
                    }
                    puppet.now = now;
                    keys = word.Length > 0 ? word.ToString() : "-";
                    if (film == null && filmed.Any(w => rows.Count >= w.from && rows.Count <= w.to))
                    {
                        string name = c.name.Replace(':', '_');
                        _drawer.path = Path.Combine(_folder, $"own_{name}_{rows.Count:000}.png");
                        sideNext = Path.Combine(_folder, $"side_{name}_{rows.Count:000}.png");
                    }
                    yield return null;
                    if (film != null && fullName != null) _drawer.path = marks != null && marks.Length > 0 && Mathf.Abs(rows.Count - marks[0]) <= 2 ? Path.Combine(_folder, $"{fullName}_{rows.Count:000}.png") : null;
                    if (t <= end || backAt >= 0f) continue;
                    bool busy = sc.IsReloading || sc.IsSwitchingWeapon || sc.IsThrowingGrenade || sc.IsStabbing ||
                                sc.Movement.State == SoldierMoveState.Sliding || sc.Movement.State == SoldierMoveState.InAir || sc.Movement.State == SoldierMoveState.Rolling;
                    quiet = busy ? 0 : quiet + 1;
                    if (quiet >= 90 || t > end + 9f) break;
                }
                yield return null;
                _drawer.each = null;
                _drawer.path = null;
                _drawer.after = null;
                if (probes && film == null) { File.AppendAllText(probeAt, probe.ToString()); probe.Clear(); }
            }

            // ---------------- the calm stand: rest poses and what a round does there
            IEnumerator Calm()
            {
                Array.Clear(_calmShot, 0, _calmShot.Length);
                for (int ads = 0; ads < 2; ads++) { _calmKickDeg[ads] = _calmKickCm[ads] = _calmLine[ads] = _calmBarrel[ads] = 0f; }
                var calm = new List<ComboCase>
                {
                    new ComboCase { name = "calm_hip", parts = { (0.3f, 1.0f, "f"), (2.0f, 0.05f, "f"), (2.5f, 0.05f, "f") } },
                    new ComboCase { name = "calm_ads", parts = { (0f, 3.0f, "a"), (0.7f, 1.0f, "f"), (2.2f, 0.05f, "f"), (2.7f, 0.05f, "f") } },
                };
                foreach (var c in calm)
                {
                    yield return Play(c);
                    int since = 99;
                    for (int i = 2; i < rows.Count; i++)
                    {
                        since = rows[i].fired ? 0 : since + 1;
                        int ads = rows[i].ads1 ? 1 : 0;
                        if (since > After) continue;
                        Jolts(rows, i, out float e, out float gc, out float gd, out float hc, out float hd);
                        float[] v = { e, gc, gd, hc, hd };
                        for (int k = 0; k < 5; k++) _calmShot[ads, since, k] = Mathf.Max(_calmShot[ads, since, k], v[k]);
                        if (rows[i].fired)
                        {
                            float kd = 0f, kc = 0f;
                            for (int j = i; j < Mathf.Min(rows.Count, i + 5); j++) { kd = Mathf.Max(kd, rows[j].kickDeg); kc = Mathf.Max(kc, rows[j].kickCm); }
                            _calmKickDeg[ads] = Mathf.Max(_calmKickDeg[ads], kd);
                            _calmKickCm[ads] = Mathf.Max(_calmKickCm[ads], kc);
                            _calmLine[ads] = Mathf.Max(_calmLine[ads], rows[i].lineOff);
                            _calmBarrel[ads] = Mathf.Max(_calmBarrel[ads], rows[i].barrelOff);
                        }
                    }
                }
                Debug.Log(FormattableString.Invariant($"[LR2] COMBO calm {main.DisplayName}: kick hip {_calmKickDeg[0]:0.00} deg {_calmKickCm[0]:0.00} cm, aimed {_calmKickDeg[1]:0.00} deg {_calmKickCm[1]:0.00} cm; sight off {_calmLine[1]:0.00}; barrel off hip {_calmBarrel[0]:0.0} aimed {_calmBarrel[1]:0.0}; jolt after a round (gun cm/s) hip {Enumerable.Range(0, After).Max(k => _calmShot[0, k, 1]):0} aimed {Enumerable.Range(0, After).Max(k => _calmShot[1, k, 1]):0}"));
                // the rest of standing, crouched and prone
                string[] how = { "", "c", "P" };
                for (int s = 0; s < 3; s++)
                {
                    yield return Reset(false, -1);
                    if (s == 1) puppet.now.crouch = true;
                    if (s == 2) puppet.now.prone = true;
                    yield return Frames(150);
                    rows.Clear();
                    _drawer.each = () => Record("-");
                    yield return Frames(30);
                    _drawer.each = null;
                    var rest = _rest[s];
                    rest.gun = Middle(rows, x => x.gun);
                    rest.left = Middle(rows, x => x.left);
                    rest.right = Middle(rows, x => x.right);
                    rest.layers = rows[rows.Count - 1].layers;
                    rest.parts = rows[rows.Count - 1].parts;
                    rest.set = true;
                }
            }

            yield return Calm();

            var clock = System.Diagnostics.Stopwatch.StartNew();
            Debug.Log(FormattableString.Invariant($"[LR2] COMBO cases start {Time.realtimeSinceStartup:0} s after the game"));
            var scores = new List<(float score, int index)>();
            int done = from;
            for (int index = from; index < cases.Count; index++)
            {
                if (clock.Elapsed.TotalSeconds > budget) break;
                var c = cases[index];
                yield return Play(c);
                if (LR2RunFlags.HasFlag("-lr2ComboSide") && sc.ActiveItem == main)
                {
                    // the gun from its left side, to see its parts; and where the game has them
                    Transform g = main.transform;
                    Vector3 middle = g.position + g.forward * 0.12f, stand = middle - g.right * 0.6f + g.up * 0.05f;
                    _drawer.pose = new Pose(stand, Quaternion.LookRotation(middle - stand, g.up));
                    _drawer.path = Path.Combine(_folder, $"side_{index:000}_{c.name.Replace(':', '_')}.png");
                    yield return null;
                    _drawer.path = null;
                    _drawer.pose = null;
                    Debug.Log($"[LR2] COMBO side {c.name}: " + string.Join(", ", g.GetComponentsInChildren<Transform>(false).Where(t => t.name.Contains("Mag"))
                        .Select(t => FormattableString.Invariant($"{t.name} at {(Quaternion.Inverse(g.rotation) * (t.position - g.position)).ToString("F3")}"))));
                }
                var found = Judge(rows, c, main, tag);
                problems.AddRange(found);
                float score = found.Sum(p => p.score);
                scores.Add((score, index));
                var worst = string.Join("; ", found.OrderByDescending(p => p.score).Take(4).Select(p => FormattableString.Invariant($"{p.what} {p.value:0.#}/{p.limit:0.#} @{p.frame}")));
                File.AppendAllText(casesAt, FormattableString.Invariant($"{index}\t{main.DisplayName}\t{c.name}\t{rows.Count}\t{rows.Count(r => r.fired)}\t{score:0.0}\t{worst}\t{string.Join(" ", c.parts.Select(p => FormattableString.Invariant($"{p.keys}@{p.at:0.00}+{p.hold:0.00}")))}\n"));
                File.AppendAllText(problemsAt, string.Concat(found.Select(p => FormattableString.Invariant($"{p.gun}\t{p.name}\t{p.what}\t{p.frame}\t{p.frame * Step:0.000}\t{p.value:0.00}\t{p.limit:0.00}\t{p.score:0.0}\n"))));
                if (everyFrame || filter != null)
                {
                    if (!File.Exists(rowsAt)) File.WriteAllText(rowsAt, "");
                    var t = new StringBuilder(rows.Count * 400);
                    for (int i = 0; i < rows.Count; i++)
                    {
                        var r = rows[i];
                        t.Append(FormattableString.Invariant($"{main.DisplayName}\t{c.name}\t{i}\t{r.keys}\t{(r.fired ? 1 : 0)}\t{r.ads:0.00}\t{(r.reloading ? 1 : 0)}\t{(r.switching ? 1 : 0)}\t{(r.throwing ? 1 : 0)}\t{(r.stabbing ? 1 : 0)}\t{(r.editing ? 1 : 0)}\t{r.state}\t{r.stance}"));
                        t.Append(FormattableString.Invariant($"\t{r.gun.position.x:0.0000}\t{r.gun.position.y:0.0000}\t{r.gun.position.z:0.0000}\t{r.gun.rotation.x:0.0000}\t{r.gun.rotation.y:0.0000}\t{r.gun.rotation.z:0.0000}\t{r.gun.rotation.w:0.0000}"));
                        t.Append(FormattableString.Invariant($"\t{r.right.position.x:0.0000}\t{r.right.position.y:0.0000}\t{r.right.position.z:0.0000}\t{r.left.position.x:0.0000}\t{r.left.position.y:0.0000}\t{r.left.position.z:0.0000}\t{r.eye.position.x:0.0000}\t{r.eye.position.y:0.0000}\t{r.eye.position.z:0.0000}"));
                        t.Append(FormattableString.Invariant($"\t{r.inPicture:0}\t{r.muzzleZ:0.000}\t{r.lineOff:0.00}\t{r.barrelOff:0.0}\t{r.gapL * 100f:0.0}\t{r.gapR * 100f:0.0}\t{r.kickDeg:0.00}\t{r.kickCm:0.00}\t{(r.sparks ? 1 : 0)}\t{r.magAmmo}\t{r.layers}"));
                        t.Append(FormattableString.Invariant($"\t{r.hipsUp:0.000}\t{r.headBoxUp:0.000}"));
                        t.Append(FormattableString.Invariant($"\t{r.left.rotation.x:0.0000}\t{r.left.rotation.y:0.0000}\t{r.left.rotation.z:0.0000}\t{r.left.rotation.w:0.0000}\t{r.right.rotation.x:0.0000}\t{r.right.rotation.y:0.0000}\t{r.right.rotation.z:0.0000}\t{r.right.rotation.w:0.0000}\t{r.parts.x:0.0000}\t{r.parts.y:0.0000}\t{r.parts.z:0.0000}"));
                        t.Append(FormattableString.Invariant($"\t{r.hipsAt.x:0.000}\t{r.hipsAt.z:0.000}\t{r.headBoxAt.x:0.000}\t{r.headBoxAt.z:0.000}\t{r.aimAt.x:0.000}\t{r.aimAt.y:0.000}\t{r.aimAt.z:0.000}\t{r.feet.x:0.000}\t{r.feet.y:0.000}\t{r.feet.z:0.000}\t{r.chain}\n"));
                    }
                    File.AppendAllText(rowsAt, t.ToString());
                }
                done = index + 1;
            }
            Debug.Log($"[LR2] COMBO {main.DisplayName}: cases {from}..{done - 1} of {cases.Count} played in {(int)clock.Elapsed.TotalSeconds} s; NEXT {(done < cases.Count ? done : -1)}");

            // ---------------- the ranked table
            var ranked = new StringBuilder("gun\tkind\tcases\tworst_value\tlimit\tworst_case\tframe\n");
            foreach (var kind in problems.GroupBy(p => p.what).OrderByDescending(g => g.Sum(p => p.score)))
            {
                var top = kind.OrderByDescending(p => p.score).First();
                ranked.Append(FormattableString.Invariant($"{main.DisplayName}\t{kind.Key}\t{kind.Select(p => p.name).Distinct().Count()}\t{top.value:0.##}\t{top.limit:0.##}\t{top.name}\t{top.frame}\n"));
                Debug.Log(FormattableString.Invariant($"[LR2] COMBO RANK {kind.Key}: {kind.Select(p => p.name).Distinct().Count()} cases, worst {top.value:0.##} (limit {top.limit:0.##}) in {top.name} frame {top.frame}"));
            }
            File.WriteAllText(Path.Combine(_folder, "combo_ranked.tsv"), ranked.ToString());

            // ---------------- strips of the worst: first the worst case of every kind of problem, then the worst cases
            if (strips > 0 && problems.Count > 0)
            {
                var picks = problems.GroupBy(p => p.what).Select(g => g.OrderByDescending(p => p.score).First()).OrderByDescending(p => p.score).Select(p => p.name)
                    .Concat(scores.OrderByDescending(s => s.score).Select(s => cases[s.index].name)).Distinct().Take(strips).ToList();
                var small = _rt;
                _rt = new RenderTexture(960, 540, 32, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "LR2 combo strip" };
                _rt.Create();
                _drawer.rt = _rt;
                Use(_drawer.view);
                foreach (string name in picks)
                {
                    var c = cases.Find(x => x.name == name);
                    var mine = problems.Where(p => p.name == name).OrderByDescending(p => p.score).ToList();
                    marks = mine.Take(3).Select(p => p.frame).ToArray();
                    string file = $"strip_{tag}_{name.Replace(':', '_').Replace('>', '-')}";
                    if (file.Length > 90) file = file.Substring(0, 90);
                    fullName = LR2RunFlags.HasFlag("-lr2ComboFull") ? file : null;
                    // the strip starts a little before the worst frame when the case is long
                    int first = Mathf.Max(0, (marks.Length > 0 ? marks[0] : 0) - 40);
                    film = new TacSheet(_rt, 2);
                    _stripFrom = first;
                    yield return Play(c);
                    film.Save(Path.Combine(_folder, file + ".png"));
                    film.Close();
                    film = null;
                    Debug.Log($"[LR2] COMBO strip {file}.png: from frame {first}, every 2nd; red edge a round, green a problem; {string.Join("; ", mine.Take(4).Select(p => FormattableString.Invariant($"{p.what} {p.value:0.#}/{p.limit:0.#} @{p.frame}")))}");
                }
                _rt.Release();
                _rt = small;
                _drawer.rt = _rt;
                Use(_drawer.view);
            }

            main.Fired -= onFired;
            sc.InputSource = before;
            foreach (var b in stages) UnityEngine.Object.Destroy(b);
            At(home, yaw);
        }

        private int _stripFrom;

        private static Pose Middle(List<ComboRow> r, Func<ComboRow, Pose> of)
        {
            Vector3 p = Vector3.zero;
            var sum = Vector4.zero;
            Quaternion end = of(r[r.Count - 1]).rotation;
            foreach (var row in r)
            {
                p += of(row).position / r.Count;
                Quaternion q = of(row).rotation;
                sum += (Quaternion.Dot(q, end) < 0f ? -1f : 1f) * new Vector4(q.x, q.y, q.z, q.w);
            }
            sum.Normalize();
            return new Pose(p, new Quaternion(sum.x, sum.y, sum.z, sum.w));
        }

        /// <summary>Change of speed from the frame before to this one: eye, gun in the view, hands on the gun (the worse of both); cm/s and deg/s.</summary>
        private static void Jolts(List<ComboRow> r, int i, out float eye, out float gun, out float gunDeg, out float hand, out float handDeg)
        {
            eye = gun = gunDeg = hand = handDeg = 0f;
            if (i < 2) return;
            eye = Change(r[i - 2].eye, r[i - 1].eye, r[i].eye, out _);
            if (r[i].item != r[i - 1].item || r[i - 1].item != r[i - 2].item) return;
            gun = Change(r[i - 2].gun, r[i - 1].gun, r[i].gun, out gunDeg);
            hand = Change(r[i - 2].left, r[i - 1].left, r[i].left, out float ld);
            float rh = Change(r[i - 2].right, r[i - 1].right, r[i].right, out float rd);
            hand = Mathf.Max(hand, rh);
            handDeg = Mathf.Max(ld, rd);
        }

        private static float Change(Pose a, Pose b, Pose c, out float deg)
        {
            deg = (Between(b.rotation, c.rotation) - Between(a.rotation, b.rotation)).magnitude / Step;
            return (c.position - 2f * b.position + a.position).magnitude * 100f / Step;
        }

        private List<ComboProblem> Judge(List<ComboRow> r, ComboCase c, LR2Firearm main, string tag)
        {
            var found = new Dictionary<string, ComboProblem>();
            void Add(string what, int frame, float value, float limit, float score)
            {
                if (found.TryGetValue(what, out var p) && p.score >= score) return;
                found[what] = new ComboProblem { gun = tag, name = c.name, what = what, frame = frame, value = value, limit = limit, score = score };
            }

            int since = 99, n = r.Count;
            int[] jolting = new int[5];
            string[] kinds = { "eye_jolt", "gun_jolt", "gun_turn_jolt", "hand_jolt", "hand_turn_jolt" };
            float[] limits = { LimitEye, LimitGun, LimitGunDeg, LimitHand, LimitHandDeg };
            float[] weights = { 3f, 4f, 3f, 1.5f, 1f };
            int gapRun = 0, hiddenRun = 0;
            for (int i = 0; i < n; i++)
            {
                var row = r[i];
                since = row.fired ? 0 : since + 1;
                int ads = row.ads > 0.5f ? 1 : 0;
                // what the hands are meant to be away for
                bool handsBusy = row.reloading || row.switching || row.throwing || row.stabbing || row.editing || !(row.item is LR2Firearm);
                if (i >= 2)
                {
                    Jolts(r, i, out float e, out float gc, out float gd, out float hc, out float hd);
                    float[] v = { e, gc, gd, hc, hd };
                    for (int k = 0; k < 5; k++)
                    {
                        float limit = limits[k];
                        if (since <= After) limit = Mathf.Max(limit, 1.5f * _calmShot[ads, since, k]);
                        if (v[k] > limit) Add(kinds[k], i, v[k], limit, weights[k] * Mathf.Min(8f, v[k] / limit - 1f));
                    }
                }
                // one frame that moves far more than the frames on both sides of it: a pop
                if (i >= 1 && i + 1 < n && row.item == r[i - 1].item && r[i + 1].item == row.item)
                {
                    void Pop(string what, Func<ComboRow, Pose> of, float cm, float deg, float weight)
                    {
                        float d = Vector3.Distance(of(r[i - 1]).position, of(row).position) * 100f, d0 = i >= 2 ? Vector3.Distance(of(r[i - 2]).position, of(r[i - 1]).position) * 100f : 0f, d1 = Vector3.Distance(of(row).position, of(r[i + 1]).position) * 100f;
                        float q = Quaternion.Angle(of(r[i - 1]).rotation, of(row).rotation), q0 = i >= 2 ? Quaternion.Angle(of(r[i - 2]).rotation, of(r[i - 1]).rotation) : 0f, q1 = Quaternion.Angle(of(row).rotation, of(r[i + 1]).rotation);
                        bool shot = since <= 3;
                        if (d > (shot ? cm * 2f : cm) && d > 2.5f * Mathf.Max(d0, d1)) Add(what + "_pop_cm", i, d, cm, weight * d / cm);
                        if (q > (shot ? deg * 2f : deg) && q > 2.5f * Mathf.Max(q0, q1)) Add(what + "_pop_deg", i, q, deg, weight * q / deg);
                    }
                    Pop("gun", x => x.gun, 2.5f, 4f, 5f);
                    Pop("lefthand", x => x.left, 4f, 12f, 3f);
                    Pop("righthand", x => x.right, 3f, 10f, 3f);
                    Pop("eye", x => x.eye, 4f, 3f, 4f);
                }
                // the drawn hand does not get to where the driver has it
                gapRun = Mathf.Max(row.gapL, row.gapR) > 0.04f && row.stance != SoldierStance.Prone ? gapRun + 1 : 0;
                if (gapRun >= 4) Add(row.gapL > row.gapR ? "lefthand_gap_cm" : "righthand_gap_cm", i, Mathf.Max(row.gapL, row.gapR) * 100f, 4f, 2f + Mathf.Max(row.gapL, row.gapR) * 20f);
                // the gun leaves the picture while it is not put away
                if (row.item == main && !row.switching && !row.stabbing && !row.throwing)
                {
                    hiddenRun = row.inPicture < 8f ? hiddenRun + 1 : 0;
                    if (hiddenRun >= 4) Add("gun_out_of_picture_frames", i, hiddenRun, 3f, 3f + hiddenRun * 0.05f);
                }
                else hiddenRun = 0;

                if (row.fired && row.item == main)
                {
                    var rest = _rest[row.stance == SoldierStance.Prone ? 2 : row.stance == SoldierStance.Crouching ? 1 : 0];
                    float kd = 0f, kc = 0f;
                    for (int j = i; j < Mathf.Min(n, i + 5); j++) { kd = Mathf.Max(kd, r[j].kickDeg); kc = Mathf.Max(kc, r[j].kickCm); }
                    int a1 = row.ads1 ? 1 : 0;
                    if (kd < 0.25f * _calmKickDeg[a1] && kc < 0.25f * _calmKickCm[a1]) Add("shot_without_kick_cm", i, kc, _calmKickCm[a1], 12f);
                    if (!row.sparks) Add("shot_without_flash", i, 0f, 1f, 10f);
                    else if (!row.muzzleSeen) Add("shot_flash_out_of_view_muzzle_z", i, row.muzzleZ, 0.1f, 6f);
                    if (row.muzzleWall > 0.05f) Add("shot_muzzle_behind_wall_cm", i, row.muzzleWall * 100f, 5f, 5f);
                    // the hands must be on the gun when a round leaves it
                    if (rest.set)
                    {
                        float l = Vector3.Distance(row.left.position, rest.left.position) * 100f, rr = Vector3.Distance(row.right.position, rest.right.position) * 100f;
                        if (l > 5f) Add("shot_lefthand_off_cm", i, l, 5f, 6f + l * 0.2f);
                        if (rr > 3f) Add("shot_righthand_off_cm", i, rr, 3f, 7f + rr * 0.3f);
                    }
                    if (row.reloading) Add("shot_while_reloading", i, 1f, 0f, 10f);
                    if (row.editing || row.throwing || row.switching || row.stabbing) Add("shot_while_hands_busy", i, 1f, 0f, 10f);
                    if (row.ads1 && row.lineOff > _calmLine[1] + 0.6f) Add("shot_off_sight_deg", i, row.lineOff, _calmLine[1] + 0.6f, 6f + row.lineOff);
                    if (row.barrelOff > _calmBarrel[a1] + (row.ads1 ? 4f : 12f)) Add("shot_barrel_off_deg", i, row.barrelOff, _calmBarrel[a1] + (row.ads1 ? 4f : 12f), 4f + row.barrelOff * 0.1f);
                }
                if (row.item == main && row.ads1 && since > 20 && !handsBusy && row.lineOff > 1.5f && i > 0 && r[i - 1].ads1) Add("sight_off_at_rest_deg", i, row.lineOff, 1.5f, 2f + row.lineOff * 0.3f);
            }

            // ---------------- the end: all released for 1.5 s and nothing running
            if (n > 20)
            {
                var last = r[n - 1];
                if (last.reloading) Add("never_ends_reload", n - 1, 1f, 0f, 30f);
                if (last.switching) Add("never_ends_swap", n - 1, 1f, 0f, 30f);
                if (last.throwing) Add("never_ends_grenade", n - 1, 1f, 0f, 30f);
                if (last.stabbing) Add("never_ends_knife", n - 1, 1f, 0f, 30f);
                if (last.state == SoldierMoveState.Sliding || last.state == SoldierMoveState.InAir || last.state == SoldierMoveState.Rolling) Add("never_ends_move", n - 1, 1f, 0f, 30f);
                if (last.item != main && !last.switching && !c.name.Contains("swap")) Add("end_wrong_item", n - 1, 1f, 0f, 20f);
                var rest = _rest[last.stance == SoldierStance.Prone ? 2 : last.stance == SoldierStance.Crouching ? 1 : 0];
                if (last.item == main && !last.editing && !last.reloading && rest.set)
                {
                    var tail = r.GetRange(n - 20, 20);
                    Pose gun = Middle(tail, x => x.gun), left = Middle(tail, x => x.left), rightHand = Middle(tail, x => x.right);
                    float gc = Vector3.Distance(gun.position, rest.gun.position) * 100f, gd = Quaternion.Angle(gun.rotation, rest.gun.rotation);
                    float lc = Vector3.Distance(left.position, rest.left.position) * 100f, rc = Vector3.Distance(rightHand.position, rest.right.position) * 100f;
                    // at the wall the gun is carried elsewhere on purpose
                    if (!c.wall)
                    {
                        if (gc > 2.5f) Add("stuck_gun_cm", n - 1, gc, 2.5f, 8f + gc);
                        if (gd > 4f) Add("stuck_gun_deg", n - 1, gd, 4f, 8f + gd * 0.5f);
                    }
                    if (lc > 3f) Add("stuck_lefthand_cm", n - 1, lc, 3f, 8f + lc);
                    if (rc > 2f) Add("stuck_righthand_cm", n - 1, rc, 2f, 8f + rc);
                    string[] partNames = { "stuck_magazine_cm", "stuck_bolt_cm", "stuck_handle_cm" };
                    for (int k = 0; k < 3; k++)
                    {
                        float off = Mathf.Abs(last.parts[k] - rest.parts[k]) * 100f;
                        if (off > 0.6f) Add(partNames[k], n - 1, off, 0.6f, 8f + off);
                    }
                    if (last.ads > 0.05f) Add("stuck_ads", n - 1, last.ads, 0.05f, 20f);
                    if (!last.can && !c.wall) Add("stuck_cannot_fire", n - 1, 1f, 0f, 25f);
                    if (last.layers != rest.layers) Add("stuck_animator_state", n - 1, 1f, 0f, 3f);
                }
            }
            return found.Values.ToList();
        }
    }
}
