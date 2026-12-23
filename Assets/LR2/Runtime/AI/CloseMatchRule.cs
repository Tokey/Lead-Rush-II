using System;
using System.Text;

namespace LR2.AI
{
    /// <summary>
    /// 12-23 (user: "the bots should try to keep the score within between 40-55% coming up and down during the match constantly"): the rule of
    /// an adaptive match. Share = the player's points / (his points + those of his strongest rival); in a team match the points of the teams.
    /// The rule does not hold the share still. It follows a goal that goes up and down in waves of 40 to 90 s, so that both sides lead
    /// and come back, and it lets the last part of the match open. It only says how strong the bots should be and how many may go for the
    /// player; <see cref="CloseMatch"/> gives that to the bots, between fights only. No Unity in here: the match simulator runs this same file.
    /// </summary>
    public sealed class CloseMatchRule
    {
        // ---- the numbers to tune
        /// <summary>The goal moves between these shares.</summary>
        public const float LowShare = 0.42f, HighShare = 0.54f;
        /// <summary>From one turn of the wave to the next (half a wave), in seconds.</summary>
        public const float HalfWaveMin = 20f, HalfWaveMax = 45f;
        /// <summary>Levels an adaptive bot can have: 0 Recruit of old, 2 Hardened, 4 God; below 0 see <see cref="SoftTier"/>.</summary>
        public const float MinLevel = -0.8f, MaxLevel = 3.9f;
        /// <summary>Levels of change when the score is one step (<see cref="Step"/>, 2 to 4 points) away from the goal.</summary>
        public const float Gain = 1.0f;
        /// <summary>How fast the middle level is learned, in levels per second at one step.</summary>
        public const float Learn = 0.035f;
        /// <summary>Under this share the bots ease at once.</summary>
        public const float Floor = 0.40f;
        /// <summary>From this part of the match on the wave gets smaller, and from the second one on the level rests at the middle.</summary>
        public const float EndFrom = 0.80f, OpenFrom = 0.93f;
        /// <summary>What a player is worth of whom nothing is known yet.</summary>
        public const float NewPlayer = 1.0f;
        /// <summary>The middle level of a first match: lower against a crowd, where the best of many rivals sets the pace.</summary>
        public static float FirstBase(float playerLevel, bool freeForAll, int rivals) => playerLevel - (freeForAll && rivals > 1 ? Math.Min(0.9f, 0.15f * rivals) : 0f);

        // ---- what the bots read
        /// <summary>The level of the bots that play against the player.</summary>
        public float Level { get; private set; }
        /// <summary>The level of adaptive bots in the player's own team: about his own at the start of the match, better while he is behind the goal,
        /// never worse than at the start.</summary>
        public float AllyLevel { get; private set; }
        /// <summary>How many bots at once may go for the player without seeing him.</summary>
        public int Hunters { get; private set; } = 2;
        /// <summary>-1.5 to 1.5: how far the player is behind the goal (+) or ahead of it (-), in steps.</summary>
        public float Need { get; private set; }
        /// <summary>Three deaths in a row: the player gets room until his next kill.</summary>
        public bool Breather { get; private set; }
        /// <summary>The level of <see cref="Level"/> at which the score stays even, learned in the match and kept for the next one.</summary>
        public float Base { get; private set; }
        /// <summary>The level of a bot this player wins every second fight against, learned from his own kills and deaths.</summary>
        public float PlayerLevel { get; private set; }
        public string Why { get; private set; } = "Even match";
        /// <summary>Seconds of play so far.</summary>
        public float Seconds => _t;

        // ---- what it saw
        public float Share { get; private set; } = 0.5f;
        public float GoalShare { get; private set; } = 0.5f;
        public int DeathsInRow { get; private set; }
        public int KillsInRow { get; private set; }

        private readonly Random _dice;
        private readonly float _limit, _seconds;
        private float _t, _from, _to, _turnAt, _nextTurn = -1f;
        private bool _up;
        private float _kills, _deaths;       // both fade with a time of 45 s
        private float _breatherSince;
        private readonly float _ally;

        public CloseMatchRule(int seed, float scoreLimit, float seconds, float baseLevel, float playerLevel)
        {
            _dice = new Random(seed);
            _limit = Math.Max(1f, scoreLimit);
            _seconds = Math.Max(30f, seconds);
            Base = Clamp(baseLevel, MinLevel + 0.3f, MaxLevel - 0.4f);
            Level = Base;
            PlayerLevel = Clamp(playerLevel, MinLevel, MaxLevel);
            _ally = Clamp(PlayerLevel + 0.1f, 0.3f, 2.6f);
            AllyLevel = _ally;
            _up = _dice.NextDouble() < 0.5;
        }

        private static float Clamp(float v, float a, float b) => v < a ? a : v > b ? b : v;
        private float Range(float a, float b) => a + (b - a) * (float)_dice.NextDouble();

        private float Expected() => 1f / (1f + (float)Math.Exp(-0.9 * (PlayerLevel - Level)));

        public void Killed()
        {
            _kills += 1f;
            PlayerLevel = Clamp(PlayerLevel + 0.22f * (1f - Expected()), MinLevel, MaxLevel);
            KillsInRow++;
            DeathsInRow = 0;
            Breather = false;
        }

        public void Died()
        {
            _deaths += 1f;
            PlayerLevel = Clamp(PlayerLevel - 0.22f * Expected(), MinLevel, MaxLevel);
            DeathsInRow++;
            KillsInRow = 0;
            if (DeathsInRow >= 3 && !Breather) { Breather = true; _breatherSince = _t; }
        }

