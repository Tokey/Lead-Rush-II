using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading.Tasks;
using LR2.Core;
using UnityEngine;
using Vector2 = UnityEngine.Vector2;
using Vector3 = UnityEngine.Vector3;

namespace LR2.Characters
{
    /// <summary>
    /// B354: about twenty minutes of a real person walking, running, stopping, turning and stepping aside, legs and hips only
    /// ("The 100STYLE Dataset - Ian Mason", CC BY 4.0; made by Tools/anim/build_legs.py). Every frame is stored in the space of the
    /// ground point of the soldier. <see cref="Find"/> looks for the moment whose feet stand most like the feet stand now and
    /// whose next 0.6 seconds go where the soldier goes.
    /// </summary>
    public sealed class LR2LegData
    {
        public const int Columns = 24;
        // columns of a frame
        public const int VelX = 0, VelZ = 1, Turn = 2, HipX = 3, HipY = 4, HipZ = 5, HipYaw = 6, HipRoll = 7, FootAt = 8, FootSize = 8;
        // columns of a foot, from FootAt + side * FootSize
        public const int BallX = 0, BallY = 1, BallZ = 2, FootYaw = 3, FootPitch = 4, Knee = 5, Stands = 6;

        /// <summary>Length of one description of a moment: a whole number of processor vectors.</summary>
        public const int Size = 32;
        public const int Used = 26;
        public const int Ahead = 6;                     // frames between the looks into the future (0.2 s)

        public struct Take { public int start, count, group, move; public int End => start + count; }

        public float Rate { get; private set; }
        public Take[] Takes { get; private set; }
        public int Count { get; private set; }
        public float[] Frames { get; private set; }
        /// <summary>Mean velocity of the ground point in the half second around each frame.</summary>
        public float[] WayX { get; private set; }
        public float[] WayZ { get; private set; }
        /// <summary>The fastest pace in each group ahead, aside and back.</summary>
        public readonly float[] TopAhead = new float[2], TopAside = new float[2], TopBack = new float[2];
        /// <summary>Steps a second (both feet) in the second on each side of a frame; 0 where there are fewer than two.</summary>
        public float[] Cadence { get; private set; }

        private const int ClipTake = 10;                // the move number of the soldier's own clips
        private const int StagedFrom = 16, StagedTo = 23;   // open takes "Angry" and "BigSteps" (build_legs.py STYLES)
        private const float ShortestContact = 0.15f;    // seconds
        private readonly bool _flow;                    // LR2Anim.MoveFlow, read on the main thread
        private readonly float _hipBias;                // -lr2HipBias: the share of the own takes' turn of the pelvis that stays
        private bool _hasOwn;

        private sealed class Group { public int[] frame; public float[] what; public float[] low, high; }
        private const int Block = 16;                   // moments that share one box
        private readonly Group[] _groups = new Group[2];
        private readonly float[] _mean = new float[Size], _scale = new float[Size];

        private static LR2LegData s_data;
        private static Task<LR2LegData> s_loading;
        private static bool s_missing;

        /// <summary>The motions, or null while they are still being read (a quarter of a second, on another thread).</summary>
        public static LR2LegData Get()
        {
            if (s_data != null || s_missing) return s_data;
            if (s_loading == null)
            {
                var file = Resources.Load<TextAsset>("LR2/lr2_legs");
                if (file == null) { s_missing = true; Debug.LogWarning("[LR2] B354: the leg motions (LR2/lr2_legs) are not in this build."); return null; }
                byte[] bytes = file.bytes, own = null;
                Resources.UnloadAsset(file);
                // the soldier's own jog, side step and sprint (LR2ContentBuilder.AnimFix); nobody in the open data runs that fast
                var clips = Resources.Load<TextAsset>("LR2/lr2_legs_clips");
                if (clips != null) { own = clips.bytes; Resources.UnloadAsset(clips); }
                bool flow = LR2Anim.MoveFlow;
                float bias = Mathf.Clamp01(LR2RunFlags.Number("-lr2HipBias", 0f));
                s_loading = Task.Run(() => new LR2LegData(flow, bias, bytes, own));
            }
            if (!s_loading.IsCompleted) return null;
            if (s_loading.IsFaulted) { s_missing = true; Debug.LogException(s_loading.Exception); }
            else s_data = s_loading.Result;
            s_loading = null;
            return s_data;
        }

        private LR2LegData(bool flow, float hipBias, params byte[][] files)
        {
            _flow = flow;
            _hipBias = hipBias;
            _hasOwn = files.Length > 1 && files[1] != null;
            var frames = new List<float>();
            var takes = new List<Take>();
            foreach (var file in files) if (file != null) Read(file, frames, takes);
            Frames = frames.ToArray();
            Takes = takes.ToArray();
            Count = Frames.Length / Columns;
            Prepare();
        }

