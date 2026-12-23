using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using KINEMATION.ProceduralRecoilAnimationSystem.Runtime;
using LR2.Characters;
using LR2.Core;
using LR2.FX;
using LR2.Game;
using LR2.Weapons;
using LR2.World;
using UnityEditor;
using UnityEngine;

namespace LR2.EditorTools
{
    /// <summary>
    /// Gun handling check (-lr2AimGripMode handling), written for the user reports of 12-15: the hold at the hip (B250), moving
    /// gun parts while firing (B249), magazine and hand in a reload and the reload sounds (B248), the swing of the charm (B242)
    /// and the steam leaks (B248). For every gun it writes the numbers of a run in real time, and then films the same thing with
    /// a fixed frame step, so the pictures show the true moments although saving a picture takes longer than a frame.
    /// -lr2PivotGuns Mk18,AK12 limits the guns; -lr2NoFilm leaves the pictures out.
    /// </summary>
    public static partial class LR2AimGripAudit
    {
        private sealed partial class Runner
        {
            private bool _handling, _film;
            private string[] _handlingParts;   // -lr2HandlingParts guns,recoil,slide,steam (default: all)

            private bool Part(string name) => _handlingParts == null || Array.IndexOf(_handlingParts, name) >= 0;

            private int _handlingFailures;
            private readonly StringBuilder _handlingTrace = new StringBuilder("gun,reload,t_s,arms_s,gun_s,mag_mm,bolt_mm,hand_x,hand_y,hand_z,onmag_x,onmag_y,onmag_z\n");

            // second camera beside the gun, placed after the gun's pose is final
            private Camera _sideCam;
            private RenderTexture _sideRt;
            private Action<Transform> _placeSideCam;

            private struct ReloadSample
            {
                public float t, arms, gun;
                public Vector3 mag, bolt;      // moved from the rest place, metres, in the gun's axes
                public Vector3 hand;           // hand in the gun's axes
                public Vector3 onMag;          // hand in the magazine's axes: constant while the hand holds the magazine
            }

            private bool _reloadSampling;
            private LR2Firearm _reloadGun;
            private Transform _reloadMag, _reloadBolt, _reloadHand;
            private Vector3 _magRest, _boltRest;
            private float _reloadT0;
            private readonly List<ReloadSample> _reloadSamples = new List<ReloadSample>();

            private IEnumerator HandlingCheck(List<LR2Item> items, MethodInfo equip, Transform weaponBone)
            {
                var args = Environment.GetCommandLineArgs();
                for (int i = 0; i < args.Length - 1; i++)
                {
                    if (args[i] == "-lr2PivotGuns") _pivotGuns = args[i + 1].Split(',');
                    if (args[i] == "-lr2HandlingParts") _handlingParts = args[i + 1].Split(',');
                }
                _film = Array.IndexOf(args, "-lr2NoFilm") < 0;
                _handling = true;
                StartCoroutine(KeepDronesOff());
                _yaw = MostOpenYaw();
                Line($"--- gun handling (B242, B248, B249, B250): weapon effects {(LR2WeaponFxSettings.Enabled ? "on" : "off")}, automated run {(LR2RunFlags.IsAutomatedRun ? "yes" : "no")} ---");
                foreach (string path in Prefabs)
                {
                    if (!Part("guns") && !Part("recoil") && !Part("heat") && !Part("black")) break;
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    if (prefab == null) { Line($"missing {path}"); continue; }
                    string gunName = Path.GetFileNameWithoutExtension(path).Replace("LR2_", "");
                    if (_pivotGuns != null && Array.IndexOf(_pivotGuns, gunName) < 0) continue;
                    var go = Instantiate(prefab, weaponBone, false);
                    go.transform.localPosition = Vector3.zero;
                    go.transform.localRotation = Quaternion.identity;
                    go.SetActive(false);
                    var gun = go.GetComponent<LR2Firearm>();
                    if (gun == null) { Destroy(go); continue; }
                    items.Insert(0, gun);
                    _cmd = Cmd();
                    equip.Invoke(_player, new object[] { 0 });
                    yield return Wait(1.6f);
                    if (Part("guns")) yield return HandlingTrials(gun, gunName);
                    if (Part("recoil")) yield return RecoilTrials(gun, gunName);
                    if (Part("heat")) yield return HeatFilm(gun, gunName);
                    if (Part("black")) yield return BlackFrameHunt(gun, gunName);
                    Time.captureFramerate = 0;
                    _cmd = Cmd();
                    items.RemoveAt(0);
                    Destroy(go);
                    equip.Invoke(_player, new object[] { 0 });
                    yield return Wait(0.3f);
                }
                File.WriteAllText(Path.Combine(_outDir, "recoil_trace.csv"), _recoilTrace.ToString());
                if (Part("slide")) yield return SlideTrace();
                if (Part("steam")) yield return SteamFilm();
                Time.captureFramerate = 0;
                _handling = false;
                File.WriteAllText(Path.Combine(_outDir, "handling_trace.csv"), _handlingTrace.ToString());
                Line(_handlingFailures == 0 ? "gun handling: all limits kept" : $"gun handling: {_handlingFailures} value(s) over the limit");
            }

