using System.Collections.Generic;
using LR2.Core;
using UnityEngine;

namespace LR2.World.Desert
{
    /// <summary>Run time of the small things: litter is drawn only near the eye, tumbleweeds roll with the wind. Look only.</summary>
    public sealed class DesertLifeRun : MonoBehaviour
    {
        private const float NearTo = 36f;
        private readonly List<Renderer> _near = new List<Renderer>(64);
        private Bounds[] _box;
        private readonly List<Weed> _weeds = new List<Weed>(8);
        private int _at;

        private sealed class Weed
        {
            public Transform t; public Vector3 home, at, way; public float radius, phase, speed, wait, nextRay, hop;
        }

        public void Near(Renderer r) => _near.Add(r);

        // plants further off cast no shadow: the eye does not miss it and the sun's maps are spared
        private const float ShadowTo = 40f;
        private readonly List<Renderer> _shade = new List<Renderer>(64);
        private int _shadeAt;
        public void Shade(Renderer r) => _shade.Add(r);

        public void Roll(Transform t, float radius, int n)
        {
            var w = new Weed { t = t, home = t.position, at = t.position, radius = radius, phase = n * 2.1f, speed = 1.4f + 0.35f * (n % 4), wait = 3f + n * 4.3f };
            w.way = new Vector3(1f, 0f, 0.22f + 0.13f * (n % 3 - 1)).normalized;
            _weeds.Add(w);
        }

        private void LateUpdate()
        {
            Camera cam = LR2Math.CachedMainCamera();
            if (cam == null) return;
            Vector3 eye = cam.transform.position;
            if (_box == null && _near.Count > 0)
            {
                _box = new Bounds[_near.Count];
                for (int i = 0; i < _box.Length; i++) { _box[i] = _near[i].bounds; _near[i].enabled = _box[i].SqrDistance(eye) < NearTo * NearTo; }
            }
            // a few squares a frame
            for (int k = 0; k < 4 && _box != null; k++)
            {
                _at = (_at + 1) % _box.Length;
                if (_near[_at] != null) _near[_at].enabled = _box[_at].SqrDistance(eye) < NearTo * NearTo;
            }
            for (int k = 0; k < 3 && _shade.Count > 0; k++)
            {
                _shadeAt = (_shadeAt + 1) % _shade.Count;
                var r = _shade[_shadeAt];
                if (r != null) r.shadowCastingMode = r.bounds.SqrDistance(eye) < ShadowTo * ShadowTo ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            float dt = Time.deltaTime;
            float wind = WeatherSystem.Instance != null ? WeatherSystem.Wind : 0.3f;
            for (int i = 0; i < _weeds.Count; i++) Move(_weeds[i], dt, wind);
        }

        private static void Move(Weed w, float dt, float wind)
        {
            if (w.t == null) return;
            if (w.wait > 0f) { w.wait -= dt; return; }
            float gust = 0.45f + 0.55f * Mathf.Sin(Time.time * 0.37f + w.phase) + wind;
            if (gust < 0.45f) return;
            float v = w.speed * gust;
            if (Time.time >= w.nextRay)
            {
                w.nextRay = Time.time + 0.2f;
                if (Physics.Raycast(w.at + Vector3.up * w.radius, w.way, w.radius + v * 0.25f, LR2Layers.ToMask(LR2Layers.Default, LR2Layers.Obstacle)))
                {
                    // caught on something: lies there, then goes off to one side
                    w.wait = 2f + (w.phase % 3f);
                    w.way = Quaternion.Euler(0f, Mathf.Sin(Time.time + w.phase) > 0f ? 70f : -70f, 0f) * w.way;
                    return;
                }
            }
            w.at += w.way * (v * dt);
            w.hop += dt * v * 1.7f;
            if (Mathf.Abs(w.at.x) > 66f || Mathf.Abs(w.at.z) > 60f) { w.at = w.home; w.way = new Vector3(1f, 0f, 0.2f).normalized; w.wait = 6f; }
            float y = DesertPlan.GroundY(w.at.x, w.at.z) + w.radius * 0.85f + Mathf.Abs(Mathf.Sin(w.hop + w.phase)) * 0.22f * Mathf.Clamp01(gust - 0.4f);
            w.t.position = new Vector3(w.at.x, y, w.at.z);
            w.t.Rotate(Vector3.Cross(Vector3.up, w.way), v / w.radius * Mathf.Rad2Deg * dt, Space.World);
        }
    }
}
