using System;
using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using LR2.Weapons;
using UnityEngine;

namespace LR2.Audio
{
    /// <summary>
    /// B241 realistic gunfire layering, space-aware tail routing, low-ammo mechanical cues,
    /// surface-aware shell casing bounces, and close-explosion ear ringing / muffling.
    /// Uses a private PRNG so audio variation never perturbs gameplay simulation randomness.
    /// </summary>
    public static class LR2GunAudio
    {
        // Feature switches (all on by default; toggleable for A/B tests or debugging).
        public static bool EnableLayerVariation = true;
        public static bool EnableSpaceAwareTails = true;
        public static bool EnableHdrMixing = true;
        public static bool EnableExplosionEarRing = true;
        public static bool EnableLowAmmoCue = true;
        public static bool EnableSurfaceCasings = true;
        private static bool? s_emptyCue;
        private static bool EmptyCueEnabled => s_emptyCue ??= !LR2RunFlags.HasFlag("-lr2NoEmptyCue");

        /// <summary>
        /// Single tuning constant for the gentle 3.45 kHz post-blast ear ring triggered within
        /// <see cref="ExplosionMuffleRadius"/> metres of the active listener.
        /// </summary>
        public static float ExplosionRingVolume = 0.045f;

        public const float ExplosionMuffleRadius = 12f;
        public const float ExplosionMuffleDuration = 2.6f;
        public const float SpeedOfSound = 343f;
        public const float SupersonicCrackSpeed = 780f;
        private const float ShooterIndoorsProbeInterval = 0.25f;
        private const float EchoMaxListenerDistance = 40f;

        private static System.Random _rng = new System.Random(24107);
        private static readonly object RngLock = new object();

        private static readonly Dictionary<SoundSet, int> LastClipIndex = new Dictionary<SoundSet, int>(64);
        private static readonly Dictionary<int, ShooterSpaceCache> ShooterSpaceByGun = new Dictionary<int, ShooterSpaceCache>(32);
        private static readonly RaycastHit[] EchoHits = new RaycastHit[1];

        private static AudioClip _transientCrackUnsup;
        private static AudioClip _transientCrackSup;
        private static AudioClip _distantCrackClip;
        private static AudioClip _distantThumpClip;
        private static AudioClip _lowAmmoMechClip;
        private static AudioClip _explosionRingClip;
        private static readonly AudioClip[] CasingSurfaceClips = new AudioClip[10];

        private struct ShooterSpaceCache
        {
            public bool Indoors;
            public float NextCheckAt;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            EnableLayerVariation = true;
            EnableSpaceAwareTails = true;
            EnableHdrMixing = true;
            EnableExplosionEarRing = true;
            s_emptyCue = null;
            EnableLowAmmoCue = true;
            EnableSurfaceCasings = true;
            ExplosionRingVolume = 0.045f;

            LastClipIndex.Clear();
            ShooterSpaceByGun.Clear();
            PistolProfiles.Clear();

            _transientCrackUnsup = null;
            _transientCrackSup = null;
            _distantCrackClip = null;
            _distantThumpClip = null;
            _lowAmmoMechClip = null;
            _explosionRingClip = null;
            Array.Clear(CasingSurfaceClips, 0, CasingSurfaceClips.Length);
        }

        internal static float NextFloat(float min, float max)
        {
            lock (RngLock)
            {
                return min + (float)_rng.NextDouble() * (max - min);
            }
        }

        internal static int NextInt(int maxExclusive)
        {
            lock (RngLock)
            {
                return maxExclusive <= 1 ? 0 : _rng.Next(maxExclusive);
            }
        }

        /// <summary>Picks a non-repeating clip from <paramref name="set"/> using the private audio PRNG.</summary>
        public static AudioClip PickClip(SoundSet set)
        {
            if (set == null || !set.IsValid) return null;
            AudioClip[] clips = set.clips;
            if (clips.Length == 1) return clips[0];

            int last = LastClipIndex.TryGetValue(set, out int prev) ? prev : -1;
            int idx = NextInt(clips.Length);
            if (idx == last)
                idx = (idx + 1 + NextInt(clips.Length - 1)) % clips.Length;
            LastClipIndex[set] = idx;
            return clips[idx];
        }

        /// <summary>Picks pitch within <paramref name="set"/>'s range, widened to at least +-5% when variation is enabled.</summary>
        public static float PickPitch(SoundSet set)
        {
            if (set == null) return 1f;
            float lo = Mathf.Min(set.pitch.x, set.pitch.y);
            float hi = Mathf.Max(set.pitch.x, set.pitch.y);
            float center = 0.5f * (lo + hi);
            float half = 0.5f * (hi - lo);
            if (EnableLayerVariation && half < 0.05f) half = 0.05f;
            return NextFloat(Mathf.Max(0.45f, center - half), center + half);
        }

        /// <summary>
        /// Probes whether <paramref name="pos"/> is indoors, cached per firearm instance at most 4 times per second.
        /// </summary>
        public static bool GetShooterIndoors(int gunInstanceId, Vector3 pos)
        {
            float now = Time.unscaledTime;
            if (ShooterSpaceByGun.TryGetValue(gunInstanceId, out ShooterSpaceCache entry) && now < entry.NextCheckAt)
                return entry.Indoors;

            bool indoors = LR2Audio.IsIndoors(pos);
            ShooterSpaceByGun[gunInstanceId] = new ShooterSpaceCache
            {
                Indoors = indoors,
                NextCheckAt = now + ShooterIndoorsProbeInterval
            };
            return indoors;
        }

