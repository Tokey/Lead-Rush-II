using System;
using LR2.Combat;
using UnityEngine;

namespace LR2.Core
{
    public enum NoiseType { Footstep, Gunshot, Impact, Explosion, Voice, Reload }

    public enum MatchState { None, Warmup, Countdown, Playing, Ended }

    /// <summary>Raised after damage has been applied to a combatant.</summary>
    public struct HitEvent
    {
        public Combatant attacker;
        public Combatant victim;
        public float damage;          // total soaked by armour + health
        public float armorDamage;     // part of damage the armour absorbed (B74)
        public bool armorBroken;      // this hit took the victim's armour to zero
        public bool blockedBySpawnShield; // target had spawn protection aura
        public HitZone zone;
        public DamageType type;
        public bool killed;
        public Vector3 point;
        public Vector3 direction;
        /// <summary>Copied from <see cref="DamageInfo"/> for the match log: what did the damage, from how far, and whether the
        /// round came through cover.</summary>
        public string weaponName;
        public float distance;
        public bool penetrated;
    }

    public struct KillEvent
    {
        public Combatant killer;      // null for environment / suicide
        public Combatant victim;
        public string weaponName;
        public DamageType type;
        public bool headshot;
        public bool wallbang;
        public float distance;
        public Vector3 victimPosition;
        public Vector3 direction;
    }

    public struct ShotEvent
    {
        public Combatant shooter;
        public Vector3 origin;
        public Vector3 direction;
        /// <summary>B132: where the first round ended (hit point or range limit), after spread; the killcam draws to it.</summary>
        public Vector3 endPoint;
        public bool hasEndPoint;
        /// <summary>For the match log: the direction the first round left in (after spread), the half angle of the spread cone it
        /// was drawn from, and the number of pellets.</summary>
        public Vector3 roundDirection;
        public float spreadDeg;
        public int pellets;
        public float audibleRadius;
        public bool suppressed;
        public bool aiming;
        public bool indoors;
        public string weaponName;
        public LR2.Weapons.WeaponAudioProfile audioProfile;
    }

    public struct NoiseEvent
    {
        public Combatant source;
        public Vector3 position;
        public float radius;
        public NoiseType type;
        /// <summary>For the match log: what made it where the type is not enough ("frag", "drum", "drone", "bounce"); may be null.</summary>
        public string tag;
    }

    public struct ScoreEvent
    {
        public Combatant combatant;
        public int points;
        public string reason;
    }

    public struct MedalEvent
    {
        public Combatant combatant;
        public string id;
        public string title;
        public int points;
    }

    public struct MatchStateEvent
    {
        public MatchState previous;
        public MatchState current;
    }

    public struct NearMissEvent
    {
        public Combatant shooter;
        public Combatant listener;
        public Vector3 closestPoint;
        public float distance;
    }

    public struct GrenadeThrownEvent
    {
        public Combatant thrower;
        public Vector3 origin;
        public Vector3 velocity;
        public float yaw;
        public float pitch;
        public int grenadesRemaining;
    }

    public struct DroneSpawnedEvent
    {
        public Combatant drone;
        public Vector3 position;
        public float maxHealth;
        public float radiusMeters;
        public bool isRangeTarget;
    }

    public struct AmmoResupplyEvent
    {
        public Combatant actor;
        public bool isGrenadeStation;
        public int amount;
        public Vector3 position;
    }

    public struct AttachmentChangedEvent
    {
        public Combatant actor;
        public string kind;
        public string value;
    }

    public struct WallDamagedEvent
    {
        public string kind;
        public Vector3 position;
        public float size;
        public string wallName;
    }

    /// <summary>
    /// Something in the world changed that a replay or an analysis cannot work out later: a wall lost cells, a prop broke, a lamp
    /// went out, a knife was swung. Only the match log listens; raise it behind <see cref="GameEvents.WorldLogWanted"/>, so the
    /// texts are not built when nothing is recorded. Texts must not hold commas, quotes or line breaks.
    /// </summary>
    public struct WorldLogEvent
    {
        public string type;          // event_type of the row
        public Combatant actor;      // who did it; may be null
        public Combatant target;     // may be null
        public Vector3 position;
        public float size;           // dist_m of the row (radius, area, cell count: see the event)
        public float amount;         // damage of the row
        public string item;          // weapon of the row (path of the wall or prop, name of the weather, ...)
        public string extra;         // key=value;key=value
    }

