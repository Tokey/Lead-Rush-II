using System;
using System.IO;
using System.Runtime.CompilerServices;

namespace LR2.AI
{
    // 12-22, model claude-opus-5-6. The view of a TOKEY FIT bot while no enemy is in view, played from fragments of the player's own recorded view
    // (motion matching). A drawn curve is always too smooth or too busy; a recording has the small steps, rests, overshoots and hesitations of a hand.
    // This file knows nothing of Unity: the same code runs in the game and in the offline test (scratch hli4/frag/sim).

    /// <summary>The player's runs without an enemy in view: the mouse in whole counts at 100 Hz, and every 0.1 s what they were doing (their own way ahead in the
    /// frame of the view, speed of the hand, height of the view, sprint, sights, reload, time since the last enemy and the last round).</summary>
    public sealed class LookLibrary
    {
        public const int Hz = 100, RowStep = 10, Ahead = 4, Dim = 23, WayN = 9;
        public const float CountDeg = 0.07f;                       // one step of the player's mouse from the hip
        public static readonly float[] AheadSec = { 0.3f, 0.6f, 1.0f, 1.5f };
        public static readonly float[] WayAt = { 0f, 0.5f, 1f, 2f, 3f, 4.5f, 6f, 8f, 10.5f };                          // metres along the way of a bot
        public const int KSide = 0, KRateY = 8, KRateP = 9, KPitch = 10, KSeen = 11, KShot = 12, KReload = 13, KShort = 14, KSpawn = 15, KVelR = 16, KVelF = 17, KKeyX = 18, KKeyY = 19, KLostS = 20, KLostC = 21, KDead = 22;
        public const int W = 1, S = 2, A = 4, D = 8, Sprint = 16, Crouch = 32, Sights = 64, Air = 128;

        public int samples, rows, runs, matches;
        public int[] yaw, pit;                                     // counts, summed up through the whole file
        public byte[] mask;                                        // keys and state of each sample: W 1, S 2, A 4, D 8, sprint 16, crouch 32, sights 64, in the air 128
        public int[] rowAt, rowRun;
        public int[] runStart, runEnd, runTail, runMatch;          // samples; the tail goes on after an enemy has come into view
        public float[] f;                                          // rows x Dim
        public float[] adv;                                        // rows x Ahead: how far away the player was after 0.3, 0.6, 1 and 1.5 s
        public byte[] rowClass;                                    // 0 sprint, 1 walks, 2 stands, 3 sights up
        public byte[] later;                                       // 0.8 s later: 1 sprinting, 2 a key held
        public sbyte[] firstX;                                     // the first strafe key of the next 0.35 s: -1 A, 1 D, 0 none
        public float[] back, idle;                                 // shares of the next second with S down and without any key
        public float[] fast;                                       // fastest movement of the hand in the next second: 0 up to 200 deg/s, then 1 for every doubling, 2 at most
        public float[] calm;                                       // share of the next second in which the hand hardly moves (under 12 deg/s)
        public float[] act;                                        // how lively the hand is in the next second: log2(1 + mean speed / 5 deg/s)
        public int[][] byClass;
        public string note = "";

        private static LookLibrary _walk, _fight;
        private static string _sharedPath;
        private static System.Threading.Tasks.Task _ahead;

        /// <summary>Drops the loaded library, as at the start of the game: the editor can keep statics from one run to the next.</summary>
        public static void Forget()
        {
            _ahead?.Wait();
            _ahead = null;
            _sharedPath = null;
            _walk = _fight = null;
        }

        /// <summary>Reads the file on another thread and plays it there for a moment, so that the first seconds of a match have neither the reading (some ten
        /// milliseconds) nor the compiling of the search (up to 9 ms in one frame). Once in a run of the game; <see cref="Shared"/> waits for it.</summary>
        public static void ReadAhead(string path)
        {
            if (_ahead != null || _sharedPath != null || !File.Exists(path)) return;
            _ahead = System.Threading.Tasks.Task.Run(() =>
            {
                try
                {
                    Load(path);
                    if (_walk != null) LookPlayer.Rehearse(_walk);
                    if (_fight != null) LookPlayer.Rehearse(_fight);
                }
                catch (Exception) { _sharedPath = null; }              // then the first bot reads it, as before
            });
        }

        /// <summary>Both parts of the file, loaded once for all bots: the player's time without an enemy in view, and with one. False when the file is missing or cannot be
        /// read (then the old rules stay). File: "LR2FRAG1", length of the first part, the two parts.</summary>
        public static bool Shared(string path, out LookLibrary walk, out LookLibrary fight)
        {
            _ahead?.Wait();
            if (_sharedPath != path) Load(path);
            walk = _walk;
            fight = _fight;
            return walk != null && fight != null;
        }

        private static void Load(string path)
        {
            _sharedPath = path;
            _walk = _fight = null;
            try
            {
                byte[] b = File.Exists(path) ? File.ReadAllBytes(path) : null;
                if (b != null && b.Length > 200 && b[0] == 'L' && b[1] == 'R' && b[2] == '2' && b[3] == 'F' && b[7] == '1')
                {
                    int n = BitConverter.ToInt32(b, 8);
                    var one = new byte[n]; Array.Copy(b, 12, one, 0, n);
                    var two = new byte[b.Length - 12 - n]; Array.Copy(b, 12 + n, two, 0, two.Length);
                    _walk = Read(one);
                    _fight = Read(two);
                }
            }
            catch (Exception) { _walk = _fight = null; }
        }

        public static float Squeeze(float rate) => rate >= 0f ? MathF.Log(1f + rate / 20f) : -MathF.Log(1f - rate / 20f);
        public static float SinceLog(float sec) => MathF.Log(0.3f + MathF.Min(sec, 6f));