        private void Read(byte[] b, List<float> frames, List<Take> list)
        {
            if (b.Length < 24 || b[0] != 'L' || b[1] != 'R' || b[2] != '2' || b[3] != 'L') throw new FormatException("not a leg file");
            int at = 4;
            int Int() { int v = BitConverter.ToInt32(b, at); at += 4; return v; }
            int version = Int();
            Rate = Int();
            int columns = Int(), takes = Int();
            int count = Int(), before = frames.Count / Columns;
            if (version != 1 || columns != Columns) throw new FormatException($"leg file version {version} with {columns} columns");
            var scale = new float[Columns];
            for (int i = 0; i < Columns; i++) { scale[i] = BitConverter.ToSingle(b, at); at += 4; }
            int first = list.Count;
            for (int i = 0; i < takes; i++) list.Add(new Take { start = before + Int(), count = Int(), group = Int(), move = Int() });
            for (int i = 0; i < count * Columns; i++) { frames.Add(BitConverter.ToInt16(b, at) * scale[i % Columns]); at += 2; }
            // the height of the hips as the difference from the mean of the take
            for (int k = first; k < list.Count; k++)
            {
                double sum = 0;
                for (int i = list[k].start; i < list[k].End; i++) sum += frames[i * Columns + HipY];
                float mean = (float)(sum / Math.Max(1, list[k].count));
                for (int i = list[k].start; i < list[k].End; i++) frames[i * Columns + HipY] -= mean;
                if (!_flow || list[k].move != ClipTake) continue;
                // B354 follow-on: the own clips walk with the pelvis turned toward the way (26 degrees ahead, 65 aside). The legs are
                // turned there already (LR2Legs.Steer), so the fixed part of that turn would count twice; the sway stays.
                double turned = 0;
                for (int i = list[k].start; i < list[k].End; i++) turned += frames[i * Columns + HipYaw];
                float fixedTurn = (float)(turned / Math.Max(1, list[k].count)) * (1f - _hipBias);
                for (int i = list[k].start; i < list[k].End; i++) frames[i * Columns + HipYaw] -= fixedTurn;
                for (int side = 0; side < 2; side++) WholeContacts(frames, list[k], FootAt + side * FootSize + Stands);
            }
        }

        /// <summary>Drops contacts and gaps that are shorter than a real one (runs_filter in Tools/anim/build_legs.py).</summary>
        private void WholeContacts(List<float> frames, Take take, int column)
        {
            int shortest = (int)Math.Ceiling(ShortestContact * Rate - 1e-3f);
            for (int pass = 0; pass < 2; pass++)
            {
                bool value = pass == 1;                 // short gaps first, then short contacts
                for (int i = take.start; i < take.End;)
                {
                    bool here = frames[i * Columns + column] > 0.5f;
                    int j = i;
                    while (j < take.End && frames[j * Columns + column] > 0.5f == here) j++;
                    if (here == value && j - i < shortest && i > take.start && j < take.End)
                        for (int k = i; k < j; k++) frames[k * Columns + column] = value ? 0f : 1f;
                    i = j;
                }
            }
        }

        private void CountSteps()
        {
            Cadence = new float[Count];
            int reach = Mathf.RoundToInt(Rate);
            var down = new List<int>();
            foreach (var t in Takes)
            {
                down.Clear();
                for (int i = t.start + 1; i < t.End; i++)
                    for (int side = 0; side < 2; side++)
                    {
                        int c = i * Columns + FootAt + side * FootSize + Stands;
                        if (Frames[c] > 0.5f && Frames[c - Columns] <= 0.5f) down.Add(i);
                    }
                int from = 0, to = 0;
                for (int i = t.start; i < t.End; i++)
                {
                    int first = Mathf.Max(t.start, i - reach), last = Mathf.Min(t.End - 1, i + reach);
                    while (from < down.Count && down[from] < first) from++;
                    while (to < down.Count && down[to] <= last) to++;
                    Cadence[i] = to - from < 2 ? 0f : (to - from) * Rate / (last - first + 1);
                }
            }
        }

        // ------------------------------------------------------------------ descriptions

        /// <summary>Shares of the parts in the distance between two moments.</summary>
        private const float FeetShare = 0.75f, FeetSpeedShare = 1f, PaceShare = 1.2f, PathShare = 1.3f, FacingShare = 1.2f;

