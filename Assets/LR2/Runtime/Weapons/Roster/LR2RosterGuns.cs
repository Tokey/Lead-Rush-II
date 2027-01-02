using System.Collections.Generic;
using LR2.Core;
using LR2.Game;
using UnityEngine;

namespace LR2.Weapons.Roster
{
    public enum RosterGun { None = -1, Smg = 0, Shotgun = 1, BoltRifle = 2, Lmg = 3, Revolver = 4, BattleRifle = 5 }

    /// <summary>
    /// The six guns added to the standard roster (owner: "a bigger gun roster"). Each rides on the hands, clips and recoil set-up of
    /// one of the pack's guns (the donor) with its own model, numbers and sound. Their definitions are made by code, so no asset
    /// changes. Numbers are set against 150 health and the upper chest (x1.1), where the MK18 needs 4 rounds in 257 ms. Each has its
    /// own pace, recoil and range, and about the MK18's time to kill: Tools/gun_balance.py prints the table and checks the rules.
    /// </summary>
    public static class LR2RosterGuns
    {
        public const int Count = 6;
        /// <summary>Place of the first of them in the list of primaries: after MK18, AK-12, AK-74N, FAL, SVD.</summary>
        public const int FirstPrimaryIndex = LR2Session.ClassicWeaponCount;

        public static readonly string[] Names = { "PIKE PDW-9", "GRAVEL 12", "HARROW LR-8", "BULWARK G-80", "TALON .44", "VESPER BR-7" };

        private static readonly Dictionary<int, WeaponDefinition> s_defs = new Dictionary<int, WeaponDefinition>(6);
        private static int s_bots;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            foreach (var kv in s_defs)
                if (kv.Value != null) Object.Destroy(kv.Value);
            s_defs.Clear();
            s_bots = 0;
        }

        public static RosterGun FromPrimaryIndex(int index)
        {
            int k = index - FirstPrimaryIndex;
            return k >= 0 && k < Count ? (RosterGun)k : RosterGun.None;
        }