            private IEnumerator HandlingTrials(LR2Firearm gun, string gunName)
            {
                var parts = gun.GunParts;
                Line($"=== {gunName}: moving parts {(parts != null ? $"bolt '{parts.BoltName}'" : "none")}, {gun.Rpm:0} rounds a minute, fire mode {gun.FireMode} ===");
                var cam = _player.ViewCamera.transform;

                // ---------------- the hold
                HipPose(out Vector3 hipPos, out Quaternion _);
                Vector3 muzzle = cam.InverseTransformPoint(gun.BareMuzzlePosition) * 100f;
                Vector3 vp = _player.ViewCamera.WorldToViewportPoint(gun.BareMuzzlePosition);
                Line($"  hold at the hip: gun root {(hipPos * 100f).ToString("0.0")} cm in the view, muzzle {muzzle.ToString("0.0")} cm, muzzle on the screen at {vp.x * 100f:0} % from the left, {vp.y * 100f:0} % from the bottom");
                yield return Grab($"hold_{gunName}", null, 1, true);

                // ---------------- the iron sight
                if (gun.HasUnifiedScopes)
                {
                    gun.ApplyScopeChoice(0);
                    _cmd = Cmd(aim: true);
                    yield return Wait(1.3f);
                    yield return Grab($"iron_{gunName}", null, 1, true);
                    _cmd = Cmd();
                    yield return Wait(0.5f);
                    yield return Grab($"hold_{gunName}_iron", null, 1, true);
                    gun.ApplyScopeChoice(2);
                    yield return Wait(0.3f);
                }

                // ---------------- moving parts while firing
                if (parts != null)
                {
                    gun.RefillAmmo();
                    parts.ResetMeasure();
                    int shots0 = gun.ShotCounter;
                    bool semi = gun.Definition != null && !gun.Definition.allowAuto;
                    var seen = new StringBuilder();
                    float until = Time.time + 1.2f;
                    int frames = 0, moving = 0;
                    while (Time.time < until)
                    {
                        _cmd = Cmd(fire: !semi || Mathf.Repeat(Time.time, 0.24f) < 0.1f);
                        yield return AtFrameEnd(() =>
                        {
                            frames++;
                            if (parts.BoltTravel > 0.004f) moving++;
                            if (frames <= 40) seen.Append(' ').Append((parts.BoltTravel * 1000f).ToString("0", CultureInfo.InvariantCulture));
                        });
                    }
                    _cmd = Cmd();
                    int shots = gun.ShotCounter - shots0;
                    bool ok = parts.BoltCycles == shots && parts.MaxBoltTravel > 0.03f;
                    if (!ok) _handlingFailures++;
                    Line($"  firing: {shots} rounds, bolt opened {parts.BoltCycles} times, up to {parts.MaxBoltTravel * 1000f:0} mm, off its place in {moving} of {frames} frames{(ok ? "" : "  <<< BOLT")}");
                    Line($"    bolt travel per frame, mm:{seen}");
                    yield return Wait(0.5f);
                    if (_film)
                    {
                        gun.RefillAmmo();
                        float side = parts.BoltName == "ChargingHandle" ? -1f : 1f;   // the FAL's handle is on the left
                        OpenSideCam(g => SideView(gun, g, side, 0.42f, 44f));
                        yield return Wait(0.4f);
                        Time.captureFramerate = 120;
                        _cmd = Cmd(fire: true);
                        int s0 = gun.ShotCounter, waited = 0;
                        while (gun.ShotCounter == s0 && waited++ < 60) yield return null;
                        for (int i = 0; i < 20; i++) yield return Grab($"bolt_{gunName}_{i:00}", _sideRt, 2);
                        _cmd = Cmd();
                        for (int i = 0; i < 40; i++) yield return null;
                        // the same as the player sees it
                        _cmd = Cmd(fire: true);
                        s0 = gun.ShotCounter;
                        waited = 0;
                        while (gun.ShotCounter == s0 && waited++ < 60) yield return null;
                        for (int i = 0; i < 12; i++) yield return Grab($"boltview_{gunName}_{i:00}", null, 2);
                        _cmd = Cmd();
                        Time.captureFramerate = 0;
                        yield return Wait(0.4f);
                    }

                    // the last round: Mk18 and Mk23 stay open
                    SetAmmo(gun, 1);
                    yield return null;
                    _cmd = Cmd(fire: true);
                    float giveUp = Time.time + 1f;
                    while (gun.AmmoInMagazine > 0 && Time.time < giveUp) yield return null;
                    _cmd = Cmd();
                    yield return Wait(0.12f);
                    float openMin = 1f, openUntil = Time.time + 0.12f;
                    while (Time.time < openUntil) yield return AtFrameEnd(() => openMin = Mathf.Min(openMin, parts.BoltTravel));
                    Line($"  after the last round: {gun.AmmoInMagazine} left, bolt {openMin * 1000f:0} mm open{(gun.IsReloading ? " (reload running)" : "")}");
                    if (_film) yield return Grab($"empty_{gunName}", _sideRt, 1);
                    CloseSideCam();
                }

                // ---------------- fire mode
                if (gun.CanFireAuto)
                {
                    gun.RefillAmmo();
                    if (_film) OpenSideCam(g => SideView(gun, g, 1f, 0.36f, 44f));
                    yield return Wait(0.3f);
                    string before = gun.FireMode.ToString();
                    if (_film) Time.captureFramerate = 60;
                    yield return Press(c => { c.fireMode = true; return c; });
                    for (int i = 0; i < 40; i++)
                    {
                        if (_film && i % 4 == 0) yield return Grab($"selector_{gunName}_{i:00}", _sideRt, 2);
                        else if (_film && i % 4 == 2) yield return Grab($"selectorview_{gunName}_{i:00}", null, 2);
                        else yield return null;
                    }
                    Line($"  fire mode key: {before} to {gun.FireMode}");
                    for (int i = 0; i < 3 && gun.FireMode != FireMode.Auto; i++)
                    {
                        yield return Press(c => { c.fireMode = true; return c; });
                        yield return Wait(0.4f);
                    }
                    Time.captureFramerate = 0;
                    CloseSideCam();
                }

                // ---------------- reloads
                foreach (bool empty in new[] { true, false })
                {
                    yield return ReloadTrial(gun, gunName, empty);
                    if (_film) yield return ReloadFilm(gun, gunName, empty);
                }

                // ---------------- the charm
                var ornament = gun.GunFx != null ? gun.GunFx.Ornament : null;
                if (ornament == null) Line("  charm: none on this gun");
                else
                {
                    gun.RefillAmmo();
                    var sb = new StringBuilder("  charm, largest swing from hanging straight down, deg:");
                    _cmd = Cmd();
                    yield return Wait(1.2f);
                    yield return CharmPhase(ornament, sb, "standing", 1.0f, Cmd());
                    yield return CharmPhase(ornament, sb, "start walking", 0.6f, Cmd(Vector2.up));
                    yield return CharmPhase(ornament, sb, "walking", 1.0f, Cmd(Vector2.up));
                    yield return CharmPhase(ornament, sb, "walking back", 1.6f, Cmd(Vector2.down));
                    yield return CharmPhase(ornament, sb, "stop", 0.8f, Cmd());
                    float yaw0 = _yaw, t0 = Time.time;
                    ornament.ResetMeasure();
                    while (Time.time - t0 < 0.9f)
                    {
                        _yaw = yaw0 + 120f * Mathf.Clamp01((Time.time - t0) / 0.35f);
                        _cmd = Cmd();
                        yield return null;
                    }
                    sb.Append($" 120 deg turn in 0.35 s {ornament.MaxSwingDegrees:0.0};");
                    _yaw = yaw0;
                    _cmd = Cmd();
                    yield return Wait(0.8f);
                    bool semi = gun.Definition != null && !gun.Definition.allowAuto;
                    if (!semi) yield return CharmPhase(ornament, sb, "held fire", 1.2f, Cmd(fire: true));
                    yield return CharmPhase(ornament, sb, "aim in", 0.6f, Cmd(aim: true));
                    yield return CharmPhase(ornament, sb, "aim out", 0.6f, Cmd());
                    Line(sb.ToString());
                }
            }

