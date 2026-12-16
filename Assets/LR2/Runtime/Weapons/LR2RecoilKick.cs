using System;
using LR2.Core;
using UnityEngine;

namespace LR2.Weapons
{
    /// <summary>
    /// B251 (user 12-15: "recoil anim of all the guns way too mild, way too soft.. make it more ... specially mk. its a laser").
    /// What one shot does to the gun in the hands and to the view. The first group is seen only: peaks of a single shot, the
    /// gun is back on the line before the next one. The second group moves the aim and has to be pulled down by the player
    /// (bots take the same, see <see cref="LR2RecoilKickMotion.Enabled"/>).
    /// </summary>
    [Serializable]
    public struct RecoilKick
    {
        [Header("Gun in the hands, aiming")]
        [Tooltip("Millimetres the gun jumps back toward the eye.")]
        public float back;
        [Tooltip("Degrees the sight jumps up on the screen.")]
        public float rise;
        [Tooltip("Degrees the sight jumps to a side, at most.")]
        public float side;
        [Tooltip("Degrees the muzzle swings up and to a side about the sight (reflex sights; iron sights get a third, scopes none).")]
        public float pitch, yaw;
        [Tooltip("Degrees the gun rolls about the sight line, at most.")]
        public float roll;

        [Header("Gun in the hands, from the hip")]
        public float hipBack;
        public float hipPitch, hipRoll;

        [Tooltip("Milliseconds until the gun crosses its line again after a shot. Short = hard, long = soft.")]
        public float settle;

        [Header("Aim")]
        [Tooltip("Degrees the view climbs per shot while aiming (it stays up until the trigger is released).")]
        public float climb;
        [Tooltip("Degrees the view goes sideways per shot at the widest point of the spray curve, while aiming.")]
        public float drift;
        [Tooltip("Degrees the view jumps up per shot and comes back down by itself.")]
        public float punch;
        [Tooltip("The first shot of a spray climbs this many times as much.")]
        public float first;

        /// <summary>A 5.56 carbine; used when a gun has no numbers of its own.</summary>
        public static RecoilKick Rifle => new RecoilKick
        {
            back = 15f, rise = 0.50f, side = 0.18f, pitch = 1.6f, yaw = 0.6f, roll = 1.8f,
            hipBack = 24f, hipPitch = 2.4f, hipRoll = 2.2f, settle = 50f,
            climb = 0.52f, drift = 0.22f, punch = 0.17f, first = 1.45f,
        };
    }

    /// <summary>
    /// The motion of the kick: a push that arrives within about 12 ms, comes back through zero after
    /// <see cref="RecoilKick.settle"/> and swings past it by about a tenth. Every shot adds its own push to what is left of
    /// the one before, so full auto shakes and a single shot thumps. The push is a sum of decaying exponentials that is
    /// solved exactly, so it looks the same at 60 and at 240 frames per second.
    /// </summary>
    public sealed class LR2RecoilKickMotion
    {
        private const float AttackSeconds = 0.006f;   // how fast the push arrives
        // The frame that shows the flash already shows the kick, close to its peak: the push has been under way this long when it
        // is first drawn, at every frame rate (see Step).
        private const float Lead = 0.009f;

        /// <summary>One direction of the kick: a ringing part and the fast part that lets it start from zero.</summary>
        private struct Channel
        {
            private float _decay, _omega, _gain;   // 1/s, rad/s, scales the peak of one push to 1
            private float _re, _im, _fast;
            private float _waiting;                // pushes of this frame, added once the older ones have moved on

            public float Value => _re - _fast;

            public void Setup(float settleSeconds)
            {
                settleSeconds = Mathf.Max(0.02f, settleSeconds);
                if (_gain > 0f && Mathf.Approximately(_omega, 0.5f * Mathf.PI / settleSeconds)) return;
                _omega = 0.5f * Mathf.PI / settleSeconds;
                _decay = 1f / (0.84f * settleSeconds);
                float peak = 0f;
                for (float t = 0f; t < settleSeconds; t += 0.0005f)
                    peak = Mathf.Max(peak, Mathf.Exp(-_decay * t) * Mathf.Cos(_omega * t) - Mathf.Exp(-t / AttackSeconds));
                _gain = 1f / Mathf.Max(0.05f, peak);
            }

