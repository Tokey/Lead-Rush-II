using System.Collections.Generic;
using LR2.Core;
using UnityEngine;

namespace LR2.Weapons.Special
{
    /// <summary>
    /// B429: special weapons available as map pickups and/or loadout primaries depending on
    /// <see cref="LR2.Game.LR2Session.SpecialWeapons"/>.
    /// </summary>
    public enum SpecialWeaponKind
    {
        None = 0,
        LaserRifle = 1,
        Gatling = 2,
        RailRifle = 3,
        GrenadeLauncher = 4,
        ArcGun = 5,
    }

    /// <summary>
    /// Shared metadata, donor Kinemation rig mapping, pickup ammo caps, and cached runtime
    /// <see cref="WeaponDefinition"/> factory for every B429 special weapon.
    /// </summary>
    public static class LR2SpecialWeapons
    {
        public const int Count = 5;
        public const int FirstPrimaryIndex = 11; // after the five guns of the pack and the six of LR2RosterGuns

        public static readonly string[] Names =
        {
            "HELION LR-4",
            "MILLSTONE MG-6",
            "SPIRE KR-1",
            "DRUMMER GL-6",
            "SPARK-9 ARC",
        };

        public static readonly string[] ShortNames =
        {
            "HELION",
            "MILLSTONE",
            "SPIRE",
            "DRUMMER",
            "SPARK-9",
        };

        public static readonly string[] Blurbs =
        {
            "LASER RIFLE  ·  HEAT-FED THIN BEAM · ZERO CLIMB · BRIGHT GLOW",
            "GATLING GUN  ·  SPIN-UP 6-BARREL · SLOW WALK · NO REAL AIMING",
            "RAIL RIFLE  ·  0.65S CHARGE · WALL-PIERCING HYPER-VELOCITY SHOT",
            "GRENADE LAUNCHER  ·  6-ROUND DRUM · IMPACT 40MM · ARCED FLIGHT",
            "ARC GUN  ·  SHORT-RANGE SHOCK · 14M MAX · CHAINS TO ONE NEARBY",
        };

        private static int s_bots;

        /// <summary>Every third bot carries a special weapon, each kind in turn.</summary>
        public static int NextBotChoice(int otherwise)
        {
            int n = s_bots++;
            return n % 3 == 1 ? FirstPrimaryIndex + (n / 3) % Count : otherwise;
        }

        private static readonly Dictionary<int, WeaponDefinition> s_defs = new Dictionary<int, WeaponDefinition>(12);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            foreach (var kv in s_defs)
                if (kv.Value != null) Object.Destroy(kv.Value);
            s_defs.Clear();
            s_bots = 0;
        }

        public static SpecialWeaponKind FromPrimaryIndex(int primaryIndex)
        {
            int offset = primaryIndex - FirstPrimaryIndex;
            if (offset < 0 || offset >= Count) return SpecialWeaponKind.None;
            return (SpecialWeaponKind)(offset + 1);
        }

        public static int ToPrimaryIndex(SpecialWeaponKind kind)
        {
            return kind == SpecialWeaponKind.None ? -1 : FirstPrimaryIndex + (int)kind - 1;
        }

        public static string DisplayName(SpecialWeaponKind kind)
        {
            int i = (int)kind - 1;
            return i >= 0 && i < Names.Length ? Names[i] : "SPECIAL";
        }

        public static string ShortName(SpecialWeaponKind kind)
        {
            int i = (int)kind - 1;
            return i >= 0 && i < ShortNames.Length ? ShortNames[i] : "SPEC";
        }

        public static string Blurb(SpecialWeaponKind kind)
        {
            int i = (int)kind - 1;
            return i >= 0 && i < Blurbs.Length ? Blurbs[i] : "";
        }

