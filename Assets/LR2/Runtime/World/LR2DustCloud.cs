using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World
{
    /// <summary>
    /// 12-23: one cloud of dust on the graphics card (LR2_DustSim.compute says what each step does): a box of air of 96 x 48 x 96 cells of 0.2 m
    /// (a wall) or 0.4 m (a large fall), the dust itself on cells of half that. Nothing here knows the match: <see cref="LR2DustSim"/> gives it
    /// sources, a clock and lamps. The offline pictures run this same file.
    /// </summary>
    internal sealed class LR2DustCloud
    {
        /// <summary>How the dust behaves; how much of it there is stands in <see cref="LR2DustPlan"/>.</summary>
        public static class Tune
        {
            /// <summary>How hard dust pulls the air down, m/s2 for 1/m: makes it roll out over the ground.</summary>
            public static float Weight = 0.55f;
            /// <summary>Grains sink (m/s).</summary>
            public static float Settle = 0.045f;
            /// <summary>Share that is gone each second: thin dust, and what comes on top where it is thick (grit falls out, grains stick together).</summary>
            public static float Thins = 0.015f, ThinsThick = 0.20f;
            /// <summary>Rolls that the grid would swallow.</summary>
            public static float Curl = 0.7f;
            public static int PressSteps = 9;
            /// <summary>Until this age the edges are kept sharp (it costs a third more).</summary>
            public static float SharpFor = 14f;
        }

        public const int Sources = 32, Lamps = 8;
        private const float ShiftTime = 1.9f;

        /// <summary>Textures that all clouds use in turn.</summary>
        public sealed class Tools
        {
            public readonly ComputeShader cs;
            public readonly Vector3Int n;
            internal RenderTexture speed, turn, one, tint, fineA, fineB, shift;
            internal readonly int place, open, wipe, curl, move, div, press, free, tintK, fwd, carry, low, sum, sun, lamps, shiftK;
            public ComputeBuffer level;
            public Vector3Int levelN;
            public Vector3 levelCorner;
            public float levelCell;
            public Texture noise;

            public Tools(ComputeShader shader, Vector3Int cells)
            {
                cs = shader;
                n = cells;
                place = cs.FindKernel("Place"); open = cs.FindKernel("Open"); wipe = cs.FindKernel("Wipe"); curl = cs.FindKernel("Curl"); move = cs.FindKernel("Move");
                div = cs.FindKernel("Div"); press = cs.FindKernel("Press"); free = cs.FindKernel("Free"); tintK = cs.FindKernel("Tint"); fwd = cs.FindKernel("Fwd");
                carry = cs.FindKernel("Carry"); low = cs.FindKernel("Low"); sum = cs.FindKernel("Sum"); sun = cs.FindKernel("Sun"); lamps = cs.FindKernel("Lamps");
                shiftK = cs.FindKernel("Shift");
                speed = Make("speed (working)", n, RenderTextureFormat.ARGBHalf);
                turn = Make("turn", n, RenderTextureFormat.ARGBHalf);
                one = Make("source", n, RenderTextureFormat.RHalf);
                tint = Make("colour (working)", Half(n), RenderTextureFormat.ARGB32);
                fineA = Make("dust there", Twice(n), RenderTextureFormat.RHalf);
                fineB = Make("dust next", Twice(n), RenderTextureFormat.RHalf);
                shift = Make("shift (working)", Half(n), RenderTextureFormat.ARGBHalf);
            }

            public void Release() { foreach (var t in new[] { speed, turn, one, tint, fineA, fineB, shift }) Drop(t); }
        }

        internal static Vector3Int Half(Vector3Int n) => new Vector3Int(n.x / 2, n.y / 2, n.z / 2);
        internal static Vector3Int Twice(Vector3Int n) => new Vector3Int(n.x * 2, n.y * 2, n.z * 2);

        internal static RenderTexture Make(string name, Vector3Int n, RenderTextureFormat format)
        {
            var t = new RenderTexture(n.x, n.y, 0, format, RenderTextureReadWrite.Linear)
            {
                name = "LR2 dust " + name, dimension = TextureDimension.Tex3D, volumeDepth = n.z, enableRandomWrite = true, useMipMap = false,
                wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave
            };
            t.Create();
            return t;
        }

        internal static void Drop(RenderTexture t)
        {
            if (t == null) return;
            t.Release();
            Object.Destroy(t);
        }

        private static int Id(string s) => Shader.PropertyToID(s);
        private static readonly int IdN = Id("_N"), IdFrom = Id("_From"), IdTo = Id("_To"), IdOldFrom = Id("_OldFrom"), IdOldTo = Id("_OldTo"), IdCorner = Id("_Corner"), IdStep = Id("_Step"),
            IdAir = Id("_Air"), IdFall = Id("_Fall"), IdPass = Id("_Pass"), IdBase = Id("_Base"), IdSources = Id("_Sources"), IdSrcA = Id("_SrcA"), IdSrcB = Id("_SrcB"), IdSrcV = Id("_SrcV"), IdSrcC = Id("_SrcC"), IdSrcD = Id("_SrcD"),
            IdLevel = Id("_Level"), IdLevelN = Id("_LevelN"), IdLevelFrom = Id("_LevelFrom"), IdSunWay = Id("_SunWay"), IdLampCount = Id("_LampCount"), IdLampPos = Id("_LampPos"), IdLampColor = Id("_LampColor"),
            IdSolidOut = Id("_SolidOut"), IdSolid = Id("_Solid"), IdOpenOut = Id("_OpenOut"), IdOpen = Id("_Open"), IdVecOut = Id("_VecOut"), IdSpeed = Id("_Speed"), IdTurn = Id("_Turn"), IdOneOut = Id("_OneOut"),
            IdDivIn = Id("_DivIn"), IdPressure = Id("_Pressure"), IdPressIn = Id("_PressIn"), IdTintIn = Id("_TintIn"), IdTintOut = Id("_TintOut"), IdRate = Id("_Rate"), IdFine = Id("_Fine"), IdFine1 = Id("_Fine1"),
            IdDense = Id("_Dense"), IdNoise = Id("_Noise"), IdSumOut = Id("_SumOut"), IdShiftIn = Id("_ShiftIn"), IdLightOut = Id("_LightOut");

        // what it keeps
        internal RenderTexture solid, open, speed, pressure, tint, fine, dense, sun, lamp, shiftA, shiftB;
        internal readonly ComputeBuffer sums;
        private readonly Tools _t;

        public bool Alive { get; private set; }
        /// <summary>Counts up with every new cloud in this place: an answer of the graphics card for the one before it is thrown away.</summary>
        public int Turn { get; private set; }
        /// <summary>World position of its corner; cell of the coarse grid (m).</summary>
        public Vector3 Corner { get; private set; }
        public float Cell { get; private set; }
        public int Scale { get; private set; }
        public Vector3 Size => new Vector3(_t.n.x * Cell, _t.n.y * Cell, _t.n.z * Cell);
        /// <summary>The time it has got to, and when it began.</summary>
        public float Clock { get; private set; }
        public float Born { get; private set; }
        public float Age => Clock - Born;
        /// <summary>Dust in all, 1/m times m3, and the thickest block of 4 x 4 x 4 cells, as last read back.</summary>
        public float All { get; private set; }
        public float Thickest { get; private set; }
        private float _typical;         // as thick as the dust is where most of it is (1/m)
        /// <summary>Lamps shone into it at the last step.</summary>
        public bool Lit { get; private set; }
        /// <summary>Share of the second set of threads (see Shift).</summary>
        public float SecondShare => 1f - Mathf.Abs(2f * _phase - 1f);
        public int Steps { get; private set; }
        /// <summary>Dust as thick as this (1/m) is the body of the cloud; what is thinner is its skin and is cut into lobes and threads in the picture.</summary>
        public float Skin { get; private set; }
        private Vector4 _base;

        private Vector3Int _from, _to, _oldFrom, _oldTo, _levelFrom;
        private bool _shine;
        /// <summary>The front of the city's tower (B426) is not like the others: a weight of its own, and a share that is gone each second on top.</summary>
        public float Heavy = 1f, Fades;
        private float _phase;
        private readonly List<LR2DustPlan.Puff> _puffs = new List<LR2DustPlan.Puff>(64);
        private readonly Vector4[] _a = new Vector4[Sources], _b = new Vector4[Sources], _v = new Vector4[Sources], _c = new Vector4[Sources], _d = new Vector4[Sources];
        private readonly int[] _i4 = new int[4];

        public LR2DustCloud(Tools tools)
        {
            _t = tools;
            var n = tools.n;
            solid = Make("solid", n, RenderTextureFormat.R8);
            open = Make("open", n, RenderTextureFormat.RG16);
            speed = Make("speed", n, RenderTextureFormat.ARGBHalf);
            pressure = Make("pressure", n, RenderTextureFormat.RFloat);
            tint = Make("colour", Half(n), RenderTextureFormat.ARGB32);
            fine = Make("dust", Twice(n), RenderTextureFormat.RHalf);
            dense = Make("dust, coarse", n, RenderTextureFormat.RHalf);
            sun = Make("sun", n, RenderTextureFormat.ARGB32);
            lamp = Make("lamps", Half(n), RenderTextureFormat.ARGBHalf);
            shiftA = Make("shift a", Half(n), RenderTextureFormat.ARGBHalf);
            shiftB = Make("shift b", Half(n), RenderTextureFormat.ARGBHalf);
            sums = new ComputeBuffer(n.x / 4 * (n.y / 4) * (n.z / 4), 4);
        }

        public void Release()
        {
            foreach (var t in new[] { solid, open, speed, pressure, tint, fine, dense, sun, lamp, shiftA, shiftB }) Drop(t);
            sums.Release();
            Alive = false;
        }

        // ------------------------------------------------------------------------------------------------ where it stands

        /// <summary>Is this place in the box and not close to its rim?</summary>
        public bool Covers(Vector3 p, float rim)
        {
            Vector3 q = p - Corner, s = Size;
            return q.x > rim && q.z > rim && q.x < s.x - rim && q.z < s.z - rim && q.y > -1.5f && q.y < s.y - Mathf.Min(rim, 1.5f);
        }

        /// <summary>Empty air round this place, on the grid of the level. <paramref name="floor"/>: the ground there.</summary>
        public void Begin(CommandBuffer cmd, Vector3 middle, float floor, int scale, float now, Vector4 toSun, Color dust)
        {
            Alive = true;
            Turn++;
            Scale = scale;
            Cell = _t.levelCell * scale;
            var n = _t.n;
            Vector3 low = new Vector3(middle.x - n.x * Cell * 0.5f, floor - Cell * 3f, middle.z - n.z * Cell * 0.5f) - _t.levelCorner;
            _levelFrom = new Vector3Int(Mathf.RoundToInt(low.x / _t.levelCell), Mathf.RoundToInt(low.y / _t.levelCell), Mathf.RoundToInt(low.z / _t.levelCell));
            Corner = _t.levelCorner + new Vector3(_levelFrom.x, _levelFrom.y, _levelFrom.z) * _t.levelCell;
            Clock = Born = now;
            Steps = 0;
            All = Thickest = _typical = 0f;
            Lit = false;
            _phase = 0f;
            Skin = 0.5f;
            _base = new Vector4(dust.r, dust.g, dust.b, 1f);
            _behind = false;
            _puffs.Clear();
            _from = _to = _oldFrom = _oldTo = Vector3Int.zero;
            Look(cmd, toSun);
            var cs = _t.cs;
            Clear(cmd, 0, speed, n);
            Clear(cmd, 0, shiftA, Half(n));
            Clear(cmd, 0, shiftB, Half(n));
            Clear(cmd, 0, lamp, Half(n));
            cmd.SetComputeVectorParam(cs, IdBase, _base);
            Clear(cmd, 2, tint, Half(n));
            Clear(cmd, 1, fine, Twice(n));
            Clear(cmd, 1, dense, n);
            Clear(cmd, 1, pressure, n);
        }

        private void Clear(CommandBuffer cmd, int pass, RenderTexture t, Vector3Int n)
        {
            cmd.SetComputeIntParam(_t.cs, IdPass, pass);
            // both outputs of the kernel must hold something
            cmd.SetComputeTextureParam(_t.cs, _t.wipe, IdVecOut, pass != 1 ? t : _t.speed);
            cmd.SetComputeTextureParam(_t.cs, _t.wipe, IdOneOut, pass == 1 ? t : _t.one);
            cmd.DispatchCompute(_t.cs, _t.wipe, Up(n.x, 8), Up(n.y, 8), Up(n.z, 8));
        }

        private static int Up(int a, int b) => (a + b - 1) / b;

        /// <summary>What is solid, and where sun and sky come in: at the start, and when a wall of the level has changed.</summary>
        public void Look(CommandBuffer cmd, Vector4 toSun)
        {
            var cs = _t.cs;
            Four(cmd, IdN, _t.n, 0);
            Four(cmd, IdLevelN, _t.levelN, Scale);
            Four(cmd, IdLevelFrom, _levelFrom, 0);
            cmd.SetComputeVectorParam(cs, IdSunWay, toSun);
            cmd.SetComputeBufferParam(cs, _t.place, IdLevel, _t.level);
            cmd.SetComputeTextureParam(cs, _t.place, IdSolidOut, solid);
            cmd.DispatchCompute(cs, _t.place, _t.n.x / 8, _t.n.y / 8, _t.n.z / 8);
            cmd.SetComputeBufferParam(cs, _t.open, IdLevel, _t.level);
            cmd.SetComputeTextureParam(cs, _t.open, IdOpenOut, open);
            cmd.DispatchCompute(cs, _t.open, _t.n.x / 8, _t.n.y / 8, _t.n.z / 8);
        }

        public void End()
        {
            Alive = false;
            _puffs.Clear();
        }

        private void Four(CommandBuffer cmd, int id, Vector3Int v, int w)
        {
            _i4[0] = v.x; _i4[1] = v.y; _i4[2] = v.z; _i4[3] = w;
            cmd.SetComputeIntParams(_t.cs, id, _i4);
        }

        // ------------------------------------------------------------------------------------------------ what goes into it

        /// <summary>Something happened in or near the box.</summary>
        /// <param name="airOnly">Another cloud has its dust; this one only feels the push.</param>
        public void Give(in LR2DustPlan.Event e, bool airOnly = false)
        {
            int before = _puffs.Count;
            LR2DustPlan.Add(e, _puffs);
            for (int i = _puffs.Count - 1; i >= before; i--)
            {
                var p = _puffs[i];
                if (airOnly)
                {
                    if (p.seconds > 0.3f) { _puffs.RemoveAt(i); continue; }
                    p.dust = Mathf.Min(p.dust, 0f);
                }
                // thinner than a cell it would fall between them
                p.radius = Mathf.Max(p.radius, Cell * 0.85f);
                _puffs[i] = p;
                if (p.dust > 0f || p.swell > 0f)
                {
                    float r = p.radius * 1.6f + p.speed.magnitude * 0.12f + p.outward * 0.12f + Cell * 2f;
                    Reach(p.a, r);
                    Reach(p.b, r);
                }
            }
        }

        /// <summary>One source that somebody else has worked out.</summary>
        public void Give(in LR2DustPlan.Puff p)
        {
            _puffs.Add(p);
            float r = p.radius * 1.6f + p.speed.magnitude * 0.12f + p.outward * 0.12f + Cell * 2f;
            Reach(p.a, r);
            Reach(p.b, r);
        }

        /// <summary>The worked part holds this box.</summary>
        public void Room(Bounds b) { Reach(b.min, 0f); Reach(b.max, 0f); }

        private void Reach(Vector3 p, float r)
        {
            Vector3 lo = (p - Corner - Vector3.one * r) / Cell, hi = (p - Corner + Vector3.one * r) / Cell;
            Take(Mathf.FloorToInt(lo.x), Mathf.FloorToInt(lo.y), Mathf.FloorToInt(lo.z), Mathf.CeilToInt(hi.x), Mathf.CeilToInt(hi.y), Mathf.CeilToInt(hi.z));
        }

        // the worked part only grows, in blocks of 8 cells
        private void Take(int x0, int y0, int z0, int x1, int y1, int z1)
        {
            var n = _t.n;
            x0 = Mathf.Clamp(x0, 0, n.x - 8) / 8 * 8; y0 = Mathf.Clamp(y0, 0, n.y - 8) / 8 * 8; z0 = Mathf.Clamp(z0, 0, n.z - 8) / 8 * 8;
            x1 = Up(Mathf.Clamp(x1, 8, n.x), 8) * 8; y1 = Up(Mathf.Clamp(y1, 8, n.y), 8) * 8; z1 = Up(Mathf.Clamp(z1, 8, n.z), 8) * 8;
            if (_to.x == 0) { _from = new Vector3Int(x0, y0, z0); _to = new Vector3Int(x1, y1, z1); return; }
            _from = new Vector3Int(Mathf.Min(_from.x, x0), Mathf.Min(_from.y, y0), Mathf.Min(_from.z, z0));
            _to = new Vector3Int(Mathf.Max(_to.x, x1), Mathf.Max(_to.y, y1), Mathf.Max(_to.z, z1));
        }

        /// <summary>The answer of the graphics card: the mean dust of blocks of 4 x 4 x 4 cells in thousandths. The box grows where dust comes near its rim.</summary>
        public void Answer(uint[] mean)
        {
            int nx = _t.n.x / 4, ny = _t.n.y / 4, nz = _t.n.z / 4, i = 0;
            int x0 = 999, y0 = 999, z0 = 999, x1 = -1, y1 = -1, z1 = -1;
            uint most = 0;
            double all = 0, weighed = 0;
            for (int z = 0; z < nz; z++)
                for (int y = 0; y < ny; y++)
                    for (int x = 0; x < nx; x++, i++)
                    {
                        uint v = mean[i];
                        if (v == 0) continue;
                        all += v;
                        weighed += (double)v * v;
                        if (v > most) most = v;
                        if (v < 3) continue;
                        if (x < x0) x0 = x; if (x > x1) x1 = x;
                        if (y < y0) y0 = y; if (y > y1) y1 = y;
                        if (z < z0) z0 = z; if (z > z1) z1 = z;
                    }
            float block = Cell * 4f;
            All = (float)(all * 0.001) * block * block * block;
            Thickest = most * 0.001f;
            _typical = all > 0 ? (float)(weighed / all) * 0.001f : 0f;
            if (x1 >= 0) Take(x0 * 4 - 6, y0 * 4 - 6, z0 * 4 - 6, x1 * 4 + 10, y1 * 4 + 10, z1 * 4 + 10);
        }

        /// <summary>The time between is left out.</summary>
        public void Skip(float to) => Clock = Mathf.Max(Clock, to);

        /// <summary>Nothing left to see, and nothing on its way.</summary>
        public bool Over => Age > 6f && Steps > 20 && Thickest < 0.006f && _puffs.Count == 0 || Age > 110f;

        /// <summary>Corners of the part that is worked on, in the world.</summary>
        public Vector3 Low => Corner + new Vector3(_oldFrom.x, _oldFrom.y, _oldFrom.z) * Cell;
        public Vector3 High => Corner + new Vector3(_oldTo.x, _oldTo.y, _oldTo.z) * Cell;
        public int Worked => (_oldTo.x - _oldFrom.x) * (_oldTo.y - _oldFrom.y) * (_oldTo.z - _oldFrom.z);
        public Vector3Int Cells => _t.n;

        // ------------------------------------------------------------------------------------------------ a step

        private int Gather(float from, float dt)
        {
            int n = 0;
            for (int pass = 0; pass < 2; pass++)
                for (int i = _puffs.Count - 1; i >= 0; i--)
                {
                    var p = _puffs[i];
                    if (pass == 0 && from >= p.from + p.seconds) { _puffs.RemoveAt(i); continue; }
                    // dust first, then those that only push
                    if (pass == 0 != p.dust > 0f || n >= Sources) continue;
                    float on = Mathf.Min(from + dt, p.from + p.seconds) - Mathf.Max(from, p.from);
                    if (on <= 0f) continue;
                    float part = on / dt, share = 1f - Mathf.Pow(1f - Mathf.Clamp(p.share, 0f, 0.98f), on * 60f);
                    _a[n] = new Vector4(p.a.x, p.a.y, p.a.z, p.radius);
                    _b[n] = new Vector4(p.b.x, p.b.y, p.b.z, p.dust > 0f ? p.dust / p.seconds * part : p.dust * part);
                    _v[n] = new Vector4(p.speed.x, p.speed.y, p.speed.z, share);
                    _c[n] = new Vector4(p.colour.r, p.colour.g, p.colour.b, p.swell * part);
                    _d[n] = new Vector4(p.heat * part, p.lumpy, p.outward, (p.seed % 97) * 0.173f);
                    n++;
                }
            return n;
        }

        /// <summary>
        /// The cloud goes on by <paramref name="dt"/> seconds. <paramref name="wind"/> in m/s, <paramref name="light"/>: also work out the light anew (every
        /// step while it is young, later in turn), <paramref name="ask"/>: also add it up for <see cref="Answer"/>.
        /// </summary>
        public void Step(CommandBuffer cmd, float dt, Vector3 wind, Vector4 toSun, int lamps, Vector4[] lampPos, Vector4[] lampColor, bool light, bool ask)
        {
            var cs = _t.cs;
            int sources = Gather(Clock, dt);
            if (_to.x == 0) { Clock += dt; Steps++; return; }      // nothing has come yet
            if (_oldTo.x == 0) { _oldFrom = _from; _oldTo = _to; }
            Vector3Int size = _to - _from;
            int gx = size.x / 8, gy = size.y / 8, gz = size.z / 8, hx = Up(size.x, 16), hy = Up(size.y, 16), hz = Up(size.z, 16);
            Four(cmd, IdN, _t.n, 0);
            Four(cmd, IdFrom, _from, 0);
            Four(cmd, IdTo, _to, 0);
            Four(cmd, IdOldFrom, _oldFrom, 0);
            Four(cmd, IdOldTo, _oldTo, 0);
            cmd.SetComputeVectorParam(cs, IdCorner, new Vector4(Corner.x, Corner.y, Corner.z, Cell));
            float age = Age, sharp = Mathf.Clamp01((Tune.SharpFor - age) / 3f);
            cmd.SetComputeVectorParam(cs, IdStep, new Vector4(dt, Clock % 512f, sharp, age));
            cmd.SetComputeVectorParam(cs, IdAir, new Vector4(wind.x, wind.y, wind.z, Tune.Curl));
            cmd.SetComputeVectorParam(cs, IdFall, new Vector4(Tune.Weight * Heavy, Tune.Settle, Tune.Thins + Fades, Tune.ThinsThick));
            cmd.SetComputeVectorParam(cs, IdSunWay, toSun);
            cmd.SetComputeVectorParam(cs, IdBase, _base);
            // what counts as its skin follows the thickness of the cloud slowly
            Skin = Mathf.Lerp(Skin, Mathf.Clamp(_typical * 0.45f, 0.008f, 0.6f), 1f - Mathf.Exp(-dt * 1.5f));
            cmd.SetComputeIntParam(cs, IdSources, sources);
            if (sources > 0)
            {
                cmd.SetComputeVectorArrayParam(cs, IdSrcA, _a);
                cmd.SetComputeVectorArrayParam(cs, IdSrcB, _b);
                cmd.SetComputeVectorArrayParam(cs, IdSrcV, _v);
                cmd.SetComputeVectorArrayParam(cs, IdSrcC, _c);
                cmd.SetComputeVectorArrayParam(cs, IdSrcD, _d);
            }

            // the air
            Tex(cmd, _t.curl, IdSolid, solid); Tex(cmd, _t.curl, IdSpeed, speed); Tex(cmd, _t.curl, IdVecOut, _t.turn);
            cmd.DispatchCompute(cs, _t.curl, gx, gy, gz);
            Tex(cmd, _t.move, IdSolid, solid); Tex(cmd, _t.move, IdSpeed, speed); Tex(cmd, _t.move, IdTurn, _t.turn); Tex(cmd, _t.move, IdDense, dense); Tex(cmd, _t.move, IdOpen, open);
            cmd.SetComputeTextureParam(cs, _t.move, IdNoise, _t.noise); Tex(cmd, _t.move, IdVecOut, _t.speed);
            cmd.DispatchCompute(cs, _t.move, gx, gy, gz);
            Tex(cmd, _t.div, IdSolid, solid); Tex(cmd, _t.div, IdSpeed, _t.speed); Tex(cmd, _t.div, IdOneOut, _t.one); Tex(cmd, _t.div, IdPressure, pressure);
            cmd.DispatchCompute(cs, _t.div, gx, gy, gz);
            Tex(cmd, _t.press, IdSolid, solid); Tex(cmd, _t.press, IdDivIn, _t.one); Tex(cmd, _t.press, IdPressure, pressure);
            int rounds = sources > 0 || age < 4f ? Tune.PressSteps : Mathf.Max(3, Tune.PressSteps / 2);
            for (int i = 0; i < rounds * 2; i++)
            {
                cmd.SetComputeIntParam(cs, IdPass, i & 1);
                cmd.DispatchCompute(cs, _t.press, gx, gy, gz);
            }
            Tex(cmd, _t.free, IdSolid, solid); Tex(cmd, _t.free, IdSpeed, _t.speed); Tex(cmd, _t.free, IdPressIn, pressure); Tex(cmd, _t.free, IdVecOut, speed);
            cmd.DispatchCompute(cs, _t.free, gx, gy, gz);

            // the dust
            Tex(cmd, _t.tintK, IdSolid, solid); Tex(cmd, _t.tintK, IdSpeed, speed); Tex(cmd, _t.tintK, IdDense, dense); Tex(cmd, _t.tintK, IdTintIn, tint); Tex(cmd, _t.tintK, IdTintOut, _t.tint);
            Tex(cmd, _t.tintK, IdOneOut, _t.one); cmd.SetComputeTextureParam(cs, _t.tintK, IdNoise, _t.noise);
            cmd.SetComputeIntParam(cs, IdPass, 1);
            cmd.DispatchCompute(cs, _t.tintK, hx, hy, hz);
            (tint, _t.tint) = (_t.tint, tint);
            if (sources > 0)
            {
                cmd.SetComputeIntParam(cs, IdPass, 0);
                Tex(cmd, _t.tintK, IdTintIn, tint); Tex(cmd, _t.tintK, IdTintOut, _t.tint);
                cmd.DispatchCompute(cs, _t.tintK, gx, gy, gz);
            }
            if (sharp > 0f)
            {
                Tex(cmd, _t.fwd, IdSolid, solid); Tex(cmd, _t.fwd, IdSpeed, speed); Tex(cmd, _t.fwd, IdFine, fine); Tex(cmd, _t.fwd, IdOneOut, _t.fineA);
                cmd.DispatchCompute(cs, _t.fwd, gx * 2, gy * 2, gz * 2);
            }
            Tex(cmd, _t.carry, IdSolid, solid); Tex(cmd, _t.carry, IdSpeed, speed); Tex(cmd, _t.carry, IdFine, fine); Tex(cmd, _t.carry, IdFine1, _t.fineA); Tex(cmd, _t.carry, IdRate, _t.one);
            cmd.SetComputeTextureParam(cs, _t.carry, IdNoise, _t.noise); Tex(cmd, _t.carry, IdOneOut, _t.fineB);
            cmd.DispatchCompute(cs, _t.carry, gx * 2, gy * 2, gz * 2);
            (fine, _t.fineB) = (_t.fineB, fine);
            Tex(cmd, _t.low, IdFine, fine); Tex(cmd, _t.low, IdOneOut, dense);
            cmd.DispatchCompute(cs, _t.low, gx, gy, gz);

            // the threads finer than the grid: two sets, each starts anew while only the other one is seen
            float was = _phase;
            _phase = Mathf.Repeat(_phase + dt / Mathf.Lerp(0.3f, ShiftTime, (age - 0.5f) / 4f), 1f);      // fast air would pull them into hairs
            Carried(cmd, ref shiftA, _phase < was, hx, hy, hz);
            Carried(cmd, ref shiftB, was < 0.5f && _phase >= 0.5f, hx, hy, hz);

            if (light || Steps < 2) Shine(cmd, lamps, lampPos, lampColor);
            if (ask)
            {
                Tex(cmd, _t.sum, IdDense, dense);
                cmd.SetComputeBufferParam(cs, _t.sum, IdSumOut, sums);
                cmd.DispatchCompute(cs, _t.sum, Up(_t.n.x / 4, 4), Up(_t.n.y / 4, 4), Up(_t.n.z / 4, 4));
            }
            _oldFrom = _from;
            _oldTo = _to;
            Clock += dt;
            Steps++;
        }

        private void Carried(CommandBuffer cmd, ref RenderTexture set, bool anew, int hx, int hy, int hz)
        {
            cmd.SetComputeIntParam(_t.cs, IdPass, anew ? 1 : 0);
            Tex(cmd, _t.shiftK, IdSpeed, speed); Tex(cmd, _t.shiftK, IdShiftIn, set); Tex(cmd, _t.shiftK, IdVecOut, _t.shift);
            cmd.DispatchCompute(_t.cs, _t.shiftK, hx, hy, hz);
            (set, _t.shift) = (_t.shift, set);
        }

        /// <summary>The light alone, for the part that is worked on (a flash comes between two steps).</summary>
        private void Shine(CommandBuffer cmd, int lamps, Vector4[] lampPos, Vector4[] lampColor)
        {
            var cs = _t.cs;
            Vector3Int size = _to - _from;
            Tex(cmd, _t.sun, IdSolid, solid); Tex(cmd, _t.sun, IdOpen, open); Tex(cmd, _t.sun, IdDense, dense); Tex(cmd, _t.sun, IdLightOut, sun);
            cmd.DispatchCompute(cs, _t.sun, size.x / 8, size.y / 8, size.z / 8);
            ShineLamps(cmd, size, lamps, lampPos, lampColor);
        }

        private void ShineLamps(CommandBuffer cmd, Vector3Int size, int lamps, Vector4[] lampPos, Vector4[] lampColor)
        {
            Lit = lamps > 0;
            if (lamps <= 0) return;
            var cs = _t.cs;
            cmd.SetComputeIntParam(cs, IdLampCount, Mathf.Min(lamps, Lamps));
            cmd.SetComputeVectorArrayParam(cs, IdLampPos, lampPos);
            cmd.SetComputeVectorArrayParam(cs, IdLampColor, lampColor);
            Tex(cmd, _t.lamps, IdSolid, solid); Tex(cmd, _t.lamps, IdDense, dense); Tex(cmd, _t.lamps, IdVecOut, lamp);
            cmd.DispatchCompute(cs, _t.lamps, Up(size.x, 16), Up(size.y, 16), Up(size.z, 16));
        }

        /// <summary>Only the lamps, in a frame without a step: a muzzle flash is over in a twentieth of a second.</summary>
        public void Flash(CommandBuffer cmd, int lamps, Vector4[] lampPos, Vector4[] lampColor)
        {
            if (_oldTo.x == 0) return;
            Bounds4(cmd);
            ShineLamps(cmd, _oldTo - _oldFrom, lamps, lampPos, lampColor);
        }

        // the part of the last step: _from and _to may have grown since then, and the next step needs that
        private void Bounds4(CommandBuffer cmd)
        {
            Four(cmd, IdN, _t.n, 0);
            Four(cmd, IdFrom, _oldFrom, 0);
            Four(cmd, IdTo, _oldTo, 0);
            cmd.SetComputeVectorParam(_t.cs, IdCorner, new Vector4(Corner.x, Corner.y, Corner.z, Cell));
        }

        private void Tex(CommandBuffer cmd, int kernel, int id, RenderTexture t) => cmd.SetComputeTextureParam(_t.cs, kernel, id, t);

        // ------------------------------------------------------------------------------------------------ a cloud that is not new

        private bool _behind;
        private float _rough;

        /// <summary>
        /// After a jump in a replay: what happened since <paramref name="first"/> is run through again in some dozens of long steps, a few of them
        /// in each frame (<see cref="CatchUp"/>), so the dust stands where it stood. Nobody sees the cloud until it has arrived.
        /// </summary>
        public void Past(float first)
        {
            Clock = Born = _rough = first;
            _behind = true;
        }

        /// <summary>It is not yet at the moment that is shown.</summary>
        public bool Behind => Alive && _behind;

        /// <summary>At most this many steps toward <paramref name="now"/>. No answer of the graphics card can be waited for, so the box is told how far the dust has come.</summary>
        public void CatchUp(CommandBuffer cmd, float now, int most, Vector3 wind, Vector4 toSun, int lamps, Vector4[] lampPos, Vector4[] lampColor)
        {
            for (int k = 0; k < most && _behind; k++)
            {
                foreach (var p in _puffs) if (p.seconds < 1.5f && p.from < Clock + 0.3f && p.from + p.seconds > Clock) _rough = Clock + 0.8f;
                float dt = Clock < _rough ? 1f / 24f : Age < 4f ? 0.12f : 0.3f;
                if (now - Clock <= dt) { dt = Mathf.Max(now - Clock, 0.001f); _behind = false; }
                Thickest = 1.6f * Mathf.Exp(-0.11f * Age);
                _typical = Thickest * 0.4f;
                Step(cmd, dt, wind, toSun, lamps, lampPos, lampColor, !_behind, !_behind);
            }
        }

        /// <summary>For <see cref="CatchUp"/>: how far the dust of an event has come by now.</summary>
        public void Room(in LR2DustPlan.Event e, float now)
        {
            float wide = LR2DustPlan.Wide(e, now - e.at);
            if (wide <= 0f) return;
            Vector3 at = (e.a + e.b) * 0.5f;
            at.y = Mathf.Min(e.a.y, e.b.y);
            for (int i = 0; i < 4; i++) Reach(at + new Vector3((i & 1) * 2 - 1, 0f, (i >> 1) * 2 - 1) * (wide * 0.7f) + Vector3.up * (wide * 0.35f), wide * 0.3f);
        }
    }
}
