using System;
using LR2.Core;
using UnityEngine;

namespace LR2.Weapons
{
    /// <summary>
    /// B265 (user 12-16: "the recoil can be improved by having a more perlin shake instead of exacly same anim all the time ...
    /// so every bullet fire feels novel"). Smooth noise for hands and guns: random values, one for each whole step of time,
    /// joined by a curve. It has no zero at every step (as Perlin noise has, which makes a beat) and does not repeat.
    /// </summary>
    public static class LR2Noise
    {
        /// <summary>B354: the dice of hands, recoil and body: another throw every time, or with <c>-lr2FixedFeel</c> always the same one, so
        /// that two runs of a check can be compared round by round.</summary>
        public static int Dice(int own, int salt) => LR2RunFlags.HasFlag("-lr2FixedFeel") ? 1234 + salt : Environment.TickCount ^ (own * salt);

        private static float At(int seed, int step)
        {
            unchecked
            {
                uint x = (uint)seed * 0x9E3779B9u + (uint)step * 0x85EBCA6Bu;
                x ^= x >> 16; x *= 0x7FEB352Du; x ^= x >> 15; x *= 0x846CA68Bu; x ^= x >> 16;
                return x * (2f / 4294967296f) - 1f;
            }
        }

        /// <summary>About -1..1, 0.5 in the mean square. One step of <paramref name="t"/> is about half a swing.</summary>
        public static float Value(int seed, float t)
        {
            int i = Mathf.FloorToInt(t);
            float f = t - i;
            float a = At(seed, i - 1), b = At(seed, i), c = At(seed, i + 1), d = At(seed, i + 2);
            return b + 0.5f * f * (c - a + f * (2f * a - 5f * b + 4f * c - d + f * (3f * (b - c) + d - a)));
        }

        /// <summary>Slow drift with smaller and faster movement on it, as a hand has.</summary>
        public static float Drift(int seed, float t) =>
            (Value(seed, t) + 0.5f * Value(seed + 101, t * 2.17f) + 0.25f * Value(seed + 202, t * 4.71f)) * 0.72f;
    }

    /// <summary>What is special about one round, next to an ordinary one.</summary>
    public struct ShotFeel
    {
        /// <summary>1 = an ordinary round.</summary>
        public float strength;
        /// <summary>Degrees the kick leans to the right.</summary>
        public float lean;
        /// <summary>1 = the gun comes back in its own time, more = loose hands, less = a firm grip.</summary>
        public float settle;

        public static ShotFeel Plain => new ShotFeel { strength = 1f, lean = 0f, settle = 1f };
    }

    /// <summary>
    /// B265: how the shooter holds the gun from round to round. Grip, hands and lean drift slowly, so a round resembles the one
    /// before it and no two are the same; now and then one sits badly in the shoulder. The climb and the side curve of a spray
    /// change a little with it, around the same middle (the spray of B47 stays one that can be learned).
    /// </summary>
    public sealed class LR2ShotVariety
    {
        private readonly System.Random _rng;
        private readonly int _seed;
        private float _rounds;
        private int _spray;
        private float _stretch = 1f, _width = 1f;

        /// <summary>Live play and replays. Scripted runs keep the motion their older runs were measured with; <c>-lr2Organic</c> turns
        /// it on there, <c>-lr2NoOrganic</c> turns it off everywhere (to compare).</summary>
        public static bool Enabled
        {
            get
            {
                if (s_enabled < 0) s_enabled = LR2RunFlags.HasFlag("-lr2NoOrganic") ? 0 : !LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2Organic") ? 1 : 0;
                return s_enabled == 1;
            }
        }
        private static int s_enabled = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => s_enabled = -1;

        public LR2ShotVariety(int seed)
        {
            _rng = new System.Random(seed);
            _seed = _rng.Next();
            _spray = _rng.Next();
        }

        private float Range(float a, float b) => Mathf.Lerp(a, b, (float)_rng.NextDouble());
        /// <summary>Normal distribution, 1 wide.</summary>
        private float Gauss() => Mathf.Sqrt(-2f * Mathf.Log(Mathf.Max(1e-6f, (float)_rng.NextDouble()))) * Mathf.Cos(2f * Mathf.PI * (float)_rng.NextDouble());

