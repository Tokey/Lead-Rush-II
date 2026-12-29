using System;
using LR2.Combat;
using LR2.Core;
using LR2.Weapons;
using UnityEngine;

namespace LR2.Characters
{
    /// <summary>
    /// B422: how hard a moment this soldier is in, one value for everything that draws him. It is a DRAWN value: nothing that
    /// decides a shot, a hit or what a bot sees may read it. All it looks at is known on every PC (rounds of his gun, rounds that
    /// pass him, his health, his sprint, rounds fired near him), so the copies of a network match need no new packets.
    /// <para>
    /// SoldierController advances it once a frame in its LateUpdate (order -50) and clears it on death and respawn.
    /// Live play has it on; a scripted run needs <c>-lr2Stress</c> (or <c>-lr2StressHold 0..1</c>, which holds Level and Winded
    /// there); <c>-lr2NoStress</c> turns it off everywhere. Switched off, every value stays 0 and <see cref="Enabled"/> is false:
    /// a user of <see cref="Breath"/> keeps its own clock then.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LR2Stress : MonoBehaviour
    {
        /// <summary>0..1: the stress itself. Up in a tenth of a second, down over about 12 s.</summary>
        public float Level { get; private set; }
        /// <summary>0..1: out of breath. Full after 4 s of sprint, gone 9 s after it.</summary>
        public float Winded { get; private set; }
        /// <summary>Phase of the breath in radians, 0 to 2 pi and round again: use whole multiples of it only.</summary>
        public float Breath { get; private set; }
        /// <summary>0..1: the flinch of a round that just passed close.</summary>
        public float Duck { get; private set; }
        /// <summary>0..1: he is firing now.</summary>
        public float Firing { get; private set; }

        // B422: a skirmish and a desperate moment must not look the same. In bot fights one near round took him to 0.9. Now his own
        // fire ends at 0.45, rounds that pass him at 0.7, and only hits (on the plate too) and bad health take him higher.
        // -lr2NoStressTune is the curve of before: 0.6 / no end / a plate hit not counted.
        private static bool? s_tuned;
        private static bool Tuned => s_tuned ??= !LR2RunFlags.HasFlag("-lr2NoStressTune");
        private const float RoundAdds = 0.05f, FightAdds = 0.015f, FightRange = 25f;
        private static float OwnRoundsMost => Tuned ? 0.45f : 0.6f;
        private static float FightMost => Tuned ? 0.3f : 0.35f;
        private static float NearAdds => Tuned ? 0.2f : 0.25f;
        private static float NearMost => Tuned ? 0.7f : 1f;
        private static float HitAdds => Tuned ? 0.4f : 0.45f;
        private const float PlateAdds = 0.3f;        // a round the armour stops: he is hit all the same
        private const float LeastHit = 1.5f;         // health points: a snapshot of the network rounds health by less than one
        private const float UpTau = 0.12f, DownTau = 4f;
        private const float SprintFull = 4f, SprintGone = 9f;
        private const float DuckUp = 0.07f, DuckStays = 0.10f, DuckTau = 0.25f;

        private static bool? s_on, s_log;
        private static float? s_hold;
        public static bool Enabled => s_on ??= !LR2RunFlags.HasFlag("-lr2NoStress") &&
            (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.ServesPeople || LR2RunFlags.HasFlag("-lr2Stress") || LR2RunFlags.HasFlag("-lr2StressHold"));
        private static float Hold => s_hold ??= LR2RunFlags.Number("-lr2StressHold", -1f);
        // check runs: one line a second for each soldier
        private static bool Logs => s_log ??= Enabled && LR2RunFlags.IsAutomatedRun && (LR2RunFlags.HasFlag("-lr2Stress") || LR2RunFlags.HasFlag("-lr2StressHold"));
        private static int s_soldiers;
        private static byte[] s_probe;

        private SoldierController _soldier;
        private LR2Firearm _gun;
        private int _shotsSeen, _noise;
        private float _health = -1f, _plate, _target, _sinceShot = 10f, _phase;
        private float _duckTarget, _duckSpeed, _duckHold;
        private Action<NearMissEvent> _onNearMiss;
        private Action<ShotEvent> _onShot;
        // the check line
        private float _nextLog;
        private int _nRounds, _nNear, _nHits, _nFight, _nFrames;
        private float _sprinted, _peakLevel, _peakDuck, _peakFiring;
        private long _allocated;

        private void Awake()
        {
            _soldier = GetComponent<SoldierController>();
            _phase = Mathf.Repeat(++s_soldiers * 0.6180339887f, 1f) * (2f * Mathf.PI);     // every soldier at another point of his breath
            _noise = LR2Noise.Dice(s_soldiers, 433);
            Breath = _phase;
        }

        private void OnEnable()
        {
            if (!Enabled) return;
            GameEvents.NearMiss += _onNearMiss ??= OnNearMiss;
            GameEvents.ShotFired += _onShot ??= OnShot;
        }

        private void OnDisable()
        {
            if (_onNearMiss != null) GameEvents.NearMiss -= _onNearMiss;
            if (_onShot != null) GameEvents.ShotFired -= _onShot;
        }

        /// <summary>A new life, or none: nothing is carried over.</summary>
        public void Clear()
        {
            Level = Winded = Duck = Firing = 0f;
            Breath = _phase;
            _target = _duckTarget = _duckSpeed = _duckHold = 0f;
            _sinceShot = 10f;
            _health = -1f;
            _gun = null;
        }

        private void OnNearMiss(NearMissEvent e)
        {
            if (_soldier == null || e.listener == null || e.listener != _soldier.Combatant || _soldier.IsDead) return;
            float close = Mathf.Clamp01(1.5f - e.distance);
            if (close <= 0f) return;
            _nNear++;
            if (_target < NearMost) _target = Mathf.Min(NearMost, _target + NearAdds * close);
            _duckTarget = Mathf.Max(close, Mathf.Max(Duck, _duckTarget));
            _duckSpeed = (_duckTarget - Duck) / DuckUp;
            _duckHold = DuckStays;
        }

        private void OnShot(ShotEvent e)
        {
            if (_soldier == null || e.shooter == _soldier.Combatant || _soldier.IsDead) return;
            if ((e.origin - transform.position).sqrMagnitude > FightRange * FightRange) return;
            _nFight++;
            if (_target < FightMost) _target = Mathf.Min(FightMost, _target + FightAdds);
        }

        /// <summary>Once a frame, from SoldierController.</summary>
        public void Advance(float dt)
        {
            if (!Enabled || _soldier == null || dt <= 0f) return;
            long before = Logs ? GC.GetAllocatedBytesForCurrentThread() : 0L;
            var health = _soldier.Health;
            if (_soldier.IsDead) Clear();
            else
            {
                // hits: a drop of health, or of the armour alone
                float hp = health != null ? health.Current : 0f, plate = health != null ? health.Armor : 0f;
                if (_health >= 0f && _health - hp >= LeastHit) { _target = Mathf.Min(1f, _target + HitAdds); _nHits++; }
                else if (Tuned && _health >= 0f && _health - hp + Mathf.Max(0f, _plate - plate) >= LeastHit) { _target = Mathf.Min(1f, _target + PlateAdds); _nHits++; }
                _health = hp;
                _plate = plate;

                // own rounds, counted on the gun: also those another PC fired
                var gun = _soldier.ActiveFirearm;
                int shots = gun != null ? gun.ShotCounter : 0;
                if (gun != _gun) { _gun = gun; _shotsSeen = shots; }
                int rounds = shots - _shotsSeen;
                _shotsSeen = shots;
                _sinceShot += dt;
                if (rounds > 0)
                {
                    _sinceShot = 0f;
                    _nRounds += rounds;
                    if (_target < OwnRoundsMost) _target = Mathf.Min(OwnRoundsMost, _target + RoundAdds * rounds);
                }

                bool sprint = _soldier.IsSprinting;
                if (sprint) _sprinted += dt;
                Winded = Mathf.MoveTowards(Winded, sprint ? 1f : 0f, dt / (sprint ? SprintFull : SprintGone));

                // what he cannot be calmer than: badly hurt, or out of breath
                float floor = 0.35f * Winded;
                if (health != null) floor = Mathf.Max(floor, 0.7f * Mathf.Clamp01((0.5f - health.Normalized) / 0.35f));
                _target = _target > floor ? floor + (_target - floor) * Mathf.Exp(-dt / DownTau) : floor;
                Level = _target > Level ? Level + (_target - Level) * (1f - Mathf.Exp(-dt / UpTau)) : _target;

                if (_duckTarget > 0f)
                {
                    Duck = Mathf.MoveTowards(Duck, _duckTarget, _duckSpeed * dt);
                    if (Duck >= _duckTarget && (_duckHold -= dt) <= 0f) _duckTarget = 0f;
                }
                else if (Duck > 0f) { Duck *= Mathf.Exp(-dt / DuckTau); if (Duck < 0.001f) Duck = 0f; }

                bool firing = _sinceShot < 0.15f;
                Firing += ((firing ? 1f : 0f) - Firing) * (1f - Mathf.Exp(-dt / (firing ? 0.05f : 0.3f)));
                if (!firing && Firing < 0.001f) Firing = 0f;

                if (Hold >= 0f) Level = Winded = Mathf.Clamp01(Hold);
                float perSecond = Mathf.Lerp(0.27f, 0.75f, Mathf.Max(Winded, 0.6f * Level));
                // no two breaths are as long as each other
                if (Tuned) perSecond *= 1f + 0.18f * LR2Noise.Value(_noise, Time.time * 0.45f);
                Breath = Mathf.Repeat(Breath + dt * (2f * Mathf.PI) * perSecond, 2f * Mathf.PI);
            }
            if (Logs) Log(before);
        }

        private void Log(long before)
        {
            _allocated += GC.GetAllocatedBytesForCurrentThread() - before;
            _nFrames++;
            _peakLevel = Mathf.Max(_peakLevel, Level);
            _peakDuck = Mathf.Max(_peakDuck, Duck);
            _peakFiring = Mathf.Max(_peakFiring, Firing);
            if (Time.time < _nextLog) return;
            _nextLog = Time.time + 1f;
            if (s_probe == null)
            {
                // that the counter counts at all, or a line of zeros would prove nothing
                long had = GC.GetAllocatedBytesForCurrentThread();
                s_probe = new byte[1000];
                Debug.Log("[LR2] STRESS allocation counter: " + (GC.GetAllocatedBytesForCurrentThread() - had) + " B for a new byte[" + s_probe.Length + "]");
            }
            var c = _soldier.Combatant;
            Debug.Log(FormattableString.Invariant($"[LR2] STRESS t={Time.time:F1} {(c != null ? c.DisplayName : name)}{(_soldier.IsLocalPlayer ? " (player)" : "")} level={Level:F2} peak={_peakLevel:F2} winded={Winded:F2} duck={_peakDuck:F2} firing={_peakFiring:F2} hp={(_soldier.Health != null ? _soldier.Health.Current : 0f):F0} dead={(_soldier.IsDead ? 1 : 0)} rounds={_nRounds} near={_nNear} hits={_nHits} fight={_nFight} sprint={_sprinted:F1} breath={Breath:F2} frames={_nFrames} alloc={_allocated}"));
            _nRounds = _nNear = _nHits = _nFight = _nFrames = 0;
            _sprinted = _peakLevel = _peakDuck = _peakFiring = 0f;
            _allocated = 0;
        }
    }
}
