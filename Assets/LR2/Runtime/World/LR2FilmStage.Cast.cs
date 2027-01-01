using System;
using System.Collections;
using System.Collections.Generic;
using LR2.AI;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using LR2.Weapons;
using UnityEngine;

namespace LR2.World
{
    public partial class LR2FilmStage
    {
        [Serializable] public class Mark
        {
            public float t = Unset, arrive = Unset;         // when he sets off, or when he has to be there
            public float[] pos;
            public string anchor = "", gait = "walk", stance = "";
            public float amount = 1f;                       // how hard the stick is pushed
        }
        [Serializable] public class Action
        {
            public float t = Unset, land = Unset, dur = -1f;
            public string @do = "", at = "", cause = "bullet", from = "", zone = "chest", anchor = "", stance = "";
            public float burst = -1f, gap = 0f, force = -1f, lean, yaw = Unset, pitch = Unset;
            public float swift = -1f;                       // from now on his look gets there in about this many seconds (0.14; a flick 0.05)
            public float lead = Unset;                      // while looking at a soldier: degrees beside him, + to the right (before the hands find him)
            public float[] pos;                             // a point: looked or shot at, thrown to, moved to
            public int slot, rounds = -1, way = -1, seed = 1;
        }
        [Serializable] public class Actor
        {
            public string id = "", side = "tan", gun = "MK18", anchor = "", stance = "stand", lookAt = "";
            public int sight = -1;
            public float[] pos, look;
            public float yaw;
            public List<Mark> marks = new List<Mark>();
            public List<Action> actions = new List<Action>();
        }

        private sealed class Puppet : ISoldierInputSource
        {
            public LR2FilmStage stage;
            public Actor def;
            public Combatant body;
            public SoldierController sc;
            public SoldierInput now = SoldierInput.Empty;
            public Vector3 start;

            public int mark;
            public bool going;
            public string stance = "stand", gait = "walk";
            public float amount = 1f;
            public Vector3 target;
            public float markDue = Unset;

            public float yaw, pitch, yawVel, pitchVel, lookYaw = Unset, lookPitch = Unset;
            public string lookAt = "";
            public Vector3? lookPoint;
            public float stanceWait;
            public string afterSlide = "";
            public float lastY = Unset;
            public float swift = 0.14f, off;                // how fast the look goes, how far beside the target it is held
            public float climb, side, climbVel, sideVel;    // what the recoil has done to the hands (first person only)
            public int rounds = -1;
            public float bearing = Unset;                   // degrees to the target a frame ago, while he aims

            public float fireUntil = Unset, fireFrom, burst, gap, aimUntil = Unset, leanUntil = Unset, lean;
            public Vector3? throwAt;
            public float throwFlight = 1.1f;
            public int grenades = -1;
            public int inMagazine = -1;             // rounds in the magazine a frame ago: every round fired is noted, for the edit

            public void GetInput(SoldierController soldier, ref SoldierInput input)
            {
                input = now;
                now.jump = now.crouch = now.reload = now.slide = now.prone = now.melee = now.grenade = false;
                now.weaponSlot = -1;
            }
        }

        private readonly List<Puppet> _cast = new List<Puppet>();
        private readonly Dictionary<string, Puppet> _byId = new Dictionary<string, Puppet>();

        private static readonly string[] Guns = { "MK18", "AK12", "AK74N", "FAL", "SVD", "PIKE", "GRAVEL", "HARROW", "BULWARK", "TALON", "VESPER" };      // in the order of the weapon menu

        private Anchor AnchorOf(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (var a in _shot.anchors) if (a.id == id) return a;
            foreach (var a in _film.anchors) if (a.id == id) return a;
            Problem("no anchor named " + id);
            return null;
        }

        private static Vector3 V(float[] a, Vector3 or) => a != null && a.Length >= 3 ? new Vector3(a[0], a[1], a[2]) : or;

        /// <summary>A position of a film file: from the anchor (turned by its yaw); with <paramref name="ground"/> the height is above
        /// the ground under it.</summary>
        private Vector3 World(float[] pos, string anchor, bool ground)
        {
            Vector3 p = V(pos, Vector3.zero);
            var a = AnchorOf(anchor);
            float floor = 0f;
            if (a != null)
            {
                Vector3 o = V(a.pos, Vector3.zero);
                p = o + Quaternion.Euler(0f, a.yaw, 0f) * new Vector3(p.x, 0f, p.z) + Vector3.up * p.y;
                floor = o.y;
            }
            if (!ground) return p;
            float above = pos != null && pos.Length >= 3 ? pos[1] : 0f;
            return Physics.Raycast(new Vector3(p.x, floor + 2.5f, p.z), Vector3.down, out var hit, 12f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)
                ? new Vector3(p.x, hit.point.y + above, p.z)
                : new Vector3(p.x, floor + above, p.z);
        }

