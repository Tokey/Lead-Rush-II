using System;
using System.Collections.Generic;
using System.Globalization;

namespace LR2.AI.LLM
{
    /// <summary>
    /// Asks for the plans of one match: when, which model, and what to do with whatever comes back. The network code only carries what
    /// this class wants to send. It counts everything for the log and has one true sentence about the state for the player.
    /// </summary>
    public sealed class LlmAsker
    {
        public readonly LlmBudget budget;
        public readonly LlmPacer pacer;
        private readonly string[] _models;
        private readonly int _matchesToCome;
        private readonly int _wanted;

        public bool HasKey = true;
        public bool InFlight { get; private set; }
        /// <summary>The model asked last.</summary>
        public string Model { get; private set; } = "";

        // ------------------------------------------------------------------ counts of this match
        public int Requests { get; private set; }
        /// <summary>Answers with at least one usable plan.</summary>
        public int Answers { get; private set; }
        /// <summary>Plans handed to the bots.</summary>
        public int Plans { get; private set; }
        public int Unusable { get; private set; }
        private readonly Dictionary<LlmAnswer, int> _kinds = new Dictionary<LlmAnswer, int>();
        /// <summary>What stands in the way of the next question at the moment (Ok = nothing).</summary>
        public LlmAnswer Hindrance { get; private set; } = LlmAnswer.Ok;
        public double HindranceEnds { get; private set; }
        private LlmAnswer _lastTrouble = LlmAnswer.Ok;
        private double _nextLook;

        public LlmAsker(LlmBudget budget, string[] models, double matchSeconds, int matchesToCome, double now, int seed)
        {
            this.budget = budget;
            _models = models ?? Array.Empty<string>();
            _matchesToCome = Math.Max(1, matchesToCome);
            _wanted = LlmPacer.Wanted(matchSeconds);
            pacer = new LlmPacer(seed);
            pacer.Begin(now, budget.ForOneMatch(_models, now, _wanted, _matchesToCome));
        }

        public IReadOnlyList<string> Models => _models;
        public int Count(LlmAnswer kind) => _kinds.TryGetValue(kind, out int n) ? n : 0;

        /// <summary>True when a question should go out now. Call it a few times a second; it costs nothing while there is nothing to do.</summary>
        public bool Want(double now, double matchLeft, int tokens, out string model)
        {
            model = null;
            if (InFlight) return false;
            if (!HasKey) { Hindrance = LlmAnswer.BadKey; HindranceEnds = double.PositiveInfinity; return false; }
            if (now < _nextLook) return false;
            if (pacer.Allowed == 0)
            {
                // nothing was left of the day when the match began; the day gives its requests back one by one
                pacer.SetAllowed(budget.ForOneMatch(_models, now, _wanted, _matchesToCome));
                _nextLook = now + 5;
                if (pacer.Allowed == 0)
                {
                    budget.TryPick(_models, now, tokens, out _, out double until, out var why);
                    if (why != LlmAnswer.Ok) { Hindrance = why; HindranceEnds = now + until; }
                    return false;
                }
            }
            if (!pacer.Due(now, matchLeft)) return false;
            if (budget.TryPick(_models, now, tokens, out model, out double wait, out var reason))
            {
                Hindrance = LlmAnswer.Ok;
                return true;
            }
            if (reason != LlmAnswer.Ok)
            {
                Hindrance = reason;
                HindranceEnds = now + wait;
                _lastTrouble = reason;
            }
            _nextLook = now + Math.Min(5, Math.Max(0.2, wait));
            return false;
        }

        public void Sent(string model, double now)
        {
            InFlight = true;
            Model = model ?? "";
            Requests++;
            budget.Sent(Model, now);
        }

        /// <param name="plans">How many plans of the answer could be used.</param>
        public void Got(LlmReply r, int plans, double now, double matchLeft)
        {
            InFlight = false;
            if (r == null) r = new LlmReply { kind = LlmAnswer.NoNet, error = "no result" };
            budget.Got(Model, now, r);
            _kinds.TryGetValue(r.kind, out int n);
            _kinds[r.kind] = n + 1;
            if (plans > 0)
            {
                Answers++;
                Plans += plans;
                Hindrance = LlmAnswer.Ok;
                pacer.Used(now, matchLeft);
                return;
            }
            _lastTrouble = r.kind;
            if (r.HasText || r.kind == LlmAnswer.Empty || r.kind == LlmAnswer.Ok || r.kind == LlmAnswer.BadJson)
            {
                // the service has worked on it, so it counts; one more try soon, but not again and again
                Unusable++;
                if (r.kind == LlmAnswer.Ok) { budget.Useless(Model, now); _lastTrouble = LlmAnswer.BadJson; }
                pacer.Used(now, matchLeft);
                if (Unusable <= 2) pacer.Again(now, 6);
                return;
            }
            // refused or no connection: nothing was used up; the budget knows how long this model has to rest and whether another is free
            pacer.Again(now, 1.2);
        }