            private IEnumerator CharmPhase(LR2GunOrnament ornament, StringBuilder sb, string name, float seconds, SoldierInput cmd)
            {
                ornament.ResetMeasure();
                _cmd = cmd;
                yield return Wait(seconds);
                sb.Append($" {name} {ornament.MaxSwingDegrees:0.0};");
            }

            // ------------------------------------------------------------------ reload
            private static void SetAmmo(LR2Firearm gun, int rounds)
            {
                var p = typeof(LR2Firearm).GetProperty("AmmoInMagazine", BindingFlags.Instance | BindingFlags.Public);
                var set = p != null ? p.GetSetMethod(true) : null;
                if (set != null) set.Invoke(gun, new object[] { rounds });
            }

            private IEnumerator ReloadTrial(LR2Firearm gun, string gunName, bool empty)
            {
                var parts = gun.GunParts;
                gun.RefillAmmo();
                SetAmmo(gun, empty ? 0 : 4);
                _cmd = Cmd();
                yield return Wait(0.6f);
                _reloadGun = gun;
                _reloadMag = parts != null ? parts.Magazine : null;
                _reloadBolt = parts != null ? parts.Bolt : null;
                bool visible = _mirror != null && _mirror.VisualRoot != null && _mirror.VisualRoot.activeInHierarchy;
                _reloadHand = visible && _mirror.VisualLeftHand != null ? _mirror.VisualLeftHand : _anim.GetBoneTransform(HumanBodyBones.LeftHand);
                if (_reloadMag == null || _reloadHand == null)
                {
                    Line("  reload: no magazine bone or no hand, not measured");
                    yield break;
                }
                _magRest = gun.transform.InverseTransformPoint(_reloadMag.position);
                _boltRest = _reloadBolt != null ? gun.transform.InverseTransformPoint(_reloadBolt.position) : Vector3.zero;
                _reloadSamples.Clear();
                yield return Press(c => { c.reload = true; return c; });
                float wait = Time.time + 0.5f;
                while (!gun.IsReloading && Time.time < wait) yield return null;
                if (!gun.IsReloading)
                {
                    Line($"  {(empty ? "empty" : "tactical")} reload did not start <<<");
                    _handlingFailures++;
                    yield break;
                }
                float progress0 = gun.ReloadProgress;
                var profile = gun.Definition != null ? gun.Definition.audio : null;
                float outAt = gun.ReloadMagOutAt, inAt = gun.ReloadMagInAt;     // 12-22: a tactical reload can follow a time curve
                _reloadT0 = Time.time;
                _reloadSampling = true;
                float t0 = Time.time, duration = 0f;
                while (gun.IsReloading && Time.time - t0 < 6f)
                {
                    if (duration <= 0f && gun.ReloadProgress > progress0 + 0.1f) duration = (Time.time - t0) / (gun.ReloadProgress - progress0);
                    yield return null;
                }
                float lasted = Time.time - t0;
                _reloadSampling = false;
                ReportReload(gunName, empty, duration, lasted, progress0, profile, outAt, inAt);
                yield return Wait(0.6f);
            }

            private void SampleReload()
            {
                if (_reloadGun == null || _reloadMag == null || !_reloadGun.TryGetReloadTimes(out float arms, out float gunT)) return;
                Transform root = _reloadGun.transform;
                _reloadSamples.Add(new ReloadSample
                {
                    t = Time.time - _reloadT0,
                    arms = arms,
                    gun = gunT,
                    mag = root.InverseTransformPoint(_reloadMag.position) - _magRest,
                    bolt = _reloadBolt != null ? root.InverseTransformPoint(_reloadBolt.position) - _boltRest : Vector3.zero,
                    hand = root.InverseTransformPoint(_reloadHand.position),
                    onMag = Quaternion.Inverse(_reloadMag.rotation) * (_reloadHand.position - _reloadMag.position),
                });
            }

