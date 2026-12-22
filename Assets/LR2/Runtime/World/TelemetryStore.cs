using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace LR2.World
{
    /// <summary>
    /// Rows of a match log in memory, in blocks of a fixed size. A list or a queue doubles its array when it is full and copies
    /// everything, which cost 8 to 20 ms in one frame at 65 000 and 131 000 rows; here a full block is simply followed by the next
    /// one, and a worker thread has that one ready.
    /// </summary>
    internal sealed class RowStore<T> where T : struct
    {
        private readonly int _size;
        private readonly List<T[]> _blocks = new List<T[]>(512);
        private T[] _current;
        private int _fill;
        private T[] _spare;

        public RowStore(int blockRows)
        {
            _size = Math.Max(16, blockRows);
            _current = new T[_size];
            _blocks.Add(_current);
            PrepareSpare();
        }

        public int Count => (_blocks.Count - 1) * _size + _fill;
        public int BlockCount => _blocks.Count;

        /// <summary>The next row, zeroed, to be filled in place.</summary>
        public ref T Add()
        {
            if (_fill == _size)
            {
                _current = Interlocked.Exchange(ref _spare, null) ?? new T[_size];
                _blocks.Add(_current);
                _fill = 0;
                PrepareSpare();
            }
            return ref _current[_fill++];
        }

        public ref T At(int index) => ref _blocks[index / _size][index % _size];

        public T[] Block(int index, out int rows)
        {
            rows = index == _blocks.Count - 1 ? _fill : _size;
            return _blocks[index];
        }

        private void PrepareSpare() => Task.Run(() => Volatile.Write(ref _spare, new T[_size]));
    }

    /// <summary>Texts that repeat in many rows (weapon, optic, planned action) as numbers, so a row holds no references.</summary>
    internal sealed class TextTable
    {
        private readonly Dictionary<string, int> _ids = new Dictionary<string, int>(64, StringComparer.Ordinal);
        private readonly List<string> _texts = new List<string>(64) { "" };

        public int Id(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            if (_ids.TryGetValue(text, out int id)) return id;
            id = _texts.Count;
            _texts.Add(text);
            _ids[text] = id;
            return id;
        }

        public string[] ToArray() => _texts.ToArray();
    }

    /// <summary>
    /// Writes one CSV file without a text object per row or per number. No field is ever quoted, because the C# readers split at the
    /// comma: <see cref="Text"/> replaces what would need it. A field that is not known is left empty. The file carries
    /// ".part" until it is complete, so a cut file never looks like a short whole one.
    /// </summary>
    internal sealed class CsvFile : IDisposable
    {
        private const int Room = 1024;
        private static readonly double[] Pow = { 1, 10, 100, 1000, 10000, 100000, 1000000 };
        private readonly string _path;
        private readonly FileStream _stream;
        private readonly byte[] _buffer = new byte[1 << 17];
        private byte[] _prefix = Array.Empty<byte>();
        private int _n;
        private bool _first = true, _complete;

        public int Rows { get; private set; }

        public CsvFile(string path, string header)
        {
            _path = path;
            _stream = new FileStream(path + ".part", FileMode.Create, FileAccess.Write, FileShare.Read, 1 << 16);
            Raw(header);
            NewLine();
        }

        /// <summary>The columns every row of the file starts with.</summary>
        public void SetPrefix(params string[] fields)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < fields.Length; i++) { if (i > 0) sb.Append(','); sb.Append(Clean(fields[i])); }
            _prefix = Encoding.UTF8.GetBytes(sb.ToString());
        }

        private void Next()
        {
            if (_n > _buffer.Length - Room) Flush();
            if (_first)
            {
                _first = false;
                if (_prefix.Length == 0) return;
                Buffer.BlockCopy(_prefix, 0, _buffer, _n, _prefix.Length);
                _n += _prefix.Length;
            }
            _buffer[_n++] = (byte)',';
        }

        public CsvFile Empty() { Next(); return this; }
        public CsvFile Flag(bool value) { Next(); _buffer[_n++] = value ? (byte)'1' : (byte)'0'; return this; }

        public CsvFile Whole(long value)
        {
            Next();
            Digits(value);
            return this;
        }

        /// <summary>A number with a fixed count of decimals; not a number or infinite = empty.</summary>
        public CsvFile Number(double value, int decimals)
        {
            Next();
            if (double.IsNaN(value) || double.IsInfinity(value) || Math.Abs(value) > 1e12) return this;
            long scale = (long)Pow[decimals];
            long q = (long)Math.Round(value * scale, MidpointRounding.AwayFromZero);
            if (q < 0) { _buffer[_n++] = (byte)'-'; q = -q; }
            Digits(q / scale);
            if (decimals == 0) return this;
            _buffer[_n++] = (byte)'.';
            long part = q % scale;
            for (int i = decimals - 1; i >= 0; i--) { _buffer[_n + i] = (byte)('0' + part % 10); part /= 10; }
            _n += decimals;
            return this;
        }

        public CsvFile Text(string value)
        {
            Next();
            Raw(Clean(value));
            return this;
        }

        public void EndRow()
        {
            NewLine();
            Rows++;
            _first = true;
        }

        private void Digits(long v)
        {
            if (v < 0) { _buffer[_n++] = (byte)'-'; v = -v; }
            int start = _n;
            do { _buffer[_n++] = (byte)('0' + v % 10); v /= 10; } while (v > 0);
            Array.Reverse(_buffer, start, _n - start);
        }

        private void Raw(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (text.Length * 3 > _buffer.Length - _n - 16)
            {
                Flush();
                if (text.Length * 3 > _buffer.Length - 16)
                {
                    var all = Encoding.UTF8.GetBytes(text);
                    _stream.Write(all, 0, all.Length);
                    return;
                }
            }
            _n += Encoding.UTF8.GetBytes(text, 0, text.Length, _buffer, _n);
        }

        private void NewLine() { _buffer[_n++] = (byte)'\r'; _buffer[_n++] = (byte)'\n'; }

        private void Flush()
        {
            int n = _n;
            _n = 0;   // a block that the disk refused is not offered a second time
            if (n == 0) return;
            try { _stream.Write(_buffer, 0, n); }
            catch (IOException) { _diskFailed = true; throw; }
        }

        private bool _diskFailed;

        /// <summary>Call once every row is written; without it the file keeps its ".part" name. After a disk error nothing is kept:
        /// on a full disk half a file only takes the room of the ones that come after it.</summary>
        public void Complete() => _complete = true;

        public void Dispose()
        {
            try
            {
                if (!_diskFailed)
                {
                    Flush();
                    _stream.Flush();
                }
            }
            catch (IOException) { _diskFailed = true; throw; }
            finally
            {
                try { _stream.Dispose(); }
                catch (IOException) when (_diskFailed) { }
                if (_diskFailed)
                {
                    try { File.Delete(_path + ".part"); }
                    catch (Exception) { }
                }
            }
            if (_diskFailed || !_complete) return;
            if (File.Exists(_path)) File.Delete(_path);
            File.Move(_path + ".part", _path);
        }

        /// <summary>A text without the characters that would need quoting.</summary>
        public static string Clean(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            bool dirty = false;
            for (int i = 0; i < s.Length && !dirty; i++) dirty = s[i] == ',' || s[i] == '"' || s[i] < ' ';
            if (!dirty) return s;
            var c = s.ToCharArray();
            for (int i = 0; i < c.Length; i++)
                if (c[i] == ',' || c[i] < ' ') c[i] = ' ';
                else if (c[i] == '"') c[i] = '\'';
            return new string(c);
        }
    }
}
