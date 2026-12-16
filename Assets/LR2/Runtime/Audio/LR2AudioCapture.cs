using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace LR2.Audio
{
    /// <summary>
    /// Listener-free audio event capture hook enabled via -lr2AudioCapture &lt;dir&gt;.
    /// Records every SoundSet / tail / voice-steal event to audio_events.jsonl for offline inspection.
    /// </summary>
    public static class LR2AudioCapture
    {
        private static bool _initialized;
        private static bool _enabled;
        private static string _outputDir;
        private static StreamWriter _writer;
        private static readonly object Sync = new object();

        public static bool IsEnabled
        {
            get
            {
                EnsureInitialized();
                return _enabled;
            }
        }

        private static void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;

            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], "-lr2AudioCapture", StringComparison.OrdinalIgnoreCase))
                {
                    _outputDir = args[i + 1];
                    break;
                }
            }

            if (string.IsNullOrEmpty(_outputDir))
                return;

            try
            {
                Directory.CreateDirectory(_outputDir);
                string eventsPath = Path.Combine(_outputDir, "audio_events.jsonl");
                _writer = new StreamWriter(eventsPath, false, new UTF8Encoding(false)) { AutoFlush = true };
                _enabled = true;
                Application.quitting += Shutdown;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[LR2AudioCapture] Failed to open capture dir '{_outputDir}': {ex.Message}");
                _enabled = false;
            }
        }

        public static void LogEvent(
            string clipName,
            string setName,
            float volume,
            float pitch,
            float delay,
            float distance,
            bool isTail,
            bool tailAccepted,
            bool voiceDropped)
        {
            if (!IsEnabled) return;
            lock (Sync)
            {
                if (_writer == null) return;
                _writer.WriteLine(string.Format(
                    CultureInfo.InvariantCulture,
                    "{{\"t\":{0:F4},\"clip\":\"{1}\",\"set\":\"{2}\",\"vol\":{3:F3},\"pitch\":{4:F3},\"delay\":{5:F4},\"dist\":{6:F2},\"isTail\":{7},\"tailAccepted\":{8},\"voiceDropped\":{9}}}",
                    Time.unscaledTime,
                    Escape(clipName),
                    Escape(setName),
                    volume,
                    pitch,
                    delay,
                    distance,
                    isTail ? "true" : "false",
                    tailAccepted ? "true" : "false",
                    voiceDropped ? "true" : "false"));
            }
        }

        public static void Shutdown()
        {
            lock (Sync)
            {
                if (_writer != null)
                {
                    try { _writer.Flush(); _writer.Dispose(); } catch { }
                    _writer = null;
                }
            }
        }

        private static string Escape(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"");
        }
    }
}
