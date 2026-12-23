using System;
using System.Collections.Generic;
using UnityEngine;

namespace LR2.World.Detail
{
    /// <summary>The cross-section of a bar, for <see cref="DetailKit.Sweep"/>. Seen along the way of the bar: x to the right, y along the
    /// "up" of the sweep; metres, origin in the middle of the outer box unless said otherwise.</summary>
    public sealed class DetailSection
    {
        /// <summary>Outline, counter-clockwise.</summary>
        public readonly Vector2[] Outline;
        /// <summary>The plain shape for far levels.</summary>
        public readonly Vector2[] Hull;
        /// <summary>Depth of what the plain shape leaves out.</summary>
        public readonly float Recess;

        public DetailSection(Vector2[] outline, Vector2[] hull = null, float recess = 0f)
        {
            float a = 0f;
            for (int i = 0, j = outline.Length - 1; i < outline.Length; j = i++) a += outline[j].x * outline[i].y - outline[i].x * outline[j].y;
            if (a < 0f) { outline = (Vector2[])outline.Clone(); Array.Reverse(outline); }
            Outline = outline; Hull = hull ?? outline; Recess = recess;
        }

        private static Vector2 P(float x, float y) => new Vector2(x, y);
        private static Vector2[] Rect(float x0, float y0, float x1, float y1) => new[] { P(x0, y0), P(x1, y0), P(x1, y1), P(x0, y1) };

        /// <summary>IPE, HEA, HEB: height along y, flanges along x. IPE 300: 0.300, 0.150, 0.0071, 0.0107; HEB 300: 0.300, 0.300, 0.011, 0.019.</summary>
        public static DetailSection I(float h, float b, float web, float flange)
        {
            float x = b * 0.5f, y = h * 0.5f, w = web * 0.5f, f = y - flange, r = Mathf.Min(flange, x * 0.2f);
            return new DetailSection(new[] { P(-x, -y), P(x, -y), P(x, -f), P(w + r, -f), P(w, -f + r), P(w, f - r), P(w + r, f), P(x, f),
                P(x, y), P(-x, y), P(-x, f), P(-w - r, f), P(-w, f - r), P(-w, -f + r), P(-w - r, -f), P(-x, -f) }, Rect(-x, -y, x, y), x - w);
        }
        /// <summary>Channel, open to +x. UPN 200: 0.200, 0.075, 0.0085, 0.0115.</summary>
        public static DetailSection U(float h, float b, float web, float flange)
        {
            float x = b * 0.5f, y = h * 0.5f;
            return new DetailSection(new[] { P(-x, -y), P(x, -y), P(x, -y + flange), P(-x + web, -y + flange), P(-x + web, y - flange), P(x, y - flange), P(x, y), P(-x, y) },
                Rect(-x, -y, x, y), b - web);
        }
        /// <summary>Angle; its outer corner is the origin, the legs run along +x and +y.</summary>
        public static DetailSection L(float legX, float legY, float t)
            => new DetailSection(new[] { P(0f, 0f), P(legX, 0f), P(legX, t), P(t, t), P(t, legY), P(0f, legY) }, new[] { P(0f, 0f), P(legX, 0f), P(0f, legY) }, Mathf.Min(legX, legY) * 0.5f);
        /// <summary>T, flange on top.</summary>
        public static DetailSection T(float h, float b, float web, float flange)
        {
            float x = b * 0.5f, y = h * 0.5f, w = web * 0.5f;
            return new DetailSection(new[] { P(-w, -y), P(w, -y), P(w, y - flange), P(x, y - flange), P(x, y), P(-x, y), P(-x, y - flange), P(-w, y - flange) },
                new[] { P(-w, -y), P(w, -y), P(x, y), P(-x, y) }, x - w);
        }
        /// <summary>Cold-formed C with lips, open to +x. Purlin C 200: 0.200, 0.065, 0.020, 0.002.</summary>
        public static DetailSection C(float h, float b, float lip, float t)
        {
            float x = b * 0.5f, y = h * 0.5f;
            return new DetailSection(new[] { P(-x, -y), P(x, -y), P(x, -y + lip), P(x - t, -y + lip), P(x - t, -y + t), P(-x + t, -y + t),
                P(-x + t, y - t), P(x - t, y - t), P(x - t, y - lip), P(x, y - lip), P(x, y), P(-x, y) }, Rect(-x, -y, x, y), b - t);
        }
        /// <summary>Cold-formed Z purlin. Z 200: 0.200, 0.065, 0.002.</summary>
        public static DetailSection Z(float h, float b, float t)
        {
            float y = h * 0.5f, w = t * 0.5f;
            return new DetailSection(new[] { P(-w, -y), P(b, -y), P(b, -y + t), P(w, -y + t), P(w, y), P(-b, y), P(-b, y - t), P(-w, y - t) },
                new[] { P(-w, -y), P(b, -y), P(w, y), P(-b, y) }, b);
        }
        public static DetailSection Box(float w, float h) => new DetailSection(Rect(-w * 0.5f, -h * 0.5f, w * 0.5f, h * 0.5f));
        /// <summary>A box whose edges are cut off.</summary>
        public static DetailSection Bar(float w, float h, float cut)
        {
            float x = w * 0.5f, y = h * 0.5f;
            return new DetailSection(new[] { P(-x + cut, -y), P(x - cut, -y), P(x, -y + cut), P(x, y - cut), P(x - cut, y), P(-x + cut, y), P(-x, y - cut), P(-x, -y + cut) }, Rect(-x, -y, x, y), cut * 0.7f);
        }
        /// <summary>Door or window frame with a rebate: width along x (into the opening is +x), depth along y.</summary>
        public static DetailSection Rebate(float width, float depth, float rebateWidth, float rebateDepth)
        {
            float x = width * 0.5f, y = depth * 0.5f;
            return new DetailSection(new[] { P(-x, -y), P(x, -y), P(x, y - rebateDepth), P(x - rebateWidth, y - rebateDepth), P(x - rebateWidth, y), P(-x, y) }, Rect(-x, -y, x, y), Mathf.Min(rebateWidth, rebateDepth));
        }
        /// <summary>Half-round gutter of sheet, open to +y; origin in the middle of its rim.</summary>
        public static DetailSection HalfRound(float radius, float t, int parts = 10)
        {
            var l = new Vector2[(parts + 1) * 2];
            for (int i = 0; i <= parts; i++)
            {
                float a = Mathf.PI * (1f + i / (float)parts), c = Mathf.Cos(a), s = Mathf.Sin(a);
                l[i] = P(c * radius, s * radius); l[l.Length - 1 - i] = P(c * (radius - t), s * (radius - t));
            }
            return new DetailSection(l, new[] { P(-radius, 0f), P(-radius * 0.6f, -radius * 0.85f), P(radius * 0.6f, -radius * 0.85f), P(radius, 0f) }, radius * 0.8f);
        }

        internal Vector2[] For(float error) => Recess > 0f && Recess < error ? Hull : Outline.Length <= 4 ? Outline : DetailKit.Simplify(Outline, error * 0.5f, true);
    }
}
