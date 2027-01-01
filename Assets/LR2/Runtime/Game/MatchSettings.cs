using LR2.Core;
using UnityEngine;

namespace LR2.Game
{
    public enum GameModeType { Duel, FreeForAll, TeamDeathmatch, CaptureTheFlag, FreeForAllCaptureTheFlag, AimLab }

    /// <summary>B429: configurable availability for special weapons (Off / Pickups / Loadout / Both).</summary>
    public enum SpecialWeaponMode { Off = 0, Pickups = 1, Loadout = 2, Both = 3 }

    /// <summary>Configurable bot team allegiance in multi-bot modes (especially unified Capture The Flag).</summary>
    public enum BotTeamAlignment { SquadsWithAllies = 0, FreeForAll = 1, BotsSameTeamVsPlayer = 2, AllBotsPlayerTeam = 3, HalfAndHalf = 4 }

    /// <summary>Per-mode customizable match rules stored persistently per GameModeType.</summary>
    [System.Serializable]
    public struct ModeRuleConfig
    {
        public int scoreLimit;
        public float timeLimitSeconds;
        public float respawnDelay;
        public float countdownSeconds;
        public int friendlyBots;
        public int enemyBots;
        [Tooltip("-1 = Use global Bot Difficulty setting, 0..3 = Override for this mode.")]
        public int botDifficulty;
        public bool spawnOrbs;
        public int maxOrbs;
        public float orbSpawnInterval;
        public bool greatExplosions;
        public bool executions;

        public static ModeRuleConfig FromSettings(MatchSettings s)
        {
            if (s == null)
            {
                return new ModeRuleConfig
                {
                    scoreLimit = 15,
                    timeLimitSeconds = 480f,
                    respawnDelay = 3f,
                    countdownSeconds = 5f,
                    friendlyBots = 0,
                    enemyBots = 1,
                    botDifficulty = -1,
                    spawnOrbs = true,
                    maxOrbs = 2,
                    orbSpawnInterval = 30f,
                    greatExplosions = true,
                    executions = true,
                };
            }

            return new ModeRuleConfig
            {
                scoreLimit = Mathf.Max(1, s.scoreLimit),
                timeLimitSeconds = Mathf.Max(60f, s.timeLimitSeconds),
                respawnDelay = Mathf.Max(0f, s.respawnDelay),
                countdownSeconds = Mathf.Max(0f, s.countdownSeconds),
                friendlyBots = Mathf.Max(0, s.friendlyBots),
                enemyBots = Mathf.Max(1, s.enemyBots),
                botDifficulty = -1,
                spawnOrbs = s.spawnOrbs,
                maxOrbs = Mathf.Max(1, s.maxOrbs),
                orbSpawnInterval = s.mode == GameModeType.AimLab ? Mathf.Max(0.15f, s.orbSpawnInterval) : Mathf.Max(10f, s.orbSpawnInterval),
                greatExplosions = s.greatExplosions,
                executions = s.executions,
            };
        }

        public void ClampFor(GameModeType mode)
        {
            scoreLimit = Mathf.Clamp(scoreLimit, 1, 100);
            timeLimitSeconds = Mathf.Clamp(timeLimitSeconds, 60f, 1800f);
            respawnDelay = Mathf.Clamp(respawnDelay, 0f, 15f);
            countdownSeconds = Mathf.Clamp(countdownSeconds, 0f, 10f);
            enemyBots = (mode == GameModeType.Duel || mode == GameModeType.AimLab) ? 1 : Mathf.Clamp(enemyBots, 1, 8);
            friendlyBots = (mode == GameModeType.TeamDeathmatch || mode == GameModeType.CaptureTheFlag) ? Mathf.Clamp(friendlyBots, 0, 5) : 0;
            botDifficulty = Mathf.Clamp(botDifficulty, -1, 5);
            maxOrbs = mode == GameModeType.AimLab ? Mathf.Clamp(maxOrbs, 1, 10) : Mathf.Clamp(maxOrbs, 1, 6);
            orbSpawnInterval = mode == GameModeType.AimLab ? Mathf.Clamp(orbSpawnInterval, 0.15f, 10f) : Mathf.Clamp(orbSpawnInterval, 10f, 90f);
        }

