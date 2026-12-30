using UnityEngine;

namespace LR2.World.City
{
    /// <summary>The yards behind the houses and the ground floor of the steel frame: dirt and fallen wall along the edges, cracks, oil, refuse, pallets
    /// (round 2, the join: they were clean paving). Nothing here is higher than a step where one walks.</summary>
    public static partial class CityDressing
    {
        // x0, z0, x1, z1 of the south half; the last one is the steel frame, whose turn is the tower
        private static readonly Vector4[] YardAreas =
        {
            new Vector4(-43.4f, -30.4f, -33.2f, -9.2f), new Vector4(-43.4f, -33.8f, -15.2f, -27.2f), new Vector4(-22.8f, -47.4f, -15.2f, -33.8f),
            new Vector4(30.2f, -29f, 43.4f, -9.2f), new Vector4(15.2f, -47.4f, 23.4f, -27.2f), new Vector4(24.8f, -47.2f, 42.6f, -30.6f),
        };

        private static void InYard(DressKit k, out float x, out float z)
        {
            int which = k.I(YardAreas.Length); var r = YardAreas[which]; bool turned = which < 5 && k.Chance(0.5f);
            x = k.R(r.x, r.z); z = k.R(r.y, r.w);
            if (k.Chance(0.55f)) { if (k.Chance(0.5f)) x = k.Chance(0.5f) ? r.x + k.R(0.05f, 1.1f) : r.z - k.R(0.05f, 1.1f); else z = k.Chance(0.5f) ? r.y + k.R(0.05f, 1.1f) : r.w - k.R(0.05f, 1.1f); }
            if (turned) { x = -x; z = -z; }
        }

        private static bool Outside(float x, float z)
        {
            for (int i = 0; i < YardAreas.Length; i++)
            {
                var r = YardAreas[i];
                if (x > r.x && x < r.z && z > r.y && z < r.w || i < 5 && -x > r.x && -x < r.z && -z > r.y && -z < r.w) return true;
            }
            return false;
        }

        private static bool AtDoor(int h, float x, float z)
        {
            foreach (var o in CityPlan.Openings) if (o.floor == 1 && o.IsDoor && ((h == 0 ? o.at : new Vector3(-o.at.x, o.at.y, -o.at.z)) - new Vector3(x, 0.15f, z)).sqrMagnitude < 2.6f) return true;
            return false;
        }

