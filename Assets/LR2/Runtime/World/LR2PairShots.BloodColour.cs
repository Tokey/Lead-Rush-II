using System;
using System.Collections;
using System.Linq;
using LR2.AI;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using UnityEngine;
using UnityEngine.AI;

namespace LR2.World
{
    /// <summary>
    /// <c>-lr2PairParts bloodcolour</c>: the same hit seen in different light (<c>-lr2BloodLights sun,shade,inside,night,storm</c>; the night
    /// is a dark map with <c>-lr2DarkAt</c>), from 3, 12 and 40 m, 0.05, 0.2 and 0.6 s after. <c>-lr2BloodExtra dis,own,laser</c>: a limb
    /// coming off, the own sleeve and gun after hits, an enemy's laser sight seen from beside the beam. Pictures blood_*.png.
    /// </summary>
    internal sealed partial class LR2PairShots
    {
        private static bool BloodOpen(Vector3 from, Vector3 way, float far) => !Physics.Raycast(from, way, far, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore);

        private static bool BloodPlaceFits(string light, Vector3 p, Vector3 sun)
        {
            bool sunny = BloodOpen(p + Vector3.up * 1.3f, sun, 200f) && BloodOpen(p + Vector3.up * 0.3f, sun, 200f);
            bool sky = BloodOpen(p + Vector3.up * 1.6f, Vector3.up, 60f);
            if (light == "sun") return sunny && sky;
            if (light == "shade") return sky && !BloodOpen(p + Vector3.up * 1.3f, sun, 200f) && !BloodOpen(p + Vector3.up * 0.6f, sun, 200f)
                && !BloodOpen(p + Vector3.up * 1.3f, new Vector3(sun.x, 0f, sun.z).normalized, 6f);
            if (light == "inside")
            {
                if (BloodOpen(p + Vector3.up * 1.6f, Vector3.up, 7f) || BloodOpen(p + Vector3.up * 1.3f, sun, 60f)) return false;
                int walls = 0;
                for (int i = 0; i < 4; i++) if (!BloodOpen(p + Vector3.up * 1.3f, Quaternion.Euler(0f, i * 90f, 0f) * Vector3.forward, 9f)) walls++;
                return walls >= 3;
            }
            return sky;
        }

