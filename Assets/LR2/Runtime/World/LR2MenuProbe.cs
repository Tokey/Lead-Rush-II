using System.Collections;
using System.Collections.Generic;
using System.IO;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using LR2.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    /// <summary>
    /// B224, a check of the menus without a person: <c>-lr2MenuProbe</c> (with <c>-lr2Confirm -lr2AutoFocus</c>) plugs in a keyboard and a
    /// gamepad that do not exist and goes through the main menu, a short match with its pause menu, the way back and Quit. Every step
    /// logs "[LR2] MENU PROBE ok" or "FAIL"; <c>&lt;-lr2OutDir&gt;/menuprobe.txt</c> holds the same lines. Takes about a minute.
    /// </summary>
    public sealed class LR2MenuProbe : MonoBehaviour
    {
        private Keyboard _keyboard;
        private Gamepad _pad;
        private readonly List<string> _lines = new List<string>();
        private int _failed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (!LR2Edition.Research || !LR2RunFlags.HasFlag("-lr2MenuProbe") || FindAnyObjectByType<LR2MenuProbe>() != null) return;
            var go = new GameObject("[LR2 MenuProbe]");
            DontDestroyOnLoad(go);
            go.AddComponent<LR2MenuProbe>();
        }

        private static GameObject Held => EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        private static string HeldName => Held != null ? Held.name : "nothing";

        private void Check(bool ok, string what)
        {
            if (!ok) _failed++;
            string line = (ok ? "ok   " : "FAIL ") + what;
            _lines.Add(line);
            Debug.Log("[LR2] MENU PROBE " + line);
            string folder = LR2PresenterProbe.Arg("-lr2OutDir") ?? "Logs";
            Directory.CreateDirectory(folder);
            File.WriteAllLines(Path.Combine(folder, "menuprobe.txt"), _lines);
        }

        private IEnumerator Press(Key key)
        {
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(key));
            yield return new WaitForSecondsRealtime(0.1f);
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            yield return new WaitForSecondsRealtime(0.25f);
        }

        private IEnumerator Press(GamepadButton button)
        {
            InputSystem.QueueStateEvent(_pad, new GamepadState(button));
            yield return new WaitForSecondsRealtime(0.1f);
            InputSystem.QueueStateEvent(_pad, new GamepadState());
            yield return new WaitForSecondsRealtime(0.25f);
        }

        private IEnumerator Start()
        {
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            _keyboard = InputSystem.AddDevice<Keyboard>("LR2ProbeKeyboard");
            _pad = InputSystem.AddDevice<Gamepad>("LR2ProbeGamepad");
            yield return new WaitForSecondsRealtime(6f);

            // 1. the main menu
            var menu = FindAnyObjectByType<MainMenuController>();
            if (menu == null) { Check(false, "no main menu"); Application.Quit(1); yield break; }
            Check(Held != null && Held == menu.duelButton.gameObject, $"the main menu opens with its first tile focused ({HeldName})");
            var first = Held;
            yield return Press(Key.DownArrow);
            Check(Held != null && Held != first, $"down moves the focus on the first press ({HeldName})");
            Check(LR2MenuHints.Shown != null && LR2MenuHints.Shown.StartsWith("ARROWS") && !LR2MenuHints.Shown.Contains("BACK"), $"the line names the keys, without a way back ({LR2MenuHints.Shown})");
            LR2UIFocus.Select(menu.quitButton.gameObject);
            yield return Press(Key.Enter);
            Check(LR2Confirm.IsOpen && HeldName == "Button_Cancel", $"QUIT asks, with CANCEL focused ({HeldName})");
            yield return Press(Key.Escape);
            Check(!LR2Confirm.IsOpen && Held == menu.quitButton.gameObject, $"Escape closes the question, the focus is back on QUIT ({HeldName})");
            yield return Press(GamepadButton.South);
            Check(LR2Confirm.IsOpen, "south on QUIT asks as well");
            Check(LR2MenuHints.Shown != null && LR2MenuHints.Shown.Contains("B  BACK"), $"the line follows the gamepad and names the way back ({LR2MenuHints.Shown})");
            yield return Press(GamepadButton.South);
            Check(!LR2Confirm.IsOpen, "south on CANCEL closes the question");
            LR2UIFocus.Select(menu.settingsButton.gameObject);
            yield return Press(GamepadButton.South);
            yield return new WaitForSecondsRealtime(1.5f);
            Check(menu.settingsPanel.alpha > 0.5f && Held != null && Held.transform.IsChildOf(menu.settingsPanel.transform), $"SETTINGS opens with a tab focused ({HeldName})");
            yield return Press(GamepadButton.East);
            yield return new WaitForSecondsRealtime(1.5f);
            Check(menu.settingsPanel.alpha < 0.5f && Held != null && Held.transform.IsChildOf(menu.mainPanel.transform), $"east goes back to the main menu ({HeldName})");

            // 2. a match with four bots that hold still
            SkirmishSetup.Active = true;
            SkirmishSetup.PlayerSpectates = false;
            SkirmishSetup.BlindMode = false;
            SkirmishSetup.Mode = GameModeType.FreeForAll;
            SkirmishSetup.Bots.Clear();
            for (int i = 0; i < 2; i++) SkirmishSetup.Bots.Add(new SkirmishBot { team = TeamId.None, difficulty = 0 });
            var rules = ScriptableObject.CreateInstance<MatchSettings>();
            rules.mode = SkirmishSetup.Mode;
            rules.scoreLimit = 999;
            rules.timeLimitSeconds = 900f;
            rules.countdownSeconds = 1f;
            rules.spawnOrbs = false;
            LR2Session.PendingSettings = rules;
            yield return SceneManager.LoadSceneAsync("LR2_Saltworks");
            float until = Time.realtimeSinceStartup + 30f;
            while ((MatchManager.Instance == null || MatchManager.Instance.State != MatchState.Playing || Combatant.FindLocalPlayer() == null) && Time.realtimeSinceStartup < until) yield return null;
            var me = Combatant.FindLocalPlayer();
            var pause = FindAnyObjectByType<GameMenuController>();
            if (me == null || pause == null) { Check(false, "the match did not start"); Application.Quit(1); yield break; }
            foreach (var bot in FindObjectsByType<AI.BotController>()) bot.enabled = false;
            me.Health.SetInvulnerable(120f);
            LR2InputProbe.Driving = true;
            yield return new WaitForSeconds(7f);         // a younger match asks nothing

            var soldier = me.GetComponent<SoldierController>();
            float Rise(float from) => me.transform.position.y - from;
            float ground = me.transform.position.y, highest = 0f;
            InputSystem.QueueStateEvent(_pad, new GamepadState(GamepadButton.South));
            for (int i = 0; i < 40; i++) { yield return null; highest = Mathf.Max(highest, Rise(ground)); if (i == 5) InputSystem.QueueStateEvent(_pad, new GamepadState()); }
            Check(highest > 0.1f, $"south makes the soldier jump in play ({highest:0.00} m)");
            yield return new WaitForSeconds(1.2f);

            yield return Press(GamepadButton.Start);
            Check(pause.IsPaused && Held == pause.resumeButton.gameObject, $"Start pauses, RESUME is focused ({HeldName})");
            ground = me.transform.position.y; highest = 0f;
            InputSystem.QueueStateEvent(_pad, new GamepadState(GamepadButton.South));
            for (int i = 0; i < 40; i++) { yield return null; highest = Mathf.Max(highest, Rise(ground)); if (i == 5) InputSystem.QueueStateEvent(_pad, new GamepadState()); }
            Check(!pause.IsPaused && highest < 0.05f, $"south on RESUME goes on and does not jump ({highest:0.00} m)");
            Check(Held == null, $"no hidden button keeps the focus in play ({HeldName})");
            yield return new WaitForSeconds(0.5f);

            yield return Press(Key.Escape);
            Check(pause.IsPaused, "Escape pauses");
            foreach (var (button, name) in new[] { (pause.restartButton, "RESTART"), (pause.menuButton, "MAIN MENU"), (pause.quitButton, "QUIT") })
            {
                LR2UIFocus.Select(button.gameObject);
                yield return Press(Key.Enter);
                Check(LR2Confirm.IsOpen && Time.timeScale == 0f, $"{name} asks and the match stands still");
                yield return Press(Key.Escape);
                Check(!LR2Confirm.IsOpen && pause.IsPaused && Held == button.gameObject, $"Escape goes back to the pause menu, focus on {name} ({HeldName})");
            }
            yield return Press(GamepadButton.East);
            Check(!pause.IsPaused, "east leaves the pause menu");
            bool low = soldier.IsCrouching;
            Check(!low, "and does not crouch");

            // 3. the end of a match: a press in the first moment must not start it again
            var mm = MatchManager.Instance;
            mm.EndMatch();
            until = Time.realtimeSinceStartup + 15f;
            while (pause.endPanel.alpha < 0.9f && Time.realtimeSinceStartup < until) yield return null;
            yield return Press(GamepadButton.South);
            Check(MatchManager.Instance == mm && mm.State == MatchState.Ended, "south as the end screen opens does nothing");
            yield return new WaitForSecondsRealtime(1.2f);
            Check(Held == pause.endRestartButton.gameObject, $"then PLAY AGAIN is focused ({HeldName})");

            // 4. back to the menu and out
            LR2UIFocus.Select(pause.endMenuButton.gameObject);
            yield return Press(Key.Enter);
            until = Time.realtimeSinceStartup + 25f;
            while ((menu = FindAnyObjectByType<MainMenuController>()) == null && Time.realtimeSinceStartup < until) yield return null;
            LR2InputProbe.Driving = false;
            yield return new WaitForSecondsRealtime(5f);
            Check(menu != null, "MAIN MENU on the end screen leads to the main menu");
            Check(Held != null, $"with a tile focused ({HeldName})");
            if (menu != null)
            {
                LR2UIFocus.Select(menu.quitButton.gameObject);
                yield return Press(Key.Enter);
                yield return Press(Key.RightArrow);
                Check(HeldName == "Button_Accept", $"right goes to QUIT in the question ({HeldName})");
                Debug.Log($"[LR2] MENU PROBE done: {_failed} failed of {_lines.Count}, now QUIT closes the game");
                yield return Press(Key.Enter);
                yield return new WaitForSecondsRealtime(4f);
            }
            Check(false, "the game is still open after QUIT");
            Application.Quit(1);
        }
    }
}
