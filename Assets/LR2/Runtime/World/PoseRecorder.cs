using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using LR2.Characters;
using LR2.Core;
using LR2.Game;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// B212: records every soldier's full transform tree into an LR2P pose log (<see cref="LR2PoseFormat"/>), so a Turing or
    /// Replay Studio replay can show exactly what was drawn instead of re-simulating the body from a few logged flags.
    /// Runs last in the frame (after Kinemation, the bone mirror, the bodycam and camera shake), at <see cref="LR2Settings.PoseHz"/>
    /// (0 = every rendered frame). No per-frame allocations: samples go into a per-soldier buffer of one chunk, and a full
    /// chunk is compressed on a worker thread. Saved by <see cref="ExperimentTelemetryRecorder"/> with the CSVs.
    /// </summary>
    [DefaultExecutionOrder(10040)]
    public class PoseRecorder : MonoBehaviour
    {
        public static PoseRecorder Instance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { Instance = null; }

        private class Track
        {
            public int actorId, segment = -1;
            public string name;
            public SoldierController sc;
            public Transform root;
            public Transform[] tf;
            public GameObject[] go;
            public Transform[] parents;
            public HashSet<Transform> known;
            public int n, words, frames, hierCount;
            public float nextRecountAt;
            public bool swapped;
            public uint[] buf;
            public readonly ConcurrentBag<uint[]> pool = new ConcurrentBag<uint[]>();
        }

        private sealed class TableRec
        {
            public int actorId, segment;
            public string[] paths;
            public int[] parentIdx;
        }

        private sealed class ChunkRec
        {
            public int actorId, segment, frames, words, rawLen;
            public float t0, t1;
            public uint crc;
            public Task<byte[]> data;
        }

        /// <summary>What the save task writes: header and records in order (tables before their chunks).</summary>
        public sealed class Snapshot
        {
            internal string headerJson;
            internal List<object> records;
            public int ActorCount;
            public long Samples;

            /// <summary>Writes the log. <paramref name="ticksFile"/> (the Ticks CSV saved with it) goes into the header, so a replay
            /// never pairs a pose log with another match's Ticks.
            /// Returns how many pieces could not be compressed and are missing.</summary>
            public int WriteTo(string path, string ticksFile)
            {
                int lost = 0;
                using var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16);
                using var w = new BinaryWriter(fs, new UTF8Encoding(false));
                w.Write(LR2PoseFormat.Magic);
                w.Write(LR2PoseFormat.Version);
                var hj = Encoding.UTF8.GetBytes(headerJson.Replace(TicksToken, Escape(ticksFile ?? "")));
                w.Write(hj.Length);
                w.Write(hj);
                foreach (var r in records)
                {
                    if (r is TableRec t)
                    {
                        w.Write(LR2PoseFormat.RecTable);
                        w.Write(t.actorId); w.Write(t.segment); w.Write(t.paths.Length);
                        for (int i = 0; i < t.paths.Length; i++)
                        {
                            var pb = Encoding.UTF8.GetBytes(t.paths[i]);
                            w.Write((ushort)pb.Length); w.Write(pb);
                            w.Write(t.parentIdx[i]);
                        }
                    }
                    else if (r is ChunkRec c)
                    {
                        byte[] payload;
                        try { payload = c.data.Result; }   // waits for an encode still running
                        catch (Exception ex) { Debug.LogWarning($"[LR2] Pose chunk {c.actorId}/{c.t0:F2}s lost: {ex.GetBaseException().Message}"); lost++; continue; }
                        w.Write(LR2PoseFormat.RecChunk);
                        w.Write(c.actorId); w.Write(c.segment); w.Write(c.frames); w.Write(c.words);
                        w.Write(c.t0); w.Write(c.t1); w.Write(c.rawLen); w.Write(payload.Length); w.Write(c.crc);
                        w.Write(payload);
                    }
                }
                w.Write(LR2PoseFormat.RecEnd);
                return lost;
            }
        }

        private readonly Dictionary<int, Track> _tracks = new Dictionary<int, Track>();
        private readonly List<object> _records = new List<object>(1024);
        private readonly List<Transform> _walk = new List<Transform>(512);
        private readonly List<Transform> _filtered = new List<Transform>(512);
        private float _nextSampleAt = -1f;
        private bool _finished;
        private int _sampledFrame = -1;
        private int _hz;
        private float _aspect = -1f;
        private const string TicksToken = "\u0001TICKS\u0001";
        private long _framesRecorded;

        public static void EnsureFor(ExperimentTelemetryRecorder rec)
        {
            if (rec == null || Instance != null || !LR2Settings.RecordPoses) return;
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-lr2NoPoses") >= 0) return;
            rec.gameObject.AddComponent<PoseRecorder>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(this); return; }
            Instance = this;
            _hz = LR2Settings.PoseHz;
            var args = Environment.GetCommandLineArgs();
            int ai = Array.IndexOf(args, "-lr2PoseHz");
            if (ai >= 0 && ai + 1 < args.Length && int.TryParse(args[ai + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int hz))
                _hz = Mathf.Clamp(hz, 0, 240);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void LateUpdate()
        {
            var mm = MatchManager.Instance;
            if (mm != null && mm.State == MatchState.Playing) SampleAll(false);
        }

        /// <summary>The poses of the frame the match ended in, for the last row of the Ticks. The match log calls it before it saves.</summary>
        public void SampleLast() => SampleAll(true);

        private void SampleAll(bool last)
        {
            // the same frames as the Ticks: every frame in which the clock moved, also the one in which Esc stops it
            if (_finished || Time.deltaTime <= 0f || _sampledFrame == Time.frameCount) return;
            var rec = ExperimentTelemetryRecorder.Instance;
            double t = rec != null ? rec.MatchNow : -1;
            if (t < 0) return;
            _sampledFrame = Time.frameCount;
            float now = Time.time;
            if (_hz > 0 && !last)
            {
                if (_nextSampleAt < 0f) _nextSampleAt = now;
                // half a frame of slack, so a frame landing a hair before the grid point is not pushed to the next one
                if (now < _nextSampleAt - 0.5f * Time.deltaTime) return;
                _nextSampleAt += 1f / _hz;
                if (_nextSampleAt < now) _nextSampleAt = now + 1f / _hz;
            }
            if (_aspect < 0f && Camera.main != null) _aspect = Camera.main.aspect;
            int count = rec.ActorCount;
            for (int i = 0; i < count; i++)
            {
                if (!rec.GetActor(i, out int id, out var sc, out string name) || sc == null) continue;
                if (!_tracks.TryGetValue(id, out var tr))
                {
                    tr = new Track { actorId = id, name = name, sc = sc };
                    _tracks[id] = tr;
                }
                tr.sc = sc;
                // the man seen through his own eyes is written down as others see him, like everybody else
                var life = sc.TryGetComponent(out GenericBoneMirror mirror) ? mirror.Life : null;
                // B421: only what was drawn for the log is taken back. Taking it back from everybody left no other soldier's body
                // life on the screen in the frames the log sampled (all of them at 60 fps, every other one at 120)
                bool shown = life != null && life.Show();
                Sample(tr, (float)t, life);
                if (shown) life.PutBack();
            }
        }

        private static bool IsTransientFx(Transform root, Transform t)
        {
            for (var c = t; c != null && c != root; c = c.parent)
            {
                string n = c.name;
                if (n.StartsWith("[LR2_", StringComparison.Ordinal)
                    || n == "Barrel Heat Glow"
                    || n == "B329 rebar"
                    || n == "Gun Wear"
                    || n == "LR2_RifleAfterKnife"
                    || n == "HeldGrenadeVisual"
                    || n == "Lens Glass") return true;
            }
            return false;
        }

        private void CollectFiltered(Transform root, List<Transform> into, HashSet<Transform> known)
        {
            _walk.Clear();
            root.GetComponentsInChildren(true, _walk);   // root first, depth first
            into.Clear();
            for (int i = 0; i < _walk.Count; i++)
            {
                var t = _walk[i];
                // a name is a new text on every read, and beads of rain or blood change the count several times a second
                if (i == 0 || (known != null && known.Contains(t)) || !IsTransientFx(root, t)) into.Add(t);
            }
        }

        private void Sample(Track tr, float t, LR2.Characters.LR2BodyLife life)
        {
            if (tr.sc == null) { FlushChunk(tr); return; }
            var root = tr.sc.transform;
            bool rebuild = tr.root != root || tr.tf == null;
            if (!rebuild)
            {
                if (root.parent == null && root.hierarchyCount != tr.hierCount)
                {
                    CollectFiltered(root, _filtered, tr.known);
                    bool same = _filtered.Count == tr.n;
                    for (int i = 0; same && i < tr.n; i++) same = _filtered[i] == tr.tf[i];
                    if (same) tr.hierCount = root.hierarchyCount;
                    else rebuild = true;
                }
                else if (root.parent != null && Time.time >= tr.nextRecountAt)
                {
                    tr.nextRecountAt = Time.time + 0.5f;
                    CollectFiltered(root, _filtered, tr.known);
                    bool same = _filtered.Count == tr.n;
                    for (int i = 0; same && i < tr.n; i++) same = _filtered[i] == tr.tf[i];
                    rebuild = !same;
                }
                for (int i = 1; !rebuild && i < tr.n; i++)
                    if (tr.tf[i] == null || tr.tf[i].parent != tr.parents[i]) rebuild = true;
            }
            if (rebuild) BuildTable(tr, root);

            int words = tr.words;
            if (tr.buf == null || tr.buf.Length < LR2PoseFormat.FramesPerChunk * words)
                tr.buf = new uint[LR2PoseFormat.FramesPerChunk * words];
            var b = tr.buf;
            int o = tr.frames * words;
            b[o++] = LR2PoseFormat.F2U(t);
            root.GetPositionAndRotation(out var rp, out var rq);
            o = Put(b, o, rp, rq);
            var cam = tr.sc.ViewCamera;
            uint flags = tr.sc.IsDead ? 0u : (uint)LR2PoseFormat.FlagAlive;
            // the bone mirror draws a first-person body shifted back; the replay undoes or re-applies that for its own view
            if (!tr.sc.IsDead && tr.sc.IsViewedFirstPerson) flags |= LR2PoseFormat.FlagFirstPerson;
            if (cam != null)
            {
                cam.transform.GetPositionAndRotation(out var cp, out var cq);
                o = Put(b, o, cp, cq);
                b[o++] = LR2PoseFormat.F2U(cam.fieldOfView);
                flags |= LR2PoseFormat.FlagCamera;
            }
            else
            {
                for (int k = 0; k < 8; k++) b[o++] = 0u;
            }
            b[o++] = flags;
            var tf = tr.tf;
            Transform rifle = null, knife = null; Vector3 rifleAt = default; Quaternion rifleTurn = default;
            bool swapped = life != null && life.LogRifle(out rifle, out knife, out rifleAt, out rifleTurn);
            if (swapped && !tr.swapped)          // where to look for it in a replay (-lr2ReplayAt)
                Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture, "[LR2] B212 pose log: rifle in the hands at {0:F2},{1:F2},{2:F2},{3:F2} ({4})",
                    t, rp.x, rp.y, rp.z, tr.name));
            tr.swapped = swapped;
            for (int i = 1; i < tr.n; i++)
            {
                tf[i].GetLocalPositionAndRotation(out var lp, out var lq);
                if (swapped && tf[i] == rifle) { lp = rifleAt; lq = rifleTurn; }
                o = Put(b, o, lp, lq);
            }
            int aw = (tr.n + 31) >> 5;
            for (int k = 0; k < aw; k++) b[o + k] = 0u;
            var go = tr.go;
            for (int i = 0; i < tr.n; i++)
                if (swapped && (tf[i] == rifle || tf[i] == knife) ? tf[i] == rifle : go[i].activeSelf) b[o + (i >> 5)] |= 1u << (i & 31);
            tr.frames++;
            _framesRecorded++;
            if (tr.frames >= LR2PoseFormat.FramesPerChunk) FlushChunk(tr);
        }

        private static int Put(uint[] b, int o, Vector3 p, Quaternion q)
        {
            b[o++] = LR2PoseFormat.F2U(p.x); b[o++] = LR2PoseFormat.F2U(p.y); b[o++] = LR2PoseFormat.F2U(p.z);
            b[o++] = LR2PoseFormat.F2U(q.x); b[o++] = LR2PoseFormat.F2U(q.y); b[o++] = LR2PoseFormat.F2U(q.z); b[o++] = LR2PoseFormat.F2U(q.w);
            return o;
        }

        private void BuildTable(Track tr, Transform root)
        {
            FlushChunk(tr);
            CollectFiltered(root, _filtered, null);   // root first, depth first, transient FX excluded
            int n = _filtered.Count;
            tr.root = root;
            tr.n = n;
            tr.tf = _filtered.ToArray();
            tr.known = new HashSet<Transform>(_filtered);
            tr.go = new GameObject[n];
            tr.parents = new Transform[n];
            var paths = new string[n];
            var parentIdx = new int[n];
            var index = new Dictionary<Transform, int>(n);
            for (int i = 0; i < n; i++) index[tr.tf[i]] = i;
            for (int i = 0; i < n; i++)
            {
                var x = tr.tf[i];
                tr.go[i] = x.gameObject;
                tr.parents[i] = x.parent;
                paths[i] = LR2PoseFormat.PathOf(root, x);
                parentIdx[i] = i == 0 || x.parent == null || !index.TryGetValue(x.parent, out int pi) ? -1 : pi;
            }
            tr.hierCount = root.parent == null ? root.hierarchyCount : 0;
            tr.nextRecountAt = Time.time + 0.5f;
            tr.words = LR2PoseFormat.WordsPerFrame(n);
            tr.segment++;
            while (tr.pool.TryTake(out _)) { }
            tr.buf = new uint[LR2PoseFormat.FramesPerChunk * tr.words];
            _records.Add(new TableRec { actorId = tr.actorId, segment = tr.segment, paths = paths, parentIdx = parentIdx });
        }

        private void FlushChunk(Track tr)
        {
            if (tr.frames <= 0 || tr.buf == null) { tr.frames = 0; return; }
            int frames = tr.frames, words = tr.words;
            var src = tr.buf;
            var rec = new ChunkRec
            {
                actorId = tr.actorId, segment = tr.segment, frames = frames, words = words,
                t0 = LR2PoseFormat.U2F(src[0]), t1 = LR2PoseFormat.U2F(src[(frames - 1) * words])
            };
            // the next chunk fills a pooled buffer while this one is compressed off the main thread
            if (!tr.pool.TryTake(out var next) || next.Length != src.Length) next = new uint[src.Length];
            tr.buf = next;
            tr.frames = 0;
            var pool = tr.pool;
            rec.data = Task.Run(() =>
            {
                byte[] payload = LR2PoseFormat.Encode(src, frames, words, out int rawLen, out uint crc);
                rec.rawLen = rawLen;
                rec.crc = crc;
                pool.Add(src);
                return payload;
            });
            _records.Add(rec);
        }

        /// <summary>Stops recording, flushes the open chunks and hands the records to the save task (main thread).</summary>
        public Snapshot FinishForSave()
        {
            _finished = true;
            foreach (var tr in _tracks.Values) FlushChunk(tr);
            var inv = CultureInfo.InvariantCulture;
            var sb = new StringBuilder(512);
            sb.Append("{\"format\":\"LR2P\",\"version\":").Append(LR2PoseFormat.Version)
              .Append(",\"lossless\":true,\"poseHz\":").Append(_hz.ToString(inv))
              .Append(",\"framesPerChunk\":").Append(LR2PoseFormat.FramesPerChunk)
              .Append(",\"frameLayout\":\"t, rootPos3, rootRot4 (world), camPos3, camRot4 (world), camFov (vertical), flags (1 alive, 2 camera, 4 first-person body), then per transform 1..n-1 localPos3 localRot4, then n active bits\"")
              .Append(",\"ticksFile\":\"").Append(TicksToken).Append('"')
              .Append(",\"recordAspect\":").Append((_aspect > 0f ? _aspect : 16f / 9f).ToString("R", inv))
              .Append(",\"build\":\"").Append(Escape(Application.version)).Append('"')
              .Append(",\"unity\":\"").Append(Escape(Application.unityVersion)).Append('"')
              .Append(",\"scene\":\"").Append(Escape(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name)).Append('"')
              .Append(",\"samples\":").Append(_framesRecorded.ToString(inv))
              .Append(",\"actors\":[");
            bool first = true;
            foreach (var tr in _tracks.Values)
            {
                if (!first) sb.Append(',');
                first = false;
                sb.Append("{\"id\":").Append(tr.actorId).Append(",\"name\":\"").Append(Escape(tr.name)).Append("\",\"transforms\":").Append(tr.n).Append('}');
            }
            sb.Append("]}");
            return new Snapshot { headerJson = sb.ToString(), records = new List<object>(_records), ActorCount = _tracks.Count, Samples = _framesRecorded };
        }

        private static string Escape(string s) => string.IsNullOrEmpty(s) ? "" : s.Replace("\\", "\\\\").Replace("\"", "\\\"");
    }
}