        /// <summary>File: "LR2LOOK3", counts of runs, samples, rows, matches, a note; per run length, tail, match; per sample two bytes (counts right and down, -128 =
        /// two more bytes follow); per run the keys as (mask, samples); per row 16 bytes.</summary>
        public static LookLibrary Read(byte[] b)
        {
            int p = 0;
            int I4() { int v = BitConverter.ToInt32(b, p); p += 4; return v; }
            int I2() { int v = BitConverter.ToInt16(b, p); p += 2; return v; }
            if (b.Length < 64 || b[0] != 'L' || b[1] != 'R' || b[2] != '2' || b[3] != 'L' || b[7] != '3') return null;
            p = 8;
            var L = new LookLibrary { runs = I4(), samples = I4(), rows = I4(), matches = I4() };
            int nn = I4();
            L.note = System.Text.Encoding.UTF8.GetString(b, p, nn);
            p += nn;
            L.runStart = new int[L.runs]; L.runEnd = new int[L.runs]; L.runTail = new int[L.runs]; L.runMatch = new int[L.runs];
            int at = 0;
            for (int r = 0; r < L.runs; r++)
            {
                int len = I2() & 0xFFFF, tail = I2(); L.runMatch[r] = I2();
                L.runStart[r] = at; L.runEnd[r] = at + len; L.runTail[r] = at + len + tail;
                at += len + tail;
            }
            if (at != L.samples) return null;
            L.yaw = new int[L.samples + 1]; L.pit = new int[L.samples + 1];
            int S1() { int v = (sbyte)b[p++]; return v == -128 ? I2() : v; }
            for (int i = 0; i < L.samples; i++)
            {
                L.yaw[i + 1] = L.yaw[i] + S1();
                L.pit[i + 1] = L.pit[i] + S1();
            }
            L.mask = new byte[L.samples];
            for (int r = 0; r < L.runs; r++)
            {
                int segs = I2() & 0xFFFF, s = L.runStart[r];
                for (int k = 0; k < segs; k++) { byte m = b[p++]; for (int c = I2() & 0xFFFF; c > 0; c--) L.mask[s++] = m; }
                if (s != L.runTail[r]) return null;
            }
            L.rowAt = new int[L.rows]; L.rowRun = new int[L.rows]; L.f = new float[L.rows * Dim]; L.adv = new float[L.rows * Ahead]; L.rowClass = new byte[L.rows]; L.later = new byte[L.rows];
            var n = new int[4];
            int q = 0;
            for (int r = 0; r < L.runs; r++)
            {
                for (int s = L.runStart[r]; s < L.runEnd[r] - 15 && q < L.rows; s += RowStep, q++)
                {
                    L.rowAt[q] = s; L.rowRun[q] = r;
                    int o = q * Dim;
                    for (int k = 0; k < 2 * Ahead; k++) L.f[o + k] = (sbyte)b[p++] * 0.1f;
                    for (int k = 0; k < Ahead; k++) L.adv[q * Ahead + k] = MathF.Sqrt(L.f[o + 2 * k] * L.f[o + 2 * k] + L.f[o + 2 * k + 1] * L.f[o + 2 * k + 1]);
                    L.f[o + KPitch] = (sbyte)b[p++] * 0.5f;
                    int flags = b[p++];
                    L.f[o + KSeen] = SinceLog(b[p++] * 0.05f);
                    L.f[o + KShot] = SinceLog(b[p++] * 0.05f);
                    L.f[o + KSpawn] = MathF.Max(0f, 1f - b[p++] * 0.05f / 2f);
                    L.f[o + KVelR] = (sbyte)b[p++] * 0.1f;
                    L.f[o + KVelF] = (sbyte)b[p++] * 0.1f;
                    float lost = (sbyte)b[p++] / 0.7f / 57.29578f;
                    L.f[o + KLostS] = MathF.Sin(lost);
                    L.f[o + KLostC] = MathF.Cos(lost);
                    L.f[o + KDead] = (flags & 8) != 0 ? 1f : 0f;
                    float speed = MathF.Sqrt(L.f[o + KVelR] * L.f[o + KVelR] + L.f[o + KVelF] * L.f[o + KVelF]);
                    L.f[o + KReload] = (flags & 4) != 0 ? 1f : 0f;
                    L.f[o + KRateY] = Squeeze(L.Rate(L.yaw, s, r));
                    L.f[o + KRateP] = Squeeze(L.Rate(L.pit, s, r));
                    int keys = L.mask[s];
                    L.f[o + KKeyX] = ((keys & D) != 0 ? 1f : 0f) - ((keys & A) != 0 ? 1f : 0f);
                    L.f[o + KKeyY] = ((keys & W) != 0 ? 1f : 0f) - ((keys & S) != 0 ? 1f : 0f);
                    L.f[o + KShort] = MathF.Max(0f, 1f - (L.runEnd[r] - s) / (float)Hz);
                    int c = (flags & 2) != 0 ? 3 : (flags & 1) != 0 ? 0 : speed > 1f ? 1 : 2;
                    L.rowClass[q] = (byte)c;
                    int then = L.mask[Math.Min(s + 80, L.runTail[r] - 1)];
                    L.later[q] = (byte)(((then & Sprint) != 0 ? 1 : 0) | ((then & 15) != 0 ? 2 : 0));
                    n[c]++;
                }
            }
            if (q != L.rows) return null;
            L.byClass = new[] { new int[n[0]], new int[n[1]], new int[n[2]], new int[n[3]] };
            Array.Clear(n, 0, 4);
            for (int i = 0; i < L.rows; i++) { int c = L.rowClass[i]; L.byClass[c][n[c]++] = i; }
            L.firstX = new sbyte[L.rows]; L.back = new float[L.rows]; L.idle = new float[L.rows];
            for (int i = 0; i < L.rows; i++)
            {
                int s = L.rowAt[i], tail = L.runTail[L.rowRun[i]], e = Math.Min(s + 35, tail), z = Math.Min(s + Hz, tail), n1 = 0, n0 = 0;
                for (int k = s; k < e && L.firstX[i] == 0; k++) L.firstX[i] = (sbyte)(((L.mask[k] & D) != 0 ? 1 : 0) - ((L.mask[k] & A) != 0 ? 1 : 0));
                for (int k = s; k < z; k++) { if ((L.mask[k] & S) != 0) n1++; else if ((L.mask[k] & 15) == 0) n0++; }
                L.back[i] = n1 / (float)Math.Max(1, z - s);
                L.idle[i] = n0 / (float)Math.Max(1, z - s);
            }
            L.fast = new float[L.rows]; L.calm = new float[L.rows];
            for (int i = 0; i < L.rows; i++)
            {
                int e = Math.Min(L.rowAt[i] + Hz, L.runTail[L.rowRun[i]]);
                float most = 0f;
                int slow = 0, of = 0;
                for (int k = L.rowAt[i]; k + 4 <= e; k += 2)
                {
                    float y = L.yaw[k + 4] - L.yaw[k], p2 = L.pit[k + 4] - L.pit[k];
                    float sq = y * y + p2 * p2;
                    most = MathF.Max(most, sq);
                    of++;
                    if (sq < 47f) slow++;                      // 6.9 counts in 40 ms = 12 deg/s
                }
                L.calm[i] = slow / (float)Math.Max(1, of);
                L.fast[i] = Math.Clamp(MathF.Log(MathF.Max(1f, MathF.Sqrt(most) * CountDeg * Hz / 4f / 200f)) * 1.442695f, 0f, 2f);
            }
            L.act = new float[L.rows];
            var sum = new int[L.samples + 1];
            for (int i = 0; i < L.samples; i++) sum[i + 1] = sum[i] + Math.Abs(L.yaw[i + 1] - L.yaw[i]) + Math.Abs(L.pit[i + 1] - L.pit[i]);
            for (int i = 0; i < L.rows; i++)
            {
                int s = L.rowAt[i], e = Math.Min(s + Hz, L.runTail[L.rowRun[i]] - 1);
                L.act[i] = MathF.Log(1f + (sum[e] - sum[s]) * CountDeg * Hz / Math.Max(1, e - s) / 5f) * 1.442695f;
            }
            return L;
        }

        /// <summary>Speed of the hand around a sample, deg/s.</summary>
        private float Rate(int[] c, int s, int run)
        {
            int a = Math.Max(runStart[run], s - 4), z = Math.Min(runTail[run], s + 4);
            return (c[z] - c[a]) * CountDeg * Hz / Math.Max(1, z - a);
        }

        /// <summary>Counts of the hand up to a place between two samples.</summary>
        public static float At(int[] c, float s)
        {
            int i = (int)s;
            if (i >= c.Length - 1) return c[c.Length - 1];
            return c[i] + (c[i + 1] - c[i]) * (s - i);
        }
    }