        /// <summary>
        /// Index into <c>LR2_SoldierSettings.weaponPrefabs</c>
        /// ([0:Mk18, 1:Mk23, 2:AK12, 3:AK74N, 4:FAL, 5:Knife, 6:Torch, 7:SVD]).
        /// </summary>
        public static int DonorPrefabIndex(SpecialWeaponKind kind)
        {
            switch (kind)
            {
                case SpecialWeaponKind.LaserRifle: return 0;      // MK18 carbine hold + crisp reload
                case SpecialWeaponKind.Gatling: return 2;         // AK-12: the support arm comes from below, carried low by holdOffset
                case SpecialWeaponKind.RailRifle: return 7;       // SVD long precision marksman pose
                case SpecialWeaponKind.GrenadeLauncher: return 2; // AK-12 wide mid-body hold
                case SpecialWeaponKind.ArcGun: return 0;          // MK18 compact aggressive hold
                default: return 0;
            }
        }

        public static string DonorPoseName(SpecialWeaponKind kind)
        {
            switch (kind)
            {
                case SpecialWeaponKind.LaserRifle: return "MK18 (slot 0)";
                case SpecialWeaponKind.Gatling: return "AK-12 (slot 2, carried low)";
                case SpecialWeaponKind.RailRifle: return "SVD (slot 7)";
                case SpecialWeaponKind.GrenadeLauncher: return "AK-12 (slot 2)";
                case SpecialWeaponKind.ArcGun: return "MK18 (slot 0)";
                default: return "MK18 (slot 0)";
            }
        }

        /// <summary>Total rounds / charge units granted when picked up from a map case.</summary>
        public static int PickupAmmo(SpecialWeaponKind kind)
        {
            switch (kind)
            {
                case SpecialWeaponKind.LaserRifle: return 60;
                case SpecialWeaponKind.Gatling: return 120;
                case SpecialWeaponKind.RailRifle: return 6;
                case SpecialWeaponKind.GrenadeLauncher: return 6;
                case SpecialWeaponKind.ArcGun: return 24;
                default: return 0;
            }
        }

        /// <summary>True for weapons that draw a custom beam/arc/projectile instead of a bullet tracer.</summary>
        public static bool SuppressesBulletTracer(SpecialWeaponKind kind)
        {
            return kind == SpecialWeaponKind.LaserRifle
                || kind == SpecialWeaponKind.RailRifle
                || kind == SpecialWeaponKind.GrenadeLauncher
                || kind == SpecialWeaponKind.ArcGun;
        }

