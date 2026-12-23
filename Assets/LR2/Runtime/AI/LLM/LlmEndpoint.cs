#if !LR2_PUBLIC
using System;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace LR2.AI.LLM
{
    /// <summary>
    /// Where the questions of the LLM bots go. Always the service, unless the command line names another address
    /// (<c>-lr2LlmEndpoint http://127.0.0.1:8765</c>, the stand-in of Tools/llm_standin.py). At any other address the key is neither
    /// read nor sent, and an address that cannot be used means no questions at all, never the service instead.
    /// </summary>
    public static class LlmEndpoint
    {
        public const string Service = "https://api.groq.com/openai/v1/chat/completions";
        public const string Flag = "-lr2LlmEndpoint";
        private const string Path = "/openai/v1/chat/completions";

        public static string Of(string[] args)
        {
            if (args != null)
                for (int i = 0; i < args.Length; i++)
                    if (string.Equals(args[i], Flag, StringComparison.OrdinalIgnoreCase))
                        return Resolve(i + 1 < args.Length ? args[i + 1] : "");
            return Service;
        }

        /// <summary>The full address for what stands on the command line, "" when it cannot be used. Without encryption only this PC.</summary>
        public static string Resolve(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw) || !Uri.TryCreate(raw.Trim(), UriKind.Absolute, out var u)) return "";
            if (u.UserInfo.Length > 0 || !(u.Scheme == Uri.UriSchemeHttps || (u.Scheme == Uri.UriSchemeHttp && u.IsLoopback))) return "";
            string path = u.AbsolutePath.TrimEnd('/');
            if (!path.EndsWith("/chat/completions", StringComparison.Ordinal))
                path = path.EndsWith("/v1", StringComparison.Ordinal) ? path + "/chat/completions" : path + Path;
            return u.GetLeftPart(UriPartial.Authority) + path;
        }

        public static bool IsService(string url) => string.Equals(url, Service, StringComparison.OrdinalIgnoreCase);

        private static HttpClient _local;

        /// <summary>One request without a key to a program on this PC. UnityWebRequest does not go to an address without encryption, so this
        /// way goes past it. Never throws; the answer is read as that of the service is.</summary>
        public static async Task<LlmReply> PostLocal(string url, string body, double timeoutSec)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                _local ??= new HttpClient(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false }) { Timeout = Timeout.InfiniteTimeSpan };
                using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(Math.Max(0.05, timeoutSec)));
                using var ask = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
                ask.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "none");
                using var answer = await _local.SendAsync(ask, stop.Token).ConfigureAwait(false);
                string text = await answer.Content.ReadAsStringAsync().ConfigureAwait(false);
                return LlmWire.Read((int)answer.StatusCode, text, name => answer.Headers.TryGetValues(name, out var v) ? string.Join(",", v) : null,
                                    null, false, watch.Elapsed.TotalSeconds);
            }
            catch (OperationCanceledException) { return LlmWire.Read(0, null, null, null, true, watch.Elapsed.TotalSeconds); }
            catch (Exception e) when (e is HttpRequestException || e is IOException || e is InvalidOperationException || e is UriFormatException)
            {
                return LlmWire.Read(0, null, null, (e.InnerException ?? e).Message, false, watch.Elapsed.TotalSeconds);
            }
        }
    }
}
#endif
