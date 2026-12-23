using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using UnityEngine;

namespace LR2.AI.LLM
{
    // The mode Person: one commander for all LLM bots of a match, of whatever team. It asks for the plans of all of them in one request
    // (when and which model: LlmAsker), and gives each plan to the mind it was written for. It never moves a bot: a mind takes a plan when
    // it suits the person (MindCore), and without any answer everybody plays on his own plans.
    public partial class LLMCommander
    {
        private const float PersonTemperature = 0.9f;

        /// <summary>When to ask and what came of it; null in the three old modes.</summary>
        public LlmAsker Asker { get; private set; }

        private readonly List<BotMind> _asked = new List<BotMind>();
        private readonly List<PersonReport> _reports = new List<PersonReport>();
        private readonly List<string> _keys = new List<string>();
        private int _promptTokens;

        /// <summary>The commander of the LLM bots with a mind, or null when this match has none.</summary>
        public static LLMCommander OfPersons
        {
            get
            {
                foreach (var c in All) if (c != null && c.Asker != null) return c;
                return null;
            }
        }

        /// <summary>What the player may read about the language model at the end of a match, "" when there is nothing to say or nobody may know.</summary>
        public static string EndLine()
        {
            if (SkirmishSetup.BlindMode || TuringTestRunner.IsBlindActive) return "";
            var c = OfPersons;
            return c != null ? c.Asker.StateLine(true) : "";
        }

        /// <summary>Whether bots of this team get their orders or plans from here.</summary>
        public bool Leads(TeamId team)
        {
            if (Asker == null) return Team == team;
            foreach (var m in MindMatch.Minds) if (m.bot != null && m.bot.Combatant != null && m.bot.Combatant.Team == team) return true;
            return false;
        }

        public void InitPersons()
        {
            InitCommon(TeamId.None, LlmIntegrationMode.Person);
            float length = MatchManager.Instance != null ? MatchManager.Instance.TimeRemaining : 300f;
            Asker = new LlmAsker(LlmBudget.Shared, _models, length, MatchesToCome(), LlmClock.Now, MindRandom.Combine(MindMatch.Seed, 90210));
            Debug.Log($"[LR2] LLM Person: {MindMatch.Minds.Count} bots, seed {MindMatch.Seed}, models {string.Join(", ", _models)}, up to {Asker.pacer.Allowed} requests, key from {(GroqClient.HasKey ? GroqClient.KeySource : "nowhere")}");
            StartCoroutine(PersonLoop());
        }

        /// <summary>How many matches with LLM bots a running session still has, with this one: they share what is left of the day.</summary>
        private static int MatchesToCome()
        {
            int n = 0;
            if (ExperimentSessionRunner.IsSessionActive && ExperimentSessionRunner.ActiveConfig != null)
            {
                var order = ExperimentSessionRunner.MatchOrder;
                var matches = ExperimentSessionRunner.ActiveConfig.matches;
                for (int i = Mathf.Max(0, ExperimentSessionRunner.CurrentQueueIndex); i < order.Length; i++)
                {
                    var m = order[i] >= 0 && order[i] < matches.Count ? matches[order[i]] : null;
                    if (m != null && m.bots.Exists(b => b != null && b.archetype == BotArchetype.LlmEnhanced)) n++;
                }
            }
            else if (TuringTestRunner.IsSessionActive)
            {
                for (int i = Mathf.Max(0, TuringTestRunner.CurrentTrialIndex); i < TuringTestRunner.Queue.Length; i++)
                {
                    var t = TuringTestRunner.Queue[i];
                    if (t != null && t.source == TuringTrialSource.LlmBot && !TuringTestRunner.IsReplayTrial(t)) n++;
                }
            }
            return Mathf.Max(1, n);
        }

        private static bool Playing => MatchManager.Instance != null && MatchManager.Instance.State == MatchState.Playing;