            private void ReportReload(string gunName, bool empty, float duration, float lasted, float progress0, WeaponAudioProfile profile, float outAt, float inAt)
            {
                string kind = empty ? "empty" : "tactical";
                int n = _reloadSamples.Count;
                if (n < 20)
                {
                    Line($"  {kind} reload: only {n} frames measured <<<");
                    _handlingFailures++;
                    return;
                }
                var ci = CultureInfo.InvariantCulture;
                float apart = 0f, boltMax = 0f;
                foreach (var s in _reloadSamples)
                {
                    apart = Mathf.Max(apart, Mathf.Abs(s.arms - s.gun));
                    boltMax = Mathf.Max(boltMax, s.bolt.magnitude);
                    _handlingTrace.Append(gunName).Append(',').Append(kind).Append(',').Append(s.t.ToString("0.0000", ci)).Append(',')
                        .Append(s.arms.ToString("0.0000", ci)).Append(',').Append(s.gun.ToString("0.0000", ci)).Append(',')
                        .Append((s.mag.magnitude * 1000f).ToString("0.0", ci)).Append(',').Append((s.bolt.magnitude * 1000f).ToString("0.0", ci)).Append(',')
                        .Append(s.hand.x.ToString("0.0000", ci)).Append(',').Append(s.hand.y.ToString("0.0000", ci)).Append(',').Append(s.hand.z.ToString("0.0000", ci)).Append(',')
                        .Append(s.onMag.x.ToString("0.0000", ci)).Append(',').Append(s.onMag.y.ToString("0.0000", ci)).Append(',').Append(s.onMag.z.ToString("0.0000", ci)).Append('\n');
                }
                // the moments on the gun, seconds after the reload began
                float magLeaves = -1f, magSeats = -1f, boltShuts = -1f;
                for (int i = 0; i < n; i++)
                {
                    if (magLeaves < 0f && _reloadSamples[i].mag.magnitude > 0.006f) magLeaves = _reloadSamples[i].t;
                    if (_reloadSamples[i].mag.magnitude > 0.003f) magSeats = _reloadSamples[i].t;
                }
                // the bolt is shut when it arrives after its last stroke: less than 4 mm left of its way
                int lastCross = -1;
                for (int i = 1; i < n; i++)
                {
                    float a = _reloadSamples[i - 1].bolt.magnitude, b = _reloadSamples[i].bolt.magnitude;
                    if ((a - boltMax * 0.5f) * (b - boltMax * 0.5f) < 0f) lastCross = i;
                }
                if (lastCross >= 0)
                {
                    float rest = _reloadSamples[n - 1].bolt.magnitude;   // a bolt that stood open is measured from there
                    for (int i = lastCross; i < n && boltShuts < 0f; i++)
                        if (Mathf.Abs(_reloadSamples[i].bolt.magnitude - rest) < 0.004f) boltShuts = _reloadSamples[i].t;
                }

                // Hand on the magazine: in every stretch of frames in which the magazine moves with a hand near it, the hand must
                // stay at one place on the magazine.
                var devs = new List<float>();
                int from = -1;
                for (int i = 1; i <= n; i++)
                {
                    bool held = false;
                    if (i < n)
                    {
                        float dt = Mathf.Max(1e-4f, _reloadSamples[i].t - _reloadSamples[i - 1].t);
                        float speed = (_reloadSamples[i].mag - _reloadSamples[i - 1].mag).magnitude / dt;
                        held = speed > 0.15f && speed < 12f && _reloadSamples[i].mag.magnitude > 0.004f && _reloadSamples[i].onMag.magnitude < 0.30f;
                    }
                    if (held && from < 0) from = i;
                    if (!held && from >= 0)
                    {
                        if (i - from >= 5)
                        {
                            var mid = new Vector3(Median(from, i, s => s.onMag.x), Median(from, i, s => s.onMag.y), Median(from, i, s => s.onMag.z));
                            for (int k = from; k < i; k++) devs.Add((_reloadSamples[k].onMag - mid).magnitude * 1000f);
                        }
                        from = -1;
                    }
                }
                devs.Sort();
                float slipMid = devs.Count > 0 ? devs[devs.Count / 2] : -1f;
                float slip95 = devs.Count > 0 ? devs[Mathf.Min(devs.Count - 1, (int)(devs.Count * 0.95f))] : -1f;

                float lag = MagazineLag();
                string clicks = "";
                bool soundOff = false;
                if (profile != null && duration > 0f)
                {
                    float At(float share) => (share - progress0) * duration;
                    float dOut = At(outAt) - magLeaves, dIn = At(inAt) - magSeats, dBolt = At(profile.boltAt) - boltShuts;
                    clicks = $"; sound against the part (+ = sound later): magazine out {dOut * 1000f:+0;-0;0} ms, in {dIn * 1000f:+0;-0;0} ms" + (empty ? $", bolt {dBolt * 1000f:+0;-0;0} ms" : "");
                    soundOff = Mathf.Abs(dOut) > 0.08f || Mathf.Abs(dIn) > 0.08f || (empty && Mathf.Abs(dBolt) > 0.08f);
                }
                bool bad = apart > 0.02f || Mathf.Abs(lag) > 0.04f;   // the hand's slip is information only: it re-grips on purpose
                if (bad) _handlingFailures++;
                Line($"  {kind} reload: {lasted:0.00} s, {n} frames; arms and gun clips at most {apart * 1000f:0} ms apart; magazine against the hand: {lag * 1000f:+0;-0;0} ms (+ = magazine late), " +
                     $"hand slips on it {slipMid:0} mm (half of the frames), {slip95:0} mm (95 %), {devs.Count} frames held; magazine leaves at {magLeaves:0.00} s, seats at {magSeats:0.00} s" +
                     (empty ? $", bolt shuts at {boltShuts:0.00} s (way {boltMax * 1000f:0} mm)" : $", bolt moved {boltMax * 1000f:0} mm") + clicks +
                     (bad ? "  <<< SYNC" : "") + (soundOff ? "  <<< SOUND" : ""));
            }

            private float Median(int from, int to, Func<ReloadSample, float> pick)
            {
                var v = new List<float>();
                for (int i = from; i < to; i++) v.Add(pick(_reloadSamples[i]));
                v.Sort();
                return v[v.Count / 2];
            }

            /// <summary>Seconds by which the magazine's motion follows the hand's (best match of their velocities in the gun's axes).</summary>
            private float MagazineLag()
            {
                const float step = 0.005f;
                float end = _reloadSamples[_reloadSamples.Count - 1].t;
                int m = Mathf.Max(2, (int)(end / step));
                var mag = new Vector3[m];
                var hand = new Vector3[m];
                int k = 0;
                for (int i = 0; i < m; i++)
                {
                    float t = i * step;
                    while (k < _reloadSamples.Count - 2 && _reloadSamples[k + 1].t < t) k++;
                    var a = _reloadSamples[k];
                    var b = _reloadSamples[k + 1];
                    float u = Mathf.InverseLerp(a.t, b.t, t);
                    mag[i] = Vector3.Lerp(a.mag, b.mag, u);
                    hand[i] = Vector3.Lerp(a.hand, b.hand, u);
                }
                var vm = new Vector3[m];
                var vh = new Vector3[m];
                const int w = 3;
                for (int i = w; i < m - w; i++)
                {
                    vm[i] = (mag[i + w] - mag[i - w]) / (2 * w * step);
                    vh[i] = (hand[i + w] - hand[i - w]) / (2 * w * step);
                    if (vm[i].magnitude > 12f) vm[i] = Vector3.zero; // the old magazine is swapped for the new one out of sight
                }
                float best = float.MaxValue;
                int bestLag = 0;
                for (int lag = -60; lag <= 60; lag++)
                {
                    float err = 0f;
                    int count = 0;
                    for (int i = w; i < m - w; i++)
                    {
                        int j = i - lag;                        // the magazine at i does what the hand did at i - lag
                        if (j < w || j >= m - w || vm[i].magnitude < 0.15f) continue;
                        err += (vm[i] - vh[j]).sqrMagnitude;
                        count++;
                    }
                    if (count < 8) continue;
                    err /= count;
                    if (err < best) { best = err; bestLag = lag; }
                }
                return bestLag * step;
            }