        /// <summary>The request was lost with the scene or the network code.</summary>
        public void Dropped(double now)
        {
            if (!InFlight) return;
            InFlight = false;
            pacer.Again(now, 5);
        }

        // ------------------------------------------------------------------ for the player
        private static string Why(LlmAnswer a)
        {
            switch (a)
            {
                case LlmAnswer.Day:
                case LlmAnswer.TokensDay: return "THE LIMIT OF THE DAY IS REACHED";
                case LlmAnswer.Minute:
                case LlmAnswer.Tokens: return "THE LIMIT OF THE MINUTE IS REACHED";
                case LlmAnswer.Gone: return "NO MODEL OF THE LIST EXISTS ANY MORE";
                case LlmAnswer.BadKey: return "THE KEY WAS NOT ACCEPTED";
                case LlmAnswer.NoNet: return "NO CONNECTION";
                case LlmAnswer.Slow: return "THE SERVICE DID NOT ANSWER IN TIME";
                case LlmAnswer.TooLarge: return "THE QUESTION WAS TOO LONG FOR THE MODEL";
                case LlmAnswer.Busy:
                case LlmAnswer.Server: return "THE SERVICE HAD AN ERROR";
                case LlmAnswer.BadJson:
                case LlmAnswer.Empty:
                case LlmAnswer.Other: return "THE ANSWERS COULD NOT BE READ";
                default: return "";
            }
        }

        /// <summary>One true line about this match: whether the language model has given the bots anything. Plain capitals for the HUD
        /// and the table at the end.</summary>
        public string StateLine(bool over)
        {
            var ci = CultureInfo.InvariantCulture;
            string own = over ? "THE BOTS PLAYED ON THEIR OWN PLANS" : "THE BOTS PLAY ON THEIR OWN PLANS";
            if (!HasKey) return "LLM: NO KEY FOUND. " + own + ".";
            if (Answers > 0)
            {
                string line = "LLM: " + Answers.ToString(ci) + (Answers == 1 ? " ANSWER, " : " ANSWERS, ") + Plans.ToString(ci) + (Plans == 1 ? " PLAN" : " PLANS");
                int bad = Requests - Answers - (InFlight ? 1 : 0);
                if (bad > 0) line += ", " + bad.ToString(ci) + (bad == 1 ? " REQUEST WITHOUT USE" : " REQUESTS WITHOUT USE");
                return line + ".";
            }
            var trouble = Hindrance != LlmAnswer.Ok ? Hindrance : _lastTrouble;
            string why = Why(trouble);
            if (over || why.Length > 0)
                return "LLM: NO ANSWER " + (over ? "IN THIS MATCH" : "SO FAR") + (why.Length > 0 ? " (" + why + ")" : "") + ". " + own + ".";
            return InFlight ? "LLM: FIRST QUESTION ASKED." : "LLM: NO QUESTION ASKED YET.";
        }

        /// <summary>The same as a short tag for a narrow place.</summary>
        public string ShortState()
        {
            if (!HasKey) return "no key";
            if (Answers > 0) return Answers.ToString(CultureInfo.InvariantCulture) + " answers";
            var trouble = Hindrance != LlmAnswer.Ok ? Hindrance : _lastTrouble;
            return trouble == LlmAnswer.Ok ? "waiting" : trouble.ToString().ToLowerInvariant();
        }

        public string CountsJson()
        {
            var sb = new System.Text.StringBuilder("{");
            foreach (var kv in _kinds)
            {
                if (sb.Length > 1) sb.Append(',');
                sb.Append('"').Append(char.ToLowerInvariant(kv.Key.ToString()[0])).Append(kv.Key.ToString().Substring(1)).Append("\":").Append(kv.Value);
            }
            return sb.Append('}').ToString();
        }
    }
}
