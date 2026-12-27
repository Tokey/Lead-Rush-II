using System;
using System.Collections.Generic;
using LR2.Characters;
using LR2.Core;
using LR2.Game;
using UnityEngine;

namespace LR2.World
{
    public partial class LR2FilmStage
    {
        [Serializable] public class Key
        {
            public float t, fov = 50f, roll, lookUp = 1.3f;
            public float[] pos, look;
            public string lookAt = "", anchor = "";
            public bool abs;                                // heights are the map's own, not above the ground under the key
        }
        [Serializable] public class Kick { public float t, deg = 0.6f, decay = 0.5f; }
        [Serializable] public class Cam
        {
            public string mode = "spline", actor = "";      // spline, attach (keys in the actor's own frame), eyes
            public float lag = 0.12f, handheld = 0.15f;     // seconds of weight; degrees of unsteadiness
            public float wide = 1f;                         // eyes: the picture this many times as wide (an upright reel shows only the middle of a player's view)
            public List<Key> keys = new List<Key>();
            public List<Kick> kicks = new List<Kick>();
        }

        private readonly List<Vector3> _camPos = new List<Vector3>(), _camLook = new List<Vector3>();
        private Vector3 _eye, _aim, _eyeVel, _aimVel;
        private bool _camFresh;
        private int _kick;
        private float _camTime, _followYaw, _followVel;

        private void PlanCamera(Shot s)
        {
            var c = s.camera;
            c.keys.Sort((x, y) => x.t.CompareTo(y.t));
            _camPos.Clear();
            _camLook.Clear();
            _camFresh = true;
            _kick = 0;
            c.kicks.Sort((x, y) => x.t.CompareTo(y.t));
            var spec = SpectatorCamera.Instance;
            if (c.mode == "eyes")
            {
                if (_byId.TryGetValue(c.actor, out var p)) { spec.SetTarget(p.body); spec.SetViewTransient((int)SpectatorCamera.ViewMode.Eye); }
                else Problem("camera eyes: no actor " + c.actor);
                return;
            }
            if (c.keys.Count == 0) { Problem("the camera has no keys"); return; }
            bool attach = c.mode == "attach";
            if (attach && !_byId.ContainsKey(c.actor)) Problem("camera attach: no actor " + c.actor);
            foreach (var k in c.keys)
            {
                // attach: offsets in the actor's frame; else places of the map, the camera's height above the ground under the key
                _camPos.Add(attach ? V(k.pos, new Vector3(0f, 1.5f, -3f)) : World(k.pos, k.anchor, !k.abs));
                _camLook.Add(attach ? V(k.look, new Vector3(0f, 1.4f, 2f)) : World(k.look, k.anchor, !k.abs));
            }
        }

        /// <summary>A smooth curve through the keys: no corners, and it starts and ends at rest.</summary>
        private Spot Curve(List<Vector3> pts, float t)
        {
            var keys = _shot.camera.keys;
            int n = keys.Count;
            if (n == 1 || t <= keys[0].t) return new Spot(pts[0], 0, 0f);
            if (t >= keys[n - 1].t) return new Spot(pts[n - 1], n - 1, 0f);
            int i = 0;
            while (i < n - 2 && t > keys[i + 1].t) i++;
            float h = Mathf.Max(0.001f, keys[i + 1].t - keys[i].t), u = (t - keys[i].t) / h;
            Vector3 m0 = i == 0 ? Vector3.zero : (pts[i + 1] - pts[i - 1]) / Mathf.Max(0.001f, keys[i + 1].t - keys[i - 1].t);
            Vector3 m1 = i + 1 == n - 1 ? Vector3.zero : (pts[i + 2] - pts[i]) / Mathf.Max(0.001f, keys[i + 2].t - keys[i].t);
            float u2 = u * u, u3 = u2 * u;
            Vector3 p = (2f * u3 - 3f * u2 + 1f) * pts[i] + (u3 - 2f * u2 + u) * h * m0 + (-2f * u3 + 3f * u2) * pts[i + 1] + (u3 - u2) * h * m1;
            return new Spot(p, i, u);
        }

