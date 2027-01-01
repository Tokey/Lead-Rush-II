using System;
using System.Collections;
using System.IO;
using LR2.AI;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.Weapons.Roster;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    /// <summary>
    /// Pictures of the roster guns (-lr2GunShots, with -lr2Scene and -lr2OutDir): each in first person (hip, aiming, firing,
    /// reloading), its HUD icon, on another soldier from two sides and thrown down, next to the AK-12 as the measure.
    /// -lr2GunKinds 0,5,..,10 picks guns by their number in the list; -lr2GunSight n picks the sight. Nothing of it runs in play.
    /// </summary>
    public sealed class LR2RosterShots : MonoBehaviour, ISoldierInputSource
    {
        private const string Flag = "-lr2GunShots";
        private SoldierController _me, _other;
        private bool _otherFire;
        private SoldierInput _cmd = SoldierInput.Empty;
        private Camera _side;
        private string _out;

        /// <summary>Asked from the menu (no start-up hook of its own: a test build would not call a new one).</summary>
        public static void Ask()
        {
            if (!LR2Edition.Research || !LR2RunFlags.HasFlag(Flag) || FindAnyObjectByType<LR2RosterShots>() != null) return;
            var go = new GameObject("[LR2 GunShots]");
            DontDestroyOnLoad(go);
            go.AddComponent<LR2RosterShots>();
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
            _out = Path.GetFullPath(Arg("-lr2OutDir", "gunshots"));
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
            if (_me == null) { Debug.Log("[LR2] GUN SHOTS no player"); Application.Quit(1); yield break; }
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

            int sight = int.Parse(Arg("-lr2GunSight", "-1"));
            foreach (string part in Arg("-lr2GunKinds", "1,5,6,7,8,9,10").Split(','))
            {
                int number = int.Parse(part);
                string name = number.ToString("00") + "_" + LR2.Game.LR2Session.WeaponName(number).Replace(' ', '_').Replace(".", "");
                if (sight >= 0) _me.PrimaryScopeOverride = sight;
                _me.CheckGiveGun(number);
                yield return new WaitForSeconds(2.0f);
                yield return Shot(name + "_a_hip");
                var kind = LR2.Weapons.Roster.LR2RosterGuns.FromPrimaryIndex(number);
                if (kind != LR2.Weapons.Roster.RosterGun.None)
                    File.WriteAllBytes(Path.Combine(_out, name + "_icon.png"), LR2.Weapons.Roster.LR2RosterMeshes.Icon(kind).texture.EncodeToPNG());
                _cmd.aim = true;
                yield return new WaitForSeconds(1.0f);
                yield return Shot(name + "_b_ads");
                _cmd.aim = false;
                yield return new WaitForSeconds(0.7f);
                _cmd.fire = true;
                yield return new WaitForSeconds(0.05f);
                yield return Shot(name + "_c_fire1");
                yield return new WaitForSeconds(0.25f);
                yield return Shot(name + "_c_fire2");
                _cmd.fire = false;
                yield return new WaitForSeconds(0.25f);
                yield return Shot(name + "_c_fire3");
                yield return new WaitForSeconds(0.8f);
                if (kind == LR2.Weapons.Roster.RosterGun.BoltRifle)
                {
                    // one round and the hand at the bolt
                    yield return new WaitForSeconds(1.0f);
                    _cmd.fire = true;
                    yield return new WaitForSeconds(0.08f);
                    _cmd.fire = false;
                    yield return new WaitForSeconds(0.34f);
                    yield return Shot(name + "_c_bolt1");
                    yield return new WaitForSeconds(0.24f);
                    yield return Shot(name + "_c_bolt2");
                    yield return new WaitForSeconds(0.34f);
                    yield return Shot(name + "_c_bolt3");
                    yield return new WaitForSeconds(0.9f);
                }
                var gun = _me.ActiveFirearm;
                if (gun == null) { Debug.Log($"[LR2] GUN SHOTS {name}: no gun"); continue; }
                Debug.Log($"[LR2] GUN SHOTS {name}: {gun.DisplayName} ammo {gun.AmmoInMagazine}+{gun.ReserveAmmo}, muzzle in view {_me.ViewCamera.transform.InverseTransformPoint(gun.Muzzle.position):F2}, sight {gun.CurrentScopeChoice}");
                _cmd.reload = true;
                float began = Time.time;
                yield return null;
                yield return null;
                var marks = new[] { 0.10f, 0.22f, 0.35f, 0.47f, 0.57f, 0.68f, 0.80f };
                for (int i = 0; i < marks.Length; i++)
                {
                    while (_me.IsReloading && gun.ReloadDisplayProgress < marks[i]) yield return null;
                    if (!_me.IsReloading) break;
                    yield return Shot($"{name}_d_reload{i + 1}");
                }
                while (_me.IsReloading && Time.time - began < 9f) yield return null;
                Debug.Log($"[LR2] GUN SHOTS {name}: reload {Time.time - began:F2} s, ammo {gun.AmmoInMagazine}+{gun.ReserveAmmo}");

                if (_other == null) continue;
                _other.transform.position = _me.transform.position + Quaternion.Euler(0f, _cmd.aimYaw, 0f) * new Vector3(0f, 0f, 4f);
                _other.InputSource = this;
                _other.ControlsEnabled = true;
                _other.CheckGiveGun(number);
                yield return new WaitForSeconds(1.8f);
                yield return Side(name + "_e_side", new Vector3(1.7f, 1.35f, 0.35f));
                yield return Side(name + "_f_front", new Vector3(-0.75f, 1.5f, 1.45f));
                // the gun as it lies when its man dies: the same copy the game makes, laid on the floor
                var held = _other.ActiveFirearm;
                var make = typeof(SoldierController).GetMethod("GunShell", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                if (held != null && make != null)
                {
                    Vector3 floor = _other.transform.position + _other.transform.forward * 1.0f;
                    var down = (GameObject)make.Invoke(null, new object[] { held.transform, floor + Vector3.up * 0.12f });
                    down.transform.rotation = Quaternion.Euler(0f, _cmd.aimYaw + 180f, 90f);
                    yield return Side(name + "_g_dropped", new Vector3(0.35f, 1.0f, 2.1f), floor + Vector3.up * 0.1f);
                    Destroy(down);
                }
                _other.ControlsEnabled = false;
                _other.transform.position = _me.transform.position + Vector3.down * 30f;
            }
            Debug.Log("[LR2] GUN SHOTS done");
            Application.Quit(0);
        }

        private IEnumerator Shot(string name, Camera cam = null)
        {
            yield return new WaitForEndOfFrame();
            if (cam == null)
            {
                // the player's own view as the screen has it, with the scope's overlay
                var screen = ScreenCapture.CaptureScreenshotAsTexture();
                File.WriteAllBytes(Path.Combine(_out, name + ".jpg"), screen.EncodeToJPG(93));
                Destroy(screen);
                yield break;
            }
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

        private IEnumerator Side(string name, Vector3 at, Vector3? aim = null)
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
            Vector3 look = aim ?? t.position + Vector3.up * 1.25f + t.forward * 0.15f;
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
