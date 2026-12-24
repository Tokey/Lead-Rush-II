using System;
using LR2.AI;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    /// <summary>One part of the modular dumpster (see <see cref="LR2ModularDumpster"/>): its own hit points, wear and fall.</summary>
    public sealed class LR2DumpsterPart : MonoBehaviour, IDamageable
    {
        public enum Kind { Side, End, Floor, Rim, Bag }
        public Kind kind;
        public float maxHealth = 140f;
        public SurfaceType surface = SurfaceType.Metal;
        [NonSerialized] public LR2ModularDumpster owner;

        private float _hp;
        private int _stage;
        private Rigidbody _rb;
        private float _settleAt, _fadeAt, _fadeFrom;
        private Vector3 _scale0;
        private MaterialPropertyBlock _mpb;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        // for the match log: where the part hung before any part came off (each one that leaves shifts the sibling numbers)
        private Transform _home;
        private int _homeIndex;

        public bool Detached { get; private set; }
        public bool CanBeDamaged => !Detached;

        private void Awake()
        {
            _hp = Mathf.Max(1f, maxHealth);
            _home = transform.parent;
            _homeIndex = transform.GetSiblingIndex();
        }

        public float ApplyDamage(ref DamageInfo info)
        {
            if (Detached) return 0f;
            bool blast = info.type == DamageType.Explosion;
            float k = blast ? 2.4f : (kind == Kind.Floor || kind == Kind.Rim ? 0.25f : 1f);
            float applied = Mathf.Min(_hp, Mathf.Max(0f, info.amount * k));
            if (NetWorld.Holds(this)) applied = Mathf.Min(applied, Mathf.Max(0f, _hp - 1f));    // B329: the server says when it comes off
            _hp -= applied;
            if (_hp <= 0f)
            {
                owner?.OnPartBroken(this, info);
                if (!Detached) Detach(info, false);
            }
            else Wear();
            return applied;
        }

        private void Wear()
        {
            float f = _hp / Mathf.Max(1f, maxHealth);
            int stage = f <= 0.3f ? 2 : f <= 0.6f ? 1 : 0;
            if (stage <= _stage) return;
            _stage = stage;
            var r = GetComponent<Renderer>();
            if (r == null) return;
            var mat = r.sharedMaterial;
            Color c = mat != null && mat.HasProperty(BaseColorId) ? mat.GetColor(BaseColorId) : Color.white;
            float t = stage == 1 ? 0.78f : 0.58f;
            _mpb ??= new MaterialPropertyBlock();
            r.GetPropertyBlock(_mpb);
            _mpb.SetColor(BaseColorId, new Color(c.r * t, c.g * t * 0.96f, c.b * t * 0.92f, c.a));
            r.SetPropertyBlock(_mpb);
        }

        /// <summary>Tears the part off: it becomes a physics piece, stops carving, settles into rubble and later shrinks away.</summary>
        public void Detach(in DamageInfo info, bool collapse)
        {
            if (Detached) return;
            Detached = true;
            foreach (var o in GetComponents<NavMeshObstacle>()) o.enabled = false;
            var rend = GetComponent<Renderer>();
            Bounds b = rend != null ? rend.bounds : new Bounds(transform.position, Vector3.one * 0.5f);
            Vector3 center = b.center;
            Vector3 ownerCenter = owner != null ? owner.transform.position : center;

            if (GameEvents.WorldLogWanted) GameEvents.RaiseWorldLog(BreakRow(center, info.type == DamageType.Explosion, collapse, info.attacker));   // before the part leaves its place in the hierarchy
            if (NetWorld.Decides) NetWorld.Broken(this, info, collapse);

            transform.SetParent(null, true);
            gameObject.layer = LR2Layers.Debris;
            var mc = GetComponent<MeshCollider>();
            if (mc != null) mc.convex = true;
            _rb = gameObject.AddComponent<Rigidbody>();
            _rb.mass = kind switch { Kind.Floor => 90f, Kind.End => 55f, Kind.Side => 45f, Kind.Rim => 40f, _ => 8f };
            _rb.linearDamping = 0.15f;
            _rb.angularDamping = 0.4f;

            bool blast = info.type == DamageType.Explosion;
            Vector3 dir = info.direction.sqrMagnitude > 0.01f ? info.direction.normalized : center - ownerCenter;
            Vector3 away = center - ownerCenter;
            away.y = 0f;
            if (away.sqrMagnitude > 0.01f) dir = (dir.normalized + away.normalized).normalized;
            float push = blast ? 5.5f : collapse ? 1.2f : 2.4f;
            _rb.AddForce(dir * push + Vector3.up * (blast ? 3.5f : 1.0f), ForceMode.VelocityChange);
            var rnd = new System.Random(GetEntityId().GetHashCode());
            _rb.AddTorque(new Vector3((float)rnd.NextDouble() - 0.5f, (float)rnd.NextDouble() - 0.5f, (float)rnd.NextDouble() - 0.5f) * (blast ? 6f : 2.5f), ForceMode.VelocityChange);

            if (!collapse || kind != Kind.Bag)
            {
                ImpactSystem.SpawnBulletImpact(center, Vector3.up, dir, surface, true, null, false);
                if (!collapse) LR2BreakSounds.Play(surface, center, b.size, blast);
            }
            LR2RainImpacts.Invalidate(b);
            _settleAt = Time.time + 5f;
            _fadeAt = Time.time + (kind == Kind.Bag ? 14f : 30f);
            _scale0 = transform.localScale;
        }

        private WorldLogEvent BreakRow(Vector3 center, bool blast, bool collapse, Combatant by) => new WorldLogEvent
        {
            type = "PROP_BREAK", actor = by, position = center,
            item = (_home != null ? WallBreach.PathOf(_home, true) + "/" : "") + name + "#" + _homeIndex,
            extra = collapse ? "by=collapse" : blast ? "by=blast" : "by=bullet"
        };

        /// <summary>B329: the server of a network match says that it came off. A collapse takes every part that still hangs with it, as there.</summary>
        internal void NetDetach(bool blast, bool collapse, Vector3 dir, Combatant by)
        {
            if (Detached) return;
            var info = new DamageInfo { type = blast ? DamageType.Explosion : DamageType.Bullet, attacker = by, direction = dir, normal = -dir, point = transform.position };
            if (collapse && owner != null) owner.NetCollapse(info);
            Detach(info, collapse);
        }

        /// <summary>It came off before this PC came into the match: it is gone, without a sound. Its row for the match log.</summary>
        internal WorldLogEvent NetGone(bool blast, bool collapse)
        {
            var rend = GetComponent<Renderer>();
            var row = BreakRow(rend != null ? rend.bounds.center : transform.position, blast, collapse, null);
            if (collapse && owner != null) owner.NetCollapsed();
            Detached = true;
            gameObject.SetActive(false);
            return row;
        }

        private void Update()
        {
            if (!Detached) return;
            if (_rb != null && !_rb.isKinematic && Time.time > _settleAt && (_rb.IsSleeping() || Time.time > _settleAt + 4f))
                _rb.isKinematic = true;     // settled: static rubble, no more physics cost
            if (Time.time < _fadeAt) return;
            if (_fadeFrom <= 0f) _fadeFrom = Time.time;
            float t = (Time.time - _fadeFrom) / 1.5f;
            if (t >= 1f) { gameObject.SetActive(false); return; }
            transform.localScale = _scale0 * (1f - t);
        }
    }
}
