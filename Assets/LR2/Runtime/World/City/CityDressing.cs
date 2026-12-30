using LR2.Core;
using UnityEngine;

namespace LR2.World.City
{
    /// <summary>Lane C: wrecks, rubble, barriers, signs, screens, drones, fires, smoke, lamps, sheet walls. For the eye: what stops feet and rounds is
    /// in <see cref="CityPlan"/>.</summary>
    public static partial class CityDressing
    {
        public static void Build(CityContext c)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var times = new System.Text.StringBuilder();
            var home = CityContext.Child(c.Props, "Dressing");
            var k = new DressKit(c, "start");
            void Part(string name, System.Action<CityContext, DressKit> what)
            {
                k.Rnd = c.Rng("dress " + name);
                k.Small = false;
                double was = clock.Elapsed.TotalMilliseconds;
                try { what(c, k); }
                catch (System.Exception e) { Debug.LogError("[LR2] CITY dressing, " + name + ": " + e); }
                times.Append($" {name} {clock.Elapsed.TotalMilliseconds - was:F0}");
            }
            Part("vehicles", Vehicles);
            Part("barriers", Barriers);
            Part("street", Street);
            Part("marks", Marks);
            Part("ruins", Ruins);
            Part("soot", FireSoot);
            Part("litter", Litter);
            Part("screens", (x, d) => ScreenWalls(x, d));
            double drawn = clock.Elapsed.TotalMilliseconds;
            foreach (DressMat d in System.Enum.GetValues(typeof(DressMat))) if (d != DressMat.Count) DressSkins.Get(d);
            times.Append($" | pictures {clock.Elapsed.TotalMilliseconds - drawn:F0}");
            k.Finish(home);
            int tri = k.Triangles, rends = k.Renderers;
            CityFires.Save(home);
            var loose = CityContext.Child(home, "Loose");
            Lamps(c, home);
            var m = new DressKit(c, "loose");
            Movable(c, m, loose);
            home.gameObject.AddComponent<CityDressingLife>();
            if (LR2RunFlags.HasFlag("-lr2CityCheck")) CheckPosts();
            Debug.Log($"[LR2] CITY dressing: {tri + m.Triangles} triangles, {rends + m.Renderers} renderers of its own, {clock.ElapsedMilliseconds} ms ({times.ToString().Trim()}), {DressSkins.Weight()}");
        }

        /// <summary>Puts the kit at a place of the south half, or at its turn in the north one.</summary>
        private static void Spot(DressKit k, int half, float x, float y, float z, float yaw = 0f, float pitch = 0f, float roll = 0f)
        {
            if (half == 0) k.Place(new Vector3(x, y, z), yaw, pitch, roll);
            else k.Place(new Vector3(-x, y, -z), yaw + 180f, pitch, roll);
        }

        internal const float StreetCandela = 550000f, StationCandela = 30000f;      // by day; more in the dark, CityDressingLife.Darkness

        /// <summary>The real lights that always burn: the lanterns of the streets that still work, and the tubes of the station. No shadows.</summary>
        private static void Lamps(CityContext c, Transform home)
        {
            // includeForRayTracing stays on: HDRP drops a light without it altogether while ray tracing is on
            var root = CityContext.Child(home, "Lamps");
            Light One(string name, Vector3 at, LightType type, Color colour, float candela, float range)
            {
                var go = new GameObject(name); go.SetActive(false); go.transform.SetParent(root, false); go.transform.position = at;
                var l = go.AddComponent<Light>(); l.type = type; l.color = colour; l.range = range; l.shadows = LightShadows.None;
                var hd = go.AddComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>(); hd.fadeDistance = 70f; hd.volumetricDimmer = 0.03f; hd.volumetricFadeDistance = 45f;
                l.lightUnit = UnityEngine.Rendering.LightUnit.Candela; l.intensity = candela;       // after its HDRP part, which sets them anew
                go.SetActive(true); return l;
            }
            foreach (var p in Lanterns())
            {
                if (!p.lit) continue;
                var l = One("StreetLight", p.at + Vector3.up * (LampHigh - 0.05f) + p.over * (LampReach + 0.32f), LightType.Spot, LampLight(p.cold), StreetCandela, 14f);
                l.spotAngle = 128f; l.innerSpotAngle = 60f; l.transform.rotation = Quaternion.LookRotation(Vector3.down + p.over * 0.12f, p.over);
            }
            // every second tube of the station still works; between them it is dark
            for (int i = 0; i < CityPlan.StationLamps.Length; i += 2) One("StationLight", CityPlan.StationLamps[i] + Vector3.down * 0.45f, LightType.Point, new Color(0.88f, 1f, 0.90f), StationCandela, 14f);
            foreach (var p in CityArchitecture.RoomLamps) One("RoomLight", p.at, LightType.Point, p.colour, p.candela, p.range);
        }

        private static void CheckPosts()
        {
            foreach (var p in Posts())
                foreach (var list in new[] { CityPlan.Solids, CityPlan.Sheets })
                    foreach (var b in list)
                    {
                        if (b.max.y < p.centre.y - p.size.y * 0.5f + 0.05f || b.min.y > p.centre.y + p.size.y * 0.5f) continue;
                        Vector3 d = p.centre - b.Centre, r = (p.size + b.Size) * 0.5f;
                        if (Mathf.Abs(d.x) < r.x && Mathf.Abs(d.z) < r.z) Debug.LogWarning($"[LR2] CITY dressing: {p.name} at {p.centre} stands in {b.name}");
                    }
        }

