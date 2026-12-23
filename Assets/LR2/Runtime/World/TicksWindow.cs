using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace LR2.World
{
    /// <summary>
    /// The rows of a Ticks CSV from a match time on. The rows are in the order of their times, so the place is looked up and not read
    /// up to, and a row is cut only where a value is asked for. (Until 12-22 every showcase split all 120 columns of up to 150 000 rows:
    /// 0.5 to 1 s and 0.8 GB of garbage.)
    /// </summary>
    internal sealed class TicksWindow : IDisposable
    {
        private readonly FileStream _file;
        private readonly StreamReader _reader;
        private readonly string[] _header;
        private readonly int _time;
        private readonly float _from;
        private readonly int[] _at;      // where each column of the row begins; after the last one: the end of the row + 1
        private string _row = "";
        private int _count;

        /// <summary>The match time of this row.</summary>
        public float Time { get; private set; }
        public int Column(string name) => Array.IndexOf(_header, name);

        public TicksWindow(string path, float from)
        {
            _file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16);
            var head = new List<byte>(4096);
            int b;
            while ((b = _file.ReadByte()) >= 0 && b != '\n') head.Add((byte)b);
            _header = Encoding.UTF8.GetString(head.ToArray()).TrimStart('\uFEFF').TrimEnd('\r').Split(',');
            _time = Column("match_time");
            _from = from;
            _at = new int[_header.Length + 64];
            long rows = _file.Position;
            _file.Position = _time < 0 ? _file.Length : Find(rows, from);
            _reader = new StreamReader(_file, Encoding.UTF8, false, 1 << 16);
        }

        public void Dispose() => _reader.Dispose();

        /// <summary>The start of a row that is earlier than this time, but not much.</summary>
        private long Find(long first, float from)
        {
            long lo = first, hi = _file.Length;
            var part = new byte[1 << 14];
            while (hi - lo > 1 << 17)
            {
                long mid = lo + (hi - lo) / 2;
                _file.Position = mid;
                int n = _file.Read(part, 0, part.Length), row = Array.IndexOf(part, (byte)'\n', 0, n) + 1;
                if (row <= 0 || !TimeIn(part, row, n, out float t)) break;
                if (t < from) lo = mid + row; else hi = mid;
            }
            return lo;
        }

        private bool TimeIn(byte[] part, int at, int end, out float t)
        {
            t = 0f;
            for (int c = 0; c < _time; c++)
            {
                at = Array.IndexOf(part, (byte)',', at, end - at) + 1;
                if (at <= 0) return false;
            }
            int stop = Array.IndexOf(part, (byte)',', at, end - at);
            return stop > at && float.TryParse(Encoding.ASCII.GetString(part, at, stop - at), NumberStyles.Float, CultureInfo.InvariantCulture, out t);
        }

        /// <summary>The next row of this time or later; false at the end of the file.</summary>
        public bool Next()
        {
            while ((_row = _reader.ReadLine()) != null)
            {
                int n = 0, at = 0;
                while (n < _at.Length - 1)
                {
                    _at[n++] = at;
                    int comma = _row.IndexOf(',', at);
                    at = comma < 0 ? _row.Length + 1 : comma + 1;
                    if (comma < 0) break;
                }
                _at[n] = at;
                _count = n;
                if (!TryNumber(_time, out float t) || t < _from) continue;
                Time = t;
                return true;
            }
            return false;
        }

        private ReadOnlySpan<char> Cell(int c) => c < 0 || c >= _count ? default : _row.AsSpan(_at[c], _at[c + 1] - _at[c] - 1).Trim();

        public bool TryNumber(int c, out float v) => float.TryParse(Cell(c), NumberStyles.Float, CultureInfo.InvariantCulture, out v);
        public float Number(int c, float none = 0f) => TryNumber(c, out float v) ? v : none;
        public bool TryWhole(int c, out int v) => int.TryParse(Cell(c), NumberStyles.Integer, CultureInfo.InvariantCulture, out v);
        public bool Yes(int c) { var s = Cell(c); return s.Length == 1 && s[0] == '1'; }
        /// <summary>The text of a column (null: no such column); the same string as <paramref name="last"/> when it did not change.</summary>
        public string Text(int c, string last)
        {
            if (c < 0 || c >= _count) return null;
            var s = Cell(c);
            return last != null && s.SequenceEqual(last.AsSpan()) ? last : s.ToString();
        }
    }
}