        /// <summary>
        /// Layered firearm shot playback: transient crack, body, close mechanical bolt (with 0-3 ms offset and
        /// low-ammo metallic shift), space-crossfaded tail, and speed-of-sound crack/thump separation for far guns.
        /// </summary>
        public static void PlayWeaponShotAudio(
            WeaponAudioProfile a, Vector3 pos, bool firstPerson, bool suppressed, bool aiming,
            bool indoors, bool firstShot, float overheat, int shotCounter, bool triggerHeld,
            int ammoRemainingAfterShot = -1, int magazineSize = 30)
        {
            if (a == null) return;

            // 12-22 (user: "by default make it equip surpressior and the current sound is great"): with its suppressor on, the
            // pistol plays what the bare pistol played until now, to the shooter and to everybody else; without it, the shot of
            // an open .45 (LR2PistolShot). Its set of suppressed recordings (B302) stays in the profile and is not played.
            if (IsPistol(a))
            {
                if (!suppressed) a = LR2PistolShot.Open(a);
                suppressed = false;
            }

            float heatPitch = overheat > 0f
                ? Mathf.Lerp(1f, 1.16f, overheat) * (1f + NextFloat(-0.03f, 0.07f) * overheat)
                : 1f;

            bool hasDistinctBulletFire = a.firePlayer != null && a.firePlayer.IsValid
                && (a.firePlayerSuppressed == null || !a.firePlayerSuppressed.IsValid
                    || a.firePlayer.clips[0] != a.firePlayerSuppressed.clips[0]);

            if (firstPerson)
            {
                PlayFirstPersonShot(
                    a, pos, suppressed, aiming, indoors, firstShot, overheat, heatPitch,
                    hasDistinctBulletFire, shotCounter, triggerHeld, ammoRemainingAfterShot, magazineSize);
                return;
            }

            PlayThirdPersonShot(
                a, pos, suppressed, indoors, overheat, heatPitch,
                hasDistinctBulletFire, shotCounter, triggerHeld);
        }

        /// <summary>
        /// B302 (user 12-18 03:2x: "the guns witout supressor sound same. they should me way louder." / "the pistol silenced sounds too
        /// tiny too. supressed pistols have sound too."): the recordings of the suppressed shots were as loud as the open ones (AK-12
        /// -11.4 against -12.0 dB, pistol -12.4 against -10.9), and the open shots were not brought up. User 12-18: "suppressed ones should
        /// still be very loud, just different." A suppressed rifle with supersonic rounds is still about 135 dB at the ear: the open
        /// shots are now 2 to 6 dB louder recordings (limiter, B302), the suppressed rifle shot plays 2.5 dB under its own level
        /// (0.75) with a shorter, duller echo and its action more audible. The pistol is not here any more: see PlayWeaponShotAudio.
        /// <c>-lr2SupLevel n</c> sets the rifles' share in picture runs.
        /// </summary>
        public static float SuppressedLevel(WeaponAudioProfile a) => a != null && IsPistol(a) ? 1f : RifleSuppressedLevel;
        private static float? s_supLevel;
        private static float RifleSuppressedLevel => s_supLevel ??= Mathf.Clamp(LR2RunFlags.Number("-lr2SupLevel", 0.75f), 0.05f, 1f);

        /// <summary>The pistol's profile, by its name. Kept per profile, because asking an asset for its name makes a new string.</summary>
        private static bool IsPistol(WeaponAudioProfile a)
        {
            if (!PistolProfiles.TryGetValue(a, out bool pistol))
                PistolProfiles[a] = pistol = a.name.IndexOf("Pistol", StringComparison.OrdinalIgnoreCase) >= 0;
            return pistol;
        }
        private static readonly Dictionary<WeaponAudioProfile, bool> PistolProfiles = new Dictionary<WeaponAudioProfile, bool>(8);

