using System;
using System.Collections.Generic;
using LR2.Audio;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.FX
{
    /// <summary>
    /// Runtime piece spawning, 2-joint ragdoll limbs on <see cref="LR2Layers.Debris"/>, stump hiding,
    /// arterial blood pulses, rolling blood trails, floor pools, helmet pop, and killcam/respawn restore.
    /// </summary>
    public static partial class LR2Dismember
    {
        private const uint GroundMarkLayer = 1u << 8;
        private const int MaxPulses = 48;

        private struct HiddenBone
        {
            public Transform bone;
            public Vector3 scale;
        }

        private struct DisabledRagdollBone
        {
            public RagdollBone rb;
            public bool colEnabled;
            public bool detectCollisions, gravity;
            public float mass;
        }

        private struct StumpPulse
        {
            public bool active;
            public bool killcam;
            public SoldierController owner;
            public Transform anchor;
            public Vector3 localOutDir;
            public float nextAt;
            public int left;
            public int step;
            public bool major;
            public bool poolDue;
            public float poolAt;
            public float since, owed, nextSplat;
            public Dice dice;
        }

        private static readonly List<LR2SeveredLimb> s_livePieces = new List<LR2SeveredLimb>(MaxPieces + 2);
        private static readonly List<LR2SeveredLimb> s_kcPieces = new List<LR2SeveredLimb>(MaxPieces + 2);
        private static readonly List<SoldierDismemberState> s_liveStates = new List<SoldierDismemberState>(16);
        private static readonly StumpPulse[] s_pulses = new StumpPulse[MaxPulses];
        private static readonly MaterialPropertyBlock s_propBlock = new MaterialPropertyBlock();
        private static PhysicsMaterial s_limbTouch;
        private static PhysicsMaterial s_helmetTouch;
        private static LR2DismemberRunner s_runner;
        private static bool s_liveVisible = true;

        private static void ResetPieceStatics()
        {
            s_livePieces.Clear();
            s_kcPieces.Clear();
            s_liveStates.Clear();
            for (int i = 0; i < MaxPulses; i++) s_pulses[i] = default;
            s_limbTouch = null;
            s_helmetTouch = null;
            s_runner = null;
            s_liveVisible = true;
        }

        private static void EnsureRunner()
        {
            if (s_runner != null) return;
            var go = new GameObject("[LR2 Dismember]");
            s_runner = go.AddComponent<LR2DismemberRunner>();
        }

        private static PhysicsMaterial LimbPhysMat()
        {
            if (s_limbTouch == null)
                s_limbTouch = new PhysicsMaterial("[LR2 severed limb]")
                {
                    bounciness = 0.14f,
                    dynamicFriction = 0.68f,
                    staticFriction = 0.72f,
                    frictionCombine = PhysicsMaterialCombine.Average
                };
            return s_limbTouch;
        }

        private static PhysicsMaterial HelmetPhysMat()
        {
            if (s_helmetTouch == null)
                s_helmetTouch = new PhysicsMaterial("[LR2 helmet]")
                {
                    bounciness = 0.30f,
                    dynamicFriction = 0.50f,
                    staticFriction = 0.55f,
                    frictionCombine = PhysicsMaterialCombine.Average
                };
            return s_helmetTouch;
        }

        // ------------------------------------------------------------------ live apply & restore
        private static void ApplyLive(SoldierController soldier, SoldierRagdoll ragdoll, GameObject droppedWeapon, ushort mask, uint seed, in DamageInfo info, bool silent)
        {
            var root = VisualRootOf(soldier);
            if (root == null) return;
            var rig = BuildRig(root);
            if (rig.hips == null) return;

            mask = NormalizeMask(mask);
            if (mask == 0) return;

            var state = soldier.GetComponent<SoldierDismemberState>();
            if (state == null) state = soldier.gameObject.AddComponent<SoldierDismemberState>();
            if (state.mask != 0 || state.soak != null) Restore(soldier);
            state.mask = mask;
            if (!s_liveStates.Contains(state)) s_liveStates.Add(state);

            bool ownView = soldier.IsLocalPlayer;
            var dice = new Dice(seed);
            Vector3 blastPos = info.type == DamageType.Explosion ? BlastOriginOf(info) : info.point;
            bool armLost = false;
            bool anyPiece = false;

            EnsureRunner();
            if (state.soak != null && s_soaks.Contains(state.soak)) state.soak.Release();      // stabs and shots before it: the torn body gets its own picture
            state.soak = SoakBody(root, rig, mask, seed, killcam: false);    // first: the pieces copy what the body wears
            s_smrScratch.Clear();
            root.GetComponentsInChildren(true, s_smrScratch);
            Material uniformMat = FindUniformMaterial(s_smrScratch);
            for (int i = 0; i < s_smrScratch.Count; i++)
                if (IsSoldierBodySkin(s_smrScratch[i])) { EnsureCapMaterials(s_smrScratch[i]); break; }

            // Collect body skins for reuse in the loop.
            var skins = new SkinnedMeshRenderer[s_smrScratch.Count];
            int skinCount = 0;
            for (int i = 0; i < s_smrScratch.Count; i++)
                if (IsSoldierBodySkin(s_smrScratch[i])) skins[skinCount++] = s_smrScratch[i];
            s_smrScratch.Clear();

            for (int s = 0; s < CutSiteCount; s++)
            {
                var site = (CutSite)s;
                if (!HasCut(mask, site)) continue;
                var spec = Specs[s];
                Transform visBoneA = rig.Get(spec.segA);
                if (visBoneA == null) continue;
                Transform visBoneB = spec.segB != HumanBodyBones.LastBone ? rig.Get(spec.segB) : null;
                Transform parentBone = rig.Get(spec.parent) ?? visBoneA.parent;
                Vector3 outDir = OutwardDir(parentBone, visBoneA, rig, site);

                if (site <= CutSite.RightShoulder || site == CutSite.Waist) armLost = true;

                if (!silent)
                    SpawnCutPieces(soldier, skins, skinCount, rig, site, visBoneA, visBoneB, info, blastPos, ref dice, killcam: false);

                // Hide the bone on the dead soldier (zero breaks normals; use HiddenScale like LR2MagDrop).
                state.HideBone(visBoneA);
                if (site == CutSite.Neck && rig.headAlt != null) state.HideBone(rig.headAlt);
                state.HideRigidGearUnder(visBoneA);
                if (site == CutSite.Neck && rig.headAlt != null) state.HideRigidGearUnder(rig.headAlt);

                // Switch off the driver ragdoll bodies under this cut (keep local player's head chain alive for death cam).
                bool keepDriverForOwnEyes = ownView && (site == CutSite.Neck || site == CutSite.Waist);
                if (ragdoll != null && !keepDriverForOwnEyes)
                    DisableRagdollBranch(soldier, ragdoll, spec.segA, state);

                // Ragged stump cap on the corpse.
                bool hideCapInOwnEyes = ownView && (site == CutSite.Neck || site == CutSite.Waist);
                var cap = AttachStumpCap(parentBone, visBoneA.position, outDir, spec.cap, uniformMat, hideCapInOwnEyes);
                if (cap != null)
                {
                    state.caps.Add(cap);
                    if (!silent)
                    {
                        QueueStumpPulse(soldier, cap.transform, Vector3.up, spec.major, killcam: false);
                        Splatter(visBoneA.position, outDir, spec.major ? 18 : 11, dice.NextU());
                        SpawnGibs(soldier, skins, skinCount, rig, visBoneA.position, outDir, info, blastPos, spec.major ? 6 : 3, ref dice, killcam: false);
                    }
                }
                anyPiece = true;
            }

            if ((mask & MaskHeadBurst) != 0 && rig.head != null)
            {
                if (!silent) SpawnHeadBurst(soldier, skins, skinCount, rig, info, blastPos, ref dice, killcam: false);
                state.HideBone(rig.head);
                if (rig.headAlt != null) state.HideBone(rig.headAlt);
                state.HideRigidGearUnder(rig.head);
                if (rig.headAlt != null) state.HideRigidGearUnder(rig.headAlt);
                if (ragdoll != null && !ownView) DisableRagdollBranch(soldier, ragdoll, HumanBodyBones.Head, state);

                Transform neckParent = rig.neck != null ? rig.neck : rig.upperChest;
                Vector3 outDir = neckParent != null ? (rig.head.position - neckParent.position).normalized : Vector3.up;
                if (outDir.sqrMagnitude < 0.01f) outDir = Vector3.up;
                var cap = AttachStumpCap(neckParent != null ? neckParent : rig.head.parent, rig.head.position, outDir, CapKind.HeadBurst, uniformMat, ownView);
                if (cap != null)
                {
                    state.caps.Add(cap);
                    if (!silent)
                    {
                        QueueStumpPulse(soldier, cap.transform, Vector3.up, major: true, killcam: false);
                        Splatter(rig.head.position, outDir, 14, dice.NextU());
                        SpawnGibs(soldier, skins, skinCount, rig, rig.head.position, outDir, info, blastPos, 6, ref dice, killcam: false);
                    }
                }
                anyPiece = true;
            }

            if ((mask & MaskHelmetOff) != 0 && !silent)
                SpawnHelmetPop(soldier, skins, skinCount, rig, info, blastPos, ref dice, killcam: false);

            // Held rifle flies loose when the arm holding it or waist is severed.
            if (armLost && !silent && droppedWeapon != null && droppedWeapon.TryGetComponent<Rigidbody>(out var gunRb))
            {
                Vector3 push = info.type == DamageType.Explosion
                    ? (droppedWeapon.transform.position - blastPos).normalized * dice.Range(2.4f, 5.2f) + Vector3.up * dice.Range(1.4f, 3.0f)
                    : info.direction.normalized * dice.Range(1.8f, 3.4f) + Vector3.up * dice.Range(0.6f, 1.5f);
                gunRb.linearVelocity += push * LowThrow;
                gunRb.angularVelocity += new Vector3(dice.Range(-7f, 7f), dice.Range(-7f, 7f), dice.Range(-7f, 7f));
            }

            if (anyPiece && !silent) Dismembered++;
        }

        private static void ApplyPuppet(GameObject puppet, ushort mask, uint seed, in DamageInfo info)
        {
            if (puppet == null || mask == 0) return;
            var rig = BuildRig(puppet.transform);
            if (rig.hips == null) return;
            mask = NormalizeMask(mask);
            var dice = new Dice(seed);
            Vector3 blastPos = info.type == DamageType.Explosion ? BlastOriginOf(info) : info.point;

            EnsureRunner();
            SoakBody(puppet.transform, rig, mask, seed, killcam: true);
            s_smrScratch.Clear();
            puppet.GetComponentsInChildren(true, s_smrScratch);
            Material uniformMat = FindUniformMaterial(s_smrScratch);
            var skins = new SkinnedMeshRenderer[s_smrScratch.Count];
            int skinCount = 0;
            for (int i = 0; i < s_smrScratch.Count; i++)
                if (IsSoldierBodySkin(s_smrScratch[i])) { EnsureCapMaterials(s_smrScratch[i]); skins[skinCount++] = s_smrScratch[i]; }
            s_smrScratch.Clear();

            for (int s = 0; s < CutSiteCount; s++)
            {
                var site = (CutSite)s;
                if (!HasCut(mask, site)) continue;
                var spec = Specs[s];
                Transform visBoneA = rig.Get(spec.segA);
                if (visBoneA == null) continue;
                Transform visBoneB = spec.segB != HumanBodyBones.LastBone ? rig.Get(spec.segB) : null;
                Transform parentBone = rig.Get(spec.parent) ?? visBoneA.parent;
                Vector3 outDir = OutwardDir(parentBone, visBoneA, rig, site);

                SpawnCutPieces(null, skins, skinCount, rig, site, visBoneA, visBoneB, info, blastPos, ref dice, killcam: true);
                visBoneA.localScale *= HiddenScale;
                if (site == CutSite.Neck && rig.headAlt != null) rig.headAlt.localScale *= HiddenScale;
                HideRigidUnderDirect(visBoneA);
                if (site == CutSite.Neck && rig.headAlt != null) HideRigidUnderDirect(rig.headAlt);

                var cap = AttachStumpCap(parentBone, visBoneA.position, outDir, spec.cap, uniformMat, shadowsOnly: false);
                if (cap != null) QueueStumpPulse(null, cap.transform, Vector3.up, spec.major, killcam: true);
                SpawnGibs(null, skins, skinCount, rig, visBoneA.position, outDir, info, blastPos, spec.major ? 6 : 3, ref dice, killcam: true);
            }

            if ((mask & MaskHeadBurst) != 0 && rig.head != null)
            {
                SpawnHeadBurst(null, skins, skinCount, rig, info, blastPos, ref dice, killcam: true);
                rig.head.localScale *= HiddenScale;
                if (rig.headAlt != null) rig.headAlt.localScale *= HiddenScale;
                HideRigidUnderDirect(rig.head);
                if (rig.headAlt != null) HideRigidUnderDirect(rig.headAlt);
                Transform neckParent = rig.neck != null ? rig.neck : rig.upperChest;
                Vector3 outDir = neckParent != null ? (rig.head.position - neckParent.position).normalized : Vector3.up;
                if (outDir.sqrMagnitude < 0.01f) outDir = Vector3.up;
                var cap = AttachStumpCap(neckParent != null ? neckParent : rig.head.parent, rig.head.position, outDir, CapKind.HeadBurst, uniformMat, shadowsOnly: false);
                if (cap != null) QueueStumpPulse(null, cap.transform, Vector3.up, major: true, killcam: true);
            }

            if ((mask & MaskHelmetOff) != 0)
                SpawnHelmetPop(null, skins, skinCount, rig, info, blastPos, ref dice, killcam: true);
        }

        private static void HideRigidUnderDirect(Transform bone)
        {
            if (bone == null) return;
            foreach (var r in bone.GetComponentsInChildren<MeshRenderer>(false))
            {
                if (r == null || r.name.StartsWith("Mark ", StringComparison.Ordinal)) continue;
                r.enabled = false;
            }
        }

        private static Vector3 OutwardDir(Transform parent, Transform cut, BoneRig rig, CutSite site)
        {
            if (site == CutSite.Waist && rig.hips != null && rig.spine != null)
            {
                Vector3 d = rig.spine.position - rig.hips.position;
                if (d.sqrMagnitude > 1e-4f) return d.normalized;
            }
            if (parent != null && cut != null)
            {
                Vector3 d = cut.position - parent.position;
                if (d.sqrMagnitude > 1e-4f) return d.normalized;
            }
            return Vector3.up;
        }

        private static void DisableRagdollBranch(SoldierController soldier, SoldierRagdoll ragdoll, HumanBodyBones cutBone, SoldierDismemberState state)
        {
            var anim = soldier.Animator;
            Transform drvBone = anim != null ? LR2Bones.Get(anim, cutBone) : null;
            if (drvBone == null) return;
            var bones = ragdoll.Bones;
            for (int i = 0; i < bones.Count; i++)
            {
                var b = bones[i];
                if (b == null || b.body == null) continue;
                if (b.body.transform != drvBone && !b.body.transform.IsChildOf(drvBone)) continue;
                state.disabledBones.Add(new DisabledRagdollBone
                {
                    rb = b,
                    colEnabled = b.collider != null && b.collider.enabled,
                    detectCollisions = b.body.detectCollisions,
                    gravity = b.body.useGravity,
                    mass = b.body.mass
                });
                if (b.collider != null) b.collider.enabled = false;
                b.body.detectCollisions = false;
                // Not kinematic: a kinematic part is moved by its parent bone and pulls that parent by its joint, which pumped the rest of
                // the body into the air seconds later. Nearly without weight, it follows the body and pushes nothing.
                b.body.useGravity = false;
                b.body.mass = Mathf.Max(0.02f, b.body.mass * 0.04f);
            }
        }

        // ------------------------------------------------------------------ spawning severed pieces
        private static void SpawnCutPieces(
            SoldierController owner, SkinnedMeshRenderer[] skins, int skinCount, BoneRig rig,
            CutSite site, Transform visBoneA, Transform visBoneB, in DamageInfo info, Vector3 blastPos, ref Dice dice, bool killcam)
        {
            var spec = Specs[(int)site];
            Material uniformMat = FindUniformMaterial(skins, skinCount);

            GameObject rootA = new GameObject("[LR2 severed limb]") { layer = LR2Layers.Debris };
            rootA.transform.SetPositionAndRotation(visBoneA.position, visBoneA.rotation);
            GameObject rootB = null;
            if (visBoneB != null)
            {
                rootB = new GameObject("[LR2 severed limb part]") { layer = LR2Layers.Debris };
                rootB.transform.SetPositionAndRotation(visBoneB.position, visBoneB.rotation);
            }

            Bounds boundsA = default, boundsB = default;
            bool hasA = false, hasB = false;

            for (int i = 0; i < skinCount; i++)
            {
                var smr = skins[i];
                if (smr == null || !smr.enabled) continue;
                var cut = GetOrCut(smr, rig, site);
                if (cut == null) continue;

                if (cut.segA != null)
                {
                    AddSegmentVisual(rootA.transform, cut.segA, smr);
                    Encapsulate(ref boundsA, ref hasA, cut.segA.bounds);
                }
                if (rootB != null && cut.segB != null)
                {
                    AddSegmentVisual(rootB.transform, cut.segB, smr);
                    Encapsulate(ref boundsB, ref hasB, cut.segB.bounds);
                }
            }

            // Copy any rigid gear (pouches, pads, watches, boots) that hangs on the severed bones.
            CopyRigidGear(visBoneA, visBoneB, rootA.transform, ref boundsA, ref hasA);
            // B430: the space helmet hangs on the head mesh's own head bone and leaves with the head
            if (site == CutSite.Neck && rig.headAlt != null && rig.headAlt != visBoneA && !rig.headAlt.IsChildOf(visBoneA))
                CopyRigidGear(rig.headAlt, null, rootA.transform, ref boundsA, ref hasA);
            if (rootB != null) CopyRigidGear(visBoneB, null, rootB.transform, ref boundsB, ref hasB);

            if (!hasA)
            {
                UnityEngine.Object.Destroy(rootA);
                if (rootB != null) UnityEngine.Object.Destroy(rootB);
                return;
            }

            // Ragged stump cap facing back toward the body on the proximal end of segment A.
            Vector3 parentWorld = rig.Get(spec.parent) != null ? rig.Get(spec.parent).position : visBoneA.position - Vector3.up * 0.2f;
            Vector3 backDir = (parentWorld - visBoneA.position).normalized;
            if (backDir.sqrMagnitude < 0.01f) backDir = Vector3.down;
            AttachStumpCap(rootA.transform, visBoneA.position, backDir, spec.cap, uniformMat, shadowsOnly: false);

            var colA = AddLimbCollider(rootA, boundsA);
            var rbA = ConfigureLimbBody(rootA, spec.massA);
            Vector3 velA = ComputeLaunchVelocity(visBoneA.position, info, blastPos, spec.massA, ref dice);
            rbA.linearVelocity = velA;
            rbA.angularVelocity = new Vector3(dice.Range(-10f, 10f), dice.Range(-10f, 10f), dice.Range(-10f, 10f));

            if (rootB != null && hasB)
            {
                var colB = AddLimbCollider(rootB, boundsB);
                var rbB = ConfigureLimbBody(rootB, Mathf.Max(0.5f, spec.massB));
                rbB.linearVelocity = velA * dice.Range(0.85f, 1.15f);
                rbB.angularVelocity = rbA.angularVelocity * 0.8f;

                var joint = rootB.AddComponent<CharacterJoint>();
                joint.connectedBody = rbA;
                joint.anchor = Vector3.zero;
                joint.autoConfigureConnectedAnchor = true;
                joint.enableProjection = true;
                joint.lowTwistLimit = new SoftJointLimit { limit = -20f };
                joint.highTwistLimit = new SoftJointLimit { limit = 75f };
                joint.swing1Limit = new SoftJointLimit { limit = 55f };
                joint.swing2Limit = new SoftJointLimit { limit = 35f };
                Physics.IgnoreCollision(colA, colB, true);
            }
            else if (rootB != null)
            {
                UnityEngine.Object.Destroy(rootB);
                rootB = null;
            }

            RegisterPiece(rootA, rootB, owner, rbA, isHelmet: false, poolScale: spec.cap == CapKind.Waist ? 0.95f : 0.50f, dice.NextU(), killcam);
        }

        private static void SpawnHeadBurst(
            SoldierController owner, SkinnedMeshRenderer[] skins, int skinCount, BoneRig rig,
            in DamageInfo info, Vector3 blastPos, ref Dice dice, bool killcam)
        {
            Transform head = rig.headAlt != null ? rig.headAlt : rig.head;
            if (head == null) return;
            SegmentMesh[] chunks = null;
            for (int i = 0; i < skinCount && chunks == null; i++)
                if (skins[i] != null) chunks = GetOrCutHeadChunks(skins[i], rig);
            if (chunks == null) return;

            for (int k = 0; k < chunks.Length; k++)
            {
                var go = new GameObject("[LR2 head fragment]") { layer = LR2Layers.Debris };
                Vector3 off = new Vector3(dice.Range(-0.06f, 0.06f), dice.Range(0.02f, 0.12f), dice.Range(-0.06f, 0.06f));
                go.transform.SetPositionAndRotation(head.position + off, head.rotation);
                go.AddComponent<MeshFilter>().sharedMesh = chunks[k].mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = (k == 0 && s_boneMat != null) ? s_boneMat : (s_fleshMat != null ? s_fleshMat : FindUniformMaterial(skins, skinCount));
                mr.shadowCastingMode = ShadowCastingMode.On;
                mr.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
                mr.motionVectorGenerationMode = MotionVectorGenerationMode.Object;
                mr.renderingLayerMask &= ~GroundMarkLayer;

                var col = go.AddComponent<BoxCollider>();
                col.size = Vector3.one * 0.065f;
                col.sharedMaterial = LimbPhysMat();
                var rb = ConfigureLimbBody(go, 0.55f);
                Vector3 spread = new Vector3(dice.Range(-2.5f, 2.5f), dice.Range(1.2f, 3.6f), dice.Range(-2.5f, 2.5f));
                rb.linearVelocity = ComputeLaunchVelocity(head.position, info, blastPos, 0.9f, ref dice) * 0.8f + spread * LowThrow;
                rb.angularVelocity = new Vector3(dice.Range(-14f, 14f), dice.Range(-14f, 14f), dice.Range(-14f, 14f));

                RegisterPiece(go, null, owner, rb, isHelmet: false, poolScale: 0.38f, dice.NextU(), killcam);
            }
        }

        /// <summary>Blood thrown on the floor and the walls round a fresh cut.</summary>
        private static void Splatter(Vector3 from, Vector3 outDir, int count, uint seed)
        {
            if (ReducedBlood) return;
            var dice = new Dice(seed);
            int marks = 0;
            for (int i = 0; i < count; i++)
            {
                Vector3 d = outDir * dice.Range(0f, 1f) + new Vector3(dice.Range(-1f, 1f), dice.Range(-1.9f, 0.1f), dice.Range(-1f, 1f));
                if (d.sqrMagnitude < 0.01f || !Physics.Raycast(from, d.normalized, out var hit, 3.2f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
                float near = 1f - Mathf.Clamp01(hit.distance / 3.2f);
                ImpactSystem.SpawnBloodDropDecal(hit.point, hit.normal, dice.Range(0.40f, 0.75f) + near * dice.Range(0.1f, 0.55f), hit.transform);
                marks++;
            }
            ImpactSystem.SpawnBloodPulse(from, outDir, LR2HitFx.Plumes ? 1.6f : 1.25f);
            ImpactSystem.EmitBloodJet(from, (outDir + Vector3.up * 0.4f).normalized, 3.8f, 170);
            Debug.Log($"[LR2] CUT blood: {marks} of {count} marks, at {from}, {ImpactSystem.JetsState()}");
        }

        /// <summary>Small torn pieces of flesh and bone out of a cut.</summary>
        private static void SpawnGibs(SoldierController owner, SkinnedMeshRenderer[] skins, int skinCount, BoneRig rig, Vector3 at, Vector3 outDir,
            in DamageInfo info, Vector3 blastPos, int count, ref Dice dice, bool killcam)
        {
            if (ReducedBlood || s_fleshMat == null) return;
            SegmentMesh[] chunks = null;
            for (int i = 0; i < skinCount && chunks == null; i++)
                if (skins[i] != null) chunks = GetOrCutHeadChunks(skins[i], rig);
            if (chunks == null) return;
            Vector3 push = ComputeLaunchVelocity(at, info, blastPos, 0.6f, ref dice) * 0.45f;
            for (int k = 0; k < count; k++)
            {
                float size = dice.Range(0.28f, 0.75f);
                var go = new GameObject("[LR2 torn flesh]") { layer = LR2Layers.Debris };
                go.transform.SetPositionAndRotation(at + outDir * 0.05f + new Vector3(dice.Range(-0.05f, 0.05f), dice.Range(-0.03f, 0.06f), dice.Range(-0.05f, 0.05f)),
                    Quaternion.Euler(dice.Range(0f, 360f), dice.Range(0f, 360f), dice.Range(0f, 360f)));
                go.transform.localScale = new Vector3(size, size * dice.Range(0.5f, 1f), size * dice.Range(0.8f, 1.5f));
                go.AddComponent<MeshFilter>().sharedMesh = chunks[dice.NextInt(chunks.Length)].mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = k == 0 && s_boneMat != null ? s_boneMat : s_fleshMat;
                mr.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
                mr.motionVectorGenerationMode = MotionVectorGenerationMode.Object;
                mr.renderingLayerMask &= ~GroundMarkLayer;
                var col = go.AddComponent<BoxCollider>();
                col.size = Vector3.one * 0.06f;
                col.sharedMaterial = LimbPhysMat();
                var rb = ConfigureLimbBody(go, 0.35f);
                rb.linearVelocity = push + (outDir * dice.Range(0.6f, 2.6f) + new Vector3(dice.Range(-1.6f, 1.6f), dice.Range(0.4f, 2.6f), dice.Range(-1.6f, 1.6f))) * LowThrow;
                rb.angularVelocity = new Vector3(dice.Range(-14f, 14f), dice.Range(-14f, 14f), dice.Range(-14f, 14f));
                RegisterPiece(go, null, owner, rb, isHelmet: false, poolScale: 0f, dice.NextU(), killcam);
            }
        }

        private static void SpawnHelmetPop(
            SoldierController owner, SkinnedMeshRenderer[] skins, int skinCount, BoneRig rig,
            in DamageInfo info, Vector3 blastPos, ref Dice dice, bool killcam)
        {
            Transform head = rig.headAlt != null ? rig.headAlt : rig.head;
            if (head == null || !LR2.Core.LR2World.Breathable) return;     // a space helmet stays on; its glass cracks instead
            SegmentMesh helm = null;
            SkinnedMeshRenderer helmSmr = null;
            for (int i = 0; i < skinCount && helm == null; i++)
            {
                if (skins[i] == null) continue;
                var candidate = GetOrCutHelmet(skins[i], rig);
                if (candidate != null) { helm = candidate; helmSmr = skins[i]; }
            }
            if (helm == null || helmSmr == null) return;

            var go = new GameObject("[LR2 helmet]") { layer = LR2Layers.Debris };
            go.transform.SetPositionAndRotation(head.position + Vector3.up * 0.06f, head.rotation);
            AddSegmentVisual(go.transform, helm, helmSmr);
            var col = AddLimbCollider(go, helm.bounds);
            col.sharedMaterial = HelmetPhysMat();
            var rb = ConfigureLimbBody(go, 1.3f);
            Vector3 away = info.type == DamageType.Explosion
                ? (head.position - blastPos).normalized * dice.Range(3.5f, 7.5f)
                : info.direction.normalized * dice.Range(2.5f, 5.2f);
            rb.linearVelocity = away + Vector3.up * dice.Range(3.2f, 5.8f);
            rb.angularVelocity = new Vector3(dice.Range(-15f, 15f), dice.Range(-12f, 12f), dice.Range(-15f, 15f));

            RegisterPiece(go, null, owner, rb, isHelmet: true, poolScale: 0f, dice.NextU(), killcam);
        }

        private static Vector3 ComputeLaunchVelocity(Vector3 piecePos, in DamageInfo info, Vector3 blastPos, float mass, ref Dice dice)
        {
            float massScale = Mathf.Clamp(2.2f / Mathf.Max(0.8f, mass), 0.55f, 1.45f);
            if (info.type == DamageType.Explosion)
            {
                Vector3 away = piecePos - blastPos;
                away.y = 0f;
                if (away.sqrMagnitude < 0.01f) away = new Vector3(dice.Range(-1f, 1f), 0f, dice.Range(-1f, 1f));
                away.Normalize();
                float speed = dice.Range(5.5f, 11.5f) * massScale;
                return (away * speed + Vector3.up * dice.Range(2.0f, 4.6f) * Mathf.Min(1.25f, massScale)) * LowThrow;
            }
            Vector3 dir = info.direction.sqrMagnitude > 0.001f ? info.direction.normalized : Vector3.forward;
            Vector3 side = Vector3.Cross(Vector3.up, dir);
            return (dir * dice.Range(3.2f, 6.2f) * Mathf.Min(1.2f, massScale)
                 + side * dice.Range(-1.1f, 1.1f)
                 + Vector3.up * dice.Range(0.9f, 2.2f)) * LowThrow;
        }

        private static BoxCollider AddLimbCollider(GameObject go, Bounds b)
        {
            var box = go.AddComponent<BoxCollider>();
            box.center = b.center;
            box.size = new Vector3(
                Mathf.Max(Mathf.Abs(b.size.x), 0.06f),
                Mathf.Max(Mathf.Abs(b.size.y), 0.06f),
                Mathf.Max(Mathf.Abs(b.size.z), 0.06f));
            box.sharedMaterial = LimbPhysMat();
            return box;
        }

        private static Rigidbody ConfigureLimbBody(GameObject go, float mass)
        {
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = Mathf.Max(0.35f, mass);
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            rb.maxAngularVelocity = 22f;
            rb.maxDepenetrationVelocity = 2.0f;
            return rb;
        }

        private static void AddSegmentVisual(Transform parent, SegmentMesh seg, SkinnedMeshRenderer like)
        {
            var part = new GameObject("part") { layer = LR2Layers.Debris };
            part.transform.SetParent(parent, false);
            part.AddComponent<MeshFilter>().sharedMesh = seg.mesh;
            var mr = part.AddComponent<MeshRenderer>();
            var all = like.sharedMaterials;
            if (seg.subs != null && all != null && all.Length > 0)
            {
                var mine = new Material[seg.subs.Length];
                for (int i = 0; i < seg.subs.Length; i++)
                    mine[i] = all[Mathf.Min(seg.subs[i], all.Length - 1)];
                mr.sharedMaterials = mine;
            }
            else if (all != null) mr.sharedMaterials = all;

            if (like.HasPropertyBlock()) { like.GetPropertyBlock(s_propBlock); mr.SetPropertyBlock(s_propBlock); }
            mr.renderingLayerMask = like.renderingLayerMask & ~GroundMarkLayer;
            mr.shadowCastingMode = ShadowCastingMode.On;
            mr.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
            mr.motionVectorGenerationMode = MotionVectorGenerationMode.Object;
        }

        private static void CopyRigidGear(Transform rootBone, Transform stopBefore, Transform targetRoot, ref Bounds bounds, ref bool hasBounds)
        {
            if (rootBone == null) return;
            foreach (var src in rootBone.GetComponentsInChildren<MeshRenderer>(false))
            {
                if (src == null || !src.enabled || src.name.StartsWith("Mark ", StringComparison.Ordinal)) continue;
                if (stopBefore != null && (src.transform == stopBefore || src.transform.IsChildOf(stopBefore))) continue;
                if (!src.TryGetComponent<MeshFilter>(out var mf) || mf.sharedMesh == null) continue;
                var copy = new GameObject(src.name) { layer = LR2Layers.Debris };
                copy.transform.SetParent(targetRoot, false);
                copy.transform.SetPositionAndRotation(src.transform.position, src.transform.rotation);
                copy.transform.localScale = src.transform.lossyScale;
                copy.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                var mr = copy.AddComponent<MeshRenderer>();
                mr.sharedMaterials = src.sharedMaterials;
                mr.renderingLayerMask = src.renderingLayerMask & ~GroundMarkLayer;
                mr.shadowCastingMode = ShadowCastingMode.On;
                mr.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
                mr.motionVectorGenerationMode = MotionVectorGenerationMode.Object;
                // B430: the suit's parts sit well off their bone (the helmet above the head): their bounds as seen from the piece
                var seen = mf.sharedMesh.bounds;
                if (src.name.StartsWith("Suit ", StringComparison.Ordinal)) seen = Seen(targetRoot.worldToLocalMatrix * copy.transform.localToWorldMatrix, seen);
                Encapsulate(ref bounds, ref hasBounds, seen);
            }
        }

        private static Bounds Seen(Matrix4x4 m, Bounds b)
        {
            var o = new Bounds(m.MultiplyPoint3x4(b.center), Vector3.zero);
            for (int i = 0; i < 8; i++)
                o.Encapsulate(m.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1))));
            return o;
        }

        // B430: in low gravity the same throw carries a piece six times as far. Less speed: the arcs stay long and slow (about a sixth
        // farther than on Earth), not across the whole map. Exactly 1 on Earth.
        private static float LowThrow => LR2World.IsEarthDefault ? 1f : Mathf.Pow(Mathf.Min(1f, LR2World.GravityScale), 0.45f);

        private static GameObject AttachStumpCap(Transform parent, Vector3 worldPos, Vector3 outDir, CapKind kind, Material uniformMat, bool shadowsOnly)
        {
            if (parent == null) return null;
            var mesh = GetCapMesh(kind);
            if (mesh == null) return null;

            var go = new GameObject("[LR2 stump cap]") { layer = LR2Layers.Debris };
            go.transform.SetPositionAndRotation(worldPos, Quaternion.FromToRotation(Vector3.up, outDir.normalized));
            go.transform.SetParent(parent, true);
            go.transform.localScale = Vector3.one / Mathf.Max(0.001f, Mathf.Abs(parent.lossyScale.x));

            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            Material cloth = s_shredMat != null ? s_shredMat : uniformMat != null ? uniformMat : s_fleshMat;
            Material flesh = s_fleshMat != null ? s_fleshMat : cloth;
            Material bone = s_boneMat != null ? s_boneMat : flesh;
            mr.sharedMaterials = new[] { cloth, flesh, bone };
            mr.shadowCastingMode = shadowsOnly ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
            mr.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
            mr.motionVectorGenerationMode = MotionVectorGenerationMode.Object;
            mr.renderingLayerMask &= ~GroundMarkLayer;
            return go;
        }

        private static Material FindUniformMaterial(List<SkinnedMeshRenderer> list)
        {
            Material fallback = null;
            for (int i = 0; i < list.Count; i++)
            {
                var r = list[i];
                if (!IsSoldierBodySkin(r)) continue;
                var mats = r.sharedMaterials;
                for (int m = 0; m < mats.Length; m++)
                {
                    if (mats[m] == null) continue;
                    if (fallback == null) fallback = mats[m];
                    string n = mats[m].name;
                    if (n.IndexOf("body", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("uniform", StringComparison.OrdinalIgnoreCase) >= 0)
                        return mats[m];
                }
            }
            return fallback;
        }

        private static Material FindUniformMaterial(SkinnedMeshRenderer[] list, int count)
        {
            Material fallback = null;
            for (int i = 0; i < count; i++)
            {
                var r = list[i];
                if (r == null) continue;
                var mats = r.sharedMaterials;
                for (int m = 0; m < mats.Length; m++)
                {
                    if (mats[m] == null) continue;
                    if (fallback == null) fallback = mats[m];
                    string n = mats[m].name;
                    if (n.IndexOf("body", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("uniform", StringComparison.OrdinalIgnoreCase) >= 0)
                        return mats[m];
                }
            }
            return fallback;
        }

        private static void Encapsulate(ref Bounds target, ref bool has, Bounds add)
        {
            if (!has) { target = add; has = true; }
            else target.Encapsulate(add);
        }

        // ------------------------------------------------------------------ piece registry & limits
        private static void RegisterPiece(GameObject rootA, GameObject rootB, SoldierController owner, Rigidbody rb, bool isHelmet, float poolScale, uint diceState, bool killcam)
        {
            var list = killcam ? s_kcPieces : s_livePieces;
            while (list.Count >= MaxPieces)
            {
                var oldest = list[0];
                list.RemoveAt(0);
                if (oldest != null) oldest.DestroyNow();
            }

            var piece = rootA.AddComponent<LR2SeveredLimb>();
            piece.Init(owner, rootB, rb, isHelmet, poolScale, diceState, killcam);
            if (!killcam && !s_liveVisible) piece.SetVisible(false);
            list.Add(piece);
        }

        private static void QueueStumpPulse(SoldierController owner, Transform anchor, Vector3 localOutDir, bool major, bool killcam)
        {
            for (int i = 0; i < MaxPulses; i++)
            {
                if (s_pulses[i].active) continue;
                s_pulses[i] = new StumpPulse
                {
                    active = true,
                    killcam = killcam,
                    owner = owner,
                    anchor = anchor,
                    localOutDir = localOutDir,
                    nextAt = Time.time + 0.03f,
                    since = Time.time,
                    dice = new Dice(Mix((uint)i + 1u, (uint)(Time.frameCount * 31))),
                    left = LR2HitFx.Plumes ? major ? 8 : 5 : major ? 3 : 2,
                    step = 0,
                    major = major,
                    poolDue = !killcam && LR2RealFx.Blood,
                    poolAt = Time.time + 0.7f
                };
                return;
            }
        }

        // ------------------------------------------------------------------ restore / killcam / cleanup API
        public static void Restore(SoldierController soldier)
        {
            if (soldier == null) return;
            var state = soldier.GetComponent<SoldierDismemberState>();
            if (state != null)
            {
                state.RestoreAll();
                s_liveStates.Remove(state);
            }
            for (int i = s_livePieces.Count - 1; i >= 0; i--)
            {
                var p = s_livePieces[i];
                if (p == null) { s_livePieces.RemoveAt(i); continue; }
                if (p.owner == soldier) { s_livePieces.RemoveAt(i); p.DestroyNow(); }
            }
            for (int i = 0; i < MaxPulses; i++)
                if (s_pulses[i].active && !s_pulses[i].killcam && s_pulses[i].owner == soldier)
                    s_pulses[i].active = false;
        }

        /// <summary>Torn bodies are made whole; a living man's stains stay unless <paramref name="all"/> (GORE: BLOOD keeps them).</summary>
        private static void RestoreAllLive(bool all)
        {
            for (int i = s_liveStates.Count - 1; i >= 0; i--)
            {
                var state = s_liveStates[i];
                if (state != null && !all && state.mask == 0) continue;
                if (state != null) state.RestoreAll();
                s_liveStates.RemoveAt(i);
            }
        }

        private static void ReleaseLivingSoaks()
        {
            for (int i = s_soaks.Count - 1; i >= 0; i--) if (s_soaks[i].living) s_soaks[i].Release();
        }

        public static void ClearAllLoose()
        {
            for (int i = s_livePieces.Count - 1; i >= 0; i--)
                if (s_livePieces[i] != null) s_livePieces[i].DestroyNow();
            s_livePieces.Clear();
            ClearKillcam();
            for (int i = 0; i < MaxPulses; i++) s_pulses[i].active = false;
        }

        public static void ClearKillcam()
        {
            for (int i = s_kcPieces.Count - 1; i >= 0; i--)
                if (s_kcPieces[i] != null) s_kcPieces[i].DestroyNow();
            s_kcPieces.Clear();
            ReleaseKillcamSoaks();
            for (int i = 0; i < MaxPulses; i++)
                if (s_pulses[i].active && s_pulses[i].killcam)
                    s_pulses[i].active = false;
        }

        public static void SetLiveVisible(bool visible)
        {
            s_liveVisible = visible;
            for (int i = s_livePieces.Count - 1; i >= 0; i--)
            {
                var p = s_livePieces[i];
                if (p == null) { s_livePieces.RemoveAt(i); continue; }
                p.SetVisible(visible);
            }
            for (int i = 0; i < s_liveStates.Count; i++)
                if (s_liveStates[i] != null) s_liveStates[i].SetCapsVisible(visible);
        }

        /// <summary>Temporarily restores severed visual bones and hides live stump caps around KillcamDirector's Instantiate.</summary>
        public static void BeginIntactCopy(SoldierController soldier)
        {
            if (soldier == null) return;
            var state = soldier.GetComponent<SoldierDismemberState>();
            if (state != null && (state.mask != 0 || state.soak != null)) state.SetIntactVisualTemporary(true);
        }

        public static void EndIntactCopy(SoldierController soldier)
        {
            if (soldier == null) return;
            var state = soldier.GetComponent<SoldierDismemberState>();
            if (state != null && (state.mask != 0 || state.soak != null)) state.SetIntactVisualTemporary(false);
        }

        // ------------------------------------------------------------------ components
        private sealed class SoldierDismemberState : MonoBehaviour
        {
            public ushort mask;
            public SoakSet soak;
            public readonly List<HiddenBone> hiddenBones = new List<HiddenBone>(4);
            public readonly List<MeshRenderer> hiddenGear = new List<MeshRenderer>(4);
            public readonly List<DisabledRagdollBone> disabledBones = new List<DisabledRagdollBone>(4);
            public readonly List<GameObject> caps = new List<GameObject>(4);

            public void HideBone(Transform bone)
            {
                if (bone == null) return;
                hiddenBones.Add(new HiddenBone { bone = bone, scale = bone.localScale });
                bone.localScale = bone.localScale * HiddenScale;
            }

            public void HideRigidGearUnder(Transform bone)
            {
                if (bone == null) return;
                foreach (var r in bone.GetComponentsInChildren<MeshRenderer>(false))
                {
                    if (r == null || !r.enabled || r.name.StartsWith("Mark ", StringComparison.Ordinal)) continue;
                    r.enabled = false;
                    hiddenGear.Add(r);
                }
            }

            public void SetIntactVisualTemporary(bool intact)
            {
                soak?.Wear(!intact);
                for (int i = 0; i < hiddenBones.Count; i++)
                {
                    var h = hiddenBones[i];
                    if (h.bone != null) h.bone.localScale = intact ? h.scale : h.scale * HiddenScale;
                }
                for (int i = 0; i < hiddenGear.Count; i++)
                    if (hiddenGear[i] != null) hiddenGear[i].enabled = intact;
                for (int i = 0; i < caps.Count; i++)
                    if (caps[i] != null) caps[i].SetActive(!intact);
            }

            public void SetCapsVisible(bool visible)
            {
                for (int i = 0; i < caps.Count; i++)
                    if (caps[i] != null) caps[i].SetActive(visible);
            }

            public void RestoreAll()
            {
                soak?.Release();
                soak = null;
                for (int i = 0; i < hiddenBones.Count; i++)
                    if (hiddenBones[i].bone != null) hiddenBones[i].bone.localScale = hiddenBones[i].scale;
                hiddenBones.Clear();

                for (int i = 0; i < hiddenGear.Count; i++)
                    if (hiddenGear[i] != null) hiddenGear[i].enabled = true;
                hiddenGear.Clear();

                for (int i = 0; i < disabledBones.Count; i++)
                {
                    var d = disabledBones[i];
                    if (d.rb == null || d.rb.body == null) continue;
                    d.rb.body.detectCollisions = d.detectCollisions;
                    d.rb.body.useGravity = d.gravity;
                    d.rb.body.mass = d.mass;
                    if (d.rb.collider != null) d.rb.collider.enabled = d.colEnabled;
                }
                disabledBones.Clear();

                for (int i = 0; i < caps.Count; i++)
                    if (caps[i] != null) Destroy(caps[i]);
                caps.Clear();

                mask = 0;
            }
        }

        private sealed class LR2DismemberRunner : MonoBehaviour
        {
            private void Update()
            {
                float now = Time.time;
                HealWounds();
                // one picture a frame; each kind goes first every other frame, so a fight full of fresh wounds starves neither
                if ((Time.frameCount & 1) == 0) { if (!TickSoaks(now)) TickWounds(now); }
                else if (!TickWounds(now)) TickSoaks(now);

                for (int i = 0; i < MaxPulses; i++)
                {
                    ref var p = ref s_pulses[i];
                    if (!p.active) continue;
                    if (p.anchor == null || !p.anchor.gameObject.activeInHierarchy) { p.active = false; continue; }

                    if (p.poolDue && now >= p.poolAt)
                    {
                        p.poolDue = false;
                        LR2BloodStains.LayPoolAt(p.anchor.position, p.major ? 2.3f : 1.6f);
                    }
                    if (p.left > 0 && now >= p.nextAt)
                    {
                        float strength = p.step == 0 ? 1.0f : p.step == 1 ? 0.60f : 0.30f;
                        // a cloud with every beat for the first seconds
                        if (LR2HitFx.Plumes) strength = 1.2f * Mathf.Exp(-(now - p.since) / 2.4f);
                        Vector3 dir = p.anchor.TransformDirection(p.localOutDir);
                        ImpactSystem.SpawnBloodPulse(p.anchor.position, dir, strength);
                        p.step++;
                        p.left--;
                        p.nextAt = now + (LR2HitFx.Plumes ? 0.46f : p.step == 1 ? 0.39f : 0.46f);
                    }
                    // the heart goes on for some seconds: a jet with each beat, weaker each time, and its drops on the floor
                    float age = now - p.since, last = p.major ? 7f : 4.5f;
                    float strength01 = Mathf.Exp(-age / (p.major ? 2.6f : 1.7f));
                    if (age < last)
                    {
                        float beat = Mathf.Repeat(age, 0.46f) / 0.46f;
                        float push = beat < 0.5f ? Mathf.Sin(beat * 2f * Mathf.PI) : 0f;
                        Vector3 outward = p.anchor.TransformDirection(p.localOutDir);
                        p.owed += Mathf.Max(push, 0.06f) * strength01 * (p.major ? 620f : 360f) * Time.deltaTime;
                        int drops = Mathf.Min((int)p.owed, 60);
                        p.owed -= drops;
                        ImpactSystem.EmitBloodJet(p.anchor.position, outward, Mathf.Lerp(0.5f, 3.4f, push * strength01), drops);
                        if (!p.killcam && age > 0.25f && now >= p.nextSplat)
                        {
                            p.nextSplat = now + 0.46f;
                            Vector3 flat = new Vector3(outward.x, 0f, outward.z) * (strength01 * p.dice.Range(0.35f, 1.5f)) + new Vector3(p.dice.Range(-0.16f, 0.16f), 0.25f, p.dice.Range(-0.16f, 0.16f));
                            if (Physics.Raycast(p.anchor.position + flat, Vector3.down, out var floor, 2.2f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                                ImpactSystem.SpawnBloodDropDecal(floor.point, floor.normal, p.dice.Range(0.38f, 0.6f) + 0.5f * strength01, floor.transform);
                        }
                    }
                    else if (p.left <= 0 && !p.poolDue) p.active = false;
                }

                for (int i = s_livePieces.Count - 1; i >= 0; i--)
                {
                    var piece = s_livePieces[i];
                    if (piece == null) { s_livePieces.RemoveAt(i); continue; }
                    if (now - piece.born >= PieceMaxLifetime)
                    {
                        s_livePieces.RemoveAt(i);
                        piece.DestroyNow();
                    }
                }
            }
        }

        internal sealed class LR2SeveredLimb : MonoBehaviour
        {
            public SoldierController owner;
            public float born;
            private GameObject _linkedSegment;
            private Renderer[] _renderers;
            private Rigidbody _rb;
            private bool _isHelmet;
            private bool _killcam;
            private bool _poolLaid;
            private float _poolScale;
            private float _stillTime;
            private float _lastBounceAt = -1f;
            private float _nextLookCheck;
            private int _bounces;
            private int _trailDrops;
            private Vector3 _lastDropPos;
            private Dice _dice;

            public void Init(SoldierController own, GameObject linked, Rigidbody rb, bool isHelmet, float poolScale, uint diceState, bool killcam)
            {
                owner = own;
                _linkedSegment = linked;
                _rb = rb;
                _isHelmet = isHelmet;
                _poolScale = poolScale;
                _killcam = killcam;
                born = Time.time;
                _lastDropPos = transform.position;
                _dice = new Dice(diceState);
                var list = new List<Renderer>(8);
                GetComponentsInChildren(true, list);
                if (linked != null) linked.GetComponentsInChildren(true, list);
                _renderers = list.ToArray();
            }

            public void SetVisible(bool visible)
            {
                if (_renderers == null) return;
                for (int i = 0; i < _renderers.Length; i++)
                    if (_renderers[i] != null) _renderers[i].enabled = visible;
            }

            public void DestroyNow()
            {
                if (_linkedSegment != null) Destroy(_linkedSegment);
                Destroy(gameObject);
            }

            private void Update()
            {
                float now = Time.time;
                if (now >= _nextLookCheck)
                {
                    _nextLookCheck = now + 0.6f;
                    if (_renderers != null)
                        for (int i = 0; i < _renderers.Length; i++)
                            if (_renderers[i] == null || _renderers[i].sharedMaterial == null) { DestroyNow(); return; }
                }

                if (_isHelmet || _rb == null || ReducedBlood) return;

                float age = now - born;
                float speedSq = _rb.linearVelocity.sqrMagnitude;
                if (_poolScale > 0f && age < 2f && _trailDrops < 12 && speedSq > 1.4f && (transform.position - _lastDropPos).sqrMagnitude >= 0.035f)
                {
                    _lastDropPos = transform.position;
                    if (Physics.Raycast(transform.position, Vector3.down, out var hit, 3.5f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                    {
                        ImpactSystem.SpawnBloodDropDecal(hit.point, hit.normal, _dice.Range(0.30f, 0.70f), hit.transform);
                        ImpactSystem.EmitBloodJet(transform.position, _rb.linearVelocity.normalized, 0.8f, 10);
                        _trailDrops++;
                    }
                }

                if (!_poolLaid && !_killcam && age > 0.8f && _poolScale > 0f)
                {
                    if (speedSq < 0.06f) _stillTime += Time.deltaTime;
                    else _stillTime = 0f;
                    if (_stillTime >= 0.5f)
                    {
                        _poolLaid = true;
                        LR2BloodStains.LayPoolAt(transform.position, _poolScale * 1.5f);
                    }
                }
            }

            private void OnCollisionEnter(Collision c)
            {
                float hard = c.relativeVelocity.magnitude;
                if (_bounces >= 4 || hard < 0.8f || Time.time - _lastBounceAt < 0.14f) return;
                _lastBounceAt = Time.time;
                Vector3 pt = c.contactCount > 0 ? c.GetContact(0).point : transform.position;
                Vector3 nrm = c.contactCount > 0 ? c.GetContact(0).normal : Vector3.up;

                if (_bounces < 2)
                {
                    var lib = SurfaceLibrary.Instance;
                    if (lib != null)
                    {
                        var snd = _isHelmet ? lib.Get(SurfaceType.Metal).impactSound : lib.fleshImpact;
                        if (snd != null && snd.IsValid)
                            LR2Audio.PlayAt(snd, pt, Mathf.Clamp(hard / 5.5f, 0.18f, 0.85f) * (_bounces == 0 ? 1f : 0.45f), 0f, false, _dice.Range(0.92f, 1.08f));
                    }
                }

                if (!_isHelmet && !ReducedBlood && c.transform != null)
                    ImpactSystem.SpawnBloodDropDecal(pt, nrm, _dice.Range(0.40f, 0.80f), c.transform);

                _bounces++;
            }
        }
    }
}
