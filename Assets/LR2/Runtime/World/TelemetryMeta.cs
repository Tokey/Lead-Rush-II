using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Demo.Scripts.Runtime.AttachmentSystem;
using LR2.AI;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using LR2.Weapons;
using UnityEngine;
using UnityEngine.InputSystem;

namespace LR2.World
{
    /// <summary>
    /// Everything of a match's Meta_*.json that is not the recorder's own counting: which build and which launch, the settings, the
    /// devices, the rules, who played with what, and every switch that changes how the game behaves. Months later nobody can
    /// ask the PC again, so what is not written here is lost.
    /// Every method returns one JSON value, is for the main thread and never throws: a part that cannot be read becomes "{}" and
    /// is warned about once, so that a log is still saved.
    /// </summary>
    internal static class TelemetryMeta
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        private const BindingFlags Statics = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private const BindingFlags Instances = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private static readonly HashSet<string> s_warned = new HashSet<string>();
        private static readonly string s_launchId = Guid.NewGuid().ToString("N");   // one for as long as the game runs
        private static PropertyInfo[] s_settings;
        private static Dictionary<string, Type> s_types;

        // ------------------------------------------------------------------ build and launch

        [Serializable]
        private sealed class Stamp
        {
            public string commit = "";
            public string branch = "";
            public bool dirty = false;      // filled by JsonUtility
            public string diffHash = "";
            public int untracked = 0;
            public string ignoredCodeHash = "";   // bought packages that git does not hold
            public string builtUtc = "";
            public string guid = "";
            public string unity = "";
            public string edition = "";
            public string bundleVersion = "";
        }

        /// <summary>The stamp LR2BuildStamp put into the build, and what the running player says about itself.</summary>
        public static string BuildJson() => Safe("build", () =>
        {
            var text = Resources.Load<TextAsset>("LR2/LR2BuildStamp");
            var stamp = text != null ? JsonUtility.FromJson<Stamp>(text.text) : null;
            var o = Fields(stamp ?? new Stamp());
            o.Put("stamped", stamp != null)
             // in the editor the file is left over from the last player build and says nothing about the code that runs
             .Put("stampMatchesRunningCode", stamp != null && !Application.isEditor)
             .Put("runtimeEdition", LR2Edition.Name)
             .Put("version", Application.version)
             .Put("buildGuid", Application.buildGUID)
             .Put("isEditor", Application.isEditor)
             .Put("isBatchMode", Application.isBatchMode)
             .Put("developmentBuild", Debug.isDebugBuild)
             .Put("scriptingBackend", Backend())
             .Put("runtime", System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription);
            return o.ToString();
        });

        private static string Backend()
        {
#if ENABLE_IL2CPP
            return "IL2CPP";
#else
            return Type.GetType("Mono.Runtime") != null ? "Mono" : "CoreCLR";
#endif
        }

        /// <summary>Which start of the game this match belongs to, and whether a person or a script started it.</summary>
        public static string RunJson(int matchOrdinalInLaunch) => Safe("run", () =>
        {
            string reason = LR2RunFlags.AutomationReason;
            bool lr2Arguments = false;
            foreach (string a in Environment.GetCommandLineArgs())
                if (a.StartsWith("-lr2", StringComparison.OrdinalIgnoreCase)) lr2Arguments = true;
            return new Obj()
                .Put("launchId", s_launchId)
                .Put("matchOrdinalInLaunch", matchOrdinalInLaunch)
                .Put("secondsSinceLaunch", Math.Round(Time.realtimeSinceStartupAsDouble, 3))
                .Put("automationReason", reason)
                // plain: no script drives it and no -lr2 switch was given, so the game behaves as it was shipped
                .Put("plainLaunch", reason == null && !lr2Arguments)
                .ToString();
        });

        // ------------------------------------------------------------------ command line

        private const string Masked = "***";
        // a flag with such a name carries something that must not be written ("Key" with its capital, so that TokeyFit is no key)
        private static readonly Regex SecretName = new Regex(
            "(?i:keyfile|api[_-]?key|token|passw|pwd|secret|credential|serial|username|email|authorization|bearer|NetName|NetJoin)|Key|KEY$|[_-](?i:key)");
        // and such a value is a secret whatever flag it follows
        private static readonly Regex SecretValue = new Regex(
            "(?i:passw|token|secret|api[_-]?key|bearer)|^(gsk_|sk-|ghp_|github_pat_|xox[abp]-|AIza|eyJ)|^[0-9a-fA-F]{32,}$" +
            "|^(?=.*[a-z])(?=.*[A-Z])(?=.*[0-9])[A-Za-z0-9_+=-]{40,}$");