        private static void PlayFirstPersonShot(
            WeaponAudioProfile a, Vector3 pos, bool suppressed, bool aiming, bool indoors,
            bool firstShot, float overheat, float heatPitch, bool hasDistinctBulletFire,
            int shotCounter, bool triggerHeld, int ammoRemainingAfterShot, int magazineSize)
        {
            float bodyDelay = EnableLayerVariation ? NextFloat(0f, 0.002f) : 0f;
            float mechDelay = EnableLayerVariation ? NextFloat(0f, 0.003f) : 0f;
            float tailDelay = EnableLayerVariation ? NextFloat(0.004f, 0.011f) : 0f;
            bool open45 = LR2PistolShot.IsOpen(a);
            if (open45) mechDelay += LR2PistolShot.SlideAt;

            // B430: own gun body, crack and bolt come through the hands and suit frame (close and loud even in vacuum).
            bool suitOwn = !LR2World.Breathable;
            if (suitOwn) LR2Audio.BeginSuitOwn();
            try
            {
            // the open .45 has a hard front of its own: a second one at the same moment only makes the limiter pull down the first
            // 5 ms of the shot (-6.0 dB instead of -2.7)
            if (EnableLayerVariation && !open45)
            {
                AudioClip crack = GetTransientCrackClip(suppressed);
                float crackVol = suppressed ? 0.22f : (firstShot ? 0.52f : 0.44f);
                LR2Audio.PlayClipWithTag(
                    crack, "shot.crack", pos, crackVol, NextFloat(0.95f, 1.06f),
                    1.5f, 35f, 0.15f, AudioCategory.Weapons, 28, 0f, null, true);
            }

            if (suppressed)
            {
                SoundSet shotSet = a.firePlayerSuppressed.IsValid ? a.firePlayerSuppressed : a.firePlayer;
                float level = SuppressedLevel(a);
                float shotVol = ((a.firePlayerSuppressed.IsValid ? 1.0f : 0.48f) + overheat * 0.14f) * level;
                float supPitch = a.firePlayerSuppressed.IsValid ? 1f : 1.04f;
                PlaySet(shotSet, "shot.body.sup", pos, shotVol, heatPitch * supPitch, bodyDelay, false, 24);

                if (hasDistinctBulletFire)
                    PlaySet(a.firePlayer, "shot.bullet.sup", pos, (0.60f + overheat * 0.12f) * level, heatPitch * 1.04f, bodyDelay, false, 32);
            }
            else
            {
                bool useFirst = firstShot && a.fireFirstShot.IsValid;
                SoundSet bodySet = useFirst ? a.fireFirstShot : a.firePlayer;
                AudioClip bodyClip = PickClip(bodySet);
                float firstComp = useFirst ? ComputeFirstShotGainCompensation(bodyClip, a.firePlayer) : 1f;
                if (bodyClip != null)
                {
                    LR2Audio.PlayClipWithTag(
                        bodyClip, useFirst ? "shot.first" : "shot.body", pos,
                        bodySet.volume * (1f + overheat * 0.18f) * firstComp,
                        PickPitch(bodySet) * heatPitch,
                        bodySet.minDistance, bodySet.maxDistance, bodySet.spatialBlend,
                        bodySet.category, 24, bodyDelay, null, false);
                }
            }

            // Mechanical bolt layer + last-20% low-ammo tactile change (player's own gun only).
            SoundSet mechSet = aiming && a.fireMechAds.IsValid ? a.fireMechAds : a.fireMech;
            float lowAmmoMechPitch = 1f;
            if (EnableLowAmmoCue && ammoRemainingAfterShot >= 0 && magazineSize >= 5)
            {
                int threshold = Mathf.Max(1, Mathf.RoundToInt(magazineSize * 0.20f));
                if (ammoRemainingAfterShot < threshold)
                {
                    float urgency = 1f - Mathf.Clamp01(ammoRemainingAfterShot / (float)threshold);
                    lowAmmoMechPitch = Mathf.Lerp(1.03f, 1.13f, urgency);
                    LR2Audio.PlayClipWithTag(
                        GetLowAmmoMechClip(), "shot.lowammo", pos,
                        Mathf.Lerp(0.16f, 0.28f, urgency),
                        Mathf.Lerp(0.96f, 1.16f, urgency) * NextFloat(0.98f, 1.02f),
                        1.5f, 10f, 0.15f, AudioCategory.Weapons, 44, mechDelay + 0.002f, null, true);
                }
            }
            if (EmptyCueEnabled && ammoRemainingAfterShot == 0 && magazineSize >= 2 && a.dryFire != null && a.dryFire.IsValid)
            {
                AudioClip lockClip = LR2QolAudio.Pick(a.dryFire);
                if (lockClip != null)
                {
                    LR2Audio.PlayClipWithTag(
                        lockClip, "shot.lockback", pos,
                        a.dryFire.volume * 0.85f,
                        LR2QolAudio.PickPitch(a.dryFire) * 1.15f,
                        1.5f, 10f, 0.15f, AudioCategory.Weapons, 36, mechDelay + 0.020f, null, true);
                }
            }

            float mechVol = (suppressed ? 0.95f + overheat * 0.35f : 1f + overheat * 0.45f);
            float mechHeatPitch = suppressed ? heatPitch : heatPitch * (1f + overheat * 0.12f);
            PlaySet(mechSet, "shot.mech", pos, mechVol, mechHeatPitch * lowAmmoMechPitch, mechDelay, false, 34);

            if (!suppressed && overheat > 0.25f && a.fireMech.IsValid)
                PlaySet(a.fireMech, "shot.mech.hot", pos, 0.44f * overheat, 1.48f + overheat * 0.18f, 0.012f, true, 64);
            }
            finally { if (suitOwn) LR2Audio.EndSuitOwn(); }

            // every shot of the open .45 rolls away (it is one shot at a time); the other guns have it on every second round
            // B430: outdoor tails and wall echoes need air (gone in vacuum, quiet on Mars, normal inside an LR2AirVolume).
            float airSound = LR2Audio.ListenerAirSound;
            bool secondRound = shotCounter % 2 == 0 || !triggerHeld;
            if ((secondRound || open45) && airSound > 0.04f)
            {
                float tailVol = (suppressed ? (indoors ? 0.72f : 0.60f) : 1f) * airSound;
                PlaySpaceTail(a, pos, suppressed, indoors, true, tailVol, 1f + overheat * (suppressed ? 0.06f : 0.08f), tailDelay);
                if (suppressed && hasDistinctBulletFire)
                    PlaySpaceTail(a, pos, false, indoors, true, (indoors ? 0.34f : 0.26f) * airSound, 1.08f + overheat * 0.06f, tailDelay);
                if (!suppressed && secondRound && airSound > 0.12f)
                    PlayEchoes(pos, a.TailFor(indoors), indoors, shotCounter);
            }

            if (!EnableHdrMixing)
                LR2Audio.Duck(suppressed ? (indoors ? 0.42f : 0.30f) : (indoors ? 0.75f : 0.55f));
        }

