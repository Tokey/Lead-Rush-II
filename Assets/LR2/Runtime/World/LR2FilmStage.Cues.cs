using System;
using System.Collections.Generic;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using LR2.Game;
using LR2.Weapons;
using UnityEngine;

namespace LR2.World
{
    public partial class LR2FilmStage
    {
        [Serializable] public class Cue
        {
            public string type = "", id = "", anchor = "", kind = "", by = "", at = "";
            public float t = Unset, land = Unset;
            public float[] pos, from;
            public float size = 1f, power = 1.4f, seconds = 30f, intensity = 0.9f, moment = 5.5f, flight = 1.2f, hold = 0f, height;
            public int way, seed = 1;
            public bool lightning, struck;
        }

        private struct Timed { public float at; public System.Action go; }
        private readonly List<Timed> _cues = new List<Timed>();
        private int _cue;
        private readonly Dictionary<string, DestructibleProp> _props = new Dictionary<string, DestructibleProp>();
        private readonly List<GameObject> _made = new List<GameObject>();
        private readonly List<(LR2Grenade g, string id, Vector3 last)> _flying = new List<(LR2Grenade, string, Vector3)>();

        /// <summary>Game seconds from the start of a thing until it is seen.</summary>
        private static float Lead(string what, float moment) => what switch
        {
            "fall" => moment, "grenade" => 2.8f, "melee" => 0.317f, "execution" => 0.154f, "throw" => 0.35f, "slide" => 0.81f,
            "vault" => 0.42f, "jump" => 0.42f, "bolt" => LR2StormFx.Leader, _ => 0f,
        };

        private void Add(string what, string id, float t, float land, float moment, System.Action go)
        {
            float at = Starts(t, land, Lead(what, moment));
            float first = -_handle - Mathf.Max(0.2f, _shot.preroll);
            if (at < first - 0.001f) Problem($"{what} {id} starts at {at:0.0}, before the pre-roll ({first:0.0}): more preroll needed");
            float lead = Lead(what, moment);
            float seen = land > Unset ? land : FilmAt(GameAt(at) + lead);
            _cues.Add(new Timed { at = at, go = () => { Note(what, id, lead > 0f ? "started early" : "", seen); go(); } });
        }

        private void PlanCues(Shot s)
        {
            _cues.Clear();
            _props.Clear();
            _flying.Clear();
            _cue = 0;
            foreach (var p in _cast)
                foreach (var a in p.def.actions)
                {
                    var actor = p; var act = a;
                    Add(a.@do, p.def.id, a.t, a.land, 0f, () => Do(actor, act));
                }
            foreach (var c in s.events)
            {
                var cue = c;
                string id = c.id.Length > 0 ? c.id : c.type;
                // what has to stand there from the start
                if (c.type == "prop") { MakeProp(c); continue; }
                if (c.type == "fire") { MakeFire(c); continue; }
                float moment = c.moment;
                if (c.type == "killcam" || c.type == "detonate" || c.type == "weather" || c.type == "storm") moment = 0f;
                Add(c.type, id, c.t, c.land, moment, () => Happen(cue));
            }
            _cues.Sort((x, y) => x.at.CompareTo(y.at));
        }

        private string _replayPart = "";

        private void RunCues()
        {
            string part = KillcamDirector.FilmPart;
            if (part != _replayPart) { _replayPart = part; Note("replay", part.Length > 0 ? part : "over"); }
            while (_cue < _cues.Count && _t >= _cues[_cue].at - 0.0005f) _cues[_cue++].go();
            foreach (var p in _cast)
            {
                Drive(p);
                if (p.sc != null && p.sc.IsDead) MatchManager.Instance?.NetClearRespawn(p.body);
            }
            for (int i = _flying.Count - 1; i >= 0; i--)
            {
                var f = _flying[i];
                if (f.g == null) { Note("burst", f.id, string.Format(System.Globalization.CultureInfo.InvariantCulture, "at {0:0.0} {1:0.0} {2:0.0}", f.last.x, f.last.y, f.last.z)); _flying.RemoveAt(i); }
                else _flying[i] = (f.g, f.id, f.g.transform.position);
            }
        }

