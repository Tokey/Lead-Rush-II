using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using LR2.Characters;
using LR2.Core;
using LR2.Weapons;
using Unity.Collections;
using UnityEngine;

namespace LR2.World
{
    internal sealed partial class LR2PairShots
    {
        /// <summary>
        /// 12-22, <c>-lr2PairParts tac</c>: tactical reloads of the AK-74N, MK18, FAL and MK23 through the player's own eyes: standing, walking,
        /// out of a sprint (the key stays down, so the sprint goes on in the frame of the last round), with the aim held, and one broken off by a
        /// sprint while the magazine is out. For each one a sheet of pictures (<c>tac_&lt;gun&gt;_&lt;case&gt;.png</c>, every fourth frame, <c>-lr2TacEvery n</c>;
        /// green edge: the first picture with the magazine home, red edge: the first one in which the gun can fire, white bar: the clock of the reload),
        /// one row a frame in <c>tac.tsv</c>, and one row of numbers in <c>tac_summary.tsv</c> and in the log. <c>-lr2TacGuns 1</c> takes one gun
        /// (0 MK18, 1 AK-12, 2 AK-74N, 3 FAL, 4 SVD, 5 MK23). Run it with <c>-lr2BodyAnim -lr2BodyMotion</c> and again with
        /// <c>-lr2NoReloadReturn</c> added: the time to the ammo must be the same, the steps of the hand must not.
        /// </summary>
        private IEnumerator TacFilm(Vector3 outside, float yaw)
        {
            var sc = _player;
            var before = sc.InputSource;
            var puppet = new Puppet();
            var stage = GameObject.CreatePrimitive(PrimitiveType.Cube);
            stage.name = "[LR2 reload stage]";
            stage.layer = LayerMask.NameToLayer("Default");
            stage.transform.localScale = new Vector3(80f, 1f, 80f);
            Vector3 home = outside;
            outside += Vector3.up * 60f;
            stage.transform.position = outside - Vector3.up * 0.5f;
            Physics.SyncTransforms();
            outside += Vector3.up * 0.05f;
            int every = Mathf.Max(1, (int)LR2RunFlags.Number("-lr2TacEvery", 4f));
            int only = LR2RunFlags.HasFlag("-lr2TacGuns") ? (int)LR2RunFlags.Number("-lr2TacGuns", 2f) : -1;
            var film = new TacSheet(_rt, every);
            var rows = new StringBuilder("gun\tcase\tframe\tt\tprogress\treloading\tsprinting\tads\tammo\tgx\tgy\tgz\tgqx\tgqy\tgqz\tgqw\thx\thy\thz\thqx\thqy\thqz\thqw\tsx\tsy\trx\try\trz\tmag_cm\tmag_deg\tcx\tcy\tcz\tcam_pitch\tcam_yaw\tcam_roll\n");
            var sums = new StringBuilder("gun\tcase\tammo_s\tmag_home_s\thand_step_cm\thand_step_deg\thand_pop_cm\thand_on_grip_s\tgun_max_deg_s\tgun_jolt_deg_s\tgun_jolt_at_s\tgun_too_far_deg\tgun_still_s\tview_off_at_ammo_deg\thand_start_cm_s\thand_start_jolt_cm_s\n");
            string table = Path.Combine(_folder, "tac.tsv"), summary = Path.Combine(_folder, "tac_summary.tsv");
            File.Delete(table);
            File.Delete(summary);
            At(outside, yaw);
            sc.InputSource = puppet;
            puppet.now.absoluteLook = true;
            puppet.now.aimYaw = yaw;
            yield return Frames(60);

            int k = 0;
            var line = new List<TacRow>(400);
            foreach (int choice in new[] { 2, 0, 3, 5, 1, 4 })
            {
                if (only >= 0 ? choice != only : choice == 1 || choice == 4) continue;     // AK-12 and SVD use the clip of the AK-74N
                if (choice < 5) sc.CheckGiveGun(choice);
                else puppet.now.weaponSlot = 1;
                yield return Frames(100);
                var gun = sc.ActiveFirearm;
                if (gun == null) { Debug.Log("[LR2] PAIR SHOTS tac: no gun"); continue; }
                var drawn = sc.GetComponentInChildren<GenericBoneMirror>(true);         // the hands as they are seen, the same ones the match log keeps
                Transform hand = drawn != null ? drawn.VisualLeftHand : null, other = drawn != null ? drawn.VisualRightHand : null, mag = null;
                if (hand == null || other == null) { hand = LR2Bones.Get(sc.Animator, HumanBodyBones.LeftHand); other = LR2Bones.Get(sc.Animator, HumanBodyBones.RightHand); }
                foreach (var t in gun.GetComponentsInChildren<Transform>()) if (t.name == "Mag") { mag = t; break; }
                if (hand == null || other == null) { Debug.Log("[LR2] PAIR SHOTS tac: no hands"); continue; }

                foreach (string how in new[] { "stand", "walk", "sprint", "aim", "cut" })
                {
                    puppet.now.move = default;
                    puppet.now.sprint = puppet.now.aim = puppet.now.fire = false;
                    At(outside - Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * 25f, yaw);
                    puppet.now.absoluteLook = true;
                    puppet.now.aimYaw = yaw; puppet.now.aimPitch = 0f;
                    sc.RefillAmmo();
                    yield return Frames(20);
                    UnityEngine.Random.InitState(77);
                    puppet.now.fire = true;                         // a few rounds, so that the reload is a tactical one
                    yield return Frames(16);
                    puppet.now.fire = false;
                    yield return Frames(45);
                    bool runs = how == "sprint", walks = how == "walk";
                    puppet.now.move = runs || walks ? new Vector2(0f, 1f) : default;
                    puppet.now.sprint = runs;
                    puppet.now.aim = how == "aim";
                    yield return Frames(runs || walks || how == "aim" ? 60 : 5);

                    Vector3 magAt = default; Quaternion magTurn = Quaternion.identity;
                    if (mag != null) { magAt = gun.transform.InverseTransformPoint(mag.position); magTurn = Quaternion.Inverse(gun.transform.rotation) * mag.rotation; }
                    line.Clear();
                    film.Begin();
                    int f = 0;
                    float pressed = Time.time;
                    bool brokenOff = false;
                    _drawer.each = () =>
                    {
                        var cam = _drawer.view.transform;
                        Transform g = gun.transform;
                        Quaternion inv = Quaternion.Inverse(cam.rotation), own = Quaternion.Inverse(g.rotation);
                        var row = new TacRow
                        {
                            t = Time.time - pressed, progress = gun.ReloadDisplayProgress, reloading = gun.IsReloading,
                            gun = new Pose(inv * (g.position - cam.position), inv * g.rotation),
                            hand = new Pose(own * (hand.position - g.position), own * hand.rotation),
                            view = Quaternion.Inverse(Quaternion.Euler(sc.Pitch, sc.Yaw, 0f)) * cam.rotation
                        };
                        if (mag != null)
                        {
                            row.magCm = (g.InverseTransformPoint(mag.position) - magAt).magnitude * 100f * g.lossyScale.x;
                            row.magDeg = Quaternion.Angle(own * mag.rotation, magTurn);
                        }
                        line.Add(row);
                        Vector3 on = _drawer.view.WorldToViewportPoint(hand.position), r = own * (other.position - g.position), c = cam.position - sc.transform.position, turned = row.view.eulerAngles;
                        rows.Append(FormattableString.Invariant($"{gun.DisplayName}\t{how}\t{f}\t{row.t:0.0000}\t{row.progress:0.0000}\t{(row.reloading ? 1 : 0)}\t{(sc.IsSprinting ? 1 : 0)}\t{gun.AdsEased:0.0000}\t{gun.AmmoInMagazine}\t{row.gun.position.x:0.00000}\t{row.gun.position.y:0.00000}\t{row.gun.position.z:0.00000}\t{row.gun.rotation.x:0.000000}\t{row.gun.rotation.y:0.000000}\t{row.gun.rotation.z:0.000000}\t{row.gun.rotation.w:0.000000}\t{row.hand.position.x:0.00000}\t{row.hand.position.y:0.00000}\t{row.hand.position.z:0.00000}\t{row.hand.rotation.x:0.000000}\t{row.hand.rotation.y:0.000000}\t{row.hand.rotation.z:0.000000}\t{row.hand.rotation.w:0.000000}\t{(on.z > 0f ? on.x : -1f):0.000}\t{(on.z > 0f ? on.y : -1f):0.000}\t{r.x:0.00000}\t{r.y:0.00000}\t{r.z:0.00000}\t{row.magCm:0.00}\t{row.magDeg:0.0}\t{c.x:0.00000}\t{c.y:0.00000}\t{c.z:0.00000}\t{Mathf.DeltaAngle(0f, turned.x):0.000}\t{Mathf.DeltaAngle(0f, turned.y):0.000}\t{Mathf.DeltaAngle(0f, turned.z):0.000}\n"));
                        film.Take(f, row.progress, line.Count > 1 && line[line.Count - 2].reloading && !row.reloading,
                            line.Count > 1 && line[line.Count - 2].MagOff && !row.MagOff);
                        f++;
                    };
                    int frames = 0, rest = 0;
                    while (frames < 260 && rest < 45)
                    {
                        UnityEngine.Random.InitState(1234 + k++);
                        if (frames == 2) puppet.now.reload = true;
                        if (how == "cut" && !brokenOff && gun.IsReloading && gun.ReloadDisplayProgress > 0.5f)
                        {
                            brokenOff = true;                       // the magazine is out: the sprint key is pressed
                            puppet.now.move = new Vector2(0f, 1f);
                            puppet.now.sprint = true;
                        }
                        yield return null;
                        frames++;
                        if (frames > 6 && !gun.IsReloading) rest++;
                    }
                    _drawer.each = null;
                    string file = $"tac_{gun.DisplayName.Replace(" ", "")}_{how}.png";
                    film.Save(Path.Combine(_folder, file));
                    string s = TacNumbers(line);
                    sums.Append(gun.DisplayName).Append('\t').Append(how).Append('\t').Append(s).Append('\n');
                    File.AppendAllText(table, rows.ToString());         // after every case: the time limit of a batch run may end it
                    File.AppendAllText(summary, sums.ToString());
                    rows.Clear();
                    sums.Clear();
                    Debug.Log($"[LR2] PAIR SHOTS tac {gun.DisplayName} {how}: {s.Replace('\t', ' ')} -> {file}");
                }
            }
            film.Close();
            sc.InputSource = before;
            Debug.Log($"[LR2] PAIR SHOTS tac: return of the hands {(LR2Anim.ReloadReturn ? "on" : "off")}; columns: seconds to the ammo (until the end or the break), magazine home, largest step of the left hand on the gun after that in one frame (cm, deg) " +
                      "and how much longer it was than its neighbours, hand on the grip, fastest turn of the gun, largest change of its turn in one frame and when, how far it swung past its rest, still, how far the view is off its rest at the ammo, fastest way of the left hand on the gun in the first 0.2 s and its largest change in one frame");
            UnityEngine.Object.Destroy(stage);
            At(home, yaw);
        }

