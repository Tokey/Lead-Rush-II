#if !UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics.Tracing;
using System.Linq;

namespace LR2.Core
{
    /// <summary>
    /// For finding out what a long frame compiled (<c>-lr2HitchLog -lr2JitNames</c>): listens to the runtime's own events about methods that
    /// were just compiled and keeps their names until the hitch log asks for them. It costs time itself, so it is never on by itself.
    /// </summary>
    internal sealed class LR2JitNames : EventListener
    {
        private const EventKeywords Jit = (EventKeywords)0x10;
        private static LR2JitNames s_one;
        private readonly List<string> _names = new List<string>(4096);

        internal static void Begin()
        {
            if (s_one == null && LR2RunFlags.HasFlag("-lr2JitNames")) s_one = new LR2JitNames();
        }

        protected override void OnEventSourceCreated(EventSource source)
        {
            if (source.Name == "Microsoft-Windows-DotNETRuntime") EnableEvents(source, EventLevel.Verbose, Jit);
        }

        protected override void OnEventWritten(EventWrittenEventArgs e)
        {
            if (_names == null || e.EventName == null || !e.EventName.StartsWith("MethodLoadVerbose", StringComparison.Ordinal) || e.Payload == null || e.Payload.Count < 8) return;
            lock (_names) if (_names.Count < 20000) _names.Add(e.Payload[6] + "::" + e.Payload[7]);
        }

        /// <summary>The methods compiled since the last call: how many of each class, the most frequent first.</summary>
        internal static string Take(bool wanted)
        {
            if (s_one == null) return "";
            lock (s_one._names)
            {
                string text = "";
                if (wanted)
                    text = "\n   compiled: " + string.Join("\n   ", s_one._names.GroupBy(n => n.Substring(0, Math.Max(0, n.IndexOf("::", StringComparison.Ordinal)))).OrderByDescending(g => g.Count()).Take(60)
                        .Select(g => g.Count() + " " + g.Key + ": " + string.Join(", ", g.Take(4).Select(n => n.Substring(n.IndexOf("::", StringComparison.Ordinal) + 2)))));
                s_one._names.Clear();
                return text;
            }
        }
    }
}
#endif
