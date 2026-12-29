using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using LR2.Characters;
using LR2.Game;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// B212: reads an LR2P pose log (<see cref="LR2PoseFormat"/>). Chunks stay compressed in memory and are decoded on demand
    /// (two per soldier cached, the next one on another thread), so a whole match costs about the file size.
    /// </summary>
    public sealed class PoseLogReader
    {
        public sealed class Table
        {
            public int segment;
            public string[] paths;
            public int[] parentIdx;
            public int Count => paths.Length;
        }

        public sealed class Chunk
        {
            public int segment, frames, words, rawLen, offset, compLen;
            public uint crc;
            public bool bad;
            public float t0, t1;
        }

        public sealed class ActorLog
        {
            public int id;
            public readonly Dictionary<int, Table> tables = new Dictionary<int, Table>();
            public readonly List<Chunk> chunks = new List<Chunk>();
            internal Chunk cacheA, cacheB, ahead;
            internal uint[] dataA, dataB;
            internal Task<uint[]> aheadData;
        }

        private byte[] _bytes;
        public string HeaderJson { get; private set; }
        public int FormatVersion { get; private set; }
        /// <summary>The Ticks CSV this log was saved with (empty in logs written before the field existed).</summary>
        public string TicksFile { get; private set; } = "";
        /// <summary>Camera aspect at recording; the vertical FOV is converted for the replay's aspect.</summary>
        public float RecordAspect { get; private set; } = 16f / 9f;
        public readonly Dictionary<int, ActorLog> Actors = new Dictionary<int, ActorLog>();

        public static PoseLogReader Open(string path)
        {
            var r = new PoseLogReader { _bytes = File.ReadAllBytes(path) };
            r.Parse();
            return r;
        }

        private void Parse()
        {
            using var ms = new MemoryStream(_bytes, false);
            using var br = new BinaryReader(ms, Encoding.UTF8);
            if (br.ReadUInt32() != LR2PoseFormat.Magic) throw new InvalidDataException("not an LR2P pose log");
            ushort ver = br.ReadUInt16();
            FormatVersion = ver;
            if (ver > LR2PoseFormat.Version) throw new InvalidDataException($"LR2P version {ver} is newer than this build reads");
            int hl = br.ReadInt32();
            HeaderJson = Encoding.UTF8.GetString(br.ReadBytes(hl));
            TicksFile = JsonString(HeaderJson, "ticksFile") ?? "";
            if (float.TryParse(JsonNumber(HeaderJson, "recordAspect"), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out float asp) && asp > 0.2f && asp < 8f) RecordAspect = asp;
            try { ParseRecords(ms, br); }
            catch (EndOfStreamException) { }   // a log cut short (save killed mid-write) keeps every whole record before the cut
            foreach (var a in Actors.Values) a.chunks.Sort((x, y) => x.t0.CompareTo(y.t0));
        }

        private void ParseRecords(MemoryStream ms, BinaryReader br)
        {
            while (ms.Position < ms.Length)
            {
                if (ms.Length - ms.Position < 9) break;
                byte kind = br.ReadByte();
                if (kind == LR2PoseFormat.RecEnd) break;
                int actorId = br.ReadInt32(), segment = br.ReadInt32();
                var a = ActorFor(actorId);
                if (kind == LR2PoseFormat.RecTable)
                {
                    int n = br.ReadInt32();
                    if (n <= 0 || n > 65536) return;
                    var t = new Table { segment = segment, paths = new string[n], parentIdx = new int[n] };
                    for (int i = 0; i < n; i++)
                    {
                        int len = br.ReadUInt16();
                        var pb = br.ReadBytes(len);
                        if (pb.Length != len) throw new EndOfStreamException();
                        t.paths[i] = Encoding.UTF8.GetString(pb);
                        t.parentIdx[i] = br.ReadInt32();
                    }
                    a.tables[segment] = t;
                }
                else if (kind == LR2PoseFormat.RecChunk)
                {
                    var c = new Chunk
                    {
                        segment = segment, frames = br.ReadInt32(), words = br.ReadInt32(),
                        t0 = br.ReadSingle(), t1 = br.ReadSingle(), rawLen = br.ReadInt32(), compLen = br.ReadInt32(), crc = br.ReadUInt32()
                    };
                    c.offset = (int)ms.Position;
                    if (c.compLen < 0 || c.frames <= 0 || c.words <= 0 || (long)c.offset + c.compLen > _bytes.Length) return;
                    ms.Position += c.compLen;
                    a.chunks.Add(c);
                }
                else throw new InvalidDataException($"LR2P: unknown record {kind}");
            }
        }

        private static string JsonString(string json, string key)
        {
            string k = "\"" + key + "\":\"";
            int i = json.IndexOf(k, StringComparison.Ordinal);
            if (i < 0) return null;
            i += k.Length;
            var sb = new StringBuilder();
            for (; i < json.Length && json[i] != '"'; i++)
            {
                if (json[i] == '\\' && i + 1 < json.Length) i++;
                sb.Append(json[i]);
            }
            return sb.ToString();
        }

        private static string JsonNumber(string json, string key)
        {
            string k = "\"" + key + "\":";
            int i = json.IndexOf(k, StringComparison.Ordinal);
            if (i < 0) return null;
            i += k.Length;
            int j = i;
            while (j < json.Length && (char.IsDigit(json[j]) || json[j] == '.' || json[j] == '-' || json[j] == 'E' || json[j] == 'e' || json[j] == '+')) j++;
            return json.Substring(i, j - i);
        }

        private ActorLog ActorFor(int id)
        {
            if (!Actors.TryGetValue(id, out var a)) { a = new ActorLog { id = id }; Actors[id] = a; }
            return a;
        }

        /// <summary>For the check: a chunk in an array of its own, past the cache. Any thread may call it.</summary>
        internal uint[] Copy(Chunk c) => LR2PoseFormat.Decode(_bytes, c.offset, c.compLen, c.frames, c.words, c.rawLen, c.crc, FormatVersion);

        /// <summary>Decoded samples of a chunk (frames x words, float bits), from a two-entry cache.</summary>
        public uint[] Data(ActorLog a, Chunk c)
        {
            if (c.bad) return null;
            if (a.cacheA == c) return a.dataA;
            if (a.cacheB == c) return a.dataB;
            uint[] d;
            try
            {
                if (a.ahead == c)
                {
                    var ready = a.aheadData;
                    a.ahead = null;
                    a.aheadData = null;
                    d = ready.GetAwaiter().GetResult();
                }
                else d = Decode(c);
            }
            catch (Exception ex)
            {
                c.bad = true;   // a damaged chunk is skipped (the re-simulated pose shows there), and logged once
                Debug.LogWarning($"[LR2 Replay] Pose chunk of soldier {a.id} at {c.t0:F2}s is damaged, skipped: {ex.Message}");
                return null;
            }
            Free(a.dataB);
            a.cacheB = a.cacheA; a.dataB = a.dataA;
            a.cacheA = c; a.dataA = d;
            return d;
        }

        /// <summary>
        /// Decodes a chunk on another thread, so that the frame that needs it finds it ready. One takes 7 ms (up to 30), and those of all
        /// bots of a match end in the same frame: until 12-22 a replay had a frame that was 30 to 80 ms longer every four seconds.
        /// </summary>
        public void Ahead(ActorLog a, int index)
        {
            if (index < 0 || index >= a.chunks.Count) return;
            var c = a.chunks[index];
            if (c.bad || a.ahead == c || a.cacheA == c || a.cacheB == c) return;
            if (a.aheadData != null)
            {
                if (!a.aheadData.IsCompleted) return;
                if (a.aheadData.Status == TaskStatus.RanToCompletion) Free(a.aheadData.Result);   // the clock was set: not needed any more
            }
            a.ahead = c;
            a.aheadData = Task.Run(() => Decode(c));
        }

        // the arrays (2 MB each) go round: the one a soldier no longer needs takes the next chunk
        private readonly Stack<uint[]> _free = new Stack<uint[]>();
        private void Free(uint[] data) { if (data != null) lock (_free) _free.Push(data); }

        private uint[] Decode(Chunk c)
        {
            uint[] into = null;
            lock (_free) if (_free.Count > 0) into = _free.Pop();
            return LR2PoseFormat.Decode(_bytes, c.offset, c.compLen, c.frames, c.words, c.rawLen, c.crc, FormatVersion, into);
        }

        /// <summary>Index of the last chunk starting at or before <paramref name="t"/> (-1 if none).</summary>
        public static int ChunkAt(ActorLog a, float t)
        {
            int lo = 0, hi = a.chunks.Count - 1, best = -1;
            while (lo <= hi)
            {
                int mid = (lo + hi) >> 1;
                if (a.chunks[mid].t0 <= t) { best = mid; lo = mid + 1; } else hi = mid - 1;
            }
            return best;
        }
    }

    /// <summary>
    /// B212: plays an LR2P pose log onto the replayed soldiers, last in the frame (after their own animation, the bone mirror,
    /// the bodycam and camera shake), so the image is the recorded one. Between two samples, positions are lerped and rotations
    /// slerped; on a sample time the pose is bit-identical. Where the log has no sample (before a soldier's first one, a gap
    /// over 0.5 s, a transform the replayed body lacks) the re-simulated pose stays.
    /// </summary>
    [DefaultExecutionOrder(10050)]
    public class PoseReplayDriver : MonoBehaviour
    {
        private const float MaxGap = 0.5f;
        /// <summary>Across a change of table: only between two samples that follow each other, not over a death or a respawn.</summary>
        private const float JointGap = 0.1f;

        private sealed class Binding
        {
            public SoldierController sc;
            public PoseLogReader.ActorLog log;
            public int segment = -1;
            public Transform[] map;
            public GameObject[] go;
            public GenericBoneMirror mirror;
            public Rigidbody[] bodies;   // of this death; null while he lives
            public int eyeGun, eyeL, eyeR;   // B421: where the log keeps what his own eyes saw; -1: it has none
        }

        private TelemetryMatchReplayer _rep;
        private PoseLogReader _reader;
        private readonly List<Binding> _binds = new List<Binding>();
        public static PoseReplayDriver Instance { get; private set; }
        internal PoseLogReader Reader => _reader;
        public int BoundActors => _binds.Count;
        /// <summary>Soldiers whose last frame came from the pose log (shown on the replay HUD).</summary>
        public int ActorsPosedThisFrame { get; private set; }

        /// <summary>The pose log of a Ticks CSV (Pose_&lt;idTag&gt;.lr2p in the same folder), or null.</summary>
        public static string PosePathFor(string ticksCsvPath)
        {
            if (string.IsNullOrEmpty(ticksCsvPath)) return null;
            string dir = Path.GetDirectoryName(ticksCsvPath), file = Path.GetFileNameWithoutExtension(ticksCsvPath);
            if (dir == null || !file.StartsWith("Ticks_", StringComparison.Ordinal)) return null;
            string p = Path.Combine(dir, "Pose_" + file.Substring("Ticks_".Length) + ".lr2p");
            return File.Exists(p) ? p : null;
        }

        public static PoseReplayDriver Attach(TelemetryMatchReplayer rep, string posePath, string ticksCsvPath = null)
        {
            if (rep == null || string.IsNullOrEmpty(posePath)) return null;
            PoseLogReader reader;
            try { reader = PoseLogReader.Open(posePath); }
            catch (Exception ex) { Debug.LogWarning($"[LR2 Replay] Pose log unreadable, using the re-simulated replay: {ex.Message}"); return null; }
            if (!string.IsNullOrEmpty(ticksCsvPath) && reader.TicksFile.Length > 0
                && !string.Equals(reader.TicksFile, Path.GetFileName(ticksCsvPath), StringComparison.OrdinalIgnoreCase))
            {
                Debug.LogWarning($"[LR2 Replay] {Path.GetFileName(posePath)} belongs to {reader.TicksFile}, not {Path.GetFileName(ticksCsvPath)}; using the re-simulated replay");
                return null;
            }
            var d = rep.gameObject.AddComponent<PoseReplayDriver>();
            d._rep = rep;
            d._reader = reader;
            Debug.Log($"[LR2 Replay] Pose log {Path.GetFileName(posePath)}: {reader.Actors.Count} soldiers");
            return d;
        }

        /// <summary>Binds a replayed soldier to its participant_id's pose track.</summary>
        public void Bind(int actorId, SoldierController sc)
        {
            if (sc == null || _reader == null || !_reader.Actors.TryGetValue(actorId, out var log) || log.chunks.Count == 0) return;
            _binds.Add(new Binding { sc = sc, log = log, mirror = sc.GetComponentInChildren<GenericBoneMirror>(true) });
        }

        /// <summary>The soldier's gun got a part the log can name (a suppressor, another sight): his transforms are looked up again.</summary>
        public void PartsChanged(int actorId)
        {
            foreach (var b in _binds) if (b.log.id == actorId) b.segment = -1;
        }

        private void Awake() { Instance = this; }
        private void OnDestroy() { if (Instance == this) Instance = null; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { Instance = null; }

        private void LateUpdate()
        {
            if (_rep == null) return;
            float t = _rep.MatchTime;
            int posed = 0;
            for (int i = 0; i < _binds.Count; i++)     // after a jump of the clock every soldier needs another chunk: all at the same time
                _reader.Ahead(_binds[i].log, PoseLogReader.ChunkAt(_binds[i].log, t));
            for (int i = 0; i < _binds.Count; i++)
            {
                try { if (Apply(_binds[i], t)) posed++; }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[LR2 Replay] Pose track {_binds[i].log.id} dropped: {ex.Message}");
                    _binds.RemoveAt(i--);
                }
            }
            ActorsPosedThisFrame = posed;
            if (posed > 0 && SpectatorCamera.Instance != null) SpectatorCamera.Instance.ResyncEyeAfterPose();
        }

        private bool Apply(Binding b, float t)
        {
            if (b.sc == null) return false;
            var log = b.log;
            int ci = PoseLogReader.ChunkAt(log, t);
            if (ci < 0) return false;
            var c = log.chunks[ci];
            var data = _reader.Data(log, c);
            if (data == null) return false;
            if (t > c.t0 + 0.4f + 0.2f * (log.id & 7)) _reader.Ahead(log, ci + 1);     // one soldier after the other
            int w = c.words;
            // last sample at or before t in this chunk
            int k = 0;
            for (int f = c.frames - 1; f >= 0; f--)
                if (LR2PoseFormat.U2F(data[f * w]) <= t) { k = f; break; }
            float tk = LR2PoseFormat.U2F(data[k * w]);
            if (t - tk > MaxGap) return false;
            // the next sample: same chunk, or the first of the next chunk of the same segment
            uint[] nData = null;
            int nOff = 0;
            if (k + 1 < c.frames) { nData = data; nOff = (k + 1) * w; }
            else if (ci + 1 < log.chunks.Count && log.chunks[ci + 1].segment == c.segment && log.chunks[ci + 1].words == w)
            {
                nData = _reader.Data(log, log.chunks[ci + 1]);
                data = _reader.Data(log, c);   // keep both chunks cached
                nOff = 0;
                if (data == null) return false;
            }
            float alpha = 0f;
            if (nData != null)
            {
                float tn = LR2PoseFormat.U2F(nData[nOff]);
                alpha = tn - tk > 1e-6f && tn - tk < MaxGap ? Mathf.Clamp01((t - tk) / (tn - tk)) : 0f;
                if (alpha <= 0f) nData = null;
            }
            // Where his hierarchy changes (a new table) the next sample is laid out differently, so the parts hold for that one sample.
            // Soldier and eye are at the same words in every layout and go on: they stood still for a sample, a small jerk of the view.
            uint[] hData = nData;
            int hOff = nOff;
            float hAlpha = alpha;
            if (nData == null && k + 1 >= c.frames && ci + 1 < log.chunks.Count && (log.chunks[ci + 1].segment != c.segment || log.chunks[ci + 1].words != w))
            {
                var next = log.chunks[ci + 1];
                var d1 = _reader.Data(log, next);
                data = _reader.Data(log, c);   // keep both chunks cached
                if (data == null) return false;
                float tn = d1 != null ? LR2PoseFormat.U2F(d1[0]) : 0f;
                if (d1 != null && tn - tk > 1e-6f && tn - tk < JointGap && (d1[16] & data[k * w + 16] & LR2PoseFormat.FlagAlive) != 0)
                {
                    hData = d1;
                    hOff = 0;
                    hAlpha = Mathf.Clamp01((t - tk) / (tn - tk));
                }
            }
            if (b.segment != c.segment) Rebind(b, c.segment);
            if (b.map == null) return false;

            int o = k * w, p = nOff;
            var root = b.sc.transform;
            Get(data, o + 1, hData, hOff + 1, hAlpha, out var rp, out var rq);
            root.SetPositionAndRotation(rp, rq);
            uint flags = data[o + 16];
            int lo = o + LR2PoseFormat.HeadWords, ln = p + LR2PoseFormat.HeadWords;
            int n = b.map.Length;
            for (int i = 1; i < n; i++, lo += 7, ln += 7)
            {
                var tf = b.map[i];
                if (tf == null) continue;
                Get(data, lo, nData, ln, alpha, out var lp, out var lq);
                tf.SetLocalPositionAndRotation(lp, lq);
            }
            int aw = o + LR2PoseFormat.ActiveWordOffset(n);
            for (int i = 1; i < n; i++)
            {
                var g = b.go[i];
                if (g == null) continue;
                bool on = (data[aw + (i >> 5)] & (1u << (i & 31))) != 0;
                if (g.activeSelf != on) g.SetActive(on);
            }
            // viewer-neutral body: the mirror shifted the visual hips back only for the soldier seen in first person when it was recorded
            // logs without ticksFile in the header predate the first-person flag: their recorded body is left as it is
            if (_reader.TicksFile.Length > 0 && (flags & LR2PoseFormat.FlagAlive) != 0 && b.mirror != null && b.mirror.VisualHips != null && b.mirror.FirstPersonBodyBack > 0f)
            {
                bool recFp = (flags & LR2PoseFormat.FlagFirstPerson) != 0, nowFp = b.sc.IsViewedFirstPerson;
                if (recFp != nowFp)
                {
                    var shift = b.mirror.transform.forward * b.mirror.FirstPersonBodyBack;
                    b.mirror.VisualHips.position += recFp ? shift : -shift;
                }
            }
            if ((flags & LR2PoseFormat.FlagAlive) == 0 && b.sc.IsDead)
            {
                // every frame, as the ragdoll wakes its bodies some time after the death; found once per death
                if (b.bodies == null) b.bodies = b.sc.GetComponentsInChildren<Rigidbody>(true);
                foreach (var rb in b.bodies)
                    if (rb != null && !rb.isKinematic) rb.isKinematic = true;
            }
            else b.bodies = null;
            // B421: through his eyes the gun and the hands are where play had them; others saw them at the low ready or across his chest
            if (b.eyeGun >= 0 && b.mirror != null && (flags & LR2PoseFormat.FlagAlive) != 0 && b.sc.IsViewedFirstPerson &&
                (data[aw + (b.eyeGun >> 5)] & (1u << (b.eyeGun & 31))) != 0)
            {
                Pose At(int i)
                {
                    int at = LR2PoseFormat.HeadWords + (i - 1) * 7;
                    Get(data, o + at, nData, p + at, alpha, out var lp, out var lq);
                    return new Pose(rp + rq * lp, rq * lq);
                }
                LR2.Characters.LR2BodyLife.EyeView(b.mirror, b.sc, At(b.eyeGun), At(b.eyeL), At(b.eyeR));
            }
            var cam = b.sc.ViewCamera;
            if (cam != null && (flags & LR2PoseFormat.FlagCamera) != 0)
            {
                Get(data, o + 8, hData, hOff + 8, hAlpha, out var cp, out var cq);
                cam.transform.SetPositionAndRotation(cp, cq);
                float fov = LR2PoseFormat.U2F(data[o + 15]);
                if (hData != null) fov = Mathf.Lerp(fov, LR2PoseFormat.U2F(hData[hOff + 15]), hAlpha);
                if (fov > 1f)
                {
                    // Hor+ parity with LR2Settings.VerticalFov: keep recorded vertical FOV across aspect ratios.
                    cam.fieldOfView = Mathf.Clamp(fov, 1f, 170f);
                }
            }
            return true;
        }

        private static void Get(uint[] a, int ao, uint[] bArr, int bo, float alpha, out Vector3 pos, out Quaternion rot)
        {
            pos = new Vector3(LR2PoseFormat.U2F(a[ao]), LR2PoseFormat.U2F(a[ao + 1]), LR2PoseFormat.U2F(a[ao + 2]));
            rot = new Quaternion(LR2PoseFormat.U2F(a[ao + 3]), LR2PoseFormat.U2F(a[ao + 4]), LR2PoseFormat.U2F(a[ao + 5]), LR2PoseFormat.U2F(a[ao + 6]));
            if (bArr == null) return;
            var p2 = new Vector3(LR2PoseFormat.U2F(bArr[bo]), LR2PoseFormat.U2F(bArr[bo + 1]), LR2PoseFormat.U2F(bArr[bo + 2]));
            var q2 = new Quaternion(LR2PoseFormat.U2F(bArr[bo + 3]), LR2PoseFormat.U2F(bArr[bo + 4]), LR2PoseFormat.U2F(bArr[bo + 5]), LR2PoseFormat.U2F(bArr[bo + 6]));
            pos = Vector3.LerpUnclamped(pos, p2, alpha);
            rot = Quaternion.Slerp(rot, q2, alpha);
        }

        private void Rebind(Binding b, int segment)
        {
            b.segment = segment;
            b.map = null;
            b.go = null;
            if (!b.log.tables.TryGetValue(segment, out var table)) return;
            var root = b.sc.transform;
            int n = table.Count, missing = 0;
            b.map = new Transform[n];
            b.go = new GameObject[n];
            b.eyeGun = b.eyeL = b.eyeR = -1;
            for (int i = 0; i < n; i++)
            {
                string path = table.paths[i];
                bool track = path.StartsWith(LR2.Characters.LR2BodyLife.EyeTrack, StringComparison.Ordinal);
                if (track && path.EndsWith("/Gun", StringComparison.Ordinal)) b.eyeGun = i;
                if (track && path.EndsWith("/L", StringComparison.Ordinal)) b.eyeL = i;
                if (track && path.EndsWith("/R", StringComparison.Ordinal)) b.eyeR = i;
                var tf = i == 0 ? root : LR2PoseFormat.Resolve(root, path);
                b.map[i] = tf;
                b.go[i] = tf != null ? tf.gameObject : null;
                if (tf == null && !track) missing++;
            }
            if (b.eyeL < 0 || b.eyeR < 0) b.eyeGun = -1;
            if (missing > 0)
                Debug.Log($"[LR2 Replay] Pose track {b.log.id} segment {segment}: {missing} of {n} recorded transforms not on the replayed soldier (left as simulated)");
        }
    }
}
