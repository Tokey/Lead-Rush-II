using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;

namespace LR2.Net
{
    /// <summary>B320: describes one network setting for the settings pages, the log and the wire. Every public field
    /// of <see cref="NetSettings"/> that carries this is shown, saved and sent.</summary>
    [AttributeUsage(AttributeTargets.Field)]
    public sealed class NetOptAttribute : Attribute
    {
        public readonly string Group, Label, Help;
        public readonly float Min, Max, Step;
        public NetOptAttribute(string group, string label, string help, float min = 0f, float max = 1f, float step = 1f)
        {
            Group = group; Label = label; Help = help; Min = min; Max = max; Step = step;
        }
    }

    public enum NetRemoteMode { Interpolation, Extrapolation, LatestState }
    public enum NetInterpDelayMode { Fixed, SnapshotMultiple, Adaptive }
    public enum NetInterpMethod { Linear, Hermite }
    public enum NetExtrapolationModel { Velocity, VelocityAndAcceleration }
    public enum NetSmoothShape { Abrupt, Linear, Exponential }
    public enum NetRewindSource { ClientViewTime, ServerEstimate }
    public enum NetOverCap { ClampToCap, NoRewind }
    public enum NetHitMode { ServerTrace, ClientClaim }
    public enum NetDelayMode { Off, Fixed, EqualizeToHighest, EqualizeToTarget, Adaptive }
    public enum NetOutDelayMode { Off, Fixed, EqualizeToHighest }
    public enum NetAtdDetector { LineOfSight, Proximity, ProximityAndSight, ProximityOrSight }
    public enum NetAtdRayOrigin { Head, Chest, HeadAndChest }
    public enum NetAtdFacing { Off, Either, Both }
    public enum NetAtdLevel { LagDifference, SetValue }
    public enum NetAtdAggregate { Highest, Nearest, Mean }
    public enum NetAtdStream { Input, InputAndSnapshots }
    public enum NetLagMeasure { RoundTrip, OneWay }
    public enum NetAppliesTo { HigherLagOnly, Everyone }
    public enum NetDeniedMark { Keep, Fade, ShowDenied }

    /// <summary>B320: every switch of the network model. The host owns one copy; it is sent to every client, shown in the
    /// lobby and written to the log of each round. Groups follow the taxonomy of Liu, Xu and Claypool (2022).</summary>
    [Serializable]
    public sealed class NetSettings
    {
        // ---------------------------------------------------------------- rates
        [NetOpt("Rates", "Snapshots per second", "How often the server sends the state of the world to each client.", 10, 128, 2)]
        public int snapshotHz = 60;
        [NetOpt("Rates", "Command packets per second", "How often a client sends its commands. Every frame makes one command; a packet carries the new ones.", 10, 240, 5)]
        public int commandHz = 60;
        [NetOpt("Rates", "Commands repeated per packet", "Each packet also repeats this many older commands, so a lost packet loses no input.", 0, 8, 1)]
        public int commandRedundancy = 3;
        [NetOpt("Rates", "Wait for late commands (ms)", "How long the server waits for a player's late commands before it moves on without them.", 20, 500, 10)]
        public float commandSlackMs = 150f;
        [NetOpt("Rates", "Frame rate cap in a match", "Caps every player's frame rate, because frame time is a source of latency. 0 leaves each player's own setting.", 0, 360, 10)]
        public int frameRateCap = 0;

        // ---------------------------------------------------------------- prediction: self
        [NetOpt("Self-prediction", "Predict own movement", "On: your soldier moves at once and is corrected when the server disagrees. Off: your soldier moves when the server's answer arrives.")]
        public bool predictMovement = true;
        [NetOpt("Self-prediction", "Predict own weapon", "On: your gun fires at once and reports each shot. Off: the server fires your gun from your commands and you see the shot when its answer arrives.")]
        public bool predictWeapon = true;
        [NetOpt("Self-prediction", "Ignore errors below (cm)", "A position error smaller than this is left alone.", 0, 20, 1)]
        public float correctionDeadzoneCm = 2f;
        [NetOpt("Self-prediction", "Snap above (m)", "A position error larger than this is corrected in one step.", 0.2f, 5f, 0.1f)]
        public float snapDistanceM = 1.5f;
        [NetOpt("Self-prediction", "Smooth correction over (ms)", "A small correction is hidden over this time.", 0, 500, 10)]
        public float correctionSmoothMs = 120f;
        [NetOpt("Self-prediction", "Correction shape", "How a hidden correction fades out.")]
        public NetSmoothShape correctionShape = NetSmoothShape.Exponential;