        public void ApplyTo(MatchSettings target)
        {
            if (target == null) return;
            ClampFor(target.mode);
            target.scoreLimit = scoreLimit;
            target.timeLimitSeconds = timeLimitSeconds;
            target.respawnDelay = respawnDelay;
            target.countdownSeconds = countdownSeconds;
            target.friendlyBots = friendlyBots;
            target.enemyBots = enemyBots;
            target.spawnOrbs = spawnOrbs;
            target.maxOrbs = maxOrbs;
            target.orbSpawnInterval = orbSpawnInterval;
            target.greatExplosions = greatExplosions;
            target.executions = executions;
        }
    }

    [CreateAssetMenu(menuName = "LR2/Game/Match Settings", fileName = "MatchSettings")]
    public class MatchSettings : ScriptableObject
    {
        [Header("Mode")]
        public string displayName = "1V1 DEATHMATCH";
        [TextArea] public string description = "1v1 Deathmatch against an adaptive rival. First to 15 kills wins.";
        public GameModeType mode = GameModeType.Duel;

        [Header("Limits")]
        [Min(1)] public int scoreLimit = 15;
        [Min(30f)] public float timeLimitSeconds = 480f;
        [Min(0f)] public float countdownSeconds = 5f;
        [Min(0f)] public float respawnDelay = 3f;

        [Header("Participants")]
        [Tooltip("Bots on the player's team (TDM and Squads CTF).")]
        [Min(0)] public int friendlyBots = 1;
        [Tooltip("Enemy bots (Duel uses 1, FFA uses this as total opponents).")]
        [Min(0)] public int enemyBots = 1;

        [Header("Seeker Drones (legacy orb enemy)")]
        public bool spawnOrbs = true;
        [Min(0)] public int maxOrbs = 2;
        [Min(5f)] public float orbSpawnInterval = 30f;

        [Header("Explosives (B440)")]
        public bool greatExplosions = true;

        [Header("Melee (B442)")]
        public bool executions = true;

        /// <summary>Effective bot team structure (follows LR2Settings.BotTeamMode for CTF, fixed for Duel/FFA/TDM).</summary>
        public BotTeamAlignment EffectiveBotTeamAlignment => mode switch
        {
            GameModeType.Duel => BotTeamAlignment.BotsSameTeamVsPlayer,
            GameModeType.FreeForAll => LR2Settings.BotTeamMode == 2 ? BotTeamAlignment.BotsSameTeamVsPlayer
                : (LR2Settings.BotTeamMode == 3 ? BotTeamAlignment.AllBotsPlayerTeam
                : (LR2Settings.BotTeamMode == 4 ? BotTeamAlignment.HalfAndHalf : BotTeamAlignment.FreeForAll)),
            GameModeType.TeamDeathmatch => LR2Settings.BotTeamMode == 1 ? BotTeamAlignment.FreeForAll
                : (LR2Settings.BotTeamMode == 4 ? BotTeamAlignment.HalfAndHalf : BotTeamAlignment.SquadsWithAllies),
            GameModeType.CaptureTheFlag => (BotTeamAlignment)Mathf.Clamp(LR2Settings.BotTeamMode, 0, 4),
            _ => BotTeamAlignment.FreeForAll
        };

        /// <summary>Splits a configured bot count 50/50 between allied bots (player team) and enemy bots.</summary>
        public static void SplitHalfAndHalf(int configuredBots, out int allies, out int enemies)
        {
            int total = Mathf.Max(2, configuredBots);
            allies = Mathf.Max(1, total / 2);
            enemies = Mathf.Max(1, total - allies);
        }

        public bool IsTeamMode => EffectiveBotTeamAlignment != BotTeamAlignment.FreeForAll && mode != GameModeType.Duel && mode != GameModeType.AimLab;
        public bool IsFlagMode => mode == GameModeType.CaptureTheFlag;
    }

    /// <summary>Carries the menu's choice into the map scene (and across restarts).</summary>
    public static class LR2Session
    {
        public const string MenuScene = "LR2_MainMenu";
        public const string MapScene = "LR2_Saltworks";

