using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using UnityEngine;
using UnityEngine.AI;

namespace LR2.World
{
    /// <summary>
    /// <c>-lr2PairParts bloodclip</c>: a film in first person with sound, made with real rounds of the player's own rifle
    /// (so the blood starts where the round struck). <c>-lr2BloodScenes sun:4,shade:9,inside:4,arm:3,own:4</c> (what : metres),
    /// <c>-lr2BloodSpot n</c> takes the n-th fitting place. A third part of a scene is its own place, a fourth are letters: h from the hip,
    /// a through the sight, w the man walks across, b three rounds in quick succession, q rounds at a quarter of the speed
    /// (<c>sun:6:3:hwb</c>); arm takes its light from a fifth (<c>arm:3:0:-:inside</c>). One file a scene (blood_N_what.mp4 and .f32) and stills.
    /// </summary>
    internal sealed partial class LR2PairShots
    {
        private static bool BloodRoom(Vector3 p) =>
            !Physics.CheckCapsule(p + Vector3.up * 0.5f, p + Vector3.up * 1.7f, 0.55f, LR2Layers.BulletMask, QueryTriggerInteraction.Ignore);

        private IEnumerator BloodClip()
        {
            var other = _others.Concat(Combatant.All).FirstOrDefault(c => c != null && c.IsAlive && !c.IsLocalPlayer && c.GetComponent<SoldierController>() != null);
            if (other == null) { Debug.Log("[LR2] BLOODCLIP: no live soldier"); yield break; }
            var man = other.GetComponent<SoldierController>();
            Alone(other);
            var him = new Puppet();
            var mine = new Puppet();
            var hisBefore = man.InputSource;
            var myBefore = _player.InputSource;
            man.InputSource = him;
            var floor = NavMesh.CalculateTriangulation();
            var weather = WeatherSystem.Instance;
            var view = _drawer.view;
            _drawer.view = null;                // the screen is filmed, as the game draws it
            view.targetTexture = null;
            view.ResetAspect();
            float[] g = { 0f };
            LR2FilmCapture cap = null;
            var mirror = man.GetComponent<GenericBoneMirror>();
            Transform Bone(HumanBodyBones h) => mirror != null && mirror.GetVisualBone(h) != null ? mirror.GetVisualBone(h) : LR2Bones.Get(man.Animator, h);

            // look with a lag, as a hand on a mouse
            Func<Vector3> target = null;
            float yaw = 0f, pitch = 0f, yawVel = 0f, pitchVel = 0f;
            void Aim(float smooth)
            {
                if (target == null) return;
                Vector3 to = target() - view.transform.position;
                float wy = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, wp = -Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg;
                if (smooth <= 0f) { yaw = wy; pitch = wp; }
                else
                {
                    yaw = Mathf.SmoothDampAngle(yaw, wy, ref yawVel, smooth, 400f, Time.deltaTime);
                    pitch = Mathf.SmoothDampAngle(pitch, wp, ref pitchVel, smooth, 400f, Time.deltaTime);
                }
                mine.now.aimYaw = yaw;
                mine.now.aimPitch = pitch;
            }

            IEnumerator Roll(float seconds, Action<int> at = null)
            {
                int n = Mathf.RoundToInt(seconds / Time.captureDeltaTime);
                for (int i = 0; i < n; i++)
                {
                    at?.Invoke(i);
                    Aim(0.07f);
                    if (cap != null) { AudioListener.volume = 1f; LR2FilmCapture.HideCanvases(true); }
                    yield return new WaitForEndOfFrame();
                    if (cap != null) { cap.Sound(); cap.Picture(); }
                    yield return null;
                }
            }

            if (LR2.Game.MatchManager.Instance != null && LR2.Game.MatchManager.Instance.Settings != null) LR2.Game.MatchManager.Instance.Settings.respawnDelay = 14f;      // the body stays for the film
            string scenes = LR2PresenterProbe.Arg("-lr2BloodScenes") ?? "sun:4,shade:9,inside:4,arm:3,own:4";
            int spot = (int)LR2RunFlags.Number("-lr2BloodSpot", 0f);
            int index = 0;
            foreach (string scene in scenes.Split(','))
            {
                string[] part = scene.Split(':');
                string what = part[0];
                float range = part.Length > 1 ? float.Parse(part[1], System.Globalization.CultureInfo.InvariantCulture) : 4f;
                string mods = part.Length > 3 ? part[3] : "";
                int nth = part.Length > 2 ? int.Parse(part[2]) : spot;
                string light = part.Length > 4 ? part[4] : what == "arm" || what == "own" ? "sun" : what;
                if (weather != null)
                {
                    weather.ForceWeatherNow(light == "storm" ? WeatherKind.Thunderstorm : WeatherKind.DuskClear);
                    if (light != "storm") weather.EndThunderRain();
                    else weather.StormFx?.Quiet(600f);
                }
                Time.captureDeltaTime = Step;
                yield return Frames(light == "storm" || light == "night" ? 900 : 180);
                Vector3 sun = weather != null && weather.SunLight != null ? -weather.SunLight.transform.forward : Vector3.up;
                Vector3 home = default, stand = default;
                int found = 0, triangles = floor.indices.Length / 3;
                for (int k = 0; k < triangles; k++)
                {
                    int t = (int)((long)k * 7919 % triangles) * 3;
                    Vector3 p = (floor.vertices[floor.indices[t]] + floor.vertices[floor.indices[t + 1]] + floor.vertices[floor.indices[t + 2]]) / 3f + Vector3.up * 0.05f;
                    if (!BloodPlaceFits(light, p, sun) || !BloodRoom(p) || !BloodViewer(p, range, out var v) || !BloodRoom(v)) continue;
                    if (found++ < nth) continue;
                    home = p; stand = v;
                    break;
                }
                if (home == default) { Debug.Log($"[LR2] BLOODCLIP: no place for {what}"); continue; }
                Vector3 back = stand - home;
                float face = Quaternion.LookRotation(new Vector3(back.x, 0f, back.z)).eulerAngles.y + (what == "arm" ? 90f : 25f);
                him.now = SoldierInput.Empty;
                him.now.absoluteLook = true;
                him.now.aimYaw = face;
                if (man.IsDead) man.Respawn(home, face); else man.Health.Revive();
                man.Teleport(home, face);
                man.SyncPositionImmediate(home, face, 0f);
                man.Health.MaxArmor = 0f;
                man.Health.Regenerate = false;
                LR2Dismember.ClearWounds(man);
                _player.Health.SetInvulnerable(600f);
                _player.Teleport(stand, face + 180f);
                _player.SyncPositionImmediate(stand, face + 180f, 0f);
                mine.now = SoldierInput.Empty;
                mine.now.absoluteLook = true;
                _player.InputSource = mine;
                var chest = Bone(HumanBodyBones.Chest);
                var forearm = Bone(HumanBodyBones.LeftLowerArm);
                var hand = Bone(HumanBodyBones.LeftHand);
                target = () => chest.position + Vector3.up * 0.04f;
                if (what == "arm") target = () => Vector3.Lerp(forearm.position, hand.position, 0.4f);
                Aim(0f);
                var gun = _player.ActiveFirearm;
                for (int i = 0; i < 100; i++) { Aim(0f); yield return null; }
                if (gun != null) gun.SetConfiguredScopeChoice(1);
                Debug.Log(FormattableString.Invariant($"[LR2] BLOODCLIP {what}: man at {home}, viewer at {stand}, {Vector3.Distance(home, stand):0.0} m, sun share {LR2ParticleLightSync.SunShare:0.00}, open lux {LR2ParticleLightSync.OpenLux:0}"));
                Debug.Log("[LR2] BLOODCLIP " + LR2HitFx.LightCost(home + Vector3.up * 1.3f));

                string path = Path.Combine(_folder, $"blood_{index++}_{what}");
                Time.captureDeltaTime = 1f / 30f;
                cap = new LR2FilmCapture("BLOODCLIP");
                cap.Open(path, "ffmpeg", "-c:v libx264 -preset veryfast -crf 16 -pix_fmt yuv420p", 30, true);
                int frame = 0;
                bool walks = mods.Contains("w");
                IEnumerator Take(float seconds, Action<int> at = null) => Roll(seconds, i =>
                {
                    at?.Invoke(i);
                    if (walks) him.now.move = man.IsDead ? Vector2.zero : new Vector2(frame / 36 % 2 == 0 ? 0.45f : -0.45f, 0f);
                    frame++;
                });
                // rounds one by one, with a still 2, 6 and 18 frames after each
                IEnumerator Rounds(int count, float pause)
                {
                    for (int r = 0; r < count && !man.IsDead; r++)
                    {
                        float before = man.Health.Current;
                        int shot = r;
                        yield return Take(pause, i =>
                        {
                            mine.now.fire = i == 0;
                            if (i == 3) Debug.Log($"[LR2] BLOODCLIP {what} round {shot}: health {before:0} -> {man.Health.Current:0}{(man.IsDead ? ", dead" : "")} | {BloodSeen(man.transform.position)} | light {LR2HitFx.LastLight}, sky lux {LR2ParticleLightSync.SkyLux:0}, open lux {LR2ParticleLightSync.OpenLux:0}");
                            if (i == 3 || i == 7 || i == 19) LR2FilmCapture.Still($"{path}_{shot}_{i:00}.jpg", 93);
                        });
                    }
                }

                if (what == "own")
                {
                    yield return Take(0.5f);
                    var me = _player.Health;
                    float armour = me.MaxArmor;
                    me.MaxArmor = 0f;
                    me.Regenerate = false;
                    UnityEngine.Random.InitState(5150);
                    me.CancelSpawnProtection();
                    Vector3 way = -(Quaternion.Euler(0f, _player.Yaw, 0f) * Vector3.forward);
                    foreach (var (a, b) in new[] { (HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand), (HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand) })
                    {
                        var info = new DamageInfo { amount = 15f, type = DamageType.Bullet, zone = HitZone.Arm, point = Vector3.Lerp(LR2Bones.Get(_player.Animator, a).position, LR2Bones.Get(_player.Animator, b).position, 0.4f), normal = -way, direction = way, force = 20f, weaponName = "wound test" };
                        me.ApplyDamage(ref info);
                    }
                    GunBloodFX.Instance?.TestBlood();
                    GunBloodFX.Instance?.TestBlood();
                    float y0 = yaw, p0 = pitch;
                    target = null;
                    yield return Take(1.2f);
                    LR2FilmCapture.Still($"{path}_fresh.jpg", 93);
                    yield return Take(2.5f, i => { mine.now.aimYaw = y0 + 14f * Mathf.Sin(i / 75f * Mathf.PI * 2f); mine.now.aimPitch = p0 + 22f * Mathf.Sin(i / 75f * Mathf.PI); });
                    LR2FilmCapture.Still($"{path}_later.jpg", 93);
                    me.Revive();
                    me.MaxArmor = armour;
                }
                else
                {
                    yield return Take(0.5f);
                    mine.now.aim = mods.Contains("a") || range > 9f && !mods.Contains("h");
                    yield return Take(0.6f);
                    if (what == "arm")
                    {
                        yield return Rounds(7, 0.4f);
                        // the stump left of the gun, and a step toward it
                        var upper = Bone(HumanBodyBones.LeftUpperArm);
                        target = () => Vector3.Lerp(chest.position, upper.position, 0.7f) + Vector3.ProjectOnPlane(view.transform.right, Vector3.up).normalized * 0.45f;
                        mine.now.aim = false;
                        yield return Take(0.7f);
                        mine.now.move = new Vector2(0f, 0.45f);
                        yield return Take(0.5f);
                        mine.now.move = Vector2.zero;
                        yield return Take(2.6f);
                    }
                    else
                    {
                        if (mods.Contains("q"))
                        {
                            Time.captureDeltaTime = 1f / 120f;
                            yield return Rounds(1, 1.0f);
                            Time.captureDeltaTime = 1f / 30f;
                            yield return Take(0.2f);
                        }
                        else if (mods.Contains("b"))
                        {
                            yield return Rounds(1, 1.0f);
                            yield return Rounds(3, 0.14f);
                            yield return Take(1.2f);
                        }
                        else yield return Rounds(3, 0.9f);
                        mine.now.aim = false;
                        yield return Take(0.5f);
                    }
                }
                mine.now.fire = mine.now.aim = false;
                cap.Close();
                cap = null;
                LR2FilmCapture.HideCanvases(false);
                Debug.Log($"[LR2] BLOODCLIP {what}: {frame} frames");
                Time.captureDeltaTime = Step;
            }
            man.InputSource = hisBefore;
            _player.InputSource = myBefore;
            _drawer.view = view;
            view.targetTexture = _rt;
            view.aspect = _rt.width / (float)_rt.height;
            Alone(null);
        }