        private IEnumerator PersonLoop()
        {
            var pause = new WaitForSeconds(0.25f);
            double keyLook = 0;
            while (Playing)
            {
                double now = LlmClock.Now;
                Asker.HasKey = GroqClient.HasKey;
                if ((!Asker.HasKey || Asker.budget.KeyRefused) && now >= keyLook)
                {
                    if (!Asker.HasKey)
                    {
                        LastError = "no Groq API key";
                        if (!_toldNoKey) Debug.LogWarning($"[LR2] LLM Person: no Groq API key, the bots play on their own plans. Set GROQ_API_KEY or put the key in {GroqClient.DefaultKeyPath}");
                        _toldNoKey = true;
                    }
                    if (keyLook > 0 || !Asker.HasKey) LookForNewKey();
                    keyLook = now + 10;
                }

                float urge = 0f;
                int ready = 0;
                foreach (var m in MindMatch.Minds)
                {
                    if (m.bot == null || m.core == null) continue;
                    ready++;
                    urge += m.core.TakeUrge();
                }
                if (urge > 0f) Asker.pacer.Urge(urge);
                bool urged = Asker.pacer.Urged;
                float left = MatchManager.Instance.TimeRemaining;
                if (ready > 0 && GroqClient.CanSendNow && Asker.Want(now, left, _promptTokens > 0 ? _promptTokens : 1700 + 320 * ready, out string model))
                    yield return Ask(model, Asker.Requests == 0 ? "init" : urged ? "urge" : "periodic");
                _nextCallAt = Time.time + (float)System.Math.Max(0, System.Math.Min(999, Asker.pacer.NextAt - LlmClock.Now));
                yield return pause;
            }
        }

        /// <summary>Somebody may have put another key in its place while the game runs.</summary>
        private void LookForNewKey()
        {
            string before = GroqClient.LoadKey();
            GroqClient.ReloadKey();
            if (GroqClient.LoadKey() != before) Asker.budget.NewKey();
        }

        private IEnumerator Ask(string model, string why)
        {
            _asked.Clear(); _reports.Clear(); _keys.Clear();
            foreach (var m in MindMatch.Minds)
            {
                if (m.bot == null || m.core == null) continue;
                _asked.Add(m);
                _keys.Add(m.key);
                _reports.Add(m.Report(Time.time));
            }
            string user = LlmPrompt.User(Match(), MindMatch.Map, _reports);
            int room = LlmPrompt.AnswerTokens(_asked.Count);
            _promptTokens = LlmPrompt.Tokens(LlmPrompt.Rules) + LlmPrompt.Tokens(user) + room / 2;
            _modelIndex = Mathf.Max(0, System.Array.IndexOf(_models, model));

            float sent = Time.time;
            Asker.Sent(model, LlmClock.Now);
            RequestInFlight = true;
            RequestStartedAt = LastSentTime = sent;
            LastTriggerReason = PendingTriggerReason = why;
            LastSentJson = user;
            LlmReply r = null;
            yield return GroqClient.Post(LlmWire.Body(model, LlmPrompt.Rules, user, room, PersonTemperature, true), a => r = a);
            RequestInFlight = false;
            r ??= new LlmReply { kind = LlmAnswer.NoNet, error = "no result" };

            LlmPlanReader.Result read = null;
            int given = 0;
            var plans = new StringBuilder("[");
            if (r.HasText)
            {
                read = LlmPlanReader.Read(r.content, _keys, MindMatch.Map, i => _asked[i].OwnWords());
                for (int i = 0; i < _asked.Count && i < read.plans.Length; i++)
                {
                    var bot = _asked[i].bot;
                    if (read.plans[i] == null || bot == null || _asked[i].core == null) continue;
                    read.plans[i].model = model;
                    _asked[i].core.Offer(read.plans[i], Time.time);
                    _ordersReceivedByBot[bot] = OrdersReceivedBy(bot) + 1;
                    if (given++ > 0) plans.Append(',');
                    plans.Append("{\"key\":\"").Append(_keys[i]).Append("\",\"actor\":\"").Append(LlmJson.Escape(bot.Combatant != null ? bot.Combatant.DisplayName : ""))
                         .Append("\",\"plan\":").Append(read.plans[i].ToJson(MindMatch.Map)).Append('}');
                }
            }
            Asker.Got(r, given, LlmClock.Now, MatchManager.Instance != null ? MatchManager.Instance.TimeRemaining : 0f);
            Keep(r, read, given, sent, model, why, user, plans.Append(']').ToString());
        }

