using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using LR2.Characters;
using LR2.AI;
using LR2.Combat;
using LR2.Core;
using UnityEngine;

namespace LR2.World
{
    internal sealed partial class LR2PairShots
    {
        /// <summary>
        /// B421/B422, <c>-lr2PairParts grit -lr2BodyAnim -lr2BodyMotion</c>: another soldier stands, shoots, aims, sprints, reloads, is
        /// shot past, stabs and has just killed; the same run is filmed from the side and from an enemy's eye at 5, 12 and 25 m
        /// (<c>grit_&lt;case&gt;_&lt;view&gt;.png</c>, every third frame), and <c>grit.tsv</c> has his drawn hips, head, trunk, hands
        /// and gun of every frame. <c>-lr2GritCases a,b</c>, <c>-lr2GritViews side,e5</c>. Run with <c>-lr2StressHold 0</c>, 1, and
        /// <c>-lr2NoBodyGrit -lr2NoBodyFix</c>. <c>-lr2PairParts gritfight</c>: the bots fight and a camera watches one who shoots.
        /// </summary>
        private IEnumerator GritFilm(Vector3 outside, float yaw)
        {
            var other = _others.Concat(Combatant.All).FirstOrDefault(c => c != null && c.IsAlive && !c.IsLocalPlayer && c.GetComponent<SoldierController>() != null);
            var third = _others.Concat(Combatant.All).FirstOrDefault(c => c != null && c != other && !c.IsLocalPlayer);
            if (other == null) { Debug.Log("[LR2] PAIR SHOTS grit: no live soldier"); yield break; }
            Alone(other);
            SoldierController sc = _player, man = other.GetComponent<SoldierController>();
            Vector3 home = outside, ahead = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward, right = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
            outside += Vector3.up * 60f;
            var stage = GameObject.CreatePrimitive(PrimitiveType.Cube);
            stage.name = "[LR2 grit stage]";
            stage.layer = LayerMask.NameToLayer("Default");
            stage.transform.SetPositionAndRotation(outside - Vector3.up * 0.5f, Quaternion.Euler(0f, yaw, 0f));
            stage.transform.localScale = new Vector3(80f, 1f, 80f);
            Concrete(stage);
            Physics.SyncTransforms();
            outside += Vector3.up * 0.05f;
            var puppet = new Puppet();
            var before = man.InputSource;
            man.InputSource = puppet;
            var film = new TacSheet(_rt, 3);
            var rows = new StringBuilder("case\tframe\tstress\thipsY\theadX\theadY\theadZ\tlean\tgunX\tgunY\tgunZ\tgunPitch\trhandY\tlhandGun\trhX\trhY\trhZ\tlhX\tlhY\tlhZ\trhDeg\n");
            string cases = LR2PresenterProbe.Arg("-lr2GritCases") ?? "wait,shoot,aim,sprint,reload,near,crouch,knife,kill";
            string views = LR2PresenterProbe.Arg("-lr2GritViews") ?? "side,e5,e12,e25";
            float fov = _drawer.view.fieldOfView;
            float face = yaw + 180f;                                   // the man faces back along the stage, toward the enemy's cameras

            SoldierInput Keys(string keys) => StateKeys(keys, face, out _);
            var mirror = man.GetComponent<GenericBoneMirror>();
            foreach (string name in cases.Split(','))
                foreach (string view in views.Split(','))
                {
                    At(outside - ahead * 2f + right * 9f, yaw - 90f);
                    puppet.now = Keys("-");
                    if (man.IsDead) man.Respawn(outside, face); else man.Teleport(outside, face);
                    man.SyncPositionImmediate(outside, face, 0f);
                    man.RefillAmmo();
                    man.Health.SetInvulnerable(60f);
                    yield return Frames(260);                             // long enough to be calm again
                    float dist = view == "e5" ? 5f : view == "e12" ? 12f : view == "e25" ? 25f : 0f;
                    int n = name == "wait" ? 180 : name == "sprint" || name == "drive" || name == "hit" ? 170 : name == "reload" ? 210 : name == "kill" ? 120 : 135;
                    int frame = 0;
                    if (name == "crouch") { puppet.now = Keys("c"); yield return Frames(60); }
                    film.Begin();
                    Quaternion handWas = Quaternion.identity;
                    _drawer.each = () =>
                    {
                        if (mirror == null || frame >= n) return;
                        film.Take(frame, (frame + 1f) / n, man.ActiveFirearm != null && man.ActiveFirearm.FiringNow, false);
                        if (view == views.Split(',')[0])
                        {
                            Transform head = mirror.GetVisualBone(HumanBodyBones.Head), neck = mirror.GetVisualBone(HumanBodyBones.Neck), hips = mirror.VisualHips;
                            var gun = man.ActiveFirearm;
                            Quaternion inBody = Quaternion.Inverse(Quaternion.Euler(0f, man.Yaw, 0f));
                            Vector3 root = man.transform.position, h = inBody * (head.position - root), trunk = inBody * (neck.position - hips.position);
                            Vector3 g = gun != null ? inBody * (gun.transform.position - root) : Vector3.zero;
                            float gp = gun != null ? Mathf.Asin(Mathf.Clamp(gun.Muzzle.forward.y, -1f, 1f)) * Mathf.Rad2Deg : 0f;
                            Vector3 rh = inBody * (mirror.VisualRightHand.position - root), lh = inBody * (mirror.VisualLeftHand.position - root);
                            Quaternion rq = inBody * mirror.VisualRightHand.rotation;
                            float turned = frame > 0 ? Quaternion.Angle(handWas, rq) : 0f;
                            handWas = rq;
                            rows.AppendLine(FormattableString.Invariant($"{name}\t{frame}\t{(man.Stress != null ? man.Stress.Level : 0f):F3}\t{hips.position.y - root.y:F4}\t{h.x:F4}\t{h.y:F4}\t{h.z:F4}\t{Mathf.Atan2(trunk.z, trunk.y) * Mathf.Rad2Deg:F2}\t{g.x:F4}\t{g.y:F4}\t{g.z:F4}\t{gp:F2}\t{mirror.VisualRightHand.position.y - root.y:F4}\t{(gun != null ? Vector3.Distance(mirror.VisualLeftHand.position, gun.transform.position) : 0f):F4}\t{rh.x:F4}\t{rh.y:F4}\t{rh.z:F4}\t{lh.x:F4}\t{lh.y:F4}\t{lh.z:F4}\t{turned:F1}"));
                        }
                    };
                    for (int f = 0; f < n; f++)
                    {
                        frame = f;
                        switch (name)
                        {
                            case "shoot": puppet.now = Keys(f >= 30 && f < 80 ? "f" : "-"); break;
                            case "aim": puppet.now = Keys(f >= 20 && f < 75 ? "a" : "-"); break;
                            case "sprint": puppet.now = Keys(f >= 15 && f < 105 ? "WR" : "-"); break;
                            case "reload":
                                puppet.now = Keys(f < 12 ? "f" : "-");
                                if (f == 20) puppet.now.reload = true;
                                break;
                            case "near":
                                if (f == 30 || f == 66 || f == 80)
                                {
                                    var head = man.transform.position + Vector3.up * 1.6f;
                                    GameEvents.RaiseNearMiss(new NearMissEvent { shooter = sc.Combatant, listener = man.Combatant, closestPoint = head + right * 0.5f, distance = 0.45f });
                                }
                                break;
                            case "crouch":
                                puppet.now = Keys("c");
                                if (f == 30 || f == 66) GameEvents.RaiseNearMiss(new NearMissEvent { shooter = sc.Combatant, listener = man.Combatant, closestPoint = man.transform.position + Vector3.up, distance = 0.45f });
                                break;
                            case "knife":
                                puppet.now = Keys("-");
                                if (f == 30) puppet.now.melee = true;
                                break;
                            case "drive":           // run, stop dead, one way, back the other
                                puppet.now = Keys(f >= 15 && f < 55 ? "W" : f >= 90 && f < 108 ? "D" : f >= 108 && f < 126 ? "A" : "-");
                                break;
                            case "hit":             // two rounds into the trunk from the enemy's side while he holds his sight
                                puppet.now = Keys(f >= 10 && f < 150 ? "a" : "-");
                                if (f == 40 || f == 100)
                                {
                                    man.Health.SetInvulnerable(0f);
                                    var hit = new DamageInfo { amount = 30f, direction = ahead, point = man.transform.position + Vector3.up * 1.3f, type = DamageType.Bullet, zone = HitZone.UpperTorso, weaponName = "test" };
                                    man.Health.ApplyDamage(ref hit);
                                }
                                break;
                            case "kill":
                                if (f == 5 && third != null) GameEvents.RaiseKilled(new KillEvent { killer = man.Combatant, victim = third });
                                break;
                        }
                        Vector3 at = man.transform.position;
                        if (dist > 0f)
                        {
                            Vector3 eye = new Vector3(at.x, outside.y + 1.6f, at.z) - Quaternion.Euler(0f, yaw + 25f, 0f) * Vector3.forward * dist;
                            // an enemy's eye; the picture is the part of his screen around the man
                            _drawer.pose = new Pose(eye, Quaternion.LookRotation(new Vector3(at.x, outside.y + 1.05f, at.z) - eye));
                            _drawer.view.fieldOfView = Mathf.Atan(1.35f / dist) * Mathf.Rad2Deg * 2f;
                        }
                        else
                        {
                            Vector3 middle = at + Vector3.up * 1.05f, eye = middle + right * 3.2f;
                            _drawer.pose = new Pose(eye, Quaternion.LookRotation(middle - eye));
                            _drawer.view.fieldOfView = 42f;
                        }
                        yield return null;
                    }
                    frame = n;
                    _drawer.each = null;
                    _drawer.pose = null;
                    _drawer.view.fieldOfView = fov;
                    film.Save(Path.Combine(_folder, $"grit_{name}_{view}.png"));
                    File.WriteAllText(Path.Combine(_folder, "grit.tsv"), rows.ToString());
                    Debug.Log($"[LR2] PAIR SHOTS grit {name} {view}");
                }
            film.Close();
            man.InputSource = before;
            UnityEngine.Object.Destroy(stage);
            At(home, yaw);
        }