        /// <param name="first">The first round of a spray: the hands have moved since the last one.</param>
        public ShotFeel Next(bool first)
        {
            if (first)
            {
                _spray = _rng.Next();
                _stretch = Range(0.88f, 1.16f);
                _width = Range(0.80f, 1.20f);
                _rounds += Range(2f, 9f);
            }
            _rounds += 1f;
            float strength = Mathf.Exp(0.17f * LR2Noise.Value(_seed, _rounds * 0.43f) + 0.08f * Gauss());
            if (_rng.NextDouble() < 0.12) strength *= Range(1.10f, 1.28f);
            return new ShotFeel
            {
                strength = Mathf.Clamp(strength, 0.72f, 1.42f),
                lean = Mathf.Clamp(14f * LR2Noise.Value(_seed + 2, _rounds * 0.57f) + 6f * Gauss(), -30f, 30f),
                settle = Mathf.Clamp(Mathf.Exp(0.20f * LR2Noise.Value(_seed + 1, _rounds * 0.31f) + 0.07f * Gauss()), 0.72f, 1.40f),
            };
        }

        /// <summary>The climb of round <paramref name="i"/> of this spray, 1 in the middle.</summary>
        public float Climb(int i) => Mathf.Clamp(Mathf.Exp(0.13f * LR2Noise.Value(_spray, i * 0.47f) + 0.04f * Gauss()), 0.78f, 1.28f);

        /// <summary>The side curve of round <paramref name="i"/>: the gun's own curve, a little longer or shorter, wider or narrower, and wandering.</summary>
        public float Weave(float[] curve, int i)
        {
            float at = i * _stretch;
            int k = (int)at;
            float own = Mathf.Lerp(curve[k % curve.Length], curve[(k + 1) % curve.Length], at - k);
            return own * _width + 0.26f * LR2Noise.Value(_spray + 7, i * 0.41f) * Mathf.Clamp01(0.35f + i * 0.2f);
        }
    }

    /// <summary>
    /// B265: the hands between the shots. Breathing, a slow drift, a fine tremor, the pulse after a sprint, the weight of the gun
    /// in a turn, and a push for every step and every part that clicks during a reload, each time a little different. The result
    /// goes into the last layer of the weapon bone together with the recoil, so the arms follow.
    ///
    /// While aiming (user 12-16: "maybe the ads is waay too stable and in center.. have it a bit of natural movement. but dont
    /// ruin the gamelay, just slight amount for aesthetics") there are two movements. <see cref="Body"/> is the gun moving in
    /// front of the eye: the housing drifts, breathes and comes late in a turn, and the mark stays on the target, as the mark of
    /// a real reflex sight does. <see cref="Angles"/> takes the mark along; while aiming it is a pixel or two.
    /// </summary>
    public sealed class LR2HandNoise
    {
        private const float StepHz = 4.6f, StepDamping = 0.42f, ClickHz = 8.5f, ClickDamping = 0.36f;
        /// <summary>Degrees the housing may leave the mark by: an opening is about 7 degrees wide, the ring of the mark 1.2.</summary>
        public const float MaxBody = 0.85f;

        private readonly System.Random _rng;
        private readonly int _seed;
        private float _t, _breath, _pulse, _effort;
        private LR2Spring _stepPitch, _stepYaw, _stepRoll, _stepX, _stepY;
        private LR2Spring _clickPitch, _clickYaw, _clickRoll, _clickY, _clickBack;
        private LR2Spring _lagYaw, _lagPitch, _lagRoll;
        private float _foot = 1f;

        /// <summary>Degrees: x muzzle up, y to the right, z roll.</summary>
        public Vector3 Turn { get; private set; }
        /// <summary>Degrees on the screen the gun moves with its mark: x to the right, y up.</summary>
        public Vector2 Angles { get; private set; }
        /// <summary>Degrees on the screen the gun moves around its mark while aiming: x to the right, y up.</summary>
        public Vector2 Body { get; private set; }
        /// <summary>Metres toward the shooter.</summary>
        public float Back { get; private set; }

        private float _stress, _winded, _chestPhase, _hipOnly;

        /// <summary>B422: what LR2Stress says of the owner (all 0 while it is off), and how far the sight is up: nothing of it is
        /// left from a tenth on, before the round begins to follow the sight.</summary>
        public void Feel(float stress, float winded, float breathPhase, float sight)
        {
            _stress = stress; _winded = winded; _chestPhase = breathPhase;
            _hipOnly = Mathf.Clamp01(1f - sight / 0.1f);
        }

        public LR2HandNoise(int seed)
        {
            _rng = new System.Random(seed);
            _seed = _rng.Next();
            _t = (float)_rng.NextDouble() * 500f;
        }

        private float Range(float a, float b) => Mathf.Lerp(a, b, (float)_rng.NextDouble());
        private float N(int channel, float rate) => LR2Noise.Value(_seed + channel, _t * rate);