        private struct TacRow
        {
            public float t, progress, magCm, magDeg;
            public bool reloading;
            public Pose gun, hand;
            public Quaternion view;
            public bool MagOff => magCm > 0.3f || magDeg > 3f;
        }

        /// <summary>What a person would call a jump, in numbers: taken from the frame before the magazine is home (or the reload broken off) on.</summary>
        private static string TacNumbers(List<TacRow> r)
        {
            int n = r.Count, start = 0, end = 0, magHome = 0;
            for (int i = 1; i < n; i++)
            {
                if (start == 0 && r[i].reloading) start = i;
                if (r[i - 1].reloading && !r[i].reloading) end = i;
                if (r[i - 1].MagOff && !r[i].MagOff) magHome = i;
            }
            if (n < 8 || end == 0) return "no reload";
            int from = Mathf.Max(3, Mathf.Min(magHome > 0 ? magHome : end, end) - 1);
            float step = 0f, stepDeg = 0f, pop = 0f, fast = 0f, jolt = 0f, joltAt = 0f, tooFar = 0f;
            float Way(int i) => i > 0 && i < n ? (r[i].hand.position - r[i - 1].hand.position).magnitude * 100f : 0f;
            Vector3 Turn(int i)
            {
                float dt = Mathf.Max(1e-4f, r[i].t - r[i - 1].t);
                (r[i].gun.rotation * Quaternion.Inverse(r[i - 1].gun.rotation)).ToAngleAxis(out float a, out Vector3 axis);
                if (a > 180f) a -= 360f;
                return float.IsNaN(axis.x) || float.IsInfinity(axis.x) ? Vector3.zero : axis * (a / dt);
            }
            for (int i = from; i < n - 1; i++)
            {
                float w = Way(i);
                step = Mathf.Max(step, w);
                stepDeg = Mathf.Max(stepDeg, Quaternion.Angle(r[i].hand.rotation, r[i - 1].hand.rotation));
                pop = Mathf.Max(pop, w - Mathf.Max(Way(i - 1), Way(i + 1)));
                Vector3 turn = Turn(i);
                fast = Mathf.Max(fast, turn.magnitude);
                float change = (turn - Turn(i - 1)).magnitude;
                if (change > jolt) { jolt = change; joltAt = r[i].t; }
            }
            Pose handRest = r[n - 1].hand, gunRest = r[n - 1].gun;
            int grip = n - 1, still = n - 1;
            while (grip > from && (r[grip - 1].hand.position - handRest.position).magnitude < 0.01f) grip--;
            while (still > from && Quaternion.Angle(r[still - 1].gun.rotation, gunRest.rotation) < 1f && (r[still - 1].gun.position - gunRest.position).magnitude < 0.005f) still--;
            // past its rest: the turn from the rest pose measured along the direction it came from
            Vector3 Off(int i)
            {
                (Quaternion.Inverse(gunRest.rotation) * r[i].gun.rotation).ToAngleAxis(out float a, out Vector3 axis);
                if (a > 180f) a -= 360f;
                return float.IsNaN(axis.x) || float.IsInfinity(axis.x) ? Vector3.zero : axis * a;
            }
            float zero = r[start].t;            // the frame of the key
            float leaves = 0f, leavesJolt = 0f;
            Vector3 before = Vector3.zero;
            for (int i = start + 1; i < n && r[i].t - zero < 0.2f; i++)
            {
                Vector3 v = (r[i].hand.position - r[i - 1].hand.position) * (100f / Mathf.Max(1e-4f, r[i].t - r[i - 1].t));
                leaves = Mathf.Max(leaves, v.magnitude);
                leavesJolt = Mathf.Max(leavesJolt, (v - before).magnitude);
                before = v;
            }
            Vector3 came = Off(from).normalized;
            for (int i = from; i < n; i++) tooFar = Mathf.Max(tooFar, -Vector3.Dot(Off(i), came));
            return FormattableString.Invariant($"{r[end].t - zero:0.000}\t{(magHome > 0 ? r[magHome].t - zero : -1f):0.000}\t{step:0.0}\t{stepDeg:0}\t{pop:0.0}\t{r[grip].t - zero:0.000}\t{fast:0}\t{jolt:0}\t{joltAt - zero:0.000}\t{tooFar:0.0}\t{r[still].t - zero:0.000}\t{Quaternion.Angle(r[end].view, r[n - 1].view):0.00}\t{leaves:0}\t{leavesJolt:0}");
        }