        /// <summary>Cached runtime WeaponDefinition for the given special weapon and mode.</summary>
        public static WeaponDefinition GetDefinition(SpecialWeaponKind kind, bool isPickup)
        {
            if (kind == SpecialWeaponKind.None) return null;
            int key = ((int)kind << 1) | (isPickup ? 1 : 0);
            if (s_defs.TryGetValue(key, out var cached) && cached != null) return cached;

            var def = ScriptableObject.CreateInstance<WeaponDefinition>();
            def.name = $"WD_Special_{kind}_{(isPickup ? "Pickup" : "Loadout")}";
            def.hideFlags = HideFlags.HideAndDontSave;

            def.displayName = DisplayName(kind);
            def.shortName = ShortName(kind);
            def.specialKind = (int)kind;
            def.tracerEvery = 1;
            def.neckMultiplier = 1.2f;
            def.upperTorsoMultiplier = 1.1f;
            def.lowerTorsoMultiplier = 1.0f;
            def.limbMultiplier = 0.9f;
            def.zeroDistance = 50f;
            def.penetrationDepth = 0.25f;
            def.penetrationDamageScale = 0.65f;
            def.equipTime = 0.55f;

            switch (kind)
            {
                case SpecialWeaponKind.LaserRifle:
                    // Heat-fed thin beam: 0 climb, bright cyan glow gives the shooter away.
                    // 150 eHP upper torso (1.1x): 10m 39.6 -> 4 shots (333ms); 30m 36.3 -> 5 shots (444ms); 60m 31.9 -> 5 shots (444ms).
                    def.weaponClass = WeaponClass.AssaultRifle;
                    def.rpm = 540f;
                    def.allowAuto = true;
                    def.usesHeat = true;
                    // a case gives one cell; a soldier's own rifle carries two spares and reloads
                    def.magazineSize = 60;
                    def.startingReserve = isPickup ? 0 : 120;
                    def.maxReserve = isPickup ? 0 : 180;
                    def.damageSteps = new[]
                    {
                        new DamageStep { maxDistance = 25f, damage = 36f },
                        new DamageStep { maxDistance = 55f, damage = 33f },
                        new DamageStep { maxDistance = 999f, damage = 29f },
                    };
                    def.headMultiplier = 1.5f;
                    def.muzzleVelocity = 0f; // straight beam
                    def.maxRange = 180f;
                    def.effectiveRange = 42f;
                    def.hipSpread = 1.4f;
                    def.adsSpread = 0.01f;
                    def.moveSpreadAdd = 0.6f;
                    def.airSpreadAdd = 2.8f;
                    def.bloomPerShot = 0.06f;
                    def.maxBloom = 0.6f;
                    def.bloomRecovery = 10f;
                    def.adsTime = 0.16f;
                    def.sprintToFireTime = 0.17f;
                    def.adsFovMultiplier = 0.72f;
                    def.equipTime = 0.55f;
                    def.reloadTime = 2.1f;
                    def.emptyReloadTime = 2.1f;
                    def.cameraKick = new Vector2(0.01f, 0.005f);
                    def.adsKickMultiplier = 0.25f;
                    def.recoilPatternScale = 0f;
                    def.recoilPatternHorizontalScale = 0f;
                    def.adsRecoilMultiplier = 0.2f;
                    def.recoilKick = new RecoilKick
                    {
                        back = 4f, rise = 0.08f, side = 0.04f, pitch = 0.15f, yaw = 0.06f, roll = 0.2f,
                        hipBack = 6f, hipPitch = 0.22f, hipRoll = 0.25f,
                        settle = 90f, climb = 0f, drift = 0f, punch = 0.03f, first = 1.0f,
                        momentum = 0.25f, gun = 0.35f, aimPitch = 0.06f, aimBack = 0.1f, weld = 0.95f
                    };
                    def.audibleRadius = 85f;
                    def.moveSpeedMultiplier = 0.96f;
                    def.holdOffset = new Vector3(0.028f, -0.028f, -0.01f);      // lower and aside: the pulse is seen leaving it
                    def.glowAfterShots = 10;
                    def.heatPerShot = 0.085f;
                    def.heatPause = 0.35f;
                    break;

                case SpecialWeaponKind.Gatling:
                    // Spin-up 0.55s, belt-fed, 0.68x walk speed, no sprint, no real ADS.
                    // Firing TTK (excl. 0.55s spin-up) on 150 eHP upper torso:
                    //   10m 31.9 -> 5 shots (200ms); 30m 26.4 -> 6 shots (250ms); 60m 19.8 -> 8 shots (350ms).
                    def.weaponClass = WeaponClass.AssaultRifle;
                    def.rpm = 1200f;
                    def.allowAuto = true;
                    def.magazineSize = isPickup ? 120 : 150;
                    def.startingReserve = isPickup ? 0 : 150;
                    def.maxReserve = isPickup ? 0 : 300;
                    def.damageSteps = new[]
                    {
                        new DamageStep { maxDistance = 22f, damage = 29f },
                        new DamageStep { maxDistance = 45f, damage = 24f },
                        new DamageStep { maxDistance = 999f, damage = 18f },
                    };
                    def.headMultiplier = 1.4f;
                    def.muzzleVelocity = 560f;
                    def.maxRange = 160f;
                    def.effectiveRange = 24f;
                    def.penetrationDepth = 0.35f;
                    def.penetrationDamageScale = 0.70f;
                    def.hipSpread = 3.4f;
                    def.adsSpread = 3.0f;
                    def.moveSpreadAdd = 1.4f;
                    def.airSpreadAdd = 6.0f;
                    def.bloomPerShot = 0.22f;
                    def.maxBloom = 2.4f;
                    def.bloomRecovery = 6f;
                    def.adsTime = 0.32f;
                    def.sprintToFireTime = 0.35f;
                    def.adsFovMultiplier = 0.96f;
                    def.equipTime = 0.85f;
                    def.reloadTime = 4.2f;
                    def.emptyReloadTime = 4.5f;
                    def.moveSpeedMultiplier = 0.68f;
                    def.holdOffset = new Vector3(0.035f, -0.055f, 0.09f);
                    def.cameraKick = new Vector2(0.11f, 0.09f);
                    def.adsKickMultiplier = 0.9f;
                    def.recoilPatternScale = 0.16f;
                    def.recoilPatternHorizontalScale = 0.28f;
                    def.adsRecoilMultiplier = 0.85f;
                    def.recoilKick = new RecoilKick
                    {
                        back = 24f, rise = 0.85f, side = 0.55f, pitch = 2.1f, yaw = 1.4f, roll = 2.4f,
                        hipBack = 28f, hipPitch = 2.6f, hipRoll = 2.8f,
                        settle = 52f, climb = 0.38f, drift = 0.32f, punch = 0.26f, first = 1.3f,
                        momentum = 1.6f, gun = 1.5f, aimPitch = 0.45f, aimBack = 0.5f, weld = 0.7f
                    };
                    def.audibleRadius = 115f;
                    def.glowAfterShots = 14;
                    def.heatPerShot = 0.024f;
                    def.heatPause = 0.28f;
                    break;

                case SpecialWeaponKind.RailRifle:
                    // 0.65s charge, single shot, pierces concrete/metal/wood walls & multiple targets.
                    // 150 eHP upper torso (1.1x): 10m 159.5 -> 1 shot; 30m 154 -> 1 shot; 60m 154 -> 1 shot (0.65s charge).
                    def.weaponClass = WeaponClass.Sniper;
                    def.rpm = 30f; // actual cycle gated by controller (0.65s charge + 1.35s recycle)
                    def.allowAuto = false;
                    def.magazineSize = 1;
                    def.startingReserve = isPickup ? 5 : 9;
                    def.maxReserve = isPickup ? 5 : 14;
                    def.damageSteps = new[]
                    {
                        new DamageStep { maxDistance = 40f, damage = 145f },
                        new DamageStep { maxDistance = 90f, damage = 140f },
                        new DamageStep { maxDistance = 999f, damage = 125f },
                    };
                    def.headMultiplier = 1.8f;
                    def.muzzleVelocity = 0f; // straight hyper-velocity slug
                    def.maxRange = 300f;
                    def.effectiveRange = 65f;
                    def.penetrationDepth = 2.4f;
                    def.penetrationDamageScale = 0.85f;
                    def.pierceHardCover = true;
                    def.hipSpread = 4.5f;
                    def.adsSpread = 0.005f;
                    def.moveSpreadAdd = 2.2f;
                    def.adsTime = 0.28f;
                    def.sprintToFireTime = 0.30f;
                    def.adsFovMultiplier = 0.45f;
                    def.equipTime = 0.72f;
                    def.reloadTime = 1.35f;
                    def.emptyReloadTime = 1.35f;
                    def.moveSpeedMultiplier = 0.90f;
                    def.holdOffset = new Vector3(0.058f, -0.048f, 0.038f);
                    def.cameraKick = new Vector2(0.42f, 0.14f);
                    def.adsKickMultiplier = 0.7f;
                    def.recoilPatternScale = 0.65f;
                    def.recoilPatternHorizontalScale = 0.18f;
                    def.recoilKick = new RecoilKick
                    {
                        back = 58f, rise = 3.0f, side = 0.65f, pitch = 9.0f, yaw = 1.6f, roll = 4.5f,
                        hipBack = 74f, hipPitch = 10.5f, hipRoll = 5.4f,
                        settle = 58f, climb = 3.2f, drift = 0.45f, punch = 1.85f, first = 1.0f,
                        heave = 1.1f, rattle = 2.0f, shake = 1.8f, scopeSwing = 0.12f, hipClimb = 3.8f,
                        momentum = 3.4f, gun = 2.9f, aimPitch = 0.7f, aimBack = 0.7f, weld = 0.55f
                    };
                    def.audibleRadius = 125f;
                    break;

                case SpecialWeaponKind.GrenadeLauncher:
                    // 6-round drum 40mm impact grenades; arced flight, self-damage danger, slow reload.
                    def.weaponClass = WeaponClass.Shotgun;
                    def.rpm = 120f;
                    def.allowAuto = false;
                    def.magazineSize = 6;
                    def.startingReserve = isPickup ? 0 : 6;
                    def.maxReserve = isPickup ? 0 : 12;
                    def.damageSteps = new[]
                    {
                        new DamageStep { maxDistance = 30f, damage = 155f },
                        new DamageStep { maxDistance = 60f, damage = 155f },
                        new DamageStep { maxDistance = 999f, damage = 155f },
                    };
                    def.headMultiplier = 1.0f;
                    def.upperTorsoMultiplier = 1.0f;
                    def.muzzleVelocity = 32f;
                    def.maxRange = 85f;
                    def.effectiveRange = 28f;
                    def.hipSpread = 2.2f;
                    def.adsSpread = 0.3f;
                    def.adsTime = 0.22f;
                    def.sprintToFireTime = 0.24f;
                    def.adsFovMultiplier = 0.82f;
                    def.equipTime = 0.68f;
                    def.reloadTime = 3.2f;
                    def.emptyReloadTime = 3.5f;
                    def.moveSpeedMultiplier = 0.88f;
                    def.holdOffset = new Vector3(0.050f, -0.060f, 0.085f);
                    def.cameraKick = new Vector2(0.32f, 0.12f);
                    def.recoilKick = new RecoilKick
                    {
                        back = 42f, rise = 2.2f, side = 0.45f, pitch = 6.2f, yaw = 1.2f, roll = 3.0f,
                        hipBack = 52f, hipPitch = 7.4f, hipRoll = 3.6f,
                        settle = 60f, climb = 2.1f, drift = 0.4f, punch = 1.15f, first = 1.0f,
                        momentum = 2.2f, gun = 1.9f, aimPitch = 0.5f, aimBack = 0.5f, weld = 0.65f
                    };
                    def.audibleRadius = 105f;
                    break;

                case SpecialWeaponKind.ArcGun:
                    // Short-range shock emitter: 14m hard cutoff, chains 55% to 1 nearby hostile within 4.5m.
                    // 150 eHP upper torso (1.0x): 10m 52 -> 3 shots (250ms); 30m/60m -> out of range.
                    def.weaponClass = WeaponClass.SMG;
                    def.rpm = 480f;
                    def.allowAuto = true;
                    def.magazineSize = 24;
                    def.startingReserve = isPickup ? 0 : 48;
                    def.maxReserve = isPickup ? 0 : 72;
                    def.damageSteps = new[]
                    {
                        new DamageStep { maxDistance = 10.5f, damage = 52f },
                        new DamageStep { maxDistance = 14f, damage = 38f },
                        new DamageStep { maxDistance = 999f, damage = 0f },
                    };
                    def.headMultiplier = 1.15f;
                    def.upperTorsoMultiplier = 1.0f;
                    def.muzzleVelocity = 0f;
                    def.maxRange = 14f;
                    def.effectiveRange = 10f;
                    def.hipSpread = 1.8f;
                    def.adsSpread = 0.6f;
                    def.adsTime = 0.14f;
                    def.sprintToFireTime = 0.13f;
                    def.adsFovMultiplier = 0.86f;
                    def.equipTime = 0.48f;
                    def.reloadTime = 1.9f;
                    def.emptyReloadTime = 2.1f;
                    def.moveSpeedMultiplier = 1.03f;
                    def.cameraKick = new Vector2(0.06f, 0.05f);
                    def.recoilKick = new RecoilKick
                    {
                        back = 12f, rise = 0.38f, side = 0.25f, pitch = 1.1f, yaw = 0.9f, roll = 1.6f,
                        hipBack = 16f, hipPitch = 1.4f, hipRoll = 2.0f,
                        settle = 72f, climb = 0.18f, drift = 0.22f, punch = 0.12f, first = 1.1f,
                        momentum = 0.55f, gun = 0.7f, aimPitch = 0.25f, aimBack = 0.25f, weld = 0.85f
                    };
                    def.audibleRadius = 75f;
                    break;
            }

            def.audio = LR2SpecialAudio.GetProfile(kind);
            s_defs[key] = def;
            return def;
        }
    }
}