        /// <summary>Automated runs keep the five old guns unless they ask for the others.</summary>
        public static bool BotsMayCarry => !ExperimentSessionRunner.IsSessionActive && !TuringTestRunner.IsSessionActive
                                           && (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2BotGuns"));

        /// <summary>Offline bots: two in five carry one of the new guns, each in turn; the rest keep what they had.</summary>
        public static int NextBotChoice(int otherwise)
        {
            int n = s_bots++;
            // checks: "-lr2BotGunList 6,7,9" hands those numbers to the bots in turn
            var args = System.Environment.GetCommandLineArgs();
            int at = System.Array.IndexOf(args, "-lr2BotGunList");
            if (at >= 0 && at + 1 < args.Length)
            {
                var list = args[at + 1].Split(',');
                if (int.TryParse(list[n % list.Length], out int wanted)) return wanted;
            }
            return n % 5 == 1 || n % 5 == 3 ? FirstPrimaryIndex + (n / 5 * 2 + (n % 5 == 3 ? 1 : 0)) % Count : otherwise;
        }

        /// <summary>Index into <c>weaponPrefabs</c> [0:Mk18, 1:Mk23, 2:AK12, 3:AK74N, 4:FAL, 5:Knife, 6:Torch, 7:SVD].</summary>
        public static int DonorPrefabIndex(RosterGun gun)
        {
            switch (gun)
            {
                case RosterGun.Smg: return 0;
                case RosterGun.Shotgun: return 2;
                case RosterGun.BoltRifle: return 7;
                case RosterGun.Lmg: return 2;
                case RosterGun.Revolver: return 1;
                case RosterGun.BattleRifle: return 0;
                default: return 0;
            }
        }

        public static WeaponDefinition GetDefinition(RosterGun gun, WeaponDefinition donor)
        {
            if (gun == RosterGun.None) return null;
            if (s_defs.TryGetValue((int)gun, out var cached) && cached != null) return cached;

            var d = ScriptableObject.CreateInstance<WeaponDefinition>();
            d.name = "WD_Roster_" + gun;
            d.hideFlags = HideFlags.HideAndDontSave;
            d.displayName = d.shortName = Names[(int)gun];
            if (donor != null)
            {
                d.rightGripOffset = donor.rightGripOffset;
                d.leftGripOffset = donor.leftGripOffset;
                d.holdOffset = donor.holdOffset;
                d.shellPrefab = donor.shellPrefab;
                d.muzzleFlashPrefab = donor.muzzleFlashPrefab;
            }
            d.tracerEvery = 1;
            var k = RecoilKick.Rifle;

            switch (gun)
            {
                case RosterGun.Smg:      // fastest to the eye and out of a sprint, light buzz that drifts sideways; 5 hits to 11 m, 6 to 24, then 8
                    d.weaponClass = WeaponClass.SMG;
                    d.rpm = 960f;
                    Ammo(d, 32, 160, 256);
                    Damage(d, 11f, 32.5f, 24f, 26.3f, 19.2f);
                    d.headMultiplier = 1.45f;
                    d.muzzleVelocity = 390f; d.maxRange = 130f; d.effectiveRange = 13f; d.penetrationDepth = 0.12f;
                    d.adsTime = 0.11f; d.sprintToFireTime = 0.11f; d.equipTime = 0.42f; d.adsFovMultiplier = 0.82f;
                    d.reloadTime = 1.8f; d.emptyReloadTime = 2.3f;
                    d.hipSpread = 1.5f; d.adsSpread = 0.14f; d.moveSpreadAdd = 0.7f; d.airSpreadAdd = 3.5f;
                    d.bloomPerShot = 0.2f; d.maxBloom = 1.9f;
                    d.cameraKick = new Vector2(0.06f, 0.05f);
                    d.recoilPatternScale = 0.2f; d.recoilPatternHorizontalScale = 0.4f; d.adsRecoilMultiplier = 0.55f;
                    k.back = 9f; k.rise = 0.32f; k.side = 0.3f; k.pitch = 0.9f; k.yaw = 1.0f; k.roll = 1.8f; k.hipBack = 14f; k.hipPitch = 1.4f; k.hipRoll = 1.8f;
                    k.settle = 34f; k.climb = 0.36f; k.drift = 0.38f; k.punch = 0.1f; k.first = 1.1f; k.momentum = 0.6f; k.gun = 0.75f;
                    d.audibleRadius = 62f; d.heatPerShot = 0.032f;
                    break;

                case RosterGun.Shotgun:  // gas-fed, box magazine: one aimed shell kills to 6 m, two to about 12 m, little beyond 15 m
                    d.weaponClass = WeaponClass.Shotgun;
                    d.rpm = 210f; d.allowAuto = false; d.pellets = 9;
                    Ammo(d, 7, 28, 42);
                    Damage(d, 6f, 18f, 13f, 13.5f, 6.5f);
                    d.headMultiplier = 1.2f;
                    d.muzzleVelocity = 380f; d.maxRange = 70f; d.effectiveRange = 8f; d.penetrationDepth = 0.08f; d.penetrationDamageScale = 0.5f;
                    d.adsTime = 0.16f; d.sprintToFireTime = 0.17f; d.equipTime = 0.6f; d.adsFovMultiplier = 0.85f;
                    d.reloadTime = 2.5f; d.emptyReloadTime = 3.0f;
                    d.hipSpread = 3.4f; d.adsSpread = 2.1f; d.moveSpreadAdd = 0.6f; d.airSpreadAdd = 2f;
                    d.bloomPerShot = 0.5f; d.maxBloom = 1.2f; d.bloomRecovery = 5f;
                    d.cameraKick = new Vector2(0.45f, 0.14f);
                    d.recoilPatternScale = 0.7f; d.recoilPatternHorizontalScale = 0.3f;
                    k.back = 46f; k.rise = 2.3f; k.side = 0.6f; k.pitch = 6.5f; k.yaw = 1.6f; k.roll = 4f; k.hipBack = 60f; k.hipPitch = 8f; k.hipRoll = 4.6f;
                    k.settle = 66f; k.climb = 2.0f; k.drift = 0.4f; k.punch = 1.2f; k.first = 1f; k.heave = 0.8f; k.rattle = 1.7f; k.shake = 1.5f; k.momentum = 2.6f; k.gun = 2.2f;
                    d.audibleRadius = 100f; d.glowAfterShots = 9;
                    break;

                case RosterGun.BoltRifle:  // one round to the chest or head, paid with a slow raise; 1.43 s to the next round
                    // the long scope is held lower and further out at the hip, so that its eyepiece does not cover the view
                    // (the sight picture while aiming is where it was: the ADS layer starts from the moved pose)
                    d.holdOffset += new Vector3(0.045f, -0.085f, 0.110f);
                    d.weaponClass = WeaponClass.Sniper;
                    d.rpm = 42f; d.allowAuto = false;
                    Ammo(d, 5, 25, 40);
                    Damage(d, 45f, 142f, 110f, 141f, 125f);
                    d.headMultiplier = 2f; d.lowerTorsoMultiplier = 1f; d.limbMultiplier = 0.8f;
                    d.muzzleVelocity = 850f; d.zeroDistance = 100f; d.maxRange = 420f; d.effectiveRange = 60f;
                    d.penetrationDepth = 0.55f; d.penetrationDamageScale = 0.75f;
                    d.adsTime = 0.34f; d.sprintToFireTime = 0.34f; d.equipTime = 0.75f; d.adsFovMultiplier = 0.5f;
                    d.reloadTime = 2.6f; d.emptyReloadTime = 3.2f;
                    d.hipSpread = 5f; d.adsSpread = 0f; d.moveSpreadAdd = 2.4f;
                    d.bloomPerShot = 0f;
                    d.moveSpeedMultiplier = 0.93f;
                    d.cameraKick = new Vector2(0.5f, 0.16f);
                    d.recoilPatternScale = 0.7f; d.recoilPatternHorizontalScale = 0.2f;
                    k.back = 62f; k.rise = 3.2f; k.side = 0.7f; k.pitch = 8.5f; k.yaw = 1.4f; k.roll = 4.8f; k.hipBack = 80f; k.hipPitch = 11f; k.hipRoll = 5.6f;
                    k.settle = 70f; k.climb = 3.4f; k.drift = 0.4f; k.punch = 1.9f; k.first = 1f; k.heave = 1.2f; k.rattle = 1.8f; k.shake = 1.7f; k.scopeSwing = 0.14f; k.hipClimb = 3.8f; k.momentum = 3.3f; k.gun = 2.8f;
                    d.audibleRadius = 135f; d.glowAfterShots = 6; d.heatPerShot = 0.09f; d.heatPause = 2.4f;
                    break;

                case RosterGun.Lmg:      // a box of eighty in a fast stream of weak rounds: heavy to bring up, the first round jumps, then steady; 5 hits to 24 m, 6 to 40, then 7
                    d.weaponClass = WeaponClass.AssaultRifle;
                    d.rpm = 860f;
                    Ammo(d, 80, 80, 160);
                    Damage(d, 24f, 31.5f, 40f, 26f, 22f);
                    d.headMultiplier = 1.4f;
                    d.muzzleVelocity = 600f; d.maxRange = 300f; d.effectiveRange = 36f; d.penetrationDepth = 0.4f; d.penetrationDamageScale = 0.72f;
                    d.adsTime = 0.28f; d.sprintToFireTime = 0.27f; d.equipTime = 0.82f; d.adsFovMultiplier = 0.78f;
                    d.reloadTime = 4.6f; d.emptyReloadTime = 5.4f;
                    d.hipSpread = 3.3f; d.adsSpread = 0.22f; d.moveSpreadAdd = 2.2f;
                    d.bloomPerShot = 0.16f; d.maxBloom = 1.8f;
                    d.moveSpeedMultiplier = 0.88f;
                    d.holdOffset += new Vector3(0.008f, -0.012f, 0.01f);
                    d.cameraKick = new Vector2(0.11f, 0.08f);
                    d.recoilPatternScale = 0.26f; d.recoilPatternHorizontalScale = 0.3f; d.adsRecoilMultiplier = 0.6f;
                    k.back = 22f; k.rise = 0.7f; k.side = 0.35f; k.pitch = 1.9f; k.yaw = 1.0f; k.roll = 2.6f; k.hipBack = 32f; k.hipPitch = 3.0f; k.hipRoll = 3.0f;
                    k.settle = 56f; k.climb = 0.42f; k.drift = 0.17f; k.punch = 0.24f; k.first = 2.2f; k.rattle = 1.3f; k.momentum = 1.2f; k.gun = 0.75f;     // gun and momentum: at 860 a minute a bigger push per round never comes home
                    d.audibleRadius = 110f; d.glowAfterShots = 41; d.heatPerShot = 0.0205f;     // as many seconds of fire as before
                    break;

                case RosterGun.Revolver: // six heavy rounds: two to the body, one to the head
                    d.weaponClass = WeaponClass.Pistol;
                    d.rpm = 190f; d.allowAuto = false;
                    Ammo(d, 6, 30, 42);
                    Damage(d, 16f, 82f, 30f, 62f, 44f);
                    d.headMultiplier = 1.9f;
                    d.muzzleVelocity = 440f; d.maxRange = 160f; d.effectiveRange = 15f; d.penetrationDepth = 0.3f;
                    d.adsTime = 0.12f; d.sprintToFireTime = 0.12f; d.equipTime = 0.5f; d.adsFovMultiplier = 0.82f;
                    d.reloadTime = 2.4f; d.emptyReloadTime = 2.8f;
                    d.hipSpread = 1.7f; d.adsSpread = 0.08f; d.moveSpreadAdd = 1f;
                    d.bloomPerShot = 0.9f; d.maxBloom = 2f; d.bloomRecovery = 4.5f;
                    d.cameraKick = new Vector2(0.4f, 0.1f);
                    d.recoilPatternScale = 0.78f; d.recoilPatternHorizontalScale = 0.3f;
                    k.back = 30f; k.rise = 2.6f; k.side = 0.5f; k.pitch = 8.5f; k.yaw = 1.5f; k.roll = 4.5f; k.hipBack = 40f; k.hipPitch = 11f; k.hipRoll = 5f;
                    k.settle = 74f; k.climb = 1.8f; k.drift = 0.35f; k.punch = 0.9f; k.first = 1f; k.rattle = 1.2f; k.shake = 1.3f; k.momentum = 1.8f; k.gun = 1.9f;
                    d.audibleRadius = 90f; d.glowAfterShots = 12;
                    d.noSuppressor = true;
                    d.noChamber = true;
                    break;

                case RosterGun.BattleRifle: // full-size rounds, quicker and straighter than the FAL: three hits to 20 m, four to 45, then five; single or auto
                    d.weaponClass = WeaponClass.AssaultRifle;
                    d.rpm = 500f;
                    Ammo(d, 20, 100, 160);
                    Damage(d, 20f, 53f, 45f, 40f, 32.5f);
                    d.headMultiplier = 1.5f;
                    d.muzzleVelocity = 600f; d.maxRange = 320f; d.effectiveRange = 30f; d.penetrationDepth = 0.4f; d.penetrationDamageScale = 0.72f;
                    d.adsTime = 0.17f; d.sprintToFireTime = 0.19f; d.equipTime = 0.6f; d.adsFovMultiplier = 0.72f;
                    d.reloadTime = 2.5f; d.emptyReloadTime = 3.0f;
                    d.hipSpread = 2.8f; d.adsSpread = 0.02f;
                    d.bloomPerShot = 0.35f; d.maxBloom = 2.6f;
                    d.cameraKick = new Vector2(0.14f, 0.07f);
                    d.recoilPatternScale = 0.42f; d.recoilPatternHorizontalScale = 0.16f;
                    k.back = 30f; k.rise = 1.0f; k.side = 0.22f; k.pitch = 2.8f; k.yaw = 0.7f; k.roll = 2.1f; k.hipBack = 40f; k.hipPitch = 4.0f; k.hipRoll = 3.0f;
                    k.settle = 56f; k.climb = 0.88f; k.drift = 0.14f; k.punch = 0.38f; k.first = 1.35f; k.rattle = 1.2f; k.momentum = 1.7f; k.gun = 1.4f;
                    d.audibleRadius = 100f; d.glowAfterShots = 14;
                    break;
            }
            d.recoilKick = k;
            LR2GunNumbers.Read(d, "Roster_" + gun);
            d.noSuppressor |= gun == RosterGun.Shotgun || gun == RosterGun.Lmg;
            d.audio = LR2RosterAudio.GetProfile(gun);
            s_defs[(int)gun] = d;
            return d;
        }

        private static void Ammo(WeaponDefinition d, int magazine, int starting, int most)
        {
            d.magazineSize = magazine;
            d.startingReserve = starting;
            d.maxReserve = most;
        }

        private static void Damage(WeaponDefinition d, float near, float a, float mid, float b, float far)
        {
            d.damageSteps = new[]
            {
                new DamageStep { maxDistance = near, damage = a },
                new DamageStep { maxDistance = mid, damage = b },
                new DamageStep { maxDistance = 999f, damage = far },
            };
        }
    }
}