        /// <summary>Small pictures of a run, side by side in one file (six in a row).</summary>
        private sealed class TacSheet
        {
            private const int Columns = 6, Rows = 8, Shrink = 4, Edge = 5;
            private readonly RenderTexture _from;
            private readonly int _every, _w, _h;
            private readonly Texture2D _shot, _sheet;
            private int _count;
            private bool _ammo, _home;

            public TacSheet(RenderTexture from, int every)
            {
                _from = from;
                _every = every;
                _w = from.width / Shrink; _h = from.height / Shrink;
                _shot = new Texture2D(from.width, from.height, TextureFormat.RGBA32, false);
                _sheet = new Texture2D(_w * Columns, _h * Rows, TextureFormat.RGBA32, false);
            }

            public void Begin()
            {
                _count = 0;
                _ammo = _home = false;
                NativeArray<Color32> all = _sheet.GetRawTextureData<Color32>();
                for (int i = 0; i < all.Length; i++) all[i] = new Color32(24, 24, 24, 255);
            }

            /// <summary>Called for every frame; keeps every n-th.</summary>
            public void Take(int frame, float progress, bool ammo, bool home)
            {
                _ammo |= ammo;
                _home |= home;
                if (frame % _every != 0 || _count >= Columns * Rows) return;
                var old = RenderTexture.active;
                RenderTexture.active = _from;
                _shot.ReadPixels(new Rect(0, 0, _from.width, _from.height), 0, 0, false);
                RenderTexture.active = old;
                NativeArray<Color32> big = _shot.GetRawTextureData<Color32>(), all = _sheet.GetRawTextureData<Color32>();
                int x0 = _count % Columns * _w, y0 = (Rows - 1 - _count / Columns) * _h, wide = _sheet.width, bar = Mathf.RoundToInt(progress * _w);
                for (int y = 0; y < _h; y++)
                for (int x = 0; x < _w; x++)
                {
                    int r = 0, g = 0, b = 0;
                    for (int j = 0; j < Shrink; j++)
                    for (int i = 0; i < Shrink; i++)
                    {
                        Color32 c = big[(y * Shrink + j) * _from.width + x * Shrink + i];
                        r += c.r; g += c.g; b += c.b;
                    }
                    const int n = Shrink * Shrink;
                    var p = new Color32((byte)(r / n), (byte)(g / n), (byte)(b / n), 255);
                    if (y < 4 && x < bar) p = new Color32(255, 255, 255, 255);
                    else if ((_ammo || _home) && (x < Edge || y < Edge || x >= _w - Edge || y >= _h - Edge)) p = _ammo ? new Color32(230, 40, 40, 255) : new Color32(40, 210, 70, 255);
                    else if (x == 0 || y == _h - 1) p = new Color32(24, 24, 24, 255);
                    all[(y0 + y) * wide + x0 + x] = p;
                }
                _ammo = _home = false;
                _count++;
            }

            public void Save(string path) => File.WriteAllBytes(path, _sheet.EncodeToPNG());

            public void Close()
            {
                UnityEngine.Object.Destroy(_shot);
                UnityEngine.Object.Destroy(_sheet);
            }
        }
    }
}
