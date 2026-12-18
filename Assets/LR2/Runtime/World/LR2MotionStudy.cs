using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using LR2.Game;
using LR2.Weapons;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// B265: how alive a gun is in the hands. <c>-lr2PresentDrive LR2_Foundry -lr2MotionStudy</c> steers the player through fixed parts (rest,
    /// full auto, single shots, strafing and turning, at the hip and while aiming) with a time step of 1/120 s, and writes one row per frame:
    /// what the recoil and the hands ask for, and where the mark and the housing of the sight really are on the screen. With
    /// <c>-batchmode</c> no window opens; the view is drawn into a texture (<c>-lr2StudySize 3440x1440</c>). Tools/… reads the files.
    /// </summary>
    internal sealed class LR2MotionStudy
    {
        private struct Part
        {
            public string file, name;
            public float seconds, turn;
            public Vector2 move;
            public bool aim, fire, taps, sprint;
            public int pictures;
            public float every;     // single shots: seconds between them, 0 = as a finger gives them
        }

        private static readonly Part[] Parts =
        {
            new Part { file = "aim", name = "aim_rest", aim = true, seconds = 6f, pictures = 4 },
            new Part { file = "aim", name = "aim_auto", aim = true, fire = true, seconds = 3.2f, pictures = 3 },
            new Part { file = "aim", name = "aim_rest2", aim = true, seconds = 2.5f },
            new Part { file = "aim", name = "aim_auto2", aim = true, fire = true, seconds = 3.2f },
            new Part { file = "aim", name = "aim_rest3", aim = true, seconds = 2f },
            new Part { file = "taps", name = "aim_taps", aim = true, taps = true, seconds = 9f },
            new Part { file = "move", name = "aim_strafe", aim = true, move = new Vector2(1f, 0f), seconds = 1.6f, pictures = 2 },
            new Part { file = "move", name = "aim_strafe_back", aim = true, move = new Vector2(-1f, 0f), seconds = 1.6f },
            new Part { file = "move", name = "aim_turn", aim = true, turn = 90f, seconds = 0.7f, pictures = 2 },
            new Part { file = "move", name = "aim_turn_stop", aim = true, seconds = 1f },
            new Part { file = "move", name = "aim_flick", aim = true, turn = -400f, seconds = 0.2f, pictures = 1 },
            new Part { file = "move", name = "aim_flick_stop", aim = true, seconds = 1f, pictures = 1 },
            new Part { file = "hip", name = "hip_rest", seconds = 4f, pictures = 3 },
            new Part { file = "hip", name = "hip_auto", fire = true, seconds = 3.2f, pictures = 3 },
            new Part { file = "hip", name = "hip_rest2", seconds = 1.5f },
            // the barrel gets hot: a magazine from the hip (or ten single shots), then the hot gun held still
            new Part { file = "heat", name = "heat_fire", fire = true, seconds = 2.9f, pictures = 4 },
            new Part { file = "heat", name = "heat_after", seconds = 1.6f, pictures = 4 },
            new Part { file = "heat", name = "heat_cold", seconds = 9f },
            new Part { file = "heat", name = "heat_taps", taps = true, every = 0.45f, seconds = 4.4f, pictures = 10 },
            new Part { file = "heat", name = "heat_taps_after", seconds = 1.6f, pictures = 3 },
            new Part { file = "heataim", name = "heat_aim_taps", aim = true, taps = true, every = 0.6f, seconds = 5.9f, pictures = 10 },
            new Part { file = "walk", name = "hip_walk", move = new Vector2(0f, 1f), seconds = 2.5f, pictures = 3 },
            new Part { file = "walk", name = "hip_sprint", move = new Vector2(0f, 1f), sprint = true, seconds = 1.8f, pictures = 1 },
        };

        internal static bool Asked => LR2RunFlags.HasFlag("-lr2MotionStudy");

        private SoldierController _player;
        private string _folder;
        private RenderTexture _rt;
        private Logger _log;

        internal IEnumerator Run(SoldierController player, Vector3 home, float yaw, string folder, Action<Vector2, bool, bool, bool> steer, Action<float> look)
        {
            _player = player;
            _folder = folder;
            var cam = player.ViewCamera;
            if (Application.isBatchMode)
            {
                int w = 3440, h = 1440;
                string size = LR2PresenterProbe.Arg("-lr2StudySize");
                if (size != null && size.IndexOf('x') > 0) { w = int.Parse(size.Split('x')[0]); h = int.Parse(size.Split('x')[1]); }
                _rt = new RenderTexture(w, h, 32, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "LR2 study" };
                _rt.Create();
                cam.targetTexture = _rt;
                cam.aspect = w / (float)h;
            }
            float oldStep = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 120f;
            var gun = player.ActiveFirearm;
            _log = new GameObject("[LR2 motion log]").AddComponent<Logger>();
            _log.player = player;
            _log.gun = gun;
            _log.study = this;
            gun.Fired += _log.OnShot;
            var notes = new StringBuilder();
            string only = LR2PresenterProbe.Arg("-lr2DriveParts");
            string optic = LR2PresenterProbe.Arg("-lr2StudySight");
            if (optic != null) { gun.SetConfiguredScopeChoice(int.Parse(optic)); yield return new WaitForSeconds(1f); }
            string file = null;
            foreach (var p in Parts)
            {
                if (only != null && Array.IndexOf(only.Split(','), p.file) < 0) continue;
                player.Health.SetInvulnerable(60f);
                steer(default, false, p.aim, false);
                look(0f);
                if (file != p.file)
                {
                    if (file != null) _log.Save(Path.Combine(folder, file + ".csv"));
                    file = p.file;
                    player.Teleport(home, yaw);
                    yield return new WaitForSeconds(1.2f);
                    _log.Begin();
                }
                player.RefillAmmo();
                float from = Time.time, next = 0f, release = 0f;
                int shown = 0, taps = 0;
                _drawing = _rt != null && p.pictures > 0;
                steer(p.move, p.fire, p.aim, p.sprint);
                look(p.turn);
                while (Time.time - from < p.seconds)
                {
                    float at = Time.time - from;
                    if (p.taps)
                    {
                        // single shots at uneven distances, as a finger gives them; the trigger is let go before a second round can follow
                        if (at >= next)
                        {
                            steer(p.move, true, p.aim, false);
                            release = at + 0.03f;
                            next = at + (p.every > 0f ? p.every : 0.34f + 0.11f * (taps % 4));
                            taps++;
                        }
                        else if (at >= release) steer(p.move, false, p.aim, false);
                    }
                    if (p.pictures > 0 && at >= p.seconds * (shown + 0.5f) / p.pictures)
                    {
                        shown++;
                        _wanted = p.name + "_" + shown;
                        var fx = gun.GunFx;
                        notes.AppendLine(FormattableString.Invariant($"{_wanted}: {Charm(cam)}; shots in a row {gun.SustainedShots}, heat {gun.BarrelHeat:0.00}, glow {(fx != null ? fx.GlowLevel : -1f):0.00} on {(fx != null ? fx.GlowingParts : 0)} parts, air {(fx != null ? fx.HeatWaveLevel : -1f):0.00}"));
                        if (_rt == null) { ScreenCapture.CaptureScreenshot(Path.Combine(_folder, _wanted + ".png")); _wanted = null; }
                    }
                    if (gun.AmmoInMagazine <= 1 && !p.taps) player.RefillAmmo();
                    if (Time.frameCount % 60 == 0) player.Health.SetInvulnerable(60f);     // every shot ends the protection
                    yield return null;
                }
                _drawing = false;
            }
            if (file != null) _log.Save(Path.Combine(folder, file + ".csv"));
            steer(default, false, false, false);
            gun.Fired -= _log.OnShot;
            notes.AppendLine($"mark drawn behind the upscaler: {LR2SightMarks.Working}; organic motion: {LR2ShotVariety.Enabled}; {UpscalerBackend.ActiveUpscalerLabel()}");
            File.WriteAllText(Path.Combine(folder, "study.txt"), notes.ToString());
            Debug.Log("[LR2] MOTION STUDY done: " + notes.ToString().Replace('\n', '|'));
            Time.captureDeltaTime = oldStep;
        }

        /// <summary>Where the charm is in the picture, in shares of its width and height from the lower left.</summary>
        private string Charm(Camera cam)
        {
            var fx = _player.ActiveFirearm != null ? _player.ActiveFirearm.GunFx : null;
            var charm = fx != null ? fx.Ornament : null;
            if (charm == null) return "no charm";
            Vector3 a = cam.WorldToViewportPoint(charm.Pin), b = cam.WorldToViewportPoint(charm.TagEnd);
            return FormattableString.Invariant($"charm pin ({a.x:0.000}, {a.y:0.000}) at {a.z:0.00} m, tag end ({b.x:0.000}, {b.y:0.000}), swing {charm.SwingDegrees:0.0}");
        }

        private bool _drawing;
        private string _wanted;
        private Camera _view;

        /// <summary>Without a window Unity draws no camera by itself. Every frame of a part with pictures is drawn, as the upscaler and
        /// the smoothing live on the pictures before.</summary>
        private void Draw()
        {
            if (!_drawing || _rt == null) return;
            if (_view == null) _view = _player.ViewCamera;
            foreach (var c in Camera.allCameras)                 // the lens of a magnifying sight first
                if (c != _view && c.targetTexture != null && c.isActiveAndEnabled) c.Render();
            _view.Render();
            if (_wanted == null) return;
            Picture(_wanted);
            _wanted = null;
        }

        private void Picture(string name)
        {
            var old = RenderTexture.active;
            RenderTexture.active = _rt;
            var tex = new Texture2D(_rt.width, _rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, _rt.width, _rt.height), 0, 0);
            RenderTexture.active = old;
            File.WriteAllBytes(Path.Combine(_folder, name + ".png"), tex.EncodeToPNG());
            UnityEngine.Object.Destroy(tex);
        }

        /// <summary>One row per frame, after everything has moved.</summary>
        [DefaultExecutionOrder(30000)]
        private sealed class Logger : MonoBehaviour
        {
            public SoldierController player;
            public LR2Firearm gun;
            public LR2MotionStudy study;
            private readonly StringBuilder _rows = new StringBuilder(1 << 20);
            private bool _shot, _on, _seen;
            private Quaternion _seenLook;       // the look of the picture before
            private Vector3 _seenLine;          // and where its mark pointed

            public void OnShot() => _shot = true;

            public void Begin()
            {
                _rows.Clear();
                _rows.AppendLine("time,shot,ads,angle_x,angle_y,back_mm,turn_x,turn_y,turn_z,body_x,body_y,view_yaw,view_pitch,mark_x,mark_y,house_x,house_y,aim_error,roll,cam_x,cam_y,cam_z,torso_x,torso_y,torso_z,weld_x,weld_y,weld_z,in_window_x,in_window_y");
                _on = true;
                _shot = _seen = false;
            }

            public void Save(string path) { _on = false; File.WriteAllText(path, _rows.ToString()); }

            private static Vector2 OnScreen(Transform cam, Vector3 direction)
            {
                Vector3 v = cam.InverseTransformDirection(direction);
                return v.z < 1e-4f ? Vector2.zero : new Vector2(Mathf.Atan2(v.x, v.z), Mathf.Atan2(v.y, v.z)) * Mathf.Rad2Deg;
            }

            private static float Near0(float degrees) => Mathf.DeltaAngle(0f, degrees);

            private void LateUpdate()
            {
                study.Draw();
                if (!_on || gun == null || player == null) return;
                gun.ReadMotion(out Vector2 angles, out Vector3 turn, out float back);
                var cam = player.ViewCamera.transform;
                Vector2 mark = Vector2.zero, house = Vector2.zero;
                float error = 0f;
                // a round fired in this frame should go where the mark stood in the picture before, moved on by what the look has turned since
                Quaternion look = Quaternion.Euler(player.Pitch, player.transform.eulerAngles.y, 0f);
                if (_seen) error = Vector3.Angle(look * (Quaternion.Inverse(_seenLook) * _seenLine), player.AimDirection);
                _seen = gun.TryGetDrawnSightLine(out _, out _seenLine, out _);
                _seenLook = look;
                if (_seen) mark = OnScreen(cam, _seenLine);
                if (gun.TryGetSightPivotWorld(out Vector3 centre)) house = OnScreen(cam, centre - cam.position);
                Vector2 body = gun.SightDrift;
                float roll = Vector3.SignedAngle(cam.up, Vector3.ProjectOnPlane(gun.ActiveAimPointTransform != null ? gun.ActiveAimPointTransform.up : cam.up, cam.forward), cam.forward);
                Vector3 camTurn = (Quaternion.Inverse(look) * cam.rotation).eulerAngles;
                Vector3 torso = player.Body != null ? player.Body.Torso : Vector3.zero, weld = player.Body != null ? player.Body.WeldTurn : Vector3.zero;
                Vector2 inWindow = LR2CollimatedMark.Offset;
                _rows.Append(string.Format(CultureInfo.InvariantCulture,
                    "{0:0.0000},{1},{2:0.000},{3:0.00000},{4:0.00000},{5:0.0000},{6:0.00000},{7:0.00000},{8:0.00000},{9:0.00000},{10:0.00000},{11:0.0000},{12:0.0000},{13:0.00000},{14:0.00000},{15:0.00000},{16:0.00000},{17:0.0000},{18:0.0000}",
                    Time.time, _shot ? 1 : 0, gun.AdsEased, angles.x - body.x, angles.y - body.y, back * 1000f, turn.x, turn.y, turn.z, body.x, body.y,
                    player.Yaw, player.Pitch, mark.x, mark.y, house.x, house.y, error, roll));
                _rows.AppendLine(string.Format(CultureInfo.InvariantCulture, ",{0:0.0000},{1:0.0000},{2:0.0000},{3:0.0000},{4:0.0000},{5:0.0000},{6:0.0000},{7:0.0000},{8:0.0000},{9:0.0000},{10:0.0000}",
                    Near0(camTurn.x), Near0(camTurn.y), Near0(camTurn.z), torso.x, torso.y, torso.z, weld.x, weld.y, weld.z, inWindow.x, inWindow.y));
                _shot = false;
            }
        }
    }
}
