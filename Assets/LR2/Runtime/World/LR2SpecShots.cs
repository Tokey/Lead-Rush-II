using System;
using System.Collections;
using System.IO;
using LR2.AI;
using LR2.Characters;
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
            input = soldier == _me ? _cmd : new SoldierInput { weaponSlot = -1, attachmentSlot = -1, absoluteLook = true, aimYaw = _cmd.aimYaw, fire = _otherFire };
            if (soldier == _me) { _cmd.weaponSlot = -1; _cmd.reload = false; }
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

        private LR2FilmCapture _film;

        private IEnumerator Record()
        {
            while (_film != null)
            {
                AudioListener.volume = 1f;     // heard by the recorder only: it takes the mix instead of the speakers
                yield return new WaitForEndOfFrame();
                if (_film == null) break;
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

        private IEnumerator Clip(string ffmpeg)
        {
            Time.captureFramerate = 30;
            var targets = new System.Collections.Generic.List<SoldierController>();
            foreach (var c in Combatant.All)
                if (c != null && c != _me.Combatant && TeamUtil.AreHostile(_me.Combatant, c)) targets.Add(c.GetComponent<SoldierController>());
            _film = new LR2FilmCapture("SPEC CLIP");
            _film.Open(Path.Combine(_out, "guns"), ffmpeg, "-c:v libx264 -preset slow -crf 21 -pix_fmt yuv420p", 30, true);
            StartCoroutine(Record());
            Vector3 ahead = Quaternion.Euler(0f, _cmd.aimYaw, 0f) * Vector3.forward;
            for (int k = 1; k <= LR2SpecialWeapons.Count; k++)
            {
                var kind = (SpecialWeaponKind)k;
                // a fresh man to shoot at for every gun, on the ground ahead (inside the arc gun's reach)
                if (targets.Count > 0)
                {
                    var t = targets[(k - 1) % targets.Count];
                    Vector3 at = _me.transform.position + ahead * (kind == SpecialWeaponKind.ArcGun ? 7f : 12f);
                    if (Physics.Raycast(at + Vector3.up * 3f, Vector3.down, out var floor, 8f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) at = floor.point;
                    t.transform.position = at;
                }
                _me.GrantPickupWeapon(kind, 500);
                yield return new WaitForSeconds(1.3f);
                switch (kind)
                {
                    case SpecialWeaponKind.LaserRifle:
                        yield return Press(1, 0.8f, 0.3f); _cmd.aim = true; yield return new WaitForSeconds(0.5f); yield return Press(2, 0.5f, 0.25f); break;
                    case SpecialWeaponKind.Gatling:
                        yield return Press(1, 2.0f, 0.5f); yield return Press(1, 1.4f, 0.3f); break;
                    case SpecialWeaponKind.RailRifle:
                        yield return Press(1, 0.8f, 2.8f); _cmd.aim = true; yield return new WaitForSeconds(0.6f); yield return Press(1, 0.8f, 0.5f); break;
                    case SpecialWeaponKind.GrenadeLauncher:
                        yield return Press(2, 0.12f, 0.6f); _cmd.aim = true; yield return new WaitForSeconds(0.5f); yield return Press(1, 0.12f, 0.9f); break;
                    default:
                        yield return Press(3, 0.12f, 0.35f); _cmd.aim = true; yield return new WaitForSeconds(0.4f); yield return Press(2, 0.12f, 0.35f); break;
                }
                _cmd.aim = false;
                yield return new WaitForSeconds(0.25f);
                if (targets.Count > 0) targets[(k - 1) % targets.Count].transform.position = _me.transform.position + Vector3.down * 30f;
            }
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