        private readonly struct Spot
        {
            public readonly Vector3 p; public readonly int i; public readonly float u;
            public Spot(Vector3 p, int i, float u) { this.p = p; this.i = i; this.u = u; }
        }

        private static float Noise(float t, float row) => (Mathf.PerlinNoise(t, row) - 0.5f) * 2f;

        internal void Shoot()
        {
            var spec = SpectatorCamera.Instance;
            if (!_clockRuns || spec == null) return;
            var s = _shot;
            Sun(s);
            var c = s.camera;
            if (c.mode == "eyes") while (_kick < c.kicks.Count && _t >= c.kicks[_kick].t) CameraShake.AddTrauma(c.kicks[_kick++].deg);     // deg is the game's own shake there, 0..1
            if ((c.mode == "eyes" || KillcamDirector.IsPlaying) && Mathf.Abs(c.wide - 1f) > 0.001f && c.wide > 0.1f)
                spec.Cam.fieldOfView = 2f * Mathf.Rad2Deg * Mathf.Atan(Mathf.Tan(spec.Cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * c.wide);
            if (c.mode == "eyes" || _camPos.Count == 0 || KillcamDirector.IsPlaying) return;
            float dt = Mathf.Max(0f, _t - _camTime);
            _camTime = _t;

            var at = Curve(_camPos, _t);
            var keys = c.keys;
            int i = at.i, j = Mathf.Min(keys.Count - 1, i + 1);
            float ease = Mathf.SmoothStep(0f, 1f, at.u);
            Vector3 want = at.p, look = Curve(_camLook, _t).p;

            Puppet held = null;
            if (c.mode == "attach" && _byId.TryGetValue(c.actor, out held))
            {
                float yaw = held.body.transform.eulerAngles.y;
                _followYaw = _camFresh ? yaw : Mathf.SmoothDampAngle(_followYaw, yaw, ref _followVel, 0.3f, 720f, Mathf.Max(0.0001f, dt));
                Quaternion turn = Quaternion.Euler(0f, _followYaw, 0f);
                want = held.body.transform.position + turn * want;
                look = held.body.transform.position + turn * look;
            }
            // a key may look at a soldier instead of a point; between two keys the two looks are blended
            Vector3 LookOf(int k, Vector3 or)
                => keys[k].lookAt.Length > 0 && _byId.TryGetValue(keys[k].lookAt, out var p) ? p.body.transform.position + Vector3.up * keys[k].lookUp : or;
            if (keys[i].lookAt.Length > 0 || keys[j].lookAt.Length > 0)
                look = Vector3.Lerp(LookOf(i, keys[i].lookAt.Length > 0 ? look : _camLook[i]), LookOf(j, keys[j].lookAt.Length > 0 ? look : _camLook[j]), ease);

            // weight: a critically damped follow of the keys' way. A camera held to a soldier has its weight in the turn only
            // (above): a lag of place would fall behind a sprinting man
            if (_camFresh || c.lag <= 0f || held != null) { _eye = want; _aim = look; _eyeVel = _aimVel = Vector3.zero; _camFresh = false; }
            else if (dt > 0f)
            {
                _eye = Vector3.SmoothDamp(_eye, want, ref _eyeVel, c.lag, Mathf.Infinity, dt);
                _aim = Vector3.SmoothDamp(_aim, look, ref _aimVel, c.lag, Mathf.Infinity, dt);
            }

            float time = _t + 40f;
            float pitch = Noise(time * 0.9f, 1.3f) * 0.7f + Noise(time * 2.6f, 4.1f) * 0.3f;
            float turnY = Noise(time * 0.8f, 7.7f) * 0.7f + Noise(time * 2.3f, 9.2f) * 0.3f;
            float tilt = Noise(time * 0.7f, 11.5f);
            Vector3 shake = new Vector3(pitch, turnY, tilt * 0.4f) * c.handheld;
            foreach (var k in c.kicks)
            {
                if (_t < k.t) continue;
                float a = k.deg * Mathf.Exp(-(_t - k.t) / Mathf.Max(0.02f, k.decay / 3f));
                shake += new Vector3(Noise(time * 14f, 15f), Noise(time * 14f, 19f), Noise(time * 11f, 23f) * 0.6f) * a;
            }
            float roll = Mathf.Lerp(keys[i].roll, keys[j].roll, ease);
            Vector3 dir = _aim - _eye;
            Quaternion q = Quaternion.LookRotation(dir.sqrMagnitude > 0.001f ? dir.normalized : Vector3.forward) * Quaternion.Euler(shake) * Quaternion.Euler(0f, 0f, roll);
            spec.transform.SetPositionAndRotation(_eye, q);
            spec.Cam.nearClipPlane = 0.05f;
            spec.Cam.fieldOfView = Mathf.Lerp(keys[i].fov, keys[j].fov, ease);
        }

        /// <summary>The shot's own sun angle, written after the weather's.</summary>
        private void Sun(Shot s)
        {
            var sun = WeatherSystem.Instance != null ? WeatherSystem.Instance.SunLight : null;
            if (sun == null || s.weather.sunElev <= Unset && s.weather.sunYaw <= Unset) return;
            var e = sun.transform.eulerAngles;
            sun.transform.rotation = Quaternion.Euler(s.weather.sunElev > Unset ? s.weather.sunElev : e.x, s.weather.sunYaw > Unset ? s.weather.sunYaw : e.y, 0f);
        }

        /// <summary><c>-lr2FilmEyeLog</c>: in an eyes shot, where the eye stands in the soldier's own frame, once a frame. For jumps of the view.</summary>
        private static readonly bool EyeLog = LR2RunFlags.HasFlag("-lr2FilmEyeLog");

        private void EyeRow(int frame)
        {
            if (!EyeLog || _shot.camera.mode != "eyes" || SpectatorCamera.Instance == null || !_byId.TryGetValue(_shot.camera.actor, out var p)) return;
            var body = p.body.transform;
            var eye = Quaternion.Inverse(Quaternion.Euler(0f, body.eulerAngles.y, 0f)) * (SpectatorCamera.Instance.transform.position - body.position);
            Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture, "[LR2] FILMEYE {0} {1} {2:0.0000} {3:0.0000} {4:0.0000} {5:0.0}", _shot.name, frame, eye.x, eye.y, eye.z, SpectatorCamera.Instance.transform.eulerAngles.x));
        }

        private void CameraCheck(int frame)
        {
            var spec = SpectatorCamera.Instance;
            if (_shot.camera.mode == "eyes" || spec == null) return;
            if (Physics.CheckSphere(spec.transform.position, 0.1f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                Problem($"camera inside or touching geometry around second {frame / _fps} of the clip");
        }

        /// <summary>On a still: who of the cast is in the picture and not behind a wall.</summary>
        private void Look(int frame)
        {
            var cam = SpectatorCamera.Instance.Cam;
            var seen = new List<string>();
            var not = new List<string>();
            foreach (var p in _cast)
            {
                Vector3 chest = ChestOf(p), v = cam.WorldToViewportPoint(chest);
                bool inside = v.z > 0f && v.x > 0f && v.x < 1f && v.y > 0f && v.y < 1f;
                bool hidden = inside && Physics.Linecast(cam.transform.position, chest, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore);
                (inside && !hidden ? seen : not).Add(p.def.id + (hidden ? " (behind something)" : ""));
            }
            Note("still", frame.ToString(), $"seen: {string.Join(" ", seen)} | not seen: {string.Join(" ", not)}");
        }
    }
}