        /// <summary>The command line as an array, with keys and passwords masked and the user's folder not named.</summary>
        public static string CommandLineJson() => Safe("commandLine", () =>
        {
            var args = Environment.GetCommandLineArgs();
            var list = new List<string>(args.Length);
            bool maskNext = false;
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i] ?? "";
                if (a.Length > 1 && a[0] == '-')
                {
                    maskNext = SecretName.IsMatch(a);
                    int equals = a.IndexOf('=');
                    if (equals > 0 && (maskNext || SecretValue.IsMatch(a.Substring(equals + 1))))
                    {
                        a = a.Substring(0, equals + 1) + Masked;
                        maskNext = false;
                    }
                }
                else
                {
                    if (maskNext || (i > 0 && SecretValue.IsMatch(a))) a = Masked;   // argument 0 is the program
                    maskNext = false;
                }
                list.Add(Quote(Scrub(a)));
            }
            return Join(list);
        });

        /// <summary>No user name, machine name or home folder in text that may be handed on with the log.</summary>
        private static string Scrub(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!string.IsNullOrEmpty(home))
            {
                var parts = home.Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < parts.Length; i++) parts[i] = Regex.Escape(parts[i]);
                s = Regex.Replace(s, string.Join(@"[\\/]+", parts) + "(?![A-Za-z0-9_])", "%USERPROFILE%", RegexOptions.IgnoreCase);
            }
            s = ScrubWord(s, Environment.UserName, "%USERNAME%");
            return ScrubWord(s, Environment.MachineName, "%COMPUTERNAME%");
        }

        private static string ScrubWord(string s, string word, string with) =>
            string.IsNullOrEmpty(word) || word.Length < 3 ? s
                : Regex.Replace(s, "(?<![A-Za-z0-9%])" + Regex.Escape(word) + "(?![A-Za-z0-9%])", with, RegexOptions.IgnoreCase);

        // ------------------------------------------------------------------ player settings

        private static PropertyInfo[] Settings()
        {
            if (s_settings != null) return s_settings;
            var list = new List<PropertyInfo>();
            foreach (var p in typeof(LR2Settings).GetProperties(BindingFlags.Public | BindingFlags.Static))
            {
                var t = p.PropertyType;
                if (!p.CanRead || p.GetGetMethod() == null || p.GetIndexParameters().Length > 0) continue;
                if (!(t.IsPrimitive || t.IsEnum || t == typeof(string))) continue;
                if (p.Name == nameof(LR2Settings.PlayerName) || SecretName.IsMatch(p.Name)) continue;
                list.Add(p);
            }
            list.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
            return s_settings = list.ToArray();
        }

        /// <summary>Every setting of LR2Settings by name, as text, without the player's name. Empty when nothing could be read.</summary>
        public static Dictionary<string, string> SettingsSnapshot()
        {
            var snapshot = new Dictionary<string, string>();
            try
            {
                foreach (var p in Settings())
                {
                    try
                    {
                        object v = p.GetValue(null);
                        snapshot[p.Name] = v switch
                        {
                            null => "",
                            bool b => b ? "true" : "false",
                            float f => f.ToString("R", Inv),
                            double d => d.ToString("R", Inv),
                            string s => Scrub(s),
                            _ => Convert.ToString(v, Inv)
                        };
                    }
                    catch (Exception e) { Warn("setting " + p.Name, e); }
                }
            }
            catch (Exception e) { Warn("settings", e); }
            return snapshot;
        }

        /// <summary>A snapshot as a JSON object; numbers and switches keep their type.</summary>
        public static string SettingsJson(Dictionary<string, string> settings) => Safe("settings", () =>
        {
            var o = new Obj();
            if (settings == null) return o.ToString();
            var types = new Dictionary<string, Type>();
            foreach (var p in Settings()) types[p.Name] = p.PropertyType;
            foreach (var kv in settings)
            {
                types.TryGetValue(kv.Key, out var t);
                if (t == typeof(bool) && (kv.Value == "true" || kv.Value == "false")) o.Raw(kv.Key, kv.Value);
                else if (t != null && t.IsPrimitive && t != typeof(bool) && t != typeof(char))
                    o.Raw(kv.Key, double.TryParse(kv.Value, NumberStyles.Float, Inv, out double d) && !double.IsNaN(d) && !double.IsInfinity(d) ? kv.Value : "null");
                else o.Put(kv.Key, kv.Value);
            }
            return o.ToString();
        });

        /// <summary>The settings that are not the same in two snapshots.</summary>
        public static List<(string name, string from, string to)> SettingsDiff(Dictionary<string, string> before, Dictionary<string, string> after)
        {
            var changes = new List<(string name, string from, string to)>();
            if (before == null || after == null) return changes;
            foreach (var kv in after)
                if (!before.TryGetValue(kv.Key, out string old) || old != kv.Value) changes.Add((kv.Key, old ?? "", kv.Value));
            foreach (var kv in before)
                if (!after.ContainsKey(kv.Key)) changes.Add((kv.Key, kv.Value, ""));
            return changes;
        }

        // ------------------------------------------------------------------ input, sound, picture

        /// <summary>What turns mouse counts into degrees, which keys do what, and which devices they are.</summary>
        public static string InputJson() => Safe("input", () =>
        {
            var local = Combatant.FindLocalPlayer();
            var soldier = local != null ? local.GetComponent<SoldierController>() : null;
            var source = local != null ? local.GetComponent<PlayerInputSource>() : null;
            var o = new Obj()
                .Put("degreesPerCount", source != null ? (object)source.DegreesPerCountBase : null)
                .Put("mouseSensitivity", LR2Settings.MouseSensitivity)
                .Put("adsSensitivityMult", LR2Settings.AdsSensitivityMultiplier)
                .Put("invertY", LR2Settings.InvertY)
                // the prefab's own switches are part of these (no local soldier: the settings alone)
                .Put("toggleAim", source != null ? source.EffectiveToggleAim : LR2Settings.ToggleAim)
                .Put("toggleSprint", source != null ? source.EffectiveToggleSprint : LR2Settings.ToggleSprint)
                .Put("autoSprint", source != null ? source.EffectiveAutoSprint : LR2Settings.AutoSprint);

            var keys = new Obj();
            var pad = new Obj();
            foreach (var action in LR2Bindings.Actions)
            {
                string onKeys = "", onPad = "";
                foreach (var binding in action.bindings)
                {
                    string path = binding.effectivePath;
                    if (string.IsNullOrEmpty(path)) continue;
                    if (path.StartsWith("<Gamepad>", StringComparison.Ordinal)) onPad += (onPad.Length > 0 ? "|" : "") + path;
                    else onKeys += (onKeys.Length > 0 ? "|" : "") + path;
                }
                if (onKeys.Length > 0) keys.Put(action.name, onKeys);
                if (onPad.Length > 0) pad.Put(action.name, onPad);
            }
            o.Raw("bindings", keys.ToString()).Raw("padBindings", pad.ToString());

            // what the soldier really listens to: the list above also has menu actions, and not every path of it is taken over
            if (source != null)
            {
                var game = new Dictionary<string, List<string>>();
                void Listen(string name, string path)
                {
                    if (!game.TryGetValue(name, out var paths)) game[name] = paths = new List<string>();
                    paths.Add(path);
                }
                foreach (var (name, action) in source.NamedActions())
                    foreach (var binding in action.bindings)
                        if (!binding.isComposite && !string.IsNullOrEmpty(binding.effectivePath))
                            Listen(binding.isPartOfComposite ? name + "." + binding.name : name, binding.effectivePath);
                Listen("Grenade", "<Keyboard>/leftAlt");   // B334: read straight from the keyboard, so no action holds it
                o.Put("gameBindings", game);
            }

            var keyboard = Keyboard.current;
            o.Put("mouse", Device(Mouse.current))
             .Put("keyboard", Device(keyboard))
             .Put("keyboardLayout", keyboard != null ? keyboard.keyboardLayout : null)
             .Put("gamepad", Device(Gamepad.current))
             .Put("lookPath", "Input System mouse delta in raw device counts: no acceleration and no smoothing, the Windows pointer speed " +
                              "does not apply. Degrees turned = counts * look_deg_per_count of the row. The settings in this block are those at " +
                              "the save, settingsStart and settingsChanged hold the ones before. A gamepad stick adds on top.");

            var optics = new Dictionary<string, float> { { "Iron", 1f } };
            if (soldier != null)
                foreach (var item in soldier.Items)
                {
                    if (!(item is LR2Firearm gun)) continue;
                    foreach (var scope in gun.GetComponentsInChildren<ScopeAttachment>(true))
                    {
                        // the same sight can be set differently on another gun
                        string name = scope.name;
                        if (optics.TryGetValue(name, out float other) && !Mathf.Approximately(other, scope.sensitivityMultiplier))
                            name += " (" + gun.DisplayName + ")";
                        optics[name] = scope.sensitivityMultiplier;
                    }
                }
            o.Put("opticSensitivity", optics)
             .Put("pointAimSensitivity", 0.92f);   // the number in LR2Firearm.UpdateFieldOfView
            return o.ToString();
        });

        private static string Device(InputDevice device)
        {
            if (device == null) return null;
            var parts = new List<string>(3);
            foreach (string s in new[] { device.description.manufacturer, device.description.product, device.displayName })
                if (!string.IsNullOrEmpty(s) && !parts.Contains(s)) parts.Add(s);
            return Scrub(string.Join(" / ", parts));
        }

        public static string AudioJson() => Safe("audio", () =>
        {
            var config = AudioSettings.GetConfiguration();
            return new Obj()
                .Put("listenerVolume", AudioListener.volume)
                .Put("master", LR2Settings.MasterVolume)
                .Put("sfx", LR2Settings.SfxVolume)
                .Put("music", LR2Settings.MusicVolume)
                .Put("ui", LR2Settings.UiVolume)
                .Put("mutedForRun", LR2Settings.MuteForRun)
                .Put("speakerMode", config.speakerMode)
                .Put("sampleRate", config.sampleRate)
                .Put("dspBufferSize", config.dspBufferSize)
                .Put("masterLimiter", LR2.Audio.LR2MasterLimiter.IsActive)
                .ToString();
        });

        public static string DisplayJson() => Safe("display", () =>
        {
            var current = Screen.currentResolution;
            var main = Display.main;
            return new Obj()
                .Put("width", Screen.width)
                .Put("height", Screen.height)
                .Put("aspect", Screen.height > 0 ? Screen.width / (float)Screen.height : 0f)
                .Put("fullScreenMode", Screen.fullScreenMode)
                .Put("refreshHz", current.refreshRateRatio.value)
                .Put("vSyncCount", QualitySettings.vSyncCount)
                .Put("targetFrameRate", Application.targetFrameRate)
                .Put("nativeWidth", main.systemWidth)
                .Put("nativeHeight", main.systemHeight)
                .Put("hdrActive", LR2HdrOutput.Active)
                .Put("maxQueuedFrames", QualitySettings.maxQueuedFrames)
                .Put("dpi", Screen.dpi)
                .ToString();
        });

        // ------------------------------------------------------------------ rules and result

        /// <summary>Every rule the match runs with, and who is on which side of it.</summary>
        public static string RulesJson() => Safe("rules", () =>
        {
            var mm = MatchManager.Instance;
            var settings = mm != null ? mm.Settings : null;
            var o = settings != null ? Fields(settings) : new Obj();
            bool skirmish = SkirmishSetup.Active;
            bool experiment = ExperimentSessionRunner.IsSessionActive;
            var net = MatchManager.NetRole != MatchManager.NetMatchRole.Off ? LR2.Net.NetLog.Current : null;    // there the lobby counts, not this PC's menu
            if (settings != null) o.Put("effectiveBotTeamAlignment", settings.EffectiveBotTeamAlignment);
            if (mm != null)
                o.Put("isTeamMode", mm.IsTeamMode)
                 .Put("suddenDeathSeconds", Read(typeof(MatchManager), mm, "suddenDeathSeconds"));
            int difficulty = LR2Settings.BotDifficulty, teamMode = LR2Settings.BotTeamMode;
            o.Put("map", UnityEngine.SceneManagement.SceneManager.GetActiveScene().name)
             .Put("netRole", MatchManager.NetRole)
             .Put("session", MatchManager.NetRole != MatchManager.NetMatchRole.Off ? "network" : TuringTestRunner.IsSessionActive ? "turing" : experiment ? "experiment" : skirmish ? "skirmish" : "quickplay")
             .Put("playerTeam", mm != null && mm.LocalPlayer != null ? (object)mm.LocalPlayer.Team : null)
             .Put("spectating", skirmish && SkirmishSetup.PlayerSpectates)
             .Put("blind", net != null ? net.Blind : SkirmishSetup.BlindMode || TuringTestRunner.IsBlindActive)
             // where the bots come from: the players of the network match (net.players), the lobby's own list, or the numbers of the
             // rules (friendlyBots, enemyBots) and these settings
             .Put("botsFrom", net != null ? "network" : skirmish ? "skirmishBots" : "settings");
            if (skirmish) o.Put("skirmishBots", SkirmishSetup.Bots);
            else if (net == null)
                o.Put("botDifficulty", difficulty)
                 .Put("botDifficultyName", Name(SkirmishSetup.DifficultyNames, difficulty))
                 .Put("botTeamMode", teamMode)
                 .Put("botTeamModeName", Name(LR2Session.BotTeamModeLabels, teamMode));
            if (experiment) o.Put("plainWorld", ExperimentSessionRunner.PlainWorld).Put("experimentMatch", ExperimentSessionRunner.CurrentMatchSpec);
            string close = CloseMatch.MetaJson();      // 12-23: what the adaptive rule did, every two seconds
            if (close != null) o.Raw("adaptiveRule", close);
            return o.ToString();
        });

        private static string Name(string[] names, int i) => i >= 0 && i < names.Length ? names[i] : null;

        /// <summary>How the match came out. Winner fields are empty when it did not come to an end.</summary>
        public static string ResultJson(string endReason) => Safe("result", () =>
        {
            var o = new Obj().Put("endReason", endReason ?? "");
            var mm = MatchManager.Instance;
            if (mm == null) return o.ToString();
            bool ended = mm.State == MatchState.Ended;
            var scores = new Obj();
            foreach (var team in mm.TeamsInPlay) scores.Put(team.ToString(), mm.GetTeamScore(team));
            o.Put("ended", ended)
             .Put("teamMode", mm.IsTeamMode)
             .Put("winnerTeam", ended && mm.IsTeamMode && !mm.IsDraw ? (object)mm.WinnerTeam : null)
             .Put("winnerName", ended && !mm.IsTeamMode && !mm.IsDraw && mm.WinnerCombatant != null ? mm.WinnerCombatant.DisplayName : null)
             .Put("draw", ended ? (object)mm.IsDraw : null)
             .Put("localPlayerWon", ended ? (object)mm.LocalPlayerWon : null)
             .Put("suddenDeath", mm.IsSuddenDeath)
             .Put("playingSeconds", mm.ElapsedPlayingSeconds)
             .Put("timeRemaining", mm.TimeRemaining)
             .Raw("teamScores", scores.ToString());
            return o.ToString();
        });

        // ------------------------------------------------------------------ soldiers and guns

        /// <summary>One entry per participant: who it is, what drives it and what it carries.</summary>
        public static string ActorsJson(IReadOnlyList<(int id, Combatant c)> actors) => Safe("actors", () =>
        {
            var list = new List<string>();
            if (actors != null)
                foreach (var (id, c) in actors)
                {
                    try { list.Add(Actor(id, c)); }
                    catch (Exception e)
                    {
                        Warn("actor", e);
                        list.Add(new Obj().Put("id", id).ToString());
                    }
                }
            return Join(list);
        });

        private static string Actor(int id, Combatant c)
        {
            var o = new Obj().Put("id", id);
            if (c == null) return o.ToString();
            var soldier = c.GetComponent<SoldierController>();
            var bot = c.IsHumanControlled ? null : c.GetComponent<BotController>();
            LR2Firearm primary = null, secondary = null;
            if (soldier != null)
                foreach (var item in soldier.Items)
                {
                    if (!(item is LR2Firearm gun)) continue;
                    if (primary == null) primary = gun;
                    else if (secondary == null) secondary = gun;
                }
            return o
                .Put("name", c.DisplayName)
                .Put("isHuman", c.IsHumanControlled)
                .Put("team", c.Team)
                .Put("archetype", bot != null ? (object)bot.Archetype : null)
                // the lobby gives every bot a subtype, only these two archetypes play by it
                .Put("subtype", bot != null && (bot.Archetype == BotArchetype.HumanLike || bot.Archetype == BotArchetype.HumanFitted) ? (object)bot.HumanSubtype : null)
                .Put("tier", bot != null ? (object)bot.TierIndex : null)
                .Put("adaptive", bot != null && bot.IsAdaptiveMode)
                .Put("continuousTier", bot != null ? (object)bot.DifficultyTier : null)
                .Put("primary", primary != null ? primary.DisplayName : null)
                .Put("secondary", secondary != null ? secondary.DisplayName : null)
                // the sight as the Ticks column "optic" names it
                .Put("optic", primary == null ? null : primary.ActiveScope != null ? primary.ActiveScope.name : "Iron")
                .Put("suppressed", primary != null && primary.IsSuppressed)
                .Put("secondarySuppressed", secondary != null && secondary.SuppressedWhenDrawn)   // it may still be in its holster
                .ToString();
        }

        /// <summary>Every number of every gun that somebody carries, so that a later change of balance can be seen.</summary>
        public static string WeaponsJson(IReadOnlyList<(int id, Combatant c)> actors) => Safe("weapons", () =>
        {
            var order = new List<WeaponDefinition>();
            var users = new Dictionary<WeaponDefinition, List<int>>();
            if (actors != null)
                foreach (var (id, c) in actors)
                {
                    var soldier = c != null ? c.GetComponent<SoldierController>() : null;
                    if (soldier == null) continue;
                    foreach (var item in soldier.Items)
                    {
                        if (!(item is LR2Firearm gun) || gun.Definition == null) continue;
                        if (!users.TryGetValue(gun.Definition, out var ids))
                        {
                            users[gun.Definition] = ids = new List<int>();
                            order.Add(gun.Definition);
                        }
                        if (!ids.Contains(id)) ids.Add(id);
                    }
                }
            var list = new List<string>(order.Count);
            foreach (var definition in order)
                list.Add(Fields(definition).Put("asset", definition.name).Put("users", users[definition]).ToString());
            return Join(list);
        });

        // ------------------------------------------------------------------ bots' behaviour file, weather

        /// <summary>The fitted behaviour the human-like bots play with: the file lies next to the game, outside the build.</summary>
        public static string BotProfileJson() => Safe("botProfile", () =>
        {
            var loaded = HumanBehaviorProfileLoader.Current;
            // the loader's own order; the names say where without naming anybody's folders
            var places = new[]
            {
                (path: HumanBehaviorProfileLoader.DataFitPath, label: "Profiles/human_behavior_fit.json"),
                (path: HumanBehaviorProfileLoader.PlayerFitPath, label: "<persistentData>/LR2_Experiments/human_behavior_fit.json"),
                (path: HumanBehaviorProfileLoader.EditorFitPath, label: "<project>/Logs/LR2_Experiments/human_behavior_fit.json")
            };
            string file = "built-in", sha256 = null, onDisk = null;
            foreach (var (path, label) in places)
            {
                if (!File.Exists(path)) continue;
                try
                {
                    byte[] bytes = File.ReadAllBytes(path);
                    string json = File.ReadAllText(path);
                    if (string.IsNullOrWhiteSpace(json) || JsonUtility.FromJson<HumanBehaviorProfile>(json) == null) continue;
                    using (var sha = SHA256.Create())
                        sha256 = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
                    file = label;
                    onDisk = json;
                    break;
                }
                catch (Exception) { }   // the loader passes over a broken file too
            }
            return new Obj()
                .Put("file", file)
                .Put("sha256", sha256)
                .Put("sourceSession", loaded.sourceSession)
                .Put("fittedAtUtc", loaded.fittedAtUtc)
                .Put("humanSamplesUsed", loaded.humanSamplesUsed)
                // false: the file was changed after the game had read it, so the hash is not of what the bots use. The texts are compared
                // and not the numbers, because the loader brings some of them into their limits
                .Put("matchesLoaded", onDisk == HumanBehaviorProfileLoader.LoadedText)
                .Raw("values", Fields(loaded).ToString())
                .ToString();
        });

        /// <summary>The numbers each bot of the match really played with: its skill level, and its behaviour profile when that is not the fitted one.</summary>
        public static string BotNumbersJson(IReadOnlyList<(int id, Combatant c)> actors) => Safe("botNumbers", () =>
        {
            var numbers = new List<object>();
            var ids = new Dictionary<object, List<int>>();
            if (actors != null)
                foreach (var (id, c) in actors)
                {
                    var bot = c != null && !c.IsHumanControlled ? c.GetComponent<BotController>() : null;
                    if (bot == null) continue;
                    foreach (object o in new object[] { bot.ActiveDifficulty, bot.ActiveProfile })
                    {
                        if (o == null || o is UnityEngine.Object u && u == null) continue;
                        if (!ids.TryGetValue(o, out var list)) { ids[o] = list = new List<int>(); numbers.Add(o); }
                        list.Add(id);
                    }
                }
            var levels = new List<string>();
            var profiles = new List<string>();
            foreach (object o in numbers)
            {
                bool fitted = ReferenceEquals(o, HumanBehaviorProfileLoader.Current);
                var entry = new Obj().Put("actors", ids[o]);
                if (o is BotDifficulty level) levels.Add(entry.Put("asset", level.name).Raw("values", Fields(level).ToString()).ToString());
                else profiles.Add(entry.Raw("values", fitted ? "\"botProfile\"" : Fields(o).ToString()).ToString());
            }
            return new Obj().Raw("levels", Join(levels)).Raw("profiles", Join(profiles)).ToString();
        });

        /// <summary>The weather's plan for this map and where it stands now.</summary>
        public static string WeatherJson() => Safe("weather", () =>
        {
            var weather = WeatherSystem.Instance;
            var o = new Obj().Put("present", weather != null);
            if (weather == null) return o.ToString();
            object Now(string member) => Read(typeof(WeatherSystem), weather, member);
            return o
                .Put("scene", weather.gameObject.scene.name)
                .Put("preset", weather.CurrentName)
                .Put("kind", weather.ActiveWeatherKind)
                .Put("presetIndex", Now("_to"))
                .Put("fromIndex", Now("_from"))
                .Put("blend", Now("_blend"))
                .Put("startPresetIndex", Now("_startPreset"))
                .Put("dynamicCycle", weather.dynamicCycle)
                .Put("randomStart", weather.randomStart)
                .Put("holdTime", weather.holdTime)
                .Put("transitionTime", weather.transitionTime)
                .Put("forced", Now("_forced"))
                .Put("newLook", Read(typeof(WeatherSystem), null, "s_newLook"))
                .Put("darkMap", Now("_darkMap"))
                .Put("dark", Now("_dark"))
                .Put("gold", Now("_gold"))
                .Put("night", WeatherSystem.Night)
                .Put("wind", WeatherSystem.Wind)
                .Put("rain", weather.EffectiveRain)
                .Put("wetness", weather.Wetness)
                .Put("stormDeep", weather.StormDeep)
                .Put("arc", Now("_arc"))
                .Put("presets", weather.presets)
                .ToString();
        });

        // ------------------------------------------------------------------ switches

        // every other on/off switch, as "class.member"; read by name because most are private to their class
        private static readonly string[] Switches =
        {
            "SoldierController.DeathEyes", "SoldierController.ItemFeedbackReset", "SoldierController.PerSoldierIkMotions",
            "BotController.LegacyAim", "BotPerception.LiveSenses",
            "LR2Firearm.StartBare", "LR2Firearm.SidearmStartsSuppressed", "LR2Firearm.GunPull", "LR2Firearm.s_linearReloadEnd",
            "LR2SightMarks.Enabled", "LR2ScopeView.Enabled", "LR2SightMirror.Enabled",
            "LR2Blast.Enabled", "LR2BlastScorch.Enabled", "LR2FireKit.Enabled", "LR2FireKit.SmallHeat", "LR2BreakSounds.Enabled", "LR2GunLightPickup.Enabled", "LR2LensStreak.Enabled",
            "LR2ShooterGlow.Enabled", "LR2ShutterSkew.Enabled", "GunBloodFX.GunDropsEnabled", "GunBloodFX.ClothOn", "GunBloodFX.RunoffOn",
            "LR2Bokeh.Enabled", "LR2ClothWind.Enabled", "LR2CoverWear.Enabled", "LR2FillLights.Enabled", "LR2LensRain.Enabled",
            "LR2Levolution.Enabled", "LR2LevoStrike.Wanted", "LR2LingerSmoke.Enabled", "LR2DustSim.Enabled",
            "LR2ModularDumpster.Enabled", "LR2NeuralLook.Enabled", "LR2Puddles.Enabled", "LR2QuayRailing.Enabled",
            "LR2RainImpacts.Enabled", "LR2RangeShelters.Enabled", "LR2RangeWeather.Enabled", "LR2ShortCircuit.Enabled",
            "LR2SoldierRim.Enabled", "LR2SoldierRim.Strength",
            "LR2SoldierWet.Enabled", "LR2SunShafts.Enabled", "LR2TacticalGlows.Enabled", "LR2Vista.Enabled",
            "KillcamDirector.ViewTrackOn", "KillcamDirector.GrenadeCamOn", "SoldierMarkings.Enabled", "RetargetProxy.FlipGuardEnabled",
            "LR2PsoCache.WarmEnabled", "LR2HitchLog.On", "LR2RayTracingController.RasterLookOff",
            "LR2RayTracingController.DxrActive", "LR2NeuralRendering.Enabled", "LR2NeuralRendering.Available",
            "LR2Anim.Legs", "LR2Anim.CameraBeat", "LR2Anim.GunWeight", "LR2GunAtWall.Enabled",
            "LR2Anim.MoveFlow", "LR2Anim.ReadyPose", "LR2Anim.WallBlock", "LR2Anim.Bumps", "LR2Anim.Stairs", "LR2Anim.SmoothSlide", "LR2Anim.Falls", "LR2Anim.EyeWall"
        };

        /// <summary>The switches that change how guns, bodies, walls, bullets and bots behave, and the picture around them.</summary>
        public static string GunplayJson() => Safe("gunplay", () =>
        {
            bool automated = LR2RunFlags.IsAutomatedRun;
            // the launch's own switches: the game's properties also say "off" for the moment a kill cam or a replay plays.
            // In a network match the walls break for everybody or for nobody (NetWorld), whichever PC spends the hits
            bool shotHoles = LR2.Net.NetGame.Instance != null ? NetWorld.On : WallBreach.Enabled && !Flag("-lr2NoShotHoles");
            bool collapse = shotHoles && !Flag("-lr2NoCollapse") && (NetWorld.On || !automated || Flag("-lr2Collapse"));

            var modes = new List<string>();
            foreach (var c in Combatant.All)
            {
                var soldier = c != null ? c.GetComponent<SoldierController>() : null;
                if (soldier == null) continue;
                foreach (var item in soldier.Items)
                    if (item is LR2Firearm gun && !modes.Contains(gun.NetMode.ToString())) modes.Add(gun.NetMode.ToString());
            }

            var switches = new Obj()
                .Put("WallBreach.ShotHolesOn", shotHoles)
                .Put("CellWall.CollapseOn", collapse)
                .Put("CellWall.ChunksOn", collapse && !Flag("-lr2NoWallChunks"))
                .Put("CellWall.BricksOn", CellWall.BricksOn)
                .Put("LR2BrickFall.DebrisHurts", LR2BrickFall.DebrisHurts)
                // these are decided inside methods; the same conditions as there
                .Put("LR2Firearm.Riser", !Flag("-lr2NoRiser") && (!automated || Flag("-lr2Riser")))
                .Put("LR2Firearm.RailMesh", !Flag("-lr2NoRailMesh"))
                .Put("LR2Firearm.ForceSuppressor", Flag("-lr2Suppressor"))
                .Put("LR2Firearm.RecoilFit", !Flag("-lr2NoRecoilFit"))
                .Put("LR2Firearm.HandShift", !Flag("-lr2NoHandShift") && (!automated || Flag("-lr2HandShift")))
                .Put("LR2Lamp.Lamps", NetWorld.On || !Flag("-lr2NoLamps") && (!automated || Flag("-lr2Look")));
            foreach (string s in Switches)
            {
                int dot = s.IndexOf('.');
                var type = TypeNamed(s.Substring(0, dot));
                if (type == null) Warn(s, "no such class (renamed?)");
                switches.Put(s, type != null ? Read(type, null, s.Substring(dot + 1)) : null);
            }

            return new Obj()
                // the nine keys of schema 6
                .Put("recoilV2", LR2RecoilKickMotion.Enabled)
                .Put("bodyMotion", LR2BodyMotion.Enabled)
                .Put("shotVariety", LR2ShotVariety.Enabled)
                .Put("shotFromSeenSight", Read(typeof(SoldierController), null, "ShotFromSeenSight"))
                .Put("bulletDrop", BulletPath.Enabled)
                .Put("wallBreach", WallBreach.Enabled)
                .Put("wallCollapse", collapse)
                // which way walls break (squares 1, facets of the material 2 and up); the cells in WALL_CELLS belong to this shape
                .Put("wallShapeVersion", CellWall.JaggedOn ? CellWall.ShapeVersion : 1)
                // railings that bend and break: the version of their shapes, 0 off (a replay reckons them again from SHOT and the blasts)
                .Put("bentMetal", LR2BentMetal.InForce)
                // the part of the map behind the old edge where a missile hit: 0 the old edge, else the version of the part
                .Put("blastSite", LR2SiteGate.InForce)
                .Put("detail", Detail.LR2Detail.InForce)      // drawn detail of the map: its version, 0 off
                .Put("breakHull", LR2.FX.LR2BreakHull.Enabled)
                .Put("grenadeProps", Read(typeof(LR2Grenade), null, "HitsProps"))
                // share of a hit's push that the player's own view and body take
                .Put("playerAimPunch", Read(typeof(SoldierController), null, "PlayerAimPunch"))
                .Put("playerPush", Read(typeof(LR2BodyMotion), null, "PlayerPush"))
                .Put("netGame", LR2.Net.NetGame.Instance != null)
                .Put("netGunModes", modes)
                .Put("netConcealEffects", LR2Firearm.NetConcealEffects)
                .Put("netAssistForAi", LR2.Net.NetGame.AssistForAi)
                .Raw("switches", switches.ToString())
                .ToString();
        });

        private static bool Flag(string flag) => LR2RunFlags.HasFlag(flag);

        // ------------------------------------------------------------------ frame presenter

        /// <summary>
        /// The player sees the presenter's pictures, not only the rendered ones, and its numbers move during a match. The recorder
        /// calls <see cref="Sample"/> about once a second and hands the tally to <see cref="PresenterJson"/> for the averages.
        /// </summary>
        public struct PresenterTally
        {
            private int _samples, _showing;
            private double _shownFps, _renderedFps, _inputMs, _mouseMs;
            private long _shown, _late, _shownBefore, _lateBefore;
            internal bool Seen => _showing > 0;

            public void Sample()
            {
                var stats = LR2FramePresenter.Stats;
                // its counters run on over RESTART and PLAY AGAIN: only what came since the sample before is of this match.
                // A smaller number is that of a presenter started anew
                if (_samples > 0)
                {
                    bool anew = stats.shown < _shownBefore || stats.late < _lateBefore;
                    _shown += anew ? stats.shown : stats.shown - _shownBefore;
                    _late += anew ? stats.late : stats.late - _lateBefore;
                }
                _shownBefore = stats.shown;
                _lateBefore = stats.late;
                _samples++;
                if (!LR2FramePresenter.IsShowing) return;
                _showing++;
                _shownFps += stats.shownFps;
                _renderedFps += stats.renderedFps;
                _inputMs += stats.inputToDisplayMs;
                _mouseMs += stats.mouseToDisplayMs;
            }

            internal string Json()
            {
                var o = new Obj().Put("samples", _samples).Put("showingShare", _samples > 0 ? (object)((double)_showing / _samples) : null)
                    .Put("shown", _shown).Put("late", _late);
                if (_showing > 0)
                    o.Put("shownFps", _shownFps / _showing)
                     .Put("renderedFps", _renderedFps / _showing)
                     .Put("inputToDisplayMs", _inputMs / _showing)
                     .Put("mouseToDisplayMs", _mouseMs / _showing);
                return o.ToString();
            }
        }

        public static string PresenterJson(PresenterTally tally = default) => Safe("presenter", () =>
        {
            var presenter = LR2FramePresenter.Instance;
            bool showing = LR2FramePresenter.IsShowing;
            var stats = showing ? LR2FramePresenter.Stats : LR2FramePresenter.Last;   // Last: from a match while it ran
            bool numbers = stats.shownFps > 0 && (showing || tally.Seen);   // Last is not cleared between matches
            var o = new Obj()
                .Put("available", LR2PresentNative.Ready)
                .Put("showing", showing)
                .Put("factor", showing ? Read(typeof(LR2FramePresenter), presenter, "_factor") : 1)
                .Put("warp", showing && Equals(Read(typeof(LR2FramePresenter), presenter, "_warpOn"), 1))
                .Put("wantedFactor", LR2FramePresenter.WantedFactor)
                .Put("wantedWarp", LR2FramePresenter.WantedWarp)
                .Put("shownFps", numbers ? (object)stats.shownFps : null)
                .Put("renderedFps", numbers ? (object)stats.renderedFps : null)
                .Put("inputToDisplayMs", numbers ? (object)stats.inputToDisplayMs : null)
                .Put("mouseToDisplayMs", numbers ? (object)stats.mouseToDisplayMs : null)
                // counted since the presenter was started, those of this match alone are in "match"
                .Put("shown", numbers ? (object)stats.shown : null)
                .Put("late", numbers ? (object)stats.late : null)
                .Put("reflexMode", LR2Latency.ActiveMode);
            if (LR2Latency.ActiveMode > 0 && LR2PresentNative.LR2P_ReflexLatency(out double latency, out double card, out int _) > 0)
                o.Put("reflexInputToRenderEndMs", latency).Put("reflexGpuMs", card);
            return o.Raw("match", tally.Json()).ToString();
        });

        // ------------------------------------------------------------------ JSON

        /// <summary>A text as the inside of a JSON string (without the quotes around it).</summary>
        public static string Escape(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var b = new StringBuilder(s.Length + 8);
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': b.Append("\\\""); break;
                    case '\\': b.Append("\\\\"); break;
                    case '\n': b.Append("\\n"); break;
                    case '\r': b.Append("\\r"); break;
                    case '\t': b.Append("\\t"); break;
                    default:
                        if (c < ' ' || c == '\u2028' || c == '\u2029') b.Append("\\u").Append(((int)c).ToString("x4", Inv));
                        else b.Append(c);
                        break;
                }
            }
            return b.ToString();
        }

        private static string Quote(string s) => s == null ? "null" : "\"" + Escape(s) + "\"";

        // JSON has no NaN and no infinity
        private static string Num(float v) => float.IsNaN(v) || float.IsInfinity(v) ? "null" : v.ToString("R", Inv);
        private static string Num(double v) => double.IsNaN(v) || double.IsInfinity(v) ? "null" : v.ToString("R", Inv);

        private static string Join(List<string> items) => "[" + string.Join(",", items) + "]";

        private static string Value(object value, int depth)
        {
            switch (value)
            {
                case null: return "null";
                case bool b: return b ? "true" : "false";
                case string s: return Quote(s);
                case char c: return Quote(c.ToString());
                case float f: return Num(f);
                case double d: return Num(d);
                case Enum e: return Quote(e.ToString());
                case UnityEngine.Object o: return o != null ? Quote(o.name) : "null";   // before lists: a Transform is one
                case Vector2 v: return "[" + Num(v.x) + "," + Num(v.y) + "]";
                case Vector2Int v: return "[" + v.x.ToString(Inv) + "," + v.y.ToString(Inv) + "]";
                case Vector3 v: return "[" + Num(v.x) + "," + Num(v.y) + "," + Num(v.z) + "]";
                case Vector4 v: return "[" + Num(v.x) + "," + Num(v.y) + "," + Num(v.z) + "," + Num(v.w) + "]";
                case Color v: return "[" + Num(v.r) + "," + Num(v.g) + "," + Num(v.b) + "," + Num(v.a) + "]";
            }
            if (value.GetType().IsPrimitive) return Convert.ToString(value, Inv);
            if (depth >= 4) return Quote(value.ToString());
            if (value is IDictionary map)
            {
                var o = new Obj();
                foreach (DictionaryEntry entry in map) o.Put(Convert.ToString(entry.Key, Inv), entry.Value, depth + 1);
                return o.ToString();
            }
            if (value is IEnumerable list)
            {
                var items = new List<string>();
                foreach (var item in list) items.Add(Value(item, depth + 1));
                return Join(items);
            }
            return Fields(value, depth + 1).ToString();
        }

        /// <summary>The public fields of a thing (what Unity would save of it), by reflection.</summary>
        private static Obj Fields(object thing, int depth = 0)
        {
            var o = new Obj();
            if (thing == null) return o;
            foreach (var field in thing.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public))
                if (!field.IsDefined(typeof(NonSerializedAttribute), false)) o.Put(field.Name, field.GetValue(thing), depth);
            return o;
        }

        private sealed class Obj
        {
            private readonly StringBuilder _text = new StringBuilder("{");

            public Obj Raw(string key, string json)
            {
                if (_text.Length > 1) _text.Append(',');
                _text.Append(Quote(key)).Append(':').Append(string.IsNullOrEmpty(json) ? "null" : json);
                return this;
            }

            public Obj Put(string key, object value, int depth = 0) => Raw(key, Value(value, depth));

            public override string ToString() => _text + "}";
        }

        // ------------------------------------------------------------------ reflection and errors

        /// <summary>A field, property or constant by name, static when <paramref name="target"/> is null; null when it is not there.</summary>
        private static object Read(Type type, object target, string member)
        {
            try
            {
                var flags = (target == null ? Statics : Instances) | BindingFlags.DeclaredOnly;
                var field = type.GetField(member, flags);
                if (field != null) return field.GetValue(target);
                var property = type.GetProperty(member, flags);
                if (property != null && property.CanRead) return property.GetValue(target);
                Warn(type.Name + "." + member, "no such member (renamed?)");
            }
            catch (Exception e) { Warn(type.Name + "." + member, e); }
            return null;
        }

        private static Type TypeNamed(string name)
        {
            if (s_types == null)
            {
                s_types = new Dictionary<string, Type>();
                Type[] all;
                try { all = typeof(TelemetryMeta).Assembly.GetTypes(); }
                catch (ReflectionTypeLoadException e) { all = e.Types; }
                foreach (var t in all)
                    if (t != null && !t.IsNested && !s_types.ContainsKey(t.Name)) s_types[t.Name] = t;
            }
            return s_types.TryGetValue(name, out var type) ? type : null;
        }

        /// <summary>The LLM bots of the match: who each was, what the language model gave them, what is left of the limits.</summary>
        public static string LlmJson() => Safe("LLM bots", LR2.AI.LLM.LLMCommander.MetaJson);

        private static string Safe(string what, Func<string> make)
        {
            try { return make(); }
            catch (Exception e)
            {
                Warn(what, e);
                return "{}";
            }
        }

        private static void Warn(string what, object why)
        {
            if (s_warned.Add(what)) Debug.LogWarning($"[LR2] Match log: {what} could not be read ({why})");
        }
    }
}
