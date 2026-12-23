using UnityEngine;

namespace LR2.World.Detail
{
    /// <summary>What holds, feeds and finishes the models: sills and jamb guards of the shutters, the duct on its cantilevers, the rod of a
    /// hall lamp, lines of an aircon, conduits to whatever needs power. Merged with the rest in cells, so no renderer of its own.
    /// Frame of most of it: x and y of the model (-x is on the right for someone in front of it), z out of the wall face.</summary>
    internal sealed partial class DetailModels
    {
        private static Quaternion Q => Quaternion.identity;

        /// <summary>A piece held by this rect of the model frame.</summary>
        private static void Held(DetailSink s, DetailPlace p, DetailMat mat, float x0, float y0, float x1, float y1, float endsAt = 0f)
        {
            s.Begin(mat, false, endsAt, p.Indoor);
            float a = p.At.x + x0 * p.Side.Way, b = p.At.x + x1 * p.Side.Way;
            // a door may start below the foot of its wall: what holds it is then the strip just above
            float left = Mathf.Clamp(Mathf.Min(a, b), 0f, p.Side.Length - 0.05f), low = Mathf.Clamp(p.At.y + y0, 0f, p.Side.Height - 0.05f);
            p.Side.Fix(s, Rect.MinMaxRect(left, low, Mathf.Clamp(Mathf.Max(a, b), left + 0.04f, p.Side.Length), Mathf.Clamp(p.At.y + y1, low + 0.04f, p.Side.Height)));
        }

        // ------------------------------------------------------------------------------------------------ far levels

        private const float FarEnd = 40f;

        /// <summary>For the piece just ended (it ends at <see cref="FarEnd"/>): from level 2 on it is only the flat shapes that
        /// <paramref name="flat"/> draws with <see cref="Strip"/> and <see cref="Slabs"/>. The kit would keep round conduits there.</summary>
        private static void Far(DetailSink s, System.Action flat)
        {
            var near = s.Pieces[s.Pieces.Count - 1];
            foreach (var part in near.Parts) for (int l = 2; l < part.Index.Length; l++) part.Index[l].Clear();
            int count = s.Pieces.Count;
            s.Begin(near.Parts[0].Mat, false, FarEnd, near.Indoor);
            flat();
            s.End();
            if (s.Pieces.Count == count) return;
            var far = s.Pieces[count];
            s.Pieces.RemoveAt(count);
            foreach (var f in far.Parts)
            {
                var to = near.Parts.Find(n => n.Mat == f.Mat);
                if (to == null) { near.Parts.Add(f); continue; }
                int first = to.P.Count;
                to.P.AddRange(f.P); to.N.AddRange(f.N); to.Uv.AddRange(f.Uv); to.Tan.AddRange(f.Tan);
                for (int l = 2; l < to.Index.Length; l++) foreach (int i in f.Index[l]) to.Index[l].Add(first + i);
            }
            near.Min = Vector3.Min(near.Min, far.Min); near.Max = Vector3.Max(near.Max, far.Max);
        }

        /// <summary>A straight run of a conduit or line far off: one quad that looks out of the wall.</summary>
        private static void Strip(DetailSink s, Vector3 a, Vector3 b, float wide)
        {
            Vector3 side = Vector3.Cross(Vector3.forward, b - a).normalized * (wide * 0.5f);
            for (int l = 2; l < s.Levels; l++) if (s.Level(l)) s.Quad(a - side, a + side, b + side, b - side, Vector3.forward);
        }

        /// <summary>A box or a guard far off: without its back.</summary>
        private static void Slabs(DetailSink s, Vector3 c, Vector3 size, Quaternion q)
        {
            for (int l = 2; l < s.Levels; l++) DetailKit.One(s, l, c, size, q, DetailKit.Faces.Back);
        }

        private static DetailRng Rng(DetailPlace p) => new DetailRng(p.Fixes.Count > 0 ? p.Fixes[0].wall.Seed : 1, 4400 + Mathf.RoundToInt(p.At.x * 10f));

        // ------------------------------------------------------------------------------------------------ roller shutters