    /// <summary>12-23, model claude-sonnet-5-6. Where can an enemy appear? Knowledge of the map from recorded matches: on which square metres one stood when he came into sight, and
    /// from which square (3 m) lines of sight opened in which direction. Together with what can be seen from here (rays against the walls), the places near the own way counting
    /// more. Nothing about where anybody is now. Without the file only the walls count. The player's view sits there (median 18 deg beside it, the bots' 49).</summary>
    public sealed class LookPlaces
    {
        public const int Az = 36;                                  // azimuths of a fan of rays, every 10 degrees from north
        public const float Step = 10f, Far = 40f;
        private static readonly float[] Ring = { 3f, 5f, 8f, 12f, 17f, 23f, 30f, 40f }, Width = { 2f, 2.5f, 3.5f, 4.5f, 5.5f, 7f, 8f, 10f };
        private static readonly float[] Sin = Table(false), Cos = Table(true);
        private byte[] _w;                                         // weight of each square metre, 127 = a common place
        private int _x0, _z0, _nx, _nz;
        private byte[] _spot, _sure;                               // per square of _cell m: 36 directions of the openings seen from it (255 = the most), and how many there were
        private int _cell, _sx0, _sz0, _snx, _snz;
        private static System.Collections.Generic.Dictionary<string, LookPlaces> _maps;
        private static string _from;

        /// <summary>Drops the loaded maps, so that the next <see cref="For"/> reads the file again.</summary>
        public static void Forget() { _maps = null; _from = null; }

        private static float[] Table(bool cos)
        {
            var t = new float[Az];
            for (int i = 0; i < Az; i++) t[i] = cos ? MathF.Cos(i * Step / 57.29578f) : MathF.Sin(i * Step / 57.29578f);
            return t;
        }

        /// <summary>The places of one map, loaded once for all bots; null when the file or the map is missing. File: "LR2PLAC1", count of maps; per map the length of the name,
        /// the name, x and z of the first cell (m), cells in x and z, one byte per cell; then the size of a square of the openings (m), x and z of the first square, squares in x
        /// and z, 36 bytes per square and one byte per square for how sure they are.</summary>
        public static LookPlaces For(string path, string map)
        {
            if (_from != path)
            {
                _from = path;
                _maps = new System.Collections.Generic.Dictionary<string, LookPlaces>();
                try
                {
                    byte[] b = File.Exists(path) ? File.ReadAllBytes(path) : null;
                    if (b != null && b.Length > 12 && b[0] == 'L' && b[1] == 'R' && b[2] == '2' && b[3] == 'P' && b[7] == '1')
                    {
                        int p = 8;
                        int I4() { int v = BitConverter.ToInt32(b, p); p += 4; return v; }
                        for (int m = I4(); m > 0; m--)
                        {
                            int len = I4();
                            string name = System.Text.Encoding.UTF8.GetString(b, p, len);
                            p += len;
                            var one = new LookPlaces { _x0 = I4(), _z0 = I4(), _nx = I4(), _nz = I4() };
                            one._w = new byte[one._nx * one._nz];
                            Array.Copy(b, p, one._w, 0, one._w.Length);
                            p += one._w.Length;
                            one._cell = Math.Max(1, I4()); one._sx0 = I4(); one._sz0 = I4(); one._snx = I4(); one._snz = I4();
                            one._spot = new byte[one._snx * one._snz * Az];
                            Array.Copy(b, p, one._spot, 0, one._spot.Length);
                            p += one._spot.Length;
                            one._sure = new byte[one._snx * one._snz];
                            Array.Copy(b, p, one._sure, 0, one._sure.Length);
                            p += one._sure.Length;
                            _maps[name] = one;
                        }
                    }
                }
                catch (Exception) { _maps.Clear(); }
            }
            return _maps.TryGetValue(map, out var found) ? found : null;
        }

        private float At(float x, float z)
        {
            int i = (int)MathF.Floor(x) - _x0, k = (int)MathF.Floor(z) - _z0;
            return (uint)i < (uint)_nx && (uint)k < (uint)_nz ? _w[i * _nz + k] / 127f : 0f;
        }

        /// <summary>The directions in which lines of sight have opened for somebody standing here. The answer: how much they can be trusted (0 = nothing known).</summary>
        public static float Spot(LookPlaces p, float x, float z, float[] dirs)
        {
            if (p == null) return 0f;
            int i = (int)MathF.Floor((x - p._sx0) / p._cell), k = (int)MathF.Floor((z - p._sz0) / p._cell);
            if ((uint)i >= (uint)p._snx || (uint)k >= (uint)p._snz) return 0f;
            int o = (i * p._snz + k) * Az;
            for (int a = 0; a < Az; a++) dirs[a] = p._spot[o + a];
            return p._sure[i * p._snz + k] / 255f;
        }

        /// <summary>For each azimuth: the places where an enemy can stand that are seen from (x, z). <paramref name="fan"/>: free distance in each azimuth.</summary>
        public static void Seen(LookPlaces p, float x, float z, float[] fan, float[] score)
        {
            for (int i = 0; i < Az; i++)
            {
                float v = 0f;
                for (int r = 0; r < Ring.Length; r++)
                {
                    float d = Ring[r];
                    if (d >= fan[i]) break;
                    v += (p == null ? 1f : p.At(x + Sin[i] * d, z + Cos[i] * d)) * Width[r] * d / (d + 8f);
                }
                score[i] = v;
            }
        }

        private static float Smooth(float[] s, int i) => s[i] + 0.61f * (s[(i + 1) % Az] + s[(i + Az - 1) % Az]) + 0.14f * (s[(i + 2) % Az] + s[(i + Az - 2) % Az]);

        /// <summary>The azimuth to watch (deg): the most places, those near the way counting more. Added: <paramref name="spot"/> (the openings known from here) times
        /// <paramref name="spotWeight"/> (0: not). The last answer is kept while it is nearly as good. NaN: nothing to watch.</summary>
        public static float Best(float[] seen, float[] spot, float spotWeight, float wayDeg, float nearDeg, float keep, float last, float[] work)
        {
            float most = 1e-6f, mostSpot = 1e-6f;
            bool known = spot != null && spotWeight > 0f;
            for (int i = 0; i < Az; i++)
            {
                most = MathF.Max(most, Smooth(seen, i));
                if (known) mostSpot = MathF.Max(mostSpot, Smooth(spot, i));
            }
            int b = 0;
            for (int i = 0; i < Az; i++)
            {
                float off = MathF.Abs(((i * Step - wayDeg) % 360f + 540f) % 360f - 180f);
                float v = Smooth(seen, i) / most;
                if (known) v += spotWeight * Smooth(spot, i) / mostSpot;
                v *= MathF.Exp(-off / MathF.Max(1f, nearDeg));
                work[i] = v;
                if (v > work[b]) b = i;
            }
            if (work[b] <= 1e-4f) return float.NaN;
            if (!float.IsNaN(last))
            {
                int near = (int)MathF.Round((last % 360f + 360f) / Step) % Az, q = near;
                for (int d = -2; d <= 2; d++) { int j = (near + d + Az) % Az; if (work[j] > work[q]) q = j; }
                if (work[q] * keep > work[b]) b = q;
            }
            float l = work[(b + Az - 1) % Az], c = work[b], r2 = work[(b + 1) % Az];
            return b * Step + 0.5f * Step * Math.Clamp((r2 - l) / MathF.Max(1e-9f, 2f * c - l - r2), -1f, 1f);
        }
    }

    /// <summary>What a bot is doing at this moment, in the same terms as a row of the library.</summary>
    public struct LookNow
    {
        public float[] way;                                        // his way ahead: right and forward of his VIEW at LookLibrary.WayAt metres along it; null = he may go where he likes
        public bool hold;                                          // he wants to stay where he is
        public float velR, velF;                                   // speed of the body to the right and forward of the view, m/s
        public float keyX, keyY;                                   // keys held at the moment, -1, 0, 1
        public float lastX;                                        // the last strafe key of the last 0.6 s, -1, 0, 1
        public float pitch, sinceSeen, sinceShot, sinceSpawn;
        public float lostDeg;                                      // where the enemy last seen went out of view, deg to the right of the view
        public bool lostDead;                                      // he is dead
        public bool sprint, sights, reload;
        public float[] clear;                                      // free ground in the eight directions of the keys (0 forward, then clockwise), metres; null = no walls known
        public float[] see;                                        // how far he can see in 16 directions at the height of his eyes (0 forward, then clockwise), metres; null = not known
        public float openDeg;                                      // where an enemy can appear (LookPlaces), deg to the right of the view ...
        public bool open;                                          // ... and whether it is known
    }

