using System;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace LR2.AI.LLM
{
    /// <summary>What an answer of the service means for the next request.</summary>
    public enum LlmAnswer
    {
        Ok,
        /// <summary>429: too many requests in this minute.</summary>
        Minute,
        /// <summary>429: the requests of the day are used up.</summary>
        Day,
        /// <summary>429: too many tokens in this minute.</summary>
        Tokens,
        /// <summary>429: the tokens of the day are used up.</summary>
        TokensDay,
        /// <summary>The model does not exist any more or this key may not use it.</summary>
        Gone,
        /// <summary>The key was not accepted.</summary>
        BadKey,
        /// <summary>The prompt is too big for this model.</summary>
        TooLarge,
        /// <summary>The service says the model wrote no proper JSON; what it wrote may still be readable.</summary>
        BadJson,
        /// <summary>No capacity for this model at the moment.</summary>
        Busy,
        /// <summary>An error on the other side.</summary>
        Server,
        /// <summary>No connection at all.</summary>
        NoNet,
        /// <summary>No answer in time.</summary>
        Slow,
        /// <summary>An answer without any text.</summary>
        Empty,
        Other
    }

    /// <summary>One answer of the service, read out of status, headers and text.</summary>
    public sealed class LlmReply
    {
        public LlmAnswer kind = LlmAnswer.Other;
        public int status;
        public string content = "", error = "";
        public double seconds;
        public int promptTokens, completionTokens, cachedTokens;
        /// <summary>How long the service asks to wait (s), 0 = it did not say.</summary>
        public double waitSec;
        /// <summary>The limit that was hit and what was used of it, 0 = not said.</summary>
        public int limit, used;
        // the headers: the request numbers always mean the day, the token numbers always the minute; -1 = not sent
        public int dayLimit = -1, dayLeft = -1, tokenLimit = -1, tokensLeft = -1;
        public double tokenResetSec = -1;

        public bool Ok => kind == LlmAnswer.Ok;
        /// <summary>There is something of the model to read.</summary>
        public bool HasText => (kind == LlmAnswer.Ok || kind == LlmAnswer.BadJson) && content.Length > 0;
    }

    /// <summary>
    /// The request and the answer as text, without any network code: the game sends it with UnityWebRequest, the test in
    /// Tools/llmtest with .NET, and both use what stands here. The chat completions format of OpenAI, which Groq speaks too.
    /// </summary>
    public static class LlmWire
    {
        /// <summary>The body of one chat request. The fixed part of the prompt comes first: the service does not count a beginning it
        /// has just seen against the limits.</summary>
        public static string Body(string model, string system, string user, int maxTokens, double temperature, bool jsonMode)
        {
            model ??= ""; system ??= ""; user ??= "";
            var sb = new StringBuilder(256 + system.Length + user.Length);
            sb.Append("{\"model\":\"").Append(LlmJson.Escape(model)).Append("\",\"temperature\":")
              .Append(temperature.ToString("0.##", CultureInfo.InvariantCulture))
              .Append(",\"max_tokens\":").Append(maxTokens.ToString(CultureInfo.InvariantCulture));
            if (jsonMode) sb.Append(",\"response_format\":{\"type\":\"json_object\"}");
            // These models think before they answer; at the normal effort the thinking used up max_tokens and the JSON came back
            // cut off ("Failed to validate JSON" on 45 of 92 bench calls, 11-23).
            if (model.IndexOf("gpt-oss", StringComparison.OrdinalIgnoreCase) >= 0) sb.Append(",\"reasoning_effort\":\"low\"");
            else if (model.IndexOf("qwen3", StringComparison.OrdinalIgnoreCase) >= 0) sb.Append(",\"reasoning_effort\":\"none\"");
            return sb.Append(",\"messages\":[{\"role\":\"system\",\"content\":\"").Append(LlmJson.Escape(system))
                     .Append("\"},{\"role\":\"user\",\"content\":\"").Append(LlmJson.Escape(user)).Append("\"}]}").ToString();
        }

        /// <param name="status">HTTP status, 0 = no answer.</param>
        /// <param name="header">Gives a header by its name in small letters, or null.</param>
        /// <param name="transport">What the network code says when there was no answer.</param>
        public static LlmReply Read(int status, string text, Func<string, string> header, string transport, bool timedOut, double seconds)
        {
            var r = new LlmReply { status = status, seconds = seconds };
            string H(string name) { try { return header?.Invoke(name); } catch (Exception) { return null; } }
            if (status == 0)
            {
                r.kind = timedOut ? LlmAnswer.Slow : LlmAnswer.NoNet;
                r.error = timedOut ? "no answer in time" : "no connection" + (string.IsNullOrEmpty(transport) ? "" : ": " + Masked(transport));
                return r;
            }
            r.dayLimit = Whole(H("x-ratelimit-limit-requests"));
            r.dayLeft = Whole(H("x-ratelimit-remaining-requests"));
            r.tokenLimit = Whole(H("x-ratelimit-limit-tokens"));
            r.tokensLeft = Whole(H("x-ratelimit-remaining-tokens"));
            if (TryDuration(H("x-ratelimit-reset-tokens"), out double reset)) r.tokenResetSec = reset;

            var root = LlmJson.ReadObject(text);
            if (status >= 200 && status < 300)
            {
                var choices = root?.Get("choices");
                var message = choices != null && choices.IsList && choices.items.Count > 0 ? choices.items[0].Get("message") : null;
                r.content = message?.Get("content")?.AsText() ?? "";
                var usage = root?.Get("usage");
                if (usage != null)
                {
                    r.promptTokens = Count(usage.Get("prompt_tokens"));
                    r.completionTokens = Count(usage.Get("completion_tokens"));
                    r.cachedTokens = Count(usage.Get("prompt_tokens_details")?.Get("cached_tokens"));
                }
                r.kind = string.IsNullOrWhiteSpace(r.content) ? LlmAnswer.Empty : LlmAnswer.Ok;
                if (r.kind == LlmAnswer.Empty) { r.content = ""; r.error = root == null ? "unreadable answer" : "empty answer"; }
                return r;
            }

            var err = root?.Get("error");
            string msg = err == null ? "" : err.IsObject ? err.Get("message")?.AsText() ?? "" : err.AsText();
            string code = err != null && err.IsObject ? (err.Get("code")?.AsText() ?? "") + " " + (err.Get("type")?.AsText() ?? "") : "";
            r.error = "HTTP " + status.ToString(CultureInfo.InvariantCulture) + (msg.Length > 0 ? " " + Masked(msg) : string.IsNullOrEmpty(transport) ? "" : " " + Masked(transport));
            string low = (msg + " " + code).ToLowerInvariant();
            r.kind = KindOf(status, low);
            if (status == 429)
            {
                r.limit = NumberAfter(msg, "limit ");
                r.used = NumberAfter(msg, "used ");
                if (!TryWait(msg, out r.waitSec) && double.TryParse(H("retry-after"), NumberStyles.Float, CultureInfo.InvariantCulture, out double after))
                    r.waitSec = Math.Max(0, after);
            }
            else if (double.TryParse(H("retry-after"), NumberStyles.Float, CultureInfo.InvariantCulture, out double wait)) r.waitSec = Math.Max(0, wait);
            if (r.kind == LlmAnswer.BadJson) r.content = err?.Get("failed_generation")?.AsText() ?? "";
            return r;
        }

        private static LlmAnswer KindOf(int status, string low)
        {
            switch (status)
            {
                case 429:
                    if (low.Contains("too large")) return LlmAnswer.TooLarge;
                    bool day = low.Contains("(rpd)") || low.Contains("(tpd)") || low.Contains("per day");
                    bool tokens = low.Contains("(tpm)") || low.Contains("(tpd)") || low.Contains("tokens per");
                    return tokens ? (day ? LlmAnswer.TokensDay : LlmAnswer.Tokens) : day ? LlmAnswer.Day : LlmAnswer.Minute;
                case 400:
                case 422:
                    if (low.Contains("json")) return LlmAnswer.BadJson;
                    return low.Contains("model") ? LlmAnswer.Gone : LlmAnswer.Other;
                case 401: return LlmAnswer.BadKey;
                case 403: return low.Contains("model") ? LlmAnswer.Gone : low.Contains("key") || low.Contains("token") ? LlmAnswer.BadKey : LlmAnswer.Server;
                case 404: return low.Contains("model") ? LlmAnswer.Gone : LlmAnswer.Server;
                case 408: return LlmAnswer.Slow;
                case 413: return LlmAnswer.TooLarge;
                case 498:
                case 503: return LlmAnswer.Busy;
            }
            return status >= 500 ? LlmAnswer.Server : LlmAnswer.Other;
        }

        private static int Whole(string s) =>
            double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) && d >= 0 && d < 1e9 ? (int)d : -1;

        private static int Count(LlmNode n) => n != null && n.AsNumber(out double d) && d >= 0 && d < 1e9 ? (int)d : 0;

        private static int NumberAfter(string text, string word)
        {
            int i = text.IndexOf(word, StringComparison.OrdinalIgnoreCase);
            while (i >= 0)
            {
                int from = i + word.Length, j = from;
                while (j < text.Length && char.IsDigit(text[j])) j++;
                if (j > from && j - from < 10) return int.Parse(text.Substring(from, j - from), CultureInfo.InvariantCulture);
                i = text.IndexOf(word, i + 1, StringComparison.OrdinalIgnoreCase);
            }
            return 0;
        }

        private static bool TryWait(string msg, out double seconds)
        {
            seconds = 0;
            int i = msg.IndexOf("try again in ", StringComparison.OrdinalIgnoreCase);
            if (i < 0) return false;
            int from = i + 13, j = from;
            while (j < msg.Length && !char.IsWhiteSpace(msg[j])) j++;
            return TryDuration(msg.Substring(from, j - from).TrimEnd('.', ',', ';'), out seconds);
        }

        /// <summary>"2m59.56s", "14m24s", "1h3m", "740ms", "6s" or a bare number of seconds.</summary>
        public static bool TryDuration(string s, out double seconds)
        {
            seconds = 0;
            if (string.IsNullOrWhiteSpace(s)) return false;
            s = s.Trim().ToLowerInvariant();
            if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double plain))
            {
                seconds = Math.Max(0, plain);
                return true;
            }
            int i = 0;
            bool any = false;
            while (i < s.Length)
            {
                int from = i;
                while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.')) i++;
                if (i == from || !double.TryParse(s.Substring(from, i - from), NumberStyles.Float, CultureInfo.InvariantCulture, out double v)) return any && i >= s.Length;
                int unit = i;
                while (i < s.Length && char.IsLetter(s[i])) i++;
                switch (s.Substring(unit, i - unit))
                {
                    case "ms": seconds += v / 1000.0; break;
                    case "s": case "sec": seconds += v; break;
                    case "m": case "min": seconds += v * 60.0; break;
                    case "h": seconds += v * 3600.0; break;
                    case "d": seconds += v * 86400.0; break;
                    default: return any;
                }
                any = true;
            }
            return any;
        }

        private static readonly Regex Ids = new Regex(@"\b(org|user|proj|key)_[A-Za-z0-9]+|gsk_[A-Za-z0-9]+", RegexOptions.CultureInvariant);

        /// <summary>The service puts the number of the account into its messages; that does not belong into a log.</summary>
        public static string Masked(string s) => string.IsNullOrEmpty(s) ? "" : Ids.Replace(s, m => m.Value.Substring(0, m.Value.IndexOf('_') + 1) + "***");
    }
}
