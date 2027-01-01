using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using LR2.Core;
using LR2.FX;
using LR2.Weapons;
using UnityEngine;

namespace LR2.World
{
    internal sealed partial class LR2PairShots
    {
        /// <summary>
        /// <c>-lr2PairParts nearblast</c> (with <c>-lr2Look -lr2WeaponFxV2 -lr2BlastV2</c>; <c>-lr2NearStorm</c> with <c>-lr2DarkAt 0.5</c>
        /// for the storm): blasts close to the watcher as the screen shows them, a picture every 50 ms for the first second, and what the
        /// exposure does. The first picture of the run without the player's own body and gun gives their outline (<c>mask_*.jpg</c>).
        /// <c>-lr2NearCases a,b</c> picks cases. Then the frame times of the same blasts without pictures (real time).
        /// </summary>
        private IEnumerator NearBlast(Vector3 outside, float outsideYaw)
        {
            var view = _player.ViewCamera;
            var drawer = _drawer.view;
            _drawer.view = null;
            view.targetTexture = null;
            view.ResetAspect();
            var weather = WeatherSystem.Instance;
            bool storm = LR2RunFlags.HasFlag("-lr2NearStorm");
            if (storm && weather != null) weather.ForceWeatherNow(WeatherKind.Thunderstorm);
            Alone(null);
            At(outside, outsideYaw, 2f);
            yield return Frames(storm ? 600 : 90);

            yield return Frames(30);
            yield return Grab("mask_with");
            var hidden = new List<Renderer>();
            foreach (var r in _player.GetComponentsInChildren<Renderer>())
                if (r.enabled) { r.enabled = false; hidden.Add(r); }
            yield return Frames(3);
            yield return Grab("mask_without");
            foreach (var r in hidden) if (r != null) r.enabled = true;      // one may have been destroyed meanwhile

            string only = LR2PresenterProbe.Arg("-lr2NearCases");
            var cases = new (string name, float dist, float side, int kind)[]
            {
                ("frag2", 1.8f, 40f, 0), ("frag3", 3f, 18f, 0), ("frag5", 5f, 14f, 0), ("frag6", 6f, 12f, 0), ("frag9", 9f, -14f, 0), ("frag12", 12f, 8f, 0), ("side3", 3f, 75f, 0), ("drum6", 6f, 14f, 1), ("wall", 3.5f, 0f, 2),
                ("beside1", 1.3f, -38f, 3), ("beside2", 2.1f, -32f, 3),      // 01-01: with -lr2NearAt x,y,z: on that spot of the map, wherever there is room to stand
            };
            string part = LR2PresenterProbe.Arg("-lr2NearPart");      // pictures, times: one half only
            // 01-01: -lr2NearHide Folds,Smoke,Cards: the first case again with one part of the blast left out at a time, to find what draws a cloud
            string hide = LR2PresenterProbe.Arg("-lr2NearHide");
            if (hide != null)
            {
                var more = new List<(string name, float dist, float side, int kind)>(cases);
                int first = more.FindIndex(x => only == null || Array.IndexOf(only.Split(','), x.name) >= 0);
                foreach (string h in hide.Split(',')) { var x = cases[first]; x.name += "-no" + h; more.Add(x); if (only != null) only += "," + x.name; }
                cases = more.ToArray();
            }
            foreach (bool timed in new[] { false, true })
                foreach (var c in cases)
                {
                    if (part != null && part != (timed ? "times" : "pictures")) continue;
                    if (only != null && Array.IndexOf(only.Split(','), c.name) < 0) continue;
                    Vector3 stand = outside, at;
                    float yaw = outsideYaw;
                    if (c.kind == 3)
                    {
                        string where = LR2PresenterProbe.Arg("-lr2NearAt");
                        at = outside + Quaternion.Euler(0f, outsideYaw + c.side, 0f) * Vector3.forward * c.dist;
                        if (where != null)
                        {
                            var n = Array.ConvertAll(where.Split(','), w => float.Parse(w, System.Globalization.CultureInfo.InvariantCulture));
                            at = new Vector3(n[0], n[1], n[2]);
                            float far = -1f;
                            for (int i = 0; i < 24; i++)       // he stands there and looks past it to where he sees farthest
                            {
                                float look = i * 15f;
                                Vector3 place = at - Quaternion.Euler(0f, look + c.side, 0f) * Vector3.forward * c.dist;
                                if (Physics.CheckCapsule(place + Vector3.up * 0.6f, place + Vector3.up * 1.6f, 0.3f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) ||
                                    Physics.Linecast(at + Vector3.up * 0.4f, place + Vector3.up * 1.5f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
                                float sees = Physics.Raycast(place + Vector3.up * 1.6f, Quaternion.Euler(0f, look, 0f) * Vector3.forward, out var end, 12f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) ? end.distance : 12f;
                                if (sees > far) { far = sees; stand = place; yaw = look; }
                            }
                            Debug.Log(FormattableString.Invariant($"[LR2] NEARBLAST {c.name}: he stands at {stand:0.00}, looks {yaw:0}, sees {far:0.0} m"));
                        }
                    }
                    else if (c.kind == 2)
                    {
                        Vector3 s = default, face = default;
                        bool found = false;
                        foreach (var box in WallsByDistance(outside, 3f, 2.4f, null))
                            if (ClearStand(box, outside, 5f, out s, out face)) { found = true; break; }
                        if (!found) { Debug.Log("[LR2] NEARBLAST wall: no wall with room on this map"); continue; }
                        stand = s;
                        yaw = Mathf.Atan2(face.x, face.z) * Mathf.Rad2Deg;
                        at = Physics.Raycast(s + Vector3.up * 1f, face, out var hit, 8f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)
                            ? hit.point - face * 0.35f : s + face * c.dist;
                    }
                    else at = outside + Quaternion.Euler(0f, outsideYaw + c.side, 0f) * Vector3.forward * c.dist;
                    if (Physics.Raycast(at + Vector3.up * 1.5f, Vector3.down, out var floor, 5f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) at = floor.point;
                    At(stand, yaw, 2f);
                    yield return Frames(timed ? 120 : 240);
                    float eye = Vector3.Distance(view.transform.position, at);
                    if (timed) { yield return TimeBlast(c.name, c.kind, at); }
                    else
                    {
                        yield return Grab(c.name + "_before");
                        Debug.Log(FormattableString.Invariant($"[LR2] NEARBLAST {c.name}: blast {eye:0.0} m from the eye, EV before {LR2AimExposure.Read:0.00}, open sky {LR2ParticleLightSync.OpenLux:0} lux, sun share {LR2ParticleLightSync.SunShare:0.00}"));
                        int no = c.name.IndexOf("-no", StringComparison.Ordinal);
                        string left = no < 0 ? null : c.name.Substring(no + 3);
                        if (left != null) LR2Blast.DebugHide(left, true);
                        Fire(c.kind, at);
                        float t0 = Time.time;
                        var log = new System.Text.StringBuilder($"[LR2] NEARBLAST {c.name} EV");
                        for (int f = 1; f <= 180; f++)
                        {
                            yield return new WaitForEndOfFrame();
                            float t = Time.time - t0;
                            bool take = f <= (c.kind == 3 ? 20 : 4) || (f <= 60 ? f % 3 == 1 : f == 76 || f == 91 || f == 121 || f == 180);
                            if (take)
                            {
                                Save(Path.Combine(_folder, $"{c.name}_{f:000}.jpg"));
                                log.Append(FormattableString.Invariant($" {f}:{LR2AimExposure.Read:0.00}"));
                            }
                        }
                        if (left != null) LR2Blast.DebugHide(left, false);
                        Debug.Log(log.ToString());
                    }
                    yield return Frames(420);
                }
            _drawer.view = drawer;
            Use(drawer);
        }

        private static void Fire(int kind, Vector3 at)
        {
            if (kind == 1) LR2Blast.Fuel(at + Vector3.up * 0.5f, 1f);
            else LR2Grenade.ReplayBlast(at + Vector3.up * 0.1f);
        }

        private IEnumerator TimeBlast(string name, int kind, Vector3 at)
        {
            float step = Time.captureDeltaTime;
            Time.captureDeltaTime = 0f;
            yield return Frames(120);
            var before = new float[120];
            for (int i = 0; i < before.Length; i++) { yield return null; before[i] = Time.unscaledDeltaTime * 1000f; }
            Fire(kind, at);
            var after = new float[120];
            for (int i = 0; i < after.Length; i++) { yield return null; after[i] = Time.unscaledDeltaTime * 1000f; }
            Array.Sort(before);
            Array.Sort(after);
            Debug.Log(FormattableString.Invariant($"[LR2] NEARBLAST {name} frame ms: before median {before[60]:0.00}, high {before[114]:0.00}; 120 frames of the blast median {after[60]:0.00}, high {after[114]:0.00}, worst {after[119]:0.00}"));
            Time.captureDeltaTime = step;
        }

        private IEnumerator Grab(string name)
        {
            yield return new WaitForEndOfFrame();
            Save(Path.Combine(_folder, name + ".jpg"));
        }

        private static void Save(string path)
        {
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(path, tex.EncodeToJPG(92));
            UnityEngine.Object.Destroy(tex);
        }
    }
}
