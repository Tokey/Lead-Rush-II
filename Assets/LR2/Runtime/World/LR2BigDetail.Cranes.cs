using UnityEngine;

namespace LR2.World
{
    /// <summary>B420: what a crane is painted with and what hangs on it: cab windows and doors, deck rails, winch drums, sheaves,
    /// lifting eyes, hooks. Used by the two that can fall (LR2BigFall.Sites.cs) and by those that only stand behind the maps.</summary>
    internal static partial class LR2BigDetail
    {
        /// <summary>Painted yellow, cab white and dark steel, all chipped and run with rust, on the mesh's metres.</summary>
        internal static (Material yellow, Material white, Material dark) CraneCoats(Owned by, Color yellow, int seed)
        {
            var rust = Rust();
            var a = new Sheet(1024, 1024, 2f, 2f);
            var b = new Sheet(512, 512, 2f, 2f);
            var c = new Sheet(512, 512, 2f, 2f);
            return (Painted(by, "crane paint " + seed, a, new Vector2(2f, 2f), yellow * 0.5f, () => SteelTile(a, rust, yellow, 0.3f, seed)),
                Painted(by, "crane cab " + seed, b, new Vector2(2f, 2f), new Color(0.3f, 0.3f, 0.28f), () => SteelTile(b, rust, new Color(0.7f, 0.69f, 0.62f), 0.26f, seed + 5)),
                Painted(by, "crane steel " + seed, c, new Vector2(2f, 2f), new Color(0.08f, 0.07f, 0.06f), () => SteelTile(c, rust, new Color(0.13f, 0.13f, 0.14f), 0.34f, seed + 9)));
        }

        /// <summary>The shipping box on the hook: oxide red, chipped, run with rust from its roof.</summary>
        internal static Material BoxCoat(Owned by, int seed)
        {
            var rust = Rust();
            var a = new Sheet(1024, 1024, 2.6f, 2.6f);
            return Painted(by, "crane box " + seed, a, new Vector2(2.6f, 2.6f), new Color(0.22f, 0.07f, 0.04f), () => SteelTile(a, rust, new Color(0.56f, 0.16f, 0.08f), 0.24f, seed));
        }

        /// <summary>Posts, top rail and knee rail round the edge of a deck.</summary>
        internal static void Rails(LR2SteelShape s, int part, params Vector3[] corners)
        {
            for (int c = 0; c + 1 < corners.Length; c++)
            {
                Vector3 a = corners[c], b = corners[c + 1];
                int n = Mathf.Max(1, Mathf.RoundToInt(Vector3.Distance(a, b) / 0.9f));
                for (int i = 0; i <= n; i++) { Vector3 p = Vector3.Lerp(a, b, i / (float)n); s.Rod(part, p, p + Vector3.up * 1f, 0.022f, 5); }
                s.Rod(part, a + Vector3.up, b + Vector3.up, 0.026f, 6);
                s.Rod(part, a + Vector3.up * 0.55f, b + Vector3.up * 0.55f, 0.018f, 5);
                s.Flat(part, a + Vector3.up * 0.07f, b + Vector3.up * 0.07f, Vector3.up, 0.12f, 0.008f);
            }
        }