        /// <summary>A foot comes down at <paramref name="speed"/> metres a second.</summary>
        public void Footstep(float speed)
        {
            float k = Mathf.Clamp(speed / 4f, 0.15f, 1.7f) * Range(0.45f, 1.35f);
            _foot = -_foot;
            _stepPitch.Push(-0.42f * k, StepHz * Range(0.85f, 1.2f), StepDamping);
            _stepRoll.Push(0.40f * k * _foot * Range(0.4f, 1.3f), StepHz * Range(0.8f, 1.1f), StepDamping);
            _stepYaw.Push(0.26f * k * (_foot * 0.5f + Range(-0.8f, 0.8f)), StepHz * Range(0.8f, 1.2f), StepDamping);
            _stepX.Push(0.10f * k * (_foot + Range(-0.7f, 0.7f)), StepHz * Range(0.8f, 1.1f), StepDamping);
            _stepY.Push(-0.17f * k, StepHz * Range(0.85f, 1.15f), StepDamping);
        }

        /// <summary>A part clicks during a reload: 0 = the magazine comes out, 1 = it goes in, 2 = the bolt runs forward.</summary>
        public void Click(int part)
        {
            float k = Range(0.65f, 1.35f), side = Range(-1f, 1f);
            float up = part == 0 ? -0.5f : part == 1 ? 1.0f : 0.45f, back = part == 2 ? 0.0032f : 0.0008f;
            _clickPitch.Push(up * k, ClickHz * Range(0.85f, 1.15f), ClickDamping);
            _clickYaw.Push(0.55f * side * k, ClickHz * Range(0.8f, 1.1f), ClickDamping);
            _clickRoll.Push((part == 2 ? 1.1f : 0.8f) * Range(-1f, 1f) * k, ClickHz * Range(0.75f, 1.05f), ClickDamping);
            _clickY.Push((part == 0 ? -0.2f : 0.3f) * k, ClickHz * Range(0.85f, 1.1f), ClickDamping);
            _clickBack.Push(back * k, ClickHz, ClickDamping);
        }

