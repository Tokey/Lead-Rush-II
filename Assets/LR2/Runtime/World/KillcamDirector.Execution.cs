using LR2.Characters;
using UnityEngine;

namespace LR2.World
{
    /// <summary>B444: the replay of a knife execution. The bodies are the recorded ones; the killer's own chest is moved out of his lens
    /// (the recording is of a body seen from outside, bowed over the man), and the blood and the sound of the blows come again.</summary>
    public sealed partial class KillcamDirector
    {
        private int _execWay = -1, _execCued;
        private float _execJet, _execLast, _execCut = float.MaxValue;
        private Transform[] _execParts;

        private void ArmExecution(SoldierController victim)
        {
            _execWay = LR2Execution.TryGetWayForVictim(victim, out byte id) ? id : -1;
            _execCued = 0; _execJet = 0f; _execLast = -1f; _execParts = null; _execCut = float.MaxValue;
        }

        /// <summary>The scene was broken off <paramref name="at"/> seconds after the kill: the replay shows no blow that never came.</summary>
        internal static void ExecutionBroken(SoldierController victim, float at)
        {
            if (Instance != null && Instance._victim == victim && Instance._execWay >= 0) Instance._execCut = Mathf.Min(Instance._execCut, at);
        }

        private float ExecutionLength => Mathf.Min(LR2Execution.DurationOf((byte)_execWay), _execCut);

        /// <summary>A renderer that is off only because the replay runs.</summary>
        internal static bool HidesLive(Renderer r) => Instance != null && Instance._playing && Instance._hiddenLive.Contains(r);

        /// <summary>How far his body stands back and lower while he looks down at the man.</summary>
        private Vector3 ExecutionClear(Snapshot k, Vector3 fwd)
        {
            _execOn = 0f;
            if (_execWay < 0 || k.time < _killTime) return Vector3.zero;
            float on = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((k.time - _killTime) / 0.14f)) * Mathf.Clamp01((_killTime + ExecutionLength + 0.1f - k.time) / 0.25f);
            float down = Mathf.Clamp01(-(k.eyeRot * Vector3.forward).y);
            _execOn = on; _execLens = k.eyePos; _execLook = k.eyeRot;
            return (-fwd * (0.40f + 0.24f * down) + Vector3.down * (0.14f + 0.08f * down)) * on;
        }

        private float _execOn;
        private Vector3 _execLens; private Quaternion _execLook;

        /// <summary>His arms as in the scene itself, whatever body was recorded: the hands where they were, the rest laid out from the lens.</summary>
        private bool ExecutionArms(Vector3 lp, Quaternion lr, Vector3 rp, Quaternion rr)
        {
            if (_execOn <= 0f) { _kArm[0].localScale = _kArm[2].localScale = _kArm[3].localScale = _kArm[5].localScale = Vector3.one; return false; }
            LR2Execution.LayArm(_execLens, _execLook, false, _kArm[0], _kArm[1], _kArm[2], lp, lr, _execOn);
            LR2Execution.LayArm(_execLens, _execLook, true, _kArm[3], _kArm[4], _kArm[5], rp, rr, _execOn);
            return true;
        }

        /// <summary>As in the scene itself: an arm too short for its place gets the rest from the shoulder.</summary>
        private static void ShoulderGives(Transform up, Transform low, Transform hand, Vector3 at)
        {
            float arm = (Vector3.Distance(up.position, low.position) + Vector3.Distance(low.position, hand.position)) * 0.975f;
            Vector3 d = at - up.position;
            float far = d.magnitude;
            if (far > arm && far < arm + 0.6f) up.position += d / far * Mathf.Min(far - arm, 0.32f);
        }

        private void FindExecParts()
        {
            if (_execParts == null)
            {
                _execParts = new Transform[4];
                var root = VisualRoot(_victim);
                var mirror = _victim != null ? _victim.GetComponent<GenericBoneMirror>() : null;
                var ids = new[] { HumanBodyBones.Chest, HumanBodyBones.Spine, HumanBodyBones.Neck, HumanBodyBones.Head };
                for (int i = 0; i < ids.Length && mirror != null && root != null; i++)
                {
                    var b = mirror.GetVisualBone(ids[i]);
                    string path = b != null ? RelativePath(root, b) : null;
                    if (path != null) _execParts[i] = _victimPuppet.transform.Find(path);
                }
            }
        }

        private float _execBack;

        /// <summary>His helmet does not come into the lens: the lens gives way backwards.</summary>
        private Vector3 ExecutionBack(Snapshot k, Vector3 lens)
        {
            if (_execWay < 0 || _victimPuppet == null || k.time < _killTime) { _execBack = 0f; return Vector3.zero; }
            FindExecParts();
            if (_execParts[3] == null) return Vector3.zero;
            Vector3 fwd = Quaternion.Euler(0f, k.yaw, 0f) * Vector3.forward, d = _execParts[3].position - lens;
            float below = Mathf.Clamp01((-d.y - 0.35f) / 0.3f);
            float want = k.time > _killTime + ExecutionLength ? 0f : Mathf.Clamp(0.55f - Vector3.Dot(d, fwd), 0f, 0.35f) * (1f - below);
            _execBack = Mathf.Lerp(_execBack, want, 1f - Mathf.Exp(-Time.unscaledDeltaTime * 20f));
            if (_execBack > 0.001f && Physics.SphereCast(lens, 0.05f, -fwd, out var wall, _execBack, LR2.Core.LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) _execBack = wall.distance;
            return -fwd * _execBack;
        }

        private void ReplayExecution(float now, Snapshot k)
        {
            if (_execWay < 0 || _victimPuppet == null || now < _killTime) return;
            FindExecParts();
            float dt = _execLast < 0f ? 0f : Mathf.Clamp(now - _execLast, 0f, 0.1f);
            _execLast = now;
            if (now - _killTime > _execCut) return;
            int before = _execCued;
            LR2Execution.ReplayBlows((byte)_execWay, now - _killTime, dt, Quaternion.Euler(0f, k.yaw, 0f), _execParts, ref _execCued, ref _execJet);
            var strokes = LR2ExecutionMoves.Get((byte)_execWay).strokes;
            for (int i = 0; i < strokes.Length; i++)
            {
                if ((before & 1 << i) != 0 || (_execCued & 1 << i) == 0) continue;
                var bone = _execParts[(int)strokes[i].part];
                if (bone != null) LR2.FX.LR2Dismember.SoakKillcamWound(_victimPuppet.transform, bone, bone.position + Quaternion.Euler(0f, k.yaw, 0f) * strokes[i].at, LR2Execution.StabReach, 1u);
            }
        }
    }
}