    /// <summary>
    /// Global, allocation-free event hub. Every system (UI, AI, scoring, audio) listens here so that gameplay
    /// code never needs direct references to presentation code. Cleared automatically when play mode starts.
    /// </summary>
    public static class GameEvents
    {
        public static event Action<HitEvent> Hit;
        public static event Action<KillEvent> Killed;
        public static event Action<ShotEvent> ShotFired;
        public static event Action<NoiseEvent> Noise;
        public static event Action<ScoreEvent> ScoreAwarded;
        public static event Action<MedalEvent> MedalAwarded;
        public static event Action<MatchStateEvent> MatchStateChanged;
        public static event Action<NearMissEvent> NearMiss;
        public static event Action<GrenadeThrownEvent> GrenadeThrown;
        public static event Action<DroneSpawnedEvent> DroneSpawned;
        public static event Action<AmmoResupplyEvent> AmmoResupplied;
        public static event Action<AttachmentChangedEvent> AttachmentChanged;
        public static event Action<WallDamagedEvent> WallDamaged;
        public static event Action<WorldLogEvent> WorldLogged;
        public static event Action<Combatant> CombatantSpawned;
        public static event Action<Combatant> CombatantDespawned;

        public static void RaiseHit(in HitEvent e)
        {
            var handlers = Hit;
            if (handlers == null) return;
            foreach (var d in handlers.GetInvocationList())
            {
                try { ((Action<HitEvent>)d)(e); }
                catch (Exception ex) { Debug.LogException(ex); }
            }
        }
        public static void RaiseKilled(in KillEvent e)
        {
            if (LR2HitchLog.On) LR2HitchLog.Raise(Killed, e);
            else Killed?.Invoke(e);
        }
        public static void RaiseShotFired(in ShotEvent e) => ShotFired?.Invoke(e);
        public static void RaiseNoise(in NoiseEvent e) => Noise?.Invoke(e);
        public static void RaiseScore(in ScoreEvent e) => ScoreAwarded?.Invoke(e);
        public static void RaiseMedal(in MedalEvent e) => MedalAwarded?.Invoke(e);
        public static void RaiseMatchState(in MatchStateEvent e) => MatchStateChanged?.Invoke(e);
        public static void RaiseNearMiss(in NearMissEvent e) => NearMiss?.Invoke(e);
        public static void RaiseGrenadeThrown(in GrenadeThrownEvent e) => GrenadeThrown?.Invoke(e);
        public static void RaiseDroneSpawned(in DroneSpawnedEvent e) => DroneSpawned?.Invoke(e);
        public static void RaiseAmmoResupplied(in AmmoResupplyEvent e) => AmmoResupplied?.Invoke(e);
        public static void RaiseAttachmentChanged(in AttachmentChangedEvent e) => AttachmentChanged?.Invoke(e);
        public static void RaiseWallDamaged(in WallDamagedEvent e) => WallDamaged?.Invoke(e);
        /// <summary>True while a match log listens; build the texts of a <see cref="WorldLogEvent"/> only then.</summary>
        public static bool WorldLogWanted => WorldLogged != null;
        public static void RaiseWorldLog(in WorldLogEvent e) => WorldLogged?.Invoke(e);
        public static void RaiseSpawned(Combatant c) => CombatantSpawned?.Invoke(c);
        public static void RaiseDespawned(Combatant c) => CombatantDespawned?.Invoke(c);

        public static void RaiseNoise(Combatant source, Vector3 position, float radius, NoiseType type, string tag = null)
        {
            Noise?.Invoke(new NoiseEvent { source = source, position = position, radius = radius, type = type, tag = tag });
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Hit = null;
            Killed = null;
            ShotFired = null;
            Noise = null;
            ScoreAwarded = null;
            MedalAwarded = null;
            MatchStateChanged = null;
            NearMiss = null;
            GrenadeThrown = null;
            DroneSpawned = null;
            AmmoResupplied = null;
            AttachmentChanged = null;
            WallDamaged = null;
            WorldLogged = null;
            CombatantSpawned = null;
            CombatantDespawned = null;
        }
    }
}
