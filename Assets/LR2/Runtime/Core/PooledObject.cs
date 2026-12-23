using UnityEngine;

namespace LR2.Core
{
    [DisallowMultipleComponent]
    public sealed class PooledObject : MonoBehaviour
    {
        internal GameObject prefab;
        internal float despawnAt = -1f;
        private ParticleSystem[] _particles;
        private TrailRenderer[] _trails;

        internal void OnSpawned(float lifetime)
        {
            despawnAt = lifetime > 0f ? Time.time + lifetime : -1f;
            if (_particles == null)
            {
                _particles = GetComponentsInChildren<ParticleSystem>(true);
                foreach (var p in _particles)       // a pack effect may remove its parts when they have played: a pooled one is used again
                {
                    var main = p.main;
                    if (main.stopAction == ParticleSystemStopAction.Destroy) main.stopAction = ParticleSystemStopAction.None;
                }
            }
            _trails ??= GetComponentsInChildren<TrailRenderer>(true);
            foreach (var t in _trails) if (t != null) t.Clear();
            foreach (var p in _particles)
            {
                if (p == null) continue;
                p.Clear(true);
                p.Play(true);
            }
        }

        private void Update()
        {
            if (despawnAt > 0f && Time.time >= despawnAt) LR2Pool.Despawn(gameObject);
        }
    }
}