        public static readonly string[] MapScenes =
        {
            "LR2_Saltworks",
            "LR2_Deadsector",
            "LR2_Foundry",
            "LR2_TestRange",
            "LR2_AimLab",
            LR2.World.City.CityPlan.SceneName, // B426: map 5. Append only: the index is stored in settings, study files and the lobby byte
            LR2.World.Jungle.JunglePlan.SceneName, // B431: map 6
            LR2.World.Desert.DesertPlan.SceneName, // B432: map 7
            LR2.World.Mars.MarsPlan.SceneName,     // B433: map 8
            LR2.World.Moon.MoonPlan.SceneName      // B434: map 9
        };

        public static readonly string[] MapDisplayNames =
        {
            "SALTWORKS  -  RECLAIMED HARBOUR",
            "DEADSECTOR  -  WAR-TORN CITY",
            "FOUNDRY  -  PIPE REFINERY",
            "BLACKLINE  -  PROVING GROUNDS", // user 11-19: a cooler name like the others (scene stays LR2_TestRange)
            "AIM LAB  -  DRONE SHOOTOUT",
            "MANHATTAN  -  CURFEW MIDTOWN",
            "JUNGLE  -  SUNKEN TEMPLE",
            "DESERT  -  BURNING OIL FIELD",
            "MARS  -  REDROCK PIT",
            "MOON  -  SELENA BASE"
        };

        public static readonly string[] MapDescriptions =
        {
            "Coastal salt-flat industrial harbour with shipping containers, flooded sightlines, and sniper lanes.",
            "Rubble-choked urban quarantine sector tuned for aggressive flanking, street fights, and interior breaches.",
            "Multi-level chemical pipe refinery featuring steel catwalks, heavy cover, and tight chokepoints.",
            "Open tactical proving ground with clean symmetrical cover for recoil drills and bot scrimmages.",
            "Clean high-contrast precision shooting bay: stand side-by-side with a rival bot and race to destroy target drones. No movement, no grenades.",
            "War-torn midtown of the near future under a storm front: tower canyons, a broken road deck, corner blocks with three floors and the subway underneath.",
            "After the rain: a temple ruin in the forest, a river with two fords and a fallen bridge, a wrecked cargo plane on a mud airstrip.",
            "Golden hour over a mud-brick town and a shelled oil field, a dry riverbed between them. A sandstorm may cross the field.",
            "An outpost in a canyon of Mars: a third of the gravity, thin air that swallows the shots, suits on, dust on everything.",
            "A colony under glass domes on the moon: a sixth of the gravity, no sound outside, and air that leaves when a wall goes."
        };

        public const int AimLabIndex = 4;
        public const int ManhattanIndex = 5;

        /// <summary>The maps of the public edition. Manhattan and every later map are only in the owner's edition until he allows more: the public
        /// build leaves their scenes out (<c>LR2BuildPipeline.BuildWindowsPlayer</c>), and a map without its scene is in no picker.</summary>
        public static bool InPublicEdition(string scene)
        {
            int i = System.Array.IndexOf(MapScenes, scene);
            return i < ManhattanIndex;     // also the menu and the boot scene, which are no maps
        }

        /// <summary>False for Manhattan and the later maps in a build (or an editor project) whose build list does not have their scene: Manhattan
        /// has to be baked first (<c>LR2BuildPipeline.BuildManhattanBatch</c>), the jungle and the desert come from
        /// <c>LR2MapBuilder.EnsureShellMaps</c>. The pickers leave such a map out.</summary>
        public static bool IsMapAvailable(int index) =>
            index >= 0 && index < MapScenes.Length && (index < ManhattanIndex || Application.CanStreamedLevelBeLoaded(MapScenes[index]));

        /// <summary>A map that teams fight on: every map but the Aim Lab.</summary>
        public static bool IsCombatMap(int index) => index != AimLabIndex && IsMapAvailable(index);