        private void EndCues()
        {
            while (_cue < _cues.Count) { Problem($"a cue at {_cues[_cue].at:0.0} never came (after the end of the shot)"); _cue++; }
            foreach (var go in _made) if (go != null) Destroy(go);
            _made.Clear();
            KillcamDirector.FilmOver();
            _replayPart = "";
            SoldierController.NetGrenadesFromServer = false;
            WeatherSystem.StrikesFromLog = false;
            LR2DustPlan.Much = 1f;
            LR2DustSim.FixedStep = 0f;
            LR2Fallout.HangsMuch = 1f;
            SkyCloudMotion.ShotClouds = "";
            LR2FilmCapture.HideCanvases(false);
        }

        private Vector3? PointOf(string actor, float[] pos, string anchor, bool ground = false)
        {
            if (!string.IsNullOrEmpty(actor) && _byId.TryGetValue(actor, out var p)) return ChestOf(p);
            return pos != null && pos.Length >= 3 ? World(pos, anchor, ground) : (Vector3?)null;
        }

        private void Do(Puppet p, Action a)
        {
            float dur = a.dur >= 0f ? a.dur : 0.5f;
            if (a.swift > 0f) p.swift = a.swift;
            if (a.lead > Unset) p.off = a.lead;
            switch (a.@do)
            {
                case "fire":
                    if (a.at.Length > 0) { p.lookAt = a.at; p.lookPoint = null; }
                    else if (a.pos != null && a.pos.Length >= 3) { p.lookAt = ""; p.lookPoint = World(a.pos, a.anchor, false); }
                    p.fireFrom = _t;
                    p.fireUntil = _t + dur;
                    p.burst = a.burst > 0f ? a.burst : dur;
                    p.gap = a.gap;
                    break;
                case "look":
                    p.lookAt = a.at;
                    p.lookPoint = a.pos != null && a.pos.Length >= 3 ? World(a.pos, a.anchor, false) : (Vector3?)null;
                    p.lookYaw = a.yaw > Unset ? YawOf(a.yaw, a.anchor) : Unset;
                    p.lookPitch = a.pitch;
                    break;
                case "aim": p.aimUntil = _t + dur; break;
                case "lean": p.lean = a.lean; p.leanUntil = _t + dur; break;
                case "reload":
                    var gun = p.sc.ActiveFirearm;
                    if (gun != null) gun.NetSetAmmo(Mathf.Min(gun.AmmoInMagazine, 6), gun.ReserveAmmo);
                    p.now.reload = true;
                    break;
                case "jump":
                case "vault": p.now.jump = true; break;
                case "slide":           // with a stance given he ends in it (down behind the cover), else he gets up
                    p.now.crouch = true;
                    // not at once: a man told to crouch does not sprint, and without the sprint there is no slide
                    p.stance = "stand";
                    p.afterSlide = a.stance == "stand" ? "" : a.stance;
                    p.stanceWait = 1.4f;
                    break;
                case "melee": p.now.melee = true; break;
                case "weapon": p.now.weaponSlot = a.slot; break;
                case "case": p.sc.GrantPickupWeapon((LR2.Weapons.Special.SpecialWeaponKind)a.slot, 200); break;      // a special gun out of a weapon case
                case "stance":
                case "crouch":
                case "stand":
                case "prone": p.stance = a.@do == "stance" ? a.stance : a.@do; p.stanceWait = 0f; break;
                case "stop": p.going = false; p.mark = p.def.marks.Count; break;
                case "throw":
                    p.throwAt = a.pos != null && a.pos.Length >= 3 ? World(a.pos, a.anchor, false) : (Vector3?)null;
                    if (p.throwAt.HasValue) { p.lookAt = ""; p.lookPoint = p.throwAt.Value + Vector3.up * 2f; }
                    p.throwFlight = a.dur > 0f ? a.dur : 1.1f;      // a high throw stays in the air for up to 2.7 s
                    p.sc.SetGrenadesLeft(2);
                    p.grenades = 2;
                    p.now.grenade = true;
                    break;
                case "die": Die(p, a); break;
                case "hurt": Hurt(p, a); break;
                case "execution": ExecuteFilm(p, a); break;
                default: Problem($"{p.def.id}: action '{a.@do}' not known"); break;
            }
        }

