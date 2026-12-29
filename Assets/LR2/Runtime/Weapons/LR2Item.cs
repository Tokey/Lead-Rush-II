// Based on KINEMATION FPS Animation Framework demo FPSItem (2025); field names kept identical so demo prefab data
// carries over when the LR2 builder swaps components.
using KINEMATION.FPSAnimationFramework.Runtime.Core;
using KINEMATION.FPSAnimationFramework.Runtime.Layers.IkMotionLayer;
using KINEMATION.FPSAnimationFramework.Runtime.Playables;
using LR2.Characters;
using LR2.Core;
using UnityEngine;

namespace LR2.Weapons
{
    public abstract class LR2Item : MonoBehaviour
    {
        [SerializeField] protected RuntimeAnimatorController overrideController;
        [SerializeField] protected IkMotionLayerSettings equipMotion;
        [SerializeField] protected IkMotionLayerSettings unEquipMotion;

        [Header("LR2 Item")]
        [SerializeField] protected string displayNameOverride;

        public SoldierController Owner { get; protected set; }
        public virtual string DisplayName => string.IsNullOrEmpty(displayNameOverride) ? name.Replace("(Clone)", "").Trim() : displayNameOverride;

        /// <summary>True while the item blocks other actions (reloading, equipping...).</summary>
        public virtual bool IsBusy => false;

        public virtual void OnEquip(SoldierController owner) { Owner = owner; }
        public virtual void OnUnEquip() { }
        /// <summary>The item is about to be switched off: what still moves on it goes to its place now, while it is active.</summary>
        public virtual void PuttingAway() { }
        public virtual bool OnAimPressed() { return false; }
        public virtual bool OnAimReleased() { return false; }
        public virtual bool OnFirePressed() { return false; }
        public virtual bool OnFireReleased() { return false; }
        public virtual bool OnReload() { return false; }
        /// <summary>True when <see cref="OnReload"/> would start a reload now.</summary>
        public virtual bool CanReload => false;
        public virtual void OnCycleScope() { }
        public virtual void OnChangeFireMode() { }
        /// <summary><c>-lr2NoSwapKeep</c>: a change of the controller restarts the body's state machine, as before.</summary>
        private static readonly bool KeepOverSwap = !LR2RunFlags.HasFlag("-lr2NoSwapKeep");
        /// <summary><c>-lr2NoProneKeep</c>: prone, the states start over at a change of the controller and he stands up, as before.</summary>
        internal static readonly bool KeepProne = KeepOverSwap && !LR2RunFlags.HasFlag("-lr2NoProneKeep");
        private const int MostParameters = 64, MostLayers = 12;
        private static readonly float[] Numbers = new float[MostParameters], Times = new float[MostLayers], Weights = new float[MostLayers];
        private static readonly int[] States = new int[MostLayers];
        private static readonly int[] OnTo = new int[MostLayers];                                               // prone only: where it is on the way to
        private static readonly float[] OnToTime = new float[MostLayers], OnToSpan = new float[MostLayers];    // seconds
        private static readonly float[] OnToDone = new float[MostLayers];                                       // share of the way made

