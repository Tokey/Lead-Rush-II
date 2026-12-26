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
            _job = new Sway
            {
                plants = _plants,
                camPos = cam != null ? cam.transform.position : Vector3.zero,
                otherEye = LR2.Game.SideBySideView.TryRightEye(out Vector3 right) ? right : new Vector3(0f, -9999f, 0f),
                hasCam = cam != null,
                frameParity = Time.frameCount & 1,
                time = _phase,
                a = maxAngle * wind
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
                t.localRotation = p.baseRot * Quaternion.Euler(s * a * p.amp, 0f, (c * 0.6f + 0.4f) * a * p.amp);
            }
        }
    }
}
