using System;
using System.Collections.Generic;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.FX
{
    /// <summary>
    /// B441: visual-only dismemberment on fatal explosions and close-range strong rifle kills (FAL, SVD).
    /// Damage, hitboxes, scoring and timing are untouched. The host decides once from the death seed so
    /// every peer and replay shows the exact same cuts and flying pieces. Off with <c>-lr2NoDismember</c>.
    /// Respects each player's own <see cref="LR2Settings.Gore"/> setting (0 Off, 1 Blood, 2 Full).
    /// </summary>
    public static partial class LR2Dismember
    {
        public const string OffFlag = "-lr2NoDismember";

        // ------------------------------------------------------------------ named tuning constants (rare enough to stay a shock)
        public const float StrongRifleMaxRange = 22f;
        public const float StrongRiflePointBlank = 10f;
        public const float RifleHeadOpenChance = 0.24f;
        public const float RifleHeadOpenPointBlankChance = 0.34f;
        public const float RifleLimbSeverChance = 0.18f;
        public const float RifleLimbPointBlankChance = 0.26f;

        public const float BlastMaxRange = 4.6f;
        public const float GreatBlastMaxRange = 12.0f;
        public const float BlastBaseChance = 0.42f;
        public const float BlastWaistMaxRange = 2.1f;
        public const float BlastFeetHeightMax = 0.65f;
        public const float BlastWaistChance = 0.28f;
        public const float BlastWaistExtraLimbChance = 0.30f;
        public const float BlastTwoLimbChance = 0.38f;
        public const float BlastThreeLimbChance = 0.14f;
        public const float BlastNeckChance = 0.12f;
        public const float BlastHelmetChance = 0.45f;

        public const int MaxPieces = 44;
        public const float PieceMaxLifetime = 90f;
        private const float HiddenScale = 0.0005f;
        private const int MaxKillcamLog = 8;

        // ------------------------------------------------------------------ cut sites & mask bits
        public enum CutSite
        {
            LeftWrist = 0,
            LeftElbow = 1,
            LeftShoulder = 2,
            RightWrist = 3,
            RightElbow = 4,
            RightShoulder = 5,
            LeftKnee = 6,
            LeftHip = 7,
            RightKnee = 8,
            RightHip = 9,
            Neck = 10,
            Waist = 11
        }

        public const int CutSiteCount = 12;
        public const ushort MaskHeadBurst = 1 << 12;
        public const ushort MaskHelmetOff = 1 << 13;

        public static ushort Bit(CutSite site) => (ushort)(1 << (int)site);
        public static bool HasCut(ushort mask, CutSite site) => (mask & Bit(site)) != 0;

        // ------------------------------------------------------------------ switches & counters
        private static int s_forced;
        private static bool? s_enabled;
        private static bool? s_decisionEnabled;
        /// <summary>Host decision switch: true on headless dedicated servers too so clients still see identical cuts.</summary>
        public static bool DecisionEnabled => s_decisionEnabled ??= !LR2RunFlags.HasFlag(OffFlag);
        public static bool Enabled => s_enabled ??= !LR2RunFlags.HasFlag(OffFlag) && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;
        public static bool Active => Enabled && LR2Settings.Gore == 2;
        public static bool ReducedBlood => Enabled && LR2Settings.Gore == 0;
        public static int Dismembered { get; private set; }

        private static uint s_offlineMatchSeed = 0x51F72A39u;
        private static bool s_listening;

        // ------------------------------------------------------------------ own deterministic dice (never UnityEngine.Random)
        private struct Dice
        {
            public uint s;
            public Dice(uint seed) { s = seed == 0u ? 0x6D2B79F5u : seed; }
            public uint NextU()
            {
                unchecked { s = s * 1664525u + 1013904223u; }
                return s;
            }
            public float Next01() => (NextU() >> 8) * (1f / 16777216f);
            public int NextInt(int count) => count <= 1 ? 0 : (int)((NextU() >> 8) % (uint)count);
            public float Range(float min, float max) => min + (max - min) * Next01();
        }

        private static uint Mix(uint a, uint b)
        {
            unchecked
            {
                uint h = a ^ (b * 0x9E3779B9u);
                h ^= h >> 16; h *= 0x85EBCA6Bu;
                h ^= h >> 13; h *= 0xC2B2AE35u;
                return h ^ (h >> 16);
            }
        }

        private static uint HashText(string text)
        {
            if (string.IsNullOrEmpty(text)) return 2166136261u;
            unchecked
            {
                uint h = 2166136261u;
                for (int i = 0; i < text.Length; i++) h = (h ^ text[i]) * 16777619u;
                return h;
            }
        }

        private static uint ComputeSeed(uint baseSeed, int victimId, int attackerId, uint timeTicks, Vector3 point)
        {
            unchecked
            {
                uint h = Mix(baseSeed == 0u ? 0xA341316Cu : baseSeed, (uint)victimId + 17u);
                h = Mix(h, (uint)attackerId + 53u);
                h = Mix(h, timeTicks);
                h = Mix(h, (uint)Mathf.RoundToInt(point.x * 50f));
                h = Mix(h, (uint)Mathf.RoundToInt(point.y * 50f));
                h = Mix(h, (uint)Mathf.RoundToInt(point.z * 50f));
                return h == 0u ? 0x9E3779B9u : h;
            }
        }

        private struct NetDecision
        {
            public ushort mask;
            public uint seed;
            public int frame;
        }

        private struct KillcamEntry
        {
            public bool valid;
            public float time;
            public SoldierController victim;
            public ushort mask;
            public uint seed;
            public Vector3 point;
            public Vector3 dir;
            public float force;
            public float distance;
            public DamageType type;
            public string weaponName;
        }

        private static readonly Dictionary<SoldierController, NetDecision> s_netDecisions = new Dictionary<SoldierController, NetDecision>(16);
        private static readonly KillcamEntry[] s_killcamLog = new KillcamEntry[MaxKillcamLog];
        private static int s_killcamWrite;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_enabled = null;
            s_decisionEnabled = null;
            Dismembered = 0;
            s_offlineMatchSeed = 0x51F72A39u;
            s_listening = false;
            s_netDecisions.Clear();
            s_killcamWrite = 0;
            for (int i = 0; i < MaxKillcamLog; i++) s_killcamLog[i] = default;
            ResetMeshStatics();
            ResetPieceStatics();
            ResetWoundStatics();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void ListenSettings()
        {
            if (s_listening) return;
            s_listening = true;
            LR2Settings.Changed -= OnSettingsChanged;
            LR2Settings.Changed += OnSettingsChanged;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnMap;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnMap;
        }

        private static void OnMap(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            if (mode == UnityEngine.SceneManagement.LoadSceneMode.Single) FreeSoaksOfTheGone();
        }

        private static void OnSettingsChanged()
        {
            if (LR2Settings.Gore == 0) ReleaseLivingSoaks();      // stains work without dismemberment too
            if (!Enabled) return;
            if (LR2Settings.Gore < 2)
            {
                RestoreAllLive(all: LR2Settings.Gore == 0);
                ClearAllLoose();
            }
            if (LR2Settings.Gore == 0)
            {
                LR2BloodStains.ClearPools();
            }
        }

        // ------------------------------------------------------------------ decision rules
        private static bool IsStrongRifle(string weaponName)
        {
            if (string.IsNullOrEmpty(weaponName)) return false;
            return weaponName.IndexOf("FAL", StringComparison.OrdinalIgnoreCase) >= 0
                || weaponName.IndexOf("SVD", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool IsGreatBlast(string weaponName)
        {
            if (string.IsNullOrEmpty(weaponName)) return false;
            return weaponName.IndexOf("TANK", StringComparison.OrdinalIgnoreCase) >= 0
                || weaponName.IndexOf("GREAT", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static Vector3 BlastOriginOf(in DamageInfo info)
        {
            if (info.distance > 0.05f && info.direction.sqrMagnitude > 0.001f)
                return info.point - info.direction.normalized * info.distance;
            return info.point;
        }

        public static ushort NormalizeMask(ushort mask)
        {
            if ((mask & Bit(CutSite.Waist)) != 0)
            {
                // Waist separates the entire upper body as one jointed half; lower legs and helmet may stay.
                mask &= (ushort)~(Bit(CutSite.LeftWrist) | Bit(CutSite.LeftElbow) | Bit(CutSite.LeftShoulder)
                    | Bit(CutSite.RightWrist) | Bit(CutSite.RightElbow) | Bit(CutSite.RightShoulder)
                    | Bit(CutSite.Neck) | MaskHeadBurst);
            }
            if ((mask & Bit(CutSite.LeftShoulder)) != 0) mask &= (ushort)~(Bit(CutSite.LeftElbow) | Bit(CutSite.LeftWrist));
            else if ((mask & Bit(CutSite.LeftElbow)) != 0) mask &= (ushort)~Bit(CutSite.LeftWrist);

            if ((mask & Bit(CutSite.RightShoulder)) != 0) mask &= (ushort)~(Bit(CutSite.RightElbow) | Bit(CutSite.RightWrist));
            else if ((mask & Bit(CutSite.RightElbow)) != 0) mask &= (ushort)~Bit(CutSite.RightWrist);

            if ((mask & Bit(CutSite.LeftHip)) != 0) mask &= (ushort)~Bit(CutSite.LeftKnee);
            if ((mask & Bit(CutSite.RightHip)) != 0) mask &= (ushort)~Bit(CutSite.RightKnee);

            if ((mask & Bit(CutSite.Neck)) != 0) mask &= unchecked((ushort)~MaskHeadBurst);
            return mask;
        }

        /// <summary>Decides which cuts occur on a kill, strictly from deterministic seed + wound info: the rules of the killing hit, and the
        /// parts hit again and again before it.</summary>
        public static ushort DecideForHost(SoldierController victim, in DamageInfo info, uint matchSeed, int victimId, int attackerId, double serverTime, out uint seed)
        {
            ushort mask = DecideByHit(victim, info, matchSeed, victimId, attackerId, serverTime, out seed);
            if (!DecisionEnabled || victim == null || LR2RunFlags.HasFlag("-lr2ForceCuts")) return mask;
            return NormalizeMask((ushort)(mask | WoundCuts(victim, info, seed)));
        }

        private static ushort DecideByHit(SoldierController victim, in DamageInfo info, uint matchSeed, int victimId, int attackerId, double serverTime, out uint seed)
        {
            seed = ComputeSeed(matchSeed, victimId, attackerId, (uint)Math.Max(0.0, Math.Round(serverTime * 1000.0)), info.point);
            if (!DecisionEnabled || victim == null) return 0;
            // picture test: -lr2ForceCuts 4,128,... gives each next dead soldier the next mask
            if (LR2RunFlags.HasFlag("-lr2ForceCuts"))
            {
                var masks = LR2RunFlags.Text("-lr2ForceCuts", "0").Split(',');
                return ushort.TryParse(masks[s_forced++ % masks.Length], out ushort forced) ? forced : (ushort)0;
            }

            var dice = new Dice(seed);
            ushort mask = 0;

            if (info.type == DamageType.Explosion)
            {
                bool great = IsGreatBlast(info.weaponName);
                float maxR = great ? GreatBlastMaxRange : BlastMaxRange;
                Vector3 blastPos = BlastOriginOf(info);
                float dist = Vector3.Distance(blastPos, victim.transform.position + Vector3.up * 0.9f);
                if (info.distance > 0.05f && info.distance < dist) dist = info.distance;
                if (dist > maxR) return 0;

                float close01 = 1f - Mathf.Clamp01(dist / maxR);
                float masterChance = Mathf.Min(0.78f, BlastBaseChance * Mathf.Lerp(0.35f, 1.35f, close01));
                if (dice.Next01() >= masterChance) return 0;

                float relH = blastPos.y - victim.transform.position.y;
                float sideDot = Vector3.Dot(blastPos - victim.transform.position, victim.transform.right);
                int blastSide = sideDot < -0.15f ? -1 : sideDot > 0.15f ? 1 : (dice.NextInt(2) == 0 ? -1 : 1);

                float waistRange = great ? BlastWaistMaxRange * 2.2f : BlastWaistMaxRange;
                if (dist <= waistRange && relH <= BlastFeetHeightMax && dice.Next01() < BlastWaistChance)
                {
                    mask |= Bit(CutSite.Waist);
                    if (dice.Next01() < BlastWaistExtraLimbChance)
                        mask |= Bit(blastSide < 0 ? (dice.Next01() < 0.45f ? CutSite.LeftHip : CutSite.LeftKnee)
                                                    : (dice.Next01() < 0.45f ? CutSite.RightHip : CutSite.RightKnee));
                    if (dice.Next01() < BlastHelmetChance) mask |= MaskHelmetOff;
                    return NormalizeMask(mask);
                }

                int wantCount = 1;
                float rc = dice.Next01();
                if (rc < BlastThreeLimbChance * (0.5f + close01)) wantCount = 3;
                else if (rc < BlastThreeLimbChance + BlastTwoLimbChance * (0.6f + 0.8f * close01)) wantCount = 2;

                // Chain mask prevents picking two cuts on the same limb (0:LA, 1:RA, 2:LL, 3:RL, 4:Head)
                bool low = relH < 0.85f;
                int usedChains = 0;
                for (int pick = 0; pick < wantCount; pick++)
                {
                    CutSite site = PickBlastSite(ref dice, blastSide, low, ref usedChains, pick == 0);
                    if ((int)site < 0) break;
                    mask |= Bit(site);
                }
                if (dice.Next01() < BlastHelmetChance) mask |= MaskHelmetOff;
                return NormalizeMask(mask);
            }

            if (info.type == DamageType.Bullet && IsStrongRifle(info.weaponName))
            {
                float dist = info.distance;
                if (dist <= 0.01f && info.attacker != null)
                    dist = Vector3.Distance(info.attacker.Position, info.point);
                if (dist > StrongRifleMaxRange) return 0;

                bool pb = dist <= StrongRiflePointBlank;
                if (info.zone == HitZone.Head || info.zone == HitZone.Neck)
                {
                    float chance = pb ? RifleHeadOpenPointBlankChance : RifleHeadOpenChance;
                    if (dice.Next01() < chance)
                        return (ushort)(MaskHeadBurst | MaskHelmetOff);
                    return 0;
                }
                if (info.zone == HitZone.Arm)
                {
                    float chance = pb ? RifleLimbPointBlankChance : RifleLimbSeverChance;
                    if (dice.Next01() >= chance) return 0;
                    return Bit(PickArmSite(victim, info.point, ref dice));
                }
                if (info.zone == HitZone.Leg)
                {
                    float chance = pb ? RifleLimbPointBlankChance : RifleLimbSeverChance;
                    if (dice.Next01() >= chance) return 0;
                    return Bit(PickLegSite(victim, info.point, ref dice));
                }
                return 0;
            }

            // Pistols, small rounds, melee/stab, falls, fire and suicide never dismember.
            return 0;
        }

        private static CutSite PickBlastSite(ref Dice dice, int blastSide, bool low, ref int usedChains, bool first)
        {
            // Order candidates toward the blast side first.
            int nearSide = first ? blastSide : (dice.Next01() < 0.72f ? blastSide : -blastSide);
            int tryCount = 0;
            while (tryCount < 10)
            {
                tryCount++;
                int side = tryCount <= 5 ? nearSide : -nearSide;
                bool left = side < 0;
                float r = dice.Next01();
                if (!first && (usedChains & (1 << 4)) == 0 && r < BlastNeckChance)
                {
                    usedChains |= 1 << 4;
                    return CutSite.Neck;
                }
                if (low)
                {
                    if (r < 0.62f)
                    {
                        int chainBit = left ? (1 << 2) : (1 << 3);
                        if ((usedChains & chainBit) == 0)
                        {
                            usedChains |= chainBit;
                            bool hip = dice.Next01() < 0.45f;
                            return left ? (hip ? CutSite.LeftHip : CutSite.LeftKnee) : (hip ? CutSite.RightHip : CutSite.RightKnee);
                        }
                    }
                    else
                    {
                        int chainBit = left ? (1 << 0) : (1 << 1);
                        if ((usedChains & chainBit) == 0)
                        {
                            usedChains |= chainBit;
                            float ra = dice.Next01();
                            if (left) return ra < 0.35f ? CutSite.LeftShoulder : ra < 0.75f ? CutSite.LeftElbow : CutSite.LeftWrist;
                            return ra < 0.35f ? CutSite.RightShoulder : ra < 0.75f ? CutSite.RightElbow : CutSite.RightWrist;
                        }
                    }
                }
                else
                {
                    if (r < 0.62f)
                    {
                        int chainBit = left ? (1 << 0) : (1 << 1);
                        if ((usedChains & chainBit) == 0)
                        {
                            usedChains |= chainBit;
                            float ra = dice.Next01();
                            if (left) return ra < 0.40f ? CutSite.LeftShoulder : ra < 0.78f ? CutSite.LeftElbow : CutSite.LeftWrist;
                            return ra < 0.40f ? CutSite.RightShoulder : ra < 0.78f ? CutSite.RightElbow : CutSite.RightWrist;
                        }
                    }
                    else
                    {
                        int chainBit = left ? (1 << 2) : (1 << 3);
                        if ((usedChains & chainBit) == 0)
                        {
                            usedChains |= chainBit;
                            bool hip = dice.Next01() < 0.35f;
                            return left ? (hip ? CutSite.LeftHip : CutSite.LeftKnee) : (hip ? CutSite.RightHip : CutSite.RightKnee);
                        }
                    }
                }
            }
            return (CutSite)(-1);
        }

        private static CutSite PickArmSite(SoldierController victim, Vector3 point, ref Dice dice)
        {
            var root = VisualRootOf(victim);
            bool left;
            bool wrist = false;
            if (root != null)
            {
                var rig = BuildRig(root);
                float dl = DistSqToArm(rig.lUpperArm, rig.lLowerArm, rig.lHand, point, out float dLHand, out float dLElbow);
                float dr = DistSqToArm(rig.rUpperArm, rig.rLowerArm, rig.rHand, point, out float dRHand, out float dRElbow);
                if (dl < dr)
                {
                    left = true;
                    wrist = dLHand < dLElbow * 1.15f;
                }
                else
                {
                    left = false;
                    wrist = dRHand < dRElbow * 1.15f;
                }
            }
            else
            {
                left = Vector3.Dot(point - victim.transform.position, victim.transform.right) < 0f;
                wrist = dice.Next01() < 0.45f;
            }
            if (left) return wrist ? CutSite.LeftWrist : CutSite.LeftElbow;
            return wrist ? CutSite.RightWrist : CutSite.RightElbow;
        }

        private static float DistSqToArm(Transform upper, Transform lower, Transform hand, Vector3 point, out float dHand, out float dElbow)
        {
            dHand = hand != null ? (hand.position - point).sqrMagnitude : 999f;
            dElbow = lower != null ? (lower.position - point).sqrMagnitude : 999f;
            float dUpper = upper != null ? (upper.position - point).sqrMagnitude : 999f;
            return Mathf.Min(dHand, Mathf.Min(dElbow, dUpper));
        }

        private static CutSite PickLegSite(SoldierController victim, Vector3 point, ref Dice dice)
        {
            var root = VisualRootOf(victim);
            bool left;
            if (root != null)
            {
                var rig = BuildRig(root);
                float dl = rig.lLowerLeg != null ? (rig.lLowerLeg.position - point).sqrMagnitude : 999f;
                float dr = rig.rLowerLeg != null ? (rig.rLowerLeg.position - point).sqrMagnitude : 999f;
                if (rig.lFoot != null) dl = Mathf.Min(dl, (rig.lFoot.position - point).sqrMagnitude);
                if (rig.rFoot != null) dr = Mathf.Min(dr, (rig.rFoot.position - point).sqrMagnitude);
                left = dl <= dr;
            }
            else
            {
                left = Vector3.Dot(point - victim.transform.position, victim.transform.right) < 0f;
            }
            return left ? CutSite.LeftKnee : CutSite.RightKnee;
        }

        // ------------------------------------------------------------------ network handoff
        public static void QueueNetDecision(SoldierController victim, ushort mask, uint seed)
        {
            if (victim == null) return;
            s_netDecisions[victim] = new NetDecision { mask = mask, seed = seed, frame = Time.frameCount };
        }

        private static bool TryConsumeNetDecision(SoldierController victim, out ushort mask, out uint seed)
        {
            mask = 0;
            seed = 0u;
            if (victim == null || !s_netDecisions.TryGetValue(victim, out var d)) return false;
            s_netDecisions.Remove(victim);
            if (Time.frameCount - d.frame > 2) return false;
            mask = d.mask;
            seed = d.seed;
            return true;
        }

        // ------------------------------------------------------------------ main lifecycle hooks
        public static void OnSoldierDied(SoldierController soldier, in DamageInfo info, SoldierRagdoll ragdoll, GameObject droppedWeapon)
        {
            if (!Enabled || soldier == null || TelemetryMatchReplayer.IsPlaying) return;

            ushort mask;
            uint seed;
            if (!TryConsumeNetDecision(soldier, out mask, out seed))
            {
                if (Health.NetClient) return; // client waits for host decision only
                int vid = soldier.Combatant != null && soldier.Combatant.NetId > 0
                    ? soldier.Combatant.NetId
                    : (int)(HashText(soldier.Combatant != null ? soldier.Combatant.DisplayName : soldier.name) & 0x7FFFFFFFu);
                int aid = info.attacker != null && info.attacker.NetId > 0
                    ? info.attacker.NetId
                    : (info.attacker != null ? (int)(HashText(info.attacker.DisplayName) & 0x7FFFFFFFu) : 0);
                mask = DecideForHost(soldier, info, s_offlineMatchSeed, vid, aid, Time.time, out seed);
            }

            if (mask == 0) return;
            Debug.Log($"[LR2] CUT {mask:x} seed {seed:x} {info.weaponName}, frame {Time.unscaledDeltaTime * 1000f:0} ms");

            if (GameEvents.WorldLogWanted)
            {
                Vector3 dir = info.direction.sqrMagnitude > 0.001f ? info.direction.normalized : Vector3.forward;
                GameEvents.RaiseWorldLog(new WorldLogEvent
                {
                    type = "DISMEMBER",
                    actor = info.attacker,
                    target = soldier.Combatant,
                    position = info.point,
                    size = info.force,
                    item = info.weaponName ?? "",
                    extra = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                        "mask={0:x};seed={1:x};type={2};dx={3:0.000};dy={4:0.000};dz={5:0.000}",
                        mask, seed, (int)info.type, dir.x, dir.y, dir.z)
                });
            }

            RecordForKillcam(soldier, mask, seed, info);

            if (!Active) return;
            ApplyLive(soldier, ragdoll, droppedWeapon, mask, seed, info, silent: false);
        }

        public static void ApplyReplay(SoldierController soldier, ushort mask, uint seed, Vector3 point, Vector3 dir, float force, DamageType type, string weaponName, bool silent)
        {
            if (!Active || soldier == null || mask == 0) return;
            var info = new DamageInfo
            {
                type = type,
                point = point,
                direction = dir.sqrMagnitude > 0.001f ? dir.normalized : Vector3.forward,
                force = force,
                weaponName = weaponName ?? "",
                distance = 0f
            };
            ApplyLive(soldier, soldier.GetComponent<SoldierRagdoll>(), soldier.DroppedWeapon, NormalizeMask(mask), seed, info, silent);
        }

        // ------------------------------------------------------------------ killcam ring buffer
        public static void RecordForKillcam(SoldierController victim, ushort mask, uint seed, in DamageInfo info)
        {
            if (victim == null || mask == 0) return;
            s_killcamLog[s_killcamWrite] = new KillcamEntry
            {
                valid = true,
                time = Time.time,
                victim = victim,
                mask = mask,
                seed = seed,
                point = info.point,
                dir = info.direction.sqrMagnitude > 0.001f ? info.direction.normalized : Vector3.forward,
                force = info.force,
                distance = info.distance,
                type = info.type,
                weaponName = info.weaponName ?? ""
            };
            s_killcamWrite = (s_killcamWrite + 1) % MaxKillcamLog;
        }

        public static void TryReplayKillcam(float sampleTime, float windowStart, ref int maskPlayed, Func<SoldierController, GameObject> resolvePuppet)
        {
            if (resolvePuppet != null) ReplayWounds(sampleTime, resolvePuppet);
            if (!Active || resolvePuppet == null) return;
            for (int i = 0; i < MaxKillcamLog; i++)
            {
                if (!s_killcamLog[i].valid) continue;
                int bit = 1 << i;
                if ((maskPlayed & bit) != 0) continue;
                float t = s_killcamLog[i].time;
                if (t < windowStart - 0.05f || t > sampleTime) continue;
                maskPlayed |= bit;
                var e = s_killcamLog[i];
                var puppet = resolvePuppet(e.victim);
                if (puppet == null) continue;
                var info = new DamageInfo
                {
                    type = e.type,
                    point = e.point,
                    direction = e.dir,
                    force = e.force,
                    distance = e.distance,
                    weaponName = e.weaponName
                };
                ApplyPuppet(puppet, e.mask, e.seed, info);
            }
        }
    }
}
