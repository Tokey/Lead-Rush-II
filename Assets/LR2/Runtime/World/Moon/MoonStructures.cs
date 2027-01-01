using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using Unity.AI.Navigation;
using UnityEngine;

namespace LR2.World.Moon
{
    /// <summary>The buildings of Selena Base: three domes, two corridors, two airlocks, the hangar; air volumes and the outer clip.</summary>
    public static class MoonStructures
    {
        public static readonly List<MoonDomeBreach> Domes = new List<MoonDomeBreach>(3);

        public static void Build(MoonContext c)
        {
            Domes.Clear();
            var home = MoonContext.Child(c.Structures, "Colony");
            var s = new MoonShape();
            var air = BuildAirVolumes(c);
            LR2AirVolume Air(string n) => air.TryGetValue(n, out var a) ? a : null;

            MoonDomes.Build(c, home, s, "Dome_Atrium", MoonPlan.AtriumCenter, MoonPlan.AtriumRadius, MoonPlan.AtriumApex, true,
                new[] { 0f, 55f, 115.4f, 180f, 235f, 295.4f }, Air("Air_Atrium"));
            MoonDomes.Build(c, home, s, "Dome_A_Hab", MoonPlan.DomeACenter, MoonPlan.SmallDomeRadius, MoonPlan.SmallDomeApex, false,
                new[] { 0f, 100f, 180f, 295.4f }, Air("Air_DomeA"));
            MoonDomes.Build(c, home, s, "Dome_B_Cmd", MoonPlan.DomeBCenter, MoonPlan.SmallDomeRadius, MoonPlan.SmallDomeApex, false,
                new[] { 0f, 115.4f, 180f, 270f }, Air("Air_DomeB"));

            MoonInteriors.Corridor(c, home, s, "Corridor_N", new Vector3(-4.40f, 0f, 9.26f), new Vector3(-6.91f, 0f, 14.50f));
            MoonInteriors.Corridor(c, home, s, "Corridor_S", new Vector3(4.40f, 0f, -9.26f), new Vector3(6.91f, 0f, -14.50f));
            MoonInteriors.Airlock(c, home, s, "Airlock_W", new Vector3(-13.2f, 0f, 0f), 1);
            MoonInteriors.Airlock(c, home, s, "Airlock_E", new Vector3(14.2f, 0f, 0f), 2);
            MoonInteriors.Atrium(c, home, s);
            MoonInteriors.HabDome(c, home, s);
            MoonInteriors.CommandDome(c, home, s);
            MoonGreenhouse.Build(c, home, s);
            MoonHangar.Build(c, home, s);
            BuildPlayerClip(c);

            s.FlushTo(c, -1);
        }

        /// <summary>Nobody stands on this roof: a clip from the roof top upward, left out of the NavMesh.</summary>
        internal static void RoofClip(MoonContext c, Vector3 roofTop, Vector3 size, Quaternion rot)
        {
            var go = new GameObject("Clip_Roof");
            go.transform.SetParent(MoonContext.Child(c.Structures, "RoofClip"), false);
            go.transform.SetPositionAndRotation(roofTop + Vector3.up * (size.y * 0.5f), rot);
            go.layer = LR2Layers.PlayerClip;
            go.AddComponent<BoxCollider>().size = size;
            go.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
        }

        private static Dictionary<string, LR2AirVolume> BuildAirVolumes(MoonContext c)
        {
            var dict = new Dictionary<string, LR2AirVolume>(MoonPlan.AirVolumes.Length);
            var home = MoonContext.Child(c.Gameplay, "AirVolumes");
            foreach (var a in MoonPlan.AirVolumes)
            {
                // inactive until set up, and no collider: it neither blocks players nor bullets
                var go = new GameObject(a.name);
                go.SetActive(false);
                go.transform.SetParent(home, false);
                go.transform.position = a.center;
                var av = go.AddComponent<LR2AirVolume>();
                av.center = Vector3.zero;
                av.size = a.size;
                av.transitionMargin = a.margin;
                av.airDensity = 1f;
                av.soundFactor = 1f;
                av.breathable = true;
                av.pressureKpa = a.pressureKpa;
                av.temperatureC = a.tempC;
                av.pressurized = true;
                av.cycleSeconds = a.cycleSeconds;
                av.round = a.round;
                go.transform.rotation = Quaternion.Euler(0f, a.yaw, 0f);
                go.SetActive(true);
                dict[a.name] = av;
            }
            return dict;
        }

        private static void BuildPlayerClip(MoonContext c)
        {
            var home = MoonContext.Child(c.Structures, "PlayerClip");
            void Wall(Vector3 at, Vector3 size, bool noNav)
            {
                var go = new GameObject("Clip");
                go.transform.SetParent(home, false);
                go.transform.localPosition = at;
                go.layer = LR2Layers.PlayerClip;
                go.AddComponent<BoxCollider>().size = size;
                if (noNav) go.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
            }
            float x = MoonPlan.HalfX, z = MoonPlan.HalfZ, h = MoonPlan.ClipHigh - MoonPlan.ClipLow, y = (MoonPlan.ClipHigh + MoonPlan.ClipLow) * 0.5f;
            Wall(new Vector3(-x - 0.25f, y, 0f), new Vector3(0.5f, h, z * 2f + 2f), false);
            Wall(new Vector3(x + 0.25f, y, 0f), new Vector3(0.5f, h, z * 2f + 2f), false);
            Wall(new Vector3(0f, y, -z - 0.25f), new Vector3(x * 2f + 2f, h, 0.5f), false);
            Wall(new Vector3(0f, y, z + 0.25f), new Vector3(x * 2f + 2f, h, 0.5f), false);
            Wall(new Vector3(0f, MoonPlan.ClipHigh + 0.25f, 0f), new Vector3(x * 2f + 2f, 0.5f, z * 2f + 2f), true);
        }
    }
}