    /// <summary>Weights and limits of the choice.</summary>
    public sealed class LookKnobs
    {
        public float w0 = 0.6f, w1 = 1f, w2 = 1f, w3 = 0.7f;       // direction of the way ahead after 0.3, 0.6, 1 and 1.5 s
        public float wAdv = 2f, wLater = 0f, wNow = 0f, wAct = 0f, rest = 0f, pace = 0f, paceFire = 1f;                       // the advance the free draw has chosen, and whether he sprints or moves at all 0.8 s later
        public float wRateY = 0.1f, wRateP = 0.05f, wPitch = 0.5f, wSeen = 0.5f, wShot = 0.3f, wReload = 0.7f, wShort = 1f, wSpawn = 1f, wVel = 1f, wKeys = 0.1f, wLost = 1f, wDead = 0.5f, wWall = 6f;
        public float wCalm = 0f;                                   // cost of a second with a resting hand: a calm fragment stays on any way for longer than a lively one, so there would be too many
        public float wFast = 0f;                                   // cost of very fast flicks: the way and the walls ask for turns, and the same turn can be had slower
        public float wBack = 0f, wIdle = 0f, wFlip = 0f;           // cost of S keys and of no keys in the next second; cost of beginning with the strafe key against the last one
        public float wSights = 0f;                                 // cost of playing on when the recording has its sights down and the bot's are up, or the other way round
        public float stateSights = 1f;                             // share of the weights of keys and speed held at the moment while the sights are up: that is when his feet change
        public float paceSights = 1f;                              // share of the pace cost while the sights are up
        public float breakRel = 0f;                                // 1: a fragment is left when it has become worse than it was at its beginning, 0: at a fixed cost
        public float wSee = 0f, seeNear = 1.8f;                    // cost of turning the view to something nearer than this
        public float wOpen = 0f, openWide = 60f;                   // cost of a fragment whose view does not go where an enemy can appear; the full cost at this error (deg)
        public float openFree = 0f;                                // ... and no cost up to this error: the eyes go on moving around the place
        public float wNear = 0f;                                   // cost of a fragment from another stretch of the player's matches than the last one (a calm or a busy spell lasts)
        public float wHome = 0f;                                   // cost of a fragment from another match than those around the one drawn for this life (nobody plays all their days at once)
        public int homeSpan = 1;
        public int nearRuns = 10, oldFrom = 1000;                  // matches from this number on are older sittings
        public float oldCost = 0f;
        public float minPlay = 0.8f, keepBelow = 0.6f, margin = 0.4f, breakAt = 4f, wallBreak = 0.6f;
        public float holdSec = 0f;                                 // a fragment is not left before it has played this long, unless it ends or is blocked; 0 = at any time
        public float keysHold = 0f;                                // where two fragments join, the fingers stay as they were until the new recording itself changes a key, at most this long (s); 0 = not
        public float gain = 0.15f, gainDeg = 20f, gainPitch = 0.25f, blendSec = 0.05f, recentSec = 45f, recentCost = 3f;
        public int tries = 2000, free = 400;                       // rows looked at for the fit, and for the free draw before it
        public bool mirror = true, ownPace = false, keepPlan = false;                // ownPace: velocity and keys of the moment are those of the recording that plays
    }

    /// <summary>12-23, model claude-sonnet-5-6. Recorded keys that end at a wall: what to press instead. The recording's pattern stays as far as it can.</summary>
    public static class LookWalls
    {
        /// <summary>Keys as -1, 0, 1 (right, forward). (x, y): the recording's, walled. xFree, yFree: of a diagonal, is the one direction alone free. (wx, wy): what
        /// the old rule presses towards the way. A diagonal loses the key that runs into the wall. Else the way says where, but never with the other strafe key and
        /// never with S when the recording has none; if nothing is left of it, the recording's keys stay.</summary>
        public static void Instead(int x, int y, bool xFree, bool yFree, int wx, int wy, out int nx, out int ny)
        {
            if (x != 0 && y != 0 && yFree) { nx = 0; ny = y; return; }
            if (x != 0 && y != 0 && xFree) { nx = x; ny = 0; return; }
            nx = x != 0 && wx == -x ? 0 : wx;
            ny = y >= 0 && wy < 0 ? 0 : wy;
            if (nx == 0 && ny == 0) { nx = x; ny = y; }
        }
    }

    /// <summary>12-23, model claude-sonnet-5-6. A key state is sent only when it has been wanted for some time: a finger that leaves a key and is back within a few
    /// hundredths of a second, or the other way round, never shows. Every change comes that much later.</summary>
    public struct LookDebounce
    {
        private int _out, _want;
        private float _since;
        private bool _has;

        public void Reset() => _has = false;

        /// <summary>Keys as any number that stands for one state. The answer is the state to send.</summary>
        public int Next(int keys, float now, float sec)
        {
            if (!_has) { _has = true; _out = _want = keys; _since = now; return keys; }
            if (keys != _want) { _want = keys; _since = now; }
            if (_out != _want && now - _since >= sec - 0.002f) _out = _want;
            return _out;
        }
    }

    /// <summary>Plays the library for one bot. Two steps: a free draw (what the player does in a moment like this) gives how far the way goes in the next 1.5 s; then the fragment with this
    /// advance is taken whose way fits the bot's way best. Without the first step rest would win too often: who stands never leaves the way.</summary>
    public sealed class LookPlayer
    {
        private readonly LookLibrary _l;
        private readonly LookKnobs _k;
        private readonly float[] _used;                            // when a run was played last, by his own clock
        private readonly float[] _q = new float[LookLibrary.Dim], _w = new float[LookLibrary.Dim], _way = new float[2 * LookLibrary.WayN], _adv = new float[LookLibrary.Ahead], _clear = new float[8], _see = new float[16];
        private bool _hasWay, _walls, _sees, _first, _hold, _cut;
        private float _openDeg, _wOpen;                            // where an enemy can appear, seen from the view; what it counts at the moment
        private float _lastX, _startCont;
        private uint _rng;
        private int _home;
        private float _pace, _act, _clock, _pos, _since, _yawGain, _pitchGain, _blend, _oldPos, _oldSign, _rateY, _rateP;
        private int _row = -1, _oldRow = -1, _tick, _lastRun = -1, _then, _now;
        private float _sign = 1f;
        public int searches, switches;
        /// <summary>The frame of the game, set by the caller: at most one bot looks for a new fragment in a frame, the others play on for one frame more. 0 = no limit (offline).</summary>
        public static int Frame;
        private static int _searchedIn;
        /// <summary>The frame count of the game starts again with a new run.</summary>
        public static void Forget() => Frame = _searchedIn = 0;
        public readonly int[] why = new int[7];                    // reasons of the searches: begin, blocked, end of the run, wall ahead, far off, after the least time, none
        public float lastCost, contCost, costSum, drawnSum, takenSum;
        /// <summary>The recorded keys lead straight into a wall: the next step takes another fragment.</summary>
        public bool blocked;
        /// <summary>The last question and what the hand did then (for the test log).</summary>
        public LookNow asked;
        public float askedRateY, askedRateP, askedCont;
        public bool asks;
        public int skipMatch = -1;                                 // test only: a match that must not be used
        private int _oldKeys, _newKeys;                            // at a joint: the keys held before it and those the new recording began with (keysHold)
        private float _keysLeft;
        private const int Keys = LookLibrary.W | LookLibrary.S | LookLibrary.A | LookLibrary.D | LookLibrary.Sprint;