        // ---------------------------------------------------------------- prediction: others
        [NetOpt("Other players", "Method", "Interpolation shows other players a little in the past, between two known states. Extrapolation guesses their present from the last state. Latest state shows the newest state with no smoothing.")]
        public NetRemoteMode remoteMode = NetRemoteMode.Interpolation;
        [NetOpt("Other players", "Interpolation delay", "Fixed: a set time. Snapshot multiple: a number of snapshot intervals. Adaptive: follows the measured jitter.")]
        public NetInterpDelayMode interpDelayMode = NetInterpDelayMode.SnapshotMultiple;
        [NetOpt("Other players", "Fixed delay (ms)", "The interpolation delay when the mode is Fixed.", 0, 500, 5)]
        public float interpDelayMs = 50f;
        [NetOpt("Other players", "Snapshot multiple", "The interpolation delay in snapshot intervals when the mode is Snapshot multiple.", 1f, 6f, 0.25f)]
        public float interpSnapshots = 2f;
        [NetOpt("Other players", "Adaptive: jitter factor", "Adaptive delay is one snapshot interval plus this many times the measured jitter.", 0f, 6f, 0.25f)]
        public float interpJitterFactor = 3f;
        [NetOpt("Other players", "Adaptive: lowest (ms)", "Lower limit of the adaptive delay.", 0, 200, 5)]
        public float interpMinMs = 15f;
        [NetOpt("Other players", "Adaptive: highest (ms)", "Upper limit of the adaptive delay.", 20, 600, 10)]
        public float interpMaxMs = 250f;
        [NetOpt("Other players", "Curve", "Linear joins two states with a straight line. Hermite also uses their velocity.")]
        public NetInterpMethod interpMethod = NetInterpMethod.Linear;
        [NetOpt("Other players", "Extrapolate when states run out", "With interpolation: when no newer state has arrived, carry on along the last velocity.")]
        public bool extrapolateWhenStarved = true;
        [NetOpt("Other players", "Extrapolation model", "Velocity keeps the last speed. Velocity and acceleration also keeps the last change of speed.")]
        public NetExtrapolationModel extrapolationModel = NetExtrapolationModel.Velocity;
        [NetOpt("Other players", "Extrapolation limit (ms)", "Extrapolation never runs further than this past the last state.", 0, 1000, 10)]
        public float extrapolationLimitMs = 250f;
        [NetOpt("Other players", "Extrapolate to the server's present", "With extrapolation: also bridge the trip from the server (half the round trip).")]
        public bool extrapolateHalfRoundTrip = true;
        [NetOpt("Other players", "Blend back after a wrong guess (ms)", "After extrapolation a new state can jump. The jump is blended over this time.", 0, 500, 10)]
        public float convergenceMs = 100f;