        /// <summary>A place to stand <paramref name="range"/> m from the man with a free line to him.</summary>
        private static bool BloodViewer(Vector3 man, float range, out Vector3 stand)
        {
            for (int i = 0; i < 36; i++)
            {
                Vector3 p = man + Quaternion.Euler(0f, i * 10f, 0f) * Vector3.forward * range;
                if (!NavMesh.SamplePosition(p, out var n, 1.5f, NavMesh.AllAreas)) continue;
                stand = n.position + Vector3.up * 0.05f;
                float d = Vector2.Distance(new Vector2(stand.x, stand.z), new Vector2(man.x, man.z));
                if (Mathf.Abs(d - range) > range * 0.08f + 0.2f || Mathf.Abs(stand.y - man.y) > 1.5f) continue;
                Vector3 eye = stand + Vector3.up * 1.6f;
                if (Physics.CheckCapsule(stand + Vector3.up * 0.45f, eye, 0.3f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
                bool clear = true;
                foreach (float h in new[] { 1.0f, 1.35f, 1.7f })
                    clear &= !Physics.Linecast(eye, man + Vector3.up * h, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore);
                if (clear) return true;
            }
            stand = default;
            return false;
        }

        /// <summary>A place for the man in the light asked for, from which the three distances are free, else the one with the most.</summary>
        private static bool BloodHome(string light, float[] ranges, NavMeshTriangulation floor, Vector3 sun, out Vector3 home, out Vector3[] stands, out float[] far)
        {
            // the man's place: one from which all three distances are free, else the one with the most
            home = default;
            stands = new Vector3[3];
            far = new float[3];
            int best = -1;
            int triangles = floor.indices.Length / 3;
            for (int k = 0; k < triangles && best < 3; k++)
            {
                int t = (int)((long)k * 7919 % triangles) * 3;
                Vector3 p = (floor.vertices[floor.indices[t]] + floor.vertices[floor.indices[t + 1]] + floor.vertices[floor.indices[t + 2]]) / 3f + Vector3.up * 0.05f;
                if (!BloodPlaceFits(light, p, sun) || Physics.CheckCapsule(p + Vector3.up * 0.5f, p + Vector3.up * 1.7f, 0.55f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
                var found = new Vector3[3];
                var got = new float[3];
                int n = 0;
                for (int r = 0; r < 3; r++)
                {
                    float d = ranges[r];
                    while (d > 1.5f && !BloodViewer(p, d, out found[r])) d *= 0.85f;
                    if (d <= 1.5f) break;
                    got[r] = d;
                    if (d == ranges[r]) n++;
                }
                if (got[0] > 0f && got[1] > 0f && got[2] > 0f && (n > best || n == best && got[2] > far[2])) { best = n; home = p; Array.Copy(found, stands, 3); Array.Copy(got, far, 3); }
            }
            return best >= 0;
        }

        private IEnumerator BloodColourFilm()
        {
            var other = _others.Concat(Combatant.All).FirstOrDefault(c => c != null && c.IsAlive && !c.IsLocalPlayer && c.GetComponent<SoldierController>() != null);
            if (other == null) { Debug.Log("[LR2] PAIR SHOTS blood: no live soldier"); yield break; }
            var man = other.GetComponent<SoldierController>();
            Alone(other);
            var puppet = new Puppet();
            var before = man.InputSource;
            man.InputSource = puppet;
            var hp = man.Health;
            var me = _player.Health;
            float armourWas = hp.MaxArmor, ownArmour = me.MaxArmor;
            string lights = LR2PresenterProbe.Arg("-lr2BloodLights") ?? "sun";
            string extra = LR2PresenterProbe.Arg("-lr2BloodExtra") ?? "";
            var floor = NavMesh.CalculateTriangulation();
            var weather = WeatherSystem.Instance;
            float[] ranges = { 3f, 12f, 40f };

            void HitAt(SoldierController who, HumanBodyBones a, HumanBodyBones b, float t, HitZone zone, float amount, Vector3 way, bool blood)
            {
                var mirror = who.GetComponent<GenericBoneMirror>();
                Transform Bone(HumanBodyBones h) => mirror != null && mirror.GetVisualBone(h) != null ? mirror.GetVisualBone(h) : LR2Bones.Get(who.Animator, h);
                Vector3 at = Vector3.Lerp(Bone(a).position, Bone(b).position, t) - way * 0.12f;
                who.Health.CancelSpawnProtection();
                var info = new DamageInfo { amount = amount, type = DamageType.Bullet, zone = zone, point = at, normal = -way, direction = way, force = 30f, weaponName = "wound test" };
                who.Health.ApplyDamage(ref info);
                if (blood) ImpactSystem.SpawnBlood(at, -way, way, false);
            }

            IEnumerator Fresh(Vector3 at, float yaw)
            {
                puppet.now = SoldierInput.Empty;
                puppet.now.absoluteLook = true;
                puppet.now.aimYaw = yaw;
                if (man.IsDead) man.Respawn(at, yaw); else hp.Revive();
                man.Teleport(at, yaw);
                man.SyncPositionImmediate(at, yaw, 0f);
                hp.MaxArmor = 0f;
                hp.Regenerate = false;
                LR2Dismember.ClearWounds(man);
                yield return Frames(100);
                if ((man.transform.position - at).sqrMagnitude > 4f) { man.Teleport(at, yaw); yield return Frames(60); }
            }

            // the player at a place, looking at a point
            void See(Vector3 stand, Vector3 point)
            {
                Vector3 to = point - (stand + Vector3.up * 1.6f);
                At(stand, Quaternion.LookRotation(new Vector3(to.x, 0f, to.z)).eulerAngles.y, -Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg);
            }

            foreach (string light in lights.Split(','))
            {
                if (weather != null)
                {
                    weather.ForceWeatherNow(light == "storm" ? WeatherKind.Thunderstorm : WeatherKind.DuskClear);
                    if (light != "storm") weather.EndThunderRain();
                    else weather.StormFx?.Quiet(600f);
                }
                yield return Frames(light == "storm" || light == "night" ? 900 : 120);
                Vector3 sun = weather != null && weather.SunLight != null ? -weather.SunLight.transform.forward : Vector3.up;

                bool placed = BloodHome(light, ranges, floor, sun, out Vector3 home, out var stands, out var far);
                if (!placed) { Debug.Log($"[LR2] PAIR SHOTS blood: no place for {light}"); continue; }
                Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS blood {light}: man at {home}, distances {far[0]:0.0} {far[1]:0.0} {far[2]:0.0} m"));

                for (int r = 0; r < 3 && !extra.Contains("nohits"); r++)
                {
                    See(stands[r], home + Vector3.up * 1.25f);
                    Vector3 back = stands[r] - home;
                    float face = Quaternion.LookRotation(new Vector3(back.x, 0f, back.z)).eulerAngles.y + 35f;
                    yield return Fresh(home, face);
                    See(stands[r], home + Vector3.up * 1.25f);
                    yield return Frames(150);
                    UnityEngine.Random.InitState(4211 + r);
                    Vector3 way = (home + Vector3.up * 1.3f - (stands[r] + Vector3.up * 1.6f)).normalized;
                    HitAt(man, HumanBodyBones.Chest, HumanBodyBones.Neck, 0.2f, HitZone.UpperTorso, 16f, way, true);
                    yield return Shot($"blood_{light}_{(int)ranges[r]}m_a", 0.03f);
                    yield return Shot($"blood_{light}_{(int)ranges[r]}m_b", 0.13f);
                    yield return Shot($"blood_{light}_{(int)ranges[r]}m_c", 0.38f);
                    yield return Frames(180);
                }

                Vector3 near = stands[0];
                Vector3 toViewer = near - home;
                float toward = Quaternion.LookRotation(new Vector3(toViewer.x, 0f, toViewer.z)).eulerAngles.y;
                if (extra.Contains("dis"))
                {
                    See(near, home + Vector3.up * 0.8f);
                    yield return Fresh(home, toward + 20f);
                    See(near, home + Vector3.up * 0.8f);
                    Vector3 way = (home + Vector3.up * 1.0f - (near + Vector3.up * 1.6f)).normalized;
                    for (int i = 0; i < 3; i++) { HitAt(man, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, 0.35f, HitZone.Arm, 22f, way, false); yield return Frames(40); }
                    UnityEngine.Random.InitState(977);
                    HitAt(man, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, 0.4f, HitZone.Arm, 90f, way, true);
                    yield return Shot($"blood_{light}_dis_a", 0.03f);
                    yield return Shot($"blood_{light}_dis_b", 0.2f);
                    yield return Shot($"blood_{light}_dis_c", 0.6f);
                    See(near, home + Vector3.up * 0.2f);
                    yield return Shot($"blood_{light}_dis_floor", 3f);
                }
                if (extra.Contains("laser"))
                {
                    See(stands[1], home + Vector3.up * 1.3f);
                    yield return Fresh(home, Quaternion.LookRotation(Vector3.ProjectOnPlane(stands[1] - home, Vector3.up)).eulerAngles.y);
                    puppet.now.aim = true;
                    yield return Frames(120);
                    var beam = man.GetComponentsInChildren<LineRenderer>(true).FirstOrDefault(l => l.name == "LaserBeam" && l.enabled);
                    if (beam == null) Debug.Log("[LR2] PAIR SHOTS blood: the man has no laser");
                    else
                    {
                        float fov = _drawer.view.fieldOfView;
                        Vector3 a = beam.GetPosition(0), dir = (beam.GetPosition(beam.positionCount - 1) - a).normalized;
                        Vector3 side = Vector3.Cross(Vector3.up, dir).normalized;
                        // the lens 4 cm, 25 cm and 1 m beside the beam, 3 m down it, looking back at the man
                        int k = 0;
                        foreach (var off in new[] { new Vector2(0.04f, 0.03f), new Vector2(0.25f, 0.08f), new Vector2(1f, 0.1f) })
                        {
                            Vector3 eye = a + dir * 3f + side * off.x + Vector3.up * off.y;
                            _drawer.pose = new Pose(eye, Quaternion.LookRotation(a + dir * 0.8f - eye));
                            _drawer.view.fieldOfView = 60f;
                            yield return Frames(5);
                            yield return Shot($"blood_{light}_laser_{k++}", 0f);
                        }
                        _drawer.pose = null;
                        _drawer.view.fieldOfView = fov;
                    }
                    puppet.now.aim = false;
                }
                if (extra.Contains("own"))
                {
                    yield return Fresh(home + Vector3.up * 40f, 0f);
                    See(near, home + Vector3.up * 1.2f);
                    me.MaxArmor = 0f;
                    me.Regenerate = false;
                    yield return Frames(120);
                    yield return Shot($"blood_{light}_own_clean", 0f);
                    UnityEngine.Random.InitState(5150);
                    Vector3 way = -(Quaternion.Euler(0f, _player.Yaw, 0f) * Vector3.forward);
                    HitAt(_player, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, 0.4f, HitZone.Arm, 15f, way, false);
                    HitAt(_player, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, 0.3f, HitZone.Arm, 15f, way, false);
                    var fx = GunBloodFX.Instance;
                    if (fx != null) { fx.TestBlood(); fx.TestBlood(); }
                    yield return Shot($"blood_{light}_own_fresh", 1f);
                    yield return Shot($"blood_{light}_own_later", 12f);
                    me.Revive();
                    me.MaxArmor = ownArmour;
                    me.Regenerate = true;
                }
            }
            hp.MaxArmor = armourWas;
            hp.Regenerate = true;
            man.InputSource = before;
            Alone(null);
        }
    }
}
