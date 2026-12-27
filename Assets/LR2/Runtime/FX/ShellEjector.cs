using LR2.Audio;
using LR2.Core;
using UnityEngine;

namespace LR2.FX
{
    /// <summary>Physical brass that bounces and tinkles once.</summary>

    /// <summary>Spawns pooled shell casings from the ejection port.</summary>
    public class ShellEjector : MonoBehaviour
    {
        [SerializeField] private GameObject shellPrefab;
        [Tooltip("Local-space ejection velocity (x = right, y = up, z = forward).")]
        [SerializeField] private Vector3 ejectVelocity = new Vector3(2.2f, 1.4f, 0.3f);
        [SerializeField] private float velocityRandomness = 0.35f;
        [SerializeField] private float spin = 18f;
        [SerializeField] private float lifetime = 4f;

        public GameObject ShellPrefab { get => shellPrefab; set => shellPrefab = value; }

        public void Eject(Vector3 inheritVelocity, SoundSet impactSound)
        {
            if (shellPrefab == null) return;
            var go = LR2Pool.Spawn(shellPrefab, transform.position, transform.rotation * Quaternion.Euler(0f, 90f, 0f), lifetime);
            if (go == null) return;
            var casing = go.GetComponent<ShellCasing>();
            if (casing != null) casing.impactSound = impactSound;
            // a flying case is a few pixels in a mirror, and forty of them were in every ray traced pass
            var drawn = go.GetComponent<MeshRenderer>();
            if (drawn != null && drawn.rayTracingMode != UnityEngine.Experimental.Rendering.RayTracingMode.Off) drawn.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
            bool real = LR2RealFx.Brass;
            if (real) LR2BrassLook.Dress(go);
            var rb = go.GetComponent<Rigidbody>();
            if (rb == null) return;
            if (real && go.GetComponent<LR2CaseRest>() == null) go.AddComponent<LR2CaseRest>();
            Vector3 v = ejectVelocity + Random.insideUnitSphere * velocityRandomness;
            // thrown out hard and tumbling fast, as from a bolt carrier: the eye catches a glint, not a part that floats by
            rb.linearVelocity = transform.TransformDirection(real ? v * 1.4f : v) + inheritVelocity;
            rb.angularVelocity = Random.insideUnitSphere * (real ? spin * 2.5f : spin);
        }
    }

    /// <summary>
    /// A fired case does not come to rest on its end: its rounded collider and the physics' contact margin, both larger than a
    /// case is thick, let it stand. While it touches something with its length up it is tipped over, and set rolling a little.
    /// Only the drawn case moves; it is on the debris layer.
    /// </summary>
    public sealed class LR2CaseRest : MonoBehaviour
    {
        private Rigidbody _rb;

        private void OnEnable()
        {
            if (_rb == null) _rb = GetComponent<Rigidbody>();
            if (_rb != null) _rb.sleepThreshold = 1e-6f;      // it is not left to fall asleep while it still stands
        }

        private void OnCollisionEnter(Collision c) => Tip(c);
        private void OnCollisionStay(Collision c) => Tip(c);

        private void Tip(Collision c)
        {
            if (_rb == null || c.contactCount == 0) return;
            Vector3 n = c.GetContact(0).normal, axis = transform.up;
            float up = Vector3.Dot(axis, n);
            if (n.y < 0.7f) return;      // a wall
            if (Mathf.Abs(up) < 0.25f) { _rb.sleepThreshold = Physics.sleepThreshold; return; }      // it lies: the physics may let it sleep
            Vector3 over = Vector3.Cross(n, axis);
            if (over.sqrMagnitude < 1e-4f) over = Vector3.Cross(n, transform.right);     // dead upright: any way down will do
            // turn the long axis down into the floor's plane, and keep a little roll about it
            _rb.angularVelocity = over.normalized * (up > 0f ? 14f : -14f) + axis * ((GetHashCode() & 1) == 0 ? 5f : -5f);
        }
    }
}