        /// <summary>A round that hits and does not kill (force = damage, 18): the flinch, the blood and the jolt of the picture.</summary>
        private void Hurt(Puppet p, Action a)
        {
            if (p.sc.IsDead) return;
            Vector3 chest = ChestOf(p), from = PointOf(a.from, a.pos, a.anchor) ?? chest + p.body.transform.forward * 6f;
            Vector3 dir = (chest - from).normalized;
            _byId.TryGetValue(a.from, out var shooter);
            var blow = new DamageInfo
            {
                amount = a.force > 0f ? a.force : 18f, type = DamageType.Bullet, zone = HitZone.UpperTorso, attacker = shooter != null ? shooter.body : null,
                weaponName = "Rifle", point = chest, normal = -dir, direction = dir, distance = Vector3.Distance(from, chest), force = 20f,
            };
            p.sc.Health.SetInvulnerable(0f);
            _directed = true;
            p.sc.Health.ApplyDamage(ref blow);
            _directed = false;
        }

        private void Die(Puppet p, Action a)
        {
            if (p.sc.IsDead) return;
            bool blast = a.cause == "blast";
            Vector3 chest = ChestOf(p);
            Vector3 from = PointOf(a.from, a.pos, a.anchor) ?? chest - p.body.transform.forward * -4f;
            Vector3 dir = chest - from;
            if (blast) dir.y = Mathf.Max(dir.y, 0f) + dir.magnitude * 0.35f;
            dir.Normalize();
            bool head = a.zone == "head";
            _byId.TryGetValue(a.from, out var shooter);
            p.sc.Health.SetInvulnerable(0f);
            var blow = new DamageInfo
            {
                amount = 500f, type = blast ? DamageType.Explosion : DamageType.Bullet, zone = head ? HitZone.Head : HitZone.UpperTorso,
                attacker = shooter != null ? shooter.body : null, weaponName = blast ? "Frag" : "Rifle",
                point = head ? p.body.transform.position + Vector3.up * EyeHeight(p.body) : chest, normal = -dir, direction = dir,
                distance = Vector3.Distance(from, chest), force = a.force > 0f ? a.force : blast ? 220f : 80f,
            };
            // as a real hit, so that blood and impact show; Die when the rules would not let it through (own side)
            _directed = true;
            p.sc.Health.ApplyDamage(ref blow);
            if (!p.sc.IsDead) p.sc.Health.Die(blow);
            _directed = false;
            if (!blast) ImpactSystem.SpawnBlood(blow.point, blow.normal, blow.direction, head);      // a round's blood is Ballistics' work in play
        }

        private void ExecuteFilm(Puppet attacker, Action a)
        {
            if (attacker == null || attacker.sc == null || attacker.sc.IsDead) { Problem("execution: attacker missing or dead"); return; }
            if (a.at.Length == 0 || !_byId.TryGetValue(a.at, out var victim) || victim.sc == null || victim.sc.IsDead)
            {
                Problem($"{attacker.def.id}: execution needs living victim 'at'");
                return;
            }
            TriggerFilmExecution(attacker, victim, a.way, a.seed);
        }