        private static void Shutter(DetailSink s, DetailPlace p)
        {
            bool door = p.Model.Id == "shutdoor";
            var rng = Rng(p);
            float S = p.Scale, z0 = p.Out;
            // the box of the roll as the model has it: (z, y) of its end
            float hw = (door ? 0.54f : 1.05f) * S, yb = (door ? 2.1f : 1.551f) * S, ym = (door ? 2.2f : 1.651f) * S, yt = (door ? 2.4f : 1.851f) * S;
            float zs = (door ? 0.168f : 0.198f) * S + z0, zf = (door ? 0.253f : 0.298f) * S + z0, front = door ? 0.0142f * S + z0 : 0.014f + z0;
            float floor = p.Floor - p.At.y;

            if (!door)
            {
                Held(s, p, DetailMat.Concrete, -hw - 0.075f, -0.09f, hw + 0.075f, 0.01f);
                DetailKit.ChippedBox(s, V(0f, -0.036f, 0.028f), V(hw * 2f + 0.15f, 0.07f, 0.056f), Q, 0.008f, rng.Int(0, 10000));
                // the drip groove: a lip under the front edge
                DetailKit.Box(s, V(0f, -0.0752f, 0.0488f), V(hw * 2f + 0.14f, 0.008f, 0.010f));
                s.End();
            }
            else
            {
                Held(s, p, DetailMat.DarkMetal, -0.7f, 0f, 0.7f, 0.05f, FarEnd);
                DetailKit.Box(s, V(0f, 0.006f, 0.030f), V(1.4f, 0.012f, 0.058f), 0.004f, DetailKit.Faces.Bottom | DetailKit.Faces.Back);
                for (int i = 0; i < 4; i += 3) { DetailKit.Bolt(s, V(-0.63f + i * 0.42f, 0.012f, 0.033f), Vector3.up, 0.012f, false, 0f, rng.Range(0f, 1f)); }
                s.End();
                Far(s, () => Slabs(s, V(0f, 0.006f, 0.030f), V(1.4f, 0.012f, 0.058f), Q));
                // angle guards in front of the guides, against trolleys
                int bent = rng.Chance(0.5f) ? -1 : 1;
                for (int e = -1; e <= 1; e += 2)
                {
                    float x = e * (hw + 0.035f);
                    Held(s, p, DetailMat.Rust, x - 0.05f, 0f, x + 0.05f, 1.2f, FarEnd);
                    var lean = Quaternion.AngleAxis(e == bent ? rng.Range(0.2f, 0.5f) * -e : 0f, Vector3.forward);
                    DetailKit.Box(s, lean * V(0f, 0.575f, 0f) + V(x, 0f, 0.0028f), V(0.054f, 1.15f, 0.0056f), lean, 0.0012f, DetailKit.Faces.Back | DetailKit.Faces.Bottom);
                    DetailKit.Box(s, lean * V(-e * 0.0245f, 0.575f, 0f) + V(x, 0f, 0.030f), V(0.0055f, 1.15f, 0.05f), lean, 0.0012f, DetailKit.Faces.Back | DetailKit.Faces.Bottom);
                    for (int k = 0; k < 2; k++) DetailKit.Bolt(s, lean * V(e * 0.008f, 0.16f + k * 0.82f, 0f) + V(x, 0f, 0.0056f), Vector3.forward, 0.016f, true, 0f, rng.Range(0f, 1f));
                    s.End();
                    Far(s, () => Slabs(s, lean * V(0f, 0.575f, 0f) + V(x, 0f, 0.028f), V(0.054f, 1.15f, 0.054f), lean));
                }
            }

            // end caps of the box, with a screw at each corner
            var side = DetailKit.Facing(V(-1f, 0f, 0f), Vector3.up);
            var profile = new[] { new Vector2(0f, yb - 0.008f), new Vector2(zs + 0.003f, yb - 0.008f), new Vector2(zf + 0.008f, ym - 0.005f), new Vector2(zf + 0.008f, yt + 0.006f), new Vector2(0f, yt + 0.006f) };
            for (int e = -1; e <= 1; e += 2)
            {
                Held(s, p, DetailMat.DarkMetal, e * hw - 0.02f, yb - 0.02f, e * hw + 0.02f, yt + 0.05f);
                DetailKit.Slab(s, profile, 0.006f, V(e * (hw + 0.003f), 0f, 0f), side, 0.0015f);
                s.End();
                Held(s, p, DetailMat.DarkMetal, e * hw - 0.02f, yb - 0.02f, e * hw + 0.02f, yt + 0.05f, 14f);
                foreach (var c in new[] { new Vector2(0.03f, yb + 0.03f), new Vector2(zf - 0.035f, yt - 0.03f) })
                    DetailKit.Bolt(s, V(e * (hw + 0.006f), c.y, c.x), V(e, 0f, 0f), 0.012f, false, 0f, rng.Range(0f, 1f));
                s.End();
            }
            // flashing over the box, turned down at the front
            float w = hw * 2f + 0.035f;
            Held(s, p, DetailMat.DarkMetal, -w * 0.5f, yt - 0.02f, w * 0.5f, yt + 0.09f);
            DetailKit.Box(s, V(0f, yt + 0.008f, zf * 0.5f + 0.008f), V(w, 0.004f, zf + 0.016f), 0f, DetailKit.Faces.Back);
            DetailKit.Box(s, V(0f, yt - 0.003f, zf + 0.018f), V(w, 0.026f, 0.004f));
            DetailKit.Box(s, V(0f, yt + 0.047f, 0.002f), V(w, 0.08f, 0.004f), 0f, DetailKit.Faces.Back);
            s.End();
            // screws along the front, and the joint where two lengths of the lid meet
            Held(s, p, DetailMat.DarkMetal, -hw, ym, hw, yt, 14f);
            for (int i = -1; i <= 1; i++)
                for (int k = i == 0 ? 1 : 0; k < 2; k++) DetailKit.Bolt(s, V(i * (hw - 0.09f), k == 0 ? ym + 0.035f : yt - 0.045f, zf), Vector3.forward, 0.012f, false, 0f, rng.Range(0f, 1f));
            DetailKit.Box(s, V((door ? 0.14f : 0.36f) * hw, (ym + yt) * 0.5f, zf + 0.001f), V(0.04f, yt - ym - 0.008f, 0.003f), 0f, DetailKit.Faces.Back);
            s.End();

            // hasp and padlock near the foot of the curtain
            float lx = 0.3f * hw, ly = 0.105f;
            Held(s, p, DetailMat.DarkMetal, lx - 0.08f, 0.02f, lx + 0.08f, 0.16f, 14f);
            DetailKit.Box(s, V(lx, ly, front + 0.002f), V(0.09f, 0.035f, 0.004f), 0.001f, DetailKit.Faces.Back);
            DetailKit.Tube(s, new[] { V(lx - 0.012f, ly - 0.022f, front + 0.012f), V(lx - 0.012f, ly + 0.008f, front + 0.012f), V(lx + 0.012f, ly + 0.008f, front + 0.012f), V(lx + 0.012f, ly - 0.022f, front + 0.012f) }, 0.0035f, 0.011f, false, 6);
            DetailKit.Box(s, V(lx, ly - 0.042f, front + 0.012f), V(0.045f, 0.042f, 0.016f), 0.003f);
            s.End();

            // key switch beside the right jamb, fed from the end of the box
            float kx = -(hw + 0.14f), ky = floor + 1.35f;
            Held(s, p, DetailMat.DarkMetal, kx - 0.06f, ky - 0.08f, kx + 0.06f, ky + 0.08f, FarEnd);
            DetailKit.Box(s, V(kx, ky, 0.0225f), V(0.085f, 0.125f, 0.045f), 0.005f, DetailKit.Faces.Back);
            DetailKit.Drum(s, V(kx, ky + 0.012f, 0.045f), Vector3.forward, 0.013f, 0.008f, 0.002f, 10, false);
            DetailKit.Box(s, V(kx, ky + 0.012f, 0.0535f), V(0.003f, 0.012f, 0.002f));
            for (int i = -1; i <= 1; i += 2) DetailKit.Bolt(s, V(kx + i * 0.028f, ky + i * 0.048f, 0.045f), Vector3.forward, 0.007f, false, 0f, rng.Range(0f, 1f));
            s.End();
            Far(s, () => Slabs(s, V(kx, ky, 0.0225f), V(0.085f, 0.125f, 0.045f), Q));
            float top = Mathf.Min(Mathf.Max(yb + 0.13f, floor + 2.24f), yt - 0.03f);
            Held(s, p, DetailMat.DarkMetal, kx - 0.04f, ky, -hw, top + 0.03f, FarEnd);
            Conduit(s, new[] { V(kx, ky + 0.06f, 0.014f), V(kx, top, 0.014f), V(kx, top, 0.044f), V(-hw - 0.006f, top, 0.044f) }, 0.035f);
            for (float y = ky + 0.25f; y < top - 0.1f; y += 0.55f) Saddle(s, V(kx, y, 0f), Vector3.up);
            Gland(s, V(-hw - 0.006f, top, 0.044f), V(-1f, 0f, 0f));
            Gland(s, V(kx, ky + 0.0625f, 0.014f), Vector3.up);
            s.End();
            Far(s, () =>
            {
                Strip(s, V(kx, ky + 0.06f, 0.024f), V(kx, top + 0.01f, 0.024f), 0.022f);
                Strip(s, V(kx, top, 0.054f), V(-hw - 0.006f, top, 0.054f), 0.022f);
            });
        }

