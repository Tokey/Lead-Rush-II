using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World
{
    /// <summary>
    /// 12-22 (owner: "during dark times, the players are hard to see"), for the picture part <c>dark</c> of <see cref="LR2PairShots"/>: how
    /// far a soldier stands off what is around him. The pipeline itself draws which pixels show him, against the depth of the same frame, so
    /// what a wall, a post or the own gun covers does not count. It draws everything on the layer of <see cref="LR2SoldierRim"/>: the mask
    /// is also the proof of what that light can touch.
    /// </summary>
    internal sealed class LR2ContrastProbe : MonoBehaviour
    {
        /// <summary>One soldier against the ring of background around him. Contrasts are differences of light, as a share of the ring's light.</summary>
        internal struct Reading
        {
            public int pixels, tall;
            /// <summary>His mean against the mean of the ring: 0 the same, -0.5 half as bright, 1 twice as bright.</summary>
            public float weber;
            /// <summary>Root mean square over his pixels: also counts when one half of him is darker and the other lighter.</summary>
            public float rms;
            /// <summary>Share of his outline that differs by half or more from the background beside it.</summary>
            public float edge;
            /// <summary>The root mean square of the ring itself: the pattern he has to stand off.</summary>
            public float clutter;
            /// <summary>Values of the screen, 0 to 1: his mean, the mean of the ring, the mean of his brightest tenth.</summary>
            public float soldier, ring, brightest;
            /// <summary>Share of the ring that is light on the screen (over 0.09): what <see cref="LR2SoldierRim"/> should have found round him.</summary>
            public float light;
        }

        private const double Flare = 0.0017;        // a dim room on the screen (0.5 cd/m2 on one of 300), as a share of white
        private const double Lit = 0.0085;          // the light of the value 0.09

        /// <summary>The camera that is measured, and whether the mask is drawn at all.</summary>
        internal Camera view;
        internal bool on;

        private Material _material;
        private int _pass = -1, _w, _h;
        private RTHandle _drawn;

        private sealed class MaskPass : CustomPass
        {
            public LR2ContrastProbe probe;
            private RTHandle _rt;

            protected override void Setup(ScriptableRenderContext renderContext, CommandBuffer cmd)
            {
                _rt = RTHandles.Alloc(Vector2.one, TextureXR.slices, dimension: TextureXR.dimension, colorFormat: GraphicsFormat.R8_UNorm,
                    useDynamicScale: true, name: "LR2 contrast mask");
            }

            // as LR2NeuralLook draws its own mask
            protected override void Execute(CustomPassContext ctx)
            {
                if (probe == null || !probe.on || probe._pass < 0 || ctx.hdCamera.camera != probe.view) return;
                CoreUtils.SetRenderTarget(ctx.cmd, _rt, ctx.cameraDepthBuffer, ClearFlag.Color, Color.clear);
                var state = new RenderStateBlock(RenderStateMask.Depth) { depthState = new DepthState(false, CompareFunction.LessEqual) };
                CustomPassUtils.DrawRenderers(ctx, ~0, RenderQueueType.AllOpaque, probe._material, probe._pass, state, renderingLayerMask: LR2SoldierRim.Bit);
                probe._drawn = _rt;
                probe._w = ctx.hdCamera.actualWidth;
                probe._h = ctx.hdCamera.actualHeight;
            }

            protected override void Cleanup()
            {
                if (probe != null) probe._drawn = null;
                _rt?.Release();
                _rt = null;
            }
        }

        private void Awake()
        {
            var unlit = Shader.Find("HDRP/Unlit");
            if (unlit == null) return;
            _material = new Material(unlit) { hideFlags = HideFlags.HideAndDontSave };
            _material.SetColor("_UnlitColor", new Color(1e7f, 1e7f, 1e7f, 1f));     // the exposure is taken off it, and the mask holds 0 to 1
            _pass = _material.FindPass("ForwardOnly");
            var volume = gameObject.AddComponent<CustomPassVolume>();
            volume.isGlobal = true;
            volume.injectionPoint = CustomPassInjectionPoint.BeforePostProcess;
            volume.customPasses.Add(new MaskPass { name = "LR2 contrast mask", probe = this });
        }

        private void OnDestroy() { if (_material != null) Destroy(_material); }

        /// <summary>
        /// Which pixels of a picture of <paramref name="w"/> by <paramref name="h"/> show the soldier with these bones, rows from the bottom
        /// as Texture2D keeps them; null when nothing was drawn. Call it right after the picture, while the pose is on the skeleton.
        /// <paramref name="check"/>: how many of his bones lie inside, and what else in the picture is on the layer.
        /// </summary>
        internal bool[] Read(int w, int h, IReadOnlyList<Transform> bones, out string check)
        {
            check = "no mask drawn";
            if (_drawn == null || _drawn.rt == null || _w <= 0 || _h <= 0) return null;
            var request = AsyncGPUReadback.Request(_drawn.rt, 0, 0, _w, 0, _h, 0, 1);
            request.WaitForCompletion();
            if (request.hasError) { check = "the mask did not come back"; return null; }
            var raw = request.GetData<byte>();
            // the card may keep the rows from the top or from the bottom: his bones tell which
            int all = 0, plain = 0, turned = 0;
            float x0 = float.MaxValue, x1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue;
            for (int i = 0; i < bones.Count; i++)
            {
                if (bones[i] == null) continue;
                Vector3 at = view.WorldToViewportPoint(bones[i].position);
                if (at.z <= 0f || at.x < 0f || at.x >= 1f || at.y < 0f || at.y >= 1f) continue;
                all++;
                int column = (int)(at.x * _w), row = (int)(at.y * _h);
                if (raw[row * _w + column] > 127) plain++;
                if (raw[(_h - 1 - row) * _w + column] > 127) turned++;
                x0 = Mathf.Min(x0, at.x * w); x1 = Mathf.Max(x1, at.x * w);
                y0 = Mathf.Min(y0, at.y * h); y1 = Mathf.Max(y1, at.y * h);
            }
            bool flip = turned > plain;
            float room = (y1 - y0) * 0.6f + 6f;         // the helmet, the boots and the gun lie outside the bones
            var him = new bool[w * h];
            int his = 0, others = 0;
            for (int y = 0, i = 0; y < h; y++)
            {
                int row = y * _h / h;
                if (flip) row = _h - 1 - row;
                for (int x = 0; x < w; x++, i++)
                {
                    if (raw[row * _w + x * _w / w] <= 127) continue;
                    if (x < x0 - room || x > x1 + room || y < y0 - room || y > y1 + room) { others++; continue; }
                    him[i] = true;
                    his++;
                }
            }
            check = $"{Mathf.Max(plain, turned)} of {all} bones inside the mask, {others} pixels elsewhere on the layer";
            return his > 0 ? him : null;
        }

        /// <summary>The soldier <paramref name="him"/> of a picture against the ring around him, as wide as a fifth of his height.</summary>
        internal static Reading Measure(Color32[] picture, bool[] him, int w, int h)
        {
            var r = new Reading();
            int x0 = w, x1 = -1, y0 = h, y1 = -1;
            for (int y = 0, i = 0; y < h; y++)
                for (int x = 0; x < w; x++, i++)
                {
                    if (!him[i]) continue;
                    r.pixels++;
                    x0 = Math.Min(x0, x); x1 = Math.Max(x1, x);
                    y0 = Math.Min(y0, y); y1 = Math.Max(y1, y);
                }
            if (r.pixels < 12) return r;
            r.tall = y1 - y0 + 1;
            int reach = Math.Clamp((int)(r.tall * 0.2f + 0.5f), 5, 60), line = r.tall > 150 ? 3 : r.tall > 75 ? 2 : 1;
            int left = Math.Max(0, x0 - reach), low = Math.Max(0, y0 - reach);
            int cw = Math.Min(w - 1, x1 + reach) - left + 1, ch = Math.Min(h - 1, y1 + reach) - low + 1;
            var inside = new bool[cw * ch];
            var light = new double[cw * ch];
            for (int y = 0, i = 0; y < ch; y++)
                for (int x = 0; x < cw; x++, i++)
                {
                    int from = (low + y) * w + left + x;
                    inside[i] = him[from];
                    light[i] = Light(picture[from]);
                }
            int[] outward = Steps(inside, true, cw, ch), inward = Steps(inside, false, cw, ch);

            // the ring, and its sums over any rectangle for the background beside a place of the outline. The first pixel outside is mixed
            var sum = new double[(cw + 1) * (ch + 1)];
            var count = new int[(cw + 1) * (ch + 1)];
            double ring = 0, square = 0;
            int around = 0, lit = 0;
            for (int y = 0, i = 0; y < ch; y++)
                for (int x = 0; x < cw; x++, i++)
                {
                    bool beside = !inside[i] && outward[i] > 1 && outward[i] <= reach;
                    double v = beside ? light[i] : 0;
                    int at = (y + 1) * (cw + 1) + x + 1;
                    sum[at] = v + sum[at - 1] + sum[at - cw - 1] - sum[at - cw - 2];
                    count[at] = (beside ? 1 : 0) + count[at - 1] + count[at - cw - 1] - count[at - cw - 2];
                    if (!beside) continue;
                    around++;
                    if (v > Lit) lit++;
                    ring += v;
                    square += v * v;
                }
            if (around == 0) return r;
            ring /= around;
            r.ring = Screen(ring);
            r.light = lit / (float)around;
            r.clutter = (float)(Math.Sqrt(Math.Max(0, square / around - ring * ring)) / (ring + Flare));

            double mean = 0, off = 0;
            int outline = 0, seen = 0, k = 0;
            var values = new float[r.pixels];
            for (int y = 0, i = 0; y < ch; y++)
                for (int x = 0; x < cw; x++, i++)
                {
                    if (!inside[i]) continue;
                    mean += light[i];
                    off += (light[i] - ring) * (light[i] - ring);
                    values[k++] = Screen(light[i]);
                    if (inward[i] > line) continue;
                    int a = Math.Max(0, x - reach), b = Math.Min(cw, x + reach + 1), c = Math.Max(0, y - reach), d = Math.Min(ch, y + reach + 1);
                    int n = count[d * (cw + 1) + b] - count[d * (cw + 1) + a] - count[c * (cw + 1) + b] + count[c * (cw + 1) + a];
                    if (n == 0) continue;
                    double near = (sum[d * (cw + 1) + b] - sum[d * (cw + 1) + a] - sum[c * (cw + 1) + b] + sum[c * (cw + 1) + a]) / n;
                    outline++;
                    if (Math.Abs(light[i] - near) >= 0.5 * (near + Flare)) seen++;
                }
            mean /= r.pixels;
            r.soldier = Screen(mean);
            r.weber = (float)((mean - ring) / (ring + Flare));
            r.rms = (float)(Math.Sqrt(off / r.pixels) / (ring + Flare));
            r.edge = outline > 0 ? seen / (float)outline : 0f;
            Array.Sort(values);
            int tenth = Math.Max(1, r.pixels / 10);
            double top = 0;
            for (int i = values.Length - tenth; i < values.Length; i++) top += values[i];
            r.brightest = (float)(top / tenth);
            return r;
        }

        /// <summary>Two pictures away from the soldier: the mean difference in steps of 255, and the brightness 95 percent of the first stay under.</summary>
        internal static float Elsewhere(Color32[] a, Color32[] b, bool[] him, int w, int h, out float bright)
        {
            int x0 = w, x1 = -1, y0 = h, y1 = -1;
            for (int y = 0, i = 0; y < h; y++)
                for (int x = 0; x < w; x++, i++)
                    if (him[i]) { x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y); }
            int room = Math.Max(8, (y1 - y0) / 2), n = 0;
            double off = 0;
            var steps = new int[256];
            for (int y = 0, i = 0; y < h; y++)
                for (int x = 0; x < w; x++, i++)
                {
                    if (x >= x0 - room && x <= x1 + room && y >= y0 - room && y <= y1 + room) continue;
                    off += (Math.Abs(a[i].r - b[i].r) + Math.Abs(a[i].g - b[i].g) + Math.Abs(a[i].b - b[i].b)) / 3.0;
                    steps[Math.Clamp((int)(Screen(Light(a[i])) * 255f + 0.5f), 0, 255)]++;
                    n++;
                }
            bright = 0f;
            for (int v = 255, over = 0; v >= 0 && n > 0; v--)
                if ((over += steps[v]) > n / 20) { bright = v / 255f; break; }
            return n > 0 ? (float)(off / n) : 0f;
        }

        private static double[] s_linear;
        /// <summary>Light of a pixel, 1 = white.</summary>
        private static double Light(Color32 c)
        {
            if (s_linear == null)
            {
                var table = new double[256];
                for (int i = 0; i < 256; i++) { double v = i / 255.0; table[i] = v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4); }
                s_linear = table;
            }
            return 0.2126 * s_linear[c.r] + 0.7152 * s_linear[c.g] + 0.0722 * s_linear[c.b];
        }

        /// <summary>The value a grey of this light has on the screen.</summary>
        private static float Screen(double light) => (float)(light <= 0.0031308 ? 12.92 * light : 1.055 * Math.Pow(light, 1 / 2.4) - 0.055);

        /// <summary>Steps (also diagonal) from every pixel to the nearest one of the wanted kind.</summary>
        private static int[] Steps(bool[] map, bool wanted, int w, int h)
        {
            var d = new int[w * h];
            for (int i = 0; i < d.Length; i++) d[i] = map[i] == wanted ? 0 : 1 << 20;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x, v = d[i];
                    if (x > 0) v = Math.Min(v, d[i - 1] + 1);
                    if (y > 0)
                    {
                        v = Math.Min(v, d[i - w] + 1);
                        if (x > 0) v = Math.Min(v, d[i - w - 1] + 1);
                        if (x < w - 1) v = Math.Min(v, d[i - w + 1] + 1);
                    }
                    d[i] = v;
                }
            for (int y = h - 1; y >= 0; y--)
                for (int x = w - 1; x >= 0; x--)
                {
                    int i = y * w + x, v = d[i];
                    if (x < w - 1) v = Math.Min(v, d[i + 1] + 1);
                    if (y < h - 1)
                    {
                        v = Math.Min(v, d[i + w] + 1);
                        if (x < w - 1) v = Math.Min(v, d[i + w + 1] + 1);
                        if (x > 0) v = Math.Min(v, d[i + w - 1] + 1);
                    }
                    d[i] = v;
                }
            return d;
        }
    }
}