        public LookPlayer(LookLibrary lib, LookKnobs knobs, uint seed)
        {
            _l = lib; _k = knobs; _rng = seed == 0 ? 1u : seed;
            _used = new float[lib.runs];
            for (int i = 0; i < _used.Length; i++) _used[i] = -1e6f;
        }

        /// <summary>A few seconds of play for nobody: every part of the search is compiled in full afterwards. Uses only its own numbers.</summary>
        public static void Rehearse(LookLibrary lib)
        {
            var knobs = new LookKnobs { wSee = 1f, seeNear = 3f, wWall = 1f, wOpen = 1f, openWide = 40f, wAct = 0.1f, wNow = 3f, wLater = 3f, wFlip = 0.1f, wBack = 0.1f, wIdle = 0.1f, wFast = 0.1f, wCalm = 0.1f, wHome = 0.1f, wNear = 0.1f, wSights = 0.1f, oldCost = 0.1f, tries = 200, free = 100, keysHold = 0.1f, minPlay = 0.2f, ownPace = true };
            var p = new LookPlayer(lib, knobs, 77u);
            var now = new LookNow { way = new float[2 * LookLibrary.WayN], clear = new float[8], see = new float[16], open = true, openDeg = 30f, sinceSeen = 5f, sinceShot = 5f, sinceSpawn = 9f, velF = 4f, keyY = 1f };
            for (int i = 0; i < 16; i++) { now.see[i] = 2f + i; if (i < 8) now.clear[i] = 0.5f + 0.3f * i; }
            p.NewLife();
            p.Begin(0f, 0f);
            for (int i = 0; i < 400; i++)
            {
                float a = i * 0.05f;
                for (int k = 0; k < LookLibrary.WayN; k++) { now.way[2 * k] = MathF.Sin(a) * LookLibrary.WayAt[k]; now.way[2 * k + 1] = MathF.Cos(a) * LookLibrary.WayAt[k]; }
                now.sprint = (i / 50 & 1) != 0; now.sights = (i / 100 & 1) != 0; now.hold = i % 90 > 80;
                p.blocked = i % 40 == 39;
                p.Step(now, 0.02f, false, out _, out _);
            }
        }

        public bool Playing => _row >= 0;
        /// <summary>Keys and state of the recording at this moment (left and right changed over when the fragment is played mirrored).</summary>
        public int Mask
        {
            get
            {
                int m = Recorded;
                return _keysLeft > 0f && (m & Keys) == _newKeys ? (m & ~Keys) | _oldKeys : m;
            }
        }
        private int Recorded
        {
            get
            {
                if (_row < 0) return 0;
                int m = _l.mask[Math.Min((int)_pos, _l.runTail[_l.rowRun[_row]] - 1)];
                return _sign > 0f ? m : (m & ~12) | ((m & 4) << 1) | ((m & 8) >> 1);
            }
        }

        /// <summary>The player was left a moment ago (gap, s): its recording goes on from where it would be by now instead of a new one. False: it has none or it is over.</summary>
        public bool Resume(float gap, float rateYaw, float ratePitch)
        {
            if (_row < 0 || blocked) return false;
            float to = _pos + MathF.Max(0f, gap) * LookLibrary.Hz;
            if (to >= _l.runEnd[_l.rowRun[_row]] - 1) return false;
            _pos = to; _since += gap; _clock += gap; _oldRow = -1; _keysLeft = 0f; _tick = 0;
            _rateY = rateYaw; _rateP = ratePitch; _blend = _k.blendSec;                 // from the hand's speed of this moment
            return true;
        }
        /// <summary>The next step asks for the way and the walls (ten times a second, and when a fragment ends).</summary>
        public bool AsksNow(float dt) => _row < 0 || blocked || _tick <= 1 || _pos + dt * LookLibrary.Hz >= _l.runEnd[_l.rowRun[_row]] - 1;
        public int Row => _row;
        public int Sample => _row < 0 ? -1 : (int)_pos;
        public float Side => _sign;
        public float Played => _since;
        /// <summary>How far the recording goes in the next 1.5 s from here.</summary>
        public float AdvanceNow => _row < 0 ? 0f : _l.adv[NearestRow(_l.rowRun[_row]) * LookLibrary.Ahead + LookLibrary.Ahead - 1];

        private float Rnd()
        {
            _rng ^= _rng << 13; _rng ^= _rng >> 17; _rng ^= _rng << 5;
            return (_rng & 0xFFFFFF) / 16777216f;
        }

        /// <summary>A new life: from which of the player's matches does the bot mostly play?</summary>
        public void NewLife()
        {
            if (_k.wHome <= 0f) return;
            for (int i = 0; i < 20; i++) { _home = _l.runMatch[(int)(Rnd() * _l.runs)]; if (_home < _k.oldFrom || Rnd() < MathF.Exp(-_k.oldCost * 2f)) break; }
        }

        /// <summary>A new time without an enemy begins; the hand moves with this speed (deg/s) at the moment.</summary>
        public void Begin(float rateYaw, float ratePitch)
        {
            Leave();
            _oldRow = -1; _blend = 0f; _keysLeft = 0f;
            _rateY = rateYaw; _rateP = ratePitch;
        }

        private void Leave()
        {
            if (_row >= 0) { _lastRun = _l.rowRun[_row]; _used[_lastRun] = _clock; }
            _row = -1;
        }

        /// <summary>How well the moment of a row fits, without the way. Above <paramref name="most"/> the rest is not added up: nothing in it is negative.</summary>
        [MethodImpl(Full)]
        private float Moment(int row, float most = float.MaxValue)
        {
            var f = new ReadOnlySpan<float>(_l.f, row * LookLibrary.Dim, LookLibrary.Dim);
            var w = new ReadOnlySpan<float>(_w, 0, LookLibrary.Dim);
            var q = new ReadOnlySpan<float>(_q, 0, LookLibrary.Dim);
            float s = 0f;
            int k = 2 * LookLibrary.Ahead;
            for (; k < 15; k++) { float d = f[k] - q[k]; s += w[k] * d * d; }
            if (s >= most) return s;
            for (; k < LookLibrary.Dim; k++) { float d = f[k] - q[k]; s += w[k] * d * d; }
            return s;
        }
        // compiled in full at the first call: the search runs seldom, and the quick first version of the compiler took 9 ms for it
        private const MethodImplOptions Full = MethodImplOptions.AggressiveOptimization;

        /// <summary>Place on his way this many metres ahead, right and forward of the view.</summary>
        private void Way(float dist, out float r, out float f)
        {
            float[] at = LookLibrary.WayAt;
            int i = 1;
            while (i < LookLibrary.WayN - 1 && at[i] < dist) i++;
            float u = Math.Min(1.5f, (dist - at[i - 1]) / (at[i] - at[i - 1]));
            r = _way[2 * i - 2] + (_way[2 * i] - _way[2 * i - 2]) * u;
            f = _way[2 * i - 1] + (_way[2 * i + 1] - _way[2 * i - 1]) * u;
        }