        /// <summary>A cab of sheet with framed panes, some shot out, a door and a roof that overhangs. <paramref name="size"/> is the
        /// box it fills; the big window looks along +z, another along +x.</summary>
        internal static void Cab(LR2SteelShape s, int sheet, int glass, int dark, Vector3 c, Vector3 size)
        {
            Vector3 h = size * 0.5f;
            float sill = -h.y + size.y * 0.42f, head = h.y - 0.16f;
            s.Box(sheet, c + Vector3.up * ((-h.y + sill) * 0.5f), new Vector3(size.x, sill + h.y, size.z));
            s.Box(sheet, c + Vector3.up * ((head + h.y) * 0.5f), new Vector3(size.x, h.y - head, size.z));
            s.Box(dark, c + Vector3.up * (h.y + 0.03f), new Vector3(size.x + 0.16f, 0.06f, size.z + 0.16f));
            for (int i = -1; i <= 1; i += 2)
                for (int k = -1; k <= 1; k += 2)
                    s.Box(sheet, c + new Vector3(i * (h.x - 0.04f), (sill + head) * 0.5f, k * (h.z - 0.04f)), new Vector3(0.08f, head - sill, 0.08f));
            // the back and the far side stay shut, the inside stays dark
            s.Box(sheet, c + new Vector3(0f, (sill + head) * 0.5f, -h.z + 0.03f), new Vector3(size.x - 0.16f, head - sill, 0.04f));
            s.Box(sheet, c + new Vector3(-h.x + 0.03f, (sill + head) * 0.5f, 0f), new Vector3(0.04f, head - sill, size.z - 0.16f));
            // front: two panes with a bar between, one with only its jagged corners left
            float y = (sill + head) * 0.5f, tall = head - sill;
            s.Box(dark, c + new Vector3(0f, y, h.z - 0.03f), new Vector3(0.05f, tall, 0.06f));
            s.Box(glass, c + new Vector3(-h.x * 0.5f, y, h.z - 0.05f), new Vector3(h.x - 0.1f, tall, 0.012f));
            Vector3 p = c + new Vector3(0.05f, sill, h.z - 0.05f);
            s.Tri(glass, p, p + new Vector3(h.x * 0.55f, 0f, 0f), p + new Vector3(0f, tall * 0.4f, 0f), Vector3.forward);
            p = c + new Vector3(h.x - 0.09f, head, h.z - 0.05f);
            s.Tri(glass, p, p - new Vector3(h.x * 0.35f, 0f, 0f), p - new Vector3(0f, tall * 0.62f, 0f), Vector3.forward);
            s.Box(glass, c + new Vector3(h.x - 0.04f, y, 0f), new Vector3(0.012f, tall, size.z - 0.18f));
            s.Box(dark, c + new Vector3(h.x - 0.02f, y, 0f), new Vector3(0.04f, tall, 0.045f));
            // door seam, handle, grab bar, lamps
            s.Box(dark, c + new Vector3(-h.x - 0.006f, -0.08f, 0.1f), new Vector3(0.012f, size.y * 0.82f, 0.02f));
            s.Rod(dark, c + new Vector3(-h.x - 0.05f, -0.3f, 0.2f), c + new Vector3(-h.x - 0.05f, 0.35f, 0.2f), 0.018f);
            s.Rod(dark, c + new Vector3(0.1f, h.y + 0.08f, h.z), c + new Vector3(0.1f, h.y + 0.08f, h.z + 0.16f), 0.07f, 10);
        }

        /// <summary>A grooved wheel on its pin, axis along <paramref name="axis"/>.</summary>
        internal static void Sheave(LR2SteelShape s, int part, Vector3 c, Vector3 axis, float r)
        {
            axis = axis.normalized;
            s.Tube(part, c - axis * 0.06f, axis * 0.035f, r, r * 0.97f, 20, 1, true);
            s.Tube(part, c + axis * 0.025f, axis * 0.035f, r * 0.97f, r, 20, 1, true);
            s.Tube(part, c - axis * 0.03f, axis * 0.06f, r * 0.78f, r * 0.78f, 20, 1, false);
            s.Rod(part, c - axis * 0.14f, c + axis * 0.14f, r * 0.18f, 8);
        }

        /// <summary>A lifting hook under its block.</summary>
        internal static void Hook(LR2SteelShape s, int paint, int dark, Vector3 top)
        {
            s.Box(paint, top + Vector3.down * 0.35f, new Vector3(0.34f, 0.55f, 0.24f));
            Sheave(s, dark, top + Vector3.down * 0.18f, Vector3.forward, 0.22f);
            Vector3 was = top + Vector3.down * 0.62f;
            s.Rod(dark, was, was + Vector3.down * 0.22f, 0.06f, 8);
            was += Vector3.down * 0.22f;
            for (int i = 1; i <= 9; i++)
            {
                float g = i / 9f * Mathf.PI * 1.45f;
                Vector3 p = top + new Vector3(0.17f - Mathf.Cos(g) * 0.17f, -0.84f - Mathf.Sin(g) * 0.2f, 0f);
                s.Rod(dark, was, p, Mathf.Lerp(0.055f, 0.02f, i / 9f), 8);
                was = p;
            }
        }

        /// <summary>The counterweight: slabs hung side by side, each with its lifting eyes, chipped at the corners.</summary>
        internal static void Slabs(LR2SteelShape s, int concrete, int dark, Vector3 first, Vector3 step, int count, Vector3 size)
        {
            for (int i = 0; i < count; i++)
            {
                Vector3 c = first + step * i + Vector3.up * (i % 2 == 0 ? 0f : -0.04f);
                s.Box(concrete, c, size);
                for (int k = -1; k <= 1; k += 2)
                {
                    Vector3 eye = c + new Vector3(0f, size.y * 0.5f, k * size.z * 0.3f);
                    s.Rod(dark, eye + new Vector3(0f, 0f, -0.07f), eye + new Vector3(0f, 0.12f, -0.04f), 0.018f);
                    s.Rod(dark, eye + new Vector3(0f, 0.12f, -0.04f), eye + new Vector3(0f, 0.12f, 0.04f), 0.018f);
                    s.Rod(dark, eye + new Vector3(0f, 0.12f, 0.04f), eye + new Vector3(0f, 0f, 0.07f), 0.018f);
                }
            }
        }
    }
}
