using LR2.Core;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// B424 (third look: "from every direction within about 60 degrees a hole is a bright point when it is bright behind it"). Near by, the
    /// opening in the sheet does that by itself: one looks through it. From about 3 m on it is only one or two pixels wide and the picture's
    /// smoothing rubs it out. Then a point of one pixel is drawn in the opening, as bright as what lies behind it in the line of the eye:
    /// the sky, or ground in the sun; nothing when a wall in the shade, a timber or a soldier is behind it.
    /// </summary>
    public sealed partial class LR2HoleLight
    {
        private const int AsksAFrame = 10;
        private const float PointFrom = 2.2f, PointFull = 4.5f, PointMost = 45f;
        private int _ask;
        /// <summary>For the check: points drawn last frame because it is bright behind the hole.</summary>
        public static int Gleams;

        private void Points(Camera cam, Vector3 eye, Vector3 right, Vector3 up, bool haveBodies)
        {
            Gleams = 0;
            int n = s_lit.Count;
            if (n == 0) return;
            float share = _sun != null && _sun.isActiveAndEnabled ? Mathf.Clamp01(_sun.intensity / Mathf.Max(1f, _sunMost)) : 0f;
            float day = 0.10f + 0.90f * Mathf.Sqrt(share);
            Vector3 toSun = _sun != null ? -_sun.transform.forward : Vector3.up, view = cam.transform.forward;
            float pixel = 2f * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Max(1, cam.pixelHeight);
            float follow = Mathf.Clamp01(Time.unscaledDeltaTime * 10f);
            int asks = 0, first = _ask;
            for (int i = 0; i < n; i++)
            {
                int at = (first + i) % n;
                var lit = s_lit[at];
                var h = lit.hole;
                var p = lit.panel;
                if (lit.gone || h.kind == LR2SheetWalls.Dent || !LR2SheetWalls.Shown(h)) continue;
                Vector3 on = p.At(h.su, h.sv, 0f), look = on - eye;
                float d2 = look.sqrMagnitude;
                if (d2 < PointFrom * PointFrom || d2 > PointMost * PointMost || Vector3.Dot(look, view) < 0f) { lit.shown = 0f; continue; }
                float far = Mathf.Sqrt(d2);
                look /= far;
                float square = Vector3.Dot(look, p.normal);
                int side = square < 0f ? 1 : -1;
                float open = Mathf.Clamp01((Mathf.Abs(square) - 0.34f) / 0.16f);       // the thickness of the lip closes it past 65 degrees
                if (open <= 0f) { lit.shown = 0f; continue; }
                if (asks < AsksAFrame)
                {
                    asks++; _ask = (at + 1) % n;
                    lit.behind = Behind(lit, look, toSun, share, out lit.sky);
                }
                lit.shown = Mathf.MoveTowards(lit.shown, lit.behind, follow);
                float a = lit.shown * day * open * Mathf.Clamp01((far - PointFrom) / (PointFull - PointFrom)) * Mathf.Clamp01((PointMost - far) / 12f);
                if (a < 0.03f) continue;
                Vector3 from = p.Middle(h, side);
                if (haveBodies)
                {
                    bool cut = false;
                    for (int k = 0; k < _bodies.Count && !cut; k++)
                    {
                        var body = _bodies[k];
                        cut = (body.at - from).sqrMagnitude < 36f && Cut(from, look, 6f, body.a, body.b, body.radius, out _);
                    }
                    if (cut) continue;
                }
                // never wider than the opening while that is more than a pixel; smaller than a pixel: one pixel, and fainter
                float half = h.r * 0.95f, least = far * pixel * 1.35f;
                if (half < least) { a *= Mathf.Lerp(1f, half / least, 0.5f); half = least; }
                var col = lit.sky ? new Color(0.88f, 0.94f, 1f) : new Color(1f, 0.93f, 0.82f);
                // the soft edge and the picture's smoothing take most of so small a point
                float power = 2.6f;
                col = new Color(col.r * power, col.g * power, col.b * power, Mathf.Min(1f, a));
                _points.Quad(from - look * 0.012f, right * half, up * half, col);
                Gleams++;
            }
        }

        /// <summary>How bright it is behind a hole in the line of the eye: the sky 1, ground or a wall in the sun a little over half.</summary>
        private float Behind(Lit lit, Vector3 look, Vector3 toSun, float share, out bool sky)
        {
            sky = false;
            var p = lit.panel;
            var h = lit.hole;
            if (p.cells != null && (p.wood ? p.cells.GoneAt(h.su, h.sv) : p.cells.GoneSoft(h.su, h.sv) < 0f)) return 0f;
            if (p.FrameStops(h, -look, out Vector3 outside)) return 0f;
            if (!Physics.Raycast(outside, look, out var hit, 70f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
            {
                sky = look.y > -0.05f;
                return sky ? 1f : 0.45f;
            }
            float faces = Vector3.Dot(hit.normal, toSun);
            if (faces < 0.05f || share < 0.05f || !Open(hit.point + hit.normal * 0.03f, toSun, 120f)) return 0.08f;
            return 0.4f + 0.35f * faces;
        }
    }
}