        private void ExecuteFilmCue(Cue c)
        {
            if (c.by.Length == 0 || !_byId.TryGetValue(c.by, out var attacker) || attacker.sc == null || attacker.sc.IsDead)
            {
                Problem("execution cue: attacker 'by' missing or dead");
                return;
            }
            if (c.at.Length == 0 || !_byId.TryGetValue(c.at, out var victim) || victim.sc == null || victim.sc.IsDead)
            {
                Problem("execution cue: victim 'at' missing or dead");
                return;
            }
            TriggerFilmExecution(attacker, victim, c.way, c.seed);
        }

        private void TriggerFilmExecution(Puppet attacker, Puppet victim, int way, int seed)
        {
            byte execId = (byte)Mathf.Clamp(way < 0 ? 0 : way, 0, LR2ExecutionPoses.All.Length - 1);
            var def = LR2ExecutionPoses.Get(execId);
            Vector3 vPos = victim.body.transform.position;
            Vector3 aPos = attacker.body.transform.position;
            if (Vector3.Distance(new Vector3(aPos.x, 0f, aPos.z), new Vector3(vPos.x, 0f, vPos.z)) > 1.2f)
            {
                Vector3 placed = vPos - victim.body.transform.forward * def.idealDistance;
                placed.y = vPos.y;
                attacker.sc.Movement?.ShiftPosition(placed - aPos);
                Physics.SyncTransforms();
                aPos = attacker.body.transform.position;
            }
            Vector3 dir = vPos - aPos;
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-4f) dir = victim.body.transform.forward;
            else dir.Normalize();

            victim.sc.Health.SetInvulnerable(0f);
            LR2Execution.ForceNextForFilm(attacker.sc, victim.sc, execId, (uint)Mathf.Max(1, seed));
            var blow = new DamageInfo
            {
                amount = 150f,
                type = DamageType.Melee,
                zone = HitZone.UpperTorso,
                attacker = attacker.body,
                victim = victim.body,
                weaponName = "Knife",
                point = ChestOf(victim),
                normal = -dir,
                direction = dir,
                distance = Vector3.Distance(aPos, vPos),
                force = 40f,
            };
            _directed = true;
            victim.sc.Health.ApplyDamage(ref blow);
            if (!victim.sc.IsDead) victim.sc.Health.Die(blow);
            _directed = false;
        }

        /// <summary>A grenade out of an actor's hand: to his throw's place (a ballistic arc of <c>flight</c> seconds) or along his look.</summary>
        private void Release(Puppet p)
        {
            Vector3 from = p.body.transform.position + Vector3.up * 1.6f + p.body.transform.forward * 0.4f - p.body.transform.right * 0.16f;
            // seen through his own eyes it leaves the hand, as in play
            if (_shot.camera.mode == "eyes" && _shot.camera.actor == p.def.id && p.body.TryGetComponent(out GenericBoneMirror mirror) && mirror.VisualLeftHand != null &&
                (mirror.VisualLeftHand.position - from).sqrMagnitude < 1f) from = mirror.VisualLeftHand.position;
            Vector3 velocity;
            if (p.throwAt.HasValue) velocity = Arc(from, p.throwAt.Value, p.throwFlight);
            else velocity = (p.sc.AimDirection + Vector3.up * 0.12f).normalized * 18.5f;
            var g = p.sc.NetThrowGrenade(from, velocity);
            _flying.Add((g, p.def.id, from));
        }

        private static Vector3 Arc(Vector3 from, Vector3 to, float flight)
        {
            flight = Mathf.Clamp(flight, 0.1f, 2.7f);
            return (to - from - Physics.gravity * (0.5f * flight * flight)) / flight;
        }

