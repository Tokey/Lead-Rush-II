using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.Jobs;

namespace LR2.World
{
    /// <summary>
    /// Wind for the plants: every small plant / ivy / bush under the given roots sways around its base, driven by
    /// <see cref="WeatherSystem.Wind"/> (gusts, storms). Plants must not be static-batched (the map builder handles it).
    /// The turning runs on a job thread (B236): on the main thread it took about 0.5 ms of every frame on Saltworks.
    /// </summary>
    public class FoliageSway : MonoBehaviour
    {
        public Transform[] roots;
        [Tooltip("Max sway angle in degrees at full wind.")]
        public float maxAngle = 4.5f;
        public float frequency = 1.3f;
        [Tooltip("Plants taller than this (m) sway less (stiff bushes / saplings).")]
        public float stiffHeight = 2.5f;

        private struct Plant
        {
            public Quaternion baseRot;
            public float phase, amp;
        }

        private TransformAccessArray _transforms;
        private NativeArray<Plant> _plants;
        private JobHandle _job;
        private float _phase;

        // B440: traveling shock front pulse that bends plants radially outward at 340 m/s
        private static Vector3 s_blastOrigin;
        private static float s_blastStart = -100f;
        private static float s_blastStrength;
        private static bool s_blastActive;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetBlastWave()
        {
            s_blastActive = false;
            s_blastStart = -100f;
            s_blastStrength = 0f;
        }

        public static void BlastWave(Vector3 origin, float strength)
        {
            s_blastOrigin = origin;
            s_blastStart = Time.time;
            s_blastStrength = Mathf.Clamp(strength, 0.2f, 2.0f);
            s_blastActive = true;
        }

        private void Start()
        {
            if (roots == null) return;
            var found = new List<Transform>();
            var plants = new List<Plant>();
            foreach (var root in roots)
            {
                if (root == null) continue;
                foreach (Transform child in root)
                {
                    var r = child.GetComponentInChildren<Renderer>();
                    if (r == null || child.GetComponentInChildren<Collider>() != null || child.name.StartsWith("SM_Debris")) continue;
                    float h = r.bounds.size.y;
                    found.Add(child);
                    plants.Add(new Plant
                    {
                        baseRot = child.localRotation,
                        phase = child.position.x * 0.37f + child.position.z * 0.21f,
                        amp = h > stiffHeight ? 0.35f : 1f
                    });
                }
            }
            if (found.Count == 0) return;
            _transforms = new TransformAccessArray(found.ToArray());
            _plants = new NativeArray<Plant>(plants.ToArray(), Allocator.Persistent);
        }

        private void OnDestroy()
        {
            _job.Complete();
            if (_transforms.isCreated) _transforms.Dispose();
            if (_plants.IsCreated) _plants.Dispose();
        }

        private void Update()
        {
            if (!_transforms.isCreated) return;
            _job.Complete();
            Camera cam = LR2.Core.LR2Math.CachedMainCamera();
            float wind = WeatherSystem.Instance != null ? WeatherSystem.Wind : 0.3f;
            // added up frame by frame: time times a speed that follows the wind jumps to another place when the wind changes.
            // Wraps where all three waves below meet again.
            _phase = (_phase + Time.deltaTime * frequency * (0.7f + wind * 0.8f)) % (20f * Mathf.PI);
            float blastAge = s_blastActive ? Time.time - s_blastStart : 99f;
            bool blastOn = s_blastActive && blastAge >= 0f && blastAge < 3.0f;
            if (s_blastActive && !blastOn) s_blastActive = false;
            _job = new Sway
            {
                plants = _plants,
                camPos = cam != null ? cam.transform.position : Vector3.zero,
                otherEye = LR2.Game.SideBySideView.TryRightEye(out Vector3 right) ? right : new Vector3(0f, -9999f, 0f),
                hasCam = cam != null,
                frameParity = Time.frameCount & 1,
                time = _phase,
                a = maxAngle * wind,
                blastOn = blastOn,
                blastOrigin = s_blastOrigin,
                blastRadius = blastAge * 340f,
                blastStrength = s_blastStrength
            }.Schedule(_transforms);
            JobHandle.ScheduleBatchedJobs();   // start now, not when somebody waits for it
        }

        private struct Sway : IJobParallelForTransform
        {
            [ReadOnly] public NativeArray<Plant> plants;
            public Vector3 camPos, otherEye;     // otherEye: the right half side by side
            public bool hasCam;
            public int frameParity;
            public float time, a;
            public bool blastOn;
            public Vector3 blastOrigin;
            public float blastRadius, blastStrength;

            public void Execute(int i, TransformAccess t)
            {
                if (!t.isValid) return;
                var p = plants[i];
                if (hasCam)
                {
                    float sqrDist = Mathf.Min((t.position - camPos).sqrMagnitude, (t.position - otherEye).sqrMagnitude);
                    if (sqrDist > 900f) return; // > 30m: skip distant non-visible transform updates
                    // B290: plants at 18 to 30 m moved on every second frame only, which showed as a flutter at a high frame rate
                }
                float s = Mathf.Sin(time + p.phase) + 0.35f * Mathf.Sin(time * 2.3f + p.phase * 1.7f);
                float c = Mathf.Cos(time * 0.8f + p.phase * 0.6f);
                float ex = s * a * p.amp;
                float ez = (c * 0.6f + 0.4f) * a * p.amp;
                if (blastOn)
                {
                    Vector3 off = t.position - blastOrigin;
                    off.y = 0f;
                    float d = off.magnitude;
                    if (d <= blastRadius && d > 0.1f)
                    {
                        float since = (blastRadius - d) / 340f;
                        if (since >= 0f && since < 2.2f)
                        {
                            float falloff = Mathf.Clamp01(1f - d / 95f);
                            float bend = 38f * blastStrength * falloff * falloff * Mathf.Exp(-since * 1.8f) * Mathf.Cos(since * 7.5f) * p.amp;
                            float invD = 1f / d;
                            ex += off.z * invD * bend;
                            ez -= off.x * invD * bend;
                        }
                    }
                }
                t.localRotation = p.baseRot * Quaternion.Euler(ex, 0f, ez);
            }
        }
    }
}