        /// <summary>
        /// Puts this item's controller on the body. A new controller begins with every parameter at its default, and the soldier says
        /// "crouching" only when the stance changes: after the quick knife or a swap he stood up, eye and hit boxes with him, and in a
        /// sprint the hips dropped as the states started over. What the old one held goes to the new one (same state machine).
        /// Prone too; the soldier lays the rig at rest for the moment in which it is bound anew (SoldierController.RigToRest).
        /// </summary>
        protected void SwapController(SoldierController owner, IPlayablesController playables)
        {
            var animator = owner.Animator;
            if (playables == null || overrideController == null || animator == null || overrideController == animator.runtimeAnimatorController) return;
            if (!KeepOverSwap || !animator.isActiveAndEnabled || animator.runtimeAnimatorController == null || !KeepProne && (owner.IsProning || owner.DriverInProne))
            {
                playables.UpdateAnimatorController(overrideController);
                return;
            }
            int parameters = Mathf.Min(animator.parameterCount, MostParameters), layers = Mathf.Min(animator.layerCount, MostLayers);
            for (int i = 0; i < parameters; i++)
            {
                var p = animator.GetParameter(i);
                Numbers[i] = p.type == AnimatorControllerParameterType.Float ? animator.GetFloat(p.nameHash)
                    : p.type == AnimatorControllerParameterType.Int ? animator.GetInteger(p.nameHash) : animator.GetBool(p.nameHash) ? 1f : 0f;
            }
            // Going down or getting up, the way from one state to the next is carried over too: taken to its end at once, the eye of a soldier
            // who changed guns as he got up jumped 37 cm.
            bool lying = owner.IsProning || owner.DriverInProne, onTheWay = false;
            for (int i = 0; i < layers; i++)
            {
                OnTo[i] = 0;
                // on the way to another state: that one counts
                var state = animator.IsInTransition(i) ? animator.GetNextAnimatorStateInfo(i) : animator.GetCurrentAnimatorStateInfo(i);
                if (lying && animator.IsInTransition(i))
                {
                    var from = animator.GetCurrentAnimatorStateInfo(i);
                    var way = animator.GetAnimatorTransitionInfo(i);
                    OnTo[i] = state.fullPathHash;
                    OnToTime[i] = state.normalizedTime * state.length;
                    OnToSpan[i] = way.durationUnit == DurationUnit.Fixed ? way.duration : way.duration * from.length;
                    OnToDone[i] = Mathf.Clamp01(way.normalizedTime);
                    state = from;
                    onTheWay = true;
                }
                States[i] = state.fullPathHash;
                Times[i] = state.normalizedTime;
                Weights[i] = animator.GetLayerWeight(i);
            }

            playables.UpdateAnimatorController(overrideController);

            for (int i = 0; i < Mathf.Min(animator.parameterCount, parameters); i++)
            {
                var p = animator.GetParameter(i);
                if (animator.IsParameterControlledByCurve(p.nameHash)) continue;
                switch (p.type)
                {
                    case AnimatorControllerParameterType.Float: animator.SetFloat(p.nameHash, Numbers[i]); break;
                    case AnimatorControllerParameterType.Int: animator.SetInteger(p.nameHash, (int)Numbers[i]); break;
                    case AnimatorControllerParameterType.Bool: animator.SetBool(p.nameHash, Numbers[i] > 0.5f); break;
                    default: if (Numbers[i] > 0.5f) animator.SetTrigger(p.nameHash); break;
                }
            }
            for (int i = 0; i < Mathf.Min(animator.layerCount, layers); i++)
            {
                if (i > 0) animator.SetLayerWeight(i, Weights[i]);
                if (animator.HasState(i, States[i])) animator.Play(States[i], i, Times[i]);
            }
            // Getting up, the stance says Standing already and only the states tell that he is still on the floor. Until they are worked out
            // once, they and the clips' curves read as a fresh start: the body's weight fell to nothing for a frame and the eye jumped 32 cm.
            if (!onTheWay && (!lying || owner.IsProning)) return;
            animator.Update(0f);
            for (int i = 0; i < Mathf.Min(animator.layerCount, layers); i++)
                if (OnTo[i] != 0 && animator.HasState(i, OnTo[i])) animator.CrossFadeInFixedTime(OnTo[i], OnToSpan[i], i, OnToTime[i], OnToDone[i]);
            owner.RigToRestAgain();     // the graph has just laid him down again, and this item's layers are still to be linked
        }

        /// <summary>B136: Kinemation attachment editing. 1 = barrel, 2 = grip, anything else = the active sight group.</summary>
        public virtual void OnAttachmentChanged(int attachmentTypeIndex) { }
        /// <summary>B136: plays this item's grenade-throw animation; false when the item has none (knife, torch).</summary>
        public virtual bool OnGrenadeThrow() { return false; }
        /// <summary>B136: seconds the throw animation keeps the hands busy (0 when the item cannot throw).</summary>
        public virtual float GrenadeThrowDuration => 0f;
        /// <summary>B140: exact seconds from throw start until the hand releases the grenade.</summary>
        public virtual float GrenadeReleaseDelay(float releaseFraction) => GrenadeThrowDuration * Mathf.Clamp01(releaseFraction);
        /// <summary>B136: false for items without a sight picture (knife, torch): the aim button does nothing.</summary>
        public virtual bool SupportsAds => true;
        /// <summary>B136: items that can enter Kinemation's attachment editing (guns with attachment groups).</summary>
        public virtual bool HasEditableAttachments => false;
        public virtual void Tick(float deltaTime) { }
        public virtual void CancelActions() { }
        public virtual void RefillAmmo() { }
        public virtual int AddReserveAmmo(int rounds) { return 0; }
        public virtual void UpdateFieldOfView(bool aiming) { }

        /// <summary>
        /// B136: Kinemation's ADS job reads the entity's aim point the moment a profile is linked (LR2's FPSBoneController patch
        /// hands the new entity to the running layers). An item without one (the demo knife) threw inside LinkAnimatorProfile,
        /// the link never finished and every later frame threw before the pose and IK layers ran: open hand, floating knife.
        /// </summary>
        protected void EnsureEntityAimPoint()
        {
            var entity = GetComponent<FPSAnimatorEntity>();
            if (entity == null || entity.defaultAimPoint != null) return;
            var t = transform.Find("AimPoint");
            if (t == null)
            {
                t = new GameObject("AimPoint").transform;
                t.SetParent(transform, false);
                var s = transform.lossyScale; // the demo knife root is scaled x100 (centimetre mesh)
                t.localPosition = new Vector3(0f, 0.05f / Mathf.Max(1e-4f, s.y), -0.1f / Mathf.Max(1e-4f, s.z));
            }
            entity.defaultAimPoint = t;
        }
    }
}