        /// <summary>How far the way of a row leaves the bot's way, relative to its length.</summary>
        [MethodImpl(Full)]
        private float OffWay(int row)
        {
            float s = 0f;
            int o = row * LookLibrary.Dim, a = row * LookLibrary.Ahead;
            for (int t = 0; t < LookLibrary.Ahead; t++)
            {
                float dist = _l.adv[a + t];
                Way(dist, out float r, out float f);
                float dr = _l.f[o + 2 * t] - r, df = _l.f[o + 2 * t + 1] - f, n = 0.5f + dist;
                s += (t == 0 ? _k.w0 : t == 1 ? _k.w1 : t == 2 ? _k.w2 : _k.w3) * (dr * dr + df * df) / (n * n);
            }
            return s;
        }

        /// <summary>Metres the movement of a row leads into walls in the next 0.6 s. His planned way is free ground, so only what leaves it counts.</summary>
        [MethodImpl(Full)]
        private float IntoWalls(int row)
        {
            float s = 0f;
            int o = row * LookLibrary.Dim, a = row * LookLibrary.Ahead;
            for (int t = 0; t < 2; t++)
            {
                float dist = _l.adv[a + t];
                if (dist < 0.25f) continue;
                float r = _l.f[o + 2 * t], f = _l.f[o + 2 * t + 1], turn = MathF.Atan2(r, f) * 1.2732395f + 8f;      // in steps of 45 degrees
                int i = (int)turn;
                float c = _clear[i & 7] + (_clear[(i + 1) & 7] - _clear[i & 7]) * (turn - i), over = dist + 0.15f - c;
                if (over <= 0f || c > 2.9f) continue;                                                                   // 3 m: no wall found
                if (_hasWay)
                {
                    Way(dist, out float wr, out float wf);
                    over = MathF.Min(over, MathF.Max(0f, MathF.Sqrt((r - wr) * (r - wr) + (f - wf) * (f - wf)) - 0.3f));
                }
                s += over;
            }
            return s * _k.wWall;
        }

        /// <summary>How much a row looks at something near in the next 1.5 s: the free view from here in the direction it will have then, less the way made towards it.</summary>
        [MethodImpl(Full)]
        private float IntoSight(int row)
        {
            float s = 0f;
            int o = row * LookLibrary.Dim, at = _l.rowAt[row], end = _l.runTail[_l.rowRun[row]];
            for (int t = 0; t < LookLibrary.Ahead; t++)
            {
                int then = Math.Min(at + SeeAt[t], end);
                float turn = (_l.yaw[then] - _l.yaw[at]) * LookLibrary.CountDeg, a = turn / 22.5f + 1024f, rad = turn / 57.29578f;
                int i = (int)a;
                float c = _see[i & 15] + (_see[(i + 1) & 15] - _see[i & 15]) * (a - i);
                c -= _l.f[o + 2 * t] * MathF.Sin(rad) + _l.f[o + 2 * t + 1] * MathF.Cos(rad);
                if (c < _k.seeNear) s += SeeW[t] * (1f - MathF.Max(0f, c) / _k.seeNear);
            }
            return s * _k.wSee;
        }
        private static readonly int[] SeeAt = { 30, 60, 100, 150 };
        private static readonly float[] SeeW = { 1f, 1f, 0.7f, 0.4f };

        /// <summary>How far the view of a recording, from this sample on, stays away from the place where an enemy can appear (after .3, .6 and 1 s).</summary>
        [MethodImpl(Full)]
        private float OffOpen(int from, int end)
        {
            float s = 0f, wide = MathF.Max(5f, _k.openWide);
            for (int t = 0; t < 3; t++)
            {
                float turn = (_l.yaw[Math.Min(from + SeeAt[t], end)] - _l.yaw[from]) * LookLibrary.CountDeg;
                float off = MathF.Abs(((_openDeg - turn) % 360f + 540f) % 360f - 180f);
                s += OpenW[t] * MathF.Min(1f, MathF.Max(0f, off - _k.openFree) / wide);
            }
            return s * _wOpen;
        }
        private static readonly float[] OpenW = { 0.2f, 0.35f, 0.45f };

        private bool Blocked(int row, float sign)
        {
            if (!_walls) return false;
            if (sign < 0f) Mirror();
            bool r = IntoWalls(row) > 0f;
            if (sign < 0f) Mirror();
            return r;
        }

        private int Now(int row) { int m = _l.mask[_l.rowAt[row]]; return ((m & 15) != 0 ? 1 : 0) + ((m & LookLibrary.Sprint) != 0 ? 2 : 0); }

        [MethodImpl(Full)]
        private float OffAdvance(int row)
        {
            int a = row * LookLibrary.Ahead;
            float s = 0f;
            for (int t = 1; t < LookLibrary.Ahead; t++) { float n = 0.7f + _adv[t], d = (_l.adv[a + t] - _adv[t]) / n; s += d * d; }
            s *= _k.wAdv / 3f;
            if (_k.wNow > 0f)
            {
                // beside a wall "rest first, then go" fits best: whether his fingers are down at this moment comes from the free draw too
                float n = 0.35f + _adv[0], d = (_l.adv[a] - _adv[0]) / n;
                s += _k.wNow * (d * d + (Now(row) == _now ? 0f : 1f));
            }
            if (_k.wAct > 0f) { float d = _l.act[row] - _act; s += _k.wAct * d * d; }
            int d2 = _l.later[row] ^ _then;
            return d2 == 0 ? s : s + _k.wLater * ((d2 & 1) + (d2 >> 1));
        }

        private void Ask(in LookNow n)
        {
            float[] q = _q, w = _w;
            _hasWay = n.way != null;
            _hold = n.hold;
            if (_hasWay) Array.Copy(n.way, _way, _way.Length);
            q[LookLibrary.KRateY] = LookLibrary.Squeeze(_rateY); w[LookLibrary.KRateY] = _k.wRateY;
            q[LookLibrary.KRateP] = LookLibrary.Squeeze(_rateP); w[LookLibrary.KRateP] = _k.wRateP;
            q[LookLibrary.KPitch] = n.pitch; w[LookLibrary.KPitch] = _k.wPitch / 36f;
            q[LookLibrary.KSeen] = LookLibrary.SinceLog(n.sinceSeen); w[LookLibrary.KSeen] = _k.wSeen;
            q[LookLibrary.KShot] = LookLibrary.SinceLog(n.sinceShot); w[LookLibrary.KShot] = _k.wShot;
            q[LookLibrary.KReload] = n.reload ? 1f : 0f; w[LookLibrary.KReload] = _k.wReload;
            q[LookLibrary.KShort] = 0f; w[LookLibrary.KShort] = _k.wShort;
            q[LookLibrary.KSpawn] = MathF.Max(0f, 1f - n.sinceSpawn / 2f); w[LookLibrary.KSpawn] = _k.wSpawn;
            float v = 1f + MathF.Sqrt(n.velR * n.velR + n.velF * n.velF), feet = n.sights ? _k.stateSights : 1f;
            q[LookLibrary.KVelR] = n.velR; q[LookLibrary.KVelF] = n.velF; w[LookLibrary.KVelR] = w[LookLibrary.KVelF] = feet * _k.wVel / (v * v);
            q[LookLibrary.KKeyX] = n.keyX; q[LookLibrary.KKeyY] = n.keyY; w[LookLibrary.KKeyX] = w[LookLibrary.KKeyY] = feet * _k.wKeys;
            float fresh = Math.Clamp((4f - n.sinceSeen) / 2.5f, 0f, 1f), lost = n.lostDeg / 57.29578f;        // the place where he went out of view counts for some seconds
            q[LookLibrary.KLostS] = MathF.Sin(lost); q[LookLibrary.KLostC] = MathF.Cos(lost); w[LookLibrary.KLostS] = w[LookLibrary.KLostC] = _k.wLost * fresh;
            q[LookLibrary.KDead] = n.lostDead ? 1f : 0f; w[LookLibrary.KDead] = _k.wDead * fresh;
            _pace = _k.pace * (n.sinceShot < 0.25f ? _k.paceFire : 1f) * (n.sights ? _k.paceSights : 1f);
            _walls = n.clear != null;
            if (_walls) Array.Copy(n.clear, _clear, 8);
            _lastX = n.lastX;
            // for some seconds after an enemy went out of view the place where he was counts (above), not the places where one may appear
            _wOpen = n.open ? _k.wOpen * (n.lostDead ? 1f : 1f - fresh) : 0f;
            _openDeg = n.openDeg;
            _sees = _k.wSee > 0f && n.see != null;
            if (_sees) Array.Copy(n.see, _see, 16);
        }

