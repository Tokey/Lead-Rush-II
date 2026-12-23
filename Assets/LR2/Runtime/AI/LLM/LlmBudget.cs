using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace LR2.AI.LLM
{
    /// <summary>Real seconds since the game started. The limits of the service run on, whatever the game clock does.</summary>
    public static class LlmClock
    {
        private static readonly Stopwatch Watch = Stopwatch.StartNew();
        public static double Now => Watch.Elapsed.TotalSeconds;
    }

    /// <summary>
    /// What may still be asked of the language service. One for the whole game, kept from match to match: it knows for every model how
    /// many requests a minute, requests a day and tokens a minute are allowed and used (learned from the headers of the answers and
    /// from the text of a refusal), which models are gone, and how long to leave the service alone after an error. Every time is a
    /// time of the caller, so a test can run a day in a second.
    /// </summary>
    public sealed class LlmBudget
    {
        public static LlmBudget Shared { get; private set; } = new LlmBudget();
        public static void StartOver() => Shared = new LlmBudget();

        /// <summary>Limits of the free plan (December 2026), used until the service itself says something else.</summary>
        public const int UsualMinute = 10, UsualDay = 100;
        /// <summary>Requests of a minute that are never used: another program may use the same key, and two clocks are never the same.</summary>
        public const int KeepBack = 2;
        /// <summary>Shortest time between two requests (s).</summary>
        public const double SmallestGap = 2.0;

        public sealed class Model
        {
            public readonly string name;
            public int minuteLimit = UsualMinute, dayLimit = UsualDay, tokenLimit;
            /// <summary>True when the service has named the limit itself.</summary>
            public bool minuteSaid, daySaid;
            public bool gone;
            public string goneWhy = "";
            public double blockedUntil;
            public LlmAnswer blockedBy = LlmAnswer.Ok;
            public int sent, answered, refused, failed;
            internal double dayLeft = -1, dayLeftAt, tokensLeft = -1, tokensLeftAt;
            internal int inARow;
            internal readonly List<double> times = new List<double>();

            public Model(string name) => this.name = name;

            /// <summary>Requests of the day that should be left now. They come back one by one, not all at midnight.</summary>
            public double DayLeft(double now)
            {
                double full = dayLimit;
                if (dayLeft < 0) return full;
                return Math.Min(full, dayLeft + Math.Max(0, now - dayLeftAt) * full / 86400.0);
            }

            internal int InLastMinute(double now)
            {
                times.RemoveAll(t => now - t >= 60.0);
                return times.Count;
            }
        }

        private readonly Dictionary<string, Model> _models = new Dictionary<string, Model>(StringComparer.Ordinal);
        private double _lastSent = -1e9;
        private double _netUntil;
        private LlmAnswer _netWhy = LlmAnswer.NoNet;
        private int _netFails, _slowInARow;

        /// <summary>The key was turned down. No further request makes sense until there is another one.</summary>
        public bool KeyRefused { get; private set; }
        public bool NetDown(double now) => now < _netUntil;
        public IEnumerable<Model> Models => _models.Values;

        public Model Of(string name)
        {
            name ??= "";
            if (!_models.TryGetValue(name, out var m)) _models[name] = m = new Model(name);
            return m;
        }

        public void NewKey() => KeyRefused = false;

        // ------------------------------------------------------------------ may I ask?
        /// <summary>Whether this model can be asked now; if not, when again and why not.</summary>
        public bool Ready(string name, double now, int tokens, out double wait, out LlmAnswer why)
        {
            wait = 0; why = LlmAnswer.Ok;
            if (KeyRefused) { wait = double.PositiveInfinity; why = LlmAnswer.BadKey; return false; }
            if (now < _netUntil) { wait = _netUntil - now; why = _netWhy; return false; }
            var m = Of(name);
            if (m.gone) { wait = double.PositiveInfinity; why = LlmAnswer.Gone; return false; }
            if (now < m.blockedUntil) { wait = m.blockedUntil - now; why = m.blockedBy; return false; }
            double left = m.DayLeft(now);
            if (left < 1.0)
            {
                wait = (1.0 - left) * 86400.0 / Math.Max(1, m.dayLimit);
                why = LlmAnswer.Day;
                return false;
            }
            int most = Math.Max(1, m.minuteLimit - KeepBack);
            if (m.InLastMinute(now) >= most)
            {
                wait = Math.Max(0.1, 60.0 - (now - m.times[m.times.Count - most]));
                why = LlmAnswer.Minute;
                return false;
            }
            if (m.tokenLimit > 0 && m.tokensLeft >= 0 && tokens > 0)
            {
                double have = Math.Min(m.tokenLimit, m.tokensLeft + (now - m.tokensLeftAt) * m.tokenLimit / 60.0);
                double need = Math.Min(tokens, m.tokenLimit * 0.95);
                if (have < need)
                {
                    wait = Math.Max(0.1, (need - have) * 60.0 / m.tokenLimit);
                    why = LlmAnswer.Tokens;
                    return false;
                }
            }
            double gap = _lastSent + SmallestGap - now;
            if (gap > 0) { wait = gap; why = LlmAnswer.Ok; return false; }
            return true;
        }

        /// <summary>The first model of the list that can be asked now. If there is none: how long until one can, and what stands in the way
        /// of the one that is free first.</summary>
        public bool TryPick(IReadOnlyList<string> models, double now, int tokens, out string model, out double wait, out LlmAnswer why)
        {
            model = null; wait = double.PositiveInfinity; why = LlmAnswer.Gone;
            if (models == null) return false;
            for (int i = 0; i < models.Count; i++)
            {
                if (Ready(models[i], now, tokens, out double w, out var y)) { model = models[i]; wait = 0; why = LlmAnswer.Ok; return true; }
                if (y == LlmAnswer.Ok) { wait = w; why = y; return false; }      // only the short gap: do not jump to the next model for it
                if (i == 0 || w < wait) { wait = w; why = y; }
            }
            return false;
        }

        /// <summary>Requests one match may use: what is left of the day over all models, shared among the matches still to come.</summary>
        public int ForOneMatch(IReadOnlyList<string> models, double now, int wanted, int matchesToCome)
        {
            if (models == null || KeyRefused) return 0;
            double left = 0;
            foreach (string name in models)
            {
                var m = Of(name);
                if (m.gone || (now < m.blockedUntil && m.blockedUntil - now > 240)) continue;
                left += Math.Max(0, m.DayLeft(now));
            }
            if (left < 1) return 0;
            return Math.Max(1, Math.Min(wanted, (int)(left / Math.Max(1, matchesToCome))));
        }

        // ------------------------------------------------------------------ what happened
        public void Sent(string name, double now)
        {
            var m = Of(name);
            m.sent++;
            m.times.Add(now);
            _lastSent = now;
            m.dayLeft = Math.Max(0, m.DayLeft(now) - 1);
            m.dayLeftAt = now;
        }

        public void Got(string name, double now, LlmReply r)
        {
            var m = Of(name);
            if (r == null) return;
            if (r.status > 0) _netFails = _slowInARow = 0;
            if (r.dayLimit > 0) { m.dayLimit = r.dayLimit; m.daySaid = true; }
            if (r.dayLeft >= 0) { m.dayLeft = r.dayLeft; m.dayLeftAt = now; }
            if (r.tokenLimit > 0) m.tokenLimit = r.tokenLimit;
            if (r.tokensLeft >= 0) { m.tokensLeft = r.tokensLeft; m.tokensLeftAt = now; }

            void Block(double seconds) { m.blockedUntil = Math.Max(m.blockedUntil, now + seconds); m.blockedBy = r.kind; }
            // the same trouble again and again (somebody else uses the same key, the service is ill): leave it alone for longer each time
            double Patience(double first, double most)
            {
                m.inARow = Math.Min(m.inARow + 1, 8);
                return Math.Min(most, first * Math.Pow(2, m.inARow - 1));
            }
            switch (r.kind)
            {
                case LlmAnswer.Ok:
                    m.answered++;
                    m.inARow = 0;
                    KeyRefused = false;
                    return;
                case LlmAnswer.Minute:
                    m.refused++;
                    if (r.limit > 0) { m.minuteLimit = r.limit; m.minuteSaid = true; }
                    Block(Math.Max(r.waitSec > 0 ? r.waitSec : 12, Patience(4, 75)) + 0.5);
                    return;
                case LlmAnswer.Tokens:
                    m.refused++;
                    if (r.limit > 0) m.tokenLimit = r.limit;
                    Block(Math.Max(r.waitSec > 0 ? r.waitSec : 20, Patience(4, 75)) + 0.5);
                    return;
                case LlmAnswer.Day:
                    m.refused++;
                    if (r.limit > 0) { m.dayLimit = r.limit; m.daySaid = true; }
                    m.dayLeft = 0;
                    m.dayLeftAt = now;
                    Block((r.waitSec > 0 ? r.waitSec : 86400.0 / Math.Max(1, m.dayLimit)) + 1);
                    return;
                case LlmAnswer.TokensDay:
                    m.refused++;
                    Block((r.waitSec > 0 ? r.waitSec : 900) + 1);
                    return;
                case LlmAnswer.Gone:
                    m.failed++;
                    m.gone = true;
                    m.goneWhy = r.error;
                    return;
                case LlmAnswer.BadKey:
                    m.failed++;
                    KeyRefused = true;
                    return;
                case LlmAnswer.TooLarge:
                    m.failed++;
                    Block(600);
                    return;
                case LlmAnswer.NoNet:
                    m.failed++;
                    _netFails = Math.Min(_netFails + 1, 8);
                    _netUntil = now + Math.Min(120, 5 * Math.Pow(2, _netFails - 1));
                    _netWhy = r.kind;
                    return;
                case LlmAnswer.Busy:
                case LlmAnswer.Server:
                case LlmAnswer.Slow:
                    m.failed++;
                    Block(Math.Max(r.waitSec, Patience(15, 180)));
                    if (r.kind == LlmAnswer.Slow && ++_slowInARow >= 3)      // not the model, the way there: do not go through the list again and again
                    {
                        _slowInARow = Math.Min(_slowInARow, 8);
                        _netUntil = now + Math.Min(150, 30 * Math.Pow(2, _slowInARow - 3));
                        _netWhy = r.kind;
                    }
                    return;
                default:                                             // an answer that was worth nothing
                    m.failed++;
                    m.inARow = Math.Min(m.inARow + 1, 8);
                    if (m.inARow >= 3) Block(120);
                    return;
            }
        }

        /// <summary>The answer came but nothing in it could be used: three times in a row and the next model gets its turn.</summary>
        public void Useless(string name, double now)
        {
            var m = Of(name);
            m.inARow = Math.Min(m.inARow + 1, 8);
            if (m.inARow < 3) return;
            m.blockedUntil = Math.Max(m.blockedUntil, now + 120);
            m.blockedBy = LlmAnswer.BadJson;
        }

        /// <summary>The state of every model that was used, for Meta and the log.</summary>
        public string ToJson(double now)
        {
            var sb = new StringBuilder(256);
            sb.Append('[');
            foreach (var m in _models.Values)
            {
                if (sb.Length > 1) sb.Append(',');
                sb.Append("{\"model\":\"").Append(LlmJson.Escape(m.name)).Append("\",\"sent\":").Append(m.sent).Append(",\"answered\":").Append(m.answered)
                  .Append(",\"refused\":").Append(m.refused).Append(",\"failed\":").Append(m.failed)
                  .Append(",\"minuteLimit\":").Append(m.minuteLimit).Append(",\"minuteLimitSaid\":").Append(m.minuteSaid ? "true" : "false")
                  .Append(",\"dayLimit\":").Append(m.dayLimit).Append(",\"dayLimitSaid\":").Append(m.daySaid ? "true" : "false")
                  .Append(",\"dayLeft\":").Append(LlmJson.Number(Math.Round(m.DayLeft(now), 1)))
                  .Append(",\"tokenLimit\":").Append(m.tokenLimit).Append(",\"gone\":").Append(m.gone ? "true" : "false").Append('}');
            }
            return sb.Append(']').ToString();
        }
    }

    /// <summary>
    /// When a match asks for new plans. The requests it may use are spread over its length; something big (somebody died, it has
    /// been quiet for long) brings the next one forward, but never closer than <see cref="Shortest"/> to the last and never so far that
    /// the end of the match goes without.
    /// </summary>
    public sealed class LlmPacer
    {
        public const double Shortest = 25, UsualShortest = 38, Longest = 95, LastBeforeEnd = 25;
        /// <summary>What a match of five minutes would like to have.</summary>
        public const double SecondsPerRequest = 52;

        private readonly MindRandom _r;
        private double _next, _soonest;
        private float _urge;

        public int Allowed { get; private set; }
        public int Asked { get; private set; }
        public double NextAt => _next;
        public bool Urged => _urge >= 1f;

        public LlmPacer(int seed) => _r = new MindRandom(seed);

        /// <summary>Requests a match of this length would like to have.</summary>
        public static int Wanted(double matchSeconds) =>
            Math.Max(2, Math.Min(12, (int)Math.Ceiling(Math.Max(30, matchSeconds) / SecondsPerRequest)));

        public void Begin(double now, int allowed)
        {
            Allowed = allowed;
            Asked = 0;
            _urge = 0f;
            _next = _soonest = now + _r.Range(0.5f, 3f);
        }

        public void SetAllowed(int allowed) => Allowed = Math.Max(Asked, allowed);

        /// <summary>Something happened that makes a new plan worth it; 1 = ask as soon as it is allowed.</summary>
        public void Urge(float weight) => _urge = Math.Min(3f, _urge + Math.Max(0f, weight));

        public bool Due(double now, double matchLeft)
        {
            if (Asked >= Allowed || matchLeft < LastBeforeEnd) return false;
            return now >= _next || (_urge >= 1f && now >= _soonest);
        }

        /// <summary>A request was used up (the service has worked on it).</summary>
        public void Used(double now, double matchLeft)
        {
            Asked++;
            _urge = 0f;
            int left = Allowed - Asked;
            double gap = left > 0 ? (matchLeft - LastBeforeEnd * 0.5) / (left + 0.5) : Longest;
            _next = now + Math.Min(Longest, Math.Max(UsualShortest, gap)) * _r.Range(0.88f, 1.12f);
            _soonest = now + Math.Max(Shortest, gap * 0.6);
        }

        /// <summary>Nothing came of it: again after this time, with whatever model is ready then.</summary>
        public void Again(double now, double seconds)
        {
            _next = now + Math.Max(1.0, seconds);
            _soonest = _next;
        }

        public string Describe(double now) =>
            Asked.ToString(CultureInfo.InvariantCulture) + " of " + Allowed.ToString(CultureInfo.InvariantCulture) + " requests, next in " +
            Math.Max(0, _next - now).ToString("0", CultureInfo.InvariantCulture) + " s";
    }
}
