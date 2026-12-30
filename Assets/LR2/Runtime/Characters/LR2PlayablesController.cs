using KINEMATION.FPSAnimationFramework.Runtime.Playables;
using UnityEngine;
using UnityEngine.Playables;

namespace LR2.Characters
{
    /// <summary>
    /// D57: Kinemation's playables controller with two Animator curves gated by the soldier.
    ///
    /// Kinemation weights most of its weapon layers by Animator curves: FullBodyWeight masks the view, pose sampler,
    /// additive and collision layers (and on the pistol the look and support-hand layers), ProneWeight drives the
    /// blending layer. The curves live inside the locomotion clips, so script writes cannot change them, and they
    /// misfire in LR2: the rifle jog clips carry about 0.72 and the walk stride blend adds the sprint clip's 1.0, so
    /// every walk (and every push against a wall) handed the gun to the leg animation and dropped it into a low carry;
    /// a death while prone left ProneWeight at 1 for the whole next life, because the curve only exists in prone clips
    /// (C17-C20). The soldier decides when the arms really follow the body and passes the gated values here; Kinemation
    /// reads every curve through <see cref="GetCurveValue"/>.
    /// </summary>
    public class LR2PlayablesController : FPSPlayablesController
    {
        public const string FullBodyCurve = "FullBodyWeight";
        public const string ProneCurve = "ProneWeight";
        public const string SprintPoseCurve = "SprintPoseWeight";

        /// <summary>Value Kinemation's layers get for FullBodyWeight; negative = the raw Animator curve.</summary>
        public float FullBodyOverride { get; set; } = -1f;

        /// <summary>Value Kinemation's layers get for ProneWeight; negative = the raw Animator curve.</summary>
        public float ProneOverride { get; set; } = -1f;

        /// <summary>Value Kinemation's layers get for SprintPoseWeight; negative = the raw Animator curve.</summary>
        public float SprintPoseOverride { get; set; } = -1f;

        /// <summary>0..1: how far the newest hold pose has come in over the one before it.</summary>
        public float HoldPoseWeight => _overlayPoseMixer.BlendInWeight;

        // B217 12-18: Kinemation fades a stopped clip linearly, timed by the clip's own clock, and the clip plays on while it
        // fades. At the end of a tactical reload that showed as the gun turning on toward the bolt and then stopping dead.
        // StopAnimationEased holds the clip (it moves on by clipAdvance only) and steps its time so that Kinemation's own fade,
        // which is (clip time - stop time) / blend-out time, follows a smoothstep over a set number of seconds of game time.
        // Kinemation's code is unchanged: this class only sets the time of the clip it already plays.
        private Playable _easeSlot, _easeOverride;
        private double _easeSlotT0, _easeOverrideT0, _easeSlotSpeed = 1d, _easeOverrideSpeed = 1d;
        private float _easeStart = -1f, _easeSeconds, _easeClip;

        /// <summary>True while an eased stop is running.</summary>
        public bool IsEasingOut => _easeStart >= 0f;

        // 12-22: a clip whose time is set from outside in every frame (the time curve of a tactical reload, LR2ReloadTiming), and its end in
        // one frame (LR2ReloadReturn carries gun and hands on from there). Kinemation's own fades go by the time of the clip, so they
        // follow. A driven clip nobody sets for ten frames runs on by itself, so that it cannot stay in the hands.
        private Playable _drivenSlot, _drivenOverride;
        private double _drivenSpeed = 1d;
        private int _drivenFrame;
        private bool _driving;

        /// <summary>12-22: from now on <see cref="DriveAnimation"/> sets the time of the clip that was just started.</summary>
        public bool BeginDrive()
        {
            EndDrive();
            var slot = TopInput(_slotMixer.mixer);
            if (!Application.isPlaying || !slot.IsValid()) return false;
            var ovr = TopInput(_overrideMixer.mixer);
            _drivenSlot = slot;
            _drivenSpeed = slot.GetSpeed();
            // the override copy of the same clip was started in the same call; anything else in that mixer is left alone
            _drivenOverride = ovr.IsValid() && System.Math.Abs(ovr.GetTime() - slot.GetTime()) < 0.001 ? ovr : Playable.Null;
            _drivenSlot.SetSpeed(0d);
            if (_drivenOverride.IsValid()) _drivenOverride.SetSpeed(0d);
            _drivenFrame = Time.frameCount;
            return _driving = true;
        }

        /// <summary>12-22: the place of the driven clip in this frame, seconds of the clip.</summary>
        public void DriveAnimation(float clipTime)
        {
            if (!_driving) return;
            if (_drivenSlot.IsValid()) _drivenSlot.SetTime(clipTime);
            if (_drivenOverride.IsValid()) _drivenOverride.SetTime(clipTime);
            _drivenFrame = Time.frameCount;
        }

        /// <summary>The driven clip runs on by itself from where it is.</summary>
        public void EndDriveAnimation() => EndDrive();

        private void EndDrive()
        {
            if (!_driving) return;
            _driving = false;
            if (_drivenSlot.IsValid()) _drivenSlot.SetSpeed(_drivenSpeed);
            if (_drivenOverride.IsValid()) _drivenOverride.SetSpeed(_drivenSpeed);
            _drivenSlot = _drivenOverride = Playable.Null;
        }

        /// <summary>
        /// 12-22: takes the playing animation out in this frame, clip and curves. The mixers are run here and not in Update, because
        /// Kinemation's layers may read the curves before this class's Update, and a stopped clip's curves stand at their end.
        /// </summary>
        public void CutAnimation()
        {
            StopAnimation(0f);
            if (!Application.isPlaying) return;
            _slotMixer.Update();
            _overrideMixer.Update();
        }

