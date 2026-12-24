using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using LR2.AI;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using LR2.Weapons;
using UnityEngine;
using UnityEngine.AI;

namespace LR2.World
{
    /// <summary>
    /// B279: the same pictures from two versions of the game, to put side by side. <c>-batchmode -lr2PresentDrive LR2_Foundry -lr2PairShots</c>
    /// stands the player at fixed places of the map (spawn points, lamps, the widest view under the open sky), with fixed weather, a fixed time
    /// step and nobody else around, and saves what the player's own camera draws. Further pictures: every sight, gunfire, a hot barrel, another
    /// soldier, an explosion, a thunderstorm. <c>-lr2PresentDrive LR2_MainMenu</c> takes the menu's scene. The file uses nothing that belongs to
    /// one render pipeline, so both versions run the same code. <c>-lr2StudySize 1920x1080</c>, <c>-lr2PairParts spawn,lamp,at,…</c>, <c>-lr2PairAt "x,y,z,yaw,pitch;…"</c>.
    /// </summary>
    internal sealed partial class LR2PairShots
    {
        internal static bool Asked => LR2RunFlags.HasFlag("-lr2PairShots");

        /// <summary>Name of the picture the camera is drawing right now, null when the frame is not kept. Tools of the render pipeline look at it.</summary>
        internal static string Taking;

        private const float Step = 1f / 60f;

        private SoldierController _player;
        private Action<Vector2, bool, bool, bool> _steer;
        private string _folder, _scene;
        private RenderTexture _rt;
        private Drawer _drawer;
        private readonly StringBuilder _list = new StringBuilder("picture\tplace\tyaw\tpitch\tluminance\n");
        private string[] _parts;
        private readonly List<Combatant> _others = new List<Combatant>();      // a soldier switched off leaves the game's own list

        private bool Wanted(string part) => _parts == null || Array.IndexOf(_parts, part) >= 0;

        private void Open(string folder, string scene, Camera view)
        {
            _folder = folder;
            _scene = scene;
            string only = LR2PresenterProbe.Arg("-lr2PairParts");
            _parts = only != null ? only.Split(',') : null;
            int w = 1920, h = 1080;
            string size = LR2PresenterProbe.Arg("-lr2StudySize");
            if (size != null && size.IndexOf('x') > 0) { w = int.Parse(size.Split('x')[0]); h = int.Parse(size.Split('x')[1]); }
            _rt = new RenderTexture(w, h, 32, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "LR2 pair" };
            _rt.Create();
            Time.captureDeltaTime = Step;
            _drawer = new GameObject("[LR2 pair drawer]").AddComponent<Drawer>();
            _drawer.rt = _rt;
            Use(view);
        }

        private void Use(Camera view)
        {
            view.targetTexture = _rt;
            view.aspect = _rt.width / (float)_rt.height;
            _drawer.view = view;
        }

        private void Close()
        {
            File.WriteAllText(Path.Combine(_folder, "pictures.tsv"), _list.ToString());
            Time.captureDeltaTime = 0f;
            UnityEngine.Object.Destroy(_drawer.gameObject);
            Debug.Log("[LR2] " + LR2.Core.LR2TextureStreaming.Report());
            Debug.Log($"[LR2] PAIR SHOTS done: {_scene}, {_list.ToString().Count(c => c == '\n') - 1} pictures in {_folder}");
        }

        private IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }

        private static readonly RaycastHit[] ZeroHits = new RaycastHit[12];

        /// <summary>
        /// B314: the sight line as the frame drew it; call at the end of the frame. The dot of a reflex sight where the gun's
        /// line went through the glass, else the line of the post or of the scope's cross, else the middle of the screen.
        /// </summary>
        private static void DrawnLine(LR2.Weapons.LR2Firearm gun, Camera cam, out Vector3 from, out Vector3 line, out string kind)
        {
            if (LR2.Weapons.LR2CollimatedMark.MarkFrame == Time.frameCount)
            {
                from = LR2.Weapons.LR2CollimatedMark.MarkEye; line = LR2.Weapons.LR2CollimatedMark.MarkLine; kind = "the drawn dot";
                return;
            }
            if (gun != null && gun.TryGetDrawnSightLine(out from, out line, out bool lens)) { kind = lens ? "the drawn cross" : "the drawn post"; return; }
            from = cam.transform.position; line = cam.transform.forward; kind = "the screen middle";
        }

        /// <summary>B314: the first thing the line meets that is not the shooter, up to 300 m.</summary>
        private static Vector3 WallPoint(Vector3 from, Vector3 line, Transform shooter)
        {
            Vector3 end = from + line * 300f;
            float nearest = 300f;
            int count = Physics.RaycastNonAlloc(from, line, ZeroHits, 300f, LR2Layers.BulletMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var hit = ZeroHits[i];
                if (hit.collider == null || (shooter != null && hit.collider.transform.IsChildOf(shooter))) continue;
                if (hit.distance < nearest) { nearest = hit.distance; end = hit.point; }
            }
            return end;
        }

        /// <summary>B329 pictures: the building walls (not the map's edge) at least this long and high, nearest first.</summary>
        private static List<BoxCollider> WallsByDistance(Vector3 from, float minLength, float minHeight, BoxCollider skip)
        {
            var list = new List<BoxCollider>();
            foreach (var box in UnityEngine.Object.FindObjectsByType<BoxCollider>())
            {
                if (box == null || box == skip || !box.enabled || box.attachedRigidbody != null || box.GetComponent<MeshRenderer>() == null) continue;
                if (!CellWall.IsWallShape(box.transform, box, out bool lz) || CellWall.IsOuterWall(box.transform)) continue;
                Vector3 s = box.transform.lossyScale;
                if ((lz ? s.z : s.x) < minLength || s.y < minHeight) continue;
                list.Add(box);
            }
            list.Sort((a, b) => (a.bounds.center - from).sqrMagnitude.CompareTo((b.bounds.center - from).sqrMagnitude));
            return list;
        }