            private IEnumerator ReloadFilm(LR2Firearm gun, string gunName, bool empty)
            {
                gun.RefillAmmo();
                SetAmmo(gun, empty ? 0 : 4);
                _cmd = Cmd();
                yield return Wait(0.5f);
                Time.captureFramerate = 60;
                yield return null;
                yield return Press(c => { c.reload = true; return c; });
                int guard = 0;
                while (!gun.IsReloading && guard++ < 30) yield return null;
                string kind = empty ? "empty" : "tactical";
                var moments = new StringBuilder();
                for (int i = 0; i < 400 && (gun.IsReloading || i % 6 != 0); i++)
                {
                    if (i % 6 == 0)
                    {
                        moments.Append($" {i:000}={gun.ReloadProgress:0.00}");
                        yield return Grab($"reload_{gunName}_{kind}_{i:000}", null, 2);
                    }
                    else yield return null;
                }
                Line($"    film of the {kind} reload, picture number = share of the clip:{moments}");
                Time.captureFramerate = 0;
                yield return Wait(0.5f);
            }

            // ------------------------------------------------------------------ recoil (B251)
            private readonly StringBuilder _recoilTrace = new StringBuilder("gun,sight,t_ms,shot,sight_x_px,sight_y_px,nearer_mm,muzzle_up_deg,yaw_deg,roll_deg,view_up_deg,view_side_deg\n");

            private struct KickSample
            {
                public float t, x, y, near, pitch, yaw, roll, viewUp, viewSide;
                public int shot;
            }

            private IEnumerator RecoilTrials(LR2Firearm gun, string gunName)
            {
                Line($"  recoil of {gunName}: strong recoil {(LR2RecoilKickMotion.Enabled && !LR2RecoilKickMotion.Muted ? "on" : "off")}; px at 1440p; nothing pulls against it");
                if (gun.HasUnifiedScopes)
                {
                    yield return RecoilTrial(gun, gunName, 0, "IRON", true, true);
                    yield return RecoilTrial(gun, gunName, 2, "RED", true, true);
                    yield return RecoilTrial(gun, gunName, 3, "ACOG", true, false);
                    yield return RecoilTrial(gun, gunName, 2, "HIP", false, true);
                }
                else
                {
                    yield return RecoilTrial(gun, gunName, -1, "IRON", true, true);
                    yield return RecoilTrial(gun, gunName, -1, "HIP", false, true);
                }
            }

            /// <summary>The player's own input with a still mouse: the aim is free to climb.</summary>
            private static SoldierInput Still(bool aim, bool fire)
            {
                var c = SoldierInput.Empty;
                c.aim = aim;
                c.fire = fire;
                return c;
            }

            private IEnumerator RecoilTrial(LR2Firearm gun, string gunName, int scope, string sight, bool aim, bool film)
            {
                const int Rounds = 10;
                var ci = CultureInfo.InvariantCulture;
                if (scope >= 0) gun.ApplyScopeChoice(scope);
                bool semi = gun.FireMode != FireMode.Auto;
                var cam = _player.ViewCamera.transform;
                for (int pass = 0; pass < (_film && film ? 2 : 1); pass++)
                {
                    gun.RefillAmmo();
                    _cmd = Cmd(aim: aim);
                    yield return Wait(1.2f);
                    _cmd = Still(aim, false);
                    yield return Wait(0.1f);
                    if (pass == 1)
                    {
                        Time.captureFramerate = 120;
                        yield return null;
                        _cmd = Still(aim, true);
                        int s0 = gun.ShotCounter, waited = 0;
                        while (gun.ShotCounter == s0 && waited++ < 60) yield return null;
                        for (int i = 0; i < 24; i++) yield return Grab($"recoil_{gunName}_{sight}_{i:00}", null, 2);
                        _cmd = Cmd();
                        Time.captureFramerate = 0;
                        yield return Wait(0.5f);
                        continue;
                    }

                    Vector3 restPoint = Vector3.zero;
                    Quaternion restGun = Quaternion.identity, restView = Quaternion.identity;
                    Vector3 pivotInGun = Vector3.zero;
                    yield return AtFrameEnd(() =>
                    {
                        if (!gun.TryGetSightPivotWorld(out Vector3 p)) p = gun.BareMuzzlePosition;
                        pivotInGun = gun.transform.InverseTransformPoint(p);
                        restPoint = cam.InverseTransformPoint(p);
                        restGun = Quaternion.Inverse(cam.rotation) * gun.transform.rotation;
                        restView = cam.rotation;
                    });
                    float focal = 1440f * 0.5f / Mathf.Tan(_player.ViewCamera.fieldOfView * 0.5f * Mathf.Deg2Rad);
                    var samples = new List<KickSample>();
                    int shot0 = gun.ShotCounter;
                    float t0 = Time.time, released = -1f;
                    while (Time.time - t0 < 6f)
                    {
                        int fired = gun.ShotCounter - shot0;
                        if (fired >= Rounds && released < 0f) released = Time.time;
                        if (released >= 0f && Time.time - released > 0.9f) break;
                        bool pull = released < 0f && (!semi || Mathf.Repeat(Time.time - t0, 0.22f) < 0.1f);
                        _cmd = Still(aim, pull);
                        yield return AtFrameEnd(() =>
                        {
                            Vector3 p = cam.InverseTransformPoint(gun.transform.TransformPoint(pivotInGun));
                            Quaternion g = Quaternion.Inverse(cam.rotation) * gun.transform.rotation * Quaternion.Inverse(restGun);
                            Vector3 e = g.eulerAngles, v = (Quaternion.Inverse(restView) * cam.rotation).eulerAngles;
                            samples.Add(new KickSample
                            {
                                t = Time.time - t0, shot = gun.ShotCounter - shot0,
                                x = (p.x / p.z - restPoint.x / restPoint.z) * focal, y = (p.y / p.z - restPoint.y / restPoint.z) * focal,
                                near = (restPoint.z - p.z) * 1000f,
                                pitch = -Mathf.DeltaAngle(0f, e.x), yaw = Mathf.DeltaAngle(0f, e.y), roll = Mathf.DeltaAngle(0f, e.z),
                                viewUp = -Mathf.DeltaAngle(0f, v.x), viewSide = Mathf.DeltaAngle(0f, v.y),
                            });
                        });
                    }
                    _cmd = Cmd();
                    foreach (var s in samples)
                        _recoilTrace.Append(gunName).Append(',').Append(sight).Append(',').Append((s.t * 1000f).ToString("0.0", ci)).Append(',').Append(s.shot).Append(',')
                            .Append(s.x.ToString("0.0", ci)).Append(',').Append(s.y.ToString("0.0", ci)).Append(',').Append(s.near.ToString("0.0", ci)).Append(',')
                            .Append(s.pitch.ToString("0.00", ci)).Append(',').Append(s.yaw.ToString("0.00", ci)).Append(',').Append(s.roll.ToString("0.00", ci)).Append(',')
                            .Append(s.viewUp.ToString("0.000", ci)).Append(',').Append(s.viewSide.ToString("0.000", ci)).Append('\n');

                    float jump = 0f, left = 0f, leftMax = 0f, near = 0f, nearMax = 0f, pitch = 0f, roll = 0f;
                    int kicks = 0, rests = 0;
                    var climb = new float[Rounds + 2];
                    for (int k = 1; k <= Rounds; k++)
                    {
                        float pj = 0f, pn = 0f, pp = 0f, pr = 0f;
                        KickSample last = default;
                        bool any = false;
                        foreach (var s in samples)
                        {
                            if (s.shot != k || (k == Rounds && s.t > samples[samples.Count - 1].t - 0.7f)) continue;
                            any = true;
                            last = s;
                            pj = Mathf.Max(pj, new Vector2(s.x, s.y).magnitude);
                            pn = Mathf.Max(pn, s.near);
                            pp = Mathf.Max(pp, s.pitch);
                            pr = Mathf.Max(pr, Mathf.Abs(s.roll));
                        }
                        if (!any) continue;
                        kicks++;
                        jump += pj;
                        near += pn;
                        pitch += pp;
                        roll += pr;
                        nearMax = Mathf.Max(nearMax, pn);
                        climb[k] = last.viewUp;
                        if (k < Rounds)
                        {
                            float l = new Vector2(last.x, last.y).magnitude;
                            left += l;
                            leftMax = Mathf.Max(leftMax, l);
                            rests++;
                        }
                    }
                    float sideLow = 0f, sideHigh = 0f, top = 0f;
                    foreach (var s in samples)
                    {
                        sideLow = Mathf.Min(sideLow, s.viewSide);
                        sideHigh = Mathf.Max(sideHigh, s.viewSide);
                        top = Mathf.Max(top, s.viewUp);
                    }
                    if (kicks == 0) { Line($"    {sight,-5} no round was fired <<<"); _handlingFailures++; yield break; }
                    float end = samples[samples.Count - 1].viewUp;
                    bool loose = aim && rests > 0 && left / rests > 12f;
                    if (loose) _handlingFailures++;
                    Line($"    {sight,-5} per round: sight jumps {jump / kicks:0} px, {(rests > 0 ? left / rests : 0f):0.0} px left at the next round (most {leftMax:0.0}); comes {near / kicks:0.0} mm nearer (most {nearMax:0.0}); " +
                         $"muzzle up {pitch / kicks:0.0}, roll {roll / kicks:0.0} deg | view: first round {climb[1]:0.00} deg, {climb[5]:0.0} after 5, {climb[Rounds]:0.0} after {Rounds} (top {top:0.0}), sideways {sideLow:0.00} to {sideHigh:0.00}, back at {end:0.0} after 0.9 s{(loose ? "  <<< LOOSE" : "")}");
                    yield return Wait(0.5f);
                }
            }