        // ------------------------------------------------------------------------------------------------ vehicles

        private static void Vehicles(CityContext c, DressKit k)
        {
            for (int h = 0; h < 2; h++)
            {
                Spot(k, h, -1f, 0f, -25.7f, 180f); DressCars.Bus(k, h == 0, 5 + h);
                Spot(k, h, -9.5f, 0f, -38.35f, h == 0 ? 180f : 0f); DressCars.Truck(k, h == 0 ? DressMat.White : DressMat.Olive, h == 1, 11 + h);
                Spot(k, h, -36.5f, 0.15f, -7.7f, 0f); DressCars.Car(k, DressCars.Kind.Van, new DressCars.State { Seed = 21 + h, Paint = h == 0 ? DressMat.Dark : DressMat.White, Nose = 0.12f, Holes = 34, Flat = new[] { 1, 0, 0, 1 }, Low = 0.03f });
                Spot(k, h, -25.7f, 0.15f, 7f, 180f); DressCars.Car(k, DressCars.Kind.Van, new DressCars.State { Seed = 23 + h, Burnt = h == 0, Paint = DressMat.White, Sag = h == 0 ? 0.12f : 0f, Low = h == 0 ? 0.10f : 0f, Holes = 24 });
                Spot(k, h, -6.65f, 0f, -18f, h == 0 ? -90f : 90f); DressCars.Car(k, DressCars.Kind.Cab, new DressCars.State { Seed = 31 + h, TaxiSign = true, Nose = 0.28f, HoodUp = h == 0, Out = 0.35f, Holes = 30, Flat = new[] { 1, 0, 1, 0 }, Low = 0.02f });
                Spot(k, h, 6.95f, 0f, -38.2f, h == 0 ? 90f : -90f); DressCars.Car(k, DressCars.Kind.Cab, new DressCars.State { Seed = 33 + h, Burnt = h == 1, TaxiSign = h == 0, TailIn = 0.2f, Sag = h == 1 ? 0.15f : 0f, Low = h == 1 ? 0.10f : 0f, HoodGone = h == 1, Holes = 26, Flat = new[] { 0, 0, 1, 1 } });
            }
            for (int h = 0; h < 2; h++)
            {
                Spot(k, h, 7.75f, 0f, -4f, h == 0 ? 180f : 0f); DressCars.Car(k, DressCars.Kind.Cab, new DressCars.State { Seed = 35 + h, TaxiSign = true, Burnt = h == 1, Nose = 0.2f, TailIn = 0.1f, Sag = h == 1 ? 0.12f : 0f, Low = h == 1 ? 0.09f : 0.02f, Holes = 28, Flat = new[] { 0, 1, 1, 0 } });
                Spot(k, h, -26.5f, 5f, 1.4f, 180f); DressCars.Car(k, DressCars.Kind.Van, new DressCars.State { Seed = 25 + h, Burnt = h == 1, Paint = DressMat.Olive, Sag = h == 1 ? 0.1f : 0f, Low = h == 1 ? 0.1f : 0.02f, Holes = 30, Flat = new[] { 0, 1, 0, 1 } });
            }
            // beyond the end walls: seen from windows, from the deck and down the avenue
            void Far(float x, float z, float yaw, DressCars.Kind kind, bool burnt, DressMat paint)
            {
                k.Place(new Vector3(x, 0f, z), yaw + k.R(-14f, 14f));
                DressCars.Car(k, kind, new DressCars.State { Seed = k.I(9999), Burnt = burnt, Paint = paint, TaxiSign = paint == DressMat.Cab && !burnt, Sag = burnt ? 0.12f : 0f, Low = burnt ? 0.1f : 0.01f, Nose = k.R(0f, 0.35f), Holes = 0 }, true);
            }
            for (int s = -1; s <= 1; s += 2)
            {
                for (int i = 0; i < 9; i++)
                {
                    float z = s * (76f + i * 6.4f + k.R(-1f, 1f)), x = -7.2f + (i * 2 + (s > 0 ? 1 : 0)) % 5 * 3.5f;
                    int what = k.I(5); bool burnt = k.Chance(0.5f);
                    Far(x, z, k.Chance(0.2f) ? 20f : -90f, what < 2 ? DressCars.Kind.Cab : what == 2 ? DressCars.Kind.Sedan : what == 3 ? DressCars.Kind.Suv : DressCars.Kind.Van, burnt, what < 2 ? DressMat.Cab : k.Chance(0.5f) ? DressMat.Dark : DressMat.White);
                }
                for (int i = 0; i < 5; i++) Far(s * (72f + i * 8f), k.R(-3.2f, 3.2f), 0f, i % 2 == 0 ? DressCars.Kind.Sedan : DressCars.Kind.Cab, k.Chance(0.5f), i % 2 == 0 ? DressMat.Dark : DressMat.Cab);
            }
            k.Place(new Vector3(-5.2f, 0f, 84f), -78f); DressCars.Bus(k, true, 77);
            k.Place(new Vector3(4.6f, 0f, -92f), 104f); DressCars.Truck(k, DressMat.Olive, true, 78);
        }
    }
}