        /// <summary>The state for the panel of F3 and one line for the log.</summary>
        private void Keep(LlmReply r, LlmPlanReader.Result read, int given, float sent, string model, string why, string user, string plans)
        {
            int missing = r.HasText ? _asked.Count - given : 0;
            var res = new GroqClient.Result
            {
                ok = given > 0, status = r.status, model = model, content = r.content, error = r.error, seconds = (float)r.seconds,
                promptTokens = r.promptTokens, completionTokens = r.completionTokens, retryAfter = (float)r.waitSec,
                remainingRequests = r.dayLeft >= 0 ? r.dayLeft.ToString(CultureInfo.InvariantCulture) : "",
                remainingTokens = r.tokensLeft >= 0 ? r.tokensLeft.ToString(CultureInfo.InvariantCulture) : "",
                modelRejected = r.kind == LlmAnswer.Gone
            };
            Decisions++;
            if (given == 0) Failures++;
            if (r.status == 429) RateLimitCount++;
            if (given > 0) { TotalLatency += res.seconds; PromptTokens += r.promptTokens; CompletionTokens += r.completionTokens; }
            OrdersIssued += given;
            OrdersRejected += missing;
            LastReceivedTime = Time.time;
            LastRttSeconds = res.seconds;
            LastStatusCode = r.status;
            LastCallOk = given > 0;
            LastIssuedCount = given;
            LastRejectedCount = missing;
            string note = read != null ? read.note : r.error;
            if (given == 0 && string.IsNullOrEmpty(note)) note = "no usable plan";
            LastError = note ?? "";
            LastReplyJson = r.content.Length > 0 ? r.content : LastError;
            if (given > 0) LastPlan = given.ToString(CultureInfo.InvariantCulture) + " plans for " + _asked.Count.ToString(CultureInfo.InvariantCulture) + " bots";
            RecordExchange(sent, Time.time, model, why, user, res, given, missing, given > 0 ? LastPlan : "", LastError);
            string kind = r.kind.ToString();
            Log(sent, "{\"prompt\":\"" + LlmJson.Escape(user) + "\"}", res, given, missing, note,
                ",\"mode\":\"Person\",\"trigger\":\"" + why + "\",\"kind\":\"" + char.ToLowerInvariant(kind[0]) + kind.Substring(1) +
                "\",\"cachedTokens\":" + r.cachedTokens.ToString(CultureInfo.InvariantCulture) + ",\"plans\":" + plans, 16000);
        }

        private static MatchReport Match()
        {
            var mm = MatchManager.Instance;
            var r = new MatchReport { map = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name.Replace("LR2_", ""), mode = "everybody against everybody" };
            foreach (var c in Combatant.All) if (c != null && c.stats != null && c.Team != TeamId.Hostile) r.players++;
            if (mm == null) return r;
            r.secondsLeft = Mathf.Max(0, Mathf.RoundToInt(mm.TimeRemaining));
            var mode = mm.Settings != null ? mm.Settings.mode : GameModeType.FreeForAll;
            if (mm.IsTeamMode) r.mode = "teams";
            else if (mode == GameModeType.Duel) r.mode = "one against one";
            if (mode == GameModeType.CaptureTheFlag || mode == GameModeType.FreeForAllCaptureTheFlag) r.goal = "Flags count, kills do not";
            return r;
        }

        /// <summary>The LLM bots of the match for Meta: who each of them was, and what the language model gave them. Never the key.</summary>
        public static string MetaJson()
        {
            var ci = CultureInfo.InvariantCulture;
            var sb = new StringBuilder(4096);
            var c = OfPersons;
            var mode = c != null || MindMatch.On ? LlmIntegrationMode.Person : All.Count > 0 && All[0] != null ? All[0].Mode : LLMCommanderConfig.Mode();
            sb.Append("{\"mode\":\"").Append(mode).Append("\",\"seed\":").Append(MindMatch.Seed.ToString(ci));
            sb.Append(",\"standIn\":").Append(GroqClient.StandIn ? "true" : "false");
            if (c != null)
            {
                sb.Append(",\"models\":[");
                for (int i = 0; i < c._models.Length; i++) sb.Append(i > 0 ? "," : "").Append('"').Append(LlmJson.Escape(c._models[i])).Append('"');
                sb.Append("],\"requests\":").Append(c.Asker.Requests.ToString(ci)).Append(",\"answers\":").Append(c.Asker.Answers.ToString(ci));
                sb.Append(",\"plans\":").Append(c.Asker.Plans.ToString(ci)).Append(",\"kinds\":").Append(c.Asker.CountsJson());
                sb.Append(",\"state\":\"").Append(LlmJson.Escape(c.Asker.StateLine(true))).Append("\",\"budget\":").Append(c.Asker.budget.ToJson(LlmClock.Now));
            }
            return sb.Append(",\"bots\":").Append(MindMatch.PeopleJson()).Append('}').ToString();
        }
    }
}