        /// <summary><c>-lr2PairParts gritfight</c>: the bots are left to fight; six strips of five seconds, each of one who has just shot,
        /// from an enemy's eye height a few metres off.</summary>
        private IEnumerator GritFight(Vector3 outside, float yaw)
        {
            var film = new TacSheet(_rt, 6);
            // the parts before this one may have put the bots away
            foreach (var c in _others)
                if (c != null) { c.gameObject.SetActive(true); }
            int awake = 0;
            foreach (var c in Combatant.All)
                if (c != null && !c.IsLocalPlayer && c.TryGetComponent(out BotController brain)) { brain.enabled = true; awake++; }
            var match = LR2.Game.MatchManager.Instance;
            Debug.Log($"[LR2] PAIR SHOTS gritfight: {awake} bots, match {(match != null ? match.State.ToString() : "none")}");
            At(outside + Vector3.up * 40f, yaw);
            float fov = _drawer.view.fieldOfView;
            var shot = new Dictionary<Combatant, float>();
            Action<ShotEvent> onShot = e => { if (e.shooter != null && !e.shooter.IsLocalPlayer) shot[e.shooter] = Time.time; };
            GameEvents.ShotFired += onShot;
            _drawer.keep = () => _player.Health.SetInvulnerable(60f);
            for (int strip = 0; strip < 6; strip++)
            {
                SoldierController man = null;
                for (int w = 0; w < 2400 && man == null; w++)
                {
                    _player.Teleport(outside + Vector3.up * 40f, yaw);
                    yield return null;
                    var who = shot.Where(p => p.Key != null && p.Key.IsAlive && Time.time - p.Value < 0.1f && p.Key.GetComponent<SoldierController>() != null).Select(p => p.Key).FirstOrDefault();
                    if (who != null) man = who.GetComponent<SoldierController>();
                }
                if (man == null) break;
                // the side with the clearest line to him
                Vector3 chest = man.transform.position + Vector3.up * 1.2f, back = Vector3.zero;
                float best = 0f;
                foreach (float turn in new[] { 40f, -40f, 75f, -75f, 10f, -10f, 130f, -130f, 180f })
                {
                    Vector3 way = Quaternion.Euler(0f, man.Yaw + turn, 0f) * Vector3.forward;
                    float free = Physics.SphereCast(chest, 0.2f, way, out var hit, 7f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) ? hit.distance : 7f;
                    if (free > best + 0.3f) { best = free; back = way; }
                }
                Vector3 eye = chest + back * Mathf.Max(2.5f, best - 0.4f) + Vector3.up * 0.4f;
                film.Begin();
                int frame = 0;
                _drawer.each = () => film.Take(frame, (frame + 1) / 288f, man != null && man.ActiveFirearm != null && man.ActiveFirearm.FiringNow, false);
                for (frame = 0; frame < 288; frame++)
                {
                    if (man == null) break;
                    Vector3 look = man.transform.position + Vector3.up * 1.05f;
                    _drawer.pose = new Pose(eye, Quaternion.LookRotation(look - eye));
                    _drawer.view.fieldOfView = Mathf.Atan(1.5f / Vector3.Distance(eye, look)) * Mathf.Rad2Deg * 2f;
                    yield return null;
                }
                _drawer.each = null;
                _drawer.pose = null;
                _drawer.view.fieldOfView = fov;
                film.Save(Path.Combine(_folder, $"gritfight_{strip}.png"));
                Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS gritfight {strip}: {man.name}, stress {(man.Stress != null ? man.Stress.Level : 0f):F2}"));
            }
            GameEvents.ShotFired -= onShot;
            film.Close();
        }
    }
}