        // ---------------------------------------------------------------- time warp
        [NetOpt("Time warp", "Time warp", "The server moves the other players back to where the shooter saw them before it tests a shot.")]
        public bool timeWarp = true;
        [NetOpt("Time warp", "Rewind to", "Client view time: the time the shooter's picture showed, sent with the shot. Server estimate: now minus the round trip and the interpolation delay.")]
        public NetRewindSource rewindSource = NetRewindSource.ClientViewTime;
        [NetOpt("Time warp", "Largest rewind (ms)", "No shot is rewound further than this.", 0, 1000, 10)]
        public float rewindCapMs = 250f;
        [NetOpt("Time warp", "Above the largest rewind", "Clamp: rewind by the limit. No rewind: test the shot against the present.")]
        public NetOverCap overCap = NetOverCap.ClampToCap;
        [NetOpt("Time warp", "Share for the shooter", "1 rewinds by the shooter's full lag. 0.5 splits the lag between shooter and target. 0 is no rewind.", 0f, 1f, 0.05f)]
        public float rewindShare = 1f;
        [NetOpt("Time warp", "Only above this ping (ms)", "Conditional time warp: shooters with a lower round trip get no rewind.", 0, 500, 10)]
        public float rewindMinPingMs = 0f;
        [NetOpt("Time warp", "Only below this ping (ms)", "Conditional time warp: shooters with a higher round trip get no rewind.", 50, 2000, 10)]
        public float rewindMaxPingMs = 2000f;
        [NetOpt("Time warp", "Cover veto", "Conditional time warp: a target that is behind cover now, and has been for the time below, is not hit by a rewound shot.")]
        public bool coverVeto = false;
        [NetOpt("Time warp", "Cover veto after (ms)", "How long the target must have been behind cover.", 0, 500, 10)]
        public float coverVetoMs = 100f;
        [NetOpt("Time warp", "Hit decision", "Server trace: the server tests the shot. Client claim: the shooter's client names the hit and the server checks that it was possible.")]
        public NetHitMode hitMode = NetHitMode.ServerTrace;
        [NetOpt("Time warp", "Claim tolerance (m)", "Client claim: how far the claimed hit may be from the target's rewound body.", 0.05f, 2f, 0.05f)]
        public float claimToleranceM = 0.45f;
        [NetOpt("Time warp", "Rewind melee", "Knife hits are tested with the same rewind.")]
        public bool rewindMelee = true;

        // ---------------------------------------------------------------- time delay
        [NetOpt("Time delay", "Local lag (ms)", "Every player's own input is held this long on their own PC before it is used, so the own view is closer to what the others see.", 0, 300, 5)]
        public float localLagMs = 0f;
        [NetOpt("Time delay", "Incoming delay", "The server holds a player's commands before it uses them. Fixed: the same for all. Equalize: players with less lag wait longer, so all have the same lag. Adaptive: only while players can interact.")]
        public NetDelayMode incomingDelay = NetDelayMode.Off;
        [NetOpt("Time delay", "Incoming delay value (ms)", "The fixed delay, or the lag every player is raised to with Equalize to target.", 0, 500, 5)]
        public float incomingDelayMs = 100f;
        [NetOpt("Time delay", "Incoming delay limit (ms)", "No player is delayed by more than this.", 0, 500, 5)]
        public float incomingDelayCapMs = 200f;
        [NetOpt("Time delay", "Outgoing delay", "The server holds the snapshots it sends to a player. Equalize: players with less lag wait longer.")]
        public NetOutDelayMode outgoingDelay = NetOutDelayMode.Off;
        [NetOpt("Time delay", "Outgoing delay value (ms)", "The fixed outgoing delay.", 0, 500, 5)]
        public float outgoingDelayMs = 50f;
        [NetOpt("Time delay", "Outgoing delay limit (ms)", "No player's snapshots are held longer than this.", 0, 500, 5)]
        public float outgoingDelayCapMs = 200f;
        [NetOpt("Time delay", "Command epochs (ms)", "Bucket synchronisation: commands are used only at fixed steps of this length. 0 is off.", 0, 200, 5)]
        public float bucketMs = 0f;