        private static void PlayThirdPersonShot(
            WeaponAudioProfile a, Vector3 pos, bool suppressed, bool indoors, float overheat,
            float heatPitch, bool hasDistinctBulletFire, int shotCounter, bool triggerHeld)
        {
            Vector3 listener = LR2Audio.ListenerPosition;
            float dist = Vector3.Distance(listener, pos);
            if (dist > 280f) return;

            float travelDelay = dist / LR2World.SpeedOfSound;
            int activeVoices = LR2Audio.ActiveVoiceCount;

            if (suppressed)
            {
                SoundSet coreSet = (dist < 24f && a.firePlayerSuppressed.IsValid)
                    ? a.firePlayerSuppressed
                    : (a.fireNpcSuppressed.IsValid ? a.fireNpcSuppressed : a.firePlayerSuppressed);
                if (coreSet != null && coreSet.IsValid)
                {
                    int prio = dist < 24f ? 64 : (dist < 60f ? 112 : 164);
                    LR2Audio.PlayClipWithTag(
                        PickClip(coreSet), "npc.sup", pos,
                        coreSet.volume * (0.96f + overheat * 0.12f) * SuppressedLevel(a),
                        PickPitch(coreSet) * heatPitch, 4f, 64f, 1f, coreSet.category, prio, travelDelay, null, false);
                }

                if (hasDistinctBulletFire && dist < 48f && activeVoices < 32)
                {
                    LR2Audio.PlayClipWithTag(
                        PickClip(a.firePlayer), "npc.sup.bullet", pos,
                        a.firePlayer.volume * (0.50f + overheat * 0.10f),
                        PickPitch(a.firePlayer) * heatPitch * 1.04f, 4f, 64f, 1f,
                        a.firePlayer.category, 108, travelDelay, null, false);
                }

                if (dist < 10f && a.fireMech.IsValid && activeVoices < 30)
                {
                    LR2Audio.PlayClipWithTag(
                        PickClip(a.fireMech), "npc.mech", pos,
                        a.fireMech.volume * 0.55f, PickPitch(a.fireMech),
                        2f, 14f, 1f, a.fireMech.category, 132, travelDelay + NextFloat(0f, 0.003f), null, false);
                }

                if (dist < 30f && (shotCounter % 2 == 0 || !triggerHeld))
                {
                    PlaySpaceTail(a, pos, true, indoors, false, 0.58f, 1f, travelDelay);
                    if (hasDistinctBulletFire && dist < 24f && activeVoices < 28)
                        PlaySpaceTail(a, pos, false, indoors, false, 0.24f, 1.08f, travelDelay);
                }

                if (!EnableHdrMixing && dist < 16f)
                    LR2Audio.Duck(0.20f);
                return;
            }

            // Unsuppressed 3P: smooth distance crossfade around 28 m when voice budget permits.
            SoundSet npcSet = a.NpcShotForDistance(dist);
            if (dist < 22f && a.firePlayer.IsValid)
            {
                PlayNpcBandClip(a.firePlayer, "npc.close", pos, 1f + overheat * 0.14f, heatPitch, 120f, travelDelay, 56);
            }
            else if (dist <= 34f && a.firePlayer.IsValid && npcSet != null && npcSet != a.firePlayer && activeVoices < 30)
            {
                float blend = Mathf.SmoothStep(0f, 1f, (dist - 22f) / 12f);
                PlayNpcBandClip(a.firePlayer, "npc.xfadeA", pos, (1f + overheat * 0.14f) * (1f - blend), heatPitch, 120f, travelDelay, 68);
                PlayNpcBandClip(npcSet, "npc.xfadeB", pos, (1f + overheat * 0.14f) * blend, heatPitch, Mathf.Max(90f, npcSet.maxDistance), travelDelay, 72);
            }
            else
            {
                SoundSet chosen = (dist < 28f && a.firePlayer.IsValid) ? a.firePlayer : npcSet;
                if (chosen != null && chosen.IsValid)
                {
                    int prio = dist < 28f ? 60 : (dist < 60f ? 96 : (dist < 110f ? 144 : 184));
                    float maxDist = dist < 28f ? 120f : Mathf.Max(90f, chosen.maxDistance);
                    PlayNpcBandClip(chosen, "npc.body", pos, 1f + overheat * 0.14f, heatPitch, maxDist, travelDelay, prio);
                }
            }

            // Close mechanical layer only near shooter (<10 m).
            if (dist < 10f && a.fireMech.IsValid && activeVoices < 30)
            {
                LR2Audio.PlayClipWithTag(
                    PickClip(a.fireMech), "npc.mech", pos,
                    a.fireMech.volume * 0.58f, PickPitch(a.fireMech),
                    2.5f, 14f, 1f, a.fireMech.category, 124, travelDelay + NextFloat(0f, 0.003f), null, false);
            }

            // Far guns: supersonic crack arrives ahead of the speed-of-sound muzzle thump. (Needs air; skipped in vacuum.)
            bool open45 = LR2PistolShot.IsOpen(a);
            float airLink = Mathf.Min(LR2Audio.ListenerAirSound, LR2.World.LR2AirVolume.SoundAt(pos));
            if (EnableLayerVariation && airLink > 0.05f && dist >= 20f && dist <= 130f && activeVoices < 33)
            {
                float dist01 = Mathf.Clamp01((dist - 20f) / 110f);
                float crackDelay = dist / SupersonicCrackSpeed;
                int crackPrio = dist < 55f ? 105 : 158;
                if (!open45)
                    LR2Audio.PlayClipWithTag(
                        GetDistantCrackClip(), "npc.far.crack", pos,
                        Mathf.Lerp(0.40f, 0.14f, dist01), NextFloat(0.92f, 1.08f),
                        6f, 160f, 1f, AudioCategory.Weapons, crackPrio, crackDelay, null, false);

                if (activeVoices < 31)
                {
                    LR2Audio.PlayClipWithTag(
                        GetDistantThumpClip(), "npc.far.thump", pos,
                        Mathf.Lerp(0.44f, 0.18f, dist01), NextFloat(0.90f, 1.05f),
                        8f, 190f, 1f, AudioCategory.Weapons, crackPrio + 4, travelDelay, null, false);
                }
            }

            if (airLink > 0.05f && dist < 42f && (shotCounter % 2 == 0 || !triggerHeld || open45))
                PlaySpaceTail(a, pos, false, indoors, false, 0.68f * airLink, 1f, travelDelay);

            if (!EnableHdrMixing && dist < 20f)
                LR2Audio.Duck(0.25f);
        }

