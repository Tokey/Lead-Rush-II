using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using LR2.Weapons;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    /// <summary>
    /// B260 to B262: a check of frame generation and frame warp with a real player. <c>-lr2PresentDrive LR2_Foundry</c> loads the map, takes
    /// over the local player and goes through fixed actions: standing, slow and fast turns, walking, strafing with a turn, sprinting, aiming,
    /// firing, a magnifying scope, and a pause. In each one the presenter saves predicted, rendered and shown pictures into a folder of its own
    /// (<c>-lr2PresentFolder</c>), and drive.txt gets its numbers. The mouse is made up, so the game and the presenter see the same turn;
    /// <c>-lr2DriveRealMouse</c> leaves the look to the real mouse. <c>-lr2DriveParts a,b</c> runs only the named actions.
    /// <c>-lr2ScopeStudy "name=off+off;name=…"</c> (B258) aims with the ACOG instead and measures what the lens picture costs with features of
    /// its camera switched off: names of <see cref="FrameSettingsField"/>, <c>notseen</c> for the set the game uses, <c>size512</c>, <c>holo</c>.
    /// <c>m:Name</c> switches a feature off for the player's own view, <c>fog30</c> sets the fineness of the volumetric fog in percent.
    /// <c>-lr2DriveOutside</c>: every part starts at the same place, under the open sky with the longest view (else at the spawn point).
    /// </summary>
    public sealed class LR2PresenterProbe : MonoBehaviour
    {
        /// <summary>True while the script steers the player.</summary>
        public static bool Driving { get; private set; }
        /// <summary>True when the run uses the made-up mouse.</summary>
        public static bool MadeUpMouse => Scene != null && !LR2RunFlags.HasFlag("-lr2DriveRealMouse");

        private static string _scene;
        private static bool _asked;
        private static string Scene { get { if (!_asked) { _asked = true; _scene = LR2Edition.Research ? Arg("-lr2PresentDrive") : null; } return _scene; } }

        private static Vector2 _move;
        private static bool _fire, _aim, _sprint;

        private struct Part
        {
            public string name;
            public Vector2 move;
            public bool fire, aim, sprint;
            public int sight;       // LR2Session.ScopeNames, 0 = leave the holographic sight
            public float turn;      // degrees a second to the right
            public float seconds;
        }

        private static readonly Part[] Parts =
        {
            new Part { name = "stand", seconds = 2f },
            new Part { name = "turn_slow", turn = 45f, seconds = 1.5f },
            new Part { name = "turn_fast", turn = 220f, seconds = 1.5f },
            new Part { name = "walk", move = new Vector2(0f, 1f), seconds = 1.4f },
            new Part { name = "strafe_turn", move = new Vector2(1f, 0f), turn = -70f, seconds = 1.4f },
            new Part { name = "sprint", move = new Vector2(0f, 1f), sprint = true, seconds = 1.4f },
            new Part { name = "aim_turn", aim = true, turn = 60f, seconds = 1.6f },
            new Part { name = "fire_walk", move = new Vector2(0.3f, 1f), fire = true, turn = 20f, seconds = 1.2f },
            new Part { name = "scope_turn", aim = true, sight = 3, turn = 25f, seconds = 2f },
        };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { Driving = false; _asked = false; _scene = null; _move = default; _fire = _aim = _sprint = false; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (Scene == null || FindAnyObjectByType<LR2PresenterProbe>() != null) return;
            string weapon = Arg("-lr2Weapon");
            if (weapon != null)
            {
                // mk18, ak12, ak74, fal, svd; the saved choice is overwritten, the scripts put it back
                string w = weapon.Trim().ToLowerInvariant();
                LR2Session.SelectedPrimaryWeapon = w.Contains("12") ? 1 : w.Contains("74") ? 2 : w.Contains("fal") ? 3 : w.Contains("svd") ? 4 : 0;
            }
            var go = new GameObject("[LR2 PresenterProbe]");
            DontDestroyOnLoad(go);
            go.AddComponent<LR2PresenterProbe>();
        }

        internal static string Arg(string key)
        {
            var a = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(a, key);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
        }

        /// <summary>Called by PlayerInputSource after it has read the devices.</summary>
        public static void Steer(ref SoldierInput input)
        {
            input.move = _move;
            input.fire = _fire;
            input.aim = _aim;
            input.sprint = _sprint;
        }

        private IEnumerator Start()
        {
            string folder = Path.GetFullPath(LR2GraphicsCli.PresentFolder ?? Arg("-lr2OutDir") ?? "Logs/LR2_Presenter");
            Directory.CreateDirectory(folder);
            var report = new StringBuilder();
            if (SceneManager.GetActiveScene().name != Scene) yield return SceneManager.LoadSceneAsync(Scene);
            if (LR2PairShots.Asked && Scene.EndsWith("Menu")) { yield return new LR2PairShots().Menu(folder); Leave(0); yield break; }
            SoldierController player = null;
            float give = Time.realtimeSinceStartup + 60f;
            while (Time.realtimeSinceStartup < give)
            {
                var local = Combatant.FindLocalPlayer();
                player = local != null ? local.GetComponent<SoldierController>() : null;
                if (player != null && MatchManager.Instance != null && MatchManager.Instance.State == MatchState.Playing) break;
                yield return null;
            }
            if (player == null) { Debug.LogError("[LR2] PRESENT DRIVE: no local player"); Leave(1); yield break; }
            yield return new WaitForSecondsRealtime(2f);

            Vector3 home = player.transform.position;
            float yaw = OpenYaw(home, player.Yaw);
            if (LR2RunFlags.HasFlag("-lr2DriveOutside")) Outside(ref home, ref yaw);
            var only = Arg("-lr2DriveParts");
            Driving = true;
            if (LR2PairShots.Asked)
            {
                Vector3 wide = home; float wideYaw = yaw;
                Outside(ref wide, ref wideYaw);
                yield return new LR2PairShots().Run(player, wide, wideYaw, folder, Scene,
                    (move, fire, aim, sprint) => { _move = move; _fire = fire; _aim = aim; _sprint = sprint; }, speed => Look(speed, player));
                Leave(0);
                yield break;
            }
            if (LR2MotionStudy.Asked)
            {
                yield return new LR2MotionStudy().Run(player, home, yaw, folder,
                    (move, fire, aim, sprint) => { _move = move; _fire = fire; _aim = aim; _sprint = sprint; }, speed => Look(speed, player));
                Leave(0);
                yield break;
            }
            if (Arg("-lr2ScopeStudy") != null) { yield return ScopeStudy(player, home, yaw, folder, Arg("-lr2ScopeStudy")); Leave(0); yield break; }
            foreach (var p in Parts)
            {
                if (only != null && Array.IndexOf(only.Split(','), p.name) < 0) continue;
                player.Health.SetInvulnerable(60f);      // the bots leave a protected player alone
                player.Teleport(home, yaw);
                player.RefillAmmo();
                _move = default; _fire = _aim = _sprint = false;
                Look(0f, player);
                yield return new WaitForSecondsRealtime(0.8f);

                string at = Path.Combine(folder, p.name);
                Directory.CreateDirectory(at);
                _move = p.move; _aim = p.aim; _sprint = p.sprint; _fire = p.fire;
                if (p.sight > 0 && player.ActiveFirearm != null) { player.ActiveFirearm.SetConfiguredScopeChoice(p.sight); yield return new WaitForSecondsRealtime(1f); }
                Look(p.turn, player);
                yield return new WaitForSecondsRealtime(p.seconds * 0.5f);
                if (LR2GraphicsCli.PresentCheck > 0 && LR2FramePresenter.IsShowing) LR2PresentNative.LR2P_Check(LR2GraphicsCli.PresentCheck, at);
                yield return new WaitForSecondsRealtime(p.seconds * 0.25f);
                if (LR2GraphicsCli.PresentDump > 0 && LR2FramePresenter.IsShowing) LR2PresentNative.LR2P_Dump(LR2GraphicsCli.PresentDump, at);
                yield return new WaitForSecondsRealtime(p.seconds * 0.25f);
                report.AppendLine($"{p.name}: {LR2FramePresenter.Line()}");
                Debug.Log($"[LR2] PRESENT DRIVE {p.name}: {LR2FramePresenter.Line()}");
                if (p.sight > 0 && player.ActiveFirearm != null) player.ActiveFirearm.SetConfiguredScopeChoice(1);
                Look(0f, player);
                yield return new WaitForSecondsRealtime(0.8f);      // the pictures are written meanwhile
            }
            _move = default; _fire = _aim = _sprint = false;
            File.WriteAllText(Path.Combine(folder, "drive.txt"), report.ToString());
            Debug.Log("[LR2] PRESENT DRIVE done");
            yield return new WaitForSecondsRealtime(LR2RunFlags.HasFlag("-lr2DriveStay") ? 600f : 1.5f);
            Driving = false;
            Leave(0);
        }

        /// <summary>Ends a scripted run, in the player and in an editor without a window (LR2PlayBatch).</summary>
        private static void Leave(int code)
        {
#if UNITY_EDITOR
            if (Application.isBatchMode) { UnityEditor.EditorApplication.Exit(code); return; }
#endif
            Application.Quit(code);
        }

        private IEnumerator ScopeStudy(SoldierController player, Vector3 home, float yaw, string folder, string plan)
        {
            var gun = player.ActiveFirearm;
            var report = new StringBuilder();
            report.AppendLine(FormattableString.Invariant($"{Screen.width}x{Screen.height} {UpscalerBackend.ActiveUpscalerLabel()} | {LR2RayTracingController.LastState}"));
            report.AppendLine("variant                 frame ms  median  worst 1 %   card ms   main thread   render thread");
            var t = new FrameTiming[1];
            var ms = new List<float>(4096);
            var main0 = Camera.main != null ? Camera.main.GetComponent<HDAdditionalCameraData>() : null;
            bool custom0 = main0 != null && main0.customRenderingSettings;
            var mask0 = main0 != null ? main0.renderingPathCustomFrameSettingsOverrideMask : default;
            var set0 = main0 != null ? main0.renderingPathCustomFrameSettings : default;
            Fog fog = null;
            foreach (var v in FindObjectsByType<UnityEngine.Rendering.Volume>())
                if (v.isGlobal && v.priority <= 1f && v.profile != null && v.profile.TryGet<Fog>(out var fg)) fog = fg;
            int fogQuality = fog != null ? fog.quality.value : 0;
            float fogBudget = fog != null ? fog.volumetricFogBudget : 0f;
            foreach (var item in plan.Split(';'))
            {
                int eq = item.IndexOf('=');
                string name = eq < 0 ? item : item.Substring(0, eq);
                var words = eq < 0 ? Array.Empty<string>() : item.Substring(eq + 1).Split('+');
                bool holo = Array.IndexOf(words, "holo") >= 0;
                player.Health.SetInvulnerable(60f);
                player.Teleport(home, yaw);
                _move = default; _fire = _sprint = false; _aim = Array.IndexOf(words, "hip") < 0;
                gun.SetConfiguredScopeChoice(holo ? 1 : 3);
                if (fog != null) { fog.quality.Override(fogQuality); fog.volumetricFogBudget = fogBudget; }
                if (main0 != null)
                {
                    main0.customRenderingSettings = custom0;
                    main0.renderingPathCustomFrameSettingsOverrideMask = mask0;
                    main0.renderingPathCustomFrameSettings = set0;
                    foreach (var w in words)
                    {
                        if (w.StartsWith("fog") && fog != null) { fog.quality.Override(3); fog.volumetricFogBudget = int.Parse(w.Substring(3)) * 0.01f; }
                        if (!w.StartsWith("m:") || !Enum.TryParse(w.Substring(2), out FrameSettingsField f)) continue;
                        main0.customRenderingSettings = true;
                        main0.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)f] = true;
                        main0.renderingPathCustomFrameSettings.SetEnabled(f, false);
                    }
                }
                yield return new WaitForSecondsRealtime(0.6f);
                Camera lens = null;
                if (!holo)
                    foreach (var c in gun.GetComponentsInChildren<Camera>(false)) if (c.targetTexture != null) lens = c;
                RenderTexture small = null, before = lens != null ? lens.targetTexture : null;
                if (lens != null)
                {
                    var off = new List<FrameSettingsField>();
                    foreach (var w in words)
                    {
                        if (w == "notseen") off.AddRange(LR2ScopeView.NotSeen);
                        else if (w.StartsWith("size")) { var d = before.descriptor; d.width = d.height = int.Parse(w.Substring(4)); small = new RenderTexture(d); lens.targetTexture = small; }
                        else if (Enum.TryParse(w, out FrameSettingsField f)) off.Add(f);
                        else if (w.Length > 0 && w != "hip" && !w.StartsWith("m:") && !w.StartsWith("fog")) Debug.LogWarning("[LR2] SCOPE STUDY: unknown word " + w);
                    }
                    LR2ScopeView.Lighten(lens.GetComponent<HDAdditionalCameraData>(), off);
                }
                yield return new WaitForSecondsRealtime(1.2f);
                double gpu = 0, main = 0, render = 0; int timed = 0;
                ms.Clear();
                float until = Time.realtimeSinceStartup + 3f;
                while (Time.realtimeSinceStartup < until)
                {
                    yield return null;
                    ms.Add(Time.unscaledDeltaTime * 1000f);
                    FrameTimingManager.CaptureFrameTimings();
                    if (FrameTimingManager.GetLatestTimings(1, t) > 0 && t[0].gpuFrameTime > 0.01) { gpu += t[0].gpuFrameTime; main += t[0].cpuMainThreadFrameTime - t[0].cpuMainThreadPresentWaitTime; render += t[0].cpuRenderThreadFrameTime; timed++; }
                }
                float sum = 0f; foreach (var m in ms) sum += m;
                ms.Sort();
                string line = FormattableString.Invariant($"{name,-22} {sum / ms.Count,8:0.00} {ms[ms.Count / 2],8:0.00} {ms[(int)(ms.Count * 0.99f)],9:0.00} {gpu / Math.Max(1, timed),10:0.00} {main / Math.Max(1, timed),12:0.00} {render / Math.Max(1, timed),14:0.00}");
                report.AppendLine(line);
                Debug.Log("[LR2] SCOPE STUDY " + line);
                yield return new WaitForEndOfFrame();
                if (lens != null) Save(lens.targetTexture, Path.Combine(folder, "lens_" + name + ".png"));
                var shot = ScreenCapture.CaptureScreenshotAsTexture();      // null while the display gets HDR
                if (shot != null) File.WriteAllBytes(Path.Combine(folder, "view_" + name + ".jpg"), shot.EncodeToJPG(92));
                Destroy(shot);
                if (small != null) { lens.targetTexture = before; small.Release(); Destroy(small); }
            }
            File.WriteAllText(Path.Combine(folder, "scope_study.txt"), report.ToString());
            Debug.Log("[LR2] SCOPE STUDY done");
        }

        /// <summary>The place on the NavMesh with nothing above it and the longest view.</summary>
        private static void Outside(ref Vector3 home, ref float yaw)
        {
            var points = UnityEngine.AI.NavMesh.CalculateTriangulation().vertices;
            float best = 0f;
            for (int i = 0; i < points.Length; i += Mathf.Max(1, points.Length / 400))
            {
                Vector3 p = points[i];
                if (Physics.Raycast(p + Vector3.up * 1.2f, Vector3.up, 60f, ~0, QueryTriggerInteraction.Ignore)) continue;
                if (Physics.CheckSphere(p + Vector3.up * 1.1f, 0.6f, ~0, QueryTriggerInteraction.Ignore)) continue;
                for (int d = 0; d < 24; d++)
                {
                    Vector3 dir = Quaternion.Euler(0f, d * 15f, 0f) * Vector3.forward;
                    float free = Physics.Raycast(p + Vector3.up * 1.6f, dir, out var hit, 200f, ~0, QueryTriggerInteraction.Ignore) ? hit.distance : 0f;
                    if (free > best) { best = free; home = p + Vector3.up * 0.05f; yaw = d * 15f; }
                }
            }
            Debug.Log(FormattableString.Invariant($"[LR2] PRESENT DRIVE outside at {home}, yaw {yaw:0}, view {best:0} m"));
        }

        private static void Save(RenderTexture rt, string path)
        {
            var old = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            RenderTexture.active = old;
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Destroy(tex);
        }

        private void Look(float degreesPerSecond, SoldierController player)
        {
            var input = player.GetComponent<PlayerInputSource>();
            float per = input != null ? input.DegreesPerCount(player).x : 0.07f;
            LR2FramePresenter.SetTestMouse(degreesPerSecond / Mathf.Max(1e-4f, per));
        }

        /// <summary>The direction with the longest free way ahead.</summary>
        private static float OpenYaw(Vector3 at, float fallback)
        {
            float best = fallback, far = 0f;
            for (int i = 0; i < 24; i++)
            {
                float yaw = i * 15f;
                float free = Physics.SphereCast(at + Vector3.up * 1.1f, 0.35f, Quaternion.Euler(0f, yaw, 0f) * Vector3.forward, out var hit, 60f, ~0, QueryTriggerInteraction.Ignore) ? hit.distance : 60f;
                if (free > far) { far = free; best = yaw; }
            }
            return best;
        }
    }
}