        private static void Yards(DressKit k, int h)
        {
            Quaternion Down(float yaw) => Quaternion.LookRotation(Vector3.up, Quaternion.Euler(0f, yaw, 0f) * Vector3.forward);
            void Floor(float x, float z, Vector2 size, float yaw, Rect cell, float lift) { Spot(k, h, x, CityPlan.Kerb, z); k.Picture(new Vector3(0f, lift, 0f), size, Down(yaw), cell, DressMat.Wear); }
            // dirt in the corner of ground and wall: out is where the open side lies (0 +z, 90 +x, 180 -z, 270 -x)
            void Edge(float line, float a, float b, bool alongZ, float outYaw)
            {
                Vector3 o = Quaternion.Euler(0f, outYaw, 0f) * Vector3.forward;
                for (float t = a + 1.4f; t < b; t += 2.7f)
                {
                    float x = (alongZ ? line : t) + o.x * 0.44f, z = (alongZ ? t : line) + o.z * 0.44f; if (AtDoor(h, x, z)) continue;
                    Floor(x, z, new Vector2(2.9f, k.R(0.75f, 1.1f)), outYaw + 180f, k.Chance(0.5f) ? DressSheet.Wear.Edge0 : DressSheet.Wear.Edge1, 0.007f);
                }
            }
            void Pallet(float x, float z, float yaw, bool leaning)
            {
                Spot(k, h, x, CityPlan.Kerb, z, yaw); var q = leaning ? Quaternion.Euler(-76f, 0f, 0f) : Quaternion.Euler(0f, k.R(-9f, 9f), 0f); Vector3 c = leaning ? new Vector3(0f, 0.41f, 0.12f) : new Vector3(0f, 0.07f, 0f);
                k.Sign(DressSheet.Sign.Wood, 0.8f);
                for (int i = 0; i < 6; i++) if (!k.Chance(0.12f)) k.Box(c + q * new Vector3(0f, 0.055f, -0.36f + i * 0.144f), new Vector3(1.18f, 0.018f, 0.10f), q * Quaternion.Euler(0f, k.R(-2f, 2f), 0f));
                foreach (float u in new[] { -0.55f, 0f, 0.55f }) k.Box(c + q * new Vector3(u, 0f, 0f), new Vector3(0.09f, 0.09f, 0.8f), q);
                foreach (float w in new[] { -0.35f, 0f, 0.35f }) k.Box(c + q * new Vector3(0f, -0.055f, w), new Vector3(1.18f, 0.018f, 0.10f), q);
            }
            void Tyres(float x, float z, int n) { Spot(k, h, x, CityPlan.Kerb, z, k.R(0f, 360f)); for (int i = 0; i < n; i++) DressTyre(k, new Vector3(k.R(-0.03f, 0.03f), 0.11f + i * 0.21f, k.R(-0.03f, 0.03f))); }
            void Refuse(float x, float z, float yaw, int n, float wide)
            {
                Spot(k, h, x, CityPlan.Kerb, z, yaw);
                for (int i = 0; i < n; i++)
                {
                    k.Sign(DressSheet.Sign.BagBlack, 0.7f); float r = k.R(0.18f, 0.28f); Vector3 p = new Vector3(k.R(-wide, wide), r * 0.7f + (i > n * 2 / 3 ? 0.24f : 0f), k.R(-0.12f, 0.12f));
                    Bag(k, p, new Vector3(r * 2.1f, r * 1.7f, r * 1.9f), Quaternion.Euler(k.R(-20f, 20f), k.R(0f, 360f), k.R(-20f, 20f)));
                }
            }

            // the west yard and the lane behind the corner house
            Edge(-43.6f, -30f, -9.2f, true, 90f); Edge(-33f, -26.6f, -9.4f, true, 270f); Edge(-27f, -32.6f, -15.4f, false, 180f); Edge(-34f, -36.6f, -23.2f, false, 0f); Edge(-30.6f, -43.4f, -37.2f, false, 0f);
            Apron(k, h, -43.55f, -29f, -11f, true, 0.8f); Apron(k, h, -33.05f, -26.4f, -9.8f, true, 0.5f, -1f); Apron(k, h, -27.05f, -32f, -16f, false, 0.7f, -1f); Apron(k, h, -33.95f, -34f, -24f, false, 0.7f, 1f);
            Refuse(-31.6f, -27.4f, 0f, 7, 0.7f); Refuse(-43.2f, -28.6f, 90f, 5, 0.5f); Refuse(-24.4f, -33.6f, 0f, 6, 0.6f);
            Pallet(-43.5f, -20.4f, 90f, true); Pallet(-43.45f, -19.2f, 96f, true); Pallet(-24.8f, -27.1f, 180f, true); Pallet(-37.4f, -29.7f, 12f, false); Tyres(-43.15f, -12.2f, 4); Tyres(-42.8f, -13.1f, 1); Tyres(-33.5f, -10.2f, 2);
            Floor(-38.4f, -21.5f, new Vector2(1.9f, 5.4f), 8f, DressSheet.Wear.Wheels, 0.005f); Floor(-37.4f, -14.4f, new Vector2(1.9f, 5f), -14f, DressSheet.Wear.Skid, 0.006f); Floor(-26f, -30.6f, new Vector2(1.9f, 5f), 92f, DressSheet.Wear.Wheels, 0.005f);
            // the lot by the avenue
            Edge(-23f, -47.4f, -34.2f, true, 90f); Edge(-47.6f, -22.8f, -15.2f, false, 0f);
            Apron(k, h, -22.95f, -47f, -34.5f, true, 0.7f); Apron(k, h, -47.55f, -22f, -15.5f, false, 0.9f); Refuse(-22.6f, -41.2f, 90f, 6, 0.6f); Pallet(-22.9f, -46.2f, 90f, true); Tyres(-19.4f, -47.1f, 3);
            // the east yard under the crane
            Edge(43.6f, -28.8f, -9.4f, true, 270f); Edge(30f, -26.8f, -13.2f, true, 90f); Edge(-27f, 15.2f, 29.8f, false, 180f);
            Apron(k, h, 43.55f, -28f, -10f, true, 0.7f); Apron(k, h, 30.05f, -26.5f, -13.5f, true, 0.6f, 1f); Apron(k, h, -27.05f, 16f, 29.5f, false, 0.6f, -1f);
            Refuse(43.2f, -21.6f, 90f, 6, 0.6f); Pallet(43.5f, -11.6f, 270f, true); Pallet(35.4f, -22.2f, 40f, false); Tyres(30.5f, -25.6f, 3); Refuse(22.2f, -27.45f, 0f, 5, 0.5f);
            Floor(36.6f, -14f, new Vector2(1.9f, 5f), 4f, DressSheet.Wear.Wheels, 0.005f); Floor(21f, -40f, new Vector2(1.9f, 5f), -3f, DressSheet.Wear.Wheels, 0.005f);
            for (int a = 0; a < 5; a++)
            {
                var r = YardAreas[a]; float much = (r.z - r.x) * (r.w - r.y) / 26f;
                for (int i = 0; i < much; i++)
                {
                    float x = k.R(r.x + 1f, r.z - 1f), z = k.R(r.y + 1f, r.w - 1f); if (AtDoor(h, x, z)) continue;
                    int w = i % 6; float q = k.R(0f, 360f);
                    if (w == 0) Floor(x, z, new Vector2(2.7f, 1.35f), q, DressSheet.Wear.Crack, 0.008f); else if (w == 1) Floor(x, z, Vector2.one * k.R(1.4f, 2.6f), q, DressSheet.Wear.Dust, 0.004f);
                    else if (w == 2) Floor(x, z, Vector2.one * k.R(0.9f, 1.6f), q, DressSheet.Wear.Oil0, 0.009f); else if (w == 3) Floor(x, z, Vector2.one * k.R(1.2f, 2.2f), q, DressSheet.Wear.Chips, 0.010f);
                    else if (w == 4) Floor(x, z, Vector2.one * k.R(1.6f, 2.8f), q, DressSheet.Wear.Tide, 0.0045f); else Floor(x, z, Vector2.one * k.R(1.2f, 2f), q, DressSheet.Wear.Soot, 0.006f);
                }
            }
            if (h == 1) return;

            // the steel frame: a building site that stood still
            Edge(43.6f, -47.4f, -30.4f, true, 270f); Edge(-47.6f, 24f, 43.4f, false, 0f);
            Apron(k, h, 43.55f, -38f, -31f, true, 0.9f); Apron(k, h, -47.55f, 24.8f, 40f, false, 1f);
            Refuse(43.1f, -34.4f, 90f, 5, 0.5f); Pallet(26.6f, -47.45f, 0f, true); Pallet(34.2f, -47.45f, 0f, true); Pallet(39.4f, -32.2f, 20f, false); Tyres(29.4f, -47.1f, 3);
            foreach (var b in CityPlan.Solids)
            {
                if (!b.name.StartsWith("S_K2_Column_", System.StringComparison.Ordinal)) continue;
                Vector3 c = b.Centre; Spot(k, 0, c.x, CityPlan.Kerb, c.z);
                // foot plate, gussets, bolts, the splice above the head; then what drips and what broke off
                k.Mat(CityMat.MetalDark); k.Box(new Vector3(0f, 0.02f, 0f), new Vector3(0.86f, 0.04f, 0.86f), 0.008f);
                foreach (float s in new[] { -1f, 1f })
                {
                    foreach (float u in new[] { -0.2f, 0.2f }) { k.Mat(CityMat.MetalRust); k.Box(new Vector3(u, 0.12f, s * 0.35f), new Vector3(0.018f, 0.18f, 0.1f)); k.Box(new Vector3(s * 0.35f, 0.12f, u), new Vector3(0.1f, 0.18f, 0.018f)); }
                    foreach (float t in new[] { -1f, 1f }) { k.Mat(CityMat.MetalDark); k.Tube(0.022f, 6, new Vector3(s * 0.37f, 0.04f, t * 0.37f), new Vector3(s * 0.37f, 0.085f, t * 0.37f)); }
                    k.Mat(CityMat.MetalRust); k.Box(new Vector3(0f, 2.55f, s * 0.308f), new Vector3(0.44f, 0.62f, 0.018f)); k.Box(new Vector3(s * 0.308f, 2.55f, 0f), new Vector3(0.018f, 0.62f, 0.44f));
                    k.Mat(CityMat.MetalDark); foreach (float y in new[] { 2.32f, 2.44f, 2.66f, 2.78f }) foreach (float u in new[] { -0.15f, 0.15f }) { k.Tube(0.016f, 6, new Vector3(u, y, s * 0.312f), new Vector3(u, y, s * 0.332f)); k.Tube(0.016f, 6, new Vector3(s * 0.312f, y, u), new Vector3(s * 0.332f, y, u)); }
                    k.Picture(new Vector3(0f, 1.1f, s * 0.303f), new Vector2(0.58f, 1.5f), Quaternion.LookRotation(Vector3.forward * s), DressSheet.Wear.Runs, DressMat.Wear);
                    k.Picture(new Vector3(s * 0.303f, 1.1f, 0f), new Vector2(0.58f, 1.5f), Quaternion.LookRotation(Vector3.right * s), DressSheet.Wear.Runs, DressMat.Wear);
                }
                k.Picture(new Vector3(k.R(-0.3f, 0.3f), 0.005f, k.R(-0.3f, 0.3f)), Vector2.one * k.R(1.7f, 2.4f), Down(k.R(0f, 360f)), k.Chance(0.5f) ? DressSheet.Wear.Rust : DressSheet.Wear.Dust, DressMat.Wear);
                if (k.Chance(0.45f)) { k.Mat(DressMat.Rubble); Heap(k, new Vector3(k.R(-0.4f, 0.4f), -0.02f, k.R(0.3f, 0.6f)), k.R(0.6f, 1f), k.R(0.5f, 0.8f), 0.18f, 0.09f); }
            }
            var f = YardAreas[5];
            for (int i = 0; i < 26; i++)
            {
                float x = k.R(f.x, f.z), z = k.R(f.y, f.w), q = k.R(0f, 360f); int w = i % 5;
                Floor(x, z, w == 0 ? new Vector2(2.7f, 1.35f) : Vector2.one * k.R(1.2f, 2.8f), q, w == 0 ? DressSheet.Wear.Crack : w == 1 ? DressSheet.Wear.Dust : w == 2 ? DressSheet.Wear.Chips : w == 3 ? DressSheet.Wear.Tide : DressSheet.Wear.Oil1, 0.004f + 0.0015f * w);
            }
        }
    }
}
