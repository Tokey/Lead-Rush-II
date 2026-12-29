using System.Collections.Generic;
using UnityEngine;

namespace LR2.World
{
    /// <summary>B420: the big pipes one can walk into: lengths of steel pipe bolted at their flanges, welded seams that wind round,
    /// rust that runs down the sides, silt inside. Same length and radius as the old mesh within a few centimetres.</summary>
    internal static partial class LR2BigDetail
    {
        private const float Outer = 1.69f, Inner = 1.63f, Flange = 1.755f;

        private static void Pipes(Transform home, Owned by, List<Transform> pipes, List<Renderer> hidden)
        {
            Material[] mats = null;
            foreach (var t in pipes)
            {
                var renderers = t.GetComponentsInChildren<MeshRenderer>(true);
                var drawn = new Bounds();
                bool any = false;
                foreach (var r in renderers)
                {
                    if (!r.enabled || !r.name.Contains("LOD0")) continue;
                    if (!any) drawn = r.bounds; else drawn.Encapsulate(r.bounds);
                    any = true;
                }
                if (!any || Mathf.Abs(drawn.size.y - 3.5f) > 0.3f) continue;
                bool alongZ = drawn.size.z > drawn.size.x;
                float length = alongZ ? drawn.size.z : drawn.size.x;
                mats ??= PipeCoats(by, length);
                if (mats == null) return;
                var s = new LR2SteelShape(Count);
                var materials = mats;
                var at = drawn.center;
                by.Shape(() => Pipe(s, length), () =>
                {
                    if (t == null) return;
                    Put(home, by, "pipe", s, materials, at, alongZ ? Quaternion.identity : Quaternion.Euler(0f, 90f, 0f), true);
                    var group = t.GetComponentInChildren<LODGroup>();
                    if (group != null) group.enabled = false;
                    foreach (var r in renderers) if (r != null) Hide(r, hidden);
                });
            }
        }

        private static Material[] PipeCoats(Owned by, float length, Color? paint = null, string name = "pipe")
        {
            var rust = Rust();
            float half = Mathf.PI * Outer;
            var outside = new Sheet(2048, 768, length, half);
            var inside = new Sheet(1024, 384, length, half);
            var steel = new Sheet(512, 512, 2f, 2f);
            var mats = new Material[Count];
            mats[Paint] = Painted(by, name + " outside", outside, Vector2.one, new Color(0.18f, 0.12f, 0.08f), () => PaintPipe(outside, rust, false, paint));
            mats[Innards] = Painted(by, name + " inside", inside, Vector2.one, new Color(0.07f, 0.05f, 0.04f), () => PaintPipe(inside, rust, true));
            mats[Dark] = Painted(by, name + " steel", steel, new Vector2(2f, 2f), new Color(0.12f, 0.08f, 0.06f), () => SteelTile(steel, rust, new Color(0.24f, 0.2f, 0.16f), 0.55f, 71));
            return mats[Paint] == null ? null : mats;
        }

        /// <summary>The sheet: x along the pipe, y the way up its side from the bottom to the top (the same on both sides).</summary>
        private static void PaintPipe(Sheet s, Photo rust, bool inside, Color? paint = null)
        {
            var rnd = new System.Random(inside ? 5 : 3);
            float R() => (float)rnd.NextDouble();
            if (inside)
            {
                Coat(s, rust, new Color(0.2f, 0.17f, 0.14f), 0.55f, 91);
                // silt and the lines standing water left
                for (float u = 0f; u < s.wide; u += s.Px)
                {
                    float level = 0.75f + 0.35f * Noise(u / s.wide, 0.3f, 18, 1, 92);
                    s.Around(u, level * 0.5f, 0f, level * 0.5f, (i, x, y) => { s.Blend(i, new Color(0.17f, 0.13f, 0.09f), Mathf.Clamp01(0.65f - y / level)); s.smooth[i] *= 0.6f; });
                    s.Around(u, level, 0f, 0.035f, (i, x, y) => s.Blend(i, new Color(0.45f, 0.4f, 0.32f), 0.55f));
                }
                for (int k = 0; k < 90; k++) s.Run(R() * s.wide, s.tall * (0.5f + 0.5f * R()), 0.01f + 0.05f * R(), 0.4f + 1.6f * R(), new Color(0.3f, 0.12f, 0.04f), 0.8f, rnd.Next(999));
            }
            else
            {
                Coat(s, rust, paint ?? new Color(0.66f, 0.45f, 0.16f), paint == null ? 0.3f : 0.36f, 90);
                // the joints: dirt and runs from every flange and from the top, where the wet stands
                for (int j = 0; j <= 5; j++)
                {
                    float x = j * s.wide / 5f;
                    for (int k = 0; k < 40; k++) s.Run(x + (R() - 0.5f) * 0.5f, s.tall * (0.25f + 0.75f * R()), 0.01f + 0.05f * R() * R(), 0.3f + 1.8f * R(), new Color(0.42f, 0.17f, 0.05f), 0.9f, rnd.Next(999));
                }
                for (int k = 0; k < 260; k++) s.Run(R() * s.wide, s.tall * (0.9f + 0.1f * R()), 0.008f + 0.03f * R(), 0.2f + 2.6f * R() * R(), R() < 0.3f ? new Color(0.08f, 0.06f, 0.05f) : new Color(0.4f, 0.17f, 0.05f), 0.8f, rnd.Next(9999));
                for (float u = 0f; u < s.wide; u += s.Px)
                {
                    float tide = 0.5f + 0.8f * Noise(u / s.wide, 0.7f, 14, 1, 93) * Noise(u / s.wide, 0.2f, 60, 1, 94);
                    s.Around(u, tide * 0.5f, 0f, tide * 0.5f, (i, x, y) => s.Blend(i, new Color(0.17f, 0.13f, 0.09f), Mathf.Clamp01(0.55f - y / tide)));
                }
                Scorch(s, s.wide * 0.68f, 0.1f, 1.6f, s.tall * 0.7f, 95);
                Stencil(s, "3200", s.wide * 0.3f, s.tall * 0.55f, 0.6f, -0.04f, new Color(0.1f, 0.08f, 0.07f), 96);
                for (int k = 0; k < 40;)
                {
                    float u = R() * s.wide, v = s.tall * (0.2f + 0.55f * R());
                    for (int j = 1 + rnd.Next(5); j > 0 && k < 40; j--, k++) s.BulletHole(u + j * 0.12f, v + (R() - 0.5f) * 0.15f, 0.018f + 0.016f * R(), rust, rnd.Next(9999));
                }
            }
        }

