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

        [Header("Heavy rounds (B265; 0 = as a rifle)")]
        [Tooltip("The shoulder gives way: share of the kick that comes a second time as a slow push, highest after about 70 ms and gone after 0.4 s.")]
        public float heave;
        [Tooltip("Size of the rattle after the shot, 0 and 1 = as the other guns.")]
        public float rattle;
        [Tooltip("Size of the shake of the view, 0 and 1 = as the other guns.")]
        public float shake;
        [Tooltip("Share of the swing a magnifying sight takes. Its picture is drawn along the gun, so the target jumps out of it and comes back.")]
        public float scopeSwing;
        [Tooltip("Degrees the view climbs per shot from the hip, 0 = from the spray pattern of the gun.")]
        public float hipClimb;

        [Header("Whole body (B274; 0 = as an AK-12)")]
        [Tooltip("How hard a round pushes the shooter, 1 = an AK-12, 3 = a marksman rifle.")]
        public float momentum;
        [Tooltip("Size of Kinemation's own recoil motion on this gun, 1 = as the demo gun has it.")]
        public float gun;
        [Tooltip("Share of its climb and of its jump back that stays while aiming.")]
        public float aimPitch, aimBack;
        [Tooltip("Share of the gun's fast jump that the cheek on the stock hands on to the view.")]
        public float weld;

        public float RattleSize => rattle > 0f ? rattle : 1f;
        public float ShakeSize => shake > 0f ? shake : 1f;
        public float Momentum => momentum > 0f ? momentum : 1f;
        public float GunSize => gun > 0f ? gun : 1f;
        public float AimPitch => aimPitch > 0f ? aimPitch : 0.45f;
        public float AimBack => aimBack > 0f ? aimBack : 0.5f;
        public float Weld => weld > 0f ? weld : 0.85f;

        /// <summary>A 5.56 carbine; used when a gun has no numbers of its own.</summary>
        public static RecoilKick Rifle => new RecoilKick
        {
            back = 15f, rise = 0.50f, side = 0.18f, pitch = 1.6f, yaw = 0.6f, roll = 1.8f,
            hipBack = 24f, hipPitch = 2.4f, hipRoll = 2.2f, settle = 50f,
            climb = 0.52f, drift = 0.22f, punch = 0.17f, first = 1.45f,
        };
    }

    /// <summary>
    /// The kick as it was from 12-15 to 12-16, drawn on top of a recoil that was held still for the player only. It looked
    /// made ("plasticky") next to the bots', so live play now uses Kinemation's own recoil for everybody, larger, and a body
    /// behind it (B274, <see cref="LR2.Characters.LR2BodyMotion"/>); this class is left for comparisons (-lr2NoBodyMotion).
    ///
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
            private float _attack;                 // seconds the push takes to arrive

            public float Value => _re - _fast;

            public void Setup(float settleSeconds, float attackSeconds = AttackSeconds)
            {
                settleSeconds = Mathf.Max(0.02f, settleSeconds);
                if (_gain > 0f && Mathf.Approximately(_omega, 0.5f * Mathf.PI / settleSeconds) && Mathf.Approximately(_attack, attackSeconds)) return;
                _attack = attackSeconds;
                _omega = 0.5f * Mathf.PI / settleSeconds;
                _decay = 1f / (0.84f * settleSeconds);
                float peak = 0f;
                for (float t = 0f; t < settleSeconds; t += 0.0005f)
                    peak = Mathf.Max(peak, Mathf.Exp(-_decay * t) * Mathf.Cos(_omega * t) - Mathf.Exp(-t / _attack));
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
                _fast += a * Mathf.Exp(-Lead / _attack);
            }

            public void Step(float dt)
            {
                float d = Mathf.Exp(-_decay * dt), c = Mathf.Cos(_omega * dt), s = Mathf.Sin(_omega * dt);
                float re = (_re * c - _im * s) * d;
                _im = (_re * s + _im * c) * d;
                _re = re;
                _fast *= Mathf.Exp(-dt / Mathf.Max(0.001f, _attack));
                Land();
            }

            public void Clear() => _re = _im = _fast = _waiting = 0f;
        }

        private Channel _back, _rise, _side, _pitch, _yaw, _roll;
        // the slow push of a heavy round: the shoulder goes back with the gun and pushes it home again
        private Channel _slowBack, _slowRise, _slowSide, _slowPitch, _slowYaw, _slowRoll;
        private float _heave, _heaveIn, _heaveWay, _heaveRoll;
        private readonly System.Random _rng;
        private float _rollSign = 1f;
        private float _rest;                          // seconds since the last push; after a second there is nothing left to move

        // B265: the rattle after a shot and the slow wander of a long spray, noise and no fixed curve
        private const float RattleSeconds = 0.10f, RattleRise = 0.008f, RattleSteps = 27f, WanderSeconds = 0.22f, WanderSteps = 2.6f;
        private readonly int _noise;
        private float _rattle, _rattleNow, _rattleAt, _rattleRate = 1f, _rattleLast = RattleSeconds, _wander, _wanderNow, _wanderAt;
        private Vector3 _noiseMove, _noiseTurn;

        /// <summary>Switched off by checks that measure the gun without its kick.</summary>
        public static bool Muted;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Muted = false;

        /// <summary>
        /// The stronger recoil of B251. Scripted runs keep the recoil from before 12-15: the human-likeness bench compares the
        /// bots with recordings that were made with it. -lr2RecoilV2 turns it on there for a test.
        /// </summary>
        public static bool Enabled => !LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2RecoilV2");

        public LR2RecoilKickMotion(int seed) { _rng = new System.Random(seed); _noise = _rng.Next(); }

        /// <summary>1 = the peak of one shot, per direction: x side, y up, z back.</summary>
        public Vector3 Move => new Vector3(_side.Value + _slowSide.Value, _rise.Value + _slowRise.Value, _back.Value + _slowBack.Value) + _noiseMove;
        /// <summary>1 = the peak of one shot, per axis: x muzzle up, y yaw, z roll.</summary>
        public Vector3 Turn => new Vector3(_pitch.Value + _slowPitch.Value, _yaw.Value + _slowYaw.Value, _roll.Value + _slowRoll.Value) + _noiseTurn;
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
        /// B265: a shot with a character of its own. Every direction comes back in its own time, the whole kick leans to a side,
        /// the roll mostly (not always) goes the other way than the last time, and the gun rattles on noise for a tenth of a
        /// second after it.
        /// </summary>
        public void Shot(in RecoilKick kick, in ShotFeel feel, float sideways)
        {
            float Range(float a, float b) => Mathf.Lerp(a, b, (float)_rng.NextDouble());
            float settle = kick.settle * 0.001f * feel.settle;
            _back.Setup(settle * Range(0.92f, 1.08f), Range(0.0045f, 0.0070f));
            _rise.Setup(settle * 0.92f * Range(0.90f, 1.12f), Range(0.0050f, 0.0075f));
            _side.Setup(settle * 1.15f * Range(0.82f, 1.22f), Range(0.0050f, 0.0085f));
            _pitch.Setup(settle * 1.10f * Range(0.90f, 1.12f), Range(0.0050f, 0.0080f));
            _yaw.Setup(settle * 1.25f * Range(0.82f, 1.22f), Range(0.0055f, 0.0090f));
            _roll.Setup(settle * 1.40f * Range(0.80f, 1.25f), Range(0.0055f, 0.0095f));

            float s = feel.strength, way = Mathf.Clamp(sideways + Range(-0.5f, 0.5f), -1f, 1f);
            // up and side in degrees, turned by the lean, and back into shares of the gun's own numbers
            Vector2 Lean(float side, float up, float perSide, float perUp, float degrees)
            {
                float a = degrees * Mathf.Deg2Rad, x = side * perSide, y = up * perUp;
                return new Vector2((x * Mathf.Cos(a) + y * Mathf.Sin(a)) / Mathf.Max(0.05f, perSide), (y * Mathf.Cos(a) - x * Mathf.Sin(a)) / Mathf.Max(0.05f, perUp));
            }
            Vector2 move = Lean(way * 0.9f, Range(0.86f, 1.04f), kick.side, kick.rise, feel.lean);
            Vector2 turn = Lean(way, Range(0.86f, 1.06f), kick.yaw, kick.pitch, feel.lean * 0.7f + Range(-7f, 7f));
            _back.Push(s * Range(0.88f, 1.06f));
            _side.Push(s * Mathf.Clamp(move.x, -1.5f, 1.5f));
            _rise.Push(s * move.y);
            _yaw.Push(s * Mathf.Clamp(turn.x, -1.6f, 1.6f));
            _pitch.Push(s * turn.y);
            if (_rng.NextDouble() < 0.72) _rollSign = -_rollSign;
            _roll.Push(s * _rollSign * Range(0.35f, 1.15f));

            float loud = kick.RattleSize;
            _rattle = Mathf.Min(1.6f * loud, _rattle + 0.62f * s * loud);
            _rattleLast = RattleSeconds * Mathf.Sqrt(loud);
            _rattleAt += Range(1f, 6f);                // another place in the noise
            _rattleRate = Range(0.82f, 1.22f) / Mathf.Sqrt(loud);
            if (kick.heave > 0f)
            {
                // how soon the shoulder gives way, how far, to which side and how long it takes back is different each time
                float home = Range(0.15f, 0.21f) * feel.settle, attack = Range(0.020f, 0.032f);
                _slowBack.Setup(home, attack);
                _slowRise.Setup(home * Range(0.95f, 1.25f), attack * Range(0.9f, 1.4f));
                _slowPitch.Setup(home * Range(0.95f, 1.25f), attack * Range(0.9f, 1.4f));
                _slowSide.Setup(home * Range(0.9f, 1.4f), attack * Range(1f, 1.6f));
                _slowYaw.Setup(home * Range(0.9f, 1.4f), attack * Range(1f, 1.6f));
                _slowRoll.Setup(home * Range(1f, 1.5f), attack * Range(1f, 1.5f));
                _heave = kick.heave * s * Range(0.80f, 1.20f);
                _heaveIn = Range(0.004f, 0.020f);
                _heaveWay = Mathf.Clamp(0.5f * way + Range(-0.8f, 0.8f), -1.2f, 1.2f);
                _heaveRoll = _rollSign * Range(-0.35f, 1.1f);
            }
            _wander = Mathf.Min(1f, _wander + 0.16f);
            _rest = 0f;
        }

        private float Rattle(int axis) => (LR2Noise.Value(_noise + axis, _rattleAt) + 0.55f * LR2Noise.Value(_noise + axis + 40, _rattleAt * 2.13f)) * _rattleNow;

        private void StepNoise(float dt)
        {
            if (_rattle <= 0f && _wander <= 0f && _rattleNow <= 0f) return;
            _rattleAt += dt * RattleSteps * _rattleRate;
            _wanderAt += dt * WanderSteps;
            _rattleNow += (_rattle - _rattleNow) * (1f - Mathf.Exp(-dt / RattleRise));
            _rattle *= Mathf.Exp(-dt / _rattleLast);
            if (_rest > 0.15f) _wander *= Mathf.Exp(-dt / WanderSeconds);
            _wanderNow += (_wander - _wanderNow) * (1f - Mathf.Exp(-dt / 0.06f));
            float W(int axis) => _wanderNow * LR2Noise.Value(_noise + 80 + axis, _wanderAt);
            _noiseMove = new Vector3(0.70f * Rattle(0) + 0.55f * W(0), 0.20f * Rattle(1) + 0.16f * W(1), 0.13f * Rattle(2) + 0.12f * W(2));
            _noiseTurn = new Vector3(0.19f * Rattle(3) + 0.12f * W(3), 0.52f * Rattle(4) + 0.45f * W(4), 0.30f * Rattle(5) + 0.38f * W(5));
            if (_rest < 0.8f) return;                  // out by the end of the second in which the kick is moved on
            float left = Mathf.Clamp01((1f - _rest) * 5f);
            _noiseMove *= left; _noiseTurn *= left;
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
            StepHeave(dt);
            StepNoise(dt);
        }

        private void StepHeave(float dt)
        {
            if (_heave > 0f && (_heaveIn -= dt) <= 0f)
            {
                _slowBack.Push(_heave * 0.75f);
                _slowRise.Push(_heave * 0.80f);
                _slowPitch.Push(_heave * 0.70f);
                _slowSide.Push(_heave * _heaveWay);
                _slowYaw.Push(_heave * _heaveWay);
                _slowRoll.Push(_heave * _heaveRoll);
                _heave = 0f;
            }
            _slowBack.Step(dt);
            _slowRise.Step(dt);
            _slowPitch.Step(dt);
            _slowSide.Step(dt);
            _slowYaw.Step(dt);
            _slowRoll.Step(dt);
        }

        public void Clear()
        {
            _back.Clear();
            _rise.Clear();
            _side.Clear();
            _pitch.Clear();
            _yaw.Clear();
            _roll.Clear();
            _slowBack.Clear(); _slowRise.Clear(); _slowSide.Clear(); _slowPitch.Clear(); _slowYaw.Clear(); _slowRoll.Clear();
            _heave = 0f;
            _rattle = _rattleNow = _wander = _wanderNow = 0f;
            _noiseMove = _noiseTurn = Vector3.zero;
            _rest = 10f;
        }
    }
}