        private static readonly ParticleSystem.Particle[] s_bloodBuf = new ParticleSystem.Particle[512];

        /// <summary>For the log: the blood in the air near a place, per kind of system: how many, how large, how opaque.</summary>
        private static string BloodSeen(Vector3 at)
        {
            var sum = new SortedDictionary<string, (int n, float size, float alpha)>();
            foreach (var ps in UnityEngine.Object.FindObjectsByType<ParticleSystem>(FindObjectsInactive.Exclude))
            {
                var r = ps.GetComponent<ParticleSystemRenderer>();
                if (r == null || r.sharedMaterial == null || !r.sharedMaterial.name.StartsWith("LR2 Blood", StringComparison.Ordinal)) continue;
                if ((ps.transform.position - at).sqrMagnitude > 25f) continue;
                int n = ps.GetParticles(s_bloodBuf);
                sum.TryGetValue(ps.name, out var v);
                for (int i = 0; i < n; i++)
                {
                    v.n++;
                    v.size += s_bloodBuf[i].GetCurrentSize(ps) * ps.transform.lossyScale.x;
                    v.alpha += s_bloodBuf[i].GetCurrentColor(ps).a / 255f;
                }
                sum[ps.name] = v;
            }
            return string.Join("; ", sum.Select(k => FormattableString.Invariant($"{k.Key} {k.Value.n} size {k.Value.size / Mathf.Max(1, k.Value.n):0.00} alpha {k.Value.alpha / Mathf.Max(1, k.Value.n):0.00}")));
        }
    }
}