        // ---------------------------------------------------------------- adaptive time delay
        [NetOpt("Adaptive time delay", "Detector", "What counts as two players being able to interact.")]
        public NetAtdDetector atdDetector = NetAtdDetector.LineOfSight;
        [NetOpt("Adaptive time delay", "Sight ray from", "Where the sight test starts and ends on each soldier.")]
        public NetAtdRayOrigin atdRayOrigin = NetAtdRayOrigin.Head;
        [NetOpt("Adaptive time delay", "Sight range (m)", "Players further apart than this do not count. 0 is no limit.", 0, 300, 5)]
        public float atdRangeM = 0f;
        [NetOpt("Adaptive time delay", "Facing test", "Either: one of the two must face the other. Both: each must face the other.")]
        public NetAtdFacing atdFacing = NetAtdFacing.Off;
        [NetOpt("Adaptive time delay", "Facing half angle (deg)", "How far off centre the other player may be and still count as faced.", 10, 180, 5)]
        public float atdFacingHalfAngle = 60f;
        [NetOpt("Adaptive time delay", "Nearness (m)", "Players closer than this count for the nearness detectors.", 1, 100, 1)]
        public float atdProximityM = 12f;
        [NetOpt("Adaptive time delay", "Tests per second", "How often the detector runs.", 2, 60, 2)]
        public int atdTestsPerSecond = 20;
        [NetOpt("Adaptive time delay", "Delay level", "Lag difference: the player with less lag is raised to the other's lag. Set value: a fixed delay.")]
        public NetAtdLevel atdLevel = NetAtdLevel.LagDifference;
        [NetOpt("Adaptive time delay", "Set value (ms)", "The delay when the level is Set value.", 0, 300, 10)]
        public float atdSetMs = 100f;
        [NetOpt("Adaptive time delay", "Act above a difference of (ms)", "Smaller lag differences add no delay.", 0, 200, 5)]
        public float atdMinDifferenceMs = 0f;
        [NetOpt("Adaptive time delay", "With several opponents", "Which opponent sets the delay when more than one can interact.")]
        public NetAtdAggregate atdAggregate = NetAtdAggregate.Highest;
        [NetOpt("Adaptive time delay", "Ramp up (ms)", "Time to reach the delay. 0 is the next frame (instant); 75 is abrupt; 1000 or 2000 is smooth.", 0, 3000, 25)]
        public float atdRampUpMs = 1000f;
        [NetOpt("Adaptive time delay", "Ramp down (ms)", "Time to return to no delay.", 0, 3000, 25)]
        public float atdRampDownMs = 1000f;
        [NetOpt("Adaptive time delay", "Start fraction", "The delay jumps to this share of the target, then ramps. 0.5 is the half-target start.", 0f, 1f, 0.05f)]
        public float atdStartFraction = 0f;
        [NetOpt("Adaptive time delay", "Hold (ms)", "After the delay reaches on or off it stays there at least this long. The paper used 2000.", 0, 5000, 100)]
        public float atdHoldMs = 0f;
        [NetOpt("Adaptive time delay", "Latch until the round ends", "Once on, the delay stays on. Not in the paper.")]
        public bool atdLatch = false;
        [NetOpt("Adaptive time delay", "Delayed stream", "Input: the player's commands (the paper). Input and snapshots: also what that player receives.")]
        public NetAtdStream atdStream = NetAtdStream.Input;
        [NetOpt("Adaptive time delay", "Lag measure", "Whether a player's lag is the round trip or half of it.")]
        public NetLagMeasure lagMeasure = NetLagMeasure.RoundTrip;

        // ---------------------------------------------------------------- feedback: exposure
        [NetOpt("Latency exposure", "Show own ping", "The round trip in ms on the HUD.")]
        public bool showPing = true;
        [NetOpt("Latency exposure", "Show connection bars", "Bars coloured by ping on the HUD.")]
        public bool showBars = true;
        [NetOpt("Latency exposure", "Show everyone's ping", "Ping of every player on the scoreboard.")]
        public bool showOthersPing = true;
        [NetOpt("Latency exposure", "Lag warning icon", "An icon when packets stop arriving or loss is high.")]
        public bool showLagIcon = true;
        [NetOpt("Latency exposure", "Net graph", "A panel with rates, loss, jitter, delays and corrections.")]
        public bool showNetGraph = false;
        [NetOpt("Latency exposure", "Server position ghost", "A marker where the server has your soldier.")]
        public bool showServerGhost = false;
        [NetOpt("Latency exposure", "Uncertainty rings", "A ring around other players that grows with their lag.")]
        public bool showUncertainty = false;
        [NetOpt("Latency exposure", "Green below (ms)", "Ping below this is shown green.", 10, 200, 5)]
        public float pingGreenMs = 50f;
        [NetOpt("Latency exposure", "Red above (ms)", "Ping above this is shown red.", 50, 500, 10)]
        public float pingRedMs = 100f;