        // ------------------------------------------------------------------------------------------------ conduits

        private static void Conduit(DetailSink s, Vector3[] path, float bend = 0.04f, float radius = 0.01f) => DetailKit.Tube(s, path, radius, bend, false, 6);

        /// <summary>Strap over a conduit on the wall. <paramref name="at"/> on the face, <paramref name="along"/> the conduit.</summary>
        private static void Saddle(DetailSink s, Vector3 at, Vector3 along)
        {
            var q = Quaternion.FromToRotation(Vector3.up, along);
            Vector3 x = q * Vector3.right;
            DetailKit.Box(s, at + V(0f, 0f, 0.0255f), along * 0.018f + Abs(x) * 0.026f + V(0f, 0f, 0.004f), 0f, DetailKit.Faces.Back);
            for (int e = -1; e <= 1; e += 2)
            {
                DetailKit.Box(s, at + x * (e * 0.0115f) + V(0f, 0f, 0.012f), along * 0.018f + Abs(x) * 0.003f + V(0f, 0f, 0.024f), 0f, DetailKit.Faces.Back);
            }
        }

        private static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));

        /// <summary>Threaded collar where a conduit enters a box.</summary>
        private static void Gland(DetailSink s, Vector3 at, Vector3 axis) => DetailKit.Drum(s, at - axis * 0.004f, axis, 0.0145f, 0.022f, 0.002f, 8, true);

        /// <summary>Conduit from the top of a device up to a junction box, from there into the wall; the power box also has one to the floor.</summary>
        private static void Feed(DetailSink s, DetailPlace p)
        {
            var rng = Rng(p);
            string id = p.Model.Id;
            float S = p.Scale, top = FeedTop(id) * S, x = p.FeedX;
            if (id == "camera")
            {
                // out of the gland of the model, down beside the arm (which ends at x 0.041) and into the box under it
                var flex = new[] { V(0.033f, -0.006f, 0.19f), V(0.065f, -0.03f, 0.17f), V(0.07f, -0.11f, 0.07f), V(0.066f, -0.152f, 0.038f), V(x, -0.18f, 0.022f) };
                Held(s, p, DetailMat.DarkMetal, Mathf.Min(-0.05f, x - 0.04f), -0.24f, Mathf.Max(0.11f, x + 0.04f), 0.02f, FarEnd);
                DetailKit.Tube(s, flex, 0.004f, 0.025f, false, 6);
                DetailKit.Box(s, V(x, -0.19f, 0.0175f), V(0.07f, 0.07f, 0.035f), 0.004f, DetailKit.Faces.Back);
                s.End();
                Far(s, () =>
                {
                    for (int i = 0; i + 1 < flex.Length; i++) Strip(s, flex[i], flex[i + 1], 0.01f);
                    Slabs(s, V(x, -0.19f, 0.0175f), V(0.07f, 0.07f, 0.035f), Q);
                });
                top = -0.155f;
            }
            if (p.FeedUp <= 0f) return;
            float end = top + p.FeedUp, jx = x + Mathf.Round(rng.Bell()) * 0.01f;
            Held(s, p, DetailMat.DarkMetal, Mathf.Min(x, 0f) - 0.06f, Mathf.Max(top - 0.02f, -0.5f), Mathf.Max(x, id == "tube" ? 0.45f : 0f) + 0.06f, end + 0.11f, FarEnd);
            if (id == "tube")
            {
                // out of the end of the lamp and up
                Conduit(s, new[] { V(0.456f * S, 0f, 0.014f), V(x, 0f, 0.014f), V(x, end, 0.014f) });
                Gland(s, V(0.458f * S, 0f, 0.014f), Vector3.right);
            }
            else
            {
                Conduit(s, new[] { V(x, top - 0.01f, 0.014f), V(x, end, 0.014f) });
                Gland(s, V(x, top, 0.014f), Vector3.up);
            }
            int skip = rng.Int(0, 7);
            for (int i = 0; i * 0.55f + 0.2f < p.FeedUp - 0.08f; i++) if (i != skip) Saddle(s, V(x, top + 0.2f + i * 0.55f + rng.Range(-0.03f, 0.03f), 0f), Vector3.up);
            // junction box with its lid, and the way into the wall
            Gland(s, V(x, end, 0.014f), Vector3.up);
            DetailKit.Box(s, V(jx, end + 0.052f, 0.017f), V(0.08f, 0.08f, 0.034f), 0.004f, DetailKit.Faces.Back);
            DetailKit.Box(s, V(jx, end + 0.052f, 0.037f), V(0.086f, 0.086f, 0.006f), 0.002f, DetailKit.Faces.Back);
            for (int i = -1; i <= 1; i += 2) DetailKit.Bolt(s, V(jx + i * 0.029f, end + 0.052f + i * 0.029f, 0.04f), Vector3.forward, 0.008f, false, 0f, rng.Range(0f, 1f));
            s.End();
            Far(s, () =>
            {
                if (id == "tube") Strip(s, V(0.456f * S, 0f, 0.024f), V(x, 0f, 0.024f), 0.02f);
                Strip(s, V(x, id == "tube" ? 0f : top, 0.024f), V(x, end, 0.024f), 0.02f);
                Slabs(s, V(jx, end + 0.052f, 0.02f), V(0.086f, 0.086f, 0.04f), Q);
            });
            if (p.FeedDown > 0f)
            {
                float lo = top - 2f * FeedTop(id) * S - p.FeedDown;       // the box is as high below its middle as above
                float hi = -FeedTop(id) * S;
                Held(s, p, DetailMat.DarkMetal, x - 0.05f, hi - p.FeedDown, x + 0.05f, hi, FarEnd);
                Conduit(s, new[] { V(x, hi + 0.01f, 0.014f), V(x, hi - p.FeedDown - 0.02f, 0.014f) });
                Gland(s, V(x, hi, 0.014f), Vector3.down);
                for (float y = hi - 0.14f; y > hi - p.FeedDown + 0.1f; y -= 0.5f) Saddle(s, V(x, y, 0f), Vector3.up);
                DetailKit.Drum(s, V(x, hi - p.FeedDown, 0.014f), Vector3.up, 0.022f, 0.018f, 0.004f, 8, false);
                s.End();
                Far(s, () => Strip(s, V(x, hi, 0.024f), V(x, hi - p.FeedDown, 0.024f), 0.02f));
            }
        }

        internal static float FeedTop(string id)
        {
            switch (id)
            {
                case "powerbox": return 0.252f;
                case "alarm": return 0.072f;
                case "walllamp": return 0.215f;
                case "seclight": return 0.266f;
                case "flood": return 0.090f;
                default: return 0f;
            }
        }

        // ------------------------------------------------------------------------------------------------ aircon

        private static void Aircon(DetailSink s, DetailPlace p)
        {
            var rng = Rng(p);
            Held(s, p, DetailMat.DarkMetal, -0.56f, -0.64f, -0.24f, 0.02f, FarEnd);
            float[] y = { -0.19f, -0.255f }, r = { 0.0175f, 0.014f }, out_ = { -0.485f, -0.445f };
            // into the wall before they could get near anyone's head
            float low = Mathf.Max(-0.575f, p.Floor - p.At.y + 2.24f);
            for (int i = 0; i < 2; i++)
            {
                Vector3 a = V(out_[i], y[i], 0.13f), b = V(out_[i], y[i] - 0.13f, 0.042f);
                // out of the underside of the unit, then sideways
                float x0 = -0.31f + i * 0.05f;
                DetailKit.Tube(s, new[] { V(x0, 0.01f, 0.16f), V(x0, y[i], 0.14f), a, b, V(out_[i], low, 0.042f), V(out_[i], low, -0.01f) }, r[i], 0.045f, false, 8);
                // tape around the lagging, on the straight part between the two bends
                for (int k = 0; k < 2; k++) DetailKit.Drum(s, Vector3.Lerp(a, b, 0.36f + k * 0.3f + i * 0.05f), b - a, r[i] + 0.002f, 0.024f, 0.001f, 8, false);
            }
            DetailKit.Box(s, V(-0.465f, low, 0.01f), V(0.14f, 0.1f, 0.02f), 0.006f, DetailKit.Faces.Back);
            for (int i = -1; i <= 1; i += 2) DetailKit.Bolt(s, V(-0.465f + i * 0.055f, low + 0.035f, 0.02f), Vector3.forward, 0.008f, false, 0f, rng.Range(0f, 1f));
            s.End();
            Far(s, () =>
            {
                for (int i = 0; i < 2; i++)
                {
                    float x0 = -0.31f + i * 0.05f, w = r[i] * 2f;
                    Strip(s, V(x0, 0.01f, 0.16f), V(x0, y[i], 0.14f), w);
                    Strip(s, V(x0 + r[i], y[i], 0.135f), V(out_[i] - r[i], y[i], 0.13f), w);
                    Strip(s, V(out_[i], y[i], 0.13f), V(out_[i], y[i] - 0.13f, 0.06f), w);
                    Strip(s, V(out_[i], y[i] - 0.13f, 0.06f), V(out_[i], low, 0.06f), w);
                }
                Slabs(s, V(-0.465f, low, 0.01f), V(0.14f, 0.1f, 0.02f), Q);
            });
            // drain hose, loose end below, one clip
            Held(s, p, DetailMat.DarkMetal, -0.11f, -0.65f, 0.03f, -0.4f, FarEnd);
            DetailKit.Tube(s, new[] { V(-0.059f, -0.45f, 0.165f), V(-0.059f, -0.47f, 0.135f), V(-0.059f, -0.475f, 0.018f), V(-0.066f, -0.64f, 0.018f) }, 0.008f, 0.02f, true, 8);
            Saddle(s, V(-0.063f, -0.595f, 0f), Vector3.up);
            s.End();
            Far(s, () => Strip(s, V(-0.059f, -0.47f, 0.03f), V(-0.066f, -0.64f, 0.03f), 0.016f));
        }

        // ------------------------------------------------------------------------------------------------ duct

        /// <summary>Cantilevers from the wall over the rods of the model, a nut on each rod, and its open end turned up through the roof.</summary>
        private static void Duct(DetailSink s, DetailPlace p)
        {
            // face frame: the axis of the duct is at z = p.Out, y = -1.053
            float axis = -1.053f, r = 0.185f, z = p.Out;   // the body; only the fan end is wider
            // where the model has its own rods, cross bars and clamp
            float[] rods = { -2.054f, -0.634f, 0.785f, 2.206f };
            var up = Vector3.up;
            foreach (float x in rods)
            {
                Held(s, p, DetailMat.Rust, x - 0.06f, -0.56f, x + 0.06f, 0.07f);
                DetailKit.Bar(s, DetailSection.L(0.05f, 0.05f, 0.005f), V(x - 0.025f, -0.005f, 0f), V(x - 0.025f, -0.005f, z + 0.14f), up);
                DetailKit.Bar(s, DetailSection.L(0.04f, 0.04f, 0.004f), V(x - 0.02f, -0.50f, 0.008f), V(x - 0.02f, -0.012f, z - 0.16f), up);
                DetailKit.Box(s, V(x, -0.24f, 0.004f), V(0.1f, 0.6f, 0.008f), 0.0015f, DetailKit.Faces.Back);
                for (int j = -1; j <= 1; j += 2) DetailKit.Bolt(s, V(x + j * 0.028f, -0.24f + j * 0.25f, 0.008f), Vector3.forward, 0.018f, true, 0f, j * 0.6f);
                s.End();
                Held(s, p, DetailMat.DarkMetal, x - 0.04f, -0.6f, x + 0.04f, 0.06f, 14f);
                for (int e = -1; e <= 1; e += 2)
                {
                    float rz = z + e * 0.105f;
                    // a threaded rod over the thin one of the model, its nut bearing on the flat of the angle
                    DetailKit.Rod(s, V(x, 0.018f, rz), V(x, -0.6f, rz), 0.006f, true, 6);
                    DetailKit.Drum(s, V(x, 0f, rz), up, 0.013f, 0.012f, 0.002f, 6, true);
                }
                s.End();
            }
            if (!p.Elbow || p.Host == null) return;
            // the roof underside, in y of this frame
            float yr = p.Host.Centre.y - p.Host.Size.y * 0.5f - p.Side.World(p.At.x, p.At.y, 0f).y;
            if (yr < axis + 0.6f) return;
            Held(s, p, DetailMat.Sheet, 3.6f, axis - 0.25f, 4.35f, 0.2f);
            DetailKit.Tube(s, new[] { V(3.6f, axis, z), V(4.0f, axis, z), V(4.0f, yr + 0.01f, z) }, r, 0.36f, false, 12);
            s.End();
            // rolled seams at the joints
            Held(s, p, DetailMat.Sheet, 3.6f, axis - 0.25f, 4.35f, 0.2f, 14f);
            foreach (var (at, dir) in new[] { (V(3.62f, axis, z), V(1f, 0f, 0f)), (V(4.0f, axis + 0.38f, z), up), (V(4.0f, yr - 0.16f, z), up) })
                DetailKit.Lathe(s, at, dir, new[] { new Vector2(r - 0.002f, -0.022f), new Vector2(r + 0.012f, -0.012f), new Vector2(r + 0.012f, 0.012f), new Vector2(r - 0.002f, 0.022f) }, 16);
            s.End();
            // the collar where it goes through
            Held(s, p, DetailMat.DarkMetal, 3.6f, axis - 0.25f, 4.35f, 0.2f, 14f);
            DetailKit.Flange(s, V(4.0f, yr - 0.012f, z), up, 0.28f, 0.012f, 8, 0.018f, r + 0.002f);
            s.End();
        }

        // ------------------------------------------------------------------------------------------------ hall lamp

        /// <summary>Rod from the lamp to an angle under the roof, and its flex.</summary>
        private static void LampRod(DetailSink s, DetailPlace p)
        {
            float yr = p.Host.Centre.y - p.Host.Size.y * 0.5f - p.ToWorld.GetColumn(3).y;
            if (yr < 0.03f) return;
            s.AtWorld(p.ToWorld);
            s.Begin(DetailMat.DarkMetal, false, 0f, true);
            p.Side.Fix(s, Rect.MinMaxRect(Mathf.Clamp(p.At.x - 0.5f, 0f, p.Side.Length - 1f), p.Side.Height - 0.4f, Mathf.Clamp(p.At.x + 0.5f, 1f, p.Side.Length), p.Side.Height));
            DetailKit.Rod(s, V(0f, -0.02f, 0f), V(0f, yr, 0f), 0.007f, false, 6);
            DetailKit.Drum(s, V(0f, -0.004f, 0f), Vector3.up, 0.024f, 0.03f, 0.005f, 8, false);
            DetailKit.Box(s, V(0f, yr - 0.003f, 0f), V(1f, 0.005f, 0.05f));
            DetailKit.Box(s, V(0f, yr - 0.028f, 0.0225f), V(1f, 0.05f, 0.005f));
            for (int e = -1; e <= 1; e += 2) DetailKit.Bolt(s, V(e * 0.42f, yr - 0.028f, 0.025f), Vector3.forward, 0.012f, true, 0f, e * 0.6f);
            DetailKit.Cable(s, V(0.02f, -0.02f, 0f), V(0.34f, yr - 0.01f, 0f), Mathf.Min(0.1f, yr * 0.3f), 0.005f);
            s.End();
        }

        // ------------------------------------------------------------------------------------------------ fluorescent tube

        /// <summary>The batten behind the tube with its end caps and clips.</summary>
        private static void Batten(DetailSink s, DetailPlace p)
        {
            Held(s, p, DetailMat.Sheet, -0.49f, -0.05f, 0.49f, 0.05f);
            DetailKit.Box(s, V(0f, 0f, 0.0135f), V(0.93f, 0.072f, 0.027f), 0.006f, DetailKit.Faces.Back);
            s.Mat(DetailMat.DarkMetal);
            for (int e = -1; e <= 1; e += 2)
            {
                DetailKit.Box(s, V(e * 0.468f, 0f, 0.028f), V(0.022f, 0.08f, 0.056f), 0.004f, DetailKit.Faces.Back);
                DetailKit.Box(s, V(e * 0.27f, 0f, p.Out + 0.035f), V(0.014f, 0.05f, 0.005f), 0.001f);
                for (int k = -1; k <= 1; k += 2) DetailKit.Box(s, V(e * 0.27f, k * 0.0235f, p.Out + 0.016f), V(0.014f, 0.004f, 0.034f));
            }
            s.End();
        }

        // ------------------------------------------------------------------------------------------------ crane

        private static void Pendant(DetailSink s, DetailPlace p)
        {
            float S = p.Scale, bottom = -5.13f * S + 0.06f, top = bottom + 0.3f;
            float x = -0.55f * S, z = -0.3f * S;
            s.AtWorld(p.ToWorld);
            s.Begin(DetailMat.DarkMetal, false, 0f, true);
            // it hangs with the crane
            foreach (var (wall, area) in p.Fixes) s.Fix(wall, area);
            DetailKit.Tube(s, new[] { V(x, -2.3f * S, z), V(x, top, z) }, 0.008f, 0f, false, 8);
            DetailKit.Box(s, V(x, bottom + 0.15f, z), V(0.09f, 0.3f, 0.075f), 0.012f);
            DetailKit.Drum(s, V(x, top, z), Vector3.up, 0.016f, 0.035f, 0.004f, 8, false);
            for (int f = -1; f <= 1; f += 2)
            {
                Vector3 n = V(0f, 0f, f);
                for (int i = 0; i < 6; i++) DetailKit.Drum(s, V(x + ((i & 1) == 0 ? -0.022f : 0.022f), bottom + 0.075f + (i / 2) * 0.055f, z + f * 0.0375f), n, 0.014f, 0.01f, 0.002f, 8, false);
                DetailKit.Drum(s, V(x, bottom + 0.25f, z + f * 0.0375f), n, 0.021f, 0.018f, 0.005f, 10, false);
            }
            s.End();
        }

        /// <summary>Bare conductor bars behind one runway beam, on arms.</summary>
        private static void Conductors(DetailSink s, DetailSide side, float x0, float x1, float rail, float z, float l0, float l1)
        {
            s.Begin(DetailMat.DarkMetal, false, 14f, true);
            side.Fix(s, Rect.MinMaxRect(Mathf.Min(l0, l1), rail - 0.35f, Mathf.Max(l0, l1), rail));
            float bz = z - 0.165f;
            for (int i = 0; i < 3; i++) DetailKit.Box(s, V((x0 + x1) * 0.5f, rail - 0.06f - i * 0.06f, bz), V(x1 - x0, 0.025f, 0.015f));
            for (float x = x0 + 0.5f; x < x1; x += 1.8f)
            {
                DetailKit.Box(s, V(x, rail - 0.12f, bz - 0.014f), V(0.03f, 0.14f, 0.012f), 0.002f);
                DetailKit.Box(s, V(x, rail - 0.12f, (bz + z - 0.09f) * 0.5f - 0.007f), V(0.03f, 0.01f, z - 0.09f - bz + 0.014f));
            }
            s.End();
        }
    }
}