        private void Prepare()
        {
            WayX = new float[Count];
            WayZ = new float[Count];
            foreach (var t in Takes)
            {
                int r = 7;
                for (int i = t.start; i < t.End; i++)
                {
                    float x = 0f, z = 0f; int n = 0;
                    for (int k = Mathf.Max(t.start, i - r); k <= Mathf.Min(t.End - 1, i + r); k++, n++) { x += Frames[k * Columns]; z += Frames[k * Columns + 1]; }
                    WayX[i] = x / n;
                    WayZ[i] = z / n;
                }
            }
            CountSteps();
            var pick = new[] { new List<int>(), new List<int>() };
            for (int k = 0; k < Takes.Length; k++)
            {
                var t = Takes[k];
                // the staged walks of the open data look like acting; with the own clips there is something better
                if (_flow && _hasOwn && k >= StagedFrom && k <= StagedTo && t.move != ClipTake) continue;
                int g = Mathf.Clamp(t.group, 0, 1);
                for (int i = t.start; i < t.End; i++)
                {
                    if ((i - t.start) % 2 == 0 && i < t.End - 3 * Ahead - 2 && i > t.start) pick[g].Add(i);
                }
            }
            // the same scale for both groups, so a change of stance can compare them
            var raw = new float[2][];
            double[] m = new double[Size], v = new double[Size];
            int all = 0;
            for (int g = 0; g < 2; g++)
            {
                raw[g] = new float[pick[g].Count * Size];
                for (int i = 0; i < pick[g].Count; i++)
                {
                    Describe(pick[g][i], raw[g], i * Size);
                    for (int c = 0; c < Used; c++) { double x = raw[g][i * Size + c]; m[c] += x; v[c] += x * x; }
                    all++;
                }
                Tops(g, pick[g]);
            }
            for (int c = 0; c < Used; c++) { m[c] /= all; v[c] = Math.Sqrt(Math.Max(1e-8, v[c] / all - m[c] * m[c])); }
            // one spread for each part, not for each number: a foot that hardly moves sideways must not count more for it
            void Part(int from, int count, float share)
            {
                double s = 0; for (int c = from; c < from + count; c++) s += v[c];
                for (int c = from; c < from + count; c++) { _mean[c] = (float)m[c]; _scale[c] = share / (float)(s / count); }
            }
            Part(0, 6, FeetShare); Part(6, 6, FeetSpeedShare); Part(12, 2, PaceShare); Part(14, 6, PathShare); Part(20, 6, FacingShare);

            for (int g = 0; g < 2; g++)
            {
                int n = pick[g].Count, blocks = (n + Block - 1) / Block;
                var group = new Group { frame = pick[g].ToArray(), what = raw[g], low = new float[blocks * Size], high = new float[blocks * Size] };
                for (int i = 0; i < n; i++)
                {
                    int box = i / Block * Size;
                    for (int c = 0; c < Used; c++)
                    {
                        float x = (group.what[i * Size + c] - _mean[c]) * _scale[c];
                        group.what[i * Size + c] = x;
                        if (i % Block == 0) { group.low[box + c] = x; group.high[box + c] = x; }
                        else { group.low[box + c] = Mathf.Min(group.low[box + c], x); group.high[box + c] = Mathf.Max(group.high[box + c], x); }
                    }
                }
                _groups[g] = group;
            }
        }

        private void Tops(int g, List<int> frames)
        {
            var ahead = new List<float>(); var aside = new List<float>(); var back = new List<float>();
            foreach (int i in frames)
            {
                float x = WayX[i], z = WayZ[i], pace = Mathf.Sqrt(x * x + z * z);
                if (pace < 0.5f) continue;
                (Mathf.Abs(x) > Mathf.Abs(z) ? aside : z > 0f ? ahead : back).Add(pace);
            }
            float Top(List<float> l, float other) { if (l.Count < 50) return other; l.Sort(); return l[(int)(l.Count * 0.93f)]; }
            TopAhead[g] = Top(ahead, 2.5f); TopAside[g] = Top(aside, 1.8f); TopBack[g] = Top(back, 1.8f);
            if (!_flow) return;
            // the search may be asked for as much as the fastest own clip of that direction does
            foreach (var t in Takes)
            {
                if (t.move != ClipTake || t.group != g) continue;
                float x = 0f, z = 0f;
                for (int i = t.start; i < t.End; i++) { x += WayX[i]; z += WayZ[i]; }
                x /= t.count; z /= t.count;
                float pace = Mathf.Sqrt(x * x + z * z);
                if (Mathf.Abs(x) > Mathf.Abs(z)) TopAside[g] = Mathf.Max(TopAside[g], pace);
                else if (z > 0f) TopAhead[g] = Mathf.Max(TopAhead[g], pace);
                else TopBack[g] = Mathf.Max(TopBack[g], pace);
            }
        }