        /// <summary>
        /// B329 pictures: a place in front of a wall with room to stand, from where a line at eye height reaches the wall's middle
        /// first; both sides, a few distances around <paramref name="want"/> and small steps sideways. <paramref name="face"/> looks at the wall.
        /// </summary>
        private static bool ClearStand(BoxCollider wall, Vector3 outside, float want, out Vector3 stand, out Vector3 face)
        {
            CellWall.IsWallShape(wall.transform, wall, out bool lenZ);
            Vector3 axisT = (lenZ ? wall.transform.right : wall.transform.forward).normalized;
            Vector3 axisL = (lenZ ? wall.transform.forward : wall.transform.right).normalized;
            Vector3 foot = wall.bounds.center - Vector3.up * wall.transform.lossyScale.y * 0.5f;
            Vector3 aim = foot + Vector3.up * 1.35f;
            float pref = Vector3.Dot(outside - wall.bounds.center, axisT) >= 0f ? 1f : -1f;
            float[] sides = { pref, -pref }, dists = { want, want - 1.5f, want + 1.5f, want - 3f }, lat = { 0f, 0.8f, -0.8f };
            foreach (float side in sides)
                foreach (float d in dists)
                    foreach (float l in lat)
                    {
                        Vector3 probe = foot + axisT * side * d + axisL * l + Vector3.up * 1.5f;
                        if (!Physics.Raycast(probe, Vector3.down, out var g, 4f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
                        Vector3 eye = g.point + Vector3.up * 1.6f;
                        if (Physics.CheckCapsule(g.point + Vector3.up * 0.45f, eye, 0.3f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
                        Vector3 to = aim - eye;
                        if (!Physics.Raycast(eye, to.normalized, out var h, to.magnitude + 1f, LR2Layers.BulletMask, QueryTriggerInteraction.Ignore)) continue;
                        if (h.collider != wall && h.collider.transform.parent != wall.transform) continue;
                        stand = g.point;
                        face = -axisT * side;
                        return true;
                    }
            stand = default;
            face = default;
            return false;
        }

        private static void ZeroLog(string gunName, string sight, int round, Transform cam, Vector3 mark, Vector3 hit, string kind, float lineMoved, Vector3 aim)
        {
            Vector3 eye = cam.position;
            Vector3 toMark = (mark - eye).normalized, toHit = hit - eye;
            float dist = toHit.magnitude;
            Vector3 m = cam.InverseTransformDirection(toMark), h = cam.InverseTransformDirection(toHit.normalized);
            float up = (Mathf.Atan2(h.y, h.z) - Mathf.Atan2(m.y, m.z)) * Mathf.Rad2Deg, right = (Mathf.Atan2(h.x, h.z) - Mathf.Atan2(m.x, m.z)) * Mathf.Rad2Deg;
            float midUp = Mathf.Atan2(m.y, m.z) * Mathf.Rad2Deg, midRight = Mathf.Atan2(m.x, m.z) * Mathf.Rad2Deg;
            // the round's own line before the cone: how far the look moved it from the drawn mark, and how far the hit lies off it
            Vector3 g = cam.InverseTransformDirection(aim.normalized);
            float aimUp = (Mathf.Atan2(g.y, g.z) - Mathf.Atan2(m.y, m.z)) * Mathf.Rad2Deg, aimRight = (Mathf.Atan2(g.x, g.z) - Mathf.Atan2(m.x, m.z)) * Mathf.Rad2Deg;
            Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS zero {gunName} {sight} round {round}: mark {kind}, the gun's line turned {lineMoved:0.00} deg between the drawn frame and the shot, hit {dist:0.0} m away, {up:+0.000;-0.000} deg up {right:+0.000;-0.000} deg right of the mark = {Mathf.Tan(up * Mathf.Deg2Rad) * dist * 100f:+0;-0} cm up {Mathf.Tan(right * Mathf.Deg2Rad) * dist * 100f:+0;-0} cm right; mark {midUp:+0.00;-0.00} deg up {midRight:+0.00;-0.00} deg right of the screen middle; aim line {aimUp:+0.000;-0.000} deg up {aimRight:+0.000;-0.000} deg right of the mark, hit {up - aimUp:+0.000;-0.000} deg up {right - aimRight:+0.000;-0.000} deg right of the aim line"));
        }

        /// <summary>
        /// <c>-lr2PairParts film</c>: the menu as a run of pictures (every second frame; <c>-lr2FilmFrames</c> pictures) and the
        /// camera's pose of every frame in <c>film.tsv</c>, to judge how a camera moves.
        /// </summary>
        private IEnumerator Film(Camera cam)
        {
            int n = Mathf.Clamp((int)LR2RunFlags.Number("-lr2FilmFrames", 330f), 1, 2000);
            var poses = new StringBuilder("time\tx\ty\tz\tpitch\tyaw\troll\tfov\n");
            float start = Time.unscaledTime;
            for (int i = 0; i < n; i++)
            {
                for (int f = 0; f < 2; f++)
                {
                    if (f == 1) _drawer.path = Path.Combine(_folder, $"film_{i:000}.png");
                    yield return null;
                    var t = cam.transform;
                    Vector3 a = t.eulerAngles;
                    poses.Append(FormattableString.Invariant($"{Time.unscaledTime - start:0.0000}\t{t.position.x:0.00000}\t{t.position.y:0.00000}\t{t.position.z:0.00000}\t{Mathf.DeltaAngle(0f, a.x):0.0000}\t{a.y:0.0000}\t{Mathf.DeltaAngle(0f, a.z):0.0000}\t{cam.fieldOfView:0.00}\n"));
                }
                while (_drawer.path != null) yield return null;
            }
            File.WriteAllText(Path.Combine(_folder, "film.tsv"), poses.ToString());
            Debug.Log($"[LR2] PAIR SHOTS film: {n} pictures, {Time.unscaledTime - start:0.0} s of the menu");
        }

        private static ParticleSystem.Particle[] s_sunkBuf;

        /// <summary>B351: of the particles that bounce (collision on) within 3 m of a hit on the ground, how many lie more than 25 cm
        /// under it: the collision let them through the floor.</summary>
        private static string Sunk(Vector3 at)
        {
            s_sunkBuf ??= new ParticleSystem.Particle[1024];
            int all = 0, under = 0;
            foreach (var ps in UnityEngine.Object.FindObjectsByType<ParticleSystem>())
            {
                if (!ps.collision.enabled || ps.particleCount == 0) continue;
                bool world = ps.main.simulationSpace == ParticleSystemSimulationSpace.World;
                int n = ps.GetParticles(s_sunkBuf);
                for (int i = 0; i < n; i++)
                {
                    Vector3 p = world ? s_sunkBuf[i].position : ps.transform.TransformPoint(s_sunkBuf[i].position);
                    if (new Vector2(p.x - at.x, p.z - at.z).sqrMagnitude > 9f) continue;
                    all++;
                    if (p.y < at.y - 0.25f) under++;
                }
            }
            return $"bouncing pieces near {all}, under the ground {under}";
        }

        private IEnumerator Shot(string name, float wait)
        {
            yield return Frames(Mathf.CeilToInt(wait / Step));
            _drawer.path = Path.Combine(_folder, name + ".png");
            yield return null;
            while (_drawer.path != null) yield return null;
            var t = _drawer.view.transform;
            Vector3 a = t.eulerAngles;
            _list.AppendLine(FormattableString.Invariant($"{name}\t{t.position.x:0.00},{t.position.y:0.00},{t.position.z:0.00}\t{a.y:0.0}\t{(a.x > 180f ? a.x - 360f : a.x):0.0}\t{_drawer.light:0.000}"));
            if (LR2RunFlags.HasFlag("-lr2StreakAB") && LR2.FX.LR2LensStreak.Enabled)
            {
                // B278: the same moment again without the lens streak (time stands still in between), so that only the streak differs
                float scale = Time.timeScale;
                Time.timeScale = 0f;
                LR2.FX.LR2LensStreak.Apply(false);
                yield return null;
                _drawer.path = Path.Combine(_folder, name + "_nostreak.png");
                yield return null;
                while (_drawer.path != null) yield return null;
                LR2.FX.LR2LensStreak.Apply(true);
                Time.timeScale = scale;
            }
        }

        /// <summary>A picture with the holes of rounds and blasts, and the same frozen moment without them (_nohole).</summary>
        private IEnumerator HoleShot(string name, float wait)
        {
            yield return Frames(Mathf.CeilToInt(wait / Step));
            float scale = Time.timeScale;
            Time.timeScale = 0f;
            yield return Shot(name, 0f);
            LR2.FX.LR2ParticleLightSync.HolesOff = true;
            yield return Frames(4);
            yield return Shot(name + "_nohole", 0f);
            LR2.FX.LR2ParticleLightSync.HolesOff = false;
            Time.timeScale = scale;
        }

        /// <summary>12-19 (user: "the grenade fx in this build looks odd"): the same frozen moment of a blast again with one part left
        /// out at a time (flames, smoke, soot, dust, every particle, the flash lights), to find what draws the flat orange slab.</summary>
        private IEnumerator BlastAB(string name)
        {
            float scale = Time.timeScale;
            Time.timeScale = 0f;
            var lights = new List<Light>();
            foreach (var f in UnityEngine.Object.FindObjectsByType<LR2.FX.ExplosionFlash>())
                if (f != null && f.TryGetComponent<Light>(out var l) && l.enabled) lights.Add(l);
            Debug.Log($"[LR2] PAIR SHOTS blast A/B: {lights.Count} flash lights on, intensities {string.Join(", ", lights.Select(l => l.intensity.ToString("0")))}");
            foreach (var part in new[] { "Flame", "Smoke", "Soot", "Dust", "", "light" })
            {
                if (part == "light") foreach (var l in lights) { if (l != null) l.enabled = false; }
                else LR2.FX.LR2Blast.DebugHide(part, true);
                yield return null;
                _drawer.path = Path.Combine(_folder, name + "_no" + (part == "" ? "particles" : part.ToLowerInvariant()) + ".png");
                yield return null;
                while (_drawer.path != null) yield return null;
                if (part == "light") foreach (var l in lights) { if (l != null) l.enabled = true; }
                else LR2.FX.LR2Blast.DebugHide(part, false);
            }
            Time.timeScale = scale;
        }

        // ---- the menu ------------------------------------------------------------------------------------------------------------------

        internal IEnumerator Menu(string folder)
        {
            yield return new WaitForSecondsRealtime(2f);
            var cam = Camera.main;
            if (cam == null) { Debug.LogError("[LR2] PAIR SHOTS: the menu has no camera"); yield break; }
            Open(folder, "menu", cam);
            if (_parts != null && Wanted("film")) yield return Film(cam);
            else for (int i = 0; i < 4; i++) yield return Shot($"menu_{i}", i == 0 ? 5f : 4f);
            Close();
        }

        // ---- a map ---------------------------------------------------------------------------------------------------------------------

        internal IEnumerator Run(SoldierController player, Vector3 outside, float outsideYaw, string folder, string scene, Action<Vector2, bool, bool, bool> steer, Action<float> look)
        {
            _player = player;
            _steer = steer;
            Yard(ref outside, ref outsideYaw);
            Open(folder, scene, player.ViewCamera);
            steer(default, false, false, false);
            look(0f);
            if (player.ActiveFirearm != null) player.ActiveFirearm.SetConfiguredScopeChoice(1);
            var weather = WeatherSystem.Instance;
            if (weather != null && weather.ForceWeatherNow(WeatherKind.DuskClear)) weather.EndThunderRain();
            Alone(null);
            yield return Frames(60);
            At(outside, outsideYaw);
            yield return Frames(540);           // the shower of the match start dries up and the clouds open

            // 1. where a player starts, looking to the middle of the map
            if (Wanted("spawn"))
            {
                var spawns = UnityEngine.Object.FindObjectsByType<SpawnPoint>().Select(s => s.transform).OrderBy(t => t.position.x).ThenBy(t => t.position.z).ThenBy(t => t.position.y).ToList();
                Vector3 mid = Vector3.zero;
                foreach (var s in spawns) mid += s.position / Mathf.Max(1, spawns.Count);
                int n = Mathf.Min(6, spawns.Count);
                for (int k = 0; k < n; k++)
                {
                    var s = spawns[(int)((long)k * spawns.Count / n)];
                    Vector3 to = mid - s.position; to.y = 0f;
                    At(s.position, to.sqrMagnitude > 9f ? Quaternion.LookRotation(to).eulerAngles.y : s.eulerAngles.y);
                    yield return Shot($"spawn_{k}", 2.5f);
                }
            }

            // 1b. places given by hand: -lr2PairAt "x,y,z,yaw,pitch;x,y,z,yaw,pitch" (feet of the player, degrees), pictures at_0, at_1, …
            string places = LR2PresenterProbe.Arg("-lr2PairAt");
            if (places != null && Wanted("at"))
            {
                int k = 0;
                foreach (string one in places.Split(';'))
                {
                    var v = one.Split(',').Select(x => float.Parse(x.Trim(), System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                    if (v.Length < 4) continue;
                    At(new Vector3(v[0], v[1], v[2]), v[3], v.Length > 4 ? v[4] : 0f);
                    // B324: -lr2HoleShots n fires n rounds at what the camera looks at before the picture
                    int holeShots = (int)LR2RunFlags.Number("-lr2HoleShots", 0f);
                    if (holeShots > 0)
                    {
                        yield return new WaitForSecondsRealtime(1.0f);
                        yield return WallBreach.TestFire(holeShots);
                    }
                    yield return Shot($"at_{k++}", 2.5f);
                }
            }

            // B353: the low haze: under a lamp, by a steam leak, in the sun and in the shade; then after somebody ran through and after a blast
            if (_parts != null && Wanted("haze"))
            {
                for (int f = 0; f < 900 && LR2GroundHaze.Instance != null && !LR2GroundHaze.Ready; f++) yield return null;      // the survey of the map
                Debug.Log("[LR2] PAIR SHOTS haze: " + LR2GroundHaze.Describe());
                var done = new Dictionary<string, int>();
                foreach (var (place, radius, kind) in new List<(Vector3, float, string)>(LR2GroundHaze.Places()))
                {
                    done.TryGetValue(kind, out int have);
                    if (have >= (kind == "lamp" ? 3 : 2)) continue;
                    // the side with the longest free view of the patch
                    Vector3 best = Vector3.zero;
                    float free = 0f;
                    for (int k = 0; k < 12; k++)
                    {
                        Vector3 way = Quaternion.Euler(0f, k * 30f, 0f) * Vector3.forward;
                        float len = Physics.Raycast(place + Vector3.up * 1.3f, way, out var stop, radius + 2.5f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) ? stop.distance - 0.4f : radius + 2.5f;
                        if (len > free + 0.05f) { free = len; best = way; }
                    }
                    if (free < 2f) continue;
                    done[kind] = have + 1;
                    string name = $"haze_{kind}_{have}";
                    Vector3 stand = place + best * free;
                    At(new Vector3(stand.x, place.y + 0.05f, stand.z), Quaternion.LookRotation(-best).eulerAngles.y);
                    stand -= best * 1.1f;           // in front of the player's own arms
                    _drawer.pose = new Pose(stand + Vector3.up * 1.55f, Quaternion.LookRotation(place + Vector3.up * 0.2f - (stand + Vector3.up * 1.55f)));
                    yield return Shot(name, 2.5f);
                    if (have == 0)
                    {
                        Vector3 cross = Vector3.Cross(Vector3.up, best), from = place - cross * radius * 0.8f;
                        // the rounds come first: the lane of the runner would hide their holes
                        // three rounds low through the bank: seen from the side, then along their way
                        for (int r = 0; r < 3; r++)
                        {
                            Vector3 low = place + Vector3.up * 0.28f + best * (0.5f * (r - 1));
                            LR2GroundHaze.TestRound(low - cross * radius, low + cross * radius);
                            yield return Frames(6);
                        }
                        yield return HoleShot(name + "_rounds", 0.1f);
                        yield return Frames(200);
                        for (int r = 0; r < 3; r++)
                        {
                            LR2GroundHaze.TestRound(stand + Vector3.up * 1.2f + cross * (0.35f * (r - 1)), place - best * radius * 0.7f + Vector3.up * 0.1f + cross * (0.8f * (r - 1)));
                            yield return Frames(6);
                        }
                        yield return HoleShot(name + "_roundsahead", 0.1f);
                        yield return Frames(200);
                        for (int f = 0; f < 45; f++)
                        {
                            Vector3 a = from + cross * (radius * 1.6f * f / 45f), b = from + cross * (radius * 1.6f * (f + 1) / 45f);
                            LR2GroundHaze.TestRun(a, b, Step);
                            yield return null;
                        }
                        yield return Shot(name + "_run", 0f);
                        yield return Shot(name + "_runlate", 1.5f);         // the lane rolls up and closes from the sides
                        yield return Frames(200);
                        LR2GroundHaze.Blast(place, 5.5f, 1f);
                        yield return HoleShot(name + "_blast", 0.35f);
                        yield return Frames(400);
                        LR2GroundHaze.AddSmoke(place, 1.2f, 1f, new Color(0.45f, 0.43f, 0.40f), 3f);
                        yield return Shot(name + "_smoke", 2f);
                        yield return Frames(900);
                        // a soldier in the middle of the bank, standing and crouched: chest and head have to stay clear
                        var who = _others.Concat(Combatant.All).FirstOrDefault(c => c != null && c.IsAlive && !c.IsLocalPlayer && c.GetComponent<SoldierController>() != null);
                        if (who != null)
                        {
                            var there = who.GetComponent<SoldierController>();
                            Alone(who);
                            float yaw = Quaternion.LookRotation(best).eulerAngles.y;
                            var before = there.InputSource;
                            var puppet = new Puppet();
                            there.InputSource = puppet;
                            there.Teleport(place + Vector3.up * 0.05f, yaw);
                            yield return Shot(name + "_soldier", 2.5f);
                            puppet.now.crouchHold = true;
                            yield return Shot(name + "_soldier_low", 2.5f);
                            there.InputSource = before;
                            Alone(null);
                        }
                    }
                    _drawer.pose = null;
                    yield return Frames(4);
                }
            }

            // 1c. B324: the breaches of the outer walls, from 4 m inside the map, at most four
            if (Wanted("breach"))
            {
                var list = new List<(Vector3 centre, Vector3 inward, float floorY)>(WallBreach.Breaches);
                for (int k = 0; k < list.Count && k < 4; k++)
                {
                    var b = list[k];
                    Vector3 flatIn = new Vector3(b.inward.x, 0f, b.inward.z).normalized;
                    Vector3 feet = b.centre + flatIn * 4f;
                    feet.y = b.floorY;
                    Vector3 toHole = b.centre - (feet + Vector3.up * 1.65f);
                    At(feet, Quaternion.LookRotation(new Vector3(toHole.x, 0f, toHole.z)).eulerAngles.y,
                       Mathf.Clamp(-Mathf.Atan2(toHole.y, new Vector2(toHole.x, toHole.z).magnitude) * Mathf.Rad2Deg, -30f, 30f));
                    yield return Shot($"breach_{k}", 2.5f);
                }
                // -lr2HoleShots n: 2.5 m beside the first breach, n rounds into solid wall (hole_0), then n more (hole_1)
                int shotsHere = (int)LR2RunFlags.Number("-lr2HoleShots", 0f);
                if (shotsHere > 0 && list.Count > 0)
                {
                    var b = list[0];
                    Vector3 flatIn = new Vector3(b.inward.x, 0f, b.inward.z).normalized;
                    Vector3 along = Vector3.Cross(Vector3.up, flatIn).normalized;
                    Vector3 spot = b.centre + along * 2.5f;
                    Vector3 feet = spot + flatIn * 3f;
                    feet.y = b.floorY;
                    At(feet, Quaternion.LookRotation(-flatIn).eulerAngles.y, 0f);
                    for (int round = 0; round < 2; round++)
                    {
                        yield return new WaitForSecondsRealtime(1.0f);
                        yield return WallBreach.TestFire(shotsHere);
                        yield return Shot($"hole_{round}", 1.5f);
                    }
                }
            }

            // 2. lamps from a few steps away: the light of rooms
            if (Wanted("lamp"))
            {
                var seen = new List<(Light lamp, Vector3 from)>();
                var floor = NavMesh.CalculateTriangulation().vertices;
                foreach (var l in UnityEngine.Object.FindObjectsByType<Light>().Where(l => l.type != LightType.Directional && l.isActiveAndEnabled && l.intensity > 0f && l.GetComponentInParent<Combatant>() == null)
                             .OrderBy(l => l.transform.position.x).ThenBy(l => l.transform.position.z).ThenBy(l => l.transform.position.y))
                {
                    Vector3 p = l.transform.position, best = default;
                    float score = float.MaxValue;
                    foreach (var v in floor)
                    {
                        float d = Vector3.Distance(v + Vector3.up * 1.65f, p);
                        if (d < 3f || d > 9f || v.y > p.y) continue;
                        float off = Mathf.Abs(d - 5f);
                        if (off >= score || Physics.Linecast(v + Vector3.up * 1.65f, p - (p - v).normalized * 0.4f, ~0, QueryTriggerInteraction.Ignore)) continue;
                        if (Physics.CheckSphere(v + Vector3.up * 1.1f, 0.35f, ~0, QueryTriggerInteraction.Ignore)) continue;
                        score = off; best = v;
                    }
                    if (score < float.MaxValue) seen.Add((l, best));
                }
                int n = Mathf.Min(5, seen.Count);
                for (int k = 0; k < n; k++)
                {
                    var (lamp, from) = seen[(int)((long)k * seen.Count / n)];
                    Vector3 to = lamp.transform.position - (from + Vector3.up * 1.65f);
                    // a little below the lamp, so that its light on the floor is in the picture
                    At(from + Vector3.up * 0.05f, Quaternion.LookRotation(new Vector3(to.x, 0f, to.z)).eulerAngles.y, Mathf.Clamp(-Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg + 16f, -50f, 30f));
                    yield return Shot($"lamp_{k}", 2.5f);
                }
            }

            // B295: the six lamps the map got last (their numbers are the highest), each from where it is seen best
            if (Wanted("newlamp"))
            {
                var floorAt = NavMesh.CalculateTriangulation().vertices;
                var lamps = UnityEngine.Object.FindObjectsByType<LR2Lamp>().OrderByDescending(l => { string n = l.name; int u = n.LastIndexOf('_'); return u >= 0 && int.TryParse(n.Substring(u + 1), out int v) ? v : -1; }).Take(6).ToArray();
                int shown = 0;
                foreach (var lamp in lamps)
                {
                    var light = lamp.GetComponentInChildren<Light>(true);
                    Vector3 p = light != null ? light.transform.position : lamp.transform.position, best = default;
                    float score = float.MaxValue;
                    foreach (var v in floorAt)
                    {
                        float d = Vector3.Distance(v + Vector3.up * 1.65f, p);
                        if (d < 4f || d > 10f) continue;
                        float off = Mathf.Abs(d - 6f);
                        if (off >= score || Physics.Linecast(v + Vector3.up * 1.65f, p - (p - v).normalized * 0.5f, LR2.Core.LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
                        score = off; best = v;
                    }
                    Debug.Log($"[LR2] PAIR SHOTS newlamp {lamp.name} at {p}, seen {(score < float.MaxValue)}");
                    if (score == float.MaxValue) continue;
                    Vector3 to = p - (best + Vector3.up * 1.65f);
                    At(best + Vector3.up * 0.05f, Quaternion.LookRotation(new Vector3(to.x, 0f, to.z)).eulerAngles.y + 10f, Mathf.Clamp(-Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg + 12f, -50f, 30f));
                    yield return Shot($"newlamp_{shown++}", 2.5f);
                }
            }

            // B304 (hud26, user 12-18: "the exposed wires ... should be on the sidewalls or the ground  , and should also show visible
            // electric bolt"): up to four cables (with -lr2Sparks), each from 2 to 3.5 m away, at rest and in a forced short
            if (Wanted("wires"))
            {
                var floorAt = NavMesh.CalculateTriangulation().vertices;
                int shown = 0;
                var cables = LR2ShortCircuit.Cables;
                Debug.Log($"[LR2] PAIR SHOTS wires: {cables.Count} cables");
                for (int c = 0; c < cables.Count && shown < 4; c++)
                {
                    var cable = cables[c];
                    if (cable == null) continue;
                    Vector3 end = cable.BareEnd, best = default;
                    float score = float.MaxValue;
                    foreach (var v in floorAt)
                    {
                        Vector3 eye = v + Vector3.up * 1.65f;
                        float d = Vector3.Distance(eye, end);
                        if (d < 2f || d > 3.6f || Vector3.Dot(v - end, cable.WallNormal) < 0.8f) continue;
                        float off = Mathf.Abs(d - 2.6f);
                        if (off >= score || Physics.Linecast(eye, end + cable.WallNormal * 0.1f + Vector3.up * 0.05f, LR2.Core.LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
                        score = off; best = v;
                    }
                    if (score == float.MaxValue) continue;
                    Vector3 to = end - (best + Vector3.up * 1.65f);
                    At(best + Vector3.up * 0.05f, Quaternion.LookRotation(new Vector3(to.x, 0f, to.z)).eulerAngles.y, Mathf.Clamp(-Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg - 8f, -50f, 60f));
                    yield return Shot($"wire_{shown}_rest", 2f);
                    cable.ForceShort();
                    yield return Shot($"wire_{shown}_arc", 0f);
                    Debug.Log($"[LR2] PAIR SHOTS wire_{shown}_arc: {cable.Describe()}");
                    // B351: the sparks falling off, then the molten drops lying on the floor
                    yield return Shot($"wire_{shown}_fall", 0.25f);
                    Debug.Log($"[LR2] PAIR SHOTS wire_{shown}_fall: {cable.Describe()}");
                    yield return Shot($"wire_{shown}_floor", 1f);
                    Debug.Log($"[LR2] PAIR SHOTS wire_{shown}_floor: {cable.Describe()}");
                    Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS wire_{shown}: end {end.x:0.00},{end.y:0.00},{end.z:0.00} on the {(cable.OnFloor ? "floor" : "wall")}"));
                    shown++;
                }
            }

            // 3. the widest view: along it, into the sun, away from it, to the ground and to the sky
            Light sun = RenderSettings.sun;
            if (sun == null) foreach (var l in UnityEngine.Object.FindObjectsByType<Light>()) if (l.type == LightType.Directional && (sun == null || l.intensity > sun.intensity)) sun = l;
            Vector3 toSun = sun != null ? -sun.transform.forward : Vector3.up;
            float sunYaw = Mathf.Atan2(toSun.x, toSun.z) * Mathf.Rad2Deg, sunHeight = Mathf.Asin(Mathf.Clamp(toSun.y, -1f, 1f)) * Mathf.Rad2Deg;
            if (Wanted("outside"))
            {
                At(outside, outsideYaw);
                yield return Shot("outside_view", 2.5f);
                At(outside, sunYaw, Mathf.Clamp(12f - sunHeight, -80f, 20f));
                yield return Shot("outside_sun", 2.5f);
                At(outside, sunYaw + 180f, 4f);
                yield return Shot("outside_back", 2.5f);
                At(outside, outsideYaw + 90f, 38f);
                yield return Shot("outside_ground", 2.5f);
                At(outside, outsideYaw + 180f, -55f);
                yield return Shot("outside_sky", 2.5f);
            }

            // 3a. B290: the rolling shutter of the body camera (-lr2Skew switches it on in a run like this one, -lr2SkewSize draws
            // it larger). A picture standing still, then pictures in a turn to the right, to the left and in a fast one, then one
            // in a shake. Upright edges must lean with their top the way of the turn; the middle of the picture must not move.
            if (Wanted("skew"))
            {
                At(outside, outsideYaw);
                yield return Shot("skew_still", 1.5f);
                float[] rates = { 180f, -180f, 420f };
                for (int i = 0; i < rates.Length; i++)
                {
                    At(outside, outsideYaw - rates[i] * 0.25f);
                    yield return Frames(20);
                    look(rates[i]);
                    yield return Frames(15);            // a quarter of a second into the turn: the view is where "skew_still" was
                    yield return Shot($"skew_turn_{i}", 0f);
                    Vector3 s = LR2.FX.LR2ShutterSkew.Last;
                    Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS skew in a turn of {rates[i]:0} degrees a second: lean {s.x:0.00}, squash {s.y:0.00}, bend {s.z:0.00} degrees between the top and the bottom row (effect {(LR2.FX.LR2ShutterSkew.Enabled ? "on" : "off")})"));
                    look(0f);
                    yield return Frames(30);
                }
                At(outside, outsideYaw);
                yield return Frames(30);
                LR2.Characters.CameraShake.AddRumble(1f);
                yield return Shot("skew_shake", 0.1f);
                Vector3 b = LR2.FX.LR2ShutterSkew.Last;
                Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS skew in a shake: lean {b.x:0.00}, squash {b.y:0.00}, bend {b.z:0.00} degrees"));
                yield return Frames(120);
            }

            // 4. the gun: every sight, fire, a hot barrel
            var gun = player.ActiveFirearm;
            if (Wanted("sights") && gun != null)
            {
                At(outside, outsideYaw);
                for (int s = 0; s < LR2Session.ScopeNames.Length; s++)
                {
                    At(outside, outsideYaw);
                    gun.SetConfiguredScopeChoice(s);
                    steer(default, false, true, false);
                    yield return Shot("sight_" + LR2Session.ScopeNames[s].Replace(" ", "").ToLowerInvariant(), 1.8f);
                    Debug.Log($"[LR2] PAIR SHOTS sight {LR2Session.ScopeNames[s]} raised: sight mirrors {LR2.Weapons.LR2SightMirror.Count}, eye to the nearest {LR2.Weapons.LR2SightMirror.Nearest:F3} m");
                    // B297: the same sight at the hip, the view turned so that the sky is mirrored in the pane
                    steer(default, false, false, false);
                    At(outside, outsideYaw, -14f);
                    yield return Shot("sighthip_" + LR2Session.ScopeNames[s].Replace(" ", "").ToLowerInvariant(), 1.2f);
                    Debug.Log($"[LR2] PAIR SHOTS sight {LR2Session.ScopeNames[s]} at the hip: eye to the nearest mirror {LR2.Weapons.LR2SightMirror.Nearest:F3} m");
                }
                steer(default, false, false, false);
                gun.SetConfiguredScopeChoice(1);
            }
            // user 12-18 06:35 ("bullet hit quite below where reds is when shot from a far. specially in the SVD"): one aimed round per
            // sight at the far wall; the log gives how far from the mark it landed, in degrees and in centimetres at that distance
            if (Wanted("zero") && gun != null)
            {
                var cam = player.ViewCamera;
                var endOfFrame = new WaitForEndOfFrame();
                for (int s = 0; s < LR2Session.ScopeNames.Length && cam != null; s++)
                {
                    At(outside, outsideYaw, -1f);
                    gun.SetConfiguredScopeChoice(s);
                    player.RefillAmmo();
                    steer(default, false, true, false);
                    yield return Frames(110);
                    // one aimed round, then four quick ones while the gun comes back from the kick
                    for (int k = 0; k <= 4; k++)
                    {
                        if (k > 0) yield return Frames(LR2RunFlags.HasFlag("-lr2ZeroSlow") ? 40 : 7);
                        int before = LR2.Weapons.Ballistics.LastPlayerShotFrame;
                        Vector3 from = cam.transform.position, line = cam.transform.forward;
                        string kind = "the screen middle";
                        steer(default, true, true, false);
                        // B314: the sight line of every frame as it was drawn (read at the end of the frame); a round fired in
                        // the next frame's Update leaves along that line. The wall point it lay on is compared with the hit, so
                        // that a few millimetres of eye movement between frames do not count (the dot of a reflex sight is a
                        // point on glass 10 to 15 cm from the eye, where 1 mm is half a degree).
                        for (int f = 0; f < 40 && LR2.Weapons.Ballistics.LastPlayerShotFrame == before; f++)
                        {
                            yield return endOfFrame;
                            DrawnLine(gun, cam, out from, out line, out kind);
                            yield return null;
                        }
                        steer(default, false, true, false);
                        if (LR2.Weapons.Ballistics.LastPlayerShotFrame == before) { Debug.Log($"[LR2] PAIR SHOTS zero {gun.name} {LR2Session.ScopeNames[s]} round {k + 1}: did not fire"); break; }
                        Vector3 lineNow = gun.TryGetDrawnSightLine(out _, out Vector3 ln, out _) ? ln : cam.transform.forward;
                        ZeroLog(gun.name, LR2Session.ScopeNames[s], k + 1, cam.transform, WallPoint(from, line, player.transform), LR2.Weapons.Ballistics.LastPlayerEnd, kind, Vector3.Angle(line, lineNow), player.AimDirection);
                        if (k == 0) yield return Shot("zero_" + LR2Session.ScopeNames[s].Replace(" ", "").ToLowerInvariant(), 0.05f);
                    }
                    steer(default, false, true, false);
                    yield return Frames(60);
                }
                steer(default, false, false, false);
                gun.SetConfiguredScopeChoice(1);
            }
            // B220: the prop of each material nearest to the open place, broken in front of the camera (a shot of 999 along the
            // view), pictures 0.1, 0.6 and 2 s after; with -lr2BreakV2 the pieces fit the material
            // B329 (user 12-18 16:11: "firstly it will create holes, then start collapsing"): a building's wall under fire, hole
            // growing, until the part over the hole comes down (needs -lr2Breach -lr2Collapse)
            if (Wanted("collapse"))
            {
                // the nearest building wall with a place in front of it from where the wall can be hit (hud64: on Saltworks the
                // first choice stood behind a low wall that took all 420 rounds)
                BoxCollider target = null;
                Vector3 stand = default, face = default;
                foreach (var box in WallsByDistance(outside, 3.5f, 2.6f, null))
                    if (ClearStand(box, outside, 6.5f, out stand, out face)) { target = box; break; }
                if (target == null) Debug.Log("[LR2] PAIR SHOTS collapse: no building wall with a clear place in front on this map");
                else
                {
                    CellWall.IsWallShape(target.transform, target, out bool lenZ);
                    Vector3 axisL = (lenZ ? target.transform.forward : target.transform.right).normalized;
                    Vector3 sc = target.transform.lossyScale;
                    Vector3 foot = target.bounds.center - Vector3.up * sc.y * 0.5f;
                    At(stand, Mathf.Atan2(face.x, face.z) * Mathf.Rad2Deg, 4f);
                    yield return Frames(40);
                    Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS collapse: wall {target.transform.parent?.name}/{target.name} {(lenZ ? sc.z : sc.x):0.0} x {sc.y:0.0} x {(lenZ ? sc.x : sc.z):0.00} m, surface {SurfaceDetector.Detect(target)}, standing {Vector3.Distance(stand, foot):0.0} m away"));
                    yield return Shot("collapse_before", 0f);
                    Vector3 aim = foot + Vector3.up * 1.35f;
                    int before = CellWall.Collapses, rounds = 0, hitWall = 0;
                    string[] at = { "collapse_hits_a", "collapse_hits_b", "collapse_hits_c" };
                    int shotAt = 0;
                    for (; rounds < 420 && CellWall.Collapses == before; rounds++)
                    {
                        // aim at the edge of the hole as it widens (the way a player keeps firing into its rim), a little wider than high
                        var wall = target.GetComponent<CellWall>();
                        float r = wall != null && wall.BiggestHole > 0f ? wall.BiggestHole + 0.05f : 0.02f;
                        float ang = rounds * 2.39996f;
                        Vector3 p = aim + axisL * (Mathf.Cos(ang) * r * 1.15f) + Vector3.up * (Mathf.Sin(ang) * r * 0.85f);
                        Vector3 eye = _drawer.view.transform.position;
                        Vector3 dir = (p - eye).normalized;
                        if (Physics.Raycast(eye, dir, out var hit, 30f, LR2Layers.BulletMask, QueryTriggerInteraction.Ignore))
                        {
                            var surf = SurfaceDetector.Detect(hit.collider);
                            LR2.FX.ImpactSystem.SpawnBulletImpact(hit.point, hit.normal, dir, surf, false, hit.collider.transform, true);
                            WallBreach.OnBulletHit(hit.collider, hit.point, hit.normal, dir, surf);
                            if (hit.collider.transform == target.transform || hit.collider.transform.parent == target.transform) hitWall++;
                        }
                        if (rounds % 3 == 2) yield return null;
                        float big = wall != null ? wall.BiggestHole : 0f;
                        if (shotAt < at.Length && big >= (shotAt == 0 ? 0.2f : shotAt == 1 ? 0.5f : 0.8f))
                        {
                            yield return Shot(at[shotAt], 0f);
                            Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS {at[shotAt]}: {rounds} rounds, {hitWall} on the wall, biggest hole {big:0.00} m, wall dust {LR2.FX.LR2WallDust.PuffsSent} puffs {LR2.FX.LR2WallDust.BitsSent} bits sent, {LR2.FX.LR2WallDust.Alive} alive"));
                            // B352: the edge of the break from close by and at a slant, where a stair or a flat cut shows
                            Vector3 rim = aim + axisL * (big * 0.8f);
                            _drawer.pose = new Pose(rim - face * 0.75f - axisL * 0.75f + Vector3.up * 0.15f, Quaternion.LookRotation(face * 0.75f + axisL * 0.75f - Vector3.up * 0.15f));
                            yield return Frames(80);
                            yield return Shot("collapse_close_" + (char)('a' + shotAt), 0f);
                            _drawer.pose = null;
                            yield return Frames(4);
                            shotAt++;
                        }
                    }
                    var cw = target.GetComponent<CellWall>();
                    Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS collapse: {rounds} rounds, {hitWall} on the wall, biggest hole {(cw != null ? cw.BiggestHole : 0f):0.00} m, building {(cw != null && cw.Building)}, chunks shot off {CellWall.ChunksKnocked}, falls {CellWall.Collapses - before}: {CellWall.LastCollapse}"));
                    for (int i = 0; i < 9; i++) yield return Shot($"collapse_fall_{i}", 0.15f);
                    yield return Shot("collapse_after", 2.5f);
                    Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS collapse_after: falling pieces {LR2FallingWall.Live}, wall dust {LR2.FX.LR2WallDust.PuffsSent} puffs {LR2.FX.LR2WallDust.BitsSent} bits sent, {LR2.FX.LR2WallDust.Alive} alive"));
                    // B352: the finished opening from the side and the rubble under it
                    _drawer.pose = new Pose(aim - face * 1.5f - axisL * 1.6f + Vector3.up * 0.35f, Quaternion.LookRotation(face * 1.5f + axisL * 1.6f));
                    yield return Shot("collapse_after_side", 0.6f);
                    _drawer.pose = new Pose(aim - face * 2.2f + Vector3.up * 0.4f, Quaternion.LookRotation(face * 2.2f - Vector3.up * 1.9f));
                    yield return Shot("collapse_after_foot", 0.2f);
                    _drawer.pose = null;
                    yield return Frames(4);
                    // a grenade at the foot of the next building wall
                    BoxCollider next = null;
                    Vector3 st3 = default, lk = default;
                    foreach (var box in WallsByDistance(outside, 3f, 2.4f, target))
                        if (ClearStand(box, outside, 7f, out st3, out lk)) { next = box; break; }
                    if (next != null)
                    {
                        Vector3 f3 = next.bounds.center - Vector3.up * next.transform.lossyScale.y * 0.5f;
                        Vector3 blastAt = f3 - lk * 0.5f + Vector3.up * 0.3f;   // on the side the camera stands
                        At(st3, Mathf.Atan2(lk.x, lk.z) * Mathf.Rad2Deg, 2f);
                        yield return Frames(30);
                        yield return Shot("collapse_blast_before", 0f);
                        int was = WallBreach.HolesOpened;
                        WallBreach.OnBlast(blastAt, 1f);
                        LR2.FX.LR2Blast.Frag(blastAt);
                        yield return Shot("collapse_blast", 0.5f);
                        yield return Shot("collapse_blast_after", 2.5f);
                        var nw = next.GetComponent<CellWall>();
                        Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS collapse_blast: {next.name}, holes opened {WallBreach.HolesOpened - was}, biggest {(nw != null ? nw.BiggestHole : 0f):0.00} m, falls {CellWall.Collapses - before}"));
                    }
                }
            }

            if (Wanted("props"))
            {
                var props = UnityEngine.Object.FindObjectsByType<LR2.World.DestructibleProp>(FindObjectsSortMode.None);
                SurfaceType[] kinds = { SurfaceType.Wood, SurfaceType.Glass, SurfaceType.Metal, SurfaceType.Plastic };
                foreach (var kind in kinds)
                {
                    LR2.World.DestructibleProp pick = null;
                    float best = float.MaxValue;
                    foreach (var dp in props)
                    {
                        if (dp == null || !dp.isActiveAndEnabled || dp.surface != kind || !dp.CanBeDamaged) continue;
                        float d = (dp.transform.position - outside).sqrMagnitude;
                        if (d < best) { best = d; pick = dp; }
                    }
                    if (pick == null) { Debug.Log($"[LR2] PAIR SHOTS props {kind}: none on this map"); continue; }
                    Bounds b = new Bounds(pick.transform.position, Vector3.one * 0.5f);
                    foreach (var r in pick.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
                    Vector3 away = outside - b.center; away.y = 0f;
                    away = away.sqrMagnitude > 0.01f ? away.normalized : Vector3.back;
                    float back = 3.2f + b.extents.magnitude;
                    Vector3 stand = b.center + away * back;
                    if (Physics.Raycast(new Vector3(stand.x, b.center.y + 2f, stand.z), Vector3.down, out RaycastHit g, 12f, LR2.Core.LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) stand = g.point;
                    float yaw = Quaternion.LookRotation(-away).eulerAngles.y;
                    float pitch = Mathf.Atan2(stand.y + 1.6f - b.center.y, back) * Mathf.Rad2Deg;
                    At(stand, yaw, pitch);
                    yield return Shot($"props_{kind.ToString().ToLowerInvariant()}_before", 1.2f);
                    Vector3 eye = stand + Vector3.up * 1.6f;
                    var hit = new DamageInfo { amount = 999f, type = DamageType.Bullet, point = b.center, normal = away, direction = (b.center - eye).normalized, distance = back, force = 40f };
                    float took = pick.ApplyDamage(ref hit);
                    yield return Shot($"props_{kind.ToString().ToLowerInvariant()}_0", 0.1f);
                    yield return Shot($"props_{kind.ToString().ToLowerInvariant()}_1", 0.5f);
                    yield return Shot($"props_{kind.ToString().ToLowerInvariant()}_2", 1.4f);
                    Debug.Log($"[LR2] PAIR SHOTS props {kind}: {pick.name} {b.size.x:0.00}x{b.size.y:0.00}x{b.size.z:0.00} m at {back:0.0} m, took {took:0}, pieces v2 {LR2.FX.LR2BreakHull.Enabled}, hulls left {LR2.FX.LR2BreakHull.Left} (crushed from the mesh {LR2.FX.LR2BreakHull.LastCrushed}), break sounds {LR2.FX.LR2BreakSounds.Played}");
                    yield return Frames(200);
                }
            }
            // B326: cloth in the wind, from 6 m on the side of the middle of the map, three pictures half a second apart
            if (Wanted("cloth"))
            {
                var pieces = LR2.World.LR2ClothWind.Pieces;
                int[] pick = { 0, 2, pieces.Count - 1 };   // the first flag, a sheet or tarp, and the last piece (Saltworks: its flag)
                foreach (int i in pick)
                {
                    if (i >= pieces.Count || pieces[i] == null) continue;
                    Vector3 p = pieces[i].transform.position + Vector3.down * 0.5f;
                    Vector3 away = -p; away.y = 0f;
                    away = away.sqrMagnitude > 1f ? away.normalized : Vector3.forward;
                    Vector3 stand = p + away * 6f;
                    if (Physics.Raycast(new Vector3(stand.x, p.y + 2f, stand.z), Vector3.down, out RaycastHit g, 12f, LR2.Core.LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) stand = g.point;
                    // hud60: turned 14 degrees so that the gun at the hip does not hide the piece (it sits left of the middle)
                    float yaw = Quaternion.LookRotation(-away).eulerAngles.y + 14f;
                    float pitch = Mathf.Atan2(stand.y + 1.6f - p.y, 6f) * Mathf.Rad2Deg;
                    At(stand, yaw, pitch);
                    var smr = pieces[i].GetComponent<SkinnedMeshRenderer>();
                    Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS cloth {i}: {pieces[i].name} at {pieces[i].transform.position}, drawn bounds centre {(smr != null ? smr.bounds.center : Vector3.zero)}, simulated {pieces[i].enabled}, camera at {stand} yaw {yaw:0}"));
                    yield return Shot("cloth_" + i + "_a", 1.6f);
                    yield return Shot("cloth_" + i + "_b", 0.5f);
                    yield return Shot("cloth_" + i + "_c", 0.5f);
                    // hud61: the Saltworks tarps did not show; where the simulated vertices really are, and what draws them
                    var cv = pieces[i].vertices;
                    Vector3 lo = Vector3.one * 1e9f, hi = -lo;
                    foreach (var v in cv) { lo = Vector3.Min(lo, v); hi = Vector3.Max(hi, v); }
                    Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS cloth {i} vertices: {cv.Length}, raw from {lo} to {hi}, renderer on {(smr != null && smr.enabled)}, visible {(smr != null && smr.isVisible)}, material {(smr != null && smr.sharedMaterial != null ? smr.sharedMaterial.name : "none")}, layer {pieces[i].gameObject.layer}, active {pieces[i].gameObject.activeInHierarchy}"));
                    // and from 3 m, straight at it
                    Vector3 near = p + away * 3f;
                    if (Physics.Raycast(new Vector3(near.x, p.y + 2f, near.z), Vector3.down, out RaycastHit g2, 12f, LR2.Core.LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) near = g2.point;
                    At(near, Quaternion.LookRotation(-away).eulerAngles.y + 20f, Mathf.Atan2(near.y + 1.6f - p.y, 3f) * Mathf.Rad2Deg);
                    yield return Shot("cloth_" + i + "_near", 0.6f);
                }
                Debug.Log($"[LR2] PAIR SHOTS cloth: {LR2.World.LR2ClothWind.Last}, wind {(LR2.World.WeatherSystem.Instance != null ? LR2.World.WeatherSystem.Wind : -1f):0.00}");
            }
            // B296: a grenade blast and a fuel blast 9 m ahead, each at six moments
            if (Wanted("blast"))
            {
                At(outside, outsideYaw + 13f, 2f);   // the view turned aside: at the hip the gun hides what is straight ahead
                yield return Frames(40);
                Vector3 ahead = outside + Quaternion.Euler(0f, outsideYaw, 0f) * Vector3.forward * 9f;
                if (Physics.Raycast(ahead + Vector3.up * 3f, Vector3.down, out RaycastHit floor, 8f, LR2.Core.LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) ahead = floor.point;
                float[] waits = { 0f, 0.03f, 0.1f, 0.3f, 0.8f, 2f };
                for (int kind = 0; kind < 2; kind++)
                {
                    bool made = kind == 0 ? LR2.FX.LR2Blast.Frag(ahead) : LR2.FX.LR2Blast.Fuel(ahead, 1f);
                    if (kind == 0) LR2.FX.ExplosionFlash.Spawn(ahead + Vector3.up * 0.6f, new Color(1f, 0.84f, 0.62f), 900000f, 42f, 0.16f);
                    else LR2.FX.ExplosionFlash.Spawn(ahead + Vector3.up * 0.6f, new Color(1f, 0.62f, 0.32f), 90000f, 9f, 0.7f);
                    for (int i = 0; i < waits.Length; i++)
                    {
                        yield return Shot((kind == 0 ? "blast_frag_" : "blast_fuel_") + i, waits[i]);
                        if (kind == 0 && i == 2 && LR2RunFlags.HasFlag("-lr2PairBlastAB")) yield return BlastAB("blast_frag_2");
                    }
                    Debug.Log($"[LR2] PAIR SHOTS blast {(kind == 0 ? "frag" : "fuel")}: made {made}, particles in the air {LR2.FX.LR2Blast.Alive}");
                    yield return Frames(300);
                    // B220: what it left once the smoke has gone, from here and from 3.2 m looking down on it
                    if (LR2.FX.LR2BlastScorch.Enabled)
                    {
                        string tag = kind == 0 ? "blast_frag_" : "blast_fuel_";
                        yield return Shot(tag + "mark", 3f);
                        Vector3 along = Quaternion.Euler(0f, outsideYaw, 0f) * Vector3.forward;
                        At(ahead - along * 3.2f, outsideYaw, 38f);
                        yield return Shot(tag + "mark_near", 1.5f);
                        Debug.Log("[LR2] PAIR SHOTS " + LR2.FX.LR2BlastScorch.Describe());
                        At(outside, outsideYaw + 13f, 2f);
                        yield return Frames(30);
                    }
                }
            }
            // B294: the glass of the three magnifying scopes at the hip (the lit glass and what it mirrors), and one of them half raised
            if (Wanted("glass") && gun != null)
            {
                for (int s = 3; s < LR2Session.ScopeNames.Length; s++)
                {
                    At(outside, outsideYaw);
                    gun.SetConfiguredScopeChoice(s);
                    steer(default, false, false, false);
                    yield return Shot("glass_hip_" + (s - 3), 1.2f);
                    if (s != 3) continue;
                    // the same sight looked down on, as when the gun hangs low: the glass faces the sky
                    At(outside, outsideYaw, 30f);
                    yield return Shot("glass_hip_down", 0.6f);
                    At(outside, outsideYaw);
                    steer(default, false, true, false);
                    yield return Shot("glass_raising", 0.1f);
                    yield return Shot("glass_ads", 1.5f);
                }
                steer(default, false, false, false);
                gun.SetConfiguredScopeChoice(1);
                yield return Frames(30);
            }
            if (Wanted("fire") && gun != null)
            {
                At(outside, outsideYaw);
                yield return Frames(90);
                player.RefillAmmo();
                // -lr2PairBare: the side puffs of a gun without a suppressor (the default loadout carries one)
                if (LR2RunFlags.HasFlag("-lr2PairBare")) Debug.Log("[LR2] PAIR SHOTS bare muzzle: " + gun.TryFitBareMuzzle());
                // -lr2PairBurst 90 (B280/B287): that many frames in a row at 60 per second of game time, standing still and then firing,
                // to judge how the smoke moves and whether cloth flickers (a still picture shows neither)
                int burst = Mathf.Clamp((int)LR2RunFlags.Number("-lr2PairBurst", 0f), 0, 600);
                // -lr2PairAim (hud24): the same from behind the sight, where the player lost the tracers
                bool aimFire = LR2RunFlags.HasFlag("-lr2PairAim");
                if (aimFire) { steer(default, false, true, false); yield return Frames(40); }
                for (int i = 0; i < burst / 3; i++) yield return Shot($"idle_{i:000}", 0f);
                steer(default, true, aimFire, false);
                yield return Frames(24);
                for (int i = 0; i < 4; i++)
                {
                    yield return Shot($"fire_{i}", i * 2 * Step);
                    Debug.Log($"[LR2] PAIR SHOTS fire_{i}: tracers {LR2.FX.LR2TracerFx.Describe()}; {gun.DescribeMuzzleFlash()}" + FormattableString.Invariant($"; shooter glow {LR2.FX.LR2ShooterGlow.Pulses} pulses, last {LR2.FX.LR2ShooterGlow.LastPeak:0} cd, scene {LR2.FX.LR2ParticleLightSync.SceneLux:0} lux"));
                }
                // -lr2PairLive (hud25, B308): the burst in real time and without pictures. Kinemation's recoil decides from the real
                // time since the last round whether a round belongs to automatic fire; a picture run takes far longer than that
                // for a frame, so there every round counts as a single shot and the automatic path is never taken.
                bool live = LR2RunFlags.HasFlag("-lr2PairLive");
                if (live) { Time.captureDeltaTime = 0f; Application.targetFrameRate = 120; yield return null; }
                for (int i = 0; i < burst; i++)
                {
                    if (i == burst * 2 / 3) steer(default, false, aimFire, false);   // the last third: the trigger let go, the smoke goes
                    if (live) yield return null; else yield return Shot($"burst_{i:000}", 0f);
                    // hud25 (B308, user 12-18: "The recoil of FAL and ak 74m is totally messed up. goes up gun breaks while held."):
                    // the gun in front of the eye, frame by frame: place in the view (cm), how far the barrel points up and
                    // aside of the view (degrees), its roll, the pitch of the view
                    var eyeCam = player.ViewCamera != null ? player.ViewCamera.transform : null;
                    if (eyeCam != null)
                    {
                        Vector3 at = eyeCam.InverseTransformPoint(gun.transform.position) * 100f;
                        Vector3 fwd = eyeCam.InverseTransformDirection(gun.transform.forward), up = eyeCam.InverseTransformDirection(gun.transform.up);
                        float viewPitch = Mathf.DeltaAngle(0f, eyeCam.eulerAngles.x);
                        Debug.Log(FormattableString.Invariant($"[LR2] PAIR GUN {i:000} t {Time.time:0.000} rounds {gun.AmmoInMagazine} at {at.x:0.0} {at.y:0.0} {at.z:0.0} barrel up {Mathf.Asin(Mathf.Clamp(fwd.y, -1f, 1f)) * Mathf.Rad2Deg:0.00} aside {Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg:0.00} roll {Mathf.Atan2(up.x, up.y) * Mathf.Rad2Deg:0.00} view {-viewPitch:0.00} kick turn {Mathf.DeltaAngle(0f, gun.RecoilKickRotation.eulerAngles.x):0.00} {Mathf.DeltaAngle(0f, gun.RecoilKickRotation.eulerAngles.y):0.00} {Mathf.DeltaAngle(0f, gun.RecoilKickRotation.eulerAngles.z):0.00} place {gun.RecoilKickPlace.x * 100f:0.00} {gun.RecoilKickPlace.y * 100f:0.00} {gun.RecoilKickPlace.z * 100f:0.00}"));
                    }
                }
                if (live) { Time.captureDeltaTime = Step; Application.targetFrameRate = -1; }
                if (burst > 0) steer(default, true, aimFire, false);
                var gunFx = gun.GetComponent<LR2.FX.LR2GunFx>();
                var smoke = gunFx != null ? gunFx.Smoke : null;
                Debug.Log(smoke != null ? $"[LR2] PAIR SHOTS smoke while firing: jets sent {smoke.JetsEmitted}, in the air {smoke.Alive}" : "[LR2] PAIR SHOTS smoke: none");
                yield return Frames(150);
                steer(default, false, false, false);
                yield return Shot("hot_barrel", 0.35f);
                if (smoke != null) Debug.Log($"[LR2] PAIR SHOTS smoke off the hot barrel: threads sent {smoke.WispsEmitted}, in the air {smoke.Alive}");
                yield return Frames(120);
            }

            // 4a. B270: aimed single shots 0.4 s apart (-lr2PairTaps, default 10), the barrel glow and the heat waves after each, then a
            // picture of the barrel. With -lr2Weapon svd the barrel must glow from the eighth round on.
            if (Wanted("heat") && gun != null)
            {
                At(outside, outsideYaw);
                yield return Frames(60);
                player.RefillAmmo();
                var heatFx = gun.GetComponent<LR2.FX.LR2GunFx>();
                int taps = Mathf.Clamp((int)LR2RunFlags.Number("-lr2PairTaps", 10f), 1, 40);
                steer(default, false, true, false);
                yield return Frames(30);
                for (int i = 0; i < taps; i++)
                {
                    int before = gun.AmmoInMagazine;
                    steer(default, true, true, false);
                    yield return Frames(3);
                    steer(default, false, true, false);
                    yield return Frames(21);
                    Debug.Log(FormattableString.Invariant($"[LR2] PAIR HEAT {gun.name} round {i + 1}: fired {before - gun.AmmoInMagazine}, glow {(heatFx != null ? heatFx.GlowLevel : -1f):0.000}, heat waves {(heatFx != null ? heatFx.HeatWaveLevel : -1f):0.000}"));
                }
                yield return Shot("heat_barrel", 0f);
                steer(default, false, false, false);
                yield return Shot("heat_barrel_hip", 0.4f);
            }

            // 4c. B298: the suppressor as an add-on. Bare and fitted: at the hip, in the sight and in the inspect pose (the gun held
            // up sideways); then four pictures of fire with it. -lr2Weapon picks the gun (ak74, fal and svd get the built can).
            if (Wanted("muzzle") && gun != null)
            {
                At(outside, outsideYaw);
                yield return Frames(30);
                for (int k = 0; k < 2; k++)
                {
                    bool on = k == 1;
                    bool ok = gun.SetSuppressor(on);
                    yield return Frames(20);
                    Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS muzzle {gun.name} {(on ? "suppressor" : "bare")}: done {ok}, fitted {gun.SuppressorFitted}, suppressed {gun.IsSuppressed}, of the pack {gun.HasPackSuppressor}, radius {gun.SuppressorRadius:0.000}, ahead {gun.SuppressorLength:0.000}, back {gun.SuppressorBack:0.000}, muzzle point {Vector3.Distance(gun.Muzzle.position, gun.BareMuzzlePosition):0.000} m ahead of the bare one"));
                    string tag = on ? "sup" : "bare";
                    steer(default, false, false, false);
                    yield return Shot("muzzle_" + tag + "_hip", 0.6f);
                    steer(default, false, true, false);
                    yield return Shot("muzzle_" + tag + "_aim", 0.9f);
                    steer(default, false, false, false);
                    yield return Frames(40);
                    player.SetAttachmentEditingForChecks(true);
                    yield return Shot("muzzle_" + tag + "_inspect", 1.6f);
                    player.SetAttachmentEditingForChecks(false);
                    yield return Frames(70);
                }
                player.RefillAmmo();
                steer(default, true, false, false);
                for (int i = 0; i < 4; i++) yield return Shot("muzzle_sup_fire_" + i, 0f);
                steer(default, false, false, false);
                yield return Frames(30);
            }

            // 4b. B271: the ammo number through an empty and a tactical reload, frame by frame in the log (the HUD is not in these
            // pictures). Needs -lr2HudMotion. Lines "[LR2] PAIR HUD <tag> <time> <text> <alpha> <y offset> <progress>".
            if (Wanted("reload") && gun != null)
            {
                At(outside, outsideYaw);
                yield return Frames(60);
                player.RefillAmmo();
                var hud = UnityEngine.Object.FindFirstObjectByType<LR2.UI.HUDController>();
                var mag = hud != null ? hud.magText : null;
                float baseY = mag != null ? mag.rectTransform.anchoredPosition.y : 0f;
                string Line(string tag) => mag == null ? "no HUD" : FormattableString.Invariant(
                    $"[LR2] PAIR HUD {tag} {Time.time:0.000} {mag.text} {mag.canvasRenderer.GetAlpha():0.00} {mag.rectTransform.anchoredPosition.y - baseY:0.0} {gun.ReloadProgress:0.000} {gun.AmmoInMagazine}/{gun.ReserveAmmo}");
                for (int round = 0; round < 2; round++)
                {
                    // round 0: fire the magazine dry (empty reload); round 1: five rounds (tactical reload)
                    steer(default, true, false, false);
                    float stop = Time.time + 8f;
                    int start = gun.AmmoInMagazine, shotFrames = 0;
                    while (Time.time < stop && (round == 0 ? gun.AmmoInMagazine > 0 : start - gun.AmmoInMagazine < 5))
                    {
                        yield return new WaitForEndOfFrame();     // after the HUD's LateUpdate: what the screen shows
                        if (shotFrames++ < 24) Debug.Log(Line("fire" + round));
                    }
                    steer(default, false, false, false);
                    yield return Frames(30);
                    player.RequestReload();
                    float give = Time.time + 6f;
                    int after = 0;
                    while (Time.time < give && after < 40)
                    {
                        yield return new WaitForEndOfFrame();
                        Debug.Log(Line((round == 0 ? "empty" : "tactical") + (gun.IsReloading ? "" : "-after")));
                        if (!gun.IsReloading) after++;
                    }
                }
                yield return Frames(30);
            }

            // 4c. B275: hits at mirrored spots of the own body, from the front and from the sides. Logs the largest turn of the view
            // within 0.4 s: "[LR2] PAIR FLINCH <name> yaw <deg> pitch <deg>" (yaw > 0 is a turn to the right). Needs -lr2BodyMotion.
            if (Wanted("flinch"))
            {
                At(outside, outsideYaw);
                yield return Frames(90);
                var health = player.GetComponent<Health>();
                var view = player.ViewCamera != null ? player.ViewCamera.transform : null;
                Debug.Log($"[LR2] PAIR FLINCH body {(player.Body != null ? "on" : "off")}");
                Transform me = player.transform;
                Vector3 fwd = me.forward, right = me.right, up = Vector3.up, foot = me.position;
                var hits = new (string name, Vector3 at, Vector3 from, HitZone zone)[]
                {
                    ("left shoulder, from the front", foot + up * 1.42f - right * 0.2f, fwd, HitZone.UpperTorso),
                    ("right shoulder, from the front", foot + up * 1.42f + right * 0.2f, fwd, HitZone.UpperTorso),
                    ("chest, from the left", foot + up * 1.3f - right * 0.15f, -right, HitZone.UpperTorso),
                    ("chest, from the right", foot + up * 1.3f + right * 0.15f, right, HitZone.UpperTorso),
                    ("head, left side, from the front", foot + up * 1.68f - right * 0.08f, fwd, HitZone.Head),
                    ("head, right side, from the front", foot + up * 1.68f + right * 0.08f, fwd, HitZone.Head),
                };
                foreach (var h in hits)
                {
                    At(outside, outsideYaw);
                    yield return Frames(120);
                    if (health == null || view == null) { Debug.Log("[LR2] PAIR FLINCH no health or view"); break; }
                    // the same 24 frames without a hit first: what sway and breathing do on their own
                    float baseYaw = 0f, basePitch = 0f;
                    {
                        float y0 = view.eulerAngles.y, p0 = view.eulerAngles.x;
                        for (int f = 0; f < 24; f++)
                        {
                            yield return new WaitForEndOfFrame();
                            baseYaw = Mathf.Max(baseYaw, Mathf.Abs(Mathf.DeltaAngle(y0, view.eulerAngles.y)));
                            basePitch = Mathf.Max(basePitch, Mathf.Abs(Mathf.DeltaAngle(p0, view.eulerAngles.x)));
                        }
                    }
                    var gunNow = player.ActiveFirearm != null ? player.ActiveFirearm.transform : null;
                    float yaw0 = view.eulerAngles.y, pitch0 = view.eulerAngles.x, bestYaw = 0f, bestPitch = 0f, bestGun = 0f;
                    Quaternion gun0 = gunNow != null ? Quaternion.Inverse(view.rotation) * gunNow.rotation : Quaternion.identity;
                    // 28 is a rifle round to the body (k = 1 in LR2BodyMotion.Hit); healed after each, so the six hits never kill.
                    // At() keeps the player invulnerable for the pictures; that shield is dropped for the hit, or nothing lands.
                    _drawer.keep = null;
                    health.CancelSpawnProtection();
                    float before = health.Current + health.Armor;
                    var info = new DamageInfo { amount = 28f, type = DamageType.Bullet, zone = h.zone, point = h.at, normal = h.from, direction = -h.from, force = 20f };
                    health.ApplyDamage(ref info);
                    float taken = before - health.Current - health.Armor;
                    for (int f = 0; f < 24; f++)
                    {
                        yield return new WaitForEndOfFrame();
                        float dy = Mathf.DeltaAngle(yaw0, view.eulerAngles.y), dp = -Mathf.DeltaAngle(pitch0, view.eulerAngles.x);
                        if (Mathf.Abs(dy) > Mathf.Abs(bestYaw)) bestYaw = dy;
                        if (Mathf.Abs(dp) > Mathf.Abs(bestPitch)) bestPitch = dp;
                        if (gunNow != null) bestGun = Mathf.Max(bestGun, Quaternion.Angle(gun0, Quaternion.Inverse(view.rotation) * gunNow.rotation));
                    }
                    Debug.Log(FormattableString.Invariant($"[LR2] PAIR FLINCH {h.name}: yaw {bestYaw:+0.00;-0.00} pitch {bestPitch:+0.00;-0.00} (still: yaw {baseYaw:0.00} pitch {basePitch:0.00}), gun against the view {bestGun:0.00} deg, health taken {taken:0}"));
                    health.Heal(100f);
                    player.RefillAmmo();
                }
                yield return Frames(30);
            }

            // 4c-2. B275 for the bots (user 12-16: "add flinching to both player and enemy"): the same mirrored hits on a bot that
            // stands still, measured on its head bone. "[LR2] PAIR FLINCHBOT <name> yaw <deg> pitch <deg>" against the head's own
            // motion without a hit. Needs -lr2BodyMotion.
            if (Wanted("flinchbot"))
            {
                SoldierController bot = null;
                // earlier parts switch the other soldiers off (they leave Combatant.All): look in that list too, then bring one back
                foreach (var c in _others.Concat(Combatant.All).Distinct())
                {
                    var s = c != null && c.IsAlive && !c.IsLocalPlayer ? c.GetComponent<SoldierController>() : null;
                    if (s != null && s.Animator != null) { bot = s; break; }
                }
                if (bot != null && !bot.gameObject.activeSelf)
                {
                    Alone(bot.GetComponent<Combatant>());
                    yield return Frames(20);   // the animator settles before the still baseline
                }
                if (bot == null) Debug.Log("[LR2] PAIR FLINCHBOT no bot");
                else
                {
                    Debug.Log($"[LR2] PAIR FLINCHBOT {bot.name} body {(bot.Body != null ? "on" : "off")}");
                    var brain = bot.GetComponent<BotController>();
                    if (brain != null) brain.enabled = false;
                    var bh = bot.GetComponent<Health>();
                    Transform head = LR2Bones.Get(bot.Animator, HumanBodyBones.Head);
                    if (head == null) head = bot.transform;
                    foreach (var side in new[] { ("left shoulder, from the front", -1f, 1.42f, 0.2f, HitZone.UpperTorso), ("right shoulder, from the front", 1f, 1.42f, 0.2f, HitZone.UpperTorso),
                                                 ("head, left side, from the front", -1f, 1.68f, 0.08f, HitZone.Head), ("head, right side, from the front", 1f, 1.68f, 0.08f, HitZone.Head) })
                    {
                        yield return Frames(90);
                        if (bh == null || !bot.Combatant.IsAlive) { Debug.Log("[LR2] PAIR FLINCHBOT the bot is gone"); break; }
                        Transform b = bot.transform;
                        // the head's motion on its own first (breathing, idle), against the body's root
                        float stillYaw = 0f, stillPitch = 0f;
                        Quaternion h0 = Quaternion.Inverse(b.rotation) * head.rotation;
                        for (int f = 0; f < 24; f++)
                        {
                            yield return new WaitForEndOfFrame();
                            Vector3 e = (Quaternion.Inverse(h0) * (Quaternion.Inverse(b.rotation) * head.rotation)).eulerAngles;
                            stillYaw = Mathf.Max(stillYaw, Mathf.Abs(Mathf.DeltaAngle(0f, e.y)));
                            stillPitch = Mathf.Max(stillPitch, Mathf.Abs(Mathf.DeltaAngle(0f, e.x)));
                        }
                        h0 = Quaternion.Inverse(b.rotation) * head.rotation;
                        Vector3 at = b.position + Vector3.up * side.Item3 + b.right * (side.Item2 * side.Item4);
                        bh.CancelSpawnProtection();
                        var info = new DamageInfo { amount = 28f, type = DamageType.Bullet, zone = side.Item5, point = at, normal = b.forward, direction = -b.forward, force = 20f };
                        bh.ApplyDamage(ref info);
                        float bestYaw = 0f, bestPitch = 0f;
                        for (int f = 0; f < 24; f++)
                        {
                            yield return new WaitForEndOfFrame();
                            Vector3 e = (Quaternion.Inverse(h0) * (Quaternion.Inverse(b.rotation) * head.rotation)).eulerAngles;
                            float dy = Mathf.DeltaAngle(0f, e.y), dp = -Mathf.DeltaAngle(0f, e.x);
                            if (Mathf.Abs(dy) > Mathf.Abs(bestYaw)) bestYaw = dy;
                            if (Mathf.Abs(dp) > Mathf.Abs(bestPitch)) bestPitch = dp;
                        }
                        Debug.Log(FormattableString.Invariant($"[LR2] PAIR FLINCHBOT {side.Item1}: head yaw {bestYaw:+0.00;-0.00} pitch {bestPitch:+0.00;-0.00} (still: yaw {stillYaw:0.00} pitch {stillPitch:0.00})"));
                        bh.Heal(100f);
                    }
                    if (brain != null) brain.enabled = true;
                }
                yield return Frames(30);
            }

            // 4d. B273: "[LR2] PAIR DROP <gun> <speed> m/s zero <m>: 25 m <cm>, 60 m <cm>, 100 m <cm>, 150 m <cm>" for every gun the
            // game knows, and which tracer runs. Needs -lr2BulletDrop (and -lr2TracerV2) in a scripted run.
            if (Wanted("drop"))
            {
                Debug.Log($"[LR2] PAIR DROP bullet drop {(BulletPath.Enabled ? "on" : "off")}, burning tracer {(LR2.FX.LR2TracerFx.Enabled ? "on" : "off")}");
                foreach (var def in Resources.FindObjectsOfTypeAll<WeaponDefinition>().OrderBy(d => d.name))
                {
                    var path = BulletPath.For(def, false);
                    if (path.Straight) { Debug.Log($"[LR2] PAIR DROP {def.name}: straight (speed {def.muzzleVelocity})"); continue; }
                    Debug.Log(FormattableString.Invariant($"[LR2] PAIR DROP {def.name} {path.Speed:0} m/s zero {def.zeroDistance:0}: 25 m {path.Rise(25f) * 100f:+0.0;-0.0} cm, 60 m {path.Rise(60f) * 100f:+0.0;-0.0} cm, 100 m {path.Rise(100f) * 100f:+0.0;-0.0} cm, 150 m {path.Rise(150f) * 100f:+0.0;-0.0} cm"));
                }
            }

            // 4e. B274: the killcam's fast track against its old 60 per second pictures, while firing. Game time runs at 144 frames per
            // second here (a fast screen), then back at the pictures' 60.
            if (Wanted("track") && gun != null && KillcamDirector.Instance != null)
            {
                for (int round = 0; round < 2; round++)
                {
                    At(outside, outsideYaw);
                    player.RefillAmmo();
                    bool aim = round == 1;
                    steer(default, false, aim, false);
                    yield return Frames(90);
                    Time.captureDeltaTime = 1f / 144f;
                    float t0 = Time.time;
                    steer(default, true, aim, false);
                    float stop = Time.time + 1.2f;
                    while (Time.time < stop) yield return null;
                    steer(default, false, aim, false);
                    stop = Time.time + 0.4f;
                    while (Time.time < stop) yield return null;
                    Debug.Log($"[LR2] PAIR TRACK {(aim ? "aim" : "hip")} {gun.name}: {KillcamDirector.Instance.DebugTrackReport(player, t0, Time.time)}");
                    Time.captureDeltaTime = Step;
                }
                steer(default, false, false, false);
                yield return Frames(30);
            }

            // 5. another soldier, three steps away. B219: a live one of each side (worn uniforms), standing on the ground, front, back and close
            if (Wanted("soldier"))
            {
                var me = _player.GetComponent<Combatant>();
                var pool = _others.Concat(Combatant.All).Where(c => c != null && c.IsAlive && !c.IsLocalPlayer && c.GetComponent<SoldierController>() != null).Distinct().ToList();
                var picks = new List<(Combatant who, string tag)>();
                var foe = pool.FirstOrDefault(c => TeamUtil.AreHostile(c, me));
                var mate = pool.FirstOrDefault(c => !TeamUtil.AreHostile(c, me));
                if (foe != null) picks.Add((foe, ""));
                if (mate != null) picks.Add((mate, "_mate"));
                if (picks.Count == 0) Debug.Log("[LR2] PAIR SHOTS soldier: no live soldier");
                Vector3 ahead = Quaternion.Euler(0f, outsideYaw, 0f) * Vector3.forward;
                Vector3 Ground(float dist)
                {
                    Vector3 p = outside + ahead * dist;
                    return Physics.Raycast(p + Vector3.up * 2.5f, Vector3.down, out var hit, 6f, LR2.Core.LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)
                        ? hit.point + Vector3.up * 0.05f : p + Vector3.up * 0.05f;
                }
                foreach (var (other, tag) in picks)
                {
                    var sc = other.GetComponent<SoldierController>();
                    At(outside, outsideYaw);
                    Alone(other);
                    Vector3 at = Ground(2.8f);
                    float lookDown = Mathf.Clamp(Mathf.Atan2(outside.y + 1.6f - (at.y + 0.9f), 2.8f) * Mathf.Rad2Deg, -20f, 30f);
                    sc.Teleport(at, outsideYaw + 200f);
                    At(outside, outsideYaw, lookDown);
                    yield return Shot("soldier" + tag, 2f);
                    foreach (var mr in other.GetComponentsInChildren<Renderer>(true))   // the team marks as drawn (12-19 lights check)
                        if (mr != null && mr.name.StartsWith("Mark ", StringComparison.Ordinal))
                            Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS soldier mark {mr.name}: on {mr.enabled && mr.gameObject.activeInHierarchy}, material {(mr.sharedMaterial != null ? mr.sharedMaterial.name : "none")}, at {other.transform.InverseTransformPoint(mr.bounds.center)}, size {mr.bounds.size}, layer {mr.gameObject.layer}, screen {(Camera.main != null ? Camera.main.WorldToScreenPoint(mr.bounds.center) : Vector3.zero)}, seen {mr.isVisible}"));
                    var marks = other.GetComponentInChildren<LR2.Characters.SoldierMarkings>(true);
                    if (marks != null) Debug.Log($"[LR2] PAIR SHOTS soldier mark gaps (cm to the drawn body):{marks.GapReport()}");
                    sc.Teleport(at, outsideYaw + 25f);
                    yield return Shot("soldier_back" + tag, 1.2f);
                    // the back seen square (the aim pose turns the chest about 40 deg right of the feet), with the marks and without
                    // them: which red is a mark and which is the uniform's own (12-19 user: "The red on the back looks aweful")
                    sc.Teleport(at, outsideYaw - 35f);
                    yield return Shot("soldier_back_square" + tag, 1.2f);
                    var markRs = new List<Renderer>();
                    foreach (var mr in other.GetComponentsInChildren<Renderer>(true))
                        if (mr != null && mr.enabled && mr.name.StartsWith("Mark ", StringComparison.Ordinal)) { mr.enabled = false; markRs.Add(mr); }
                    yield return Shot("soldier_back_square_nomarks" + tag, 0.3f);
                    foreach (var mr in markRs) if (mr != null) mr.enabled = true;
                    // the two factions in the same pose and light: the foe dressed in the allied uniform for a moment (12-19, user:
                    // "do what [AAA games] do with skins": the factions are told apart by their uniforms)
                    var svis = other.GetComponent<SoldierVisuals>();
                    if (svis != null && mate == null && tag.Length == 0)
                    {
                        svis.ApplyMaterialsNow(true);
                        yield return Shot("soldier_back_square_allied", 0.3f);
                        sc.Teleport(at, outsideYaw + 200f);
                        yield return Shot("soldier_allied", 1.2f);
                        svis.ApplyMaterialsNow(false);
                        yield return Shot("soldier_front_again", 0.3f);
                    }
                    Vector3 near = Ground(1.7f);
                    sc.Teleport(near, outsideYaw + 160f);
                    At(outside, outsideYaw, Mathf.Clamp(lookDown + 18f, 10f, 40f));
                    yield return Shot("soldier_legs" + tag, 1.2f);
                }
                if (picks.Count > 0) { Alone(null); At(outside, outsideYaw); }
            }

            // B60e: the right hand of a soldier from its right side and from above, for the five rifles and the pistol: at rest, in the
            // sights, while it fires and at rest again (needs -lr2TriggerFinger; run it once without). On a stage above the map.
            if (_parts != null && Wanted("finger"))
            {
                var other = _others.Concat(Combatant.All).FirstOrDefault(c => c != null && c.IsAlive && !c.IsLocalPlayer && c.GetComponent<SoldierController>() != null);
                var mirror = other != null ? other.GetComponentInChildren<GenericBoneMirror>(true) : null;
                if (mirror != null)
                {
                    var sc = other.GetComponent<SoldierController>();
                    Alone(other);
                    var stage = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    stage.name = "[LR2 hand stage]";
                    stage.transform.localScale = new Vector3(80f, 1f, 80f);
                    Vector3 high = outside + Vector3.up * 60f;
                    stage.transform.position = high - Vector3.up * 0.5f;
                    Physics.SyncTransforms();
                    high += Vector3.up * 0.05f;
                    Vector3 ahead = Quaternion.Euler(0f, outsideYaw, 0f) * Vector3.forward;
                    var before = sc.InputSource;
                    var puppet = new Puppet();
                    sc.InputSource = puppet;
                    puppet.now.absoluteLook = true;
                    puppet.now.aimYaw = outsideYaw + 90f;
                    int guns = LR2Session.PrimaryWeaponNames.Length;
                    for (int g = 0; g <= guns; g++)
                    {
                        if (g < guns) sc.CheckGiveGun(g);
                        sc.Teleport(high + ahead * 3f, outsideYaw + 90f);
                        At(high - ahead * 2f, outsideYaw);
                        puppet.now.weaponSlot = g < guns ? 0 : 1;
                        yield return Frames(150);
                        var held = sc.ActiveFirearm;
                        if (held == null) continue;
                        string name = "finger_" + held.DisplayName.Replace(' ', '_');
                        foreach (string pose in new[] { "rest", "aim", "fire", "again" })
                        {
                            puppet.now.aim = pose == "aim" || pose == "fire";
                            puppet.now.fire = pose == "fire";
                            yield return Frames(pose == "fire" ? 4 : pose == "again" ? 110 : 60);
                            var knuckle = mirror.GetVisualBone(HumanBodyBones.RightIndexProximal);
                            if (knuckle == null) break;
                            for (int view = 0; view < 2; view++)
                            {
                                Vector3 at = knuckle.position, f = held.Muzzle != null ? held.Muzzle.forward : sc.AimDirection, r = Vector3.Cross(Vector3.up, f).normalized;
                                Vector3 eye = at + (view == 0 ? r * 0.36f + Vector3.up * 0.03f : r * 0.2f + Vector3.up * 0.26f) + f * 0.04f;
                                _drawer.pose = new Pose(eye, Quaternion.LookRotation(at + f * 0.04f - eye));
                                yield return Shot($"{name}_{pose}_{(view == 0 ? "side" : "above")}", 0f);
                            }
                        }
                        puppet.now.aim = puppet.now.fire = false;
                        Debug.Log($"[LR2] PAIR SHOTS finger: {held.DisplayName}, {(LR2TriggerFinger.Enabled ? "on" : "off")}");
                    }
                    _drawer.pose = null;
                    sc.InputSource = before;
                    UnityEngine.Object.Destroy(stage);
                    Alone(null);
                    At(outside, outsideYaw);
                }
                else Debug.Log("[LR2] PAIR SHOTS finger: no live soldier");
            }

            // B354: one soldier walks through every kind of movement while a camera goes along
            if (_parts != null && Wanted("legs")) yield return LegsFilm(outside, outsideYaw);
            if (_parts != null && Wanted("fall")) yield return FallFilm(outside, outsideYaw);
            if (_parts != null && Wanted("litter")) yield return LitterFilm();
            if (_parts != null && Wanted("gun")) yield return GunFilm(outside, outsideYaw);
            if (_parts != null && Wanted("melee")) yield return MeleeFilm(outside, outsideYaw); // LR2PairShots.Melee.cs
            if (_parts != null && Wanted("wall")) yield return WallFilm(outside, outsideYaw);
            if (_parts != null && Wanted("pistol")) yield return PistolCheck(outside, outsideYaw);
            if (_parts != null && Wanted("dark")) yield return DarkFilm(outside, outsideYaw);
            if (_parts != null && Wanted("tac")) yield return TacFilm(outside, outsideYaw);     // LR2PairShots.Tac.cs
            if (_parts != null && Wanted("state")) yield return StateFilm(outside, outsideYaw); // LR2PairShots.States.cs
            if (_parts != null && Wanted("rails")) yield return RailsFilm(outside, outsideYaw); // LR2PairShots.Rails.cs
            if (_parts != null && Wanted("levolution")) yield return LevolutionFilm(outside, outsideYaw); // LR2PairShots.Levolution.cs
            if (_parts != null && Wanted("bricks")) yield return BrickFilm(outside, outsideYaw); // LR2PairShots.Bricks.cs
            if (_parts != null && Wanted("roof")) yield return RoofFilm(outside, outsideYaw); // LR2PairShots.Lintels.cs
            if (_parts != null && Wanted("lintel")) yield return LintelFilm(outside, outsideYaw); // LR2PairShots.Lintels.cs
            if (_parts != null && Wanted("bigroof")) yield return BigRoofFilm(outside, outsideYaw); // LR2PairShots.Roofs.cs
            if (_parts != null && Wanted("site")) yield return SiteFilm(outside, outsideYaw); // LR2PairShots.Site.cs
            if (_parts != null && Wanted("detail")) yield return DetailFilm(outside, outsideYaw); // LR2PairShots.Detail.cs
            if (_parts != null && Wanted("dust")) yield return DustFilm(outside, outsideYaw); // LR2PairShots.Dust.cs

            // B296: the fires of the map, each from about 5 m at three moments
            if (Wanted("flame"))
            {
                var floorAt = NavMesh.CalculateTriangulation().vertices;
                int shown = 0;
                foreach (var fire in UnityEngine.Object.FindObjectsByType<FireHazard>().OrderBy(f => f.transform.position.x).ThenBy(f => f.transform.position.z))
                {
                    if (shown >= 2) break;
                    Vector3 p = fire.transform.position + Vector3.up * 0.5f, best = default;
                    float score = float.MaxValue;
                    foreach (var v in floorAt)
                    {
                        float d = Vector3.Distance(v + Vector3.up * 1.65f, p);
                        if (d < 4f || d > 8f) continue;
                        float off = Mathf.Abs(d - 5f);
                        if (off >= score || Physics.Linecast(v + Vector3.up * 1.65f, p - (p - v).normalized * 0.6f, LR2.Core.LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
                        score = off; best = v;
                    }
                    if (score == float.MaxValue) continue;
                    Vector3 to = p - (best + Vector3.up * 1.65f);
                    At(best + Vector3.up * 0.05f, Quaternion.LookRotation(new Vector3(to.x, 0f, to.z)).eulerAngles.y + 13f, Mathf.Clamp(-Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg - 6f, -50f, 30f));
                    yield return Shot($"flame_{shown}_a", 2.5f);
                    yield return Shot($"flame_{shown}_b", 0.12f);
                    yield return Shot($"flame_{shown}_c", 0.12f);
                    shown++;
                }
                Debug.Log($"[LR2] PAIR SHOTS flame: fires shown {shown}");
            }

            // 6. an explosion
            if (Wanted("blast"))
            {
                At(outside, outsideYaw);
                yield return Frames(60);
                Vector3 ahead = Quaternion.Euler(0f, outsideYaw, 0f) * Vector3.forward;
                float free = Physics.Raycast(outside + Vector3.up * 1.2f, ahead, out var wall, 14f, ~0, QueryTriggerInteraction.Ignore) ? wall.distance - 1.5f : 14f;
                var frag = LR2Grenade.Throw(null, player.GetComponent<Combatant>(), outside + ahead * Mathf.Max(4f, free) + Vector3.up * 0.6f, Vector3.zero);
                float give = Time.time + 12f;
                while (frag != null && !frag.IsExploded && Time.time < give) yield return null;
                for (int i = 0; i < 5; i++) yield return Shot($"blast_{i}", i == 0 ? 0f : i == 1 ? 0.08f : i == 2 ? 0.3f : i == 3 ? 0.8f : 2f);
                yield return Frames(240);
            }

            // 6b. B285: a lamp is shot out and then shot down. -lr2PairBreak "x,y,z,yaw,pitch": where the player stands; the lamp
            // nearest to the middle of the view is hit
            string breakAt = LR2PresenterProbe.Arg("-lr2PairBreak");
            if (breakAt != null && Wanted("break"))
            {
                var v = breakAt.Split(',').Select(x => float.Parse(x.Trim(), System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                At(new Vector3(v[0], v[1], v[2]), v[3], v.Length > 4 ? v[4] : 0f);
                yield return Shot("break_0", 2f);
                var eye = _drawer.view.transform;
                LR2Lamp hit = null;
                float bestDot = 0.5f;
                foreach (var l in UnityEngine.Object.FindObjectsByType<LR2Lamp>())
                {
                    Vector3 to = l.transform.position - eye.position;
                    float dot = Vector3.Dot(to.normalized, eye.forward);
                    if (to.magnitude < 14f && dot > bestDot) { bestDot = dot; hit = l; }
                }
                if (hit == null) Debug.Log("[LR2] PAIR SHOTS break: no lamp in view");
                else
                {
                    var info = new DamageInfo { amount = 30f, type = DamageType.Bullet, point = hit.transform.position, normal = -eye.forward, direction = eye.forward, force = 40f };
                    hit.ApplyDamage(ref info);
                    yield return Shot("break_1", 0.02f);
                    yield return Shot("break_2", 0.7f);
                    Debug.Log($"[LR2] PAIR SHOTS break: {hit.name} broken {hit.Broken} can be damaged {hit.CanBeDamaged}");
                    hit.ApplyDamage(ref info);
                    yield return Shot("break_3", 0.3f);
                    yield return Shot("break_4", 1.6f);
                    var body = UnityEngine.Object.FindObjectsByType<Rigidbody>().Where(r => r.name == "Body").OrderBy(r => (r.position - hit.transform.position).sqrMagnitude).FirstOrDefault();
                    Debug.Log($"[LR2] PAIR SHOTS break: fallen {!hit.CanBeDamaged}, body at {(body != null ? body.position.ToString("0.00") : "none")}, lamp was at {hit.transform.position:0.00}");
                }
            }

            // 6c. B272: the own soldier is killed (needs -lr2DeathVision). The last part of a run: the player is dead after it
            if (Wanted("dying"))
            {
                At(outside, outsideYaw);
                yield return Frames(30);
                _drawer.keep = null;
                _player.Health.SetInvulnerable(0f);
                yield return Frames(2);
                var fwd = _player.transform.forward;
                var info = new DamageInfo { amount = 9999f, type = DamageType.Bullet, point = _player.transform.position + Vector3.up * 1.3f, normal = fwd, direction = -fwd, force = 40f };
                float took = _player.Health.ApplyDamage(ref info);
                Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS dying: damage {took:0}, dead {_player.IsDead}, death voice {LR2.Characters.PainVoice.OwnDeathVoiceSeconds:0.000} s"));
                float[] at = { 0.05f, 0.25f, 0.3f, 0.3f, 0.5f, 0.8f };
                for (int i = 0; i < at.Length; i++)
                {
                    yield return Shot($"dying_{i}", at[i]);
                    if (i == 3) LR2.UI.CombatPostFX.LogViewCheck();
                    Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS dying_{i}: fall {_player.DeathFall:0.00} vision {LR2.UI.CombatPostFX.DeathVision:0.00} eye height {_drawer.view.transform.position.y - _player.transform.position.y:0.00}"));
                }
            }

            // 6d. B306 (user 12-18 16:05: "The rain droplets need to react like this with the ground"): the splashes where the rain meets
            // the ground (LR2RainImpacts; needs -lr2RainImpacts and -lr2WetNow), from the eye and from a camera 0.45 m above the ground,
            // three frames apart, and the same spot without them
            if (Wanted("rain") && weather != null && weather.ForceWeatherNow(WeatherKind.Thunderstorm))
            {
                At(outside, outsideYaw, -8f);
                yield return Frames(300);
                weather.StormFx?.Quiet(30f);
                yield return Frames(30);
                yield return Shot("rain_view", 0f);
                Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS rain_view: rain {weather.EffectiveRain:0.00}, wet {weather.Wetness:0.00}, wet materials {weather.WetMaterialCount}, light {_drawer.light:0.000}, {LR2RainImpacts.Describe()}"));
                Vector3 fwd = Quaternion.Euler(0f, outsideYaw, 0f) * Vector3.forward;
                Vector3 spot = outside + fwd * 2.6f;
                float gy = Physics.Raycast(spot + Vector3.up * 2f, Vector3.down, out var gh, 6f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) ? gh.point.y : outside.y;
                var low = new Pose(new Vector3(spot.x, gy + 0.45f, spot.z), Quaternion.Euler(18f, outsideYaw, 0f));
                _drawer.pose = low;
                LR2RainImpacts.FocusOverride = low.position;
                yield return Frames(20);
                for (int i = 0; i < 3; i++)
                {
                    yield return Shot($"rain_ground_{i}", 0f);
                    yield return Frames(2);
                }
                Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS rain_ground: ground at {gy:0.00}, light {_drawer.light:0.000}, {LR2RainImpacts.Describe()}"));
                LR2RainImpacts.Show = false;
                yield return Frames(4);
                yield return Shot("rain_ground_off", 0f);
                Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS rain_ground_off: light {_drawer.light:0.000}"));
                LR2RainImpacts.Show = true;
                _drawer.pose = new Pose(new Vector3(spot.x, gy + 1.6f, spot.z) - fwd * 1.5f, Quaternion.Euler(32f, outsideYaw, 0f));
                LR2RainImpacts.FocusOverride = _drawer.pose.Value.position;
                yield return Frames(20);
                yield return Shot("rain_down", 0f);
                _drawer.pose = null;
                LR2RainImpacts.FocusOverride = null;
                yield return Frames(10);
                At(outside, outsideYaw + 90f, -4f);
                yield return Shot("rain_side", 0.3f);
                Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS rain_side: light {_drawer.light:0.000}, {LR2RainImpacts.Describe()}"));
            }

            // 6d2. B306: drips and rivulets off the map's edges in a storm (needs -lr2RunOff), each place with and without them
            foreach (var kind in new[] { WeatherKind.Drizzle, WeatherKind.Thunderstorm })
            {
                if (_parts == null || !Wanted("runoff") || weather == null || !weather.ForceWeatherNow(kind)) break;
                At(outside, outsideYaw, 0f);
                yield return Frames(900);
                weather.StormFx?.Quiet(90f);
                Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS runoff: {LR2RunOff.Describe()}, rain {weather.EffectiveRain:0.00}, wet {weather.Wetness:0.00}"));
                int drips = 0, runs = 0;
                Vector3 before = Vector3.positiveInfinity;
                foreach (var (place, low, normal) in new List<(Vector3, float, Vector3)>(LR2RunOff.Places()))
                {
                    bool wall = normal != Vector3.zero;
                    if ((wall ? runs : drips) >= 3 || (place - before).sqrMagnitude < 36f) continue;
                    // from the front of a face at eye height; a drip from the side with the free view
                    float eyeY = Mathf.Max(low + 1.6f, place.y - (wall ? 1.2f : 1.0f));
                    Vector3 target = new Vector3(place.x, wall ? place.y - 0.7f : place.y - 0.4f, place.z), eye = Vector3.zero;
                    bool found = false;
                    for (int k = 0; k < 12 && !found; k++)
                    {
                        Vector3 way = wall ? Quaternion.Euler(0f, (k % 2 == 0 ? 1f : -1f) * k * 5f, 0f) * new Vector3(normal.x, 0f, normal.z).normalized
                                           : Quaternion.Euler(0f, k * 30f, 0f) * Vector3.forward;
                        eye = new Vector3(place.x, eyeY, place.z) + way * (wall ? 1.7f : 2.2f);
                        found = !Physics.Linecast(eye, target + way * 0.15f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) && !Physics.CheckSphere(eye, 0.2f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore);
                    }
                    if (!found) continue;
                    before = place;
                    string name = (kind == WeatherKind.Drizzle ? "day_" : "storm_") + (wall ? $"wall_{runs++}" : $"drip_{drips++}");
                    _drawer.pose = new Pose(eye, Quaternion.LookRotation(target - eye));
                    yield return Frames(30);
                    yield return Shot(name, 0f);
                    yield return Shot(name + "_b", 0.15f);
                    LR2RunOff.Hidden = true;
                    yield return Frames(3);
                    yield return Shot(name + "_off", 0f);
                    LR2RunOff.Hidden = false;
                    if (!wall)
                    {
                        _drawer.pose = new Pose(new Vector3(eye.x, low + 0.9f, eye.z), Quaternion.LookRotation(new Vector3(place.x, low, place.z) - new Vector3(eye.x, low + 0.9f, eye.z)));
                        yield return Frames(4);
                        yield return Shot(name + "_ring", 0f);
                    }
                }
                _drawer.pose = null;
                yield return Frames(4);
                Debug.Log($"[LR2] PAIR SHOTS runoff: pictures of {drips} drips and {runs} rivulets");
            }

            // 6d2b. B290: dust off the ground under a muzzle: a burst from low over the ground, from the shooter's eye and from the side
            if (_parts != null && Wanted("muzzledust"))
            {
                Vector3 ground = outside, ahead = Vector3.forward;
                float free = 0f;
                for (int k = 0; k < 12; k++)
                {
                    Vector3 way = Quaternion.Euler(0f, k * 30f, 0f) * Vector3.forward;
                    float len = Physics.Raycast(outside + Vector3.up * 0.5f, way, out var stop, 20f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) ? stop.distance : 20f;
                    if (len > free) { free = len; ahead = way; }
                }
                if (Physics.Raycast(outside + Vector3.up, Vector3.down, out var floor, 4f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) ground = floor.point;
                Vector3 muzzle = ground + ahead * 0.75f + Vector3.up * 0.26f, side = Vector3.Cross(Vector3.up, ahead);
                foreach (bool own in new[] { true, false })
                {
                    Vector3 eye = own ? ground + Vector3.up * 0.36f : ground + ahead * 1.1f + side * 2.6f + Vector3.up * 0.7f;
                    _drawer.pose = new Pose(eye, own ? Quaternion.LookRotation(ahead) : Quaternion.LookRotation(muzzle + Vector3.up * 0.05f - eye));
                    yield return Shot(own ? "muzzledust_eye_before" : "muzzledust_side_before", 4.5f);
                    int sent = LR2.FX.LR2WallDust.PuffsSent;
                    for (int k = 0; k < 6; k++)
                    {
                        LR2.FX.LR2WallDust.Muzzle(muzzle, ahead, false);
                        yield return Frames(5);
                        if (k == 0 || k == 5) yield return Shot((own ? "muzzledust_eye_" : "muzzledust_side_") + (k + 1), 0f);
                    }
                    yield return Shot(own ? "muzzledust_eye_after" : "muzzledust_side_after", 0.7f);
                    Debug.Log($"[LR2] PAIR SHOTS muzzledust: {LR2.FX.LR2WallDust.PuffsSent - sent} puffs, surface {SurfaceDetector.Detect(floor.collider)}");
                }
                _drawer.pose = null;
                yield return Frames(4);
            }

            // 6d3. B220: rounds into a stack of sacks or a sandbag (needs -lr2SandWear): before, during, after, and well worn
            if (_parts != null && Wanted("sacks"))
            {
                int n = 0;
                foreach (var prop in UnityEngine.Object.FindObjectsByType<DestructibleProp>().OrderBy(q => q.transform.position.x).ToList())
                {
                    if (n >= 3 || prop == null || LR2SandWear.Find(prop.transform) == null) continue;
                    Debug.Log($"[LR2] PAIR SHOTS sacks: {prop.name} at {prop.transform.position}, layer {LayerMask.LayerToName(prop.gameObject.layer)}");
                    var box = new Bounds(prop.transform.position, Vector3.zero);
                    foreach (var r in prop.GetComponentsInChildren<Renderer>()) if (r.enabled) box.Encapsulate(r.bounds);
                    Vector3 eye = Vector3.zero, aim = new Vector3(box.center.x, Mathf.Lerp(box.min.y, box.max.y, 0.62f), box.center.z);
                    bool found = false;
                    for (int k = 0; k < 72 && !found; k++)
                    {
                        eye = aim + Quaternion.Euler(0f, k * 30f, 0f) * Vector3.forward * (2.3f - 0.25f * (k / 12)) + Vector3.up * 0.2f;
                        found = !Physics.CheckSphere(eye, 0.12f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) && Physics.Raycast(eye, aim - eye, out var first, 4f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)
                                && first.collider.GetComponentInParent<DestructibleProp>() == prop;
                    }
                    if (!found) continue;
                    _drawer.pose = new Pose(eye, Quaternion.LookRotation(aim - eye));
                    yield return Shot($"sacks_{n}_before", 1f);
                    foreach (int shots in new[] { 1, 2 })
                    {
                        for (int k = 0; k < shots; k++)
                        {
                            Vector3 dir = (aim + new Vector3((k - 1) * 0.12f * (shots - 1) / 2f, k * 0.06f, 0f) - eye).normalized;
                            Ballistics.Fire(null, null, eye + dir * 0.3f, dir, eye, false, null);
                            yield return Frames(6);
                        }
                        yield return Shot($"sacks_{n}_{shots}_pour", 0.6f);
                        yield return Shot($"sacks_{n}_{shots}_after", 2.5f);
                        if (shots == 2)     // the heaps on the floor below
                        {
                            _drawer.pose = new Pose(eye, Quaternion.LookRotation(aim + Vector3.down * 1.5f - eye));
                            yield return Shot($"sacks_{n}_floor", 0.1f);
                        }
                    }
                    bool batched = false;
                    foreach (var r in prop.GetComponentsInChildren<Renderer>()) batched |= r.isPartOfStaticBatch;
                    Debug.Log($"[LR2] PAIR SHOTS sacks_{n}: {prop.name} at {box.center}, size {box.size}, static batch {batched}");
                    n++;
                }
                _drawer.pose = null;
                yield return Frames(4);
                Debug.Log($"[LR2] PAIR SHOTS sacks: {n} props");
            }

            // 6e. 12-19 (user: "the blood and water droplet on top of the gun should be more on the visible surface", "make sure its seen by
            // the player"): ten seconds of storm on a spot under the open sky, the eye looking a little down at the gun and the arm, then
            // blood as from a kill at arm's length, fresh and 20 s later
            if (Wanted("drops") && weather != null)
            {
                Vector3 open = outside;
                bool found = false;
                for (int i = 0; i < 80 && !found; i++)
                {
                    float a = i * 2.39996f, r = 1.5f + i * 0.5f;
                    Vector3 p = outside + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                    if (!Physics.Raycast(p + Vector3.up * 3f, Vector3.down, out RaycastHit g, 8f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
                    if (Physics.Raycast(g.point + Vector3.up * 0.5f, Vector3.up, 80f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
                    if (Physics.CheckSphere(g.point + Vector3.up * 1.1f, 0.6f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
                    if (UnityEngine.AI.NavMesh.SamplePosition(g.point, out var nh, 0.5f, UnityEngine.AI.NavMesh.AllAreas)) { open = nh.position; found = true; }
                }
                At(open, outsideYaw, 16f);
                var fx = LR2.FX.GunBloodFX.Instance;
                // blood first, in the light the map starts in
                yield return Frames(30);
                if (fx != null)
                {
                    fx.TestBlood();
                    yield return Frames(3);
                    yield return Shot("drops_blood", 0f);
                    Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS drops_blood: open sky {found} at {open}, {fx.DescribeDrops()}"));
                    yield return Shot("drops_blood_dry", 20f);
                    Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS drops_blood_dry: {fx.DescribeDrops()}"));
                }
                if (weather.ForceWeatherNow(WeatherKind.Thunderstorm))
                {
                    weather.StormFx?.Quiet(90f);
                    yield return Frames(Mathf.CeilToInt(10f / Step));
                    yield return Shot("drops_rain", 0f);
                    Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS drops_rain: rain {weather.EffectiveRain:0.00}, indoors {weather.CameraIndoors}, {(fx != null ? fx.DescribeDrops() : "no GunBloodFX")}"));
                    yield return Shot("drops_rain_b", 3f);
                    Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS drops_rain_b: {(fx != null ? fx.DescribeDrops() : "no GunBloodFX")}"));
                    // q141: the beads in a brighter light (the storm's are seen by lightning and lamps only)
                    if (weather.ForceWeatherNow(WeatherKind.Drizzle))
                    {
                        yield return Frames(Mathf.CeilToInt(8f / Step));
                        yield return Shot("drops_drizzle", 0f);
                        Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS drops_drizzle: rain {weather.EffectiveRain:0.00}, {(fx != null ? fx.DescribeDrops() : "no GunBloodFX")}"));
                        // q142: a lunge forward (about 1.2 g for 0.4 s, as a sprint starts) should send the bigger beads running back
                        // toward the eye and leave small ones behind
                        var joltCam = Camera.main;
                        if (fx != null && joltCam != null)
                        {
                            fx.TestJolt(joltCam.transform.forward * 12f, 0.4f);
                            yield return Frames(Mathf.CeilToInt(1.5f / Step));
                            yield return Shot("drops_jolt", 0f);
                            Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS drops_jolt: {fx.DescribeDrops()}"));
                        }
                    }
                }
            }

            // 6b. B350 (user 12-20: "How can the tracers be more like bf6? And be more realistic? Also more hit particles"): hits on
            // each kind of surface at 6 and 22 m, frame by frame, a body hit, then rounds that cross the view and rounds that
            // pass close by, in the map's own light and again in a storm. -lr2PairHitsDark: only the storm. The view turns until
            // both spots on the ground are in plain sight; "[LR2] PAIR HITS <tag>: ... screen <x> <y>" gives where the hit is.
            if (Wanted("hits"))
            {
                bool darkOnly = LR2RunFlags.HasFlag("-lr2PairHitsDark");
                // a way to look where both spots are on open ground and nothing stands between them and the eye
                float hitYaw = outsideYaw;
                Vector3 eye0 = outside + Vector3.up * 1.6f;
                for (int k = 0; k < 24; k++)
                {
                    float yaw = outsideYaw + k * 15f;
                    Vector3 f = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward, sd = Vector3.Cross(Vector3.up, f);
                    bool clear = true;
                    foreach (float d in new[] { 6f, 22f })
                    {
                        Vector3 p = eye0 + f * d - sd * (d * 0.12f);
                        if (!Physics.Raycast(p + Vector3.up * 4f, Vector3.down, out RaycastHit g, 12f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)
                            || Mathf.Abs(g.point.y - outside.y) > 0.6f
                            || Physics.Linecast(eye0, g.point + Vector3.up * 0.15f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)
                            || Physics.CheckSphere(g.point + Vector3.up * 1.2f, 1.0f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) { clear = false; break; }
                    }
                    if (clear) { hitYaw = yaw; break; }
                }
                Debug.Log(FormattableString.Invariant($"[LR2] PAIR HITS looking {hitYaw:0} (map's way {outsideYaw:0})"));
                for (int pass = darkOnly ? 1 : 0; pass < 2; pass++)
                {
                    string light = pass == 0 ? "day" : "storm";
                    if (pass == 1)
                    {
                        if (weather == null || !weather.ForceWeatherNow(WeatherKind.Thunderstorm)) break;
                        weather.StormFx?.Quiet(120f);
                    }
                    At(outside, hitYaw, 6f);
                    yield return Frames(pass == 1 ? Mathf.CeilToInt(8f / Step) : 60);
                    var cam = Camera.main;
                    var view = cam != null ? cam.transform : null;
                    if (view == null) { Debug.Log("[LR2] PAIR HITS no camera"); break; }
                    Vector3 eye = view.position, ahead = Vector3.ProjectOnPlane(view.forward, Vector3.up).normalized;
                    Vector3 side = Vector3.Cross(Vector3.up, ahead);
                    Debug.Log(FormattableString.Invariant($"[LR2] PAIR HITS {light}: scene {LR2.FX.LR2ParticleLightSync.SceneLux:0} lux"));
                    if (pass == 0)
                    {
                        foreach (var kind in new[] { SurfaceType.Concrete, SurfaceType.Metal, SurfaceType.Wood, SurfaceType.Dirt })
                            foreach (float d in new[] { 6f, 22f })
                            {
                                Vector3 p = eye + ahead * d - side * (d * 0.12f);
                                if (!Physics.Raycast(p + Vector3.up * 4f, Vector3.down, out RaycastHit g, 12f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                                {
                                    Debug.Log($"[LR2] PAIR HITS {kind} {d:0} m: no ground");
                                    continue;
                                }
                                Vector3 from = eye + side * 0.15f - Vector3.up * 0.12f;
                                Vector3 dir = (g.point - from).normalized;
                                LR2.FX.ImpactSystem.SpawnBulletImpact(g.point, g.normal, dir, kind, false, null, true);
                                string tag = $"hits_{light}_{kind.ToString().ToLowerInvariant()}_{d:0}";
                                Vector3 sp = cam.WorldToViewportPoint(g.point);
                                float t0 = Time.time;
                                yield return Shot(tag + "_a", 0f);
                                yield return Shot(tag + "_b", 4f * Step);
                                yield return Shot(tag + "_c", 12f * Step);
                                yield return Shot(tag + "_d", 30f * Step);
                                yield return Shot(tag + "_e", 60f * Step);
                                Debug.Log(FormattableString.Invariant($"[LR2] PAIR HITS {tag}: at {g.point:F1} screen {sp.x:0.000} {sp.y:0.000}, pictures over {Time.time - t0:0.00} s, {LR2.FX.ImpactSystem.DescribeHits()}, {Sunk(g.point)}"));
                                yield return Frames(Mathf.CeilToInt(3f / Step));
                            }
                        // a body hit at 7 m, chest high, toward the left of the sight
                        Vector3 body = eye + ahead * 7f - side * 1.0f - Vector3.up * 0.3f;
                        LR2.FX.ImpactSystem.SpawnBlood(body, -ahead, ahead, false);
                        Vector3 bp = cam.WorldToViewportPoint(body);
                        yield return Shot("hits_day_blood_a", 0f);
                        yield return Shot("hits_day_blood_b", 6f * Step);
                        yield return Shot("hits_day_blood_c", 20f * Step);
                        Debug.Log(FormattableString.Invariant($"[LR2] PAIR HITS hits_day_blood: screen {bp.x:0.000} {bp.y:0.000}"));
                        yield return Frames(Mathf.CeilToInt(2f / Step));
                    }
                    // rounds of the other side crossing the view 14 m ahead, one picture each while it flies; then a burst from 80 m
                    // ahead that passes 1.2 m to the right of the eye
                    for (int k = 0; k < 2; k++)
                    {
                        bool close = k == 1;
                        string tag = $"hits_{light}_tracer_{(close ? "near" : "cross")}";
                        float t0 = Time.time;
                        for (int r = 0; r < 4; r++)
                        {
                            Vector3 from = close ? eye + ahead * 80f + side * (3f + r * 0.3f) + Vector3.up * 0.4f : eye + ahead * (14f + r) - side * (20f + r * 3f) + Vector3.up * (0.6f + r * 0.2f);
                            Vector3 to = close ? eye - ahead * 30f + side * (1.2f + r * 0.1f) - Vector3.up * 1.5f : eye + ahead * (16f + r) + side * 60f + Vector3.up * (0.3f + r * 0.15f);
                            LR2.FX.TracerSystem.Spawn(from, to, false, null, BulletPath.For(null, false), false);
                            yield return Shot($"{tag}_{r}", 0f);
                        }
                        yield return Shot(tag + "_late", 3f * Step);
                        yield return Shot(tag + "_smoke", 0.4f);
                        Debug.Log(FormattableString.Invariant($"[LR2] PAIR HITS {tag}: over {Time.time - t0:0.00} s, tracers {LR2.FX.LR2TracerFx.Describe()}"));
                        yield return Frames(Mathf.CeilToInt(2.5f / Step));
                    }
                }
            }

            // 7. the thunderstorm
            if (Wanted("storm") && weather != null && weather.ForceWeatherNow(WeatherKind.Thunderstorm))
            {
                At(outside, outsideYaw);
                yield return Frames(480);
                var storm = weather.StormFx;
                if (storm != null) storm.Quiet(6f);
                yield return Frames(60);
                yield return Shot("storm_view", 0f);
                Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS storm_view: rain {weather.EffectiveRain:0.00}, wet {weather.Wetness:0.00}, {LR2LensRain.Describe()}, {LR2Puddles.Describe()}"));
                if (storm != null)
                {
                    // B281: a flash in the clouds and a bolt on the map, each held at its peak for the picture
                    var view = player.ViewCamera;
                    storm.Hold(2f);
                    storm.CloudFlash(view, 1f, Quaternion.Euler(-17f, outsideYaw + 14f, 0f) * Vector3.forward);
                    yield return Frames(8);
                    yield return Shot("storm_flash", 0f);
                    storm.Hold(0f);
                    yield return Frames(90);
                    storm.Quiet(6f);
                    storm.Hold(2f);
                    bool found = storm.Strike(view);
                    yield return Frames(3);
                    yield return Shot("storm_strike", 0f);
                    storm.Hold(0f);
                    Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS storm: weight {weather.StormDeep:0.00}, cloud flashes {storm.CloudFlashes}, bolts {storm.Strikes}, place found {found}, bolt at {storm.LastStrikePoint.x:0.0},{storm.LastStrikePoint.y:0.0},{storm.LastStrikePoint.z:0.0}"));
                    yield return Frames(90);
                    storm.Quiet(6f);
                    // B289: a strike on the ground about 30 m in front: flash, sparks, grit, and what its thunder does
                    // 38 degrees right of the view and 12 m out: open floor, not hidden by the gun or the burning barrel
                    Vector3 front = Quaternion.Euler(0f, view.transform.eulerAngles.y + 38f, 0f) * Vector3.forward;
                    if (Physics.Raycast(view.transform.position + front * 12f + Vector3.up * 200f, Vector3.down, out RaycastHit ground, 400f,
                            LR2.Core.LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                    {
                        storm.Quiet(8f);
                        storm.Hold(0.25f);
                        storm.StrikeAt(view, ground.point);
                        // a bullet hole beside it: shows whether this floor takes decals at all
                        Vector3 beside = ground.point + Vector3.Cross(Vector3.up, front).normalized * 1.5f;
                        if (Physics.Raycast(beside + Vector3.up * 2f, Vector3.down, out RaycastHit floor, 6f, LR2.Core.LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                        {
                            LR2.FX.ImpactSystem.SpawnBulletImpact(floor.point, floor.normal, Vector3.down, LR2.Combat.SurfaceType.Concrete, false, null, true);
                            Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS strike at {ground.point.y:0.00} m on {ground.collider.name}; test hole on {floor.collider.name} at {floor.point.y:0.00} m"));
                        }
                        yield return Frames(7);
                        var shake = LR2.Characters.CameraShake.Instance;
                        var rolls = new System.Text.StringBuilder();
                        Vector3 aim0 = view.transform.forward;
                        yield return Shot("strike_close_0", 0f);
                        if (shake != null) rolls.Append(FormattableString.Invariant($" 0: {shake.RumbleRoll:0.00}"));
                        yield return Shot("strike_close_1", 0.3f);
                        if (shake != null) rolls.Append(FormattableString.Invariant($" 1: {shake.RumbleRoll:0.00}"));
                        storm.Hold(0f);
                        yield return Shot("strike_close_2", 0.6f);
                        if (shake != null) rolls.Append(FormattableString.Invariant($" 2: {shake.RumbleRoll:0.00}"));
                        yield return Shot("strike_close_3", 0.6f);
                        if (shake != null) rolls.Append(FormattableString.Invariant($" 3: {shake.RumbleRoll:0.00}"));
                        Debug.Log("[LR2] PAIR SHOTS strike marks at 1.5 s: " + storm.ScorchState);
                        yield return Shot("strike_close_4", 2.5f);
                        Debug.Log("[LR2] PAIR SHOTS strike marks at 4 s: " + storm.ScorchState);
                        Vector3 aim1 = view.transform.forward;
                        float aimMoved = 2f * Mathf.Rad2Deg * Mathf.Atan2((aim0 - aim1).magnitude, (aim0 + aim1).magnitude);
                        Debug.Log("[LR2] PAIR SHOTS strike close: " + storm.LastThunder);
                        Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS strike rumble: roll in degrees at the pictures{rolls}; the aim moved {aimMoved:0.000} deg"));
                        // a close look at the mark: 3.5 m back from it, looking down 40 degrees; beside it, 1 m to the right, a control
                        // projector with the concrete bullet-hole decal material (the one shots leave), 0.8 m wide
                        var concrete = LR2.FX.SurfaceLibrary.Instance != null ? LR2.FX.SurfaceLibrary.Instance.Get(LR2.Combat.SurfaceType.Concrete) : null;
                        Material controlMat = concrete != null ? (concrete.decalMaterial != null ? concrete.decalMaterial : concrete.holeMaterial) : null;
                        Vector3 right = Vector3.Cross(Vector3.up, front).normalized;
                        var scorchMat = LR2.FX.LR2FxLibrary.Instance != null ? LR2.FX.LR2FxLibrary.Instance.lightningScorch : null;
                        void Control(Material mat, Vector3 at, float size)
                        {
                            if (mat == null || !Physics.Raycast(at + Vector3.up * 2f, Vector3.down, out RaycastHit fl, 6f, LR2.Core.LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) return;
                            var cgo = new GameObject("Pair Control Decal " + mat.name);
                            cgo.SetActive(false);
                            var cdp = cgo.AddComponent<UnityEngine.Rendering.HighDefinition.DecalProjector>();
                            cdp.material = mat;
                            cdp.pivot = Vector3.zero;
                            cdp.size = new Vector3(size, size, 1f);
                            cgo.transform.SetPositionAndRotation(fl.point + Vector3.up * 0.05f, Quaternion.Euler(90f, 0f, 0f));
                            cgo.SetActive(true);
                        }
                        Control(controlMat, ground.point + right * 2.5f, 0.8f);     // right: the bullet decal
                        Control(scorchMat, ground.point - right * 2.5f, 2.0f);      // left: the strike mark material
                        Vector3 stand = ground.point - front * 3.5f;
                        if (Physics.Raycast(stand + Vector3.up * 3f, Vector3.down, out RaycastHit standHit, 8f, LR2.Core.LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                            stand = standHit.point;
                        At(stand, Quaternion.LookRotation(front).eulerAngles.y, 40f);
                        yield return Frames(20);
                        yield return Shot("strike_mark", 0f);
                        Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS strike mark close-up: control decal {(controlMat != null ? controlMat.name : "none")}; marks {storm.ScorchState}"));
                        At(outside, outsideYaw);
                        yield return Frames(20);
                        yield return Frames(120);
                    }
                    // B289: a strike 70 m away with the view turned to it and 22 degrees up: the forks and the arms in the sky
                    float webYaw = outsideYaw + 40f;
                    Vector3 toWeb = Quaternion.Euler(0f, webYaw, 0f) * Vector3.forward;
                    At(outside, webYaw, -22f);
                    yield return Frames(30);
                    RaycastHit webGround = default;
                    bool webFound = false;
                    foreach (float webDist in new[] { 60f, 45f, 30f })
                        if (Physics.Raycast(view.transform.position + toWeb * webDist + Vector3.up * 200f, Vector3.down, out webGround, 400f,
                                LR2.Core.LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) { webFound = true; break; }
                    if (!webFound) Debug.Log("[LR2] PAIR SHOTS strike web: no ground found 30 to 60 m out");
                    else
                    {
                        storm.Quiet(8f);
                        storm.Hold(0.4f);
                        storm.StrikeAt(view, webGround.point);
                        yield return Frames(10);
                        yield return Shot("strike_web", 0f);
                        storm.Hold(0f);
                        yield return Shot("strike_web_after", 0.25f);
                        Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS strike web: {storm.LastBranches}"));
                        yield return Frames(120);
                    }
                }
                else Debug.Log("[LR2] PAIR SHOTS storm: no storm effects");
                At(outside, sunYaw, -15f);
                yield return Shot("storm_sky", 2f);
                weather.ForceWeatherNow(WeatherKind.Fog);
                At(outside, outsideYaw);
                yield return Frames(540);
                yield return Shot("fog_view", 0f);
            }
            // 8. B274: a real killcam. A hostile soldier stands 9 m ahead for 2.5 s (its own brain decides what it does), then the player
            // dies by its hand, and the replay shows that soldier's eyes. Last, because the player is dead afterwards.
            if (Wanted("killcam") && KillcamDirector.Instance != null)
            {
                // the parts before have put the others away (Alone): the first hostile soldier is woken and stands still
                var enemy = _others.Concat(Combatant.All).FirstOrDefault(c => c != null && c.IsAlive && !c.IsLocalPlayer && c.GetComponent<SoldierController>() != null
                                                                            && TeamUtil.AreHostile(c, _player.GetComponent<Combatant>()));
                if (enemy == null) Debug.Log("[LR2] PAIR KILLCAM: no hostile soldier");
                else
                {
                    Alone(enemy);
                    At(outside, outsideYaw);
                    Vector3 ahead = Quaternion.Euler(0f, outsideYaw, 0f) * Vector3.forward;
                    float free = Physics.Raycast(outside + Vector3.up * 1.2f, ahead, out var wall, 12f, ~0, QueryTriggerInteraction.Ignore) ? wall.distance - 1f : 9f;
                    var esc = enemy.GetComponent<SoldierController>();
                    esc.Teleport(outside + ahead * Mathf.Clamp(free, 4f, 9f) + Vector3.up * 0.05f, outsideYaw + 180f);
                    float stand = Time.time + 2.5f;
                    while (Time.time < stand) yield return null;
                    _drawer.keep = null;
                    _player.Health.CancelSpawnProtection();
                    var gunOf = esc.ActiveFirearm;
                    var info = new DamageInfo { amount = 9999f, type = DamageType.Bullet, zone = HitZone.UpperTorso, attacker = enemy, source = gunOf != null ? gunOf.gameObject : null,
                        weaponName = gunOf != null ? gunOf.DisplayName : "", point = _player.transform.position + Vector3.up * 1.3f, normal = -ahead, direction = ahead, force = 40f };
                    _player.Health.ApplyDamage(ref info);
                    Debug.Log($"[LR2] PAIR KILLCAM: killed by {enemy.name} ({(gunOf != null ? gunOf.DisplayName : "no gun")}), dead {_player.IsDead}");
                    float wait = Time.time + 6f;
                    while (!KillcamDirector.IsPlaying && Time.time < wait) yield return null;
                    if (!KillcamDirector.IsPlaying) Debug.Log("[LR2] PAIR KILLCAM: the replay did not start");
                    else
                    {
                        var kd = KillcamDirector.Instance;
                        for (int k = 0; k < 6 && KillcamDirector.IsPlaying; k++)
                        {
                            yield return Shot($"killcam_{k}", k == 0 ? 0.1f : 0.45f);
                            Debug.Log(FormattableString.Invariant($"[LR2] PAIR KILLCAM killcam_{k}: replay at {kd.DebugSampleTime - kd.DebugKillTime:+0.00;-0.00} s from the kill, fast track {(kd.DebugTrackUsed ? "used" : "not used")}; {LR2SoldierRim.Describe()}"));
                            if (k == 0)   // B274: every line drawn in the replay, to find a stray laser
                                foreach (var lr in UnityEngine.Object.FindObjectsByType<LineRenderer>())
                                    if (lr != null && lr.enabled && lr.gameObject.activeInHierarchy && lr.positionCount >= 2)
                                    {
                                        string path = lr.name;
                                        for (var t = lr.transform.parent; t != null; t = t.parent) path = t.name + "/" + path;
                                        Vector3 a0 = lr.GetPosition(0), a1 = lr.GetPosition(lr.positionCount - 1);
                                        var wl = lr.GetComponentInParent<WeaponLaser>(true);
                                        Debug.Log(FormattableString.Invariant($"[LR2] PAIR KILLCAM line {path}: {a0} -> {a1}, world {lr.useWorldSpace}, laser {(wl != null ? (wl.enabled ? "on" : "paused") : "none")}"));
                                    }
                        }
                    }
                }
            }

            Close();
        }

        /// <summary>The best open place of the map: no roof, something standing on every side (the land behind the last wall has nothing), and the longest view.</summary>
        private static void Yard(ref Vector3 place, ref float yaw)
        {
            var floor = NavMesh.CalculateTriangulation();
            int solid = LR2Layers.EnvironmentMask, tried = 0;
            Vector3 mid = Vector3.zero;
            var spawns = UnityEngine.Object.FindObjectsByType<SpawnPoint>();
            foreach (var s in spawns) mid += s.transform.position / spawns.Length;
            float best = float.MinValue;
            for (int t = 0; t + 2 < floor.indices.Length; t += 3)
            {
                Vector3 a = floor.vertices[floor.indices[t]], b = floor.vertices[floor.indices[t + 1]], c = floor.vertices[floor.indices[t + 2]], p = (a + b + c) / 3f;
                if (Physics.Raycast(p + Vector3.up * 1.2f, Vector3.up, 60f, solid, QueryTriggerInteraction.Ignore)) continue;
                if (Physics.CheckSphere(p + Vector3.up * 1.4f, 0.9f, solid, QueryTriggerInteraction.Ignore)) continue;
                tried++;
                float far = 0f, way = 0f, room = 0f;
                int empty = 0;
                for (int d = 0; d < 24; d++)
                {
                    bool ends = Physics.Raycast(p + Vector3.up * 1.6f, Quaternion.Euler(0f, d * 15f, 0f) * Vector3.forward, out var hit, 150f, solid, QueryTriggerInteraction.Ignore);
                    if (!ends) { empty++; continue; }
                    room += Mathf.Min(hit.distance, 15f) / 24f;
                    if (hit.distance > far) { far = hit.distance; way = d * 15f; }
                }
                Vector2 off = new Vector2(p.x - mid.x, p.z - mid.z);
                float score = Mathf.Min(far, 60f) + room * 2f - empty * 8f - off.magnitude * 0.5f;
                if (score > best) { best = score; place = p + Vector3.up * 0.05f; yaw = way; }
            }
            Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS open place {place}, yaw {yaw:0}, score {best:0.0}, {tried} places under the open sky of {floor.indices.Length / 3}"));
        }

        private void At(Vector3 place, float yaw, float pitch = 0f)
        {
            _player.Health.SetInvulnerable(60f);
            _player.Teleport(place, yaw);
            _player.SyncPositionImmediate(place, yaw, pitch);
            _drawer.keep = () => { _player.Health.SetInvulnerable(60f); };
        }

        /// <summary>Takes everybody but the player (and one more, standing still) out of the picture.</summary>
        private void Alone(Combatant but)
        {
            foreach (var c in Combatant.All)
                if (c != null && !c.IsLocalPlayer && !_others.Contains(c)) _others.Add(c);
            foreach (var c in _others)
            {
                if (c == null) continue;
                if (c == but)
                {
                    c.gameObject.SetActive(true);
                    if (c.TryGetComponent(out BotController brain)) brain.enabled = false;
                }
                else c.gameObject.SetActive(false);
            }
        }

        private sealed class Puppet : ISoldierInputSource
        {
            public SoldierInput now = SoldierInput.Empty;
            public void GetInput(SoldierController soldier, ref SoldierInput input)
            {
                input = now;
                now.jump = now.crouch = now.reload = now.slide = now.prone = now.melee = false;
                now.weaponSlot = -1;
            }
        }

        /// <summary>
        /// B354, <c>-lr2PairParts legs</c>: walks a soldier through starts, stops, side steps, turns and changes of direction. Every sixth
        /// frame is a picture (<c>-lr2LegsEvery n</c>); <c>legs.tsv</c> holds feet and joints of every frame. Run it with and without
        /// <c>-lr2NoLegs</c> and compare the tables with Tools/anim/legs_report.py.
        /// </summary>
        private IEnumerator LegsFilm(Vector3 outside, float outsideYaw)
        {
            var other = _others.Concat(Combatant.All).FirstOrDefault(c => c != null && c.IsAlive && !c.IsLocalPlayer && c.GetComponent<SoldierController>() != null);
            if (other == null) { Debug.Log("[LR2] PAIR SHOTS legs: no live soldier"); yield break; }
            var sc = other.GetComponent<SoldierController>();
            Alone(other);
            var bot = other.GetComponent<BotController>();
            if (bot != null) bot.enabled = false;
            var puppet = new Puppet();
            sc.InputSource = puppet;
            At(outside - Quaternion.Euler(0f, outsideYaw, 0f) * Vector3.forward * 6f, outsideYaw);
            int every = Mathf.Max(1, (int)LR2RunFlags.Number("-lr2LegsEvery", 6f));
            var animator = sc.Animator;
            Transform B(HumanBodyBones b) => LR2Bones.Get(animator, b);
            var toes = new[] { B(HumanBodyBones.LeftToes), B(HumanBodyBones.RightToes) };
            var joints = new[] { B(HumanBodyBones.LeftUpperLeg), B(HumanBodyBones.RightUpperLeg), B(HumanBodyBones.LeftLowerLeg), B(HumanBodyBones.RightLowerLeg), B(HumanBodyBones.LeftFoot), B(HumanBodyBones.RightFoot), B(HumanBodyBones.Hips) };
            var chest = B(HumanBodyBones.UpperChest) ?? B(HumanBodyBones.Chest);
            var table = new StringBuilder("move\tframe\tx\ty\tz\tyaw\tspeed\tlx\tly\tlz\trx\try\trz\tweight\tnailedL\tnailedR\tjumps\tplaying\tcx\tcy\tcz\tqx\tqy\tqz\tqw");
            for (int j = 0; j < joints.Length; j++) table.Append($"\tj{j}x\tj{j}y\tj{j}z\tj{j}w");
            table.Append('\n');

            // name, move, sprint, aim, crouched, seconds, camera (degrees round the soldier, seen from his look), turn (degrees a second)
            var moves = new (string name, Vector2 move, bool sprint, bool aim, bool low, float seconds, float from, float turn)[]
            {
                ("start_ahead", new Vector2(0, 1), false, false, false, 1.6f, 90f, 0f), ("stop_ahead", default, false, false, false, 1.4f, 90f, 0f),
                ("left", new Vector2(-1, 0), false, false, false, 1.6f, 20f, 0f), ("right_after_left", new Vector2(1, 0), false, false, false, 1.6f, 20f, 0f),
                ("stop_right", default, false, false, false, 1.2f, 20f, 0f), ("back", new Vector2(0, -1), false, false, false, 1.6f, 90f, 0f),
                ("ahead_left", new Vector2(-0.707f, 0.707f), false, false, false, 1.6f, 40f, 0f), ("ahead_right", new Vector2(0.707f, 0.707f), false, false, false, 1.6f, 40f, 0f),
                ("back_left", new Vector2(-0.707f, -0.707f), false, false, false, 1.4f, 40f, 0f), ("sprint", new Vector2(0, 1), true, false, false, 1.8f, 90f, 0f),
                ("stop_sprint", default, false, false, false, 1.4f, 90f, 0f), ("turn_180", default, false, false, false, 1.6f, 90f, 360f),
                ("turn_slow", default, false, false, false, 2.4f, 90f, -45f), ("walk_and_turn", new Vector2(0, 1), false, false, false, 2.4f, 90f, 75f),
                ("aim_ahead", new Vector2(0, 1), false, true, false, 1.6f, 90f, 0f), ("aim_left", new Vector2(-1, 0), false, true, false, 1.6f, 20f, 0f),
                ("low_stand", default, false, false, true, 1.2f, 60f, 0f), ("low_ahead", new Vector2(0, 1), false, false, true, 1.6f, 90f, 0f),
                ("low_left", new Vector2(-1, 0), false, false, true, 1.6f, 20f, 0f), ("stand_up", default, false, false, false, 1.2f, 60f, 0f),
                // the name says which key is pressed in the first frame
                ("jump_still", default, false, false, false, 1.4f, 90f, 0f), ("run_up", new Vector2(0, 1), false, false, false, 0.8f, 90f, 0f),
                ("jump_run", new Vector2(0, 1), false, false, false, 1.4f, 90f, 0f), ("run_up2", new Vector2(0, 1), true, false, false, 1.2f, 90f, 0f),
                ("slide_sprint", new Vector2(0, 1), true, false, false, 1.6f, 90f, 0f), ("after_slide", new Vector2(0, 1), false, false, false, 1.0f, 90f, 0f),
                ("prone_down", default, false, false, false, 1.6f, 90f, 0f), ("prone_crawl", new Vector2(0, 1), false, false, false, 1.4f, 90f, 0f),
                ("prone_up", default, false, false, false, 1.6f, 90f, 0f),
            };
            // an empty stage above the map: nothing to run into and nothing in front of the lens
            var stage = GameObject.CreatePrimitive(PrimitiveType.Cube);
            stage.name = "[LR2 legs stage]";
            stage.layer = LayerMask.NameToLayer("Default");
            stage.transform.localScale = new Vector3(60f, 1f, 60f);
            outside += Vector3.up * 60f;
            stage.transform.position = outside - Vector3.up * 0.5f;
            var ground = UnityEngine.Object.FindObjectsByType<MeshRenderer>().Where(r => r.sharedMaterial != null && r.sharedMaterial.name.IndexOf("Concrete", StringComparison.OrdinalIgnoreCase) >= 0).FirstOrDefault();
            if (ground != null) stage.GetComponent<MeshRenderer>().sharedMaterial = ground.sharedMaterial;
            Physics.SyncTransforms();
            outside += Vector3.up * 0.05f;
            sc.Teleport(outside, outsideYaw);
            float yaw = outsideYaw;
            bool low = false;
            int frame = 0, shot = 0;
            puppet.now.absoluteLook = true;
            puppet.now.aimYaw = yaw;
            yield return Frames(90);
            string doing = "";
            _drawer.each = () =>
            {
                if (doing.Length == 0) return;
                var legs = sc.Legs;
                Vector3 at = sc.transform.position, l = toes[0].position, r = toes[1].position, c = chest != null ? chest.position : at;
                Quaternion q = chest != null ? chest.rotation : Quaternion.identity;
                table.Append(FormattableString.Invariant($"{doing}\t{Time.frameCount}\t{at.x:0.0000}\t{at.y:0.0000}\t{at.z:0.0000}\t{sc.Yaw:0.00}\t{sc.Movement.Speed:0.000}\t{l.x:0.0000}\t{l.y:0.0000}\t{l.z:0.0000}\t{r.x:0.0000}\t{r.y:0.0000}\t{r.z:0.0000}\t{(legs != null ? legs.Weight : 0f):0.00}\t{(legs != null && legs.Nailed(0) ? 1 : 0)}\t{(legs != null && legs.Nailed(1) ? 1 : 0)}\t{(legs != null ? legs.Jumps : 0)}\t{(legs != null ? legs.PlayingFrame : 0f):0.0}\t{c.x:0.0000}\t{c.y:0.0000}\t{c.z:0.0000}\t{q.x:0.00000}\t{q.y:0.00000}\t{q.z:0.00000}\t{q.w:0.00000}"));
                foreach (var j in joints) { Quaternion t = j.localRotation; table.Append(FormattableString.Invariant($"\t{t.x:0.00000}\t{t.y:0.00000}\t{t.z:0.00000}\t{t.w:0.00000}")); }
                table.Append('\n');
            };
            foreach (var m in moves)
            {
                doing = "";
                // room for the next one: back to the middle when he is far off, in the same pose
                if ((sc.transform.position - outside).magnitude > 20f)
                {
                    sc.Teleport(outside, yaw);
                    puppet.now.move = default; puppet.now.sprint = false;
                    yield return Frames(60);
                }
                int n = Mathf.RoundToInt(m.seconds / Step);
                float turned = 0f;
                doing = m.name;
                for (int f = 0; f < n; f++, frame++)
                {
                    float by = m.turn * Step;
                    if (m.name == "turn_180" && Mathf.Abs(turned + by) > 180f) by = 0f;
                    turned += by;
                    yaw += by;
                    puppet.now.absoluteLook = true;
                    puppet.now.aimYaw = yaw;
                    puppet.now.aimPitch = 0f;
                    puppet.now.move = m.move;
                    puppet.now.sprint = m.sprint;
                    puppet.now.aim = m.aim;
                    if (f == 0)
                    {
                        puppet.now.jump = m.name.StartsWith("jump", StringComparison.Ordinal);
                        puppet.now.slide = m.name.StartsWith("slide", StringComparison.Ordinal);
                        puppet.now.prone = m.name == "prone_down" || m.name == "prone_up";
                    }
                    if (f == 0 && low != m.low) { puppet.now.crouch = true; low = m.low; }
                    Quaternion side = Quaternion.Euler(0f, yaw + m.from, 0f);
                    Vector3 middle = sc.transform.position + Vector3.up * 0.8f, eye = middle + side * Vector3.forward * 3.1f + Vector3.up * 0.35f;
                    _drawer.pose = new Pose(eye, Quaternion.LookRotation(middle - eye));
                    if (f % every == 0) _drawer.path = Path.Combine(_folder, $"legs_{shot++:000}_{m.name}_{f:000}.png");
                    yield return null;
                }
            }
            _drawer.each = null;
            File.WriteAllText(Path.Combine(_folder, "legs.tsv"), table.ToString());
            Debug.Log($"[LR2] PAIR SHOTS legs: {frame} frames, {shot} pictures, legs {(sc.Legs != null ? $"on, {sc.Legs.Jumps} changes of motion, {LR2Legs.MeanMicroseconds:0} us a frame" : "off")}");
            _drawer.pose = null;
            UnityEngine.Object.Destroy(stage);
            Alone(null);
            At(outside - Vector3.up * 60f, outsideYaw);
        }

        /// <summary>
        /// B290, <c>-lr2PairParts fall</c>: one soldier dies in five ways, each time without and with the living fall, on an empty stage.
        /// Pictures from the side at fixed frames after the shot; the log has the height of his hips and the fastest part, so a body
        /// that is torn about by its joints shows as a number.
        /// </summary>
        /// <summary>B290: the three fullest heaps of paper and leaves of the map: close, from the eye of somebody who stands, and a blast in the middle.</summary>
        private IEnumerator LitterFilm()
        {
            var places = LR2Litter.Places().ToList();
            Debug.Log("[LR2] PAIR SHOTS " + LR2Litter.Describe());
            for (int n = 0; n < 3 && places.Count > 0; n++)
            {
                Vector3 heap = places.OrderByDescending(p => places.Count(q => (q - p).sqrMagnitude < 1.5f * 1.5f)).First();
                places.RemoveAll(q => (q - heap).sqrMagnitude < 12f * 12f);
                // the side with the most room to look from
                Vector3 back = Vector3.back;
                float room = 0f;
                for (int k = 0; k < 12; k++)
                {
                    Vector3 way = Quaternion.Euler(0f, k * 30f, 0f) * Vector3.forward;
                    float free = Physics.SphereCast(heap + Vector3.up * 0.8f, 0.25f, way, out var hit, 5f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) ? hit.distance : 5f;
                    if (free > room) { room = free; back = way; }
                }
                Vector3 close = heap + back * Mathf.Min(1.1f, room * 0.8f) + Vector3.up * 0.7f, eye = heap + back * Mathf.Min(4f, room * 0.85f) + Vector3.up * 1.65f;
                _drawer.pose = new Pose(close, Quaternion.LookRotation(heap - close));
                yield return Shot($"litter_{n}_close", 2f);
                _drawer.pose = new Pose(eye, Quaternion.LookRotation(heap + Vector3.up * 0.4f - eye));
                yield return Shot($"litter_{n}_eye", 1f);
                LR2Litter.TestBlast(heap + back * 0.5f + Vector3.up * 0.1f);
                int[] at = { 4, 12, 30, 70, 160 };
                for (int i = 0, was = 0; i < at.Length; was = at[i++])
                {
                    yield return Frames(at[i] - was);
                    yield return Shot($"litter_{n}_blast_{at[i]:000}", 0f);
                }
                Debug.Log("[LR2] PAIR SHOTS " + LR2Litter.Describe());
            }
            _drawer.pose = null;
            yield return Frames(4);
        }

        /// <summary>
        /// User 12-22 ("during dark times, the players are hard to see"), <c>-lr2PairParts dark -lr2Look -lr2SoldierRim</c>: a soldier in the
        /// shade in the darkest weather of the map, two places each at 10, 20, 40 and about 70 m, then one before a wall in the light, where he
        /// should stay a dark shape. Both uniforms, every picture with and without the light of <see cref="LR2SoldierRim"/> in the same frozen
        /// moment. The log has a line for each pair with his contrast against what is round him (<see cref="LR2ContrastProbe"/>) and
        /// <c>dark.tsv</c> all numbers. The weather stays dark for what comes after it (<c>dark,killcam</c>).
        /// </summary>
        private IEnumerator DarkFilm(Vector3 outside, float yaw)
        {
            var weather = WeatherSystem.Instance;
            var other = _others.Concat(Combatant.All).FirstOrDefault(c => c != null && c.IsAlive && !c.IsLocalPlayer && c.GetComponent<SoldierController>() != null && c.GetComponent<SoldierVisuals>() != null);
            if (weather == null || weather.SunLight == null || other == null || !LR2SoldierRim.Enabled || !LR2RunFlags.HasFlag("-lr2Look"))
            {
                Debug.Log($"[LR2] PAIR SHOTS dark: nothing done, it needs a map with weather, a live soldier, -lr2Look and -lr2SoldierRim ({LR2SoldierRim.Describe()})");
                yield break;
            }
            Debug.Log("[LR2] PAIR SHOTS dark, by day: " + LR2SoldierRim.Describe());
            if (LR2SightMirror.Count > 0 || LR2RunFlags.HasFlag("-lr2ScopeView"))
            {
                At(outside, yaw);
                yield return ThroughSight("day_sight");
            }
            if (!LR2RunFlags.HasFlag("-lr2DarkAt")) WeatherSystem.s_darkAt = 0.5f;
            weather.ForceWeatherNow(_scene == "LR2_Saltworks" ? WeatherKind.Drizzle : WeatherKind.Thunderstorm);
            yield return Frames(540);
            weather.StormFx?.Quiet(900f);

            // where he can stand and who sees him there: random places of the floor, 16 directions, the walls and the lamps
            Vector3 toSun = -weather.SunLight.transform.forward;
            var lamps = LR2Lamp.Lamps.Where(l => l != null && l.Burning > 0.05f).Select(l => l.Place).ToList();
            lamps.AddRange(UnityEngine.Object.FindObjectsByType<FireHazard>().Select(f => f.transform.position + Vector3.up));
            const QueryTriggerInteraction Solid = QueryTriggerInteraction.Ignore;
            int mask = LR2Layers.EnvironmentMask;
            bool Shade(Vector3 p) => Physics.Raycast(p, toSun, 250f, mask, Solid);
            float Lamp(Vector3 p)           // metres to the nearest lamp or fire that reaches the place, 25 for none
            {
                float near = 25f;
                foreach (var l in lamps)
                {
                    Vector3 to = p - l;
                    if (to.magnitude < near && !Physics.Raycast(l, to.normalized, Mathf.Max(0f, to.magnitude - 0.35f), mask, Solid)) near = to.magnitude;
                }
                return near;
            }
            var floor = NavMesh.CalculateTriangulation();
            var area = new float[floor.indices.Length / 3];
            float whole = 0f;
            Vector3 mid = Vector3.zero;
            var spawns = UnityEngine.Object.FindObjectsByType<SpawnPoint>();
            foreach (var s in spawns) mid += s.transform.position / spawns.Length;
            float edge = spawns.Length > 0 ? spawns.Max(s => (s.transform.position - mid).magnitude) + 5f : 60f;
            for (int i = 0; i < area.Length; i++)
            {
                Vector3 a = floor.vertices[floor.indices[i * 3]], b = floor.vertices[floor.indices[i * 3 + 1]], c = floor.vertices[floor.indices[i * 3 + 2]];
                whole += ((a + b + c) / 3f - mid).magnitude < edge ? Vector3.Cross(b - a, c - a).magnitude * 0.5f : 0f;
                area[i] = whole;
            }
            var random = new System.Random(5);
            float[] far = { 10f, 20f, 40f, 70f };
            var found = new List<(int kind, float score, Vector3 feet, Vector3 eye, float behind, float lampBehind, bool sunBehind)>();
            for (int n = 0; n < 700 && whole > 0f; n++)
            {
                float pick = (float)random.NextDouble() * whole;
                int t = Array.FindIndex(area, x => x >= pick);
                if (t < 0) continue;
                float u = (float)random.NextDouble(), v = (float)random.NextDouble();
                if (u + v > 1f) { u = 1f - u; v = 1f - v; }
                Vector3 o = floor.vertices[floor.indices[t * 3]], feet = o + (floor.vertices[floor.indices[t * 3 + 1]] - o) * u + (floor.vertices[floor.indices[t * 3 + 2]] - o) * v;
                Vector3 chest = feet + Vector3.up * 1.2f;
                if (Physics.CheckCapsule(feet + Vector3.up * 0.55f, feet + Vector3.up * 1.6f, 0.4f, mask, Solid) || !Shade(chest)) continue;
                float lamp = Lamp(chest);
                if (lamp < 7f) continue;
                for (int d = 0; d < 16; d++)
                {
                    Vector3 way = Quaternion.Euler(0f, d * 22.5f, 0f) * Vector3.forward;
                    float free = Physics.Raycast(chest, way, out var stop, 80f, mask, Solid) ? stop.distance : 80f;
                    if (free < 9f || !Physics.Raycast(chest, -way, out var wall, 40f, mask, Solid) || wall.distance < 1.2f) continue;
                    Vector3 beside = wall.point + wall.normal * 0.06f;
                    bool sun = !Shade(beside);
                    float glow = Lamp(beside);
                    for (int k = 0; k < 5; k++)     // the fourth takes what there is from 50 to 72 m; the fifth is the lit wall, from 14 to 24 m
                    {
                        float want = k == 3 ? Mathf.Min(72f, free - 1f) : k == 4 ? Mathf.Min(22f, free - 1f) : far[k];
                        if (want > free - 0.8f || want < (k == 3 ? 50f : k == 4 ? 14f : 0f)) continue;
                        bool lit = sun || glow < 4f;
                        if (k == 4 ? !lit || wall.distance > 14f : sun || glow < 9f) continue;
                        if (!NavMesh.SamplePosition(feet + way * want, out var place, 1.5f, NavMesh.AllAreas)) continue;
                        Vector3 eye = place.position + Vector3.up * 1.6f, side = Vector3.Cross(Vector3.up, way) * 0.4f;
                        if (Physics.CheckCapsule(place.position + Vector3.up * 0.55f, eye, 0.35f, mask, Solid)) continue;
                        if (Physics.Linecast(eye, feet + Vector3.up * 0.25f, mask, Solid) || Physics.Linecast(eye, feet + Vector3.up * 1.75f, mask, Solid)
                            || Physics.Linecast(eye, chest + side, mask, Solid) || Physics.Linecast(eye, chest - side, mask, Solid)) continue;
                        float score = (wall.distance < 12f ? 3f : 0f) + Mathf.Min(lamp, 20f) * 0.1f + (k == 4 ? (sun ? 3f : 4f - glow) : Mathf.Min(glow, 20f) * 0.1f) + (float)random.NextDouble() * 2f;
                        found.Add((k, score, feet, place.position, wall.distance, glow, sun));
                    }
                }
                if (n % 50 == 49) yield return null;
            }

            var sc = other.GetComponent<SoldierController>();
            var looks = other.GetComponent<SoldierVisuals>();
            Alone(other);
            var body = other.GetComponentsInChildren<SkinnedMeshRenderer>().Where(r => r.enabled && r.sharedMesh != null && r.GetComponentInParent<LR2Item>() == null).OrderByDescending(r => r.sharedMesh.vertexCount).FirstOrDefault();
            var probe = new GameObject("[LR2 contrast]").AddComponent<LR2ContrastProbe>();
            probe.view = _drawer.view;
            probe.on = true;
            bool[] him = null;
            string check = "", state = "";
            _drawer.each = () =>
            {
                if (_drawer.path == null || !_drawer.path.EndsWith("_with.png", StringComparison.Ordinal) || body == null) return;
                him = probe.Read(_rt.width, _rt.height, body.bones, out check);
                state = LR2SoldierRim.Describe();
            };
            Color32[] Picture(string name)
            {
                var t = new Texture2D(2, 2, TextureFormat.RGB24, false);
                t.LoadImage(File.ReadAllBytes(Path.Combine(_folder, name + ".png")));
                var px = t.GetPixels32();
                UnityEngine.Object.Destroy(t);
                return px;
            }
            var table = new StringBuilder("picture\tdistance\tbehind\tlit_wall\ttall\tpixels\tedge_without\tedge_with\trms_without\trms_with\tweber_without\tweber_with\tclutter\tsoldier_without\tsoldier_with\tbrightest_without\tbrightest_with\tring\tring_light\tpicture_95\telsewhere\n");
            var sums = new float[2, 5];     // in the shade, before the lit wall: pairs, edge without, with, RMS without, with
            for (int k = 0; k < 5; k++)
            {
                Vector3 last = default;
                for (int turn = 0; turn < (k == 4 ? 1 : 2); turn++)
                {
                    var rest = found.Where(f => f.kind == k && (turn == 0 || (f.feet - last).magnitude > 15f)).ToList();
                    if (rest.Count == 0) { Debug.Log($"[LR2] PAIR SHOTS dark: no {(turn == 0 ? "" : "second ")}place {(k == 4 ? "before a wall in the light" : $"at {far[k]:0} m")}"); continue; }
                    var at = rest.OrderByDescending(f => f.score).First();
                    last = at.feet;
                    Vector3 to = at.feet + Vector3.up * 1.1f - (at.eye + Vector3.up * 1.62f);
                    float toYaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, down = -Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg;
                    // three quarters to the camera; the camera looks a little past him, so that he is clear of the own gun
                    sc.Teleport(at.feet + Vector3.up * 0.05f, toYaw + 215f);
                    At(at.eye + Vector3.up * 0.03f, toYaw + 6.5f, down + 4.5f);
                    for (int uniform = 0; uniform < 2; uniform++)
                    {
                        looks.ApplyMaterialsNow(uniform == 0);
                        yield return Frames(uniform == 0 ? 200 : 100);
                        yield return new WaitForSecondsRealtime(2.6f);      // the light looks at the uniform every two seconds
                        float scale = Time.timeScale;
                        Time.timeScale = 0f;
                        yield return Frames(40);        // the smoothing over the pictures before settles
                        string name = $"dark_{(k == 4 ? "litwall" : $"{to.magnitude:00}m_{turn + 1}")}_{(uniform == 0 ? "allied" : "enemy")}";
                        him = null;
                        yield return Shot(name + "_with", 0f);
                        LR2SoldierRim.Hidden = true;
                        yield return Frames(40);
                        yield return Shot(name + "_without", 0f);
                        LR2SoldierRim.Hidden = false;
                        Time.timeScale = scale;
                        if (k == 1 && LR2RunFlags.HasFlag("-lr2ScopeView"))
                        {
                            At(at.eye + Vector3.up * 0.03f, toYaw, down);
                            var keep = him;
                            yield return ThroughSight($"dark_sight_{turn + 1}_{(uniform == 0 ? "allied" : "enemy")}");
                            him = keep;
                            At(at.eye + Vector3.up * 0.03f, toYaw + 6.5f, down + 4.5f);
                        }
                        if (him == null) { Debug.Log($"[LR2] PAIR SHOTS {name}: not measured, {check}"); continue; }
                        Color32[] lit = Picture(name + "_with"), plain = Picture(name + "_without");
                        var b = LR2ContrastProbe.Measure(lit, him, _rt.width, _rt.height);
                        var a = LR2ContrastProbe.Measure(plain, him, _rt.width, _rt.height);
                        float off = LR2ContrastProbe.Elsewhere(lit, plain, him, _rt.width, _rt.height, out float top);
                        int row = k == 4 ? 1 : 0;
                        sums[row, 0]++; sums[row, 1] += a.edge; sums[row, 2] += b.edge; sums[row, 3] += a.rms; sums[row, 4] += b.rms;
                        Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS {name}: {to.magnitude:0.0} m, a wall {at.behind:0.0} m behind him {(k == 4 ? (at.sunBehind ? "in the sun" : "by a lamp") : "in the shade")}, {b.tall} pixels tall; without > with the light: edge {a.edge:0.00} > {b.edge:0.00}, RMS {a.rms:0.00} > {b.rms:0.00}, Weber {a.weber:+0.00;-0.00} > {b.weber:+0.00;-0.00}, pattern round him {b.clutter:0.00}; on the screen he {a.soldier:0.000} > {b.soldier:0.000}, his brightest tenth {a.brightest:0.000} > {b.brightest:0.000}, round him {b.ring:0.000} ({b.light:0.00} of it light), 95 percent of the picture under {top:0.000}; the rest of the picture differs by {off:0.000} of 255; {check}; {state}"));
                        table.Append(FormattableString.Invariant($"{name}\t{to.magnitude:0.0}\t{at.behind:0.0}\t{row}\t{b.tall}\t{b.pixels}\t{a.edge:0.000}\t{b.edge:0.000}\t{a.rms:0.000}\t{b.rms:0.000}\t{a.weber:0.000}\t{b.weber:0.000}\t{b.clutter:0.000}\t{a.soldier:0.000}\t{b.soldier:0.000}\t{a.brightest:0.000}\t{b.brightest:0.000}\t{b.ring:0.000}\t{b.light:0.000}\t{top:0.000}\t{off:0.000}\n"));
                    }
                }
            }
            File.WriteAllText(Path.Combine(_folder, "dark.tsv"), table.ToString());
            for (int i = 0; i < 2; i++)
                if (sums[i, 0] > 0f) Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS dark {_scene}, {(i == 0 ? "in the shade" : "before a wall in the light")}: mean of {sums[i, 0]:0} pairs, without > with: edge {sums[i, 1] / sums[i, 0]:0.00} > {sums[i, 2] / sums[i, 0]:0.00}, RMS {sums[i, 3] / sums[i, 0]:0.00} > {sums[i, 4] / sums[i, 0]:0.00}"));
            _drawer.each = null;
            UnityEngine.Object.Destroy(probe.gameObject);
            looks.RefreshUniform();
            Alone(null);
            At(outside, yaw);
            yield return Frames(4);
        }

        /// <summary>
        /// The view through the raised see-through sight, without and with what the glass does in the dark (user 12-22 19:22: "just make the
        /// scene a bit brighter through the lens", "Or maybe soldiers more env less"). By day both pictures must be the same.
        /// </summary>
        private IEnumerator ThroughSight(string name)
        {
            yield return Shot(name + "_hip", 1.5f);
            float hip = LR2AimExposure.Read;
            _steer(default, false, true, false);
            yield return Frames(150);
            float scale = Time.timeScale;
            Time.timeScale = 0f;
            yield return Frames(40);
            yield return Shot(name + "_with", 0f);
            float raised = LR2SightMirror.Raised;
            LR2SightMirror.Plain = true;
            yield return Frames(40);
            yield return Shot(name + "_without", 0f);
            LR2SightMirror.Plain = false;
            Time.timeScale = scale;
            _steer(default, false, false, false);
            yield return Frames(60);
            Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS {name}: sight raised {raised:0.00}, night {WeatherSystem.Night:0.00}, eye to glass {LR2SightMirror.Nearest:0.00} m, exposure hip {hip:0.00} EV, aiming {LR2AimExposure.Read:0.00} EV"));
        }

        private IEnumerator FallFilm(Vector3 outside, float yaw)
        {
            var other = _others.Concat(Combatant.All).FirstOrDefault(c => c != null && c.IsAlive && !c.IsLocalPlayer && c.GetComponent<SoldierController>() != null);
            if (other == null) { Debug.Log("[LR2] PAIR SHOTS fall: no live soldier"); yield break; }
            var sc = other.GetComponent<SoldierController>();
            Alone(other);
            var bot = other.GetComponent<BotController>();
            if (bot != null) bot.enabled = false;
            var puppet = new Puppet();
            sc.InputSource = puppet;
            At(outside - Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * 6f, yaw);
            var stage = GameObject.CreatePrimitive(PrimitiveType.Cube);
            stage.name = "[LR2 fall stage]";
            stage.layer = LayerMask.NameToLayer("Default");
            stage.transform.localScale = new Vector3(60f, 1f, 60f);
            Vector3 ground = outside + Vector3.up * 60f;
            stage.transform.position = ground - Vector3.up * 0.5f;
            Physics.SyncTransforms();
            ground += Vector3.up * 0.05f;
            var hips = LR2Bones.Get(sc.Animator, HumanBodyBones.Hips);
            var ragdoll = sc.GetComponent<SoldierRagdoll>();
            int[] at = { 1, 4, 8, 13, 20, 30, 45, 70 };
            // name, how he moves, sprint, aim, where he is hit, from which side the round comes (degrees round his look)
            var ways = new (string name, Vector2 move, bool sprint, bool aim, HumanBodyBones bone, HitZone zone, float from)[]
            {
                ("stand_chest", default, false, true, HumanBodyBones.Chest, HitZone.UpperTorso, 0f),
                ("run_chest", new Vector2(0f, 1f), false, false, HumanBodyBones.Chest, HitZone.UpperTorso, 0f),
                ("sprint_leg", new Vector2(0f, 1f), true, false, HumanBodyBones.LeftUpperLeg, HitZone.Leg, 30f),
                ("walk_head", new Vector2(0f, 1f), false, true, HumanBodyBones.Head, HitZone.Head, 0f),
                ("left_side", new Vector2(-1f, 0f), false, false, HumanBodyBones.RightUpperArm, HitZone.Arm, 90f),
            };
            foreach (var w in ways)
                foreach (bool living in new[] { false, true })
                {
                    SoldierRagdoll.Test(living);
                    puppet.now = SoldierInput.Empty;
                    puppet.now.absoluteLook = true;
                    puppet.now.aimYaw = yaw;
                    if (sc.IsDead) sc.Respawn(ground, yaw); else sc.Teleport(ground, yaw);     // not Revive first: Respawn would take him for living
                    sc.ControlsEnabled = true;
                    other.Health.CancelSpawnProtection();
                    yield return Frames(45);
                    puppet.now.move = w.move;
                    puppet.now.sprint = w.sprint;
                    puppet.now.aim = w.aim;
                    yield return Frames(Mathf.RoundToInt(0.9f / Step));
                    var struck = LR2Bones.Get(sc.Animator, w.bone);
                    Vector3 from = Quaternion.Euler(0f, yaw + w.from, 0f) * Vector3.forward, middle = sc.transform.position + Vector3.up * 0.7f;
                    // he goes on a little: the camera looks where he comes down
                    Vector3 ahead = Quaternion.Euler(0f, yaw, 0f) * new Vector3(w.move.x, 0f, w.move.y) * 0.8f;
                    Vector3 eye = middle + ahead + Quaternion.Euler(0f, yaw + (w.move.x != 0f ? 10f : 75f), 0f) * Vector3.forward * 4.2f + Vector3.up * 0.5f;
                    _drawer.pose = new Pose(eye, Quaternion.LookRotation(middle + ahead - Vector3.up * 0.25f - eye));
                    Physics.SyncTransforms();
                    var part = struck != null ? ragdoll.Bones.FirstOrDefault(b => b != null && b.collider != null && b.collider.transform == struck) : null;
                    Vector3 point = part != null ? part.collider.ClosestPoint(part.collider.bounds.center + from * 2f) : middle;
                    var info = new DamageInfo { amount = 9999f, type = DamageType.Bullet, zone = w.zone, point = point, normal = from, direction = -from, force = 85f };
                    other.Health.ApplyDamage(ref info);
                    string tag = $"fall_{w.name}_{(living ? "new" : "old")}";
                    var heights = new StringBuilder();
                    float fastest = 0f;
                    for (int f = 1, k = 0; f <= at[at.Length - 1]; f++)
                    {
                        if (f == at[k]) { _drawer.path = Path.Combine(_folder, $"{tag}_{f:00}.png"); k++; heights.Append(FormattableString.Invariant($" {hips.position.y - ground.y:0.00}")); }
                        yield return null;
                        foreach (var b in ragdoll.Bones) if (b != null && b.body != null) fastest = Mathf.Max(fastest, b.body.linearVelocity.magnitude);
                    }
                    Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS {tag}: dead {sc.IsDead}, height of the hips{heights} m, fastest part {fastest:0.0} m/s"));
                }
            SoldierRagdoll.Test(null);
            _drawer.pose = null;
            UnityEngine.Object.Destroy(stage);
            Alone(null);
            At(outside, yaw);
        }

        /// <summary>
        /// B354, <c>-lr2PairParts gun</c>: the player's own gun through starts, stops, sprints, jumps, reloads and rounds, with the same
        /// inputs every time. <c>gun.tsv</c> has one row a frame, <c>rounds.tsv</c> one a round. Run it with <c>-lr2BodyAnim -lr2BodyMotion</c>
        /// and again with <c>-lr2BodyMotion</c> alone and compare with Tools/anim/gun_report.py: rounds, aim times and sprint to fire must be the same.
        /// <c>-lr2WeightInShot</c> leaves the weight in the line of the round: then the comparison must fail, or it sees nothing.
        /// </summary>
        private IEnumerator GunFilm(Vector3 outside, float yaw)
        {
            var sc = _player;
            var before = sc.InputSource;
            var puppet = new Puppet();
            var stage = GameObject.CreatePrimitive(PrimitiveType.Cube);
            stage.name = "[LR2 gun stage]";
            stage.layer = LayerMask.NameToLayer("Default");
            stage.transform.localScale = new Vector3(80f, 1f, 80f);
            outside += Vector3.up * 60f;
            stage.transform.position = outside - Vector3.up * 0.5f;
            Physics.SyncTransforms();
            outside += Vector3.up * 0.05f;
            int every = (int)LR2RunFlags.Number("-lr2GunEvery", 0f);
            var frames = new StringBuilder("move\tframe\tads\tblend\tammo\treloading\tsprinting\tspeed\tax\tay\taz\tgx\tgy\tgz\tqx\tqy\tqz\tqw\tcx\tcy\tcz\n");
            var rounds = new StringBuilder("move\tframe\tads\tox\toy\toz\tdx\tdy\tdz\n");
            // move, sprint, aim, fire, reload, jump at the first frame; seconds
            var steps = new (string name, Vector2 move, bool sprint, bool aim, bool fire, bool reload, bool jump, float seconds)[]
            {
                ("aim_still", default, false, true, false, false, false, 0.6f), ("fire_aimed", default, false, true, true, false, false, 0.5f), ("rest1", default, false, false, false, false, false, 0.7f),
                ("left", new Vector2(-1, 0), false, false, false, false, false, 0.7f), ("right_reversal", new Vector2(1, 0), false, false, false, false, false, 0.12f),
                ("reversal_aim_fire", new Vector2(1, 0), false, true, true, false, false, 0.5f), ("rest2", default, false, false, false, false, false, 0.5f),
                ("left_fire_hip", new Vector2(-1, 0), false, false, true, false, false, 0.4f), ("rest3", default, false, false, false, false, false, 0.5f),
                ("sprint1", new Vector2(0, 1), true, false, false, false, false, 1.2f), ("sprint_to_fire", new Vector2(0, 1), false, false, true, false, false, 0.5f),
                ("sprint2", new Vector2(0, 1), true, false, false, false, false, 1.2f), ("sprint_to_aim", new Vector2(0, 1), false, true, true, false, false, 0.7f),
                ("sprint3", new Vector2(0, 1), true, false, false, false, false, 1.0f), ("sprint_stop", default, false, false, false, false, false, 0.7f),
                ("back", new Vector2(0, -1), false, false, false, false, false, 0.6f), ("jump", new Vector2(0, 1), false, false, false, false, true, 0.45f),
                ("land_aim_fire", default, false, true, true, false, false, 0.8f), ("rest4", default, false, false, false, false, false, 0.5f),
                ("reload_full", default, false, false, false, true, false, 3.4f), ("after_reload_aim_fire", new Vector2(-1, 0), false, true, true, false, false, 0.5f),
                ("reload_cut", new Vector2(0, 1), false, false, false, true, false, 1.5f), ("reload_cut_sprint", new Vector2(0, 1), true, false, false, false, false, 0.6f),
                ("empty_it", default, false, false, true, false, false, 4.2f), ("reload_empty", default, false, false, false, true, false, 4.2f),
                ("after_empty_fire", default, false, true, true, false, false, 0.5f), ("end", default, false, false, false, false, false, 0.5f),
            };
            At(outside, yaw);
            sc.InputSource = puppet;
            puppet.now.absoluteLook = true;
            puppet.now.aimYaw = yaw;
            yield return Frames(60);
            int slot = (int)LR2RunFlags.Number("-lr2CheckSlot", -1f);
            if (slot >= 0) puppet.now.weaponSlot = slot;
            yield return Frames(90);
            var gun = sc.ActiveFirearm;
            if (gun == null) { Debug.Log("[LR2] PAIR SHOTS gun: no gun"); yield break; }
            string doing = "";
            int k = 0, shot = 0, fired = 0;
            Vector3 zero = outside;
            float worstLine = 0f, worstPlace = 0f, mostWeight = 0f, mostWeightInSight = 0f;
            Action onFired = () =>
            {
                Vector3 o = sc.AimOrigin - zero, d = sc.AimDirection;
                rounds.Append(FormattableString.Invariant($"{doing}\t{k}\t{gun.AdsEased:0.0000}\t{o.x:0.00000}\t{o.y:0.00000}\t{o.z:0.00000}\t{d.x:0.0000000}\t{d.y:0.0000000}\t{d.z:0.0000000}\n"));
                fired++;
            };
            gun.Fired += onFired;
            _drawer.each = () =>
            {
                if (doing.Length == 0) return;
                if (gun.CheckWeight(out float lineOff, out float placeOff, out float weighed))
                {
                    worstLine = Mathf.Max(worstLine, lineOff); worstPlace = Mathf.Max(worstPlace, placeOff); mostWeight = Mathf.Max(mostWeight, weighed);
                    if (sc.AimBlend > 0.12f) mostWeightInSight = Mathf.Max(mostWeightInSight, weighed);
                }
                var cam = _drawer.view.transform;
                Quaternion inv = Quaternion.Inverse(cam.rotation), q = inv * gun.transform.rotation;
                Vector3 g = inv * (gun.transform.position - cam.position), c = cam.position - zero, a = sc.AimDirection;
                frames.Append(FormattableString.Invariant($"{doing}\t{k}\t{gun.AdsEased:0.0000}\t{sc.AimBlend:0.0000}\t{gun.AmmoInMagazine}\t{(gun.IsReloading ? 1 : 0)}\t{(sc.IsSprinting ? 1 : 0)}\t{sc.Movement.Speed:0.000}\t{a.x:0.000000}\t{a.y:0.000000}\t{a.z:0.000000}\t{g.x:0.00000}\t{g.y:0.00000}\t{g.z:0.00000}\t{q.x:0.000000}\t{q.y:0.000000}\t{q.z:0.000000}\t{q.w:0.000000}\t{c.x:0.00000}\t{c.y:0.00000}\t{c.z:0.00000}\n"));
            };
            foreach (var m in steps)
            {
                int n = Mathf.RoundToInt(m.seconds / Step);
                for (int f = 0; f < n; f++, k++)
                {
                    doing = m.name;
                    UnityEngine.Random.InitState(1234 + k);
                    puppet.now.absoluteLook = true;
                    puppet.now.aimYaw = yaw; puppet.now.aimPitch = 0f;
                    puppet.now.move = m.move; puppet.now.sprint = m.sprint; puppet.now.aim = m.aim; puppet.now.fire = m.fire;
                    if (f == 0) { puppet.now.reload = m.reload; puppet.now.jump = m.jump; }
                    if (every > 0 && f % every == 0) _drawer.path = Path.Combine(_folder, $"gun_{shot++:000}_{m.name}_{f:000}.png");
                    yield return null;
                }
            }
            _drawer.each = null;
            gun.Fired -= onFired;
            sc.InputSource = before;
            File.WriteAllText(Path.Combine(_folder, "gun.tsv"), frames.ToString());
            File.WriteAllText(Path.Combine(_folder, "rounds.tsv"), rounds.ToString());
            Debug.Log($"[LR2] PAIR SHOTS gun: {gun.DisplayName}, {k} frames, {fired} rounds, weight {(LR2Anim.GunWeight ? "on" : "off")}");
            Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS gun check: the weight turned the gun by up to {mostWeight:0.00} deg ({mostWeightInSight:0.00} deg while rounds follow the sight); the line of the round is off by {worstLine:0.00000} deg and {worstPlace * 1000f:0.000} mm"));
            UnityEngine.Object.Destroy(stage);
            At(outside - Vector3.up * 60f, yaw);
        }

        /// <summary>
        /// User 12-22 ("while hitting walls ... it takes the weapon back way too much"), <c>-lr2PairParts wall</c>: a wall comes nearer to the
        /// player's gun and stands at an angle, he aims and fires at it, walks and sprints into it, slides along it and passes posts; then another
        /// soldier at the wall, seen from the side. Run it with <c>-lr2GunAtWall</c> and again with <c>-lr2OldWallTuck</c>. One line in the log for each step, <c>wall.tsv</c> has one
        /// row a frame. <c>-lr2CheckGun n</c> or <c>-lr2CheckSlot 1</c> choose the gun, <c>-lr2GunEvery n</c> takes pictures of the moving steps.
        /// </summary>
        private IEnumerator WallFilm(Vector3 outside, float yaw)
        {
            const float Touch = 0.43f;                       // from the middle of the body to the wall when he leans on it
            var stone = UnityEngine.Object.FindObjectsByType<MeshRenderer>().Select(r => r.sharedMaterial).FirstOrDefault(m => m != null && m.name.IndexOf("Concrete", StringComparison.OrdinalIgnoreCase) >= 0);
            var root = new GameObject("[LR2 wall stage]");
            GameObject Block(Transform under, Vector3 at, Vector3 size)
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
                g.layer = LayerMask.NameToLayer("Default");
                g.transform.SetParent(under, false);
                g.transform.localPosition = at;
                g.transform.localScale = size;
                if (stone != null) g.GetComponent<MeshRenderer>().sharedMaterial = stone;
                return g;
            }
            Vector3 feet = outside + Vector3.up * 60f;
            Quaternion ahead = Quaternion.Euler(0f, yaw, 0f);
            Block(root.transform, feet - Vector3.up * 0.5f, new Vector3(80f, 1f, 80f));
            var wall = Block(root.transform, feet, new Vector3(8f, 4f, 0.3f)).transform;
            var posts = new GameObject("posts").transform;
            posts.SetParent(root.transform, false);
            for (int i = 0; i < 14; i++) Block(posts, new Vector3(0.3f + i * 0.33f, 1.5f, 0f), new Vector3(0.08f, 3f, 0.08f));
            feet += Vector3.up * 0.05f;

            // distance from the middle of the body to the wall (0 none, below 0 as it stands), degrees it is turned out of the look (90 = along
            // the wall on the right), pitch of the look (down is positive)
            var steps = new (string name, float body, float angle, float pitch, Vector2 move, bool aim, bool fire, float seconds)[]
            {
                ("open", 0f, 0f, 0f, default, false, false, 1.5f), ("open_aim", 0f, 0f, 0f, default, true, false, 1f), ("open_let_go", 0f, 0f, 0f, default, false, false, 1f),
                ("ahead_100cm", 1f, 0f, 0f, default, false, false, 1f), ("ahead_75cm", 0.75f, 0f, 0f, default, false, false, 1f), ("ahead_60cm", 0.6f, 0f, 0f, default, false, false, 1f),
                ("ahead_50cm", 0.5f, 0f, 0f, default, false, false, 1f), ("touch", Touch, 0f, 0f, default, false, false, 1f),
                ("touch_look_up", Touch, 0f, -3f, default, false, false, 1f), ("touch_look_down", Touch, 0f, 3f, default, false, false, 1f),
                ("touch_aim", Touch, 0f, 0f, default, true, false, 1f), ("touch_let_go", Touch, 0f, 0f, default, false, false, 1f),
                ("right_45", Touch, 45f, 0f, default, false, false, 1f), ("left_45", Touch, -45f, 0f, default, false, false, 1f), ("along_right", Touch, 85f, 0f, default, false, false, 1f),
                ("rest", 0f, 0f, 0f, default, false, false, 1f), ("open_aim_fire", 0f, 0f, 0f, default, true, true, 0.4f), ("rest", 0f, 0f, 0f, default, false, false, 1.5f),
                ("touch_rest", Touch, 0f, 0f, default, false, false, 1f), ("touch_aim_fire", Touch, 0f, 0f, default, true, true, 0.4f), ("touch_rest", Touch, 0f, 0f, default, false, false, 1.5f),
                ("touch_fire_hip", Touch, 0f, 0f, default, false, true, 0.3f), ("rest", 0f, 0f, 0f, default, false, false, 1f),
                ("walk_in", 2.2f, 0f, 0f, new Vector2(0f, 1f), false, false, 1.2f), ("walk_back", -1f, 0f, 0f, new Vector2(0f, -1f), false, false, 0.8f),
                ("sprint_in", 4f, 0f, 0f, new Vector2(0f, 1f), false, false, 1.6f), ("slide_45", Touch, 45f, 0f, new Vector2(0f, 1f), false, false, 1.2f),
                ("past_posts", 0f, 0f, 0f, new Vector2(1f, 0f), false, false, 1.2f),
            };
            var table = new StringBuilder("who\tstep\tframe\tads\tdegrees\tright\tup\tahead\tqx\tqy\tqz\tqw\tin_wall\thands\n");
            Vector3 face = default, normal = Vector3.zero, openAt = default;
            Quaternion openTurn = Quaternion.identity, lastTurn = Quaternion.identity;
            SoldierController sc = _player;
            LR2Firearm gun = null;
            Transform[] hands = null, grips = null;
            string doing = "", who = "own";
            float fastest = 0f, slip = 0f, deg = 0f, back = 0f, deep = 0f, off = 0f, worstLine = 0f, worstPlace = 0f, most = 0f, mostInSight = 0f;
            int k = 0, shot = 0, rounds = 0;
            void Use(SoldierController holder)
            {
                sc = holder;
                gun = sc.ActiveFirearm;
                hands = new[] { LR2Bones.Get(sc.Animator, HumanBodyBones.LeftHand), LR2Bones.Get(sc.Animator, HumanBodyBones.RightHand) };
                grips = gun != null && gun.transform.parent != null ? new[] { gun.transform.parent.Find("IK LeftHand"), gun.transform.parent.Find("IK RightHand") } : new Transform[2];
            }
            void Put(Vector3 at, float body, float angle)
            {
                if (body < 0f) return;
                wall.gameObject.SetActive(body > 0f);
                Quaternion to = ahead * Quaternion.Euler(0f, angle, 0f);
                normal = body > 0f ? to * Vector3.back : Vector3.zero;
                face = at - normal * body;
                wall.SetPositionAndRotation(face - normal * 0.15f + Vector3.up * 2f, to);
                Physics.SyncTransforms();
            }
            void Measure()
            {
                if (doing.Length == 0 || gun == null) return;
                bool own = sc == _player;
                if (own && gun.CheckWeight(out float lineOff, out float placeOff, out float turned))
                {
                    worstLine = Mathf.Max(worstLine, lineOff); worstPlace = Mathf.Max(worstPlace, placeOff); most = Mathf.Max(most, turned);
                    if (sc.AimBlend > 0.12f) mostInSight = Mathf.Max(mostInSight, turned);
                }
                Quaternion look = own ? _drawer.view.transform.rotation : Quaternion.Euler(sc.Pitch, sc.Yaw, 0f), inv = Quaternion.Inverse(look);
                Vector3 at = inv * (gun.transform.position - (own ? _drawer.view.transform.position : sc.transform.position + Vector3.up * 1.5f));
                Quaternion turn = inv * gun.transform.rotation;
                if (doing == "open") { openAt = at; openTurn = turn; }
                deg = Quaternion.Angle(openTurn, turn);
                back = (openAt.z - at.z) * 100f;
                if (k > 0) fastest = Mathf.Max(fastest, Quaternion.Angle(lastTurn, turn) / Step);
                lastTurn = turn;
                deep = normal != Vector3.zero ? Vector3.Dot(face - gun.Muzzle.position, normal) * 100f : 0f;
                float loose = 0f;
                for (int i = 0; i < 2; i++) if (hands[i] != null && grips[i] != null) loose = Mathf.Max(loose, Vector3.Distance(hands[i].position, grips[i].position) * 1000f);
                slip = Mathf.Max(slip, loose);
                table.Append(FormattableString.Invariant($"{who}\t{doing}\t{k}\t{gun.AdsEased:0.000}\t{deg:0.00}\t{at.x:0.0000}\t{at.y:0.0000}\t{at.z:0.0000}\t{turn.x:0.00000}\t{turn.y:0.00000}\t{turn.z:0.00000}\t{turn.w:0.00000}\t{deep:0.0}\t{loose:0.0}\n"));
            }
            void Tell()
            {
                string sight = "";
                if (gun.AdsEased > 0.99f && gun.TryGetDrawnSightLine(out _, out Vector3 line, out _)) sight = FormattableString.Invariant($", sight {Vector3.Angle(line, _drawer.view.transform.forward):0.00} deg off the look");
                string fired = rounds > 0 ? FormattableString.Invariant($", {rounds} rounds up to {off:0.000} deg off the look") : "";
                string probe = gun.AtWall != null ? FormattableString.Invariant($", layer {gun.AtWall.weight:0.00} {(gun.AtWall.hit ? $"wall {gun.AtWall.free * 100f:0} cm ahead of the bone" : "no wall")}") : ", old layer";
                Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS wall {who} {gun.DisplayName} {doing}: {deg:0.0} deg from the open pose, {back:0.0} cm back, muzzle {(normal != Vector3.zero ? $"{deep:0.0} cm in the wall" : "free")}, fastest {fastest:0} deg/s, hands up to {slip:0.0} mm off the grips") + sight + fired + probe);
                fastest = slip = off = 0f;
                k = rounds = 0;
            }

            var before = _player.InputSource;
            var puppet = new Puppet();
            At(feet, yaw);
            _player.InputSource = puppet;
            puppet.now.absoluteLook = true;
            puppet.now.aimYaw = yaw;
            Put(feet, 0f, 0f);
            posts.gameObject.SetActive(false);
            yield return Frames(60);
            int slot = (int)LR2RunFlags.Number("-lr2CheckSlot", -1f), every = (int)LR2RunFlags.Number("-lr2GunEvery", 0f);
            if (slot >= 0) puppet.now.weaponSlot = slot;
            yield return Frames(120);
            Use(_player);
            if (gun == null) Debug.Log("[LR2] PAIR SHOTS wall: no gun");
            else
            {
                Action onFired = () => { rounds++; off = Mathf.Max(off, Vector3.Angle(_player.AimDirection, Quaternion.Euler(_player.Pitch, _player.Yaw, 0f) * Vector3.forward)); };
                gun.Fired += onFired;
                _drawer.each = Measure;
                foreach (var m in steps)
                {
                    bool moves = m.move != default;
                    if (moves && m.body >= 0f)
                    {
                        doing = "";
                        puppet.now.move = default;
                        puppet.now.sprint = false;
                        At(feet, yaw);
                        yield return Frames(30);
                    }
                    Put(feet, m.body, m.angle);
                    posts.gameObject.SetActive(m.name == "past_posts");
                    posts.SetPositionAndRotation(feet + ahead * new Vector3(0f, 0f, 0.55f), ahead);
                    Physics.SyncTransforms();
                    int n = Mathf.RoundToInt(m.seconds / Step);
                    for (int f = 0; f < n; f++, k++)
                    {
                        doing = m.name;
                        puppet.now.absoluteLook = true;
                        puppet.now.aimYaw = yaw; puppet.now.aimPitch = m.pitch;
                        puppet.now.move = m.move; puppet.now.sprint = m.name == "sprint_in"; puppet.now.aim = m.aim; puppet.now.fire = m.fire;
                        bool keep = moves || m.fire ? every > 0 && f % every == 0 : f == n - 1 && m.name != "rest" && m.name != "touch_rest";
                        if (keep) _drawer.path = Path.Combine(_folder, $"wall_{shot++:00}_{m.name}{(moves || m.fire ? $"_{f:000}" : "")}.png");
                        yield return null;
                    }
                    Tell();
                }
                doing = "";
                gun.Fired -= onFired;
                Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS wall check: wall and weight turned the gun by up to {most:0.00} deg ({mostInSight:0.00} deg while rounds follow the sight); the line of the round is off by {worstLine:0.00000} deg and {worstPlace * 1000f:0.000} mm"));
            }
            _player.InputSource = before;

            // somebody else at the wall: the same rule, seen from the side
            var other = _others.Concat(Combatant.All).FirstOrDefault(c => c != null && c.IsAlive && !c.IsLocalPlayer && c.GetComponent<SoldierController>() != null);
            if (other == null) Debug.Log("[LR2] PAIR SHOTS wall: no live soldier");
            else
            {
                Alone(other);
                Put(feet, 0f, 0f);
                At(feet - ahead * Vector3.forward * 6f, yaw);
                var his = other.GetComponent<SoldierController>();
                his.InputSource = puppet;
                puppet.now = SoldierInput.Empty;
                puppet.now.absoluteLook = true;
                puppet.now.aimYaw = yaw;
                his.Teleport(feet, yaw);
                _drawer.pose = new Pose(feet + ahead * new Vector3(2.0f, 1.45f, -0.35f), Quaternion.Euler(3f, yaw - 80f, 0f));
                yield return Frames(120);
                Use(his);
                who = "other";
                _drawer.each = Measure;
                if (gun != null)
                    foreach (var (name, body) in new[] { ("open", 0f), ("ahead_100cm", 1f), ("ahead_75cm", 0.75f), ("ahead_60cm", 0.6f), ("touch", Touch) })
                    {
                        Put(feet, body, 0f);
                        for (int f = 0; f < 60; f++, k++)
                        {
                            doing = name;
                            if (f == 59) _drawer.path = Path.Combine(_folder, $"wall_{shot++:00}_other_{name}.png");
                            yield return null;
                        }
                        Tell();
                    }
                doing = "";
                _drawer.pose = null;
                Alone(null);
            }
            _drawer.each = null;
            File.WriteAllText(Path.Combine(_folder, "wall.tsv"), table.ToString());
            Debug.Log($"[LR2] PAIR SHOTS wall: {(LR2GunAtWall.Enabled ? "new way" : "old layer")}, {shot} pictures");
            UnityEngine.Object.Destroy(root);
            At(outside, yaw);
        }

        /// <summary>
        /// User 12-22 ("by default make it equip surpressior and the current sound is great"), <c>-lr2PairParts pistol -lr2BareMuzzle</c>: the
        /// player draws the pistol, fires two rounds, takes the suppressor off with the attachment key, fires two, puts it on again and fires two;
        /// then another soldier 6 m ahead does the same, and his pistol is told what is on its muzzle as the copy of a network player's is. With
        /// <c>-lr2AudioCapture folder</c> the list of sounds (audio_events.jsonl) has a line "mark" before each pair of rounds.
        /// </summary>
        private IEnumerator PistolCheck(Vector3 outside, float yaw)
        {
            string told = "";
            Action<ShotEvent> onShot = e => told += FormattableString.Invariant($", round {(e.suppressed ? "suppressed" : "open")} heard to {e.audibleRadius:0.0} m");
            var pistols = _others.Concat(Combatant.All).Where(c => c != null).Distinct().Select(c => c.GetComponent<SoldierController>()).Where(s => s != null)
                .SelectMany(s => s.Items).OfType<LR2Firearm>().Where(g => g.IsSidearm).ToList();
            Debug.Log($"[LR2] PAIR SHOTS pistol: {pistols.Count(g => g.SuppressedWhenDrawn)} of {pistols.Count} start with the suppressor ({(LR2Firearm.StartBare ? "start of live play" : "start of the pack")}), lobby muzzle {LR2Session.SelectedMuzzle}");

            IEnumerator Try(SoldierController sc, string who)
            {
                var before = sc.InputSource;
                var puppet = new Puppet();
                puppet.now.absoluteLook = true;
                puppet.now.aimYaw = yaw;
                puppet.now.weaponSlot = 1;
                sc.InputSource = puppet;
                yield return Frames(120);
                var gun = sc.ActiveFirearm;
                if (gun == null || !gun.IsSidearm) { Debug.Log($"[LR2] PAIR SHOTS pistol {who}: not in the hand"); sc.InputSource = before; yield break; }
                for (int k = 0; k < 3; k++)
                {
                    if (k > 0)
                    {
                        // as the player does it: into the inspect pose, the key of the barrel, out of the pose
                        puppet.now.inspect = true; yield return null; puppet.now.inspect = false; yield return Frames(50);
                        puppet.now.attachmentSlot = 1; yield return null; puppet.now.attachmentSlot = -1; yield return Frames(5);
                        puppet.now.inspect = true; yield return null; puppet.now.inspect = false; yield return Frames(60);
                    }
                    string now = gun.IsSuppressed ? "suppressed" : "bare", flash = "";
                    yield return Shot($"pistol_{who}_{k}_{now}", 0f);
                    LR2.Audio.LR2AudioCapture.LogEvent($"{who} {now}", "mark", 0f, 0f, 0f, 0f, false, false, false);
                    told = "";
                    for (int r = 0; r < 2; r++)
                    {
                        puppet.now.fire = true;
                        yield return Shot($"pistol_{who}_{k}_{now}_fire_{r}", 0f);
                        puppet.now.fire = false;
                        flash = gun.DescribeMuzzleFlash();
                        yield return Frames(r == 0 ? 15 : 60);
                    }
                    var icon = LR2.UI.HudIcons.WeaponSprite(gun.DisplayName, gun.IsSuppressed);
                    Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS pistol {who} {k}: {now}, muzzle {Vector3.Distance(gun.Muzzle.position, gun.BareMuzzlePosition):0.000} m ahead of the bare one, icon {(icon != null ? icon.name : "none")}, speed {BulletPath.For(gun.Definition, gun.IsSuppressed).Speed:0} m/s") + told + "; " + flash);
                }
                if (who != "own")
                {
                    var mode = gun.NetMode;
                    gun.NetMode = LR2Firearm.NetGunMode.Puppet;
                    gun.NetShot(sc.AimOrigin, Vector3.up, false, false, false, false, false);
                    bool off = !gun.IsSuppressed;
                    gun.NetShot(sc.AimOrigin, Vector3.up, true, false, false, false, false);
                    Debug.Log($"[LR2] PAIR SHOTS pistol as the copy of a network player's: a bare shot takes the suppressor off {off}, a suppressed one puts it on {gun.IsSuppressed}");
                    gun.NetMode = mode;
                }
                sc.InputSource = before;
            }

            GameEvents.ShotFired += onShot;
            At(outside, yaw);
            yield return Frames(60);
            yield return Try(_player, "own");
            var other = _others.Concat(Combatant.All).FirstOrDefault(c => c != null && c.IsAlive && !c.IsLocalPlayer && c.GetComponent<SoldierController>() != null);
            if (other == null) Debug.Log("[LR2] PAIR SHOTS pistol: no other live soldier");
            else
            {
                Alone(other);
                At(outside, yaw);
                Vector3 there = outside + Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * 6f;
                other.GetComponent<SoldierController>().Teleport(there, yaw);
                _drawer.pose = new Pose(there + Quaternion.Euler(0f, yaw, 0f) * new Vector3(1.7f, 1.5f, 1.2f), Quaternion.Euler(4f, yaw - 110f, 0f));
                yield return Try(other.GetComponent<SoldierController>(), "other");
                _drawer.pose = null;
                Debug.Log("[LR2] PAIR SHOTS pistol in Meta: " + TelemetryMeta.ActorsJson(new[] { (1, _player.Combatant), (2, other) }));
                Alone(null);
            }
            GameEvents.ShotFired -= onShot;
            At(outside, yaw);
        }

        /// <summary>Without a window Unity draws no camera by itself. Every frame is drawn: exposure, smoothing and fog live on the pictures before.</summary>
        [DefaultExecutionOrder(30000)]
        private sealed class Drawer : MonoBehaviour
        {
            public Camera view;
            public RenderTexture rt;
            public string path;
            public float light;
            public Action keep;
            /// <summary>B354: called after every picture, while the pose of the frame is still on the skeleton.</summary>
            public Action each;
            /// <summary>B306: where the camera stands while it draws (a low view of the ground); null: where the player looks from.</summary>
            public Pose? pose;

            private void LateUpdate()
            {
                if (view == null) return;
                if (Time.frameCount % 60 == 0) keep?.Invoke();
                foreach (var c in Camera.allCameras)                 // the lens of a magnifying sight first
                    if (c != view && c.targetTexture != null && c.isActiveAndEnabled) c.Render();
                Taking = path != null ? Path.GetFileNameWithoutExtension(path) : null;
                var t = view.transform;
                Vector3 was = t.position;
                Quaternion wasRot = t.rotation;
                if (pose.HasValue) t.SetPositionAndRotation(pose.Value.position, pose.Value.rotation);
                view.Render();
                if (pose.HasValue) t.SetPositionAndRotation(was, wasRot);
                Taking = null;
                each?.Invoke();
                if (path == null) return;
                var old = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                RenderTexture.active = old;
                var px = tex.GetPixels32();
                double sum = 0;
                for (int i = 0; i < px.Length; i += 97) sum += 0.2126 * px[i].r + 0.7152 * px[i].g + 0.0722 * px[i].b;
                light = (float)(sum / 255.0 / (px.Length / 97 + 1));
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Destroy(tex);
                path = null;
            }
        }
    }
}
