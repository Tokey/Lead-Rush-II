using System;
using System.Collections;
using System.IO;
using LR2.Combat;
using LR2.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    /// <summary>
    /// B331 stage 3 check: with <c>-lr2HudShots</c> (usually with -lr2AimBench -lr2BenchScene X and a window size), once
    /// a map is playing this saves the whole screen and a close crop of the minimap in four settings: heading up at
    /// 40 m, north up at 40 m, wide 55 m and close 30 m. The yaw of the watched soldier goes in the file name, so the
    /// turn of the map and the arrow can be checked by eye. PNGs go to &lt;-lr2OutDir&gt;/hudshots; the game then quits.
    /// </summary>
    public class HudShots : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (!LR2Edition.Research || Array.IndexOf(Environment.GetCommandLineArgs(), "-lr2HudShots") < 0 || FindAnyObjectByType<HudShots>() != null) return;
            var go = new GameObject("[LR2 HudShots]");
            DontDestroyOnLoad(go);
            go.AddComponent<HudShots>();
        }

        private IEnumerator Start()
        {
            var args = Environment.GetCommandLineArgs();
            string outDir = "Logs/LR2_Media";
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == "-lr2OutDir") outDir = args[i + 1];
            string dir = Path.Combine(outDir, "hudshots");
            Directory.CreateDirectory(dir);

            float give = Time.realtimeSinceStartup + 120f;
            while (Time.realtimeSinceStartup < give)
            {
                var mm = LR2.Game.MatchManager.Instance;
                if (mm != null && mm.State == MatchState.Playing && !SceneManager.GetActiveScene().name.Contains("Menu")) break;
                yield return null;
            }
            yield return new WaitForSecondsRealtime(12f); // let the bots spread out and start shooting

            string scene = SceneManager.GetActiveScene().name;
            var hud = FindAnyObjectByType<LR2.UI.HUDController>();
            int zoom0 = LR2Settings.MinimapZoom;
            bool north0 = LR2Settings.MinimapNorthUp;
            var shots = new (string label, bool north, int zoom)[]
            {
                ("headingup_40m", false, 1), ("northup_40m", true, 1), ("headingup_55m", false, 2), ("headingup_30m", false, 0),
            };
            foreach (var s in shots)
            {
                LR2Settings.MinimapNorthUp = s.north;
                LR2Settings.MinimapZoom = s.zoom;
                PlaceExampleMarks(hud);
                yield return null;
                yield return null;
                yield return new WaitForEndOfFrame();
                var tex = ScreenCapture.CaptureScreenshotAsTexture();
                if (tex == null) continue;
                float yaw = hud != null && hud.QaMinimapAngles(out _, out _, out float y) ? y : float.NaN;
                string stem = $"{scene}_{tex.width}x{tex.height}_{s.label}_yaw{yaw:0}";
                File.WriteAllBytes(Path.Combine(dir, stem + ".png"), tex.EncodeToPNG());
                var rect = hud != null ? hud.MinimapRect : null;
                if (rect != null)
                {
                    // an overlay canvas: world corners are screen pixels
                    var c = new Vector3[4];
                    rect.GetWorldCorners(c);
                    int pad = Mathf.RoundToInt(tex.height * 0.02f);
                    int x0 = Mathf.Clamp(Mathf.FloorToInt(c[0].x) - pad, 0, tex.width - 1);
                    int y0 = Mathf.Clamp(Mathf.FloorToInt(c[0].y) - pad, 0, tex.height - 1);
                    int x1 = Mathf.Clamp(Mathf.CeilToInt(c[2].x) + pad, x0 + 1, tex.width);
                    int y1 = Mathf.Clamp(Mathf.CeilToInt(c[2].y) + pad, y0 + 1, tex.height);
                    var crop = new Texture2D(x1 - x0, y1 - y0, TextureFormat.RGB24, false);
                    crop.SetPixels(tex.GetPixels(x0, y0, x1 - x0, y1 - y0));
                    crop.Apply();
                    File.WriteAllBytes(Path.Combine(dir, stem + "_map.png"), crop.EncodeToPNG());
                    Destroy(crop);
                }
                Destroy(tex);
                Debug.Log($"[LR2] HudShots: {stem}");
            }
            LR2Settings.MinimapZoom = zoom0;
            LR2Settings.MinimapNorthUp = north0;

            // B331 stage 4: the full map held open, as [M] does, over the same marks
            if (hud != null)
            {
                PlaceExampleMarks(hud);
                hud.QaShowFullMap(true);
                yield return new WaitForSecondsRealtime(0.3f);
                yield return new WaitForEndOfFrame();
                var full = ScreenCapture.CaptureScreenshotAsTexture();
                if (full != null)
                {
                    float yaw = hud.QaMinimapAngles(out _, out _, out float y) ? y : float.NaN;
                    string stem = $"{scene}_{full.width}x{full.height}_fullmap_yaw{yaw:0}";
                    File.WriteAllBytes(Path.Combine(dir, stem + ".png"), full.EncodeToPNG());
                    Destroy(full);
                    Debug.Log($"[LR2] HudShots: {stem} open={hud.IsFullMapOpen}");
                }
                hud.QaShowFullMap(false);
            }
            yield return new WaitForSecondsRealtime(0.5f);
            Application.Quit();
        }

        /// <summary>
        /// One of each detection mark from a real enemy, at set places round the watched soldier (fire 14 m ahead and
        /// to the right, a sighting 22 m to the left, the killer 30 m behind, and a second fire 90 m off on the rim),
        /// so every shape is in the picture even when nobody fired in the seconds before it.
        /// </summary>
        private static void PlaceExampleMarks(LR2.UI.HUDController hud)
        {
            var me = LR2.Combat.Combatant.FindLocalPlayer();
            if (hud == null || me == null) return;
            LR2.Combat.Combatant a = null, b = null;
            foreach (var c in LR2.Combat.Combatant.All)
            {
                if (c == null || c == me || !c.IsAlive || c.Team == TeamId.Hostile || !TeamUtil.AreHostile(me, c)) continue;
                if (a == null) a = c; else if (b == null) { b = c; break; }
            }
            if (a == null) return;
            Vector3 f = Vector3.ProjectOnPlane(me.transform.forward, Vector3.up).normalized;
            if (f.sqrMagnitude < 0.01f) f = Vector3.forward;
            Vector3 r = Vector3.Cross(Vector3.up, f);
            Vector3 p = me.Position;
            hud.QaClearDetectionMarks();
            hud.QaAddMark(a, LR2.UI.HUDController.DetectionMarkKind.Shot, p + f * 14f + r * 6f);
            hud.QaAddMark(a, LR2.UI.HUDController.DetectionMarkKind.Spotted, p - r * 22f + f * 4f);
            hud.QaAddMark(a, LR2.UI.HUDController.DetectionMarkKind.Revenge, p - f * 30f);
            if (b != null) hud.QaAddMark(b, LR2.UI.HUDController.DetectionMarkKind.Shot, p + r * 90f);
        }
    }
}
