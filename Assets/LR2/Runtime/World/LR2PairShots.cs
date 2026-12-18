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
    internal sealed class LR2PairShots
    {
        internal static bool Asked => LR2RunFlags.HasFlag("-lr2PairShots");

        /// <summary>Name of the picture the camera is drawing right now, null when the frame is not kept. Tools of the render pipeline look at it.</summary>
        internal static string Taking;

        private const float Step = 1f / 60f;

        private SoldierController _player;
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

        private IEnumerator Shot(string name, float wait)
        {
            yield return Frames(Mathf.CeilToInt(wait / Step));
            _drawer.path = Path.Combine(_folder, name + ".png");
            yield return null;
            while (_drawer.path != null) yield return null;
            var t = _drawer.view.transform;
            Vector3 a = t.eulerAngles;
            _list.AppendLine(FormattableString.Invariant($"{name}\t{t.position.x:0.00},{t.position.y:0.00},{t.position.z:0.00}\t{a.y:0.0}\t{(a.x > 180f ? a.x - 360f : a.x):0.0}\t{_drawer.light:0.000}"));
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
                    yield return Shot($"at_{k++}", 2.5f);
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
                }
                steer(default, false, false, false);
                gun.SetConfiguredScopeChoice(1);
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
                for (int i = 0; i < burst / 3; i++) yield return Shot($"idle_{i:000}", 0f);
                steer(default, true, false, false);
                yield return Frames(24);
                for (int i = 0; i < 4; i++) yield return Shot($"fire_{i}", i * 2 * Step);
                for (int i = 0; i < burst; i++)
                {
                    if (i == burst * 2 / 3) steer(default, false, false, false);   // the last third: the trigger let go, the smoke goes
                    yield return Shot($"burst_{i:000}", 0f);
                }
                if (burst > 0) steer(default, true, false, false);
                var gunFx = gun.GetComponent<LR2.FX.LR2GunFx>();
                var smoke = gunFx != null ? gunFx.Smoke : null;
                Debug.Log(smoke != null ? $"[LR2] PAIR SHOTS smoke while firing: jets sent {smoke.JetsEmitted}, in the air {smoke.Alive}" : "[LR2] PAIR SHOTS smoke: none");
                yield return Frames(150);
                steer(default, false, false, false);
                yield return Shot("hot_barrel", 0.35f);
                if (smoke != null) Debug.Log($"[LR2] PAIR SHOTS smoke off the hot barrel: threads sent {smoke.WispsEmitted}, in the air {smoke.Alive}");
                yield return Frames(120);
            }

            // 5. another soldier, three steps away
            if (Wanted("soldier"))
            {
                var other = _others.FirstOrDefault(c => c != null && c.GetComponent<SoldierController>() != null);
                if (other != null)
                {
                    At(outside, outsideYaw);
                    Alone(other);
                    Vector3 ahead = Quaternion.Euler(0f, outsideYaw, 0f) * Vector3.forward;
                    other.GetComponent<SoldierController>().Teleport(outside + ahead * 2.6f + Vector3.up * 0.05f, outsideYaw + 200f);
                    yield return Shot("soldier", 2f);
                    Alone(null);
                }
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
                Debug.Log($"[LR2] PAIR SHOTS dying: damage {took:0}, dead {_player.IsDead}");
                float[] at = { 0.05f, 0.25f, 0.3f, 0.3f, 0.5f, 0.8f };
                for (int i = 0; i < at.Length; i++)
                {
                    yield return Shot($"dying_{i}", at[i]);
                    Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS dying_{i}: fall {_player.DeathFall:0.00} vision {LR2.UI.CombatPostFX.DeathVision:0.00} eye height {_drawer.view.transform.position.y - _player.transform.position.y:0.00}"));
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
                }
                else Debug.Log("[LR2] PAIR SHOTS storm: no storm effects");
                At(outside, sunYaw, -15f);
                yield return Shot("storm_sky", 2f);
                weather.ForceWeatherNow(WeatherKind.Fog);
                At(outside, outsideYaw);
                yield return Frames(540);
                yield return Shot("fog_view", 0f);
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

        /// <summary>Without a window Unity draws no camera by itself. Every frame is drawn: exposure, smoothing and fog live on the pictures before.</summary>
        [DefaultExecutionOrder(30000)]
        private sealed class Drawer : MonoBehaviour
        {
            public Camera view;
            public RenderTexture rt;
            public string path;
            public float light;
            public Action keep;

            private void LateUpdate()
            {
                if (view == null) return;
                if (Time.frameCount % 60 == 0) keep?.Invoke();
                foreach (var c in Camera.allCameras)                 // the lens of a magnifying sight first
                    if (c != view && c.targetTexture != null && c.isActiveAndEnabled) c.Render();
                Taking = path != null ? Path.GetFileNameWithoutExtension(path) : null;
                view.Render();
                Taking = null;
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
