using System.Collections;
using LR2.Game;
using UnityEngine;

namespace LR2.World
{
    internal sealed partial class LR2PairShots
    {
        /// <summary>
        /// <c>-lr2PairParts drone</c> (with <c>-lr2Look</c>): the seeker drone held still in the open: from 1.5 m from all sides, from
        /// 4 m and 12 m, as the range target, and the same in a storm. <c>-lr2OldDrone</c> takes the plain ball.
        /// </summary>
        private IEnumerator DroneFilm(Vector3 outside, float outsideYaw)
        {
            var prefab = MatchManager.Instance != null ? MatchManager.Instance.OrbPrefab : null;
            if (prefab == null) { Debug.LogError("[LR2] PAIR SHOTS drone: this map has no drone"); yield break; }
            Alone(null);
            At(outside, outsideYaw);
            Vector3 ahead = Quaternion.Euler(0f, outsideYaw, 0f) * Vector3.forward, eye = outside + Vector3.up * 1.62f + ahead * 1.1f;
            var weather = WeatherSystem.Instance;
            var bounds = new Bounds(eye + ahead * 1.5f, Vector3.one);

            OrbDrone Make(bool range)
            {
                var orb = UnityEngine.Object.Instantiate(prefab, eye + ahead * 1.5f, Quaternion.identity).GetComponent<OrbDrone>();
                if (range) orb.ConfigureRangeTarget(bounds);
                orb.enabled = false;
                orb.Show();
                return orb;
            }
            // yaw: 0 looks at the camera; pitch: the nose down towards it
            void Turn(OrbDrone orb, float yaw, float pitch)
            {
                var shell = orb.transform.Find("Shell");
                if (shell != null) shell.rotation = Quaternion.Euler(pitch, outsideYaw + 180f + yaw, 0f);
            }

            foreach (string when in new[] { "day", "dark" })
            {
                if (when == "dark")
                {
                    if (weather == null) break;
                    if (!LR2.Core.LR2RunFlags.HasFlag("-lr2DarkAt")) WeatherSystem.s_darkAt = 0.5f;
                    weather.ForceWeatherNow(WeatherKind.Thunderstorm);
                    yield return Frames(540);
                    weather.StormFx?.Quiet(900f);
                }
                var drone = Make(false);
                yield return Frames(90);
                void Place(float far, float up) => drone.transform.position = eye + ahead * far + Vector3.up * up;
                _drawer.pose = Toward(eye, eye + ahead * 1.5f + Vector3.down * 0.1f);
                foreach (var (name, yaw, pitch) in new[] { ("front", 0f, 0f), ("quarter", 38f, 4f), ("side", 90f, 0f), ("back", 180f, 0f), ("back2", 225f, -6f), ("above", 20f, 34f), ("below", -35f, -38f) })
                {
                    Place(1.5f, -0.1f);
                    Turn(drone, yaw, pitch);
                    yield return Shot($"drone_{when}_{name}", 0.3f);
                }
                Turn(drone, 30f, 5f);
                Place(4f, -0.1f);
                yield return Shot($"drone_{when}_04m", 0.3f);
                Place(12f, -0.1f);
                yield return Shot($"drone_{when}_12m", 0.3f);
                UnityEngine.Object.Destroy(drone.gameObject);
                var target = Make(true);
                yield return Frames(90);
                Turn(target, 25f, 4f);
                target.transform.position = eye + ahead * 1.5f + Vector3.down * 0.1f;
                yield return Shot($"drone_{when}_range", 0.3f);
                target.transform.position = eye + ahead * 12f;
                yield return Shot($"drone_{when}_range_12m", 0.3f);
                UnityEngine.Object.Destroy(target.gameObject);
                _drawer.pose = null;
            }
        }
    }
}