        /// <summary>The moment <paramref name="i"/>: feet, how fast they move over the ground, pace, and the way and the facing 0.2, 0.4 and 0.6 s later.</summary>
        private void Describe(int i, float[] to, int at)
        {
            int f = i * Columns;
            for (int side = 0; side < 2; side++)
            {
                int c = f + FootAt + side * FootSize;
                Vector3 ball = new Vector3(Frames[c], Frames[c + 1], Frames[c + 2]), v = BallSpeed(i, side);
                to[at + side * 3] = ball.x; to[at + side * 3 + 1] = ball.y; to[at + side * 3 + 2] = ball.z;
                to[at + 6 + side * 3] = v.x; to[at + 7 + side * 3] = v.y; to[at + 8 + side * 3] = v.z;
            }
            to[at + 12] = Frames[f]; to[at + 13] = Frames[f + 1];
            int end = LastOf(i);   // a take that is nearly over goes on as it ends, not into the next one
            float x = 0f, z = 0f, yaw = 0f, dt = 1f / Rate;
            for (int k = 1; k <= 3 * Ahead; k++)
            {
                int n = Mathf.Min(i + k - 1, end) * Columns;
                float s = Mathf.Sin(yaw), co = Mathf.Cos(yaw);
                x += (Frames[n] * co + Frames[n + 1] * s) * dt;
                z += (Frames[n + 1] * co - Frames[n] * s) * dt;
                yaw += Frames[n + 2] * dt;
                if (k % Ahead != 0) continue;
                int o = (k / Ahead - 1) * 2;
                to[at + 14 + o] = x; to[at + 15 + o] = z;
                to[at + 20 + o] = Mathf.Sin(yaw); to[at + 21 + o] = Mathf.Cos(yaw);
            }
        }

        /// <summary>Speed of the ball of the foot over the ground, in the space of the ground point (0 for a foot that stands).</summary>
        public Vector3 BallSpeed(int i, int side)
        {
            int f = i * Columns, c = f + FootAt + side * FootSize, a = c - Columns, b = c + Columns;
            float half = 0.5f * Rate, w = Frames[f + Turn];
            Vector3 p = new Vector3(Frames[c], Frames[c + 1], Frames[c + 2]);
            Vector3 d = new Vector3(Frames[b] - Frames[a], Frames[b + 1] - Frames[a + 1], Frames[b + 2] - Frames[a + 2]) * half;
            return new Vector3(d.x + Frames[f] + w * p.z, d.y, d.z + Frames[f + 1] - w * p.x);
        }

        // ------------------------------------------------------------------ search

        /// <summary>Turns a description in metres and metres a second into the numbers <see cref="Find"/> compares.</summary>
        public void Scale(float[] q)
        {
            for (int c = 0; c < Used; c++) q[c] = (q[c] - _mean[c]) * _scale[c];
            for (int c = Used; c < Size; c++) q[c] = 0f;
        }

        /// <summary>Distance between the description <paramref name="q"/> and the moment <paramref name="frame"/>.</summary>
        public float Distance(float[] q, int frame, float[] scratch)
        {
            Array.Clear(scratch, 0, Size);
            Describe(frame, scratch, 0);
            Scale(scratch);
            float sum = 0f;
            for (int c = 0; c < Used; c++) { float d = q[c] - scratch[c]; sum += d * d; }
            return sum;
        }

        /// <summary>The frame nearest to <paramref name="q"/>, or -1 when none is nearer than <paramref name="best"/>.</summary>
        public int Find(int group, float[] q, ref float best)
        {
            var g = _groups[group];
            int found = -1, n = g.frame.Length, w = Vector<float>.Count;
            if (Size % w != 0) return -1;
            var what = g.what; var low = g.low; var high = g.high;
            for (int box = 0; box * Block < n; box++)
            {
                // the nearest any moment of this box can be
                int o = box * Size;
                float least = 0f;
                for (int c = 0; c < Size; c += w)
                {
                    var x = new Vector<float>(q, c);
                    var d = x - Vector.Min(Vector.Max(x, new Vector<float>(low, o + c)), new Vector<float>(high, o + c));
                    least += Vector.Dot(d, d);
                }
                if (least >= best) continue;
                int end = Mathf.Min(n, (box + 1) * Block);
                for (int i = box * Block; i < end; i++)
                {
                    int at = i * Size;
                    float sum = 0f;
                    for (int c = 0; c < Size; c += w)
                    {
                        var d = new Vector<float>(q, c) - new Vector<float>(what, at + c);
                        sum += Vector.Dot(d, d);
                        if (sum >= best) break;
                    }
                    if (sum < best) { best = sum; found = g.frame[i]; }
                }
            }
            return found;
        }

        /// <summary>The last frame that can be played from <paramref name="frame"/> on (the end of its take).</summary>
        public int LastOf(int frame)
        {
            foreach (var t in Takes) if (frame < t.End) return t.End - 1;
            return Count - 1;
        }

        /// <summary>A take of standing still for the group, or the first take.</summary>
        public Take Idle(int group)
        {
            foreach (var t in Takes) if (t.group == group && t.move == 6) return t;
            return Takes[0];
        }
    }
}
