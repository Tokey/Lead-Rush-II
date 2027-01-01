using LR2.Core;
using LR2.Weapons;
using UnityEngine;

namespace LR2.Characters
{
    // A jump where things weigh little lasts for seconds, and for the watcher the man hung there with both hands on his rifle and one knee up.
    // Drawn on top of LR2Falls (which has his legs and his own view): he keeps his balance with the whole body. The hips turn one way and the
    // shoulders the other, the legs stride slowly, and when nothing asks for the rifle the left arm goes out and paddles; before the ground
    // comes the hand is back. On Earth nothing of it. -lr2NoFlightLife: as before.
    public sealed partial class LR2BodyLife
    {
        private static readonly bool s_flightLife = !LR2RunFlags.HasFlag("-lr2NoFlightLife");
        private float _fly, _flyArm, _flyClock;
        private int _flySide;

        /// <summary>How far the flight has him (0 on the ground and on Earth).</summary>
        private float Flight(float dt, LR2Firearm gun, bool aiming, out float arm)
        {
            arm = 0f;
            bool light = s_flightLife && -Physics.gravity.y < 0.9f * 9.81f;
            if (!light && _fly <= 0f) return 0f;
            var movement = _soldier.Movement; var falls = _soldier.Falls;
            bool up = light && movement.State == SoldierMoveState.InAir && !movement.StepsDown && falls != null && falls.Air > 0.05f;
            float reach = falls != null ? falls.Reach : 0f;
            if (up && _fly <= 0f) { _flySide = -_flySide; if (_flySide == 0) _flySide = _rng.NextDouble() < 0.5 ? -1 : 1; _flyClock = Range(-0.3f, 0.3f); _flyArm = 0f; }
            _flyClock += dt;
            if (_fresh) { _fly = _flyArm = 0f; }
            _fly = Mathf.MoveTowards(_fly, up && reach < 0.5f ? 1f : 0f, dt / (up && reach < 0.5f ? 0.45f : 0.28f));
            // the left hand goes back to the rifle for anything that needs it, and in a fight it never leaves it
            bool free = up && gun != null && !gun.IsSidearm && !aiming && !_tense && reach < 0.1f && movement.AirSeconds > 0.35f && Time.time - _lastFire > 0.8f &&
                        !_soldier.IsReloading && !_soldier.IsSwitchingWeapon && !_soldier.IsThrowingGrenade && !_soldier.IsStabbing;
            _flyArm = Mathf.MoveTowards(_flyArm, free ? 1f : 0f, dt / (free ? 0.5f : 0.22f));
            arm = Smooth(_flyArm);
            return Smooth(_fly);
        }

        private const float FlyBeat = 1.55f;      // seconds of one slow stride

        private float FlyWave(float later) => Mathf.Sin(_flyClock * (Mathf.PI * 2f / FlyBeat) - later) * _flySide;

        private void FlightLegs(float w, Quaternion frame, ref Vector3 footL, ref Vector3 footR)
        {
            float go = FlyWave(0f), lift = FlyWave(1.2f);
            footL += frame * new Vector3(-0.04f, 0.05f * Mathf.Max(0f, lift), 0.15f * go) * w;
            footR += frame * new Vector3(0.05f, 0.05f * Mathf.Max(0f, -lift), -0.15f * go) * w;
        }

        /// <summary>The left arm, out to the side and a little back; the rifle hangs in the right hand, its muzzle sinks.</summary>
        private void FlightArm(float arm, Quaternion frame, ref Vector3 lAt, ref Quaternion lTurn)
        {
            Vector3 away = new Vector3(-0.40f, -0.20f + 0.10f * FlyWave(0.6f), 0.16f + 0.13f * FlyWave(1.7f));
            lAt = Arc(lAt, _lUp.position + frame * away, arm, frame);
            lTurn = Quaternion.Slerp(lTurn, frame * Quaternion.Euler(-18f + 12f * FlyWave(1.1f), -48f, 0f) * Quaternion.Inverse(frame) * lTurn, arm);
        }
    }
}