            // ------------------------------------------------------------------ slide start (B233)
            /// <summary>Sprint into a slide, three times: how far the gun turns and moves in the view from frame to frame.</summary>
            private IEnumerator SlideTrace()
            {
                var ci = CultureInfo.InvariantCulture;
                var trace = new StringBuilder("run,t_ms,dt_ms,angle_deg,step_deg,step_cm,full_raw,full_used,sprint_raw,sprinting,clips\n");
                var cam = _player.ViewCamera.transform;
                float worst = 0f, worstCm = 0f, worstAt = 0f;
                for (int run = 0; run < 3; run++)
                {
                    _yaw = MostOpenYaw();
                    _cmd = Cmd(Vector2.up, sprint: true);
                    yield return Wait(0.9f);
                    var gun = _player.ActiveItem.transform;
                    Vector3 lastPos = cam.InverseTransformPoint(gun.position);
                    Quaternion lastRot = Quaternion.Inverse(cam.rotation) * gun.rotation;
                    float t0 = Time.time;
                    yield return Press(c => { c.slide = true; return c; });
                    while (Time.time - t0 < 0.6f)
                    {
                        yield return AtFrameEnd(() =>
                        {
                            Vector3 pos = cam.InverseTransformPoint(gun.position);
                            Quaternion rot = Quaternion.Inverse(cam.rotation) * gun.rotation;
                            float norm = 0.01f / Mathf.Max(0.01f, Time.deltaTime); // per 10 ms, as in the motion check
                            float deg = Quaternion.Angle(lastRot, rot) * norm, cm = (pos - lastPos).magnitude * 100f * norm;
                            lastPos = pos;
                            lastRot = rot;
                            if (deg > worst) { worst = deg; worstAt = Time.time - t0; }
                            worstCm = Mathf.Max(worstCm, cm);
                            var clips = new StringBuilder();
                            foreach (var info in _anim.GetCurrentAnimatorClipInfo(0)) if (info.weight > 0.05f) clips.Append(info.clip.name).Append(' ').Append(info.weight.ToString("0.00", ci)).Append(' ');
                            if (_anim.IsInTransition(0)) foreach (var info in _anim.GetNextAnimatorClipInfo(0)) if (info.weight > 0.05f) clips.Append("> ").Append(info.clip.name).Append(' ').Append(info.weight.ToString("0.00", ci)).Append(' ');
                            trace.Append(run).Append(',').Append(((Time.time - t0) * 1000f).ToString("0", ci)).Append(',').Append((Time.deltaTime * 1000f).ToString("0.0", ci)).Append(',')
                                 .Append(Quaternion.Angle(Quaternion.identity, rot).ToString("0.0", ci)).Append(',').Append(deg.ToString("0.00", ci)).Append(',').Append(cm.ToString("0.00", ci)).Append(',')
                                 .Append(_anim.GetFloat("FullBodyWeight").ToString("0.00", ci)).Append(',').Append(_player.FullBodyWeightEffective.ToString("0.00", ci)).Append(',')
                                 .Append(_anim.GetFloat("SprintPoseWeight").ToString("0.00", ci)).Append(',').Append(_player.IsSprinting ? 1 : 0).Append(',').Append(clips).Append('\n');
                        });
                    }
                    _cmd = Cmd();
                    yield return Wait(0.9f);
                    _cmd = Cmd(Vector2.down);
                    yield return Wait(1.6f);
                }
                _cmd = Cmd();
                File.WriteAllText(Path.Combine(_outDir, "slide_trace.csv"), trace.ToString());
                bool pop = worst > 5f || worstCm > 3f;
                if (pop) _handlingFailures++;
                Line($"--- slide start, three times: the gun turns at most {worst:0.0} deg and moves at most {worstCm:0.0} cm per 10 ms (largest turn at {worstAt * 1000f:0} ms){(pop ? "  <<< POP" : "")} ---");
            }