        private float YawOf(float yaw, string anchor)
        {
            var a = AnchorOf(anchor);
            return yaw + (a != null ? a.yaw : 0f);
        }

        private IEnumerator Cast(Shot s)
        {
            _cast.Clear();
            _byId.Clear();
            var match = MatchManager.Instance;
            SoldierController.NetGrenadesFromServer = true;       // the stage makes every grenade itself (Release), where it is wanted
            foreach (var def in s.actors)
            {
                Vector3 at = World(def.pos, def.anchor, true);
                float yaw = YawOf(def.yaw, def.anchor);
                float floor = AnchorOf(def.anchor) != null ? V(AnchorOf(def.anchor).pos, Vector3.zero).y : 0f;
                if (at.y - floor - (def.pos != null && def.pos.Length >= 3 ? def.pos[1] : 0f) > 0.35f) Problem($"{def.id} starts on top of something, {at.y - floor:0.0} m up");
                int gun = Array.FindIndex(Guns, g => string.Equals(g, def.gun.Replace("-", ""), StringComparison.OrdinalIgnoreCase));
                int slot = string.Equals(def.gun, "MK23", StringComparison.OrdinalIgnoreCase) ? 1 : string.Equals(def.gun, "KNIFE", StringComparison.OrdinalIgnoreCase) ? 2 : 0;
                if (gun < 0 && slot == 0) Problem($"{def.id}: gun {def.gun} not known, MK18 given");
                gun = Mathf.Max(0, gun);
                var team = string.Equals(def.side, "green", StringComparison.OrdinalIgnoreCase) ? TeamId.Bravo : TeamId.Alpha;
                var body = match.SpawnReplayParticipant(def.id, team, at + Vector3.up * 0.05f, yaw, gun, def.sight >= 0 ? def.sight : LR2Session.DefaultScopeForWeapon(gun));
                if (body == null) { Problem("could not spawn " + def.id); continue; }
                var p = new Puppet { stage = this, def = def, body = body, sc = body.GetComponent<SoldierController>(), start = at, yaw = yaw, stance = def.stance, lookAt = def.lookAt, target = at };
                p.sc.ReplayPoseBypass = false;
                p.sc.InputSource = p;
                p.now.absoluteLook = p.now.snapLook = true;
                p.now.aimYaw = yaw;
                if (def.look != null && def.look.Length >= 3) p.lookPoint = World(def.look, def.anchor, false);
                if (slot > 0) p.now.weaponSlot = slot;
                _cast.Add(p);
                _byId[def.id] = p;
            }
            for (int i = 0; i < 30; i++) yield return null;       // their Start, gun and first poses
        }

        /// <summary>Everybody to the start of the shot (at the start of the pre-roll).</summary>
        private void Place()
        {
            foreach (var p in _cast)
            {
                p.sc.Teleport(p.start + Vector3.up * 0.02f, p.yaw);
                p.sc.RefillAmmo();
                p.pitch = p.yawVel = p.pitchVel = 0f;
                p.lastY = Unset;
                p.mark = 0;
                p.going = false;
                p.stanceWait = 0f;
                p.grenades = p.sc.GrenadesLeft;
                p.climb = p.side = p.climbVel = p.sideVel = 0f;
                p.rounds = -1;
            }
            Physics.SyncTransforms();
        }

        private static float EyeHeight(Combatant c)
        {
            var sc = c.GetComponent<SoldierController>();
            return sc != null && sc.IsProning ? 0.35f : sc != null && sc.IsCrouching ? 1.05f : 1.55f;
        }

        private Vector3 ChestOf(Puppet p) => p.body.transform.position + Vector3.up * (EyeHeight(p.body) * 0.8f);

        private static float SpeedOf(string gait, string stance) => stance == "prone" ? 1.35f : stance == "crouch" ? 2f : gait == "sprint" ? 6.1f : 3.5f;

