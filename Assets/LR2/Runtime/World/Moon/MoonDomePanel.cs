using LR2.Combat;
using UnityEngine;

namespace LR2.World.Moon
{
    /// <summary>B434: targetable glass canopy panel on a pressurized lunar dome; forwards hits to <see cref="MoonDomeBreach"/>.</summary>
    public sealed class MoonDomePanel : MonoBehaviour, IDamageable
    {
        public MoonDomeBreach breach;
        public MeshRenderer panelRenderer;
        /// <summary>Middle of the pane field: where the air goes out.</summary>
        public Vector3 at;
        /// <summary>One mesh a pane, map space; drawn and hit as one until some break.</summary>
        public System.Collections.Generic.List<(Vector3 mid, Mesh mesh)> panes = new System.Collections.Generic.List<(Vector3, Mesh)>();
        private Vector3 _hit;
        private bool _wasHit;

        public void Join()
        {
            var into = GetComponent<MeshFilter>().sharedMesh;
            var parts = new CombineInstance[panes.Count];
            for (int i = 0; i < parts.Length; i++) parts[i] = new CombineInstance { mesh = panes[i].mesh, transform = Matrix4x4.identity };
            into.Clear();
            if (parts.Length > 0) into.CombineMeshes(parts, true, true);
            var col = GetComponent<MeshCollider>();
            col.sharedMesh = null;
            if (parts.Length > 0) col.sharedMesh = into;
        }

        /// <summary>The panes near the last hit fall out. Returns where the air goes.</summary>
        public Vector3 Shatter()
        {
            if (panes.Count == 0) return at;
            Vector3 from = _wasHit ? _hit : at, near = panes[0].mid;
            foreach (var p in panes) if ((p.mid - from).sqrMagnitude < (near - from).sqrMagnitude) near = p.mid;
            panes.RemoveAll(p => (p.mid - near).sqrMagnitude < 2.6f * 2.6f);
            Join();
            return near;
        }

        private void OnDestroy() { foreach (var p in panes) if (p.mesh != null) Destroy(p.mesh); }

        public bool CanBeDamaged => breach != null && breach.State < 2;

        public float ApplyDamage(ref DamageInfo info)
        {
            if (breach == null || breach.State >= 2) return 0f;
            _hit = info.point;
            _wasHit = true;
            float amt = info.type == DamageType.Explosion ? info.amount * 2.0f : info.amount;
            breach.DamagePanel(this, amt);
            return amt;
        }
    }
}