            // ------------------------------------------------------------------ heat waves
            /// <summary>A magazine of held fire and five seconds after it, from the side and as the player sees it, with the strength of the
            /// heat waves. Then into the sight with the barrel still hot: the waves have to be gone there.</summary>
            private IEnumerator HeatFilm(LR2Firearm gun, string gunName)
            {
                if (gun.Definition != null && !gun.Definition.allowAuto) { Line($"  heat {gunName}: semi-automatic, skipped"); yield break; }
                var fx = gun.GetComponent<LR2.FX.LR2GunFx>();
                var waves = fx != null ? fx.Shimmer : null;
                if (waves == null) { Line($"  heat {gunName}: no heat waves on this gun"); yield break; }
                if (gun.HasUnifiedScopes) gun.ApplyScopeChoice(2);
                gun.RefillAmmo();
                OpenSideCam(t =>
                {
                    Transform m = gun.Muzzle;
                    Vector3 target = m.position - m.forward * 0.05f + Vector3.up * 0.06f;
                    t.position = target + m.right * 0.75f + Vector3.up * 0.05f;
                    t.rotation = Quaternion.LookRotation(target - t.position, Vector3.up);
                });
                _sideCam.fieldOfView = 40f;
                yield return Wait(0.6f);
                int smoke = 0;
                foreach (var ps in gun.GetComponentsInChildren<ParticleSystem>(true))
                    if (ps.name.StartsWith("Gun Smoke", StringComparison.Ordinal) || ps.name == "Puff" || ps.name == "SuppressedGas") smoke++;
                Time.captureFramerate = 60;
                int shots0 = gun.ShotCounter, firstShot = -1, most = 0;
                _cmd = Cmd(fire: true);
                int after = -1;
                var log = new System.Text.StringBuilder();
                for (int i = 0; i < 620 && after < 300; i++)
                {
                    int shots = gun.ShotCounter - shots0;
                    if (after < 0 && (shots >= 28 || gun.AmmoInMagazine <= 1)) { _cmd = Cmd(); after = 0; }
                    else if (after >= 0) after++;
                    if (firstShot < 0 && waves.Level > 0.02f) firstShot = shots;
                    most = Mathf.Max(most, waves.Blobs);
                    if (after >= 0 && after % 60 == 0) log.Append($" {after / 60} s {waves.Level:0.00}");
                    bool shoot = _film && (after < 0 ? shots >= 8 && i % 20 == 0 : after < 24 ? after % 3 == 0 : after % 30 == 0);
                    if (shoot)
                    {
                        yield return Grab($"heat_{gunName}_{i:000}{(after >= 0 ? "_after" : "")}", _sideRt, 1);
                        yield return Grab($"heatview_{gunName}_{i:000}{(after >= 0 ? "_after" : "")}", null, 1);
                    }
                    else yield return null;
                }
                Line($"  heat {gunName}: waves from shot {firstShot}, at most {most} blobs, smoke systems {smoke}; level after the last shot:{log}");
                gun.RefillAmmo();
                _cmd = Cmd(fire: true);
                for (int i = 0; i < 240 && gun.AmmoInMagazine > 1; i++) yield return null;
                _cmd = Cmd(aim: true);
                for (int i = 0; i < 45; i++) yield return null;
                Line($"  heat {gunName}: in the sight 0.75 s later: level {waves.Level:0.00}, {waves.Blobs} blobs alive");
                if (_film) yield return Grab($"heatview_{gunName}_sight", null, 1);
                Time.captureFramerate = 0;
                _cmd = Cmd();
                CloseSideCam();
                yield return Wait(0.5f);
            }

            // ------------------------------------------------------------------ black frames
            /// <summary>Held fire for four magazines with every frame looked at. Run b252_smoke1 had one picture that was black but for the
            /// HUD and a flying case; this says how often that happens and what the camera was doing.</summary>
            private IEnumerator BlackFrameHunt(LR2Firearm gun, string gunName)
            {
                if (gun.HasUnifiedScopes) gun.ApplyScopeChoice(2);
                int frames = 0, black = 0;
                for (int mag = 0; mag < 4; mag++)
                {
                    gun.RefillAmmo();
                    _cmd = Cmd(fire: true, aim: mag % 2 == 1);
                    float until = Time.time + 5f;
                    while (Time.time < until && gun.AmmoInMagazine > 1)
                    {
                        yield return new WaitForEndOfFrame();
                        var tex = ScreenCapture.CaptureScreenshotAsTexture();
                        if (tex == null) continue;
                        frames++;
                        long sum = 0;
                        int n = 0;
                        for (int y = 2; y < 16; y++)        // a coarse grid over the upper middle: no HUD panel there
                            for (int x = 10; x < 22; x++)
                            {
                                Color c = tex.GetPixel(tex.width * x / 32, tex.height * (y + 8) / 24);
                                sum += (long)((c.r + c.g + c.b) * 85f);
                                n++;
                            }
                        if (sum / n < 6)
                        {
                            black++;
                            var cam = _player.ViewCamera;
                            Line($"  BLACK frame {Time.frameCount} ({gunName}, {gun.AmmoInMagazine} left, aim {gun.AdsEased:0.00}, {Time.deltaTime * 1000f:0.0} ms): camera {cam.transform.position.ToString("0.000")} {cam.transform.rotation.ToString("0.0000")} fov {cam.fieldOfView:0.00} near {cam.nearClipPlane:0.000} far {cam.farClipPlane:0} enabled {cam.isActiveAndEnabled} mask {cam.cullingMask:X}");
                            if (black <= 4) File.WriteAllBytes(Path.Combine(_outDir, $"black_{gunName}_{Time.frameCount}.png"), tex.EncodeToPNG());
                        }
                        Destroy(tex);
                    }
                    _cmd = Cmd();
                    yield return Wait(0.5f);
                }
                Line($"  black frames {gunName}: {black} of {frames}");
            }

