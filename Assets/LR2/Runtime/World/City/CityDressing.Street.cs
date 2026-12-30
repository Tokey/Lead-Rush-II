using System.Collections.Generic;
using UnityEngine;

namespace LR2.World.City
{
    public static partial class CityDressing
    {
        private static void Street(CityContext c, DressKit k)
        {
            int n = 0;
            foreach (var l in Lanterns()) { k.Place(l.at, Quaternion.LookRotation(l.over).eulerAngles.y, 0f, l.tilt); LampPost(k, l.lit, l.torn); }
            // down the avenue, beyond the walls
            for (int i = 0; i < 7; i++)
                foreach (float s in new[] { -1f, 1f })
                    foreach (float x in new[] { -9.6f, 9.6f }) { if (k.Chance(0.25f)) continue; k.Place(new Vector3(x, 0.15f, s * (60f + i * 15f)), x > 0f ? -90f : 90f, k.Chance(0.2f) ? k.R(5f, 24f) : 0f); LampPost(k, false, false); }
            n = 0;
            foreach (var p in Both(Signals)) { k.Place(p, p.x > 0f ? -90f : 90f); Signal(k, p, n++); }
            n = 0;
            foreach (var p in Both(Hydrants)) { k.Place(p, k.R(-20f, 20f) + (p.z > 0f ? 180f : 0f), n == 0 ? 9f : 0f); Hydrant(k); n++; }
            foreach (var p in Both(Stacks)) { k.Place(p, k.R(0f, 360f)); Stack(k); }
            foreach (var p in Both(Barrels)) { k.Place(p, k.R(0f, 360f)); Barrel(k, true); }
            for (int h = 0; h < 2; h++)
            {
                Shed(k, h);
                Spot(k, h, -16.15f, 0.15f, -6.7f); Kiosk(k);
                Spot(k, h, 33f, 0.15f, -25f); Crane(k, h);
                Spot(k, h, 38.5f, 0.15f, -26f, 180f); Generator(k, 5f, 2f, 2.5f, h == 0 ? DressMat.Olive : DressMat.White);
                Spot(k, h, 17.5f, 0.15f, -35.2f, 0f); Generator(k, 4f, 1.6f, 2.5f, DressMat.Olive);
                Spot(k, h, -16.7f, 0.15f, -30.8f, 90f); Skip(k, 4.4f, 1.8f, 2.2f, DressMat.Dark);
                Spot(k, h, 21.4f, 0.15f, -31.3f, 90f); Skip(k, 4.6f, 2f, 2.2f, DressMat.Cab);
                Clutter(k, h); Yards(k, h);
            }
            Cables(k);
            // the tubes of the station: a trough on two rods, two tubes; every third one hangs by one end
            n = 0;
            foreach (var p in CityPlan.StationLamps)
            {
                float down = n % 3 == 1 ? 16f : 0f; k.Place(p, Mathf.Abs(p.x) < 1f ? 0f : 90f, 0f, down); n++;
                k.Mat(CityMat.Tin); k.Box(new Vector3(0f, 0.05f, 0f), new Vector3(1.5f, 0.07f, 0.24f), 0.015f); k.Mat(CityMat.MetalDark); foreach (float x in new[] { -0.6f, 0.6f }) k.Tube(0.008f, 4, new Vector3(x, 0.08f, 0f), new Vector3(x, 0.72f, 0f));
                k.Mat(DressMat.Lamp); foreach (float z in new[] { -0.06f, 0.06f }) { if (n % 2 == 0) k.Mat(DressMat.Pane); k.Tube(0.016f, 6, new Vector3(-0.7f, -0.005f, z), new Vector3(0.7f, -0.005f, z)); }
            }
        }

        // z of the place looks over the road
        private static void LampPost(DressKit k, bool lit, bool torn)
        {
            k.Mat(CityMat.MetalDark);
            k.Lathe(Vector3.zero, Vector3.up, new[] { new Vector2(0.17f, 0f), new Vector2(0.17f, 0.05f), new Vector2(0.14f, 0.09f), new Vector2(0.13f, 0.75f), new Vector2(0.10f, 0.85f), new Vector2(0.095f, 0.9f), new Vector2(0.055f, LampHigh - 0.5f) }, 8);
            k.Mat(DressMat.Rubber); k.Box(new Vector3(0f, 0.42f, 0.135f), new Vector3(0.11f, 0.3f, 0.02f));
            k.Mat(CityMat.MetalDark);
            var arm = new List<Vector3>();
            for (int i = 0; i <= 8; i++) { float u = i / 8f; arm.Add(new Vector3(0f, LampHigh - 0.6f + 0.72f * Mathf.Sin(u * 1.5f), LampReach * u)); }
            if (torn) { for (int i = 5; i <= 8; i++) arm[i] += new Vector3(0.1f * (i - 4), -0.13f * (i - 4) * (i - 4), -0.05f * (i - 4)); }
            k.Tube(arm, 0.036f, 6, false); k.Tube(0.02f, 5, new Vector3(0f, LampHigh - 1.4f, 0.05f), new Vector3(0f, LampHigh - 0.15f, LampReach * 0.42f));
            Vector3 head = arm[8]; Quaternion q = torn ? Quaternion.Euler(70f, 10f, 0f) : Quaternion.Euler(4f, 0f, 0f);
            k.Box(head + q * new Vector3(0f, 0f, 0.27f), new Vector3(0.26f, 0.12f, 0.62f), q, 0.05f);
            k.Mat(lit && !torn ? DressMat.Lamp : DressMat.Pane); k.Box(head + q * new Vector3(0f, -0.065f, 0.32f), new Vector3(0.18f, 0.035f, 0.4f), q, 0.015f);
            // a banner of the agency, a sign
            if (k.Chance(0.4f)) { k.Picture(new Vector3(0.44f, 4.6f, 0f), new Vector2(0.75f, 1.05f), Quaternion.Euler(0f, 4f, 0f), k.Chance(0.5f) ? DressSheet.Sign.Quiet : DressSheet.Sign.Care); k.Picture(new Vector3(0.44f, 4.6f, -0.01f), new Vector2(0.75f, 1.05f), Quaternion.Euler(0f, 184f, 0f), DressSheet.Sign.Care); k.Mat(CityMat.MetalDark); foreach (float y in new[] { 4.05f, 5.15f }) k.Beam(new Vector3(0f, y, 0f), new Vector3(0.84f, y, 0f), 0.025f, 0.025f); }
        }