        private void Happen(Cue c)
        {
            Vector3 at = World(c.pos, c.anchor, false);
            var weather = WeatherSystem.Instance;
            switch (c.type)
            {
                case "weather":
                    if (weather == null || !Enum.TryParse(c.kind, true, out WeatherKind kind) || !weather.ForceWeatherNow(kind)) Problem("weather not known: " + c.kind);
                    break;
                case "storm": weather?.TriggerThunderRain(c.intensity, c.seconds); break;
                case "bolt":
                    if (c.struck && LR2Levolution.Stacks.Count > 0) at = LR2Levolution.Stacks[0].Top;
                    if (weather == null || !weather.StrikeThing(at)) Problem("no bolt: this run draws none");
                    if (c.hold > 0f) weather?.StormFx?.Hold(c.hold);
                    break;
                case "thunder":
                    var cam = SpectatorCamera.Instance.transform.position;
                    weather?.Thunderhead((at - cam).normalized, Vector3.Distance(at, cam));
                    break;
                case "fall":
                    if (LR2Levolution.Stacks.Count == 0 || LR2Levolution.Stacks[0] == null || !LR2Levolution.Stacks[0].Begin(Mathf.Clamp(c.way, 0, LR2Levolution.Stacks[0].Ways - 1), c.seed, null, false, c.lightning))
                        Problem("the large thing of the map did not fall");
                    break;
                case "city":            // Manhattan: way 0 the display walls, 1 the road breaks into the station, 2 the crane; its warning runs first ("moment" = warning)
                    if (LR2.World.City.CityEventHost.Instance == null || LR2.World.City.CityEventHost.Instance.Of(c.way) == null) { Problem("no such event of the city here"); break; }
                    LR2.World.City.CityEventHost.Instance.Begin(c.way, Mathf.Max(1, c.seed), 0f, false);
                    break;
                case "great":           // the great explosion, seen only: nobody is hurt by it
                    LR2.FX.LR2GreatBlast.Detonate(at, c.size, c.seed, null, false, false, true);
                    break;
                case "grenade":
                {
                    Puppet by = null;
                    if (c.by.Length > 0) _byId.TryGetValue(c.by, out by);
                    if (by == null && _cast.Count > 0) by = _cast[0];
                    if (by == null) { Problem("a grenade needs an actor (its model)"); break; }
                    Vector3 from = c.from != null && c.from.Length >= 3 ? World(c.from, c.anchor, false) : by.body.transform.position + Vector3.up * 1.6f;
                    var g = by.sc.NetThrowGrenade(from, Arc(from, at, c.flight));
                    _flying.Add((g, c.id, from));
                    break;
                }
                case "blast":
                    if (c.size > 1.05f) { if (!LR2Blast.Fuel(at, c.size)) Problem("no big blast here"); }
                    else LR2Grenade.ReplayBlast(at);
                    break;
                case "spark":           // a round hits metal here, seen from "from"
                {
                    Vector3 from = c.from != null && c.from.Length >= 3 ? World(c.from, c.anchor, false) : SpectatorCamera.Instance.transform.position;
                    Vector3 way = (at - from).normalized;
                    ImpactSystem.SpawnBulletImpact(at, -way, way, SurfaceType.Metal, false, null, false);
                    break;
                }
                case "lamp": MakeLamp(c, at); break;
                case "wall":
                    int was = WallBreach.HolesOpened;
                    WallBreach.OnBlast(at, c.power);
                    if (WallBreach.HolesOpened == was) Problem($"wall cue {c.id} at {at} opened no new hole: look at the still");
                    break;
                case "killcam":         // the game's replay of this actor's death (set before it): "moment" seconds of the killer's eyes, "flight" after the death
                    if (!_byId.TryGetValue(c.at, out var dies) || !KillcamDirector.Film(dies.body, SpectatorCamera.Instance.Cam, c.moment, c.flight)) Problem("killcam: no actor " + c.at);
                    break;
                case "detonate":
                    if (!_props.TryGetValue(c.at.Length > 0 ? c.at : c.id, out var prop) || prop == null) { Problem("no prop to detonate: " + c.at + c.id); break; }
                    var hit = new DamageInfo { amount = 10000f, type = DamageType.Explosion, point = prop.transform.position, direction = Vector3.up, normal = Vector3.up };
                    prop.ApplyDamage(ref hit);
                    break;
                case "execution": ExecuteFilmCue(c); break;
                default: Problem("event type not known: " + c.type); break;
            }
        }