            public void Push(float amount) => _waiting += amount * _gain;

            private void Land()
            {
                if (_waiting == 0f) return;
                float a = _waiting, ring = Mathf.Exp(-_decay * Lead) * a;
                _waiting = 0f;
                _re += ring * Mathf.Cos(_omega * Lead);
                _im += ring * Mathf.Sin(_omega * Lead);
                _fast += a * Mathf.Exp(-Lead / AttackSeconds);
            }

            public void Step(float dt)
            {
                float d = Mathf.Exp(-_decay * dt), c = Mathf.Cos(_omega * dt), s = Mathf.Sin(_omega * dt);
                float re = (_re * c - _im * s) * d;
                _im = (_re * s + _im * c) * d;
                _re = re;
                _fast *= Mathf.Exp(-dt / AttackSeconds);
                Land();
            }

            public void Clear() => _re = _im = _fast = _waiting = 0f;
        }

        private Channel _back, _rise, _side, _pitch, _yaw, _roll;
        private readonly System.Random _rng;
        private float _rollSign = 1f;
        private float _rest;                          // seconds since the last push; after a second there is nothing left to move

        /// <summary>Switched off by checks that measure the gun without its kick.</summary>
        public static bool Muted;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Muted = false;

        /// <summary>
        /// The stronger recoil of B251. Scripted runs keep the recoil from before 12-15: the human-likeness bench compares the
        /// bots with recordings that were made with it. -lr2RecoilV2 turns it on there for a test.
        /// </summary>
        public static bool Enabled => !LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2RecoilV2");

        public LR2RecoilKickMotion(int seed) => _rng = new System.Random(seed);

        /// <summary>1 = the peak of one shot, per direction: x side, y up, z back.</summary>
        public Vector3 Move => new Vector3(_side.Value, _rise.Value, _back.Value);
        /// <summary>1 = the peak of one shot, per axis: x muzzle up, y yaw, z roll.</summary>
        public Vector3 Turn => new Vector3(_pitch.Value, _yaw.Value, _roll.Value);
        public bool Moving => _rest < 1f;

        /// <param name="strength">1 = an ordinary shot.</param>
        /// <param name="sideways">-1..1: side the spray curve goes to with this shot; the gun mostly swings the same way.</param>
        public void Shot(in RecoilKick kick, float strength, float sideways)
        {
            float settle = kick.settle * 0.001f;
            _back.Setup(settle);
            _rise.Setup(settle * 0.92f);
            _side.Setup(settle * 1.15f);
            _pitch.Setup(settle * 1.10f);
            _yaw.Setup(settle * 1.25f);
            _roll.Setup(settle * 1.40f);

            float Spread(float low) => Mathf.Lerp(low, 1f, (float)_rng.NextDouble());
            float way = Mathf.Clamp(sideways + ((float)_rng.NextDouble() - 0.5f) * 1.1f, -1f, 1f);
            _back.Push(strength * Spread(0.86f));
            _rise.Push(strength * Spread(0.80f));
            _pitch.Push(strength * Spread(0.82f));
            _side.Push(strength * way);
            _yaw.Push(strength * Mathf.Clamp(way * 1.2f, -1f, 1f));
            _rollSign = -_rollSign;                                   // left, right, left: the shoulder pushes it back each time
            _roll.Push(strength * _rollSign * Spread(0.55f));
            _rest = 0f;
        }

        /// <summary>
        /// Moves the kick on by one frame. The pushes of shots fired in this frame are added after that, not moved along with the
        /// rest: before 12-15 18:50 a new push was moved on by the whole frame it was born in, so its first picture came 23 ms
        /// after the shot at 60 frames per second and 39 ms at 30, and showed 72 and 19 percent of the peak (Mk18).
        /// </summary>
        public void Step(float dt)
        {
            if (dt <= 0f || !Moving) return;
            _rest += dt;
            if (!Moving) { Clear(); return; }
            _back.Step(dt);
            _rise.Step(dt);
            _side.Step(dt);
            _pitch.Step(dt);
            _yaw.Step(dt);
            _roll.Step(dt);
        }

        public void Clear()
        {
            _back.Clear();
            _rise.Clear();
            _side.Clear();
            _pitch.Clear();
            _yaw.Clear();
            _roll.Clear();
            _rest = 10f;
        }
    }
}