        private static void Pipe(LR2SteelShape s, float length)
        {
            const int Around = 72, Lengths = 5;
            float half = Mathf.PI * Outer, l = length / Lengths;
            Vector3 D(float a) => new Vector3(Mathf.Sin(a), -Mathf.Cos(a), 0f);       // a from the bottom
            float V(float a) => (a <= Mathf.PI ? a : Mathf.PI * 2f - a) / Mathf.PI;
            void Skin(int part, float radius, float z0, float z1, bool inward)
            {
                for (int i = 0; i < Around; i++)
                {
                    float a = i * Mathf.PI * 2f / Around, b = (i + 1) * Mathf.PI * 2f / Around;
                    Vector3 p = D(a) * radius, q = D(b) * radius, na = inward ? -D(a) : D(a), nb = inward ? -D(b) : D(b);
                    float u0 = z0 / length + 0.5f, u1 = z1 / length + 0.5f;
                    s.Patch(part, p + Vector3.forward * z0, q + Vector3.forward * z0, q + Vector3.forward * z1, p + Vector3.forward * z1, na, nb, nb, na,
                        new Vector2(u0, V(a)), new Vector2(u0, V(b)), new Vector2(u1, V(b)), new Vector2(u1, V(a)), Vector3.forward, Vector3.forward);
                }
            }
            void Ring(int part, float z, float r0, float r1, float facing)
            {
                for (int i = 0; i < Around; i++)
                {
                    float a = i * Mathf.PI * 2f / Around, b = (i + 1) * Mathf.PI * 2f / Around;
                    Vector3 o = Vector3.forward * z;
                    s.Quad(part, D(a) * r0 + o, D(b) * r0 + o, D(b) * r1 + o, D(a) * r1 + o, Vector3.forward * facing);
                }
            }
            for (int k = 0; k < Lengths; k++)
            {
                float z0 = -length * 0.5f + k * l, z1 = z0 + l;
                Skin(Paint, Outer, z0, z1, false);
                Skin(Innards, Inner, z0, z1, true);
                // the weld that winds round it
                Vector3 last = Vector3.zero;
                for (int i = 0; i <= 96; i++)
                {
                    float a = i * Mathf.PI * 2f / 64f + k, z = Mathf.Lerp(z0 + 0.12f, z1 - 0.12f, i / 96f);
                    Vector3 p = D(a) * (Outer + 0.004f) + Vector3.forward * z;
                    if (i > 0) s.Flat(Dark, last, p, Vector3.forward, 0.045f, 0.012f);
                    last = p;
                }
            }
            for (int k = 0; k <= Lengths; k++)
            {
                float z = -length * 0.5f + k * l;
                bool end = k == 0 || k == Lengths;
                float a = k == 0 ? z : k == Lengths ? z - 0.14f : z - 0.11f, b = end ? a + 0.14f : z + 0.11f;
                Skin(Dark, Flange, a, b, false);
                Ring(Dark, a, Outer - (end && k == 0 ? Outer - Inner : 0f), Flange, -1f);
                Ring(Dark, b, Outer - (end && k == Lengths ? Outer - Inner : 0f), Flange, 1f);
                for (int i = 0; i < 40; i++)
                {
                    float g = i * Mathf.PI / 20f;
                    if ((i * 7 + k * 3) % 23 == 0) continue;       // a bolt is missing here and there
                    s.Stud(Dark, D(g) * (Outer + 0.03f) + Vector3.forward * a, Vector3.back, 0.028f, 0.04f, 6);
                    s.Stud(Dark, D(g) * (Outer + 0.03f) + Vector3.forward * b, Vector3.forward, 0.028f, 0.04f, 6);
                }
                if (!end) Skin(Dark, Inner - 0.012f, z - 0.03f, z + 0.03f, true);
            }
        }
    }
}