        public static int AvailableMapCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < MapScenes.Length; i++) if (IsMapAvailable(i)) n++;
                return n;
            }
        }

        /// <summary>The next map in a picker that is built, and no Aim Lab when <paramref name="combatOnly"/>.</summary>
        public static int StepMap(int from, int step, bool combatOnly)
        {
            int n = MapScenes.Length, next = Mathf.Clamp(from, 0, n - 1), dir = step < 0 ? -1 : 1;
            for (int left = Mathf.Abs(step); left > 0; left--)
                do next = (next + dir + n) % n; while (combatOnly ? !IsCombatMap(next) : !IsMapAvailable(next));
            return next;
        }

        private const string MapPrefKey = "LR2.SelectedMap";
        // v3 (11-26): the AK-12 became the default primary (the developer: its hold and iron sight are the best); the new key
        // resets older saved picks once.
        private const string WeaponPrefKey = "LR2.SelectedPrimaryWeapon.v3";
        private const int DefaultPrimaryWeapon = 1; // AK-12 in PrimaryWeaponNames
        private const string StandardWeaponPrefKey = "LR2.SelectedStandardWeapon.v1";
        private const string ScopePrefKey = "LR2.SelectedPrimaryScope.v1";
        private const string SpecialWeaponsPrefKey = "LR2.SpecialWeapons.v1";
        /// <summary>The five guns of the pack: what study sessions, Turing tests and benches play with.</summary>
        public const int ClassicWeaponCount = 5;
        public static readonly string[] PrimaryWeaponNames = { "MK18", "AK-12", "AK-74N", "FAL", "SVD", "PIKE PDW-9", "GRAVEL 12", "HARROW LR-8", "BULWARK G-80", "TALON .44", "VESPER BR-7" };
        public static readonly string[] AllPrimaryWeaponNames = { "MK18", "AK-12", "AK-74N", "FAL", "SVD", "PIKE PDW-9", "GRAVEL 12", "HARROW LR-8", "BULWARK G-80", "TALON .44", "VESPER BR-7", "HELION LR-4", "MILLSTONE MG-6", "SPIRE KR-1", "DRUMMER GL-6", "SPARK-9 ARC" };
        public static readonly string[] SpecialWeaponModeLabels = { "OFF", "PICKUPS", "LOADOUT", "BOTH" };
        /// <summary>Network override pushed by host lobby; null in offline matches.</summary>
        public static SpecialWeaponMode? NetSpecialWeaponsOverride;

        /// <summary>Saved setting (default Pickups). Automated runs default to Off unless -lr2SpecialWeapons is passed.</summary>
        public static SpecialWeaponMode SpecialWeapons
        {
            get
            {
                // study sessions compare people and bots with the standard guns only
                if (ExperimentSessionRunner.IsSessionActive || TuringTestRunner.IsSessionActive) return SpecialWeaponMode.Off;
                if (NetSpecialWeaponsOverride.HasValue) return NetSpecialWeaponsOverride.Value;
                if (LR2RunFlags.IsAutomatedRun)
                {
                    if (LR2RunFlags.HasFlag("-lr2SpecialWeapons"))
                        return (SpecialWeaponMode)Mathf.Clamp((int)LR2RunFlags.Number("-lr2SpecialWeapons", 0f), 0, 3);
                    return SpecialWeaponMode.Off;
                }
                return (SpecialWeaponMode)Mathf.Clamp(PlayerPrefs.GetInt(SpecialWeaponsPrefKey, (int)SpecialWeaponMode.Pickups), 0, 3);
            }
            set
            {
                int v = Mathf.Clamp((int)value, 0, 3);
                PlayerPrefs.SetInt(SpecialWeaponsPrefKey, v);
                PlayerPrefs.Save();
            }
        }

        public static bool SpecialPickupsEnabled => SpecialWeapons == SpecialWeaponMode.Pickups || SpecialWeapons == SpecialWeaponMode.Both;
        public static bool SpecialLoadoutEnabled => SpecialWeapons == SpecialWeaponMode.Loadout || SpecialWeapons == SpecialWeaponMode.Both;
        /// <summary>The name of any gun of the roster, standard or special, safe for any number.</summary>
        public static string WeaponName(int i) => AllPrimaryWeaponNames[Mathf.Clamp(i, 0, AllPrimaryWeaponNames.Length - 1)];
        public static int SelectablePrimaryCount => SpecialLoadoutEnabled ? AllPrimaryWeaponNames.Length
            : LR2.Weapons.Roster.LR2RosterGuns.BotsMayCarry ? PrimaryWeaponNames.Length : ClassicWeaponCount;
        public static int WeaponMaxIndexFor(int specialMode) => ((SpecialWeaponMode)Mathf.Clamp(specialMode, 0, 3) == SpecialWeaponMode.Loadout || (SpecialWeaponMode)Mathf.Clamp(specialMode, 0, 3) == SpecialWeaponMode.Both) ? AllPrimaryWeaponNames.Length - 1 : PrimaryWeaponNames.Length - 1;
        public static readonly string[] ScopeNames = { "IRON SIGHTS", "HOLO (EOTECH)", "RED DOT", "ACOG 4X", "1P29 4X", "SNIPER 8X" };
        public static readonly string[] BotTeamModeLabels =
        {
            "SQUADS (ALLIES VS ENEMIES)",
            "FREE-FOR-ALL (EVERY BOT SOLO)",
            "ALL BOTS SAME TEAM (SOLO VS PACK)",
            "ALL BOTS ON PLAYER TEAM (CO-OP)",
            "HALF & HALF (50/50 TEAM SPLIT)"
        };
        private static MatchSettings _runtimeCopy;

        public static int DefaultScopeForWeapon(int weaponIndex) => weaponIndex == 4 ? 3 : weaponIndex == 7 ? 5 : 1;

        // B298 (user 12-18: "let the supressor be an add on too"): the muzzle of the player's guns, chosen in the lobby
        private const string MuzzlePrefKey = "LR2.SelectedMuzzle.v1";
        public static readonly string[] MuzzleNames = { "BARE MUZZLE", "SUPPRESSOR" };

        public static int SelectedMuzzle
        {
            get => Mathf.Clamp(PlayerPrefs.GetInt(MuzzlePrefKey, 0), 0, MuzzleNames.Length - 1);
            set
            {
                int v = Mathf.Clamp(value, 0, MuzzleNames.Length - 1);
                if (v == SelectedMuzzle) return;
                PlayerPrefs.SetInt(MuzzlePrefKey, v);
                PlayerPrefs.Save();
            }
        }

        public static int SelectedPrimaryWeapon
        {
            // a saved special gun while they are not to be had: the last standard gun, not whichever is nearest in the list
            get
            {
                int saved = PlayerPrefs.GetInt(WeaponPrefKey, DefaultPrimaryWeapon);
                if (saved >= SelectablePrimaryCount) saved = PlayerPrefs.GetInt(StandardWeaponPrefKey, DefaultPrimaryWeapon);
                return Mathf.Clamp(saved, 0, SelectablePrimaryCount - 1);
            }
            set
            {
                int v = Mathf.Clamp(value, 0, AllPrimaryWeaponNames.Length - 1);
                PlayerPrefs.SetInt(WeaponPrefKey, v);
                if (v < ClassicWeaponCount) PlayerPrefs.SetInt(StandardWeaponPrefKey, v);
                PlayerPrefs.Save();
            }
        }

        /// <summary>The saved pick as it stands, whether that gun is to be had at the moment or not.</summary>
        internal static int SavedPrimaryWeapon => PlayerPrefs.GetInt(WeaponPrefKey, DefaultPrimaryWeapon);
        /// <summary>The last of the five classic guns the player chose.</summary>
        internal static int SelectedStandardWeapon => Mathf.Clamp(PlayerPrefs.GetInt(StandardWeaponPrefKey, DefaultPrimaryWeapon), 0, ClassicWeaponCount - 1);

        public static int SelectedPrimaryScope
        {
            get => Mathf.Clamp(PlayerPrefs.GetInt(ScopePrefKey, DefaultScopeForWeapon(SelectedPrimaryWeapon)), 0, ScopeNames.Length - 1);
            set
            {
                int v = Mathf.Clamp(value, 0, ScopeNames.Length - 1);
                PlayerPrefs.SetInt(ScopePrefKey, v);
                PlayerPrefs.Save();
            }
        }

        public static int SelectedMapIndex
        {
            get
            {
                int i = Mathf.Clamp(PlayerPrefs.GetInt(MapPrefKey, 0), 0, MapScenes.Length - 1);
                return IsMapAvailable(i) ? i : 0;
            }
            set
            {
                int v = Mathf.Clamp(value, 0, MapScenes.Length - 1);
                PlayerPrefs.SetInt(MapPrefKey, v);
                PlayerPrefs.Save();
                NextScene = MapScenes[v];
            }
        }

        /// <summary>A run that films on a map of its own choice (LR2FilmStage) without touching the saved map.</summary>
        public static string SceneOverride;
        public static string CurrentMapScene => SceneOverride ?? MapScenes[SelectedMapIndex];

        public static string PreviewResourcePath(int index)
        {
            int clamped = Mathf.Clamp(index, 0, MapScenes.Length - 1);
            return "LR2/MapPreviews/Preview_" + MapScenes[clamped];
        }

        public static MatchSettings PendingSettings;
        public static MatchSettings ActiveSettings;
        public static string NextScene = MapScene;

        private static string ModePrefix(GameModeType mode) => $"LR2.ModeRules.{mode}.";

        public static bool HasCustomModeRules(GameModeType mode) => PlayerPrefs.GetInt(ModePrefix(mode) + "Custom", 0) == 1;

        public static ModeRuleConfig LoadModeRules(MatchSettings template)
        {
            ModeRuleConfig cfg = ModeRuleConfig.FromSettings(template);
            GameModeType mode = template != null ? template.mode : GameModeType.Duel;
            string p = ModePrefix(mode);
            if (PlayerPrefs.GetInt(p + "Custom", 0) == 1)
            {
                cfg.scoreLimit = PlayerPrefs.GetInt(p + "ScoreLimit", cfg.scoreLimit);
                cfg.timeLimitSeconds = PlayerPrefs.GetFloat(p + "TimeLimit", cfg.timeLimitSeconds);
                cfg.respawnDelay = PlayerPrefs.GetFloat(p + "RespawnDelay", cfg.respawnDelay);
                cfg.countdownSeconds = PlayerPrefs.GetFloat(p + "Countdown", cfg.countdownSeconds);
                cfg.friendlyBots = PlayerPrefs.GetInt(p + "FriendlyBots", cfg.friendlyBots);
                cfg.enemyBots = PlayerPrefs.GetInt(p + "EnemyBots", cfg.enemyBots);
                cfg.botDifficulty = PlayerPrefs.GetInt(p + "BotDifficulty", cfg.botDifficulty);
                cfg.spawnOrbs = PlayerPrefs.GetInt(p + "SpawnOrbs", cfg.spawnOrbs ? 1 : 0) == 1;
                cfg.maxOrbs = PlayerPrefs.GetInt(p + "MaxOrbs", cfg.maxOrbs);
                cfg.orbSpawnInterval = PlayerPrefs.GetFloat(p + "OrbInterval", cfg.orbSpawnInterval);
                cfg.greatExplosions = PlayerPrefs.GetInt(p + "GreatExplosions", cfg.greatExplosions ? 1 : 0) == 1;
                cfg.executions = PlayerPrefs.GetInt(p + "Executions", cfg.executions ? 1 : 0) == 1;
            }
            cfg.ClampFor(mode);
            return cfg;
        }

        public static void SaveModeRules(GameModeType mode, ModeRuleConfig cfg)
        {
            cfg.ClampFor(mode);
            string p = ModePrefix(mode);
            PlayerPrefs.SetInt(p + "Custom", 1);
            PlayerPrefs.SetInt(p + "ScoreLimit", cfg.scoreLimit);
            PlayerPrefs.SetFloat(p + "TimeLimit", cfg.timeLimitSeconds);
            PlayerPrefs.SetFloat(p + "RespawnDelay", cfg.respawnDelay);
            PlayerPrefs.SetFloat(p + "Countdown", cfg.countdownSeconds);
            PlayerPrefs.SetInt(p + "FriendlyBots", cfg.friendlyBots);
            PlayerPrefs.SetInt(p + "EnemyBots", cfg.enemyBots);
            PlayerPrefs.SetInt(p + "BotDifficulty", cfg.botDifficulty);
            PlayerPrefs.SetInt(p + "SpawnOrbs", cfg.spawnOrbs ? 1 : 0);
            PlayerPrefs.SetInt(p + "MaxOrbs", cfg.maxOrbs);
            PlayerPrefs.SetFloat(p + "OrbInterval", cfg.orbSpawnInterval);
            PlayerPrefs.SetInt(p + "GreatExplosions", cfg.greatExplosions ? 1 : 0);
            PlayerPrefs.SetInt(p + "Executions", cfg.executions ? 1 : 0);
            PlayerPrefs.Save();
        }

        public static void ResetModeRules(GameModeType mode)
        {
            string p = ModePrefix(mode);
            string[] keys =
            {
                "Custom", "ScoreLimit", "TimeLimit", "RespawnDelay", "Countdown",
                "FriendlyBots", "EnemyBots", "BotDifficulty", "SpawnOrbs", "MaxOrbs", "OrbInterval", "GreatExplosions", "Executions",
            };
            foreach (string k in keys) PlayerPrefs.DeleteKey(p + k);
            PlayerPrefs.Save();
        }

        /// <summary>
        /// 12-11 (review): prepares one match with these rules, then puts the player's own saved rules for the mode back,
        /// so a Turing trial or a studio replay (long clocks, score 999, no orbs) never changes their normal matches.
        /// </summary>
        public static MatchSettings PrepareMatchWithTemporaryRules(MatchSettings template, GameModeType mode, ModeRuleConfig rules)
        {
            string p = ModePrefix(mode);
            string[] ints = { "Custom", "ScoreLimit", "FriendlyBots", "EnemyBots", "BotDifficulty", "SpawnOrbs", "MaxOrbs", "GreatExplosions", "Executions" };
            string[] floats = { "TimeLimit", "RespawnDelay", "Countdown", "OrbInterval" };
            var keptI = new System.Collections.Generic.Dictionary<string, int>();
            var keptF = new System.Collections.Generic.Dictionary<string, float>();
            foreach (string k in ints) if (PlayerPrefs.HasKey(p + k)) keptI[k] = PlayerPrefs.GetInt(p + k);
            foreach (string k in floats) if (PlayerPrefs.HasKey(p + k)) keptF[k] = PlayerPrefs.GetFloat(p + k);
            SaveModeRules(mode, rules);
            MatchSettings m = PrepareConfiguredMatch(template);
            foreach (string k in ints) { if (keptI.TryGetValue(k, out int v)) PlayerPrefs.SetInt(p + k, v); else PlayerPrefs.DeleteKey(p + k); }
            foreach (string k in floats) { if (keptF.TryGetValue(k, out float v)) PlayerPrefs.SetFloat(p + k, v); else PlayerPrefs.DeleteKey(p + k); }
            PlayerPrefs.Save();
            return m;
        }

        /// <summary>Creates a persistent runtime copy of the template with saved per-mode rules applied.</summary>
        public static MatchSettings PrepareConfiguredMatch(MatchSettings template)
        {
            if (_runtimeCopy != null)
            {
                Object.Destroy(_runtimeCopy);
                _runtimeCopy = null;
            }

            MatchSettings copy = template != null
                ? Object.Instantiate(template)
                : ScriptableObject.CreateInstance<MatchSettings>();
            copy.name = template != null ? $"{template.name}_Runtime" : "MatchSettings_Runtime";
            copy.hideFlags = HideFlags.DontSave;

            ModeRuleConfig cfg = LoadModeRules(template);
            cfg.ApplyTo(copy);
            if (cfg.botDifficulty >= 0) LR2Settings.BotDifficulty = cfg.botDifficulty;

            _runtimeCopy = copy;
            PendingSettings = copy;
            return copy;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            PendingSettings = null;
            ActiveSettings = null;
            NetSpecialWeaponsOverride = null;
            _runtimeCopy = null;
            NextScene = CurrentMapScene;
        }
    }
}