        /// <summary>A signal of the crossing with its arm over the avenue, the street names, a head for those on foot.</summary>
        private static void Signal(DressKit k, Vector3 at, int which)
        {
            k.Mat(CityMat.MetalDark);
            k.Lathe(Vector3.zero, Vector3.up, new[] { new Vector2(0.2f, 0f), new Vector2(0.2f, 0.06f), new Vector2(0.15f, 0.12f), new Vector2(0.14f, 0.8f), new Vector2(0.1f, 0.9f), new Vector2(0.075f, SignalHigh + 0.5f), new Vector2(0.0f, SignalHigh + 0.62f) }, 10);
            float drop = which == 1 ? 1.5f : 0f;        // one arm hangs
            Vector3 a = new Vector3(0f, SignalHigh, 0f), b = new Vector3(0f, SignalHigh + 0.25f - drop, SignalReach);
            k.Tube(0.04f, 6, a, Vector3.Lerp(a, b, 0.5f) + Vector3.up * (drop * 0.2f), b);
            k.Tube(0.012f, 4, new Vector3(0f, SignalHigh + 0.45f, 0f), Vector3.Lerp(a, b, 0.7f));
            void Head(Vector3 p, Quaternion q, int on, bool person)
            {
                int lamps = person ? 1 : 3; float hgt = person ? 0.40f : 1.02f, w = person ? 0.40f : 0.34f;
                if (person) k.Mat(DressMat.Rubber); else k.Mat(DressMat.Cab);
                k.Box(p, new Vector3(w, hgt, 0.2f), q, 0.03f);
                for (int i = 0; i < lamps; i++)
                    foreach (float s in person ? new[] { 1f } : new[] { 1f, -1f })
                    {
                        Vector3 o = q * Vector3.forward * s, l = p + q * new Vector3(0f, person ? 0f : 0.31f - i * 0.31f, 0f) + o * 0.102f;
                        k.Mat(i == on ? person || i == 0 ? DressMat.LampRed : DressMat.LampGreen : DressMat.Pane);
                        DressCars.Disc(k, l + o * 0.006f, q * Vector3.right, q * Vector3.up, o, 0.105f, 14);
                        k.Mat(DressMat.Rubber);
                        // the hood over the lens
                        Vector3 pr = default; for (int j = 0; j <= 8; j++) { float t = Mathf.Lerp(-0.4f, Mathf.PI + 0.4f, j / 8f); Vector3 r = l + (q * Vector3.right * Mathf.Cos(t) + q * Vector3.up * Mathf.Sin(t)) * 0.118f; if (j > 0) { Vector3 mid = (r + pr) * 0.5f - l; k.Quad(pr, r, r + o * 0.17f, pr + o * 0.17f, mid); k.Quad(pr, r, r + o * 0.17f, pr + o * 0.17f, -mid); } pr = r; }
                    }
            }
            int red = which % 4 == 2 ? -1 : 0;
            Head(b + new Vector3(0f, -0.62f, -0.1f), Quaternion.Euler(0f, 90f, which == 1 ? 14f : 3f), red, false);
            Head(Vector3.Lerp(a, b, 0.52f) + new Vector3(0f, -0.62f, 0f), Quaternion.Euler(0f, 90f, -4f), red, false);
            Head(new Vector3(0.24f, 2.6f, 0f), Quaternion.Euler(0f, 0f, 0f), which == 3 ? -1 : 0, true);
            void Name(Vector3 p, float yaw, Rect cell, Vector2 size) { k.Picture(p, size, Quaternion.Euler(0f, yaw, 0f), cell); k.Picture(p - Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * 0.012f, size, Quaternion.Euler(0f, yaw + 180f, 0f), cell); }
            Name(new Vector3(0.52f, 3.75f, 0f), 0f, DressSheet.Sign.CutterSt, new Vector2(0.86f, 0.2f));
            Name(new Vector3(0f, 3.98f, 0.52f), 90f, DressSheet.Sign.AlderAv, new Vector2(0.86f, 0.2f));
            Name(new Vector3(0f, 3.3f, 0.5f), 90f, DressSheet.Sign.OneWay, new Vector2(0.9f, 0.28f));
            // the box of the controller
            if (which % 2 == 0) { k.Mat(CityMat.MetalDark); k.Box(new Vector3(-0.2f, 1.5f, 0f), new Vector3(0.24f, 0.55f, 0.2f), 0.02f); }
        }

        private static void Hydrant(DressKit k)
        {
            k.Sign(DressSheet.Sign.ClothRed, 0.6f);
            k.Lathe(Vector3.zero, Vector3.up, new[] { new Vector2(0.17f, 0f), new Vector2(0.17f, 0.045f), new Vector2(0.115f, 0.06f), new Vector2(0.11f, 0.42f), new Vector2(0.145f, 0.44f), new Vector2(0.145f, 0.48f), new Vector2(0.125f, 0.50f), new Vector2(0.115f, 0.6f), new Vector2(0.075f, 0.68f), new Vector2(0.03f, 0.71f), new Vector2(0.03f, 0.77f), new Vector2(0f, 0.775f) }, 14);
            foreach (float s in new[] { -1f, 1f }) { k.Sign(DressSheet.Sign.ClothRed, 0.6f); k.Lathe(new Vector3(s * 0.09f, 0.40f, 0f), new Vector3(s, 0f, 0f), new[] { new Vector2(0.05f, 0f), new Vector2(0.05f, 0.05f), new Vector2(0.06f, 0.055f), new Vector2(0.06f, 0.085f), new Vector2(0.02f, 0.09f), new Vector2(0.02f, 0.115f), new Vector2(0f, 0.115f) }, 9); }
            k.Sign(DressSheet.Sign.Silver, 0.5f); k.Lathe(new Vector3(0f, 0.36f, 0.09f), Vector3.forward, new[] { new Vector2(0.068f, 0f), new Vector2(0.068f, 0.05f), new Vector2(0.08f, 0.055f), new Vector2(0.08f, 0.09f), new Vector2(0.022f, 0.095f), new Vector2(0.022f, 0.12f), new Vector2(0f, 0.12f) }, 10);
        }