        // ---------------------------------------------------------------- feedback: concealment
        [NetOpt("Latency concealment", "Instant gun effects", "With weapon prediction off: the flash, sound and kick still play at once while the server decides.")]
        public bool concealGunEffects = true;
        [NetOpt("Latency concealment", "Instant hit mark", "The hit mark shows at once from the client's own test, before the server confirms.")]
        public bool concealHitMark = false;
        [NetOpt("Latency concealment", "Hit mark the server denied", "What happens to an instant hit mark when the server says the shot missed.")]
        public NetDeniedMark deniedMark = NetDeniedMark.Fade;
        [NetOpt("Latency concealment", "Instant blood and hit reaction", "The target reacts at once on the shooter's screen.")]
        public bool concealHitReaction = true;

        // ---------------------------------------------------------------- world adjustment
        [NetOpt("Control assistance", "Bullet magnetism", "Shots that pass close to a target are bent onto it. The angle grows with the shooter's lag.")]
        public bool magnetism = false;
        [NetOpt("Control assistance", "Magnetism per 100 ms (deg)", "Degrees of bend for each 100 ms of lag.", 0f, 3f, 0.05f)]
        public float magnetismDegPer100 = 0.4f;
        [NetOpt("Control assistance", "Magnetism limit (deg)", "The bend never exceeds this.", 0f, 5f, 0.1f)]
        public float magnetismMaxDeg = 1.5f;
        [NetOpt("Control assistance", "Sticky aim", "The view turns slower while the sight is on a target. The effect grows with lag.")]
        public bool stickyAim = false;
        [NetOpt("Control assistance", "Sticky aim per 100 ms", "Share of the turn speed removed for each 100 ms of lag.", 0f, 0.6f, 0.05f)]
        public float stickyPer100 = 0.15f;
        [NetOpt("Control assistance", "Applies to", "Who gets the assistance.")]
        public NetAppliesTo assistAppliesTo = NetAppliesTo.HigherLagOnly;
        [NetOpt("Attribute scaling", "Bigger targets per 100 ms", "The shooter's targets grow by this share for each 100 ms of the shooter's lag.", 0f, 1f, 0.05f)]
        public float hitboxPer100 = 0f;
        [NetOpt("Attribute scaling", "Target size limit", "Targets never grow beyond this factor.", 1f, 3f, 0.1f)]
        public float hitboxMax = 1.6f;
        [NetOpt("Attribute scaling", "More damage dealt per 100 ms", "Damage dealt grows by this share for each 100 ms of the shooter's lag.", 0f, 1f, 0.05f)]
        public float damageDealtPer100 = 0f;
        [NetOpt("Attribute scaling", "Less damage taken per 100 ms", "Damage taken falls by this share for each 100 ms of the victim's lag.", 0f, 0.5f, 0.05f)]
        public float damageTakenPer100 = 0f;
        [NetOpt("Attribute scaling", "Scaling starts above (ms)", "Lag below this gets no scaling and no assistance.", 0, 300, 10)]
        public float scalingFloorMs = 0f;

        // ---------------------------------------------------------------- match
        [NetOpt("Match", "Killcam", "Show the killer's view after a death.")]
        public bool killcam = true;
        [NetOpt("Match", "Friendly fire", "Team mates can hurt each other.")]
        public bool friendlyFire = false;
        [NetOpt("Match", "Log every shot", "Write one line per shot with lag, rewind and both results.")]
        public bool logShots = true;
        [NetOpt("Match", "Smooth slide", "A slide brakes evenly and keeps its speed at the end.")]
        public bool smoothSlide = OwnSmoothSlide;
        [NetOpt("Match", "Stopped by obstacles", "A soldier who runs into something slows down and stops sprinting.")]
        public bool blockedSpeed = OwnBlockedSpeed;
        [NetOpt("Match", "Hold to stairs and ramps", "Soldiers stay on the ground on the way down stairs and slopes.")]
        public bool stairHold = OwnStairHold;
        [NetOpt("Match", "No fire against a wall", "A soldier who leans on a wall he faces cannot fire or raise the sight.")]
        public bool wallBlock = OwnWallBlock;
        [NetOpt("Match", "Hard landings", "A fall from high up is landed in the knees or on a hand, and the gun is down for a moment.")]
        public bool falls = OwnFalls;
        [NetOpt("Match", "Great explosions", "Extra explosive barrels and one great fuel tank or tanker per map with shockwave.")]
        public bool greatExplosions = OwnGreatExplosions;
        [NetOpt("Match", "Executions", "Knife strikes from behind or against an off-guard target play a close-quarters execution.")]
        public bool executions = OwnExecutions;