        /// <summary>The hands of the man whose eyes the camera has: a slow wander (the camera's handheld, in degrees) and the climb of
        /// his gun, pulled down again. The stage gives absolute angles, and with those the game's own recoil never reaches the look.</summary>
        private Vector2 Hands(Puppet p, float dt)
        {
            if (_shot.camera.mode != "eyes" || _shot.camera.actor != p.def.id) return Vector2.zero;
            var gun = p.sc.ActiveFirearm;
            int left = gun != null ? gun.AmmoInMagazine : -1;
            if (p.rounds > left && left >= 0 && p.rounds - left < 4)
            {
                float hard = gun.Definition != null ? Mathf.Clamp(gun.Definition.cameraKick.magnitude / 0.14f, 0.6f, 1.8f) : 1f;
                p.climbVel -= hard * UnityEngine.Random.Range(8f, 13f);
                p.sideVel += hard * UnityEngine.Random.Range(-5f, 6.5f);
            }
            p.rounds = left;
            if (dt > 0f)
            {
                p.climb = Mathf.SmoothDamp(p.climb, 0f, ref p.climbVel, 0.13f, Mathf.Infinity, dt);
                p.side = Mathf.SmoothDamp(p.side, 0f, ref p.sideVel, 0.15f, Mathf.Infinity, dt);
            }
            float time = GameAt(_t) + 60f, a = _shot.camera.handheld;
            return new Vector2(p.side + (Noise(time * 0.9f, 31.3f) + Noise(time * 2.7f, 37.1f) * 0.35f) * a,
                               p.climb + (Noise(time * 0.8f, 41.7f) + Noise(time * 2.4f, 43.9f) * 0.35f) * a);
        }