        /// <summary>12-22: true once the clip that was just started has its full weight. The mixers are run here for the reason given at
        /// <see cref="CutAnimation"/>: clip and curves come in with the same frame.</summary>
        public bool OpenAnimation()
        {
            if (!Application.isPlaying) return false;
            _slotMixer.Update();
            _overrideMixer.Update();
            return _slotMixer.BlendInWeight > 0.999f;
        }

        /// <summary>
        /// B217: stops the playing animation with a smoothstep fade over <paramref name="seconds"/> of game time, the clip held
        /// (it moves on by <paramref name="clipAdvance"/> seconds of clip time in all).
        /// </summary>
        public void StopAnimationEased(float seconds, float clipAdvance = 0.02f)
        {
            CancelEase();
            EndDrive();
            var slot = TopInput(_slotMixer.mixer);
            if (!Application.isPlaying || !slot.IsValid() || seconds <= 0.02f) { base.StopAnimation(seconds); return; }
            _easeSlot = slot;
            _easeSlotT0 = slot.GetTime();
            _easeSlotSpeed = slot.GetSpeed();
            var ovr = TopInput(_overrideMixer.mixer);
            // the override copy of the same clip runs in step with it; anything else in that mixer is left alone
            _easeOverride = ovr.IsValid() && System.Math.Abs(ovr.GetTime() - _easeSlotT0) < 0.05 ? ovr : Playable.Null;
            _easeOverrideT0 = _easeOverride.IsValid() ? _easeOverride.GetTime() : 0d;
            _easeOverrideSpeed = _easeOverride.IsValid() ? _easeOverride.GetSpeed() : 1d;
            _easeSeconds = seconds;
            _easeClip = Mathf.Max(0.005f, clipAdvance);
            _easeSlot.SetSpeed(0d);
            if (_easeOverride.IsValid()) _easeOverride.SetSpeed(0d);
            base.StopAnimation(_easeClip);
            _easeStart = Time.time;
        }

        public override void StopAnimation(float blendOutTime)
        {
            CancelEase();
            EndDrive();
            base.StopAnimation(blendOutTime);
        }

        public override bool PlayAnimation(FPSAnimationAsset asset, float startTime = 0f)
        {
            CancelEase();
            EndDrive();
            return base.PlayAnimation(asset, startTime);
        }

        protected override void Update()
        {
            if (_easeStart >= 0f && Application.isPlaying)
            {
                float u = Mathf.Clamp01((Time.time - _easeStart) / Mathf.Max(0.01f, _easeSeconds));
                float s = u * u * (3f - 2f * u);
                double adv = u >= 1f ? _easeClip * 1.02 : _easeClip * s; // a little past the end so the fade surely completes
                bool live = false;
                if (_easeSlot.IsValid()) { _easeSlot.SetTime(_easeSlotT0 + adv); live = true; }
                if (_easeOverride.IsValid()) { _easeOverride.SetTime(_easeOverrideT0 + adv); live = true; }
                if (u >= 1f || !live) _easeStart = -1f;
            }
            if (_driving && Time.frameCount - _drivenFrame > 10) EndDrive();
            var poses = _overlayPoseMixer.mixer;
            bool newPose = _overlayPoseMixer.BlendInWeight < 1f && Application.isPlaying && LR2.Core.LR2Anim.StateFlow && poses.IsValid();
            int count = newPose ? Mathf.Min(_poseWeights.Length, poses.GetInputCount()) : 0;
            for (int i = 0; i < count; i++) _poseWeights[i] = poses.GetInputWeight(i);
            base.Update();
            if (newPose) KeepOldPose(count);
        }

        private readonly float[] _poseWeights = new float[3];

        /// <summary>
        /// 12-22: Kinemation takes the old hold pose out while the new one comes in. The one lies over the other, so in the middle of the fade
        /// a quarter of the bare arms below both came through: at every respawn and every change of guns the gun swung out (AK 14 degrees,
        /// MK18 4) and back within 0.15 s. The old pose now stays as it is until the new one covers it; then Kinemation removes it as before.
        /// </summary>
        private void KeepOldPose(int count)
        {
            var poses = _overlayPoseMixer.mixer;
            int top = count - 1;
            while (top > 0 && !poses.GetInput(top).IsValid()) top--;
            for (int i = 0; i < top; i++)
                if (poses.GetInput(i).IsValid()) poses.SetInputWeight(i, _poseWeights[i]);
        }

        /// <summary>Ends a running eased stop; a clip still connected gets its speed back so Kinemation's fade can finish.</summary>
        private void CancelEase()
        {
            if (_easeStart < 0f) return;
            _easeStart = -1f;
            if (_easeSlot.IsValid()) _easeSlot.SetSpeed(_easeSlotSpeed);
            if (_easeOverride.IsValid()) _easeOverride.SetSpeed(_easeOverrideSpeed);
        }

        /// <summary>The playing clip of a Kinemation mixer: its highest connected input (1 and up; 0 is the base).</summary>
        private static Playable TopInput(UnityEngine.Animations.AnimationLayerMixerPlayable mixer)
        {
            if (!mixer.IsValid()) return Playable.Null;
            for (int i = mixer.GetInputCount() - 1; i >= 1; i--)
            {
                var p = mixer.GetInput(i);
                if (p.IsValid()) return p;
            }
            return Playable.Null;
        }

        public override float GetCurveValue(string curveName, bool isAnimator = false)
        {
            if (isAnimator)
            {
                if (FullBodyOverride >= 0f && curveName == FullBodyCurve) return FullBodyOverride;
                if (ProneOverride >= 0f && curveName == ProneCurve) return ProneOverride;
                if (SprintPoseOverride >= 0f && curveName == SprintPoseCurve) return SprintPoseOverride;
            }
            return base.GetCurveValue(curveName, isAnimator);
        }
    }
}