        /// <summary>What the match rules above start with on the host's PC: its own run switches (LR2MoveRules/LR2GreatBlastGate/LR2ExecutionGate set these;
        /// this file knows nothing of the game, so that console tests can build it).</summary>
        public static bool OwnSmoothSlide = true, OwnBlockedSpeed = true, OwnStairHold = true, OwnWallBlock = true, OwnFalls = true, OwnGreatExplosions = true, OwnExecutions = true;

        // ================================================================ reflection table
        public sealed class Option
        {
            public FieldInfo Field;
            public NetOptAttribute Info;
            public string Name => Field.Name;
        }

        private static List<Option> _options;
        public static IReadOnlyList<Option> Options
        {
            get
            {
                if (_options != null) return _options;
                _options = new List<Option>();
                foreach (var f in typeof(NetSettings).GetFields(BindingFlags.Public | BindingFlags.Instance))
                {
                    var a = (NetOptAttribute)Attribute.GetCustomAttribute(f, typeof(NetOptAttribute));
                    if (a != null) _options.Add(new Option { Field = f, Info = a });
                }
                // GetFields gives declaration order on Mono and .NET, but nothing promises it; MetadataToken does.
                _options.Sort((x, y) => x.Field.MetadataToken.CompareTo(y.Field.MetadataToken));
                return _options;
            }
        }

        public static IEnumerable<string> Groups
        {
            get
            {
                var seen = new HashSet<string>();
                foreach (var o in Options) if (seen.Add(o.Info.Group)) yield return o.Info.Group;
            }
        }

        public string GetText(Option o)
        {
            object v = o.Field.GetValue(this);
            if (v is float f) return f.ToString("0.###", CultureInfo.InvariantCulture);
            if (v is bool b) return b ? "1" : "0";
            return Convert.ToString(v, CultureInfo.InvariantCulture);
        }

        public bool SetText(Option o, string text)
        {
            try
            {
                var t = o.Field.FieldType;
                if (t == typeof(bool)) o.Field.SetValue(this, text == "1" || string.Equals(text, "true", StringComparison.OrdinalIgnoreCase) || string.Equals(text, "on", StringComparison.OrdinalIgnoreCase));
                else if (t == typeof(int))
                {
                    double d = Math.Round(double.Parse(text, CultureInfo.InvariantCulture));
                    if (!(d >= int.MinValue && d <= int.MaxValue)) return false;
                    o.Field.SetValue(this, (int)d);
                }
                else if (t == typeof(float))
                {
                    float f = float.Parse(text, CultureInfo.InvariantCulture);
                    if (float.IsNaN(f) || float.IsInfinity(f)) return false;
                    o.Field.SetValue(this, f);
                }
                else if (t.IsEnum)
                {
                    object v = int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? Enum.ToObject(t, n) : Enum.Parse(t, text, true);
                    if (!Enum.IsDefined(t, v)) return false;
                    o.Field.SetValue(this, v);
                }
                else return false;
                return true;
            }
            catch (Exception) { return false; }
        }

        public static Option Find(string name)
        {
            foreach (var o in Options) if (string.Equals(o.Name, name, StringComparison.OrdinalIgnoreCase)) return o;
            return null;
        }