        /// <summary>The orange and white chimney that lets the steam of a broken main out over the traffic.</summary>
        private static void Stack(DressKit k)
        {
            float y = 0.12f; int i = 0;
            k.Mat(DressMat.Rubber); k.Lathe(Vector3.zero, Vector3.up, new[] { new Vector2(0.42f, 0f), new Vector2(0.40f, 0.05f), new Vector2(0.3f, 0.09f), new Vector2(0.29f, 0.14f) }, 18);
            while (y < 2.3f)
            {
                k.Sign(i % 2 == 0 ? DressSheet.Sign.Orange : DressSheet.Sign.White, 1.2f);
                float h = 0.36f; k.Lathe(new Vector3(0f, y, 0f), Vector3.up, new[] { new Vector2(0.272f, 0f), new Vector2(0.272f, h - 0.012f), new Vector2(0.262f, h) }, 18);
                y += h; i++;
            }
            k.Mat(DressMat.Rubber); k.Lathe(new Vector3(0f, y, 0f), Vector3.up, new[] { new Vector2(0.255f, 0f), new Vector2(0.25f, -0.4f) }, 18);
            k.Picture(new Vector3(0f, 1.62f, 0.283f), new Vector2(0.36f, 0.56f), Quaternion.identity, DressSheet.Sign.Steam);
            // stays
            k.Mat(CityMat.MetalDark); for (int j = 0; j < 3; j++) { float a = j * 2.09f + 0.5f; k.Tube(0.01f, 3, new Vector3(Mathf.Cos(a) * 0.27f, 1.5f, Mathf.Sin(a) * 0.27f), new Vector3(Mathf.Cos(a) * 0.62f, 0.01f, Mathf.Sin(a) * 0.62f)); }
        }