        private void Mirror()
        {
            for (int t = 0; t < LookLibrary.WayN; t++) _way[2 * t] = -_way[2 * t];
            _q[LookLibrary.KRateY] = -_q[LookLibrary.KRateY];
            _q[LookLibrary.KVelR] = -_q[LookLibrary.KVelR];
            _q[LookLibrary.KKeyX] = -_q[LookLibrary.KKeyX];
            _lastX = -_lastX;
            _openDeg = -_openDeg;
            _q[LookLibrary.KLostS] = -_q[LookLibrary.KLostS];
            if (_walls) for (int i = 1; i < 4; i++) (_clear[i], _clear[8 - i]) = (_clear[8 - i], _clear[i]);
            if (_sees) for (int i = 1; i < 8; i++) (_see[i], _see[16 - i]) = (_see[16 - i], _see[i]);
        }

        /// <summary>Best row of a random part of the pool; fit: with way and advance.</summary>
        [MethodImpl(Full)]
        private float Best(int[] pool, int count, bool fit, out int bestRow, out float bestSign)
        {
            bestRow = -1; bestSign = 1f;
            float best = float.MaxValue;
            if (pool.Length == 0 || count <= 0) return best;       // a library without moments of this class: no new fragment
            int near = _k.wNear > 0f ? (_row >= 0 ? _l.rowRun[_row] : _lastRun) : -1, own = _row >= 0 ? _l.rowRun[_row] : -1;
            for (int side = 0; side < (_k.mirror ? 2 : 1); side++)
            {
                if (side == 1) Mirror();
                int tries = Math.Min(pool.Length, count), step = Math.Max(1, pool.Length / tries), i = (int)(Rnd() * pool.Length);
                for (int k = 0; k < tries; k++, i += step)
                {
                    if (i >= pool.Length) i -= pool.Length;
                    int row = pool[i], run = _l.rowRun[row];
                    float s = Moment(row, best);
                    if (s >= best) continue;
                    if (run == own || _clock - _used[run] < _k.recentSec) s += _k.recentCost;
                    int m = _l.runMatch[run];
                    if (m == skipMatch) continue;
                    if (m >= _k.oldFrom) s += _k.oldCost;
                    if (_k.wFlip > 0f && _l.firstX[row] * _lastX < 0f) s += _k.wFlip;
                    if (_k.wBack > 0f) s += _k.wBack * _l.back[row];
                    if (_k.wFast > 0f) s += _k.wFast * _l.fast[row];
                    if (_k.wCalm > 0f) s += _k.wCalm * _l.calm[row];
                    if (_k.wIdle > 0f && !_hold) s += _k.wIdle * _l.idle[row];
                    if (_k.wHome > 0f && Math.Abs(m - _home) > _k.homeSpan) s += _k.wHome;
                    if (near >= 0 && (Math.Abs(run - near) > _k.nearRuns || m != _l.runMatch[near])) s += _k.wNear;
                    if (fit)
                    {
                        s += OffAdvance(row);
                        if (s >= best) continue;
                        if (_walls) s += IntoWalls(row);
                        if (_hasWay) s += OffWay(row);
                        if (_sees && s < best) s += IntoSight(row);
                        if (_wOpen > 0f && s < best) s += OffOpen(_l.rowAt[row], _l.runTail[run]);
                    }
                    else
                    {
                        float far = _l.adv[row * LookLibrary.Ahead + LookLibrary.Ahead - 1];
                        s += _k.rest * MathF.Max(0f, 1f - far / 3f) + _pace * MathF.Max(0f, 1f - far / 8f);
                    }
                    if (s < best) { best = s; bestRow = row; bestSign = side == 0 ? 1f : -1f; }
                }
                if (side == 1) Mirror();
            }
            return best;
        }

        private void Search(in LookNow n, float cont, bool ended)
        {
            searches++;
            asked = n; askedRateY = _rateY; askedRateP = _rateP; askedCont = cont; asks = true;
            bool moves = n.velR * n.velR + n.velF * n.velF > 1f;
            int c = n.sights ? 3 : n.sprint ? 0 : moves ? 1 : 2;
            int[] pool = _l.byClass[c];
            if (pool.Length < 200) pool = _l.byClass[moves ? 1 : 2];
            int row; float sign, best;
            if (n.hold)
            {
                for (int t = 0; t < LookLibrary.Ahead; t++) _adv[t] = 0f;
                _then = _now = 0;
                _act = 1.5f;
                best = Best(pool, _k.tries, true, out row, out sign);
            }
            else
            {
                // left early (a wall, a bend): what he was about to do stays, only a recording that does it this way is looked for. A new free draw every time would lose
                // the long runs: they last because the player was going somewhere, which the moment does not show.
                int plan = _k.keepPlan && !ended && _row >= 0 ? NearestRow(_l.rowRun[_row]) : -1;
                // walls must not count in the free draw: near them only rests would be left, and he would stand
                if (plan >= 0) { row = plan; sign = _sign; best = 0f; }
                else best = Best(pool, _k.free, false, out row, out sign);
                if (row >= 0 && (plan >= 0 || _hasWay || Blocked(row, sign)))
                {
                    for (int t = 0; t < LookLibrary.Ahead; t++) _adv[t] = _l.adv[row * LookLibrary.Ahead + t];
                    _then = _l.later[row]; _now = Now(row); _act = _l.act[row];
                    best = Best(pool, _k.tries, true, out row, out sign);
                    if (row >= 0) { drawnSum += _adv[LookLibrary.Ahead - 1]; takenSum += _l.adv[row * LookLibrary.Ahead + LookLibrary.Ahead - 1]; }
                }
            }
            if (row < 0 || best + (cont < 1e8f ? _k.margin : 0f) >= cont) return;
            switches++;
            lastCost = best;
            costSum += best;
            // a joint is no reason to move a finger (not where the old one was blocked: there the keys have to change)
            bool joint = _k.keysHold > 0f && _row >= 0 && !_cut;
            int held = joint ? Mask & Keys : 0;
            if (_row >= 0) { _oldRow = _row; _oldPos = _pos; _oldSign = _sign; _blend = _k.blendSec; Leave(); }
            else { _oldRow = -1; _blend = _k.blendSec; }
            _row = row; _sign = sign; _pos = _l.rowAt[row]; _since = 0f; _tick = 0; _first = true;
            _keysLeft = joint ? _k.keysHold : 0f;
            if (joint) { _oldKeys = held; _newKeys = Recorded & Keys; }
        }

