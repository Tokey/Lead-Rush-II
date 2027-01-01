using System;
using System.Collections;
using System.IO;
using LR2.AI;
using LR2.Characters;
using LR2.Audio;
using LR2.Combat;
using LR2.Core;
using LR2.Weapons;
using LR2.Weapons.Special;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    /// <summary>
    /// B429 pictures (-lr2SpecShots, with -lr2Scene and -lr2OutDir): every special weapon in first person (hip, aiming,
    /// firing) and on another soldier seen from two sides, next to the AK-12 as the measure. With <c>-lr2SpecClip &lt;ffmpeg&gt;</c>
    /// it films every gun fired in first person instead (guns.mp4 and its sound, guns.f32). Nothing of it runs in play.
    /// </summary>
    public sealed class LR2SpecShots : MonoBehaviour, ISoldierInputSource
    {
        private const string Flag = "-lr2SpecShots";
        private SoldierController _me, _other;
        private bool _otherFire;
        private float _otherYaw, _nextDroneSweep;
        private SoldierInput _cmd = SoldierInput.Empty;
        private Camera _side;
        private string _out;

        /// <summary>Asked from the menu (no start-up hook of its own: a test build would not call a new one).</summary>
        public static void Ask()
        {
            if (!LR2Edition.Research || !LR2RunFlags.HasFlag(Flag) || FindAnyObjectByType<LR2SpecShots>() != null) return;
            var go = new GameObject("[LR2 SpecShots]");
            DontDestroyOnLoad(go);
            go.AddComponent<LR2SpecShots>();
        }

        public void GetInput(SoldierController soldier, ref SoldierInput input)
        {
            input = soldier == _me ? _cmd : new SoldierInput { weaponSlot = -1, attachmentSlot = -1, absoluteLook = true, aimYaw = _cmd.aimYaw + _otherYaw, fire = _otherFire, aimPitch = 0f };
            if (soldier != _me && _film != null)
            {
                // the men in the clip face the camera and step from side to side
                input.aimYaw = _cmd.aimYaw + 180f;
                input.move = new Vector2(Mathf.Sin(Time.time * 1.7f + soldier.transform.GetSiblingIndex() * 2.1f + soldier.name.Length) * 0.55f, 0f);
            }
            if (soldier == _me) { _cmd.weaponSlot = -1; _cmd.reload = false; }
        }

        // the match's seeker drones fly into the pictures (one was taken for a launched shell): none while they are made
        private void Update()
        {
            if (Time.unscaledTime < _nextDroneSweep) return;
            _nextDroneSweep = Time.unscaledTime + 0.25f;
            foreach (var d in FindObjectsByType<LR2.Game.OrbDrone>(FindObjectsInactive.Exclude)) Destroy(d.gameObject);
        }

        private static string Arg(string name, string otherwise)
        {
            var a = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(a, name);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : otherwise;
        }

        private IEnumerator Start()
        {
            _out = Path.GetFullPath(Arg("-lr2OutDir", "specshots"));
            Directory.CreateDirectory(_out);
            string map = Arg("-lr2Scene", "LR2_Deadsector");
            yield return new WaitForSecondsRealtime(2f);
            if (SceneManager.GetActiveScene().name != map) yield return SceneManager.LoadSceneAsync(map);
            float until = Time.realtimeSinceStartup + 40f;
            while (_me == null && Time.realtimeSinceStartup < until)
            {
                var local = Combatant.FindLocalPlayer();
                _me = local != null ? local.GetComponent<SoldierController>() : null;
                yield return null;
            }
            if (_me == null) { Debug.Log("[LR2] SPEC SHOTS no player"); Application.Quit(1); yield break; }
            yield return new WaitForSeconds(4f);
            foreach (var c in Combatant.All)
            {
                var sc = c != null ? c.GetComponent<SoldierController>() : null;
                if (sc == null || sc == _me) continue;
                var bot = sc.GetComponent<BotController>();
                if (bot != null) bot.enabled = false;
                sc.ControlsEnabled = false;
                if (_other == null) _other = sc;
            }
            var own = _me.GetComponent<PlayerInputSource>();
            if (own != null) own.enabled = false;
            _me.InputSource = this;
            _cmd = SoldierInput.Empty;
            _cmd.absoluteLook = true;
            _cmd.aimYaw = OpenYaw();
            yield return new WaitForSeconds(1f);
            // -lr2SpecWeather DuskClear|Thunderstorm|...: the match's own weather is left to chance otherwise
            if (Enum.TryParse(Arg("-lr2SpecWeather", ""), out WeatherKind weather) && WeatherSystem.Instance != null)
            {
                WeatherSystem.Instance.ForceWeatherNow(weather);
                yield return new WaitForSeconds(3f);
            }
            if (LR2RunFlags.HasFlag("-lr2SpecSounds")) DumpSounds();
            if (LR2RunFlags.HasFlag("-lr2SpecFx")) { yield return Effects(); yield break; }
            if (LR2RunFlags.HasFlag("-lr2SpecClip")) { yield return Clip(Arg("-lr2SpecClip", "ffmpeg")); yield break; }

            string only = Arg("-lr2SpecKinds", "0,1,2,3,4,5");
            foreach (string part in only.Split(','))
            {
                var kind = (SpecialWeaponKind)int.Parse(part);
                string name = kind == SpecialWeaponKind.None ? "0_ak12" : (int)kind + "_" + kind;
                if (kind == SpecialWeaponKind.None) _me.CheckGiveGun(1);
                else _me.GrantPickupWeapon(kind, 500);
                yield return new WaitForSeconds(2.2f);
                yield return Shot(name + "_a_hip");
                _cmd.aim = true;
                yield return new WaitForSeconds(1.2f);
                yield return Shot(name + "_b_ads");
                _cmd.aim = false;
                yield return new WaitForSeconds(0.7f);
                yield return Fire(name + "_c_fire", kind);
                if (kind == SpecialWeaponKind.LaserRifle || kind == SpecialWeaponKind.Gatling) { _cmd.aim = true; yield return new WaitForSeconds(1.0f); yield return Fire(name + "_d_adsfire", kind); _cmd.aim = false; }
                yield return new WaitForSeconds(0.6f);
                var gun = _me.ActiveFirearm;
                if (gun != null) Debug.Log($"[LR2] SPEC SHOTS {name}: ammo {gun.AmmoInMagazine}+{gun.ReserveAmmo}, muzzle in view {_me.ViewCamera.transform.InverseTransformPoint(gun.Muzzle.position):F2}");

                if (_other == null) continue;
                // the other man with the same gun, seen from the side and from the front
                _other.transform.position = _me.transform.position + Quaternion.Euler(0f, _cmd.aimYaw, 0f) * new Vector3(0f, 0f, 4f);
                _other.InputSource = this;
                _other.ControlsEnabled = true;
                if (kind == SpecialWeaponKind.None) _other.CheckGiveGun(1);
                else _other.GrantPickupWeapon(kind, 500);
                yield return new WaitForSeconds(1.8f);
                yield return Side(name + "_e_side", new Vector3(1.7f, 1.35f, 0.35f));
                yield return Side(name + "_f_front", new Vector3(-0.75f, 1.5f, 1.45f));
                if (kind != SpecialWeaponKind.None)
                {
                    _otherFire = true;
                    yield return new WaitForSeconds(kind == SpecialWeaponKind.RailRifle ? 0.70f : 0.75f);
                    yield return Side(name + "_g_sidefire", new Vector3(2.6f, 1.45f, 1.3f));
                    _otherFire = false;
                }
                _other.ControlsEnabled = false;
                _other.transform.position = _me.transform.position + Vector3.down * 30f;
            }
            // the first case on the map (with -lr2SpecialWeapons 1), from the front corner: lid, gun and lamp
            if (LR2.Game.LR2WeaponPickup.All.Count > 0)
            {
                Transform box = LR2.Game.LR2WeaponPickup.All[0].transform;
                var lens = new GameObject("SpecShots case camera").AddComponent<Camera>();
                lens.depth = 91f;
                lens.nearClipPlane = 0.05f;
                lens.fieldOfView = 45f;
                lens.cullingMask = _me.ViewCamera.cullingMask;
                int n = 0;
                foreach (var from in new[] { new Vector3(1.2f, 1.45f, -1.7f), new Vector3(-1.9f, 1.0f, -0.4f) })
                {
                    lens.transform.position = box.TransformPoint(from);
                    lens.transform.LookAt(box.position + Vector3.up * 0.5f);
                    for (int i = 0; i < 20; i++) yield return null;
                    yield return Shot("case" + n++, lens);
                }
                Destroy(lens.gameObject);
            }
            Debug.Log("[LR2] SPEC SHOTS done");
            Application.Quit(0);
        }

        // the sounds as raw mono floats (name_rate_volume.f32), the AK-12's beside them as the measure
        private void DumpSounds()
        {
            var seen = new System.Collections.Generic.HashSet<AudioClip>();
            void One(string name, AudioClip clip, float volume)
            {
                if (clip == null || !seen.Add(clip)) return;
                var data = new float[clip.samples * clip.channels];
                clip.LoadAudioData();
                if (!clip.GetData(data, 0)) { Debug.Log("[LR2] SPEC SOUND unreadable " + clip.name); return; }
                var bytes = new byte[data.Length * 4];
                Buffer.BlockCopy(data, 0, bytes, 0, bytes.Length);
                File.WriteAllBytes(Path.Combine(_out, $"snd_{name}_{clip.name}_{clip.frequency}_{clip.channels}_{volume:0.00}.f32"), bytes);
            }
            void Set(string name, SoundSet set) { if (set != null && set.IsValid) foreach (var c in set.clips) One(name, c, set.volume); }
            void Profile(string name, WeaponAudioProfile p)
            {
                if (p == null) return;
                Set(name + "-player", p.firePlayer); Set(name + "-close", p.fireNpcClose); Set(name + "-med", p.fireNpcMed);
                Set(name + "-far", p.fireNpcFar); Set(name + "-distant", p.fireNpcDistant); Set(name + "-tail", p.fireTail); Set(name + "-dry", p.dryFire);
            }
            _me.CheckGiveGun(1);
            var ak = _me.ActiveFirearm;
            if (ak != null && ak.Definition != null) Profile("ak12", ak.Definition.audio);
            for (int k = 1; k <= LR2SpecialWeapons.Count; k++) Profile(((SpecialWeaponKind)k).ToString(), LR2SpecialAudio.GetProfile((SpecialWeaponKind)k));
            One("loop-vent", LR2SpecialAudio.GetLaserVentClip(), 0.9f);
            One("loop-spin", LR2SpecialAudio.GetGatlingSpinClip(), 0.52f);
            One("loop-sear", LR2SpecialAudio.GetGatlingSearClip(), 0.65f);
            One("loop-charge", LR2SpecialAudio.GetRailChargeClip(), 0.85f);
            One("loop-drum", LR2SpecialAudio.GetDrumIndexClip(), 0.65f);
            One("loop-case", LR2SpecialAudio.GetPickupChimeClip(), 1f);
            Debug.Log("[LR2] SPEC SOUND written " + seen.Count);
        }

        private Vector3 Floor(Vector3 at) => Physics.Raycast(at + Vector3.up * 3f, Vector3.down, out var f, 8f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) ? f.point : at;

        // one picture a frame, 1/30 s apart (the screen itself cannot be read while the PC is locked)
        private IEnumerator Frames(string label, int count)
        {
            for (int i = 0; i < count; i++) yield return Shot(label + "_" + i.ToString("00"));
        }

        /// <summary>-lr2SpecFx: the beams fired at a man, the shell and its blast beside a hand grenade's, and the killcam of two special kills.</summary>
        private IEnumerator Effects()
        {
            Time.captureFramerate = 30;
            Vector3 ahead = Quaternion.Euler(0f, _cmd.aimYaw, 0f) * Vector3.forward;
            var targetHealth = _other != null ? _other.GetComponent<Health>() : null;
            void Place(float far)
            {
                _other.transform.position = Floor(_me.transform.position + ahead * far);
                if (targetHealth != null) { targetHealth.MaxHealth = 5000f; targetHealth.Revive(); targetHealth.CancelSpawnProtection(); }
            }
            foreach (var kind in new[] { SpecialWeaponKind.LaserRifle, SpecialWeaponKind.ArcGun, SpecialWeaponKind.RailRifle })
            {
                if (_other == null) break;
                _me.GrantPickupWeapon(kind, 500);
                _other.GrantPickupWeapon(SpecialWeaponKind.LaserRifle, 500);
                Place(kind == SpecialWeaponKind.ArcGun ? 7f : 12f);
                yield return new WaitForSeconds(2.0f);
                var gun = _me.ActiveFirearm;
                int had = gun.AmmoInMagazine;
                _cmd.fire = true;
                for (int i = 0; i < 90 && gun.AmmoInMagazine >= had; i++) yield return null;
                yield return Frames("fx_" + kind, 30);
                _cmd.fire = false;
                yield return new WaitForSeconds(2.5f);

                // the same from the side: the whole way from the muzzle to the man
                var lens = new GameObject("SpecShots beam camera").AddComponent<Camera>();
                lens.depth = 91f;
                lens.nearClipPlane = 0.05f;
                lens.fieldOfView = 45f;
                lens.cullingMask = _me.ViewCamera.cullingMask;
                Vector3 mid = (_me.transform.position + _other.transform.position) * 0.5f + Vector3.up * 1.3f;
                Vector3 aside = Vector3.Cross(Vector3.up, ahead);
                float span = Vector3.Distance(_me.transform.position, _other.transform.position);
                foreach (float k in new[] { 0.75f, -0.75f, 0.45f, -0.45f, 0.25f })
                {
                    lens.transform.position = mid + aside * (span * k) - ahead * (span * 0.15f) + Vector3.up * 0.2f;
                    if (!Physics.Linecast(lens.transform.position, mid, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) break;
                }
                lens.transform.LookAt(mid);
                for (int i = 0; i < 30; i++) yield return null;
                gun.NetSetAmmo(gun.MagazineSize, gun.ReserveAmmo);
                had = gun.AmmoInMagazine;
                _cmd.fire = true;
                for (int i = 0; i < 90 && gun.AmmoInMagazine >= had; i++) yield return null;
                for (int i = 0; i < 12; i++) yield return Shot("side_" + kind + "_" + i.ToString("00"), lens);
                _cmd.fire = false;
                Destroy(lens.gameObject);
                yield return new WaitForSeconds(1.0f);
            }
            if (_other != null) _other.transform.position = Floor(_me.transform.position - ahead * 5f);

            // the shell from the muzzle, then its blast and a hand grenade's at the same place
            _me.GrantPickupWeapon(SpecialWeaponKind.GrenadeLauncher, 500);
            yield return new WaitForSeconds(2.0f);
            Vector3 at = Floor(_me.transform.position + ahead * 6f) + Vector3.up * 0.1f;
            var launcher = _me.ActiveFirearm;
            int shells = launcher.AmmoInMagazine;
            _cmd.fire = true;
            for (int i = 0; i < 90 && launcher.AmmoInMagazine >= shells; i++) yield return null;
            _cmd.fire = false;
            yield return Frames("fx_shell", 8);
            yield return new WaitForSeconds(6f);
            var health = _me.GetComponent<Health>();
            health.MaxHealth = 5000f; health.Revive();
            LR2.FX.LR2Blast.ChargeLight = 0.3f;
            LR2.FX.LR2Blast.Frag(at);
            LR2.FX.LR2Blast.ChargeLight = 1f;
            yield return Frames("fx_blast40", 24);
            yield return new WaitForSeconds(8f);
            LR2.FX.LR2Blast.Frag(at);
            yield return Frames("fx_blastfrag", 24);
            yield return new WaitForSeconds(6f);

            // killed by a special gun: what the replay shows
            foreach (var kind in new[] { SpecialWeaponKind.RailRifle, SpecialWeaponKind.LaserRifle })
            {
                if (_other == null) break;
                for (int i = 0; i < 600 && (KillcamDirector.IsPlaying || _me.IsDead); i++) yield return null;
                health.MaxHealth = 10f; health.Revive(); health.CancelSpawnProtection();
                _cmd.aim = false;
                if (targetHealth != null) { targetHealth.MaxHealth = 5000f; targetHealth.Revive(); }
                _other.GrantPickupWeapon(kind, 500);
                _other.transform.position = Floor(_me.transform.position + Quaternion.Euler(0f, _cmd.aimYaw, 0f) * new Vector3(0f, 0f, 9f));
                _otherYaw = 180f;
                _other.InputSource = this;
                _other.ControlsEnabled = true;
                yield return new WaitForSeconds(2.0f);
                // pulled and let go: the rail rifle fires one round a pull
                for (int i = 0; i < 300 && !_me.IsDead; i++) { _otherFire = i % 45 < 30; yield return null; }
                _otherFire = false;
                var hisGun = _other.ActiveFirearm;
                Debug.Log($"[LR2] SPEC FX killed by {kind}: {_me.IsDead}; he holds {(hisGun != null ? hisGun.AmmoInMagazine : -1)}, {Vector3.Distance(_other.transform.position, _me.transform.position):0.0} m off, dead {_other.IsDead}");
                for (int i = 0; i < 300 && !KillcamDirector.IsPlaying; i++) yield return null;
                for (int i = 0; i < 20 && KillcamDirector.IsPlaying; i++)
                {
                    yield return Shot($"kc_{kind}_{i:00}");
                    for (int j = 0; j < 7; j++) yield return null;
                }
                // he stays where he is: dropped under the map he comes back far off
                _other.ControlsEnabled = false;
                _otherYaw = 0f;
                yield return new WaitForSeconds(3f);
            }
            Debug.Log("[LR2] SPEC FX done");
            Application.Quit(0);
        }

        private LR2FilmCapture _film;

        private bool _rolling;
        private float _otherMove;

        private IEnumerator Record()
        {
            while (_film != null)
            {
                AudioListener.volume = 1f;     // heard by the recorder only: it takes the mix instead of the speakers
                yield return new WaitForEndOfFrame();
                if (_film == null) break;
                if (!_rolling) continue;
                _film.Sound();
                _film.Picture();
            }
        }

        private IEnumerator Press(int times, float hold, float gap)
        {
            for (int i = 0; i < times; i++)
            {
                _cmd.fire = true;
                yield return new WaitForSeconds(hold);
                _cmd.fire = false;
                yield return new WaitForSeconds(gap);
            }
        }

        private IEnumerator UntilLoaded(float most)
        {
            float began = Time.time;
            yield return null;
            yield return null;
            while (_me.IsReloading && Time.time - began < most) yield return null;
        }

        /// <summary>Every roster gun and every special gun for a few seconds against soldiers who move about.</summary>
        private IEnumerator Clip(string ffmpeg)
        {
            Time.captureFramerate = 30;
            var targets = new System.Collections.Generic.List<SoldierController>();
            foreach (var c in Combatant.All)
                if (c != null && c != _me.Combatant && TeamUtil.AreHostile(_me.Combatant, c)) targets.Add(c.GetComponent<SoldierController>());
            _film = new LR2FilmCapture("SPEC CLIP");
            _film.Open(Path.Combine(_out, "guns"), ffmpeg, "-c:v libx264 -preset slow -crf 21 -pix_fmt yuv420p", 30, true);
            StartCoroutine(Record());
            // the spot and the way with the most open ground in front of it, from where everybody spawned
            float yaw = _cmd.aimYaw, widest = -1f;
            Vector3 home = _me.transform.position;
            var spots = new System.Collections.Generic.List<Vector3> { home };
            foreach (var t in targets) spots.Add(t.transform.position);
            foreach (var spot in spots)
                for (int i = 0; i < 36; i++)
                {
                    float open = 30f;
                    for (int r = -2; r <= 2; r++)
                    {
                        Vector3 dir = Quaternion.Euler(0f, i * 10f + r * 5f, 0f) * Vector3.forward;
                        foreach (float up in new[] { 0.9f, 1.5f })
                            if (Physics.Raycast(spot + Vector3.up * up, dir, out var h, 30f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) open = Mathf.Min(open, h.distance);
                    }
                    if (open > widest) { widest = open; yaw = i * 10f; home = spot; }
                }
            _me.Respawn(home, yaw);
            _me.InputSource = this;
            _cmd.aimYaw = yaw;
            float reach = Mathf.Clamp(widest - 1f, 6f, 16f);
            Debug.Log($"[LR2] SPEC CLIP open ground {widest:0.0} m, yaw {yaw:0}");
            Vector3 ahead = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward, aside = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
            var health = _me.GetComponent<Health>();
            int used = 0;
            var placed = new System.Collections.Generic.List<SoldierController>(3);
            // fresh men ahead for every gun
            void Men(float near)
            {
                foreach (var t in placed) if (t != null) t.transform.position = home + Vector3.down * 30f - ahead * 4f;
                placed.Clear();
                for (int i = 0; i < 3 && targets.Count > 0; i++)
                {
                    var t = targets[used++ % targets.Count];
                    float far = Mathf.Min(near * 0.85f + i * 2.0f, reach);
                    Vector3 at = Floor(home + ahead * far + aside * (i == 0 ? 0f : i == 1 ? -1.4f : 1.6f));
                    t.Respawn(at, yaw + 180f);
                    t.InputSource = this;
                    t.ControlsEnabled = true;
                    placed.Add(t);
                }
            }
            IEnumerator Change(Action give, float near)
            {
                _rolling = LR2RunFlags.HasFlag("-lr2SpecClipAll");      // the changes of guns are in the clip too
                _cmd.aim = _cmd.fire = false;
                _cmd.aimYaw = yaw;
                if (health != null) health.Revive();
                Men(near);
                give();
                yield return new WaitForSeconds(0.75f);
                _rolling = true;
                yield return new WaitForSeconds(0.45f);
            }
            IEnumerator Aim(float seconds)
            {
                _cmd.aim = true;
                yield return new WaitForSeconds(seconds);
            }

            // PIKE PDW-9
            yield return Change(() => _me.CheckGiveGun(5), 8f);
            yield return Press(1, 0.5f, 0.3f); yield return Aim(0.45f); yield return Press(2, 0.3f, 0.25f);
            // GRAVEL 12
            yield return Change(() => _me.CheckGiveGun(6), 7f);
            yield return Press(2, 0.12f, 0.55f); yield return Aim(0.45f); yield return Press(1, 0.12f, 0.6f);
            // HARROW LR-8: the shot through the scope, then the bolt from the hip
            yield return Change(() => _me.CheckGiveGun(7), 14f);
            yield return Aim(0.9f); yield return Press(1, 0.1f, 0.9f);
            _cmd.aim = false; yield return new WaitForSeconds(0.8f); yield return Press(1, 0.1f, 1.5f);
            // BULWARK G-80: a long burst and the belt
            yield return Change(() => _me.CheckGiveGun(8), 10f);
            yield return Press(1, 1.3f, 0.25f);
            _cmd.reload = true; yield return UntilLoaded(8f); yield return Press(1, 0.5f, 0.2f);
            // TALON .44: to the last round and the speed loader
            yield return Change(() => _me.CheckGiveGun(9), 9f);
            yield return Press(3, 0.08f, 0.35f); yield return Aim(0.4f); yield return Press(3, 0.08f, 0.35f);
            _cmd.aim = false; _cmd.reload = true; yield return UntilLoaded(5f); yield return new WaitForSeconds(0.3f);
            // VESPER BR-7
            yield return Change(() => _me.CheckGiveGun(10), 12f);
            yield return Press(2, 0.25f, 0.25f); yield return Aim(0.45f); yield return Press(3, 0.1f, 0.25f);

            // the special guns
            yield return Change(() => _me.GrantPickupWeapon(SpecialWeaponKind.LaserRifle, 500), 11f);
            yield return Press(1, 0.8f, 0.25f); yield return Aim(0.4f); yield return Press(1, 0.7f, 0.25f);
            yield return Change(() => _me.GrantPickupWeapon(SpecialWeaponKind.Gatling, 500), 10f);
            yield return Press(1, 2.2f, 0.4f);
            yield return Change(() => _me.GrantPickupWeapon(SpecialWeaponKind.RailRifle, 500), 12f);
            yield return Press(1, 0.8f, 1.6f); yield return Aim(0.6f); yield return Press(1, 0.8f, 0.4f);
            yield return Change(() => _me.GrantPickupWeapon(SpecialWeaponKind.GrenadeLauncher, 500), 12f);
            yield return Press(2, 0.12f, 0.55f); yield return new WaitForSeconds(0.6f);
            yield return Change(() => _me.GrantPickupWeapon(SpecialWeaponKind.ArcGun, 500), 6f);
            yield return Press(3, 0.12f, 0.35f); yield return new WaitForSeconds(0.3f);

            var film = _film;
            _film = null;
            yield return null;
            film.Close();
            Debug.Log($"[LR2] SPEC CLIP done: {film.Frames} frames, sound {film.SoundSamples} samples at {AudioSettings.outputSampleRate} Hz, {LR2FilmCapture.Channels()} channels");
            Application.Quit(0);
        }

        private IEnumerator Fire(string name, SpecialWeaponKind kind)
        {
            _cmd.fire = true;
            yield return new WaitForSeconds(kind == SpecialWeaponKind.Gatling ? 0.95f : kind == SpecialWeaponKind.RailRifle ? 0.67f : 0.25f);
            yield return Shot(name + "1");
            yield return Shot(name + "2");
            yield return new WaitForSeconds(0.13f);
            yield return Shot(name + "3");
            _cmd.fire = false;
            yield return new WaitForSeconds(1.4f);
        }

        private IEnumerator Shot(string name, Camera cam = null)
        {
            yield return new WaitForEndOfFrame();
            if (cam == null) cam = _me.ViewCamera;
            var rt = RenderTexture.GetTemporary(1600, 900, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var request = new RenderPipeline.StandardRequest { destination = rt };
            if (RenderPipeline.SupportsRenderRequest(cam, request)) RenderPipeline.SubmitRenderRequest(cam, request);
            var was = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(1600, 900, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0);
            RenderTexture.active = was;
            File.WriteAllBytes(Path.Combine(_out, name + ".jpg"), tex.EncodeToJPG(93));
            Destroy(tex);
            RenderTexture.ReleaseTemporary(rt);
        }

        private IEnumerator Side(string name, Vector3 at)
        {
            var main = _me.ViewCamera;
            if (_side == null)
            {
                _side = new GameObject("SpecShots camera").AddComponent<Camera>();
                _side.depth = 90f;
                _side.nearClipPlane = 0.05f;
                _side.fieldOfView = 40f;
                _side.cullingMask = main.cullingMask;
            }
            _side.enabled = true;
            Transform t = _other.transform;
            Vector3 look = t.position + Vector3.up * 1.25f + t.forward * 0.15f;
            // the other side, or nearer, where a post or a wall stands before the lens
            for (int i = 0; i < 6 && Physics.Linecast(t.TransformPoint(at), look + (t.TransformPoint(at) - look) * 0.25f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore); i++)
                at = i == 0 ? new Vector3(-at.x, at.y, at.z) : new Vector3(at.x * 0.85f, at.y + 0.08f, at.z * 0.9f);
            _side.transform.position = t.TransformPoint(at);
            _side.transform.LookAt(look);
            for (int i = 0; i < 20; i++) { _side.transform.position = t.TransformPoint(at); _side.transform.LookAt(look); yield return null; }
            yield return Shot(name, _side);
            _side.enabled = false;
        }

        private float OpenYaw()
        {
            float best = _me.transform.eulerAngles.y, bestDist = -1f;
            Vector3 eye = _me.transform.position + Vector3.up * 1.5f;
            for (int i = 0; i < 16; i++)
            {
                float yaw = i * 22.5f;
                Vector3 dir = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                float d = Physics.Raycast(eye, dir, out var hit, 30f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) ? hit.distance : 30f;
                if (d > bestDist) { bestDist = d; best = yaw; }
            }
            return best;
        }
    }
}