        /// <summary>The next turn of the wave, as a lead in points. It asks for no more points than fall in the time.</summary>
        private void NextTurn(float n, float perSecond, float lead)
        {
            float half = Range(HalfWaveMin, HalfWaveMax), points = n + perSecond * half;
            float reach = 1f + 0.30f * perSecond * half;
            _up = !_up;
            float share = _up ? Range(0.505f, HighShare) : Range(LowShare, 0.465f);
            float to = (2f * share - 1f) * points;
            to = _up ? Clamp(to, Math.Min(1f, reach), reach) : Clamp(to, -reach, -1f);
            _from = _nextTurn < 0f ? lead : _to;
            _to = to;
            _turnAt = _t;
            _nextTurn = _t + half;
        }

        /// <summary>Call about twice a second. <paramref name="t"/>: seconds of play.</summary>
        public void Tick(float t, float mine, float rival)
        {
            float dt = Clamp(t - _t, 0f, 2f);
            _t = t;
            float fade = (float)Math.Exp(-dt / 45f);
            _kills *= fade;
            _deaths *= fade;
            float n = mine + rival, lead = mine - rival;
            float perSecond = (n + 4f) / (t + 20f);             // a guess at first, the pace of the match later
            if (_nextTurn < 0f || t >= _nextTurn) NextTurn(n, perSecond, lead);

            float part = Math.Max(Math.Max(mine, rival) / _limit, t / _seconds);
            float open = 1f - Clamp((part - EndFrom) / (OpenFrom - EndFrom), 0f, 1f);     // 1 in the match, 0 near its end
            float w = _nextTurn > _turnAt ? Clamp((t - _turnAt) / (_nextTurn - _turnAt), 0f, 1f) : 1f;
            float goal = _from + (_to - _from) * (0.5f - 0.5f * (float)Math.Cos(Math.PI * w));
            goal = goal * (0.4f + 0.6f * open) + 0.6f * (1f - open);     // near the end the goal is close to a tie, half a point for the player
            float step = Step(perSecond);
            Need = Clamp((goal - lead) / step, -1.5f, 1.5f);
            Share = n > 0f ? mine / n : 0.5f;
            GoalShare = n > 0f ? Clamp(0.5f + 0.5f * goal / Math.Max(n, 1f), 0.3f, 0.7f) : 0.5f;

            // the middle level: learned from the score itself, not from the wave
            float off = Clamp((-0.02f * Math.Min(n, 40f) - lead) / step, -1.5f, 1.5f);
            bool low = n >= 8f && Share < Floor;
            Base = Clamp(Base - Learn * (low ? 2f : 1f) * off * dt, MinLevel + 0.3f, MaxLevel - 0.4f);

            float level = Base - Gain * Need * (0.35f + 0.65f * open);
            Why = Need > 0.35f ? "Room to come back" : Need < -0.35f ? "Rivals push back" : "Even match";
            if (low)
            {
                level -= 0.6f * Clamp((Floor - Share) / 0.06f, 0.3f, 1f);
                Why = "Far behind, easing";
            }
            // the last minute of fights, whatever the score says
            float balance = _kills - _deaths;
            if (_kills + _deaths >= 3f) level += Clamp(0.12f * balance, -0.4f, 0.3f);
            if (KillsInRow >= 4) level += 0.2f;
            if (Breather && t - _breatherSince > 45f) Breather = false;
            if (Breather) { level -= 0.8f; Why = "Breather after three deaths"; }
            else if (DeathsInRow == 2) level -= 0.3f;
            Level = Clamp(level, MinLevel, MaxLevel);
            AllyLevel = Clamp(_ally + 0.7f * Math.Max(0f, Need) + (Breather ? 0.3f : 0f), 0.3f, 3.4f);
            Hunters = Breather || low || Need > 0.45f ? 1 : Need < -0.45f || KillsInRow >= 5 ? 3 : 2;
        }

        /// <summary>How many points of lead count as one step: a match with more points in the same time swings further.</summary>
        private static float Step(float perSecond) => Clamp(1f + 10f * perSecond, 2f, 4f);

        /// <summary>
        /// What a rival gets on top of <see cref="Level"/>: the one in front of the other rivals a little less, those behind a little more, so that no
        /// single bot (or bot team) runs away. <paramref name="points"/> his, <paramref name="others"/> the mean of the other rivals.
        /// </summary>
        public float RivalOffset(float points, float others, bool leads)
        {
            float ahead = Clamp((points - others) / 2.5f, -0.6f, 1.2f);
            return -0.6f * ahead - (leads && Need > 0.2f ? 0.35f * Math.Min(1f, Need) : 0f);
        }

        // ---- the log: one entry every two seconds of play
        private readonly StringBuilder _log = new StringBuilder(4096);
        private float _logAt;
        public void Log(float mine, float rival)
        {
            if (_t < _logAt) return;
            _logAt = _t + 2f;
            var c = System.Globalization.CultureInfo.InvariantCulture;
            if (_log.Length > 0) _log.Append(',');
            _log.Append('[').Append(_t.ToString("0.0", c)).Append(',').Append(mine.ToString("0", c)).Append(',').Append(rival.ToString("0", c)).Append(',')
                .Append(GoalShare.ToString("0.000", c)).Append(',').Append(Need.ToString("0.00", c)).Append(',').Append(Base.ToString("0.00", c)).Append(',')
                .Append(Level.ToString("0.00", c)).Append(',').Append(AllyLevel.ToString("0.00", c)).Append(',').Append(Hunters).Append(',')
                .Append(DeathsInRow).Append(',').Append(Breather ? 1 : 0).Append(']');
        }
        public const string LogColumns = "t_s,mine,rival,goal_share,need,base,level,ally_level,hunters,deaths_in_row,breather";
        public string LogRows => "[" + _log + "]";
    }
}