        /// <summary>The next step of the view in degrees (yaw right, pitch down). <paramref name="tail"/>: an enemy has just come into view and he has not noticed him
        /// yet; the hand goes on.</summary>
        public void Step(in LookNow given, float dt, bool tail, out float yawStep, out float pitchStep)
        {
            LookNow n = given;
            _clock += dt;
            _since += dt;
            int run = _row >= 0 ? _l.rowRun[_row] : -1;
            bool over = run < 0 || blocked || _pos + dt * LookLibrary.Hz >= (tail ? _l.runTail[run] : _l.runEnd[run]) - 1;
            _tick--;
            if ((over || _tick <= 0) && !(tail && !over))
            {
                _tick = Math.Max(1, (int)(0.1f / MathF.Max(dt, 0.001f)));
                if (_row >= 0 && _k.ownPace)
                {
                    // his pace is the recorded one: a wall or a slow start must not make him somebody who rests
                    int at = NearestRow(run), o = at * LookLibrary.Dim, m = Mask;
                    n.velR = _sign * _l.f[o + LookLibrary.KVelR]; n.velF = _l.f[o + LookLibrary.KVelF];
                    n.keyX = ((m & LookLibrary.D) != 0 ? 1f : 0f) - ((m & LookLibrary.A) != 0 ? 1f : 0f); n.keyY = ((m & LookLibrary.W) != 0 ? 1f : 0f) - ((m & LookLibrary.S) != 0 ? 1f : 0f);
                    n.sprint = (m & LookLibrary.Sprint) != 0;
                }
                Ask(n);
                float cont = 1e9f, wall = 0f;
                bool wasBlocked = blocked;
                blocked = false;
                _cut = wasBlocked;
                if (!over)
                {
                    int row = NearestRow(run);
                    if (_sign < 0f) Mirror();
                    float end = _l.f[row * LookLibrary.Dim + LookLibrary.KShort];
                    cont = Moment(row) - _w[LookLibrary.KShort] * end * end;
                    if (_hasWay && !n.hold) cont += OffWay(row);
                    if (n.hold) cont += _l.adv[row * LookLibrary.Ahead + 2] * _l.adv[row * LookLibrary.Ahead + 2];
                    if (_walls) cont += wall = IntoWalls(row);
                    if (_sees) cont += IntoSight(row);
                    if (_wOpen > 0f) cont += OffOpen((int)_pos, _l.runTail[run]);
                    if (_k.wBack > 0f) cont += _k.wBack * _l.back[row];
                    if (_k.wFast > 0f) cont += _k.wFast * _l.fast[row];
                    if (_k.wCalm > 0f) cont += _k.wCalm * _l.calm[row];
                    if (_k.wIdle > 0f && !_hold) cont += _k.wIdle * _l.idle[row];
                    if (_k.wSights > 0f && ((Mask & LookLibrary.Sights) != 0) != n.sights) cont += _k.wSights;
                    if (_sign < 0f) Mirror();
                    contCost = cont;
                    if (_first) { _startCont = cont; _first = false; }
                }
                float more = _k.breakRel * _startCont;
                if (!tail) why[over ? (run < 0 ? 0 : wasBlocked ? 1 : 2) : wall > _k.wallBreak ? 3 : cont > _k.breakAt + more ? 4 : _since >= _k.minPlay && cont > _k.keepBelow + more ? 5 : 6]++;
                if (!tail && (over || (_since >= _k.holdSec && (cont > _k.breakAt + more || wall > _k.wallBreak || (_since >= _k.minPlay && cont > _k.keepBelow + more))))) 
                {
                    if (over || Frame == 0 || _searchedIn != Frame) { if (Frame != 0) _searchedIn = Frame; Search(n, cont, run < 0 || _pos + dt * LookLibrary.Hz >= _l.runEnd[run] - 1); }
                    else _tick = 1;
                }
                if (_row >= 0) Gains(n);
            }
            if (_row < 0) { yawStep = pitchStep = 0f; return; }
            float to = MathF.Min(_pos + dt * LookLibrary.Hz, _l.runTail[_l.rowRun[_row]]);
            float y = _sign * (LookLibrary.At(_l.yaw, to) - LookLibrary.At(_l.yaw, _pos)) * LookLibrary.CountDeg;
            float p = (LookLibrary.At(_l.pit, to) - LookLibrary.At(_l.pit, _pos)) * LookLibrary.CountDeg;
            _pos = to;
            if (_keysLeft > 0f) { _keysLeft -= dt; if ((Recorded & Keys) != _newKeys) _keysLeft = 0f; }        // the recording has moved a finger: from here on it has them all
            y *= 1f + (y > 0f ? _yawGain : -_yawGain);
            p *= 1f + (p > 0f ? _pitchGain : -_pitchGain);
            if (_blend > 0f)
            {
                float oy = _rateY * dt, op = _rateP * dt;
                if (_oldRow >= 0)
                {
                    float oto = MathF.Min(_oldPos + dt * LookLibrary.Hz, _l.runTail[_l.rowRun[_oldRow]]);
                    oy = _oldSign * (LookLibrary.At(_l.yaw, oto) - LookLibrary.At(_l.yaw, _oldPos)) * LookLibrary.CountDeg;
                    op = (LookLibrary.At(_l.pit, oto) - LookLibrary.At(_l.pit, _oldPos)) * LookLibrary.CountDeg;
                    _oldPos = oto;
                }
                float s = 1f - MathF.Max(0f, _blend - 0.5f * dt) / MathF.Max(0.001f, _k.blendSec);
                s = Math.Clamp(s, 0f, 1f);
                y = s * y + (1f - s) * oy;
                p = s * p + (1f - s) * op;
                _blend -= dt;
            }
            float g = 1f - MathF.Exp(-dt / 0.03f);
            _rateY += (y / MathF.Max(dt, 1e-4f) - _rateY) * g;
            _rateP += (p / MathF.Max(dt, 1e-4f) - _rateP) * g;
            yawStep = y;
            pitchStep = p;
        }

        private int NearestRow(int run)
        {
            // rows of a run follow each other every RowStep samples
            int first = _row - (_l.rowAt[_row] - _l.runStart[run]) / LookLibrary.RowStep;
            int k = first + (int)((_pos - _l.runStart[run]) / LookLibrary.RowStep + 0.5f);
            while (k > first && (k >= _l.rows || _l.rowRun[k] != run)) k--;
            return k;
        }

        /// <summary>The recording was made on another way: movements towards the difference get up to 15 % larger, those away from it smaller. Rests stay rests.</summary>
        private void Gains(in LookNow n)
        {
            int row = NearestRow(_l.rowRun[_row]), o = row * LookLibrary.Dim;
            float[] f = _l.f;
            _yawGain = 0f;
            if (_hasWay && !n.hold)
            {
                float cross = 0f, dot = 0f;
                for (int t = 1; t < LookLibrary.Ahead; t++)
                {
                    float ar = _sign * f[o + 2 * t], af = f[o + 2 * t + 1];
                    Way(_l.adv[row * LookLibrary.Ahead + t], out float br, out float bf);
                    cross += af * br - ar * bf;
                    dot += ar * br + af * bf;
                }
                float off = MathF.Abs(cross) + MathF.Abs(dot) > 0.3f ? MathF.Atan2(cross, dot) * 57.29578f : 0f;      // his way lies this much further to the right than in the recording
                _yawGain = Math.Clamp(off / _k.gainDeg, -1f, 1f) * _k.gain;
            }
            _pitchGain = Math.Clamp((f[o + LookLibrary.KPitch] - n.pitch) / 4f, -1f, 1f) * _k.gainPitch;
        }
    }
}