        /// <param name="ads">0 = at the hip, 1 = in the sight.</param>
        /// <param name="yawRate">Degrees a second the view turns to the right.</param>
        /// <param name="pitchRate">Degrees a second the view turns down.</param>
        public void Step(float dt, float ads, float speed, bool sprinting, float yawRate, float pitchRate, float health)
        {
            if (dt <= 0f) return;
            dt = Mathf.Min(dt, 0.1f);
            _t += dt;
            _effort = Mathf.MoveTowards(_effort, sprinting ? 1f : 0f, dt / (sprinting ? 4f : 6f));
            float strain = Mathf.Max(_effort, 0.7f * (1f - Mathf.Clamp01(health)));
            float hip = 1f - ads, move = 1f + 0.35f * Mathf.Clamp01(speed / 5f);

            // breath: in, out, and a rest, never twice the same length or depth
            _breath += dt * (0.23f + 0.22f * strain) * (1f + 0.30f * N(1, 0.21f));
            float phase = _breath - Mathf.Floor(_breath);
            float chest = phase < 0.40f ? Mathf.SmoothStep(0f, 1f, phase / 0.40f) : phase < 0.85f ? 1f - Mathf.SmoothStep(0f, 1f, (phase - 0.40f) / 0.45f) : 0f;
            chest = (chest - 0.42f) * (1f + 0.28f * LR2Noise.Value(_seed + 2, Mathf.Floor(_breath + 0.075f) * 0.7f)) * (1f + 1.1f * strain);

            // pulse: shows after a sprint only
            _pulse += dt * (1.15f + 0.95f * strain) * (1f + 0.08f * N(3, 0.8f));
            float beat = _pulse - Mathf.Floor(_pulse);
            beat = strain * strain * Mathf.Exp(-beat * 7f) * Mathf.Sin(Mathf.Min(1f, beat * 5f) * Mathf.PI);

            float driftX = LR2Noise.Drift(_seed + 10, _t * 0.62f), driftY = LR2Noise.Drift(_seed + 11, _t * 0.55f);
            float driftYaw = LR2Noise.Drift(_seed + 12, _t * 0.50f), driftPitch = LR2Noise.Drift(_seed + 13, _t * 0.58f);
            float driftRoll = LR2Noise.Drift(_seed + 14, _t * 0.43f);
            float tremor = (0.55f + 0.45f * N(20, 0.6f)) * (1f + 0.8f * strain);
            float shakeX = tremor * N(21, 17f), shakeY = tremor * N(22, 19f), shakeRoll = tremor * N(23, 15f);

            // the gun is late in a turn and swings past the end of it; how far differs each time
            float gain = 1f + 0.35f * N(30, 0.9f), hz = 1.9f * (1f + 0.18f * N(31, 0.7f)), damping = 0.42f + 0.07f * N(32, 0.5f);
            float turn = Mathf.Clamp(yawRate * 0.01f, -2.5f, 2.5f), tilt = Mathf.Clamp(pitchRate * 0.01f, -2f, 2f);
            _lagYaw.Step(-0.42f * turn * gain, hz, damping, dt);
            _lagPitch.Step(0.34f * tilt * gain + 0.10f * Mathf.Abs(turn) * N(33, 1.1f), hz * 1.13f, damping, dt);
            _lagRoll.Step(0.46f * turn * (1f + 0.35f * N(34, 0.8f)), hz * 0.84f, damping, dt);

            _stepPitch.Step(0f, StepHz, StepDamping, dt); _stepYaw.Step(0f, StepHz, StepDamping, dt); _stepRoll.Step(0f, StepHz, StepDamping, dt);
            _stepX.Step(0f, StepHz, StepDamping, dt); _stepY.Step(0f, StepHz, StepDamping, dt);
            _clickPitch.Step(0f, ClickHz, ClickDamping, dt); _clickYaw.Step(0f, ClickHz, ClickDamping, dt); _clickRoll.Step(0f, ClickHz, ClickDamping, dt);
            _clickY.Step(0f, ClickHz, ClickDamping, dt); _clickBack.Step(0f, ClickHz, ClickDamping, dt);

            float steps = hip + 0.10f * ads, lag = hip + 0.12f * ads;
            Angles = new Vector2(
                Mathf.Lerp(0.24f, 0.050f, ads) * move * driftX + Mathf.Lerp(0.020f, 0.010f, ads) * shakeX + _stepX.x * steps,
                Mathf.Lerp(0.19f, 0.042f, ads) * move * driftY + Mathf.Lerp(0.26f, 0.035f, ads) * chest + Mathf.Lerp(0.020f, 0.010f, ads) * shakeY
                + Mathf.Lerp(0.06f, 0.02f, ads) * beat + _stepY.x * steps + _clickY.x);
            // around the mark: other noise than the mark's own, or the two would move as one
            Vector2 body = new Vector2(
                0.36f * move * LR2Noise.Drift(_seed + 15, _t * 0.47f) + 0.85f * _stepX.x + 0.50f * _lagYaw.x,
                0.27f * move * LR2Noise.Drift(_seed + 16, _t * 0.52f) + 0.21f * chest + 0.60f * _stepY.x + 0.05f * beat - 0.42f * _lagPitch.x);
            Body = Vector2.ClampMagnitude(body * ads, MaxBody);
            Turn = new Vector3(
                Mathf.Lerp(0.40f, 0.26f, ads) * move * driftPitch + Mathf.Lerp(0.34f, 0.10f, ads) * chest + Mathf.Lerp(0.050f, 0.030f, ads) * shakeY
                + _stepPitch.x * steps + _lagPitch.x * lag + _clickPitch.x,
                Mathf.Lerp(0.50f, 0.30f, ads) * move * driftYaw + Mathf.Lerp(0.050f, 0.030f, ads) * shakeX + _stepYaw.x * steps + _lagYaw.x * lag + _clickYaw.x,
                Mathf.Lerp(0.62f, 0.52f, ads) * move * driftRoll + Mathf.Lerp(0.060f, 0.030f, ads) * shakeRoll + _stepRoll.x * (hip + 0.5f * ads)
                + _lagRoll.x * (hip + 0.45f * ads) + _clickRoll.x);
            // B422, at the hip only: the chest heaves after a sprint, and the hands tremble when it is bad
            float tremble = Mathf.Clamp01((_stress - 0.5f) * 2f) * _hipOnly;
            Turn += new Vector3(0.10f * tremble * N(40, 10f) + 0.5f * _winded * _hipOnly * Mathf.Sin(_chestPhase),
                0.10f * tremble * N(41, 10f), 0.18f * tremble * N(42, 10f));
            Back = Mathf.Lerp(0.0008f, 0.0003f, ads) * chest + Mathf.Lerp(0.0005f, 0.0009f, ads) * driftPitch + _clickBack.x;
        }

        public void Clear()
        {
            _stepPitch = _stepYaw = _stepRoll = _stepX = _stepY = default;
            _clickPitch = _clickYaw = _clickRoll = _clickY = _clickBack = default;
            _lagYaw = _lagPitch = _lagRoll = default;
            Turn = default; Angles = default; Body = default; Back = 0f;
        }
    }
}