        /// <summary>All settings as "name=value;..." text: the wire form, the saved form and the log form.</summary>
        public string Serialize()
        {
            var sb = new StringBuilder(2048);
            foreach (var o in Options) sb.Append(o.Name).Append('=').Append(GetText(o)).Append(';');
            return sb.ToString();
        }

        /// <summary>Reads "name=value;..." text. Unknown names are skipped, missing names keep their value.</summary>
        public int Apply(string text)
        {
            int applied = 0;
            if (string.IsNullOrEmpty(text)) return 0;
            foreach (string part in text.Split(';'))
            {
                int eq = part.IndexOf('=');
                if (eq <= 0) continue;
                var o = Find(part.Substring(0, eq).Trim());
                if (o != null && SetText(o, part.Substring(eq + 1).Trim())) applied++;
            }
            return applied;
        }

        /// <summary>Takes the settings that another PC sent. A value that differs from the one here is brought into the range its
        /// page allows. A value that is the same stays, so what the server's owner set past a range by a run flag is kept.</summary>
        public void TakeLimited(NetSettings sent)
        {
            foreach (var o in Options)
            {
                object v = o.Field.GetValue(sent);
                if (Equals(v, o.Field.GetValue(this))) continue;
                if (v is float f)
                {
                    if (float.IsNaN(f) || float.IsInfinity(f)) continue;
                    v = Math.Max(o.Info.Min, Math.Min(o.Info.Max, f));
                }
                else if (v is int n) v = (int)Math.Max(o.Info.Min, Math.Min(o.Info.Max, n));
                else if (v is Enum && !Enum.IsDefined(o.Field.FieldType, v)) continue;
                o.Field.SetValue(this, v);
            }
        }

        public NetSettings Clone()
        {
            var c = new NetSettings();
            foreach (var o in Options) o.Field.SetValue(c, o.Field.GetValue(this));
            return c;
        }

        /// <summary>A short number that changes when any setting changes (FNV-1a of the text form).</summary>
        public uint Hash()
        {
            uint h = 2166136261u;
            foreach (char ch in Serialize()) { h ^= ch; h *= 16777619u; }
            return h;
        }

        // ================================================================ presets
        public static readonly string[] PresetNames =
        {
            "Modern shooter", "Raw", "Prediction only", "Classic", "Favor the target", "Equal delay", "Adaptive delay", "Custom"
        };

        public static string PresetHelp(string name)
        {
            switch (name)
            {
                case "Modern shooter": return "Self-prediction, interpolation and time warp with a limit: what most shooters ship.";
                case "Raw": return "No compensation: you move and shoot when the server answers, and others are shown as they arrive.";
                case "Prediction only": return "Self-prediction and interpolation, no time warp: the setup of the peeker's advantage study.";
                case "Classic": return "Self-prediction, interpolation and full time warp with no conditions.";
                case "Favor the target": return "Time warp with half the lag for each side, a low limit and the cover veto.";
                case "Equal delay": return "Everyone is raised to the highest lag for the whole match.";
                case "Adaptive delay": return "The player with less lag is delayed only while players can interact, with a 1 s ramp.";
                default: return "Your own mix of switches.";
            }
        }

        public static NetSettings Preset(string name)
        {
            var s = new NetSettings();
            switch (name)
            {
                case "Raw":
                    s.predictMovement = false; s.predictWeapon = false; s.timeWarp = false;
                    s.remoteMode = NetRemoteMode.LatestState; s.concealGunEffects = false; s.concealHitReaction = false;
                    break;
                case "Prediction only":
                    s.timeWarp = false;
                    break;
                case "Classic":
                    s.rewindCapMs = 1000f; s.interpDelayMode = NetInterpDelayMode.Fixed; s.interpDelayMs = 100f;
                    break;
                case "Favor the target":
                    s.rewindShare = 0.5f; s.rewindCapMs = 120f; s.coverVeto = true;
                    break;
                case "Equal delay":
                    s.incomingDelay = NetDelayMode.EqualizeToHighest;
                    break;
                case "Adaptive delay":
                    s.incomingDelay = NetDelayMode.Adaptive;
                    break;
            }
            return s;
        }
    }
}