        /// <summary>One frame of one soldier: where he goes, where he looks, what his hands do. Called before the soldiers update.</summary>
        private void Drive(Puppet p)
        {
            if (p.sc == null || p.sc.IsDead) return;
            p.sc.Health.SetInvulnerable(10f);
            float y = p.body.transform.position.y;
            if (p.lastY > Unset && Mathf.Abs(y - p.lastY) > 0.15f && _t > -_handle)
            {
                string under = "";
                foreach (var c in Physics.OverlapSphere(p.body.transform.position, 0.5f, LR2Layers.CharacterMask | LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) if (c.transform != p.body.transform) under += " " + c.name;
                Problem($"{p.def.id} jumps {y - p.lastY:+0.00;-0.00} m in one frame at {_t:0.00}, at{under}");
            }
            p.lastY = y;
            float dt = Time.deltaTime;
            var marks = p.def.marks;
            // marks: at his time he heads for the next one (and drops the one before); marks with the same time are one path,
            // walked through without stopping
            bool Joined(int n) => n > 0 && n < marks.Count && marks[n].t > Unset && Mathf.Abs(marks[n].t - marks[n - 1].t) < 0.001f;
            Vector3 way = p.target - p.body.transform.position;
            way.y = 0f;
            float left = way.magnitude;
            if (p.going && (left < (Joined(p.mark) ? 0.6f : p.gait == "sprint" ? 0.45f : 0.2f) || p.gait == "stop"))
            {
                p.going = false;
                if (p.markDue > Unset && Mathf.Abs(_t - p.markDue) > 0.3f) Problem($"{p.def.id}: mark {p.mark} reached at {_t:0.0}, wanted {p.markDue:0.0}");
            }
            if (p.mark < marks.Count && !(p.going && Joined(p.mark)))
            {
                var m = marks[p.mark];
                Vector3 to = World(m.pos, m.anchor, true);
                float setOff = m.t > Unset ? m.t : -_handle;
                if (m.arrive > Unset)
                {
                    float far = Vector3.Distance(p.going ? p.target : p.body.transform.position, to);
                    setOff = FilmAt(GameAt(m.arrive) - far / (SpeedOf(m.gait, m.stance.Length > 0 ? m.stance : p.stance) * Mathf.Max(0.1f, m.amount)) - 0.15f);
                }
                if (_t >= setOff || Joined(p.mark))
                {
                    p.target = to;
                    p.gait = m.gait;
                    p.amount = m.amount;
                    if (m.stance.Length > 0) p.stance = m.stance;
                    p.markDue = m.arrive;
                    p.going = m.gait != "stop";
                    p.mark++;
                    way = p.target - p.body.transform.position;
                    way.y = 0f;
                    left = way.magnitude;
                }
            }
            if (p.markDue > Unset && p.going && _t > p.markDue + 0.3f) Problem($"{p.def.id}: mark {p.mark} missed, {left:0.0} m short at {p.markDue + 0.3f:0.0}");

            bool sprint = p.going && p.gait == "sprint" && p.fireUntil < _t && p.aimUntil < _t && p.stance == "stand";
            // the look: a soldier, a point, given angles, else the way he goes
            float wantYaw = p.yaw, wantPitch = 0f;
            Vector3 eye = p.body.transform.position + Vector3.up * EyeHeight(p.body);
            Vector3? point = p.lookPoint;
            if (p.lookAt.Length > 0 && _byId.TryGetValue(p.lookAt, out var other)) point = ChestOf(other);
            // Down the sights of the man whose eyes the camera has, the mark must stand on the target: from his real eye to the other's real
            // chest, and ahead of the hands' lag. From body middle to body middle it stood 1 to 2 degrees beside him (12-27).
            bool sights = p.aimUntil > _t && _shot.camera.mode == "eyes" && _shot.camera.actor == p.def.id && SpectatorCamera.Instance != null;
            bool follows = false;    // not on a man who has just died: the step to his body middle is no movement of his
            if (sights && p.lookAt.Length > 0 && _byId.TryGetValue(p.lookAt, out var mark) && mark.body.IsAlive)
            {
                var chest = LR2.Characters.LR2Bones.Get(mark.sc.Animator, HumanBodyBones.Chest);
                if (chest != null) point = chest.position;
                follows = true;
                eye = SpectatorCamera.Instance.transform.position;
            }
            if (sprint || p.going && point == null && p.lookYaw <= Unset) { if (left > 0.3f) wantYaw = Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg; }
            else if (point.HasValue)
            {
                Vector3 d = point.Value - eye;
                wantYaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg + p.off;
                wantPitch = -Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg;
                float bearing = wantYaw - p.off;
                if (follows && dt > 0f && p.bearing > Unset) wantYaw += Mathf.Clamp(Mathf.DeltaAngle(p.bearing, bearing) / dt * p.swift, -8f, 8f);
                if (dt > 0f) p.bearing = follows ? bearing : Unset;
            }
            else { if (p.lookYaw > Unset) wantYaw = p.lookYaw; if (p.lookPitch > Unset) wantPitch = p.lookPitch; }
            if (dt > 0f)
            {
                p.yaw = Mathf.SmoothDampAngle(p.yaw, wantYaw, ref p.yawVel, p.swift, 1400f, dt);
                p.pitch = Mathf.SmoothDampAngle(p.pitch, wantPitch, ref p.pitchVel, p.swift, 1400f, dt);
            }
            Vector2 hand = Hands(p, dt);
            p.now.aimYaw = Mathf.Repeat(p.yaw + hand.x, 360f);
            p.now.aimPitch = p.pitch + hand.y;

            Vector2 stick = Vector2.zero;
            if (p.going && left > 0.01f)
            {
                Vector3 local = Quaternion.Euler(0f, -p.yaw, 0f) * (way / left);
                stick = new Vector2(local.x, local.z) * Mathf.Clamp01(p.amount);
            }
            p.now.move = stick;
            p.now.sprint = sprint;
            if (LR2Execution.IsAttacker(p.sc))
            {
                p.now.move = Vector2.zero;
                p.now.fire = false;
                p.now.aim = false;
                p.now.sprint = false;
                return;
            }

            // stance keys are switches: pressed until the body is as wanted
            p.stanceWait -= dt;
            if (p.afterSlide.Length > 0 && p.sc.Movement.State == SoldierMoveState.Sliding) { p.stance = p.afterSlide; p.afterSlide = ""; p.stanceWait = 0f; }
            if (p.stanceWait <= 0f && p.sc.Movement.State != SoldierMoveState.Sliding)
            {
                bool wantProne = p.stance == "prone", wantCrouch = p.stance == "crouch";
                if (p.sc.IsProning != wantProne) { p.now.prone = true; p.stanceWait = 0.6f; }
                else if (!wantProne && p.sc.IsCrouching != wantCrouch) { p.now.crouch = true; p.stanceWait = 0.4f; }
            }

            bool firing = _t < p.fireUntil;
            if (firing && p.gap > 0f) firing = Mathf.Repeat(GameAt(_t) - GameAt(p.fireFrom), p.burst + p.gap) < p.burst;
            p.now.fire = firing;
            p.now.aim = _t < p.aimUntil;
            p.now.lean = _t < p.leanUntil ? p.lean : 0f;

            var gun = p.sc.ActiveFirearm;
            if (gun != null && gun.AmmoInMagazine == p.inMagazine - 1) Note("round", p.def.id);
            if (gun != null && !gun.IsReloading && gun.AmmoInMagazine < gun.MagazineSize / 4) gun.NetSetAmmo(gun.MagazineSize, gun.ReserveAmmo);
            p.inMagazine = gun != null ? gun.AmmoInMagazine : -1;

            // the hand lets the grenade go: the stage throws it, to the wanted place when there is one
            if (p.sc.GrenadesLeft < p.grenades) Release(p);
            p.grenades = p.sc.GrenadesLeft;
        }
    }
}