            // ------------------------------------------------------------------ steam
            private IEnumerator SteamFilm()
            {
                var fx = FindFirstObjectByType<MapAmbientFx>();
                var leaks = FindObjectsByType<LR2SteamLeak>(FindObjectsSortMode.None);
                Line($"--- steam: {(fx != null ? fx.SteamSpots.Count : 0)} leaking pipes on this map, {leaks.Length} of them with flowing steam ---");
                if (fx == null || fx.SteamSpots.Count == 0) yield break;
                int spot = 0;
                foreach (var (point, normal) in fx.SteamSpots)
                {
                    if (spot >= 2) break;
                    Vector3 side = Vector3.Cross(normal, Vector3.up).normalized;
                    LR2SteamLeak near = null;
                    foreach (var leak in leaks)
                        if (near == null || (leak.transform.position - point).sqrMagnitude < (near.transform.position - point).sqrMagnitude) near = leak;
                    // the whole jet from the side, from 3 m
                    Vector3 target = point + (near != null ? near.transform.forward : normal) * 1.4f;
                    Vector3 eye = target + side * 3f + Vector3.up * 0.4f;
                    if (Physics.Linecast(target, eye)) eye = target - side * 3f + Vector3.up * 0.4f;
                    OpenSideCam(t => t.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye, Vector3.up)));
                    _sideCam.fieldOfView = 62f;
                    yield return Wait(1.5f);
                    float low = 10f, high = 0f, until = Time.time + 6f;
                    var alive = new List<int>();
                    float fastest = 0f, farthest = 0f, highest = 0f;
                    var buffer = new ParticleSystem.Particle[512];
                    while (Time.time < until && near != null)
                    {
                        foreach (var ps in near.GetComponentsInChildren<ParticleSystem>())
                        {
                            int n = ps.GetParticles(buffer);
                            for (int k = 0; k < n; k++)
                            {
                                fastest = Mathf.Max(fastest, buffer[k].totalVelocity.magnitude);
                                farthest = Mathf.Max(farthest, Vector3.Distance(buffer[k].position, near.transform.position));
                                highest = Mathf.Max(highest, buffer[k].position.y - near.transform.position.y);
                            }
                        }
                        low = Mathf.Min(low, near.Pressure);
                        high = Mathf.Max(high, near.Pressure);
                        int count = 0;
                        foreach (var ps in near.GetComponentsInChildren<ParticleSystem>()) count += ps.particleCount;
                        alive.Add(count);
                        yield return null;
                    }
                    alive.Sort();
                    Line($"  pipe {spot} at {point.ToString("0.0")}: pressure {low:0.00} to {high:0.00} in 6 s, {(alive.Count > 0 ? alive[0] : 0)} to {(alive.Count > 0 ? alive[alive.Count - 1] : 0)} particles, leaves at up to {fastest:0} m/s, reaches {farthest:0.0} m, rises at most {highest:0.0} m");
                    if (_film)
                    {
                        Time.captureFramerate = 30;
                        for (int i = 0; i < 60; i++)
                        {
                            if (i % 5 == 0) yield return Grab($"steam_{spot}_{i:00}", _sideRt, 2);
                            else yield return null;
                        }
                        Time.captureFramerate = 0;
                    }
                    CloseSideCam();
                    spot++;
                }
            }

            // ------------------------------------------------------------------ pictures
            private void OpenSideCam(Action<Transform> place)
            {
                CloseSideCam();
                var main = Camera.main != null ? Camera.main : _player.ViewCamera;
                var go = new GameObject("LR2 Handling Side Camera");
                _sideCam = go.AddComponent<Camera>();
                _sideCam.CopyFrom(main);
                _sideCam.nearClipPlane = 0.03f;
                _sideCam.depth = main.depth - 1f;
                _sideRt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
                _sideCam.targetTexture = _sideRt;
                _placeSideCam = place;
                place(go.transform);
            }

            /// <summary>Looks at the receiver (the gun's root sits above the trigger hand) from the right (+1) or the left (-1).</summary>
            private void SideView(LR2Firearm gun, Transform cam, float side, float distance, float fov)
            {
                if (gun == null || gun.Muzzle == null) return;
                Transform m = gun.Muzzle;
                Vector3 target = gun.transform.position + m.up * 0.02f;
                cam.position = target + m.right * (side * distance) + m.up * 0.10f;
                cam.rotation = Quaternion.LookRotation(target - cam.position, m.up);
                if (_sideCam != null) _sideCam.fieldOfView = fov;
            }

            private void CloseSideCam()
            {
                _placeSideCam = null;
                if (_sideCam != null)
                {
                    _sideCam.targetTexture = null;
                    Destroy(_sideCam.gameObject);
                    _sideCam = null;
                }
                if (_sideRt != null)
                {
                    _sideRt.Release();
                    Destroy(_sideRt);
                    _sideRt = null;
                }
            }

            /// <summary>Saves the frame that was just drawn: the Game view, or the side camera's picture. Every square of
            /// <paramref name="shrink"/> by <paramref name="shrink"/> pixels becomes one.</summary>
            private IEnumerator Grab(string shotName, RenderTexture from, int shrink, bool png = false)
            {
                yield return new WaitForEndOfFrame();
                Texture2D tex;
                if (from != null)
                {
                    var prev = RenderTexture.active;
                    RenderTexture.active = from;
                    tex = new Texture2D(from.width, from.height, TextureFormat.RGB24, false);
                    tex.ReadPixels(new Rect(0, 0, from.width, from.height), 0, 0);
                    tex.Apply();
                    RenderTexture.active = prev;
                }
                else tex = ScreenCapture.CaptureScreenshotAsTexture();
                if (tex == null) yield break;
                if (shrink > 1)
                {
                    int w = tex.width / shrink, h = tex.height / shrink, full = tex.width, k = shrink * shrink;
                    var src = tex.GetPixels32();
                    var dst = new Color32[w * h];
                    for (int y = 0; y < h; y++)
                        for (int x = 0; x < w; x++)
                        {
                            int r = 0, g = 0, b = 0;
                            for (int j = 0; j < shrink; j++)
                                for (int i = 0; i < shrink; i++)
                                {
                                    Color32 c = src[(y * shrink + j) * full + x * shrink + i];
                                    r += c.r;
                                    g += c.g;
                                    b += c.b;
                                }
                            dst[y * w + x] = new Color32((byte)(r / k), (byte)(g / k), (byte)(b / k), 255);
                        }
                    Destroy(tex);
                    tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                    tex.SetPixels32(dst);
                    tex.Apply();
                }
                File.WriteAllBytes(Path.Combine(_outDir, shotName + (png ? ".png" : ".jpg")), png ? tex.EncodeToPNG() : tex.EncodeToJPG(88));
                Destroy(tex);
                _shots++;
            }
        }
    }
}