        private static void PlayNpcBandClip(
            SoundSet set, string tag, Vector3 pos, float volScale, float pitchScale,
            float maxDist, float delay, int priority)
        {
            AudioClip clip = PickClip(set);
            if (clip == null) return;
            LR2Audio.PlayClipWithTag(
                clip, tag, pos, set.volume * volScale, PickPitch(set) * pitchScale,
                Mathf.Max(3.5f, set.minDistance), maxDist, 1f, set.category, priority, delay, null, false);
        }

        private static void PlaySet(
            SoundSet set, string tag, Vector3 pos, float volumeScale, float pitchScale,
            float delay, bool ignoreOcclusion, int priority)
        {
            if (set == null || !set.IsValid) return;
            AudioClip clip = PickClip(set);
            if (clip == null) return;
            LR2Audio.PlayClipWithTag(
                clip, tag, pos, set.volume * volumeScale, PickPitch(set) * pitchScale,
                set.minDistance, set.maxDistance, set.spatialBlend, set.category, priority, delay, null, ignoreOcclusion);
        }

        private static void PlaySpaceTail(
            WeaponAudioProfile a, Vector3 pos, bool suppressed, bool shooterIndoors,
            bool isLocalPlayer, float volumeScale, float pitchScale, float delay)
        {
            SoundSet extSet = suppressed ? a.fireTailSuppressed : a.fireTail;
            SoundSet intSet = suppressed ? a.fireTailInteriorSuppressed : a.fireTailInterior;
            bool extValid = extSet != null && extSet.IsValid;
            bool intValid = intSet != null && intSet.IsValid;
            if (!extValid && !intValid) return;

            if (!EnableSpaceAwareTails)
            {
                SoundSet single = (shooterIndoors && intValid) ? intSet : (extValid ? extSet : intSet);
                AudioClip c = PickClip(single);
                if (c != null)
                {
                    LR2Audio.PlayWeaponTailWithSpace(
                        c, null, pos, single.volume * volumeScale, 0f,
                        single.minDistance, single.maxDistance, shooterIndoors ? 1f : 0f,
                        PickPitch(single) * pitchScale, delay, isLocalPlayer);
                }
                return;
            }

            float listenerBlend = LR2Audio.ListenerIndoorBlend;
            float indoorWeight = Mathf.Clamp01(0.55f * (shooterIndoors ? 1f : 0f) + 0.45f * listenerBlend);

            if (extValid && intValid && extSet.clips[0] != intSet.clips[0] &&
                indoorWeight > 0.15f && indoorWeight < 0.85f &&
                (isLocalPlayer || LR2Audio.ActiveVoiceCount < 28))
            {
                AudioClip extClip = PickClip(extSet);
                AudioClip intClip = PickClip(intSet);
                float extVol = extSet.volume * volumeScale * (1f - indoorWeight);
                float intVol = intSet.volume * volumeScale * indoorWeight;
                float pitch = PickPitch(extSet) * pitchScale;
                LR2Audio.PlayWeaponTailWithSpace(
                    extClip, intClip, pos, extVol, intVol,
                    Mathf.Min(extSet.minDistance, intSet.minDistance),
                    Mathf.Max(extSet.maxDistance, intSet.maxDistance),
                    indoorWeight, pitch, delay, isLocalPlayer);
                return;
            }

            bool useInterior = (indoorWeight >= 0.5f && intValid) || !extValid;
            SoundSet chosen = useInterior ? intSet : extSet;
            AudioClip clip = PickClip(chosen);
            if (clip == null) return;
            LR2Audio.PlayWeaponTailWithSpace(
                clip, null, pos, chosen.volume * volumeScale, 0f,
                chosen.minDistance, chosen.maxDistance, indoorWeight,
                PickPitch(chosen) * pitchScale, delay, isLocalPlayer);
        }

