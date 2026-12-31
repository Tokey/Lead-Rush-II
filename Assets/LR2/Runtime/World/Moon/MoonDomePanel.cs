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

        public bool CanBeDamaged => breach != null && breach.State < 2;

        public float ApplyDamage(ref DamageInfo info)
        {
            if (breach == null || breach.State >= 2) return 0f;
            float amt = info.type == DamageType.Explosion ? info.amount * 2.0f : info.amount;
            breach.DamagePanel(this, amt);
            return amt;
        }
    }
}