        private static void Barrel(DressKit k, bool burning)
        {
            k.Mat(DressMat.Burnt);
            const float R = 0.285f;
            k.Lathe(Vector3.zero, Vector3.up, new[] { new Vector2(R, 0f), new Vector2(R + 0.008f, 0.012f), new Vector2(R, 0.03f), new Vector2(R, 0.27f), new Vector2(R + 0.012f, 0.29f), new Vector2(R, 0.31f), new Vector2(R, 0.56f), new Vector2(R + 0.012f, 0.58f), new Vector2(R, 0.60f), new Vector2(R, 0.85f), new Vector2(R + 0.01f, 0.87f), new Vector2(R - 0.004f, 0.88f), new Vector2(R - 0.012f, 0.86f) }, 20);
            k.Mat(DressMat.Rubber); k.Lathe(new Vector3(0f, 0.87f, 0f), Vector3.up, new[] { new Vector2(R - 0.012f, 0f), new Vector2(R - 0.012f, -0.18f), new Vector2(0f, -0.16f) }, 16);
            // punched holes with the fire behind them
            if (burning) k.Mat(DressMat.LampRed);
            for (int i = 0; i < 9; i++) { float a = i * 0.7f, y = 0.12f + (i % 2) * 0.09f; Vector3 o = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)); DressCars.Disc(k, o * (R + 0.004f) + Vector3.up * y, Vector3.Cross(o, Vector3.up), Vector3.up, o, 0.017f, 6); }
            for (int i = 0; i < 5; i++) { k.Sign(DressSheet.Sign.WoodDark, 0.5f); float a = k.R(0f, 6.28f); k.Beam(new Vector3(Mathf.Cos(a) * -0.14f, 0.68f, Mathf.Sin(a) * -0.14f), new Vector3(Mathf.Cos(a) * 0.24f, k.R(0.95f, 1.2f), Mathf.Sin(a) * 0.24f), 0.09f, 0.03f); }
        }

        /// <summary>The scaffold over the sidewalk that stands before every third house of the town.</summary>
        private static void Shed(DressKit k, int h)
        {
            Spot(k, h, -26f, 0.15f, -7.65f);
            const float X = 6f, Back = -1.2f, Front = 1.25f, Deck = 2.95f;
            k.Mat(CityMat.MetalDark);
            for (int i = 0; i < 6; i++)
            {
                float x = -X + i * 2.4f;
                foreach (float z in new[] { Front, Back }) { k.Tube(0.03f, 7, new Vector3(x, 0.02f, z), new Vector3(x, Deck, z)); k.Box(new Vector3(x, 0.012f, z), new Vector3(0.16f, 0.024f, 0.16f)); }
                k.Beam(new Vector3(x, Deck, Back - 0.05f), new Vector3(x, Deck, Front + 0.1f), 0.05f, 0.14f);
                if (i < 5 && i != 2) { k.Tube(0.02f, 5, new Vector3(x, 2.1f, Front + 0.035f), new Vector3(x + 1.2f, Deck - 0.05f, Front + 0.035f)); k.Tube(0.02f, 5, new Vector3(x + 2.4f, 2.1f, Front + 0.035f), new Vector3(x + 1.2f, Deck - 0.05f, Front + 0.035f)); }
            }
            foreach (float z in new[] { Front, Back, 0f }) k.Beam(new Vector3(-X - 0.1f, Deck + 0.12f, z), new Vector3(X + 0.1f, Deck + 0.12f, z), 0.06f, 0.1f);
            // planks: some gone
            for (int i = 0; i < 9; i++) { if (i == 4 && h == 0) continue; k.Mat(CityMat.Wood); k.Box(new Vector3(0f, Deck + 0.195f, Back + 0.05f + i * 0.29f), new Vector3(2f * X + 0.2f, 0.045f, 0.26f)); }
            // the parapet: plywood in green, papered over
            for (int i = 0; i < 5; i++)
            {
                if (i == 3 && h == 0) continue;      // blown away
                k.Sign(DressSheet.Sign.Green, 2.4f); k.Box(new Vector3(-X + 1.2f + i * 2.4f, Deck + 0.78f, Front + 0.08f), new Vector3(2.38f, 1.18f, 0.02f));
                k.Mat(CityMat.Wood); k.Box(new Vector3(-X + 0.05f + i * 2.4f, Deck + 0.78f, Front + 0.03f), new Vector3(0.09f, 1.15f, 0.05f)); k.Box(new Vector3(-X + 1.2f + i * 2.4f, Deck + 1.38f, Front + 0.06f), new Vector3(2.4f, 0.045f, 0.12f));
                if (i == 1) k.Picture(new Vector3(-X + 1.2f + i * 2.4f, Deck + 0.78f, Front + 0.093f), new Vector2(1.6f, 0.62f), Quaternion.identity, DressSheet.Sign.RoadWork);
                if (i == 4) for (int j = 0; j < 3; j++) k.Picture(new Vector3(-X + 0.6f + i * 2.4f + j * 0.62f, Deck + 0.78f, Front + 0.093f), new Vector2(0.56f, 0.76f), Quaternion.Euler(0f, 0f, k.R(-2f, 2f)), j == 1 ? DressSheet.Sign.Care : DressSheet.Sign.Quiet);
            }
            // lamps in cages along the ceiling
            for (int i = 0; i < 4; i++) { Vector3 p = new Vector3(-X + 1.8f + i * 2.8f, Deck - 0.05f, 0f); k.Mat(CityMat.MetalDark); k.Box(p, new Vector3(0.9f, 0.05f, 0.12f)); k.Mat(i == 2 ? DressMat.Pane : DressMat.Lamp); k.Tube(0.02f, 6, p + new Vector3(-0.4f, -0.05f, 0f), p + new Vector3(0.4f, -0.05f, 0f)); }
            // the net: torn cloth between the posts
            k.Sign(DressSheet.Sign.Tarp, 1.5f);
            float sag = k.R(0.2f, 0.5f); k.Cloth((u, v) => new Vector3(Mathf.Lerp(-X, -X + 2.3f, u), Deck - 0.1f - v * (1.0f + 0.5f * Mathf.Sin(u * 5f)), Front + 0.06f + 0.12f * Mathf.Sin(u * 7f + v * 3f) * v + sag * 0.2f * v), 10, 5);
        }

        private static void Kiosk(DressKit k)
        {
            const float X = 1.15f, Z = 1.1f, H = 2.6f;
            k.Sign(DressSheet.Sign.Green, 1.5f);
            k.Box(new Vector3(-X + 0.03f, H * 0.5f, 0f), new Vector3(0.06f, H, 2f * Z)); k.Box(new Vector3(X - 0.03f, H * 0.5f, 0f), new Vector3(0.06f, H, 2f * Z)); k.Box(new Vector3(0f, H * 0.5f, -Z + 0.03f), new Vector3(2f * X, H, 0.06f));
            k.Mat(CityMat.MetalDark);
            foreach (float x in new[] { -X + 0.05f, X - 0.05f }) foreach (float z in new[] { -Z + 0.05f, Z - 0.05f }) k.Box(new Vector3(x, H * 0.5f, z), new Vector3(0.1f, H, 0.1f), 0.015f);
            k.Box(new Vector3(0f, 0.52f, Z - 0.08f), new Vector3(2f * X - 0.2f, 1.04f, 0.08f), 0.01f); k.Box(new Vector3(0f, 1.05f, Z - 0.2f), new Vector3(2f * X - 0.12f, 0.05f, 0.5f), 0.01f);
            k.Box(new Vector3(0f, H + 0.03f, 0.1f), new Vector3(2f * X + 0.3f, 0.09f, 2f * Z + 0.5f), 0.03f); k.Box(new Vector3(0f, H - 0.17f, Z + 0.02f), new Vector3(2f * X, 0.34f, 0.06f), 0.01f);
            k.Picture(new Vector3(0f, H - 0.17f, Z + 0.056f), new Vector2(1.5f, 0.3f), Quaternion.identity, DressSheet.Sign.News);
            // shutter: half down and bent
            k.Mat(CityMat.Tin);
            for (int i = 0; i < 7; i++) k.Box(new Vector3(0f, H - 0.40f - i * 0.085f, Z - 0.05f + 0.02f * Mathf.Sin(i * 1.3f)), new Vector3(2f * X - 0.22f, 0.08f, 0.02f), Quaternion.Euler(8f, 0f, i > 4 ? 2.5f * (i - 4) : 0f), 0.008f);
            // papers in the racks, on both sides
            foreach (float s in new[] { -1f, 1f })
                for (int i = 0; i < 6; i++) { if (k.Chance(0.25f)) continue; k.Picture(new Vector3(s * (X + 0.012f), 0.55f + i / 3 * 0.75f, -0.65f + i % 3 * 0.62f), new Vector2(0.5f, 0.66f), Quaternion.Euler(0f, 90f * s, k.R(-2f, 2f)), i % 3 == 0 ? DressSheet.Sign.Quiet : i % 3 == 1 ? DressSheet.Sign.News : DressSheet.Sign.Ration); }
            for (int i = 0; i < 7; i++) k.Picture(new Vector3(-0.85f + i * 0.28f, 1.082f, Z - 0.2f), new Vector2(0.24f, 0.32f), Quaternion.LookRotation(Vector3.up, Vector3.back) * Quaternion.Euler(0f, 0f, k.R(-14f, 14f)), i % 2 == 0 ? DressSheet.Sign.News : DressSheet.Sign.Form);
            k.Picture(new Vector3(0f, 1.5f, -Z - 0.012f), new Vector2(1.7f, 1.1f), Quaternion.Euler(0f, 180f, 0f), DressSheet.Sign.Curfew);
            k.Sign(DressSheet.Sign.WoodDark, 1f); k.Box(new Vector3(0f, 1.55f, -0.7f), new Vector3(2.0f, 0.03f, 0.3f)); k.Box(new Vector3(0f, 1.95f, -0.7f), new Vector3(2.0f, 0.03f, 0.3f));
        }

        /// <summary>The mast of a tower crane. The one of the south half carries the cab, the counter jib and (as an object of its own, for the event) the jib.</summary>
        private static void Crane(DressKit k, int half)
        {
            float high = half == 0 ? CraneHigh : 17.6f; const float W = 0.86f, Step = 1.7f;
            k.Mat(CityMat.Concrete); k.Box(new Vector3(0f, 0.3f, 0f), new Vector3(2f, 0.6f, 2f), 0.04f);
            Lattice(k, new Vector3(0f, 0.5f, 0f), Vector3.up, Vector3.right, Vector3.forward, W, high - 0.5f, Step, half == 1 ? 0.35f : 0f);
            k.Mat(CityMat.MetalDark); foreach (float x in new[] { -0.2f, 0.2f }) k.Tube(0.016f, 4, new Vector3(x, 0.6f, -0.7f), new Vector3(x, 12f, -0.7f));
            for (float y = 0.9f; y < 12f; y += 0.33f) k.Beam(new Vector3(-0.2f, y, -0.7f), new Vector3(0.2f, y, -0.7f), 0.02f, 0.02f);
            k.Picture(new Vector3(0f, 2.3f, 0.95f), new Vector2(1.1f, 0.73f), Quaternion.identity, DressSheet.Sign.NoEntry);
            if (half != 0) return;
            k.Mat(CityMat.MetalDark); k.Drum(new Vector3(0f, high, 0f), Vector3.up, 1.0f, 0.5f, 16, 0.04f);
            k.Mat(CityMat.PaintYellow); k.Box(new Vector3(0f, high + 0.75f, 0f), new Vector3(1.9f, 0.5f, 1.9f), 0.05f);
            k.Mat(DressMat.Pane); k.Box(new Vector3(1.35f, high + 0.95f, 0.8f), new Vector3(1.0f, 1.5f, 1.5f), 0.08f); k.Mat(CityMat.PaintYellow); k.Box(new Vector3(1.35f, high + 1.75f, 0.8f), new Vector3(1.1f, 0.12f, 1.6f), 0.03f); k.Box(new Vector3(1.35f, high + 0.35f, 0.8f), new Vector3(1.1f, 0.35f, 1.6f), 0.03f);
            Lattice(k, new Vector3(0f, high + 1f, 0f), Vector3.up, Vector3.right, Vector3.forward, 0.55f, 5.2f, 1.7f, 0f);
            // the counter jib looks away from the crossing
            Vector3 back = new Vector3(0.55f, 0f, -0.83f).normalized, side = Vector3.Cross(Vector3.up, back);
            Lattice(k, new Vector3(0f, high + 1.1f, 0f), back, side, Vector3.up, 0.5f, 11f, 1.6f, 0f);
            k.Mat(CityMat.Concrete); for (int i = 0; i < 4; i++) k.Box(back * (8.4f + i * 0.75f) + Vector3.up * (high + 0.2f), new Vector3(1.3f, 2.2f, 0.62f), Quaternion.LookRotation(back), 0.04f);
            k.Mat(DressMat.Rubber); k.Tube(0.03f, 4, new Vector3(0f, high + 6.2f, 0f), back * 10.6f + Vector3.up * (high + 1.6f));
        }
        internal const float CraneHigh = 26f;

        /// <summary>A square frame of four tubes with rungs and diagonals.</summary>
        private static void Lattice(DressKit k, Vector3 foot, Vector3 way, Vector3 u, Vector3 v, float half, float len, float step, float bend)
        {
            k.Mat(CityMat.PaintYellow);
            int n = Mathf.RoundToInt(len / step); step = len / n;
            Vector3 P(int i, int c) { float t = i * step, over = Mathf.Max(0f, t - len * 0.62f); return foot + way * (t - over * over * bend * 0.12f) + u * (((c == 0 || c == 3) ? -half : half) + over * over * bend * 0.25f) + v * (c < 2 ? -half : half); }
            for (int c = 0; c < 4; c++)
            {
                var leg = new Vector3[n + 1]; for (int i = 0; i <= n; i++) leg[i] = P(i, c);
                k.Tube(leg, 0.062f, 6, false);
                for (int i = 0; i <= n; i++) k.Beam(P(i, c), P(i, (c + 1) % 4), 0.05f, 0.05f);
                for (int i = 0; i < n; i++) k.Beam((i + c) % 2 == 0 ? P(i, c) : P(i, (c + 1) % 4), (i + c) % 2 == 0 ? P(i + 1, (c + 1) % 4) : P(i + 1, c), 0.04f, 0.04f);
            }
        }

        private static void Generator(DressKit k, float len, float deep, float high, DressMat paint)
        {
            float x = len * 0.5f, z = deep * 0.5f, body = high - 0.55f;
            // on skids, with a bund below
            k.Mat(CityMat.MetalDark);
            foreach (float s in new[] { -1f, 1f }) k.Box(new Vector3(0f, 0.12f, s * (z - 0.12f)), new Vector3(len, 0.24f, 0.18f), 0.02f);
            k.Box(new Vector3(0f, 0.30f, 0f), new Vector3(len - 0.04f, 0.14f, deep - 0.04f), 0.02f);
            k.Mat(paint);
            k.Box(new Vector3(0f, 0.37f + body * 0.5f, 0f), new Vector3(len - 0.16f, body, deep - 0.12f), 0.05f);
            k.Box(new Vector3(0f, 0.37f + body + 0.03f, 0f), new Vector3(len - 0.06f, 0.07f, deep - 0.02f), 0.03f);
            foreach (float s in new[] { -1f, 1f })
            {
                float face = s * (z - 0.052f); var q = Quaternion.LookRotation(new Vector3(0f, 0f, s));
                int doors = Mathf.RoundToInt(len / 1.2f);
                for (int i = 0; i < doors; i++)
                {
                    float w = (len - 0.5f) / doors, dx = -x + 0.25f + (i + 0.5f) * w;
                    k.Mat(DressMat.Rubber); foreach (float e in new[] { -1f, 1f }) k.Box(new Vector3(dx + e * (w * 0.5f - 0.02f), 0.37f + body * 0.5f, face), new Vector3(0.014f, body - 0.24f, 0.012f)); k.Box(new Vector3(dx, 0.37f + body - 0.12f, face), new Vector3(w - 0.03f, 0.014f, 0.012f)); k.Box(new Vector3(dx, 0.49f, face), new Vector3(w - 0.03f, 0.014f, 0.012f));
                    if (i == 0) k.Picture(new Vector3(dx, 0.37f + body * 0.62f, face + s * 0.012f), new Vector2(w * 0.62f, w * 0.5f), q, DressSheet.Sign.Panel);
                    else k.Picture(new Vector3(dx, 0.37f + body * (i % 2 == 0 ? 0.62f : 0.4f), face + s * 0.012f), new Vector2(w * 0.72f, body * 0.38f), q, DressSheet.Sign.Vent);
                    k.Mat(CityMat.MetalDark); k.Box(new Vector3(dx + w * 0.36f, 0.37f + body * 0.45f, face + s * 0.02f), new Vector3(0.05f, 0.16f, 0.03f), 0.008f);
                }
                k.Picture(new Vector3(x - 0.55f, 0.37f + body - 0.3f, face + s * 0.014f), new Vector2(0.62f, 0.2f), q, DressSheet.Sign.Hazard);
            }
            k.Picture(new Vector3(x - 0.075f, 0.37f + body * 0.5f, 0f), new Vector2(deep * 0.75f, body * 0.72f), Quaternion.Euler(0f, 90f, 0f), DressSheet.Sign.Vent);
            k.Mat(DressMat.Burnt); k.Tube(0.055f, 9, new Vector3(-x + 0.7f, high - 0.2f, 0f), new Vector3(-x + 0.7f, high + 0.32f, 0f), new Vector3(-x + 0.52f, high + 0.45f, 0f)); k.Drum(new Vector3(-x + 1.2f, high - 0.08f, 0.1f), Vector3.right, 0.13f, 0.7f, 12, 0.03f);
            // cables that run away from it
            k.Mat(DressMat.Rubber);
            for (int i = 0; i < 3; i++)
            {
                var p = new List<Vector3> { new Vector3(-x + 0.4f + i * 0.09f, 0.75f, z - 0.04f), new Vector3(-x + 0.4f + i * 0.09f, 0.5f, z + 0.10f), new Vector3(-x + 0.3f + i * 0.13f, 0.02f, z + 0.18f) };
                for (int j = 1; j < 9; j++) p.Add(new Vector3(-x + 0.3f + i * 0.13f - j * 0.42f, 0.02f, z + 0.18f + 0.3f * Mathf.Sin(j * 0.8f + i * 0.5f) * j * 0.12f));
                k.Tube(p, 0.02f, 5, false);
            }
        }

        private static void Skip(DressKit k, float len, float deep, float high, DressMat paint)
        {
            float x = len * 0.5f, z = deep * 0.5f, lx = x - 0.34f;
            k.Mat(paint);
            Vector3 A(float sx, float sz, bool top, float t) => top ? new Vector3(sx * (x - t), high - 0.05f, sz * (z - t)) : new Vector3(sx * (lx - t), 0.10f, sz * (z - 0.05f - t));
            foreach (float s in new[] { -1f, 1f })
                foreach (float t in new[] { 0f, 0.05f })
                {
                    float f = t == 0f ? 1f : -1f; if (t > 0f) k.Mat(DressMat.Burnt); else k.Mat(paint);
                    k.Quad(A(-1f, s, false, t), A(1f, s, false, t), A(1f, s, true, t), A(-1f, s, true, t), new Vector3(0f, 0f, s * f));
                    k.Quad(A(s, -1f, false, t), A(s, 1f, false, t), A(s, 1f, true, t), A(s, -1f, true, t), new Vector3(s * f, 0f, 0f));
                }
            k.Mat(CityMat.MetalDark); k.Box(new Vector3(0f, 0.07f, 0f), new Vector3(2f * lx, 0.14f, deep - 0.2f));
            k.Mat(paint);
            foreach (float s in new[] { -1f, 1f })
            {
                k.Box(new Vector3(0f, high - 0.03f, s * (z - 0.03f)), new Vector3(len, 0.09f, 0.1f), 0.02f); k.Box(new Vector3(s * (x - 0.04f), high - 0.03f, 0f), new Vector3(0.1f, 0.09f, deep), 0.02f);
                // pressed ribs, a belt, pockets for the fork, rails below; then what a year in the street did to the paint
                k.Mat(paint);
                int ribs = Mathf.RoundToInt(len / 0.46f);
                for (int i = 0; i <= ribs; i++) { float u = -0.94f + 1.88f * i / ribs; k.Beam(new Vector3(u * lx, 0.12f, s * (z - 0.035f)), new Vector3(u * x, high - 0.08f, s * (z + 0.015f)), 0.11f, 0.07f, 0.022f); }
                for (int i = 0; i < 4; i++) { float w = -0.72f + 0.48f * i; k.Beam(new Vector3(s * (lx + 0.02f), 0.12f, w * z), new Vector3(s * (x + 0.02f), high - 0.08f, w * z), 0.10f, 0.07f, 0.02f); }
                k.Box(new Vector3(0f, high * 0.60f, s * (z + 0.03f)), new Vector3(2f * lx + 0.1f, 0.17f, 0.11f), 0.02f);
                k.Mat(CityMat.MetalDark);
                foreach (float e in new[] { -1f, 1f }) { k.Box(new Vector3(e * lx * 0.55f, high * 0.60f, s * (z + 0.088f)), new Vector3(0.24f, 0.11f, 0.006f)); k.Tube(0.03f, 8, new Vector3(e * lx * 0.8f, high * 0.8f, s * (z + 0.02f)), new Vector3(e * lx * 0.8f, high * 0.8f, s * (z + 0.13f))); k.Box(new Vector3(e * lx * 0.6f, 0.05f, 0f), new Vector3(0.14f, 0.1f, deep - 0.12f)); }
                var face = Quaternion.LookRotation(new Vector3(0f, -0.02f, s));
                void On(float px, float py, Vector2 size, Rect cell, DressMat m, float up) => k.Picture(new Vector3(px, py, s * (z + up + 0.028f * (py / high - 0.5f))), size, face, cell, m);
                On(0.62f, high * 0.36f, new Vector2(0.86f, 0.35f), DressSheet.Sign.Sector7, DressMat.Sign, 0.054f);
                for (int i = 0; i < 4; i++) On(-lx + 0.6f + i * (2f * lx - 1.2f) / 3f, high * 0.36f, new Vector2(1.25f, high * 0.55f), DressSheet.Wear.Runs, DressMat.Wear, 0.051f + 0.0012f * i);
                for (int i = 0; i < 5; i++) { float q = k.R(0.5f, 1.0f); On(k.R(-lx + 0.5f, lx - 0.5f), k.R(0.45f, high - 0.6f), new Vector2(q, q * 0.8f), i % 2 == 0 ? DressSheet.Wear.Rust : DressSheet.Wear.Chips, DressMat.Wear, 0.057f + 0.0012f * i); }
                On(k.R(-0.7f, -0.3f), high * 0.79f, new Vector2(1.7f, 0.36f), k.Chance(0.5f) ? DressSheet.Mark.Spray1 : DressSheet.Mark.Spray2, DressMat.Mark, 0.066f);
            }
            k.Mat(DressMat.Rubble); Heap(k, new Vector3(0f, high - 0.30f, 0f), x - 0.07f, z - 0.07f, 0.36f, 0.16f, true);
            for (int i = 0; i < 9; i++) { k.Mat(CityMat.Concrete); k.Chunk(new Vector3(k.R(-x + 0.5f, x - 0.5f), high + k.R(-0.05f, 0.12f), k.R(-z + 0.4f, z - 0.4f)), new Vector3(k.R(0.2f, 0.6f), k.R(0.1f, 0.25f), k.R(0.2f, 0.4f)), Quaternion.Euler(k.R(-30f, 30f), k.R(0f, 360f), k.R(-30f, 30f)), 0.06f); }
            k.Sign(DressSheet.Sign.Wood, 0.8f); for (int i = 0; i < 4; i++) { float a = k.R(-0.5f, 0.5f); k.Beam(new Vector3(k.R(-x + 0.6f, 0f), high - 0.25f, k.R(-0.3f, 0.3f)), new Vector3(k.R(0.2f, x), high + k.R(0.3f, 0.9f), a), 0.12f, 0.03f); }
            k.Mat(CityMat.MetalRust); for (int i = 0; i < 4; i++) { Vector3 p = new Vector3(k.R(-x + 0.5f, x - 0.5f), high - 0.1f, 0f); k.Tube(0.01f, 4, p, p + new Vector3(k.R(-0.4f, 0.4f), 0.5f, k.R(-0.4f, 0.4f)), p + new Vector3(k.R(-0.9f, 0.9f), 0.62f, k.R(-0.8f, 0.8f))); }
        }

        /// <summary>Small things against walls and round the big ones; none in a line one walks.</summary>
        private static void Clutter(DressKit k, int h)
        {
            void Cone(float x, float z, bool down)
            {
                Spot(k, h, x, CityPlan.GroundY(h == 0 ? x : -x, h == 0 ? z : -z), z, k.R(0f, 360f), down ? 90f : 0f);
                Vector3 o = down ? new Vector3(0f, 0f, -0.15f) : Vector3.zero;
                k.Sign(DressSheet.Sign.Orange, 0.8f); k.Box(o + Vector3.up * 0.015f, new Vector3(0.36f, 0.03f, 0.36f), 0.01f); k.Lathe(o + Vector3.up * 0.03f, Vector3.up, new[] { new Vector2(0.14f, 0f), new Vector2(0.095f, 0.26f) }, 12); k.Lathe(o + Vector3.up * 0.42f, Vector3.up, new[] { new Vector2(0.075f, 0f), new Vector2(0.035f, 0.28f), new Vector2(0f, 0.285f) }, 12);
                k.Sign(DressSheet.Sign.White, 0.6f); k.Lathe(o + Vector3.up * 0.29f, Vector3.up, new[] { new Vector2(0.097f, 0f), new Vector2(0.077f, 0.13f) }, 12);
            }
            Cone(-0.2f, -10.7f, false); Cone(-4.9f, -10.9f, true); Cone(8.3f, -16.9f, false); Cone(-3.6f, -42.4f, false);
            // bags of refuse in heaps at the walls
            void Bags(float x, float z, int n, float wide)
            {
                Spot(k, h, x, 0.15f, z);
                for (int i = 0; i < n; i++)
                {
                    k.Sign(DressSheet.Sign.BagBlack, 0.7f);
                    float r = k.R(0.2f, 0.3f); Vector3 p = new Vector3(k.R(-wide, wide), r * 0.72f + (i > n * 2 / 3 ? 0.28f : 0f), k.R(-0.16f, 0.16f));
                    Bag(k, p, new Vector3(r * 2.1f, r * 1.7f, r * 1.9f), Quaternion.Euler(k.R(-20f, 20f), k.R(0f, 360f), k.R(-20f, 20f))); k.Lathe(p + Vector3.up * r * 0.75f, Vector3.up, new[] { new Vector2(0.06f, 0f), new Vector2(0.03f, 0.05f), new Vector2(0.09f, 0.14f) }, 7);
                }
            }
            Bags(-14.75f, -11.6f, 7, 0.5f); Bags(-23.8f, -8.72f, 6, 0.8f); Bags(14.75f, -24.4f, 6, 0.4f);
            // cases and a pallet by the checkpoint
            for (int i = 0; i < 3; i++) { Spot(k, h, 13.4f + (i == 2 ? 0.1f : 0f), 0.15f + (i == 2 ? 0.34f : 0f), -42.85f + 0f * i, 0f); Case(k, new Vector3(i == 1 ? -0.95f : 0f, 0.17f, 0f)); }
            // a queue rail before the shop with the ration notice
            Spot(k, h, -14.6f, 0.15f, -19.5f, 90f); k.Picture(new Vector3(0f, 1.7f, -0.28f), new Vector2(0.9f, 0.6f), Quaternion.identity, DressSheet.Sign.Ration);
            // tyres on the heap
            Spot(k, h, 9.55f, 0.15f, -34.2f, 30f); for (int i = 0; i < 4; i++) DressTyre(k, new Vector3(i == 3 ? 0.45f : 0.03f * i, i == 3 ? 0.11f : 0.11f + i * 0.21f, i == 3 ? 0.4f : 0f));
        }

        private static void DressTyre(DressKit k, Vector3 c)
        {
            k.Mat(DressMat.Rubber);
            k.Lathe(c, Quaternion.Euler(k.R(-4f, 4f), 0f, k.R(-4f, 4f)) * Vector3.up, new[] { new Vector2(0.20f, -0.08f), new Vector2(0.28f, -0.105f), new Vector2(0.325f, -0.08f), new Vector2(0.33f, 0f), new Vector2(0.325f, 0.08f), new Vector2(0.28f, 0.105f), new Vector2(0.20f, 0.08f), new Vector2(0.20f, -0.08f) }, 18);
        }

        private static void Case(DressKit k, Vector3 c)
        {
            k.Mat(DressMat.Olive); k.Box(c, new Vector3(0.86f, 0.32f, 0.42f), 0.02f);
            k.Mat(CityMat.MetalDark); foreach (float x in new[] { -0.26f, 0.26f }) { k.Box(c + new Vector3(x, 0.06f, 0.215f), new Vector3(0.05f, 0.09f, 0.02f)); k.Box(c + new Vector3(x, 0f, 0f), new Vector3(0.035f, 0.33f, 0.43f)); }
            k.Mat(DressMat.Rubber); k.Box(c + new Vector3(0f, 0.09f, 0f), new Vector3(0.865f, 0.008f, 0.425f));
        }

        /// <summary>Bundles over the street and the ends that hang down.</summary>
        private static void Cables(DressKit k)
        {
            k.Place(Vector3.zero); k.Mat(DressMat.Rubber);
            void Span(Vector3 a, Vector3 b, float sag, int lines) { for (int i = 0; i < lines; i++) k.Cable(a + new Vector3(0f, i * 0.05f, i * 0.06f), b + new Vector3(0f, i * 0.05f, -i * 0.05f), sag * (1f + i * 0.09f), i == 0 ? 0.028f : 0.014f, 16, 5); }
            for (int h = 0; h < 2; h++)
            {
                Spot(k, h, 0f, 0f, 0f); k.Mat(DressMat.Rubber);
                Span(new Vector3(-15f, 11.4f, -28.6f), new Vector3(15f, 10.6f, -26.2f), 1.7f, 4); Span(new Vector3(-15f, 9.4f, -40.5f), new Vector3(15f, 11.2f, -38.6f), 1.5f, 3); Span(new Vector3(-15f, 12.8f, -10.6f), new Vector3(15f, 9.9f, -14.6f), 1.8f, 3);
                Span(new Vector3(-24f, 10.6f, -9f), new Vector3(-26.4f, 9.6f, 9f), 1.1f, 3); Span(new Vector3(-38f, 9.3f, -9f), new Vector3(-37f, 10.8f, 9f), 1.0f, 2);
                Span(new Vector3(-9.6f, 8.3f, -26.5f), new Vector3(-9.6f, 8.3f, -42f), 0.5f, 2); Span(new Vector3(9.6f, 8.3f, -13.8f), new Vector3(9.6f, 8.3f, -31f), 0.7f, 2);
                // a lantern on one of them
                k.Mat(CityMat.MetalDark); k.Tube(0.008f, 3, new Vector3(0f, 9.3f, -27.4f), new Vector3(0f, 8.8f, -27.4f)); k.Lathe(new Vector3(0f, 8.55f, -27.4f), Vector3.up, new[] { new Vector2(0.2f, 0f), new Vector2(0.16f, 0.1f), new Vector2(0.05f, 0.24f) }, 10); k.Mat(DressMat.Lamp); k.Lathe(new Vector3(0f, 8.52f, -27.4f), Vector3.up, new[] { new Vector2(0f, 0f), new Vector2(0.17f, 0.03f) }, 10);
            }
            k.Place(Vector3.zero); k.Mat(DressMat.Rubber);
            // cut ones: from a front or a post down to where they spit
            foreach (var e in CutEnds)
            {
                Vector3 from = Mathf.Abs(e.x) < 12f ? new Vector3(Mathf.Sign(e.x) * 9.6f, 8.0f, e.z + (e.z < 0f ? 0.5f : -0.1f)) : new Vector3(e.x + 0.4f, 9.4f, Mathf.Sign(e.z) * 9f);
                k.Tube(0.016f, 5, from, Vector3.Lerp(from, e, 0.45f) + Vector3.down * 0.9f, Vector3.Lerp(from, e, 0.85f) + Vector3.down * 0.25f, e);
            }
        }
    }
}
