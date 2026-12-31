using LR2.Characters;
using UnityEngine;

namespace LR2.World
{
    /// <summary>B444: the replay of a knife execution. The bodies are the recorded ones; the killer's own chest is moved out of his lens
    /// (the recording is of a body seen from outside, bowed over the man), and the blood and the sound of the blows come again.</summary>
    public sealed partial class KillcamDirector
    {
        private int _execWay = -1, _execCued;
        private float _execJet, _execLast;
        private Transform[] _execParts;

        private void ArmExecution(SoldierController victim)
        {
            _execWay = LR2Execution.TryGetWayForVictim(victim, out byte id) ? id : -1;
            _execCued = 0; _execJet = 0f; _execLast = -1f; _execParts = null;
        }

        /// <summary>How far his body stands back and lower while he looks down at the man.</summary>
        private Vector3 ExecutionClear(Snapshot k, Vector3 fwd)
        {
            if (_execWay < 0 || k.time < _killTime) return Vector3.zero;
            float on = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((k.time - _killTime) / 0.14f)) * Mathf.Clamp01((_killTime + LR2Execution.DurationOf((byte)_execWay) + 0.1f - k.time) / 0.25f);
            float down = Mathf.Clamp01(-(k.eyeRot * Vector3.forward).y);
            return (-fwd * (0.16f + 0.26f * down) + Vector3.down * (0.06f + 0.10f * down)) * on;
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
            float want = k.time > _killTime + LR2Execution.DurationOf((byte)_execWay) ? 0f : Mathf.Clamp(0.55f - Vector3.Dot(d, fwd), 0f, 0.35f) * (1f - below);
            _execBack = Mathf.Lerp(_execBack, want, 1f - Mathf.Exp(-Time.unscaledDeltaTime * 20f));
            return -fwd * _execBack;
        }

        private void ReplayExecution(float now, Snapshot k)
        {
            if (_execWay < 0 || _victimPuppet == null || now < _killTime) return;
            FindExecParts();
            float dt = _execLast < 0f ? 0f : Mathf.Clamp(now - _execLast, 0f, 0.1f);
            _execLast = now;
            LR2Execution.ReplayBlows((byte)_execWay, now - _killTime, dt, Quaternion.Euler(0f, k.yaw, 0f), _execParts, ref _execCued, ref _execJet);
        }
    }
}
