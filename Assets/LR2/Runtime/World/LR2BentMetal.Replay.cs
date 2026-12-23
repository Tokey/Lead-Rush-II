using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// Railings in a replay (full match, blind trial, side by side). The rows SHOT, GRENADE_EXPLODE and EXPLOSION of the match log are
    /// reckoned again in their order, with the same numbers as in the match. A jump starts from the whole railings and does everything up to
    /// that time at once, without sound (a match of 3000 shots takes some milliseconds); parts that fell before it lie on the floor below.
    /// Where a falling piece comes to rest is physics and can differ by a few decimetres; everything else is the same to the last digit.
    /// Only for matches in which railings could bend: their Meta says so (gunplay, bentMetal).
    /// </summary>
    public sealed partial class LR2BentMetal
    {
        private struct Row { public float t, power; public bool blast, suppressed; public Vector3 from, to; public string gun; }

        private static readonly List<Row> s_rows = new List<Row>();
        private static bool s_replay;
        private int _row;
        private readonly List<LR2BentYard.Loose> _fell = new List<LR2BentYard.Loose>();

        /// <summary>A replay begins to read its log.</summary>
        internal static void ReplayBegin(string metaJsonPath, string eventsCsvPath)
        {
            s_rows.Clear();
            s_replay = false;
            if (!Enabled) return;
            try
            {
                if ((string.IsNullOrEmpty(metaJsonPath) || !File.Exists(metaJsonPath)) && !string.IsNullOrEmpty(eventsCsvPath))
                {
                    var found = Directory.GetFiles(Path.GetDirectoryName(eventsCsvPath) ?? ".", "Meta_*.json");
                    metaJsonPath = found.Length > 0 ? found[0] : null;
                }
                s_replay = metaJsonPath != null && File.Exists(metaJsonPath) && Regex.IsMatch(File.ReadAllText(metaJsonPath), "\"bentMetal\"\\s*:\\s*[1-9]");
            }
            catch (Exception) { }
        }

        /// <summary>One row of the events, in the order of the file.</summary>
        internal static void ReplayRow(string type, float t, Vector3 pos, string gun, string extra)
        {
            if (!s_replay) return;
            if (type == "SHOT")
            {
                if (!End(extra, out Vector3 to)) return;
                s_rows.Add(new Row { t = t, from = pos, to = to, gun = gun, suppressed = extra.StartsWith("supp", StringComparison.Ordinal) });
            }
            else if (type == "GRENADE_EXPLODE" || type == "EXPLOSION")
            {
                float power = PowerOf(TelemetryMatchReplayer.ExtraField(extra, "src"));
                if (power <= 0f) return;
                s_rows.Add(new Row { t = t, blast = true, from = pos, power = power });
            }
            else return;
            // a row can carry a slightly earlier time than the one before; rows of one moment keep the order of the file
            for (int i = s_rows.Count - 1; i > 0 && s_rows[i].t < s_rows[i - 1].t; i--) (s_rows[i], s_rows[i - 1]) = (s_rows[i - 1], s_rows[i]);
        }

        private static bool End(string extra, out Vector3 p)
        {
            p = Vector3.zero;
            int at = string.IsNullOrEmpty(extra) ? -1 : extra.IndexOf("end=", StringComparison.Ordinal);
            if (at < 0) return false;
            var parts = extra.Substring(at + 4).Split(';');
            return parts.Length >= 3 && Read(parts[0], out p.x) && Read(parts[1], out p.y) && Read(parts[2], out p.z);
        }

        private static bool Read(string s, out float v) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v);

        /// <summary>The railings at this time of the log.</summary>
        internal static void ReplayStep(float t, bool jump)
        {
            if (!s_replay || Instance == null) return;
            try { Instance.ReplayTo(t, jump); }
            catch (Exception e)
            {
                s_replay = false;
                Debug.LogWarning("[LR2 Replay] Railings are no longer replayed: " + e);
            }
        }

        private void ReplayTo(float t, bool jump)
        {
            Setup();
            if (_views.Length == 0) return;
            if (!jump)
            {
                while (_row < s_rows.Count && s_rows[_row].t <= t)
                {
                    var r = s_rows[_row++];
                    if (r.blast) Blast(r.from, r.power, true); else Round(r.from, r.to, r.gun, r.suppressed, true);
                }
                return;
            }
            ClearPieces();
            _yard.Reset();
            _due.Clear();
            _sinking.Clear();
            _fell.Clear();
            bool drop = LR2.Weapons.BulletPath.Enabled;
            for (_row = 0; _row < s_rows.Count && s_rows[_row].t <= t; _row++)
            {
                var r = s_rows[_row];
                Vector3 from = Logged(r.from, 1000f), to = Logged(r.to, 100f);
                if (r.blast) _yard.Burst(from, r.power, Seed(from, from)); else _yard.Shoot(from, to, r.gun, r.suppressed, drop, Seed(from, to));
                _fell.AddRange(_yard.loose);
            }
            for (int i = 0; i < _views.Length; i++)
            {
                _views[i].settle = 1f;
                _views[i].waits = false;
                if (_yard.bars[i].Touched || _views[i].shown != 0) Refresh(i, true);
            }
            for (int i = Mathf.Max(0, _fell.Count - MostPieces); i < _fell.Count; i++) Drop(_fell[i], true);
        }
    }
}