        /// <summary>
        /// Early wall reflections (limited to shooters within 40 m of the listener to save rays and voices).
        /// Uses private PRNG instead of UnityEngine.Random.
        /// </summary>
        public static void PlayEchoes(Vector3 origin, SoundSet tail, bool indoors, int shotCounter)
        {
            if (tail == null || !tail.IsValid) return;
            if (Vector3.Distance(LR2Audio.ListenerPosition, origin) > EchoMaxListenerDistance) return;
            if (LR2Audio.ActiveVoiceCount >= 32) return;

            int played = 0;
            float spin = (shotCounter * 37f) % 45f;
            for (int i = 0; i < 8 && played < 3; i++)
            {
                Vector3 dir = Quaternion.Euler(NextFloat(-4f, 6f), spin + i * 45f, 0f) * Vector3.forward;
                if (Physics.RaycastNonAlloc(origin, dir, EchoHits, 90f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) == 0)
                    continue;
                RaycastHit hit = EchoHits[0];
                if (hit.distance < 5f || hit.collider is TerrainCollider) continue;
                float delay = hit.distance * 2f / SpeedOfSound;
                float vol = Mathf.Lerp(0.7f, 0.22f, hit.distance / 90f) * (indoors ? 0.6f : 1f);
                AudioClip clip = PickClip(tail);
                if (clip != null)
                {
                    LR2Audio.PlayClipWithTag(
                        clip, "shot.echo", hit.point + hit.normal * 0.5f,
                        tail.volume * vol, PickPitch(tail), tail.minDistance, tail.maxDistance,
                        tail.spatialBlend, tail.category, 176, delay, null, false);
                    played++;
                }
            }
        }

        /// <summary>Plays a near-miss bullet flyby (whizz and optional supersonic crack) using private audio PRNG.</summary>
        public static void PlayBulletFlyby(
            SoundSet whizzSet, SoundSet crackSet, Vector3 closestPoint,
            float closeness, float shooterDistance, float pathDistance, bool suppressed)
        {
            float air = LR2Audio.ListenerAirSound;
            if (air < 0.03f) return;
            if (whizzSet != null && whizzSet.IsValid)
            {
                AudioClip whizzClip = PickClip(whizzSet);
                if (whizzClip != null)
                {
                    float whizzPitch = Mathf.Lerp(0.92f, 1.12f, closeness) * NextFloat(0.96f, 1.04f);
                    LR2Audio.PlayClipWithTag(
                        whizzClip, "bullet.whizz", closestPoint,
                        whizzSet.volume * Mathf.Lerp(0.42f, 1.0f, closeness), whizzPitch,
                        whizzSet.minDistance, whizzSet.maxDistance, whizzSet.spatialBlend,
                        whizzSet.category, whizzSet.priority, 0f, null, true);
                }
            }

            // Subsonic suppressed rounds omit the supersonic ballistic crack; cap crack checks to 60 m.
            if (!suppressed && shooterDistance <= 60f && crackSet != null && crackSet.IsValid && (shooterDistance > 8f || pathDistance < 2.2f))
            {
                AudioClip crackClip = PickClip(crackSet);
                if (crackClip != null)
                {
                    float crackPitch = Mathf.Lerp(0.96f, 1.06f, closeness) * NextFloat(0.96f, 1.04f);
                    LR2Audio.PlayClipWithTag(
                        crackClip, "bullet.crack", closestPoint,
                        crackSet.volume * Mathf.Lerp(0.45f, 0.96f, closeness), crackPitch,
                        crackSet.minDistance, crackSet.maxDistance, crackSet.spatialBlend,
                        crackSet.category, crackSet.priority, 0.01f, null, true);
                }
            }
        }

        /// <summary>Triggers ear muffling and gentle 3.45 kHz ringing for explosions within 12 m of the listener.</summary>
        public static void OnExplosionNearListener(Vector3 explosionPos, float distanceMeters)
        {
            if (!EnableExplosionEarRing || distanceMeters > ExplosionMuffleRadius) return;
            float proximity = Mathf.Clamp01(1f - distanceMeters / ExplosionMuffleRadius);
            float strength = Mathf.Lerp(0.25f, 1.0f, proximity);
            LR2Audio.TriggerExplosionMuffle(strength, GetExplosionRingClip());
        }

        /// <summary>Plays a pitch-varied, surface-aware shell casing bounce sound (max 2 bounces).</summary>
        public static void PlayShellCasingBounce(
            Vector3 position, Collider hitCollider, SoundSet weaponCasingSet,
            float impactSpeed, ref int bounceCount, ref float lastBounceTime)
        {
            if (bounceCount >= 2) return;
            float now = Time.unscaledTime;
            if (now - lastBounceTime < 0.045f || impactSpeed < 0.35f) return;

            lastBounceTime = now;
            bounceCount++;

            float speedGain = Mathf.Clamp01(impactSpeed / 4.2f);
            float bounceDecay = bounceCount == 1 ? 1f : 0.42f;

            if (!EnableSurfaceCasings)
            {
                if (weaponCasingSet == null || !weaponCasingSet.IsValid) return;
                AudioClip clip = PickClip(weaponCasingSet);
                if (clip != null)
                {
                    LR2Audio.PlayClipWithTag(
                        clip, "casing.base", position, weaponCasingSet.volume * speedGain * bounceDecay,
                        PickPitch(weaponCasingSet), weaponCasingSet.minDistance, weaponCasingSet.maxDistance,
                        weaponCasingSet.spatialBlend, weaponCasingSet.category, 190, 0f, null, false);
                }
                return;
            }

            SurfaceType surface = SurfaceDetector.Detect(hitCollider);
            float surfaceGain;
            float surfacePitch;
            GetSurfaceCasingParams(surface, out surfaceGain, out surfacePitch);

            float microPitch = NextFloat(0.91f, 1.11f) * (bounceCount == 1 ? 1f : 1.07f);
            float finalGain = speedGain * bounceDecay * surfaceGain;
            if (finalGain <= 0.02f) return;

            if (weaponCasingSet != null && weaponCasingSet.IsValid)
            {
                AudioClip clip = PickClip(weaponCasingSet);
                if (clip != null)
                {
                    LR2Audio.PlayClipWithTag(
                        clip, "casing.hit", position,
                        weaponCasingSet.volume * finalGain,
                        PickPitch(weaponCasingSet) * surfacePitch * microPitch,
                        weaponCasingSet.minDistance, weaponCasingSet.maxDistance,
                        weaponCasingSet.spatialBlend, weaponCasingSet.category, 192, 0f, null, false);
                }
            }

            AudioClip surfClip = GetCasingSurfaceClip(surface);
            if (surfClip != null)
            {
                LR2Audio.PlayClipWithTag(
                    surfClip, "casing.surface", position,
                    0.28f * finalGain, microPitch,
                    1f, 9f, 1f, AudioCategory.Sfx, 198, 0f, null, false);
            }
        }

