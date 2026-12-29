using System;
using System.Collections;
using System.Globalization;
using System.IO;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    /// <summary>
    /// A check of the match log's Input, Keys and Mouse files without a person: <c>-lr2InputProbe &lt;seconds&gt;</c> plugs in a mouse and a
    /// keyboard that do not exist and sends reports a millisecond apart, presses and clicks through the Input System, the way a real one
    /// does. What was sent is written to <c>&lt;-lr2OutDir&gt;/inputprobe.txt</c>, so that the files can be compared with it. Afterwards the match
    /// ends as <c>-lr2InputProbeThen</c> says: <c>end</c> (default), <c>menu</c>, <c>restart</c> or <c>quit</c>, the last three leave a match unfinished.
    /// <c>-lr2InputProbeScene LR2_Saltworks</c> loads that map first. <c>-lr2InputProbePause &lt;seconds&gt;</c> pauses the match twice, each time that long after play
    /// began or went on; the mouse goes on over the menu. Meant for a run without a window: with one, the player's own mouse would be locked to it.
    /// </summary>
    [DefaultExecutionOrder(-1000)]   // as the event system: a click on RESUME comes before the soldiers read their input
    public sealed class LR2InputProbe : MonoBehaviour
    {
        /// <summary>True while the made-up devices play: without a window the pointer cannot be locked, and the game reads no look input.</summary>
        public static bool Driving { get; internal set; }

        private Mouse _mouse;
        private Keyboard _keyboard;
        private MouseState _mouseState;
        private KeyboardState _keys;
        private long _reports, _edges;
        private double _dx, _dy, _from, _sent;
        private bool _clickResume;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (!LR2Edition.Research || LR2PresenterProbe.Arg("-lr2InputProbe") == null || FindAnyObjectByType<LR2InputProbe>() != null) return;
            var go = new GameObject("[LR2 InputProbe]");
            DontDestroyOnLoad(go);
            go.AddComponent<LR2InputProbe>();
        }

        private IEnumerator Start()
        {
            float seconds = float.TryParse(LR2PresenterProbe.Arg("-lr2InputProbe"), NumberStyles.Float, CultureInfo.InvariantCulture, out float s) ? s : 20f;
            string then = LR2PresenterProbe.Arg("-lr2InputProbeThen") ?? "end";
            string scene = LR2PresenterProbe.Arg("-lr2InputProbeScene");
            string logs = LR2PresenterProbe.Arg("-lr2TelemetryOut");
            if (logs != null) ExperimentTelemetryRecorder.CliOutputRoot = logs;
            if (scene != null && SceneManager.GetActiveScene().name != scene)
            {
                for (int i = 0; i < 5; i++) yield return null;      // the menu loads its saved lobby in its first frame
                // the player and four fitted bots, everyone alone; -lr2InputProbeScore N ends the match by its score
                SkirmishSetup.Active = true;
                SkirmishSetup.PlayerSpectates = false;
                SkirmishSetup.BlindMode = false;
                SkirmishSetup.Mode = GameModeType.FreeForAll;
                SkirmishSetup.Bots.Clear();
                for (int i = 0; i < 4; i++) SkirmishSetup.Bots.Add(new SkirmishBot { team = TeamId.None, difficulty = 3 });
                var rules = ScriptableObject.CreateInstance<MatchSettings>();
                rules.mode = SkirmishSetup.Mode;
                rules.scoreLimit = (int)LR2RunFlags.Number("-lr2InputProbeScore", 999f);
                rules.timeLimitSeconds = 900f;
                rules.countdownSeconds = 2f;
                rules.spawnOrbs = false;
                LR2Session.PendingSettings = rules;
                yield return SceneManager.LoadSceneAsync(scene);
            }
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            _mouse = InputSystem.AddDevice<Mouse>("LR2ProbeMouse");
            _keyboard = InputSystem.AddDevice<Keyboard>("LR2ProbeKeyboard");
            while (MatchManager.Instance == null || MatchManager.Instance.State != MatchState.Playing || Combatant.FindLocalPlayer() == null) yield return null;
            Cursor.lockState = CursorLockMode.Locked;
            Driving = true;
            Key(UnityEngine.InputSystem.Key.W, true);           // held before the first probe step, released later
            double from = _from = _sent = Time.realtimeSinceStartupAsDouble;
            // -lr2HitchDrive: swaps, a kill of the player and a respawn over and over, with every frame's time in hitchframes.csv
            bool drive = LR2RunFlags.HasFlag("-lr2HitchDrive");
            var steps = StartCoroutine(drive ? HitchDrive() : Presses());
            float pauseAfter = LR2RunFlags.Number("-lr2InputProbePause", 0f);
            if (pauseAfter > 0f) StartCoroutine(Pauses(pauseAfter));
            while (Time.realtimeSinceStartupAsDouble - from < seconds && MatchManager.Instance != null && MatchManager.Instance.State == MatchState.Playing)
            {
                Move(Time.realtimeSinceStartupAsDouble);
                yield return null;
            }
            StopCoroutine(steps);
            Driving = false;
            _keys = default;
            InputSystem.QueueStateEvent(_keyboard, _keys);
            _mouseState = default;
            InputSystem.QueueStateEvent(_mouse, _mouseState);
            yield return null;
            yield return null;
            string folder = LR2PresenterProbe.Arg("-lr2OutDir") ?? "Logs";
            Directory.CreateDirectory(folder);
            string line = string.Format(CultureInfo.InvariantCulture, "reports={0} dx={1:0} dy={2:0} key_and_button_edges={3} seconds={4:0.0} then={5}",
                _reports, _dx, _dy, _edges, seconds, then);
            File.WriteAllText(Path.Combine(folder, "inputprobe.txt"), line + "\n");
            if (drive) WriteFrames(Path.Combine(folder, "hitchframes.csv"));
            Debug.Log("[LR2] INPUT PROBE " + line);
            var mm = MatchManager.Instance;
            if (mm == null) yield break;
            if (then == "menu") mm.QuitToMenu();
            else if (then == "restart") mm.RestartMatch();
            else if (then == "quit") Application.Quit(0);
            else if (mm.State == MatchState.Playing) mm.EndMatch();
            yield return new WaitForSecondsRealtime(then == "end" ? 12f : 6f);
            Application.Quit(0);
        }

        /// <summary>Clicks of 60 to 200 ms, aiming, walking, a jump, a reload, a grenade and the scoreboard, over and over.</summary>
        private IEnumerator Presses()
        {
            yield return Wait(0.5f);
            Key(UnityEngine.InputSystem.Key.W, false);
            while (true)
            {
                Button(MouseButton.Right, true);
                yield return Wait(0.35f);
                for (int i = 0; i < 5; i++)
                {
                    Button(MouseButton.Left, true);
                    yield return Wait(0.06f + 0.035f * i);
                    Button(MouseButton.Left, false);
                    yield return Wait(0.12f);
                }
                Button(MouseButton.Right, false);
                Key(UnityEngine.InputSystem.Key.D, true);
                yield return Wait(0.4f);
                Key(UnityEngine.InputSystem.Key.D, false);
                Key(UnityEngine.InputSystem.Key.Space, true);
                yield return Wait(0.1f);
                Key(UnityEngine.InputSystem.Key.Space, false);
                Key(UnityEngine.InputSystem.Key.Tab, true);
                yield return Wait(0.3f);
                Key(UnityEngine.InputSystem.Key.Tab, false);
                Key(UnityEngine.InputSystem.Key.G, true);
                yield return Wait(0.08f);
                Key(UnityEngine.InputSystem.Key.G, false);
                yield return Wait(0.9f);
                Key(UnityEngine.InputSystem.Key.R, true);
                yield return Wait(0.08f);
                Key(UnityEngine.InputSystem.Key.R, false);
                yield return Wait(1.2f);
            }
        }

        // ---- -lr2HitchDrive: every frame's time with what happened in it (a change seen now was made in the frame whose time is read now)
        private float[] _ms;
        private int[] _what;
        private int _n;
        private bool _wasDead, _wasKillcam;
        private LR2.Weapons.LR2Item _wasItem;
        private float _shotFrom, _itemAt;
        private int _shot, _replays, _swaps;

        private void Frame()
        {
            var me = Combatant.FindLocalPlayer();
            var soldier = me != null ? me.GetComponent<LR2.Characters.SoldierController>() : null;
            if (soldier == null) return;
            int what = 0;
            if (soldier.IsDead != _wasDead) what |= soldier.IsDead ? 1 : 2;             // died, respawned
            if (KillcamDirector.IsPlaying != _wasKillcam) what |= KillcamDirector.IsPlaying ? 4 : 8;
            if (soldier.ActiveItem != _wasItem && !soldier.IsDead) what |= 16;         // the other item is in the hands
            // -lr2HitchShots: a picture of the first replays, at three moments, to see that the copies stand where they belong
            if (KillcamDirector.IsPlaying && !_wasKillcam) { _shotFrom = Time.time; _shot = 0; _replays++; }
            if (KillcamDirector.IsPlaying && _replays <= 4 && _shot < 3 && Time.time - _shotFrom >= 0.05f + 0.9f * _shot && LR2RunFlags.HasFlag("-lr2HitchShots"))
                ScreenCapture.CaptureScreenshot(Path.Combine(Path.GetFullPath(LR2PresenterProbe.Arg("-lr2OutDir") ?? "Logs"), "kc" + _replays + "_" + _shot++ + ".png"));
            // and the other gun, half a second after it came up for the first times
            if ((what & 16) != 0) _itemAt = Time.time + 0.7f;
            if (_itemAt > 0f && Time.time >= _itemAt && _swaps < 4 && LR2RunFlags.HasFlag("-lr2HitchShots"))
            {
                _itemAt = 0f;
                ScreenCapture.CaptureScreenshot(Path.Combine(Path.GetFullPath(LR2PresenterProbe.Arg("-lr2OutDir") ?? "Logs"), "swap" + _swaps++ + ".png"));
            }
            _wasDead = soldier.IsDead;
            _wasKillcam = KillcamDirector.IsPlaying;
            _wasItem = soldier.ActiveItem;
            if (_n >= _ms.Length) return;
            _ms[_n] = Time.unscaledDeltaTime * 1000f;
            _what[_n++] = what;
        }

        private void WriteFrames(string path)
        {
            var text = new System.Text.StringBuilder("ms,what\n");
            for (int i = 0; i < _n; i++) text.Append(_ms[i].ToString("0.00", CultureInfo.InvariantCulture)).Append(',').Append(_what[i]).Append('\n');
            File.WriteAllText(path, text.ToString());
        }

        private IEnumerator HitchDrive()
        {
            _ms = new float[200000];
            _what = new int[200000];
            Key(UnityEngine.InputSystem.Key.W, false);
            yield return Wait(3f);
            for (int life = 0; ; life++)
            {
                var me = Combatant.FindLocalPlayer();
                var soldier = me.GetComponent<LR2.Characters.SoldierController>();
                me.GetComponent<Health>().SetInvulnerable(3600f);       // only this drive takes the life
                foreach (var k in new[] { UnityEngine.InputSystem.Key.Digit2, UnityEngine.InputSystem.Key.Digit1 })
                {
                    yield return Wait(1.6f);
                    Key(k, true);
                    yield return Wait(0.08f);
                    Key(k, false);
                }
                yield return Wait(1.6f);
                Button(MouseButton.Left, true);
                yield return Wait(0.3f);
                Button(MouseButton.Left, false);
                // no grenade in a picture run: the own one can end the life before the drive does, and then there is no replay
                if (!LR2RunFlags.HasFlag("-lr2HitchShots"))
                {
                    Key(UnityEngine.InputSystem.Key.G, true);
                    yield return Wait(0.08f);
                    Key(UnityEngine.InputSystem.Key.G, false);
                }
                yield return Wait(3.5f);
                Combatant killer = null;
                foreach (var c in Combatant.All)
                    if (c != null && c != me && c.IsAlive && c.GetComponent<LR2.Characters.SoldierController>() != null &&
                        (killer == null || (c.Position - me.Position).sqrMagnitude < (killer.Position - me.Position).sqrMagnitude)) killer = c;
                var health = me.GetComponent<Health>();
                health.CancelSpawnProtection();
                var hit = new DamageInfo
                {
                    amount = 10000f, type = DamageType.Bullet, zone = HitZone.UpperTorso, attacker = killer, weaponName = "drive",
                    point = me.ChestPosition, direction = killer != null ? (me.Position - killer.Position).normalized : -me.transform.forward,
                    distance = killer != null ? Vector3.Distance(me.Position, killer.Position) : 0f, force = 60f
                };
                health.ApplyDamage(ref hit);
                while (soldier.IsDead) yield return null;
                yield return Wait(1f);
            }
        }

        /// <summary>Two pauses of a second: Esc ends the first one, a click on RESUME the second.</summary>
        private IEnumerator Pauses(float after)
        {
            for (int i = 0; i < 2; i++)
            {
                yield return Wait(after);
                yield return StartCoroutine(Escape());
                yield return Wait(1f);
                if (i == 0) yield return StartCoroutine(Escape());
                else _clickResume = true;
            }
        }

        private void Update()
        {
            if (_ms != null) Frame();
            if (!_clickResume) return;
            _clickResume = false;
            var menu = FindAnyObjectByType<LR2.UI.GameMenuController>();
            if (menu != null && menu.IsPaused && menu.resumeButton != null) menu.resumeButton.onClick.Invoke();
        }

        private IEnumerator Escape()
        {
            Key(UnityEngine.InputSystem.Key.Escape, true);
            yield return Wait(0.1f);
            Key(UnityEngine.InputSystem.Key.Escape, false);
        }

        /// <summary>One report per millisecond that has passed since the last one, at most 50.</summary>
        private void Move(double now)
        {
            if (now - _sent > 0.05) _sent = now - 0.05;
            while (_sent + 0.001 <= now)
            {
                _sent += 0.001;
                float t = (float)(_sent - _from);
                _mouseState.delta = new Vector2(Mathf.Round(4f * Mathf.Sin(t * 2.2f)), Mathf.Round(2f * Mathf.Cos(t * 1.3f)));
                if (_mouseState.delta == Vector2.zero) continue;
                _dx += _mouseState.delta.x;
                _dy += _mouseState.delta.y;
                _reports++;
                InputSystem.QueueStateEvent(_mouse, _mouseState, _sent);
            }
        }

        private static WaitForSecondsRealtime Wait(float seconds) => new WaitForSecondsRealtime(seconds);

        private void Key(Key key, bool down)
        {
            _keys.Set(key, down);
            _edges++;
            InputSystem.QueueStateEvent(_keyboard, _keys);
        }

        private void Button(MouseButton button, bool down)
        {
            // in the order of time, as a real mouse sends them: the Input System drops a report that is older than the last one
            double now = Time.realtimeSinceStartupAsDouble;
            Move(now);
            _sent = now;
            _mouseState = _mouseState.WithButton(button, down);
            _mouseState.delta = Vector2.zero;
            _edges++;
            InputSystem.QueueStateEvent(_mouse, _mouseState, now);
        }
    }
}
