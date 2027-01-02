using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using LR2.Characters;
using LR2.Combat;
using LR2.Game;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    public partial class LR2QABotRunner
    {
        /// <summary><c>-lr2QaViews ["name:x,y,z,yaw,pitch;..."]</c> with <c>-lr2QaFrames</c>: frame time of fixed views, so that two builds
        /// compare. The other soldiers and drones are taken away (with <c>-lr2QaViewSoldiers</c> four soldiers stand in each view instead). Each view: 4 s to settle, 8 s measured (<c>-lr2QaViewSecs</c>), a FRAMES line and a
        /// picture <c>view_name.png</c>. Without a list, the views of the map below.</summary>
        private IEnumerator AuditViewFrames(SoldierController player, string outDir)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            if (player.Health != null) { player.Health.MaxHealth = 1e7f; player.Health.Heal(1e7f); }
            string map = LR2.World.City.LR2City.Key(SceneManager.GetActiveScene());
            var marks = new StringBuilder($"[LR2] QA VIEWS {map}: player {player.transform.position.ToString("F1")}");
            foreach (var s in SpawnPoint.All) marks.Append($" | spawn {s.transform.position.ToString("F1")} {s.transform.eulerAngles.y:F0}");
            foreach (var f in FlagAnchor.All) marks.Append($" | flag {f.transform.position.ToString("F1")}");
            Debug.Log(marks.ToString());
            var posed = new List<SoldierController>();
            bool withSoldiers = LR2.Core.LR2RunFlags.HasFlag("-lr2QaViewSoldiers");
            foreach (var c in FindObjectsByType<Combatant>())
            {
                if (c == null || c.IsLocalPlayer) continue;
                if (withSoldiers && posed.Count < 4 && c.TryGetComponent<SoldierController>(out var s))
                {
                    if (c.TryGetComponent<AI.BotController>(out var bot)) bot.enabled = false;
                    if (s.Health != null) { s.Health.MaxHealth = 1e7f; s.Health.Heal(1e7f); }
                    posed.Add(s);
                }
                else c.gameObject.SetActive(false);
            }
            string list = LR2.Core.LR2RunFlags.Text("-lr2QaViews", "");
            if (list.Length == 0 || list[0] == '-')
                list = map == "LR2_Foundry" ? ViewsFoundry : map == "LR2_Deadsector" ? ViewsDeadsector
                    : map == "LR2_Saltworks" ? ViewsSaltworks : map == LR2.World.City.CityPlan.SceneName ? ViewsManhattan : map == LR2.World.Mars.MarsPlan.SceneName ? ViewsMars : map == LR2.World.Moon.MoonPlan.SceneName ? ViewsMoon
                    : map == LR2.World.Jungle.JunglePlan.SceneName ? ViewsJungle : map == LR2.World.Desert.DesertPlan.SceneName ? ViewsDesert : ViewsTestRange;
            float settle = 4f, measure = 8f;
            var secs = LR2.Core.LR2RunFlags.Text("-lr2QaViewSecs", "4,8").Split(',');
            if (secs.Length == 2) { settle = float.Parse(secs[0], inv); measure = float.Parse(secs[1], inv); }
            var times = new List<float>(4096);
            yield return new WaitForSeconds(5f);     // the dressing of the map is made over the first frames
            float next = Time.time;
            foreach (var view in list.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] parts = view.Split(':');
                var n5 = parts[1].Split(',');
                var at = new Vector3(float.Parse(n5[0], inv), float.Parse(n5[1], inv), float.Parse(n5[2], inv));
                float yaw = float.Parse(n5[3], inv), pitch = float.Parse(n5[4], inv);
                foreach (var drone in FindObjectsByType<OrbDrone>()) drone.gameObject.SetActive(false);
                player.Teleport(at, yaw);
                _cmd = new SoldierInput { absoluteLook = true, aimYaw = yaw, aimPitch = pitch };
                Pose(posed, at, yaw);
                yield return new WaitForSeconds(settle);
                times.Clear();
                float began = Time.time;
                while (Time.time - began < measure)
                {
                    times.Add(Time.unscaledDeltaTime);
                    if (times.Count % 120 == 0) foreach (var drone in FindObjectsByType<OrbDrone>()) drone.gameObject.SetActive(false);
                    yield return null;
                }
                times.Sort();
                int n = times.Count, worst = Mathf.Max(1, n / 100);
                float sum = 0f, all = 0f;
                for (int k = 0; k < n; k++) { all += times[k]; if (k >= n - worst) sum += times[k]; }
                ScreenCapture.CaptureScreenshot(Path.Combine(outDir, $"view_{parts[0]}.png"));
                _report.AppendLine($"  FRAMES {parts[0]}: {Screen.width}x{Screen.height} n={n} median={times[n / 2] * 1000f:0.00}ms worst1%={sum / worst * 1000f:0.00}ms mean={all / n * 1000f:0.00}ms at={player.transform.position.ToString("F1")} t={Time.timeSinceLevelLoad:F0}");
                Debug.Log($"[LR2] QA VIEW {map} {parts[0]} median {times[n / 2] * 1000f:0.00} ms");
                // every view starts at the same moment in every build
                next += settle + measure + 2f;
                while (Time.time < next) yield return null;
            }
        }

        // soldiers on walkable ground ahead of a view, turned different ways
        private static void Pose(List<SoldierController> posed, Vector3 at, float yaw)
        {
            var turn = Quaternion.Euler(0f, yaw, 0f);
            var places = new[] { new Vector3(-1.3f, 0f, 4.5f), new Vector3(1.6f, 0f, 6.5f), new Vector3(-2.5f, 0f, 9f), new Vector3(2.2f, 0f, 12f) };
            var turns = new[] { 160f, 245f, 20f, 115f };
            for (int i = 0; i < posed.Count; i++)
            {
                Vector3 want = at + turn * places[i];
                if (UnityEngine.AI.NavMesh.SamplePosition(want, out var hit, 3f, UnityEngine.AI.NavMesh.AllAreas)) want = hit.position;
                posed[i].Teleport(want + Vector3.up * 0.1f, yaw + turns[i]);
            }
        }

        private const string ViewsFoundry = "town:18.0,3.1,0.0,90,0;yard:-26.5,0.2,-9.0,0,0;room:0.0,0.1,-17.5,90,0;big:26.5,0.2,9.0,270,0";
        private const string ViewsDeadsector = "town:0.0,0.1,0.0,180,0;yard:-28.0,0.2,0.0,180,0;room:15.5,0.2,-15.5,90,0;big:0.0,0.2,-28.0,90,0";
        private const string ViewsSaltworks = "town:28.6,0.4,8.0,0,0;yard:12.5,0.1,0.0,180,0;room:0.0,0.2,-17.0,90,0;big:-12.5,0.4,2.0,0,0";
        // B426: town = the avenue from the south, yard = the yard of C1 with its stair, room = floor 2 of C1, big = the crossing up at the tower
        private const string ViewsManhattan = "town:4.5,0.1,-42.0,0,-6;yard:-37.0,0.2,-22.0,0,0;room:-17.1,5.05,-17.1,58,2;big:8.0,0.1,3.5,317,-26";
        // B431: Jungle fixed views (bridge, temple courtyard, airstrip long lane, plane wreck)
        private const string ViewsJungle = "town:-10.0,2.6,0.0,90,-4;yard:-26.5,1.4,-6.0,0,-5;room:26.5,0.5,-30.0,0,0;big:16.0,0.5,8.0,125,-8";
        // B432: Desert fixed views (market street, wadi underpass, oil road long lane, water tower & culvert)
        private const string ViewsDesert = "town:-24.0,0.4,-14.0,0,-2;yard:-2.0,-2.0,-16.0,0,4;room:26.0,0.4,-32.0,0,-2;big:-8.0,0.6,12.0,130,-6";
        // B433: town = pit looking at drill rig & lander, yard = east haul road, room = greenhouse interior, big = lander crater
        private const string ViewsMars = "town:-6.0,1.2,-28.0,12,-4;yard:18.0,1.0,-32.0,0,-2;room:-26.0,0.8,-9.0,0,0;big:-9.0,0.5,6.0,32,-8";
        // B434: town = west mare looking at domes & Earth, yard = rim haul track, room = atrium interior, big = hangar shuttle
        private const string ViewsMoon = "town:-32.0,1.2,-24.0,38,-6;yard:-33.0,1.0,-32.0,0,-2;room:-6.0,0.2,-6.0,45,-6;big:22.0,0.2,-12.0,22,-4";
        private const string ViewsTestRange = "town:-18.0,1.7,0.0,180,0;yard:16.0,0.2,-24.5,90,0;room:-16.0,0.2,24.5,0,0;big:-16.0,0.2,-24.5,270,0";
    }
}