        private static void GetSurfaceCasingParams(SurfaceType surface, out float gain, out float pitch)
        {
            switch (surface)
            {
                case SurfaceType.Metal:
                    gain = 1.15f; pitch = 1.20f; break;
                case SurfaceType.Glass:
                    gain = 1.05f; pitch = 1.28f; break;
                case SurfaceType.Wood:
                    gain = 0.85f; pitch = 0.86f; break;
                case SurfaceType.Plastic:
                    gain = 0.68f; pitch = 0.78f; break;
                case SurfaceType.Dirt:
                    gain = 0.42f; pitch = 0.70f; break;
                case SurfaceType.Fabric:
                    gain = 0.28f; pitch = 0.65f; break;
                case SurfaceType.Water:
                    gain = 0.36f; pitch = 0.62f; break;
                default:
                    gain = 1.0f; pitch = 1.04f; break;
            }
        }

        private static float ComputeFirstShotGainCompensation(AudioClip firstClip, SoundSet playerSet)
        {
            if (firstClip == null || playerSet == null || !playerSet.IsValid || playerSet.clips[0] == null)
                return 1f;
            if (!LR2AudioStats.TryGetClipStats(firstClip.name, out LR2AudioStats.ClipStats firstStats))
                return 1f;
            if (!LR2AudioStats.TryGetClipStats(playerSet.clips[0].name, out LR2AudioStats.ClipStats playerStats))
                return 1f;
            float diffDb = playerStats.ActiveRmsDbfs - firstStats.ActiveRmsDbfs;
            if (diffDb <= 1.2f) return 1f;
            return Mathf.Clamp(Mathf.Pow(10f, diffDb / 20f), 1f, 1.45f);
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
        private static AudioClip GetTransientCrackClip(bool suppressed)
        {
            if (suppressed && _transientCrackSup != null) return _transientCrackSup;
            if (!suppressed && _transientCrackUnsup != null) return _transientCrackUnsup;

            const int sr = 44100;
            float dur = suppressed ? 0.028f : 0.042f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            var rng = new System.Random(suppressed ? 2411 : 2412);
            float prev = 0f, lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float w = (float)(rng.NextDouble() * 2.0 - 1.0);
                float hp = w - prev * 0.85f;
                prev = w;
                lp += (suppressed ? 0.14f : 0.42f) * (w - lp);

                float attack = Mathf.Clamp01(t / 0.0004f);
                float decay = Mathf.Exp(-t * (suppressed ? 195f : 135f));
                float fSweep = suppressed ? Mathf.Lerp(920f, 320f, Mathf.Clamp01(t * 60f)) : Mathf.Lerp(1950f, 520f, Mathf.Clamp01(t * 48f));
                float punch = Mathf.Sin(2f * Mathf.PI * fSweep * t) * Mathf.Exp(-t * 175f) * 0.48f;
                float snap = (suppressed ? lp * 0.55f : hp * 0.85f) + punch;
                float endFade = Mathf.Clamp01((dur - t) / 0.006f);
                data[i] = Mathf.Clamp((float)Math.Tanh(snap * 1.4f) * attack * decay * endFade, -0.88f, 0.88f);
            }

            AudioClip clip = AudioClip.Create(suppressed ? "LR2_ShotCrackSup" : "LR2_ShotCrack", n, 1, sr, false);
            clip.SetData(data, 0);
            if (suppressed) _transientCrackSup = clip;
            else _transientCrackUnsup = clip;
            return clip;
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
        private static AudioClip GetDistantCrackClip()
        {
            if (_distantCrackClip != null) return _distantCrackClip;
            const int sr = 44100;
            const float dur = 0.055f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            var rng = new System.Random(2413);
            float prev = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float w = (float)(rng.NextDouble() * 2.0 - 1.0);
                float hp = w - prev * 0.88f;
                prev = w;
                // Double-impulse N-wave signature + crisp shockwave hiss.
                float nWave = Mathf.Exp(-t * 260f) * Mathf.Sin(2f * Mathf.PI * 1650f * t) * 0.72f;
                float crackle = hp * Mathf.Exp(-t * 95f) * 0.78f;
                float endFade = Mathf.Clamp01((dur - t) / 0.010f);
                data[i] = Mathf.Clamp((float)Math.Tanh((nWave + crackle) * 1.5f) * endFade, -0.86f, 0.86f);
            }
            _distantCrackClip = AudioClip.Create("LR2_FarCrack", n, 1, sr, false);
            _distantCrackClip.SetData(data, 0);
            return _distantCrackClip;
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
        private static AudioClip GetDistantThumpClip()
        {
            if (_distantThumpClip != null) return _distantThumpClip;
            const int sr = 44100;
            const float dur = 0.24f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            var rng = new System.Random(2414);
            float lp1 = 0f, lp2 = 0f;
            float alpha = Mathf.Clamp01(2f * Mathf.PI * 260f / sr);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float w = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp1 += alpha * (w - lp1);
                lp2 += alpha * (lp1 - lp2);
                float attack = Mathf.Clamp01(t / 0.008f);
                float subF = Mathf.Lerp(105f, 44f, Mathf.Clamp01(t * 7f));
                float sub = Mathf.Sin(2f * Mathf.PI * subF * t) * Mathf.Exp(-t * 14f) * 0.65f;
                float air = lp2 * Mathf.Exp(-t * 10f) * 2.4f;
                float endFade = Mathf.Clamp01((dur - t) / 0.045f);
                data[i] = Mathf.Clamp((float)Math.Tanh((sub + air) * 1.25f) * attack * endFade, -0.82f, 0.82f);
            }
            _distantThumpClip = AudioClip.Create("LR2_FarThump", n, 1, sr, false);
            _distantThumpClip.SetData(data, 0);
            return _distantThumpClip;
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
        public static AudioClip GetLowAmmoMechClip()
        {
            if (_lowAmmoMechClip != null) return _lowAmmoMechClip;
            const int sr = 44100;
            const float dur = 0.058f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            var rng = new System.Random(2415);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float attack = Mathf.Clamp01(t / 0.0008f);
                float w = (float)(rng.NextDouble() * 2.0 - 1.0);
                float ping = Mathf.Sin(2f * Mathf.PI * 2680f * t) * Mathf.Exp(-t * 72f) * 0.55f
                           + Mathf.Sin(2f * Mathf.PI * 4180f * t) * Mathf.Exp(-t * 95f) * 0.35f;
                float click = w * Mathf.Exp(-t * 240f) * 0.38f;
                float endFade = Mathf.Clamp01((dur - t) / 0.012f);
                data[i] = Mathf.Clamp((ping + click) * attack * endFade * 0.72f, -0.78f, 0.78f);
            }
            _lowAmmoMechClip = AudioClip.Create("LR2_LowAmmoMech", n, 1, sr, false);
            _lowAmmoMechClip.SetData(data, 0);
            return _lowAmmoMechClip;
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
        public static AudioClip GetExplosionRingClip()
        {
            if (_explosionRingClip != null) return _explosionRingClip;
            const int sr = 44100;
            const float dur = 2.6f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            const float freq = 3450f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float fadeIn = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.07f));
                float fadeOut = Mathf.Pow(Mathf.Clamp01((dur - t) / (dur - 0.07f)), 1.65f);
                data[i] = Mathf.Sin(2f * Mathf.PI * freq * t) * fadeIn * fadeOut * 0.85f;
            }
            _explosionRingClip = AudioClip.Create("LR2_EarRing", n, 1, sr, false);
            _explosionRingClip.SetData(data, 0);
            return _explosionRingClip;
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
        private static AudioClip GetCasingSurfaceClip(SurfaceType surface)
        {
            int idx = (int)surface;
            if (idx < 0 || idx >= CasingSurfaceClips.Length) idx = 0;
            if (CasingSurfaceClips[idx] != null) return CasingSurfaceClips[idx];

            const int sr = 44100;
            const float dur = 0.055f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            var rng = new System.Random(2420 + idx);
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float w = (float)(rng.NextDouble() * 2.0 - 1.0);
                float sample;
                switch (surface)
                {
                    case SurfaceType.Metal:
                    case SurfaceType.Glass:
                        float f1 = surface == SurfaceType.Glass ? 4850f : 3620f;
                        float f2 = surface == SurfaceType.Glass ? 6100f : 5140f;
                        sample = (Mathf.Sin(2f * Mathf.PI * f1 * t) * 0.55f + Mathf.Sin(2f * Mathf.PI * f2 * t) * 0.35f) * Mathf.Exp(-t * 68f)
                               + w * Mathf.Exp(-t * 210f) * 0.35f;
                        break;
                    case SurfaceType.Wood:
                        sample = Mathf.Sin(2f * Mathf.PI * 520f * t) * Mathf.Exp(-t * 110f) * 0.65f
                               + Mathf.Sin(2f * Mathf.PI * 1180f * t) * Mathf.Exp(-t * 150f) * 0.25f;
                        break;
                    case SurfaceType.Water:
                        float dropF = Mathf.Lerp(580f, 1150f, Mathf.Clamp01(t * 28f));
                        sample = Mathf.Sin(2f * Mathf.PI * dropF * t) * Mathf.Exp(-t * 85f) * 0.55f
                               + w * Mathf.Exp(-t * 110f) * 0.22f;
                        break;
                    case SurfaceType.Dirt:
                    case SurfaceType.Fabric:
                    case SurfaceType.Plastic:
                        lp += 0.12f * (w - lp);
                        sample = lp * Mathf.Exp(-t * 130f) * 0.75f;
                        break;
                    default: // Concrete / Default
                        sample = Mathf.Sin(2f * Mathf.PI * 3100f * t) * Mathf.Exp(-t * 95f) * 0.45f
                               + w * Mathf.Exp(-t * 185f) * 0.40f;
                        break;
                }
                float endFade = Mathf.Clamp01((dur - t) / 0.01f);
                data[i] = Mathf.Clamp(sample * Mathf.Clamp01(t / 0.0005f) * endFade, -0.80f, 0.80f);
            }

            AudioClip clip = AudioClip.Create($"LR2_Casing_{surface}", n, 1, sr, false);
            clip.SetData(data, 0);
            CasingSurfaceClips[idx] = clip;
            return clip;
        }
    }
}