        /// <summary>An explosive drum (a copy of one of the map's) at a place of the shot's choice.</summary>
        private void MakeProp(Cue c)
        {
            // the drum, not the first explosive thing found (that was a gas bottle in some launches); "kind" asks for another by name
            DestructibleProp source = null;
            string want = c.kind.Length > 0 ? c.kind : "Barrel";
            foreach (var p in FindObjectsByType<DestructibleProp>(FindObjectsInactive.Exclude))
            {
                if (!p.explosive || _made.Contains(p.gameObject)) continue;
                bool named = p.name.IndexOf(want, StringComparison.OrdinalIgnoreCase) >= 0;
                if (source == null || named) source = p;
                if (named) break;
            }
            if (source != null && source.name.IndexOf(want, StringComparison.OrdinalIgnoreCase) < 0) Problem($"no explosive {want} on this map: a copy of {source.name} instead");
            if (source == null) { Problem("this map has no explosive drum to copy"); return; }
            var copy = Instantiate(source.gameObject, World(c.pos, c.anchor, true), source.transform.rotation);
            _made.Add(copy);
            _props[c.id] = copy.GetComponent<DestructibleProp>();
            Note("prop", c.id, "a copy of " + source.name + "; its pivot is at the cue's place, plus height " + c.height);
            copy.transform.position += Vector3.up * c.height;
            Physics.SyncTransforms();
        }

        /// <summary>Light alone, as a fire out of the picture throws it: kind fire (flickers), steady, cold; power in thousands of candela,
        /// reaches size times ten metres, for so many seconds.</summary>
        private void MakeLamp(Cue c, Vector3 at)
        {
            var go = new GameObject("[LR2 Film lamp]");
            go.transform.position = at;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = c.kind == "cold" ? new Color(0.72f, 0.84f, 1f) : c.kind == "steady" ? new Color(1f, 0.82f, 0.62f) : new Color(1f, 0.56f, 0.24f);
            l.range = Mathf.Max(1f, c.size * 10f);
            l.lightUnit = UnityEngine.Rendering.LightUnit.Candela;
            l.intensity = 0f;
            l.shapeRadius = 0.35f;
            l.shadows = LightShadows.None;
            var hd = go.TryGetComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>(out var has) ? has : go.AddComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>();
            hd.fadeDistance = 200f;
            hd.affectsVolumetric = false;
            var f = go.AddComponent<Flicker>();
            f.lamp = l;
            f.candela = c.power * 1000f;
            f.steady = c.kind == "cold" || c.kind == "steady";
            f.until = Time.time + c.seconds;
            f.seed = c.seed * 7.31f;
            _made.Add(go);
        }

        private sealed class Flicker : MonoBehaviour
        {
            public Light lamp;
            public float candela, until, seed;
            public bool steady;

            private void Update()
            {
                float t = Time.time * 5f + seed;
                float wave = steady ? 1f : 0.62f + 0.5f * Mathf.PerlinNoise(t, 3.3f) + 0.3f * (Mathf.PerlinNoise(t * 3.1f, 9.7f) - 0.5f);
                lamp.intensity = Time.time < until ? candela * wave : 0f;
            }
        }

        /// <summary>Burning rubble of a missile hit, as the map's own.</summary>
        private void MakeFire(Cue c)
        {
            var own = new GameObject("[LR2 Film fire]");
            own.SetActive(false);
            own.transform.position = World(c.pos, c.anchor, true);
            var site = own.AddComponent<LR2BlastSite>();
            site.floorDrop = 0f;
            site.seed = c.seed;
            site.craterRadius = Mathf.Clamp(c.size * 2f, 1.6f, 6f);
            own.SetActive(true);
            _made.Add(own);
            Note("fire", c.id);
        }
    }
}
