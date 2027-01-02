using System.Collections.Generic;
using UnityEngine;
using Shapes = LR2.Characters.LR2SuitShapes;

namespace LR2.Characters
{
    /// <summary>
    /// B430: the arms of the pressure suit, the part of it the player looks at all the time. From the elbow to the glove: thin
    /// bellows, a webbing strap with its buckle, a wrist unit (left) or a checklist card (right), bellows again and the metal
    /// locking ring of the glove. Everything lies a few millimetres proud of the sleeve, so it hides no more of the view than it.
    /// </summary>
    public sealed partial class LR2SpaceSuit
    {
        // where the face of the forearm's gear points, turned round the arm from the back of the hand: toward his own eyes as he holds
        // the rifle (measured, see QaArms)
        private const float TopLeft = -128f, TopRight = 76f;

        private struct ArmFrame
        {
            public Transform bone;
            public Vector3 from, to, axis, top, across;
            public Quaternion rot;          // x across, y along the limb toward the hand, z out of the top face
            public float len;
        }

        private ArmFrame Frame(Transform bone, Vector3 to, Vector3 bindUp, float turn)
        {
            var f = new ArmFrame { bone = bone, from = bone.position, to = to };
            f.axis = (to - f.from).normalized;
            f.len = Vector3.Distance(f.from, to);
            f.top = Vector3.ProjectOnPlane(Carried(_body, bone, bindUp), f.axis);
            if (f.top.sqrMagnitude < 0.05f) f.top = Vector3.ProjectOnPlane(_front, f.axis);
            f.top = Quaternion.AngleAxis(turn, f.axis) * f.top.normalized;
            f.across = Vector3.Cross(f.axis, f.top);
            f.rot = Quaternion.LookRotation(f.top, f.axis);
            return f;
        }

        private const int Round = 28;

        // QA: where the eye is seen from each forearm, as the angle the gear is placed by (0 = across, 90 = the face now used)
        private Transform _foreLeft, _foreRight;
        private Quaternion _faceLeft, _faceRight;

        public string QaArms(Vector3 eye)
        {
            string One(Transform bone, Quaternion face)
            {
                if (bone == null) return "-";
                var rot = bone.rotation * face;
                var d = Quaternion.Inverse(rot) * (eye - bone.TransformPoint(new Vector3(0f, 0f, 0f)) - rot * Vector3.up * 0.16f);
                return $"{Mathf.Atan2(d.z, d.x) * Mathf.Rad2Deg:0}";
            }
            return $"left {One(_foreLeft, _faceLeft)}, right {One(_foreRight, _faceRight)}";
        }

        // the sleeve's radius all round the limb at a share of it: the farthest cloth in each direction, so that nothing sinks into
        // a fold and nothing stands off a thin place (angle 0 = across, a quarter turn = the top face)
        private float[] Sleeve(in ArmFrame f, float share, float slab, float max, float fallback)
        {
            var r = new float[Round];
            Vector3 at = Vector3.Lerp(f.from, f.to, share);
            foreach (var v in _verts)
            {
                Vector3 d = v - at;
                if (Mathf.Abs(Vector3.Dot(d, f.axis)) > slab) continue;
                float x = Vector3.Dot(d, f.across), y = Vector3.Dot(d, f.top), q = x * x + y * y;
                if (q > max * max) continue;
                int k = Mathf.RoundToInt(Mathf.Atan2(y, x) / (2f * Mathf.PI) * Round);
                k = (k % Round + Round) % Round;
                r[k] = Mathf.Max(r[k], Mathf.Sqrt(q));
            }
            float sum = 0f; int n = 0;
            foreach (float x in r) if (x > 0f) { sum += x; n++; }
            float mean = n > 0 ? sum / n : fallback;
            var o = new float[Round];
            for (int k = 0; k < Round; k++)
            {
                // the farthest of the neighbours, then softened: cloth between two vertices is not below both
                float best = 0f, soft = 0f;
                for (int e = -2; e <= 2; e++)
                {
                    float x = r[(k + e + Round) % Round];
                    if (x <= 0f) x = mean * 0.92f;
                    best = Mathf.Max(best, x);
                    soft += x * (3 - Mathf.Abs(e)) / 9f;
                }
                o[k] = Mathf.Clamp((best + soft) * 0.5f, mean * 0.85f, mean * 1.3f) + 0.002f;
            }
            return o;
        }

        private static float Toward(float[] r, float degrees) => r[(Mathf.RoundToInt(degrees / 360f * Round) % Round + Round) % Round];

        // a sleeve-hugging band round the limb whose middle is at "share"
        private void Band(string name, in ArmFrame f, float share, float length, (float t, float r)[] profile, int kind,
            float max = 0.085f, float fallback = 0.045f, bool own = false)
        {
            float half = length * 0.5f / Mathf.Max(0.05f, f.len), slab = Mathf.Max(0.02f, length * 0.6f);
            var a = Sleeve(f, share - half, slab, max, fallback);
            var b = Sleeve(f, share + half, slab, max, fallback);
            Part(name, Shapes.Band("Suit" + name, a, b, length, profile), f.bone, Vector3.Lerp(f.from, f.to, share), f.rot, kind, own);
        }

        // ridges of a bellows: "ribs" soft humps of "height" over the cloth
        private static (float, float)[] Bellows(int ribs, float height)
        {
            var p = new List<(float, float)> { (0f, -0.003f) };
            for (int i = 0; i < ribs; i++)
            {
                p.Add(((i + 0.10f) / ribs, 0.0006f));
                p.Add(((i + 0.34f) / ribs, height * 0.85f));
                p.Add(((i + 0.55f) / ribs, height));
                p.Add(((i + 0.78f) / ribs, height * 0.6f));
                p.Add(((i + 0.92f) / ribs, 0.0006f));
            }
            p.Add((1f, -0.003f));
            return p.ToArray();
        }

        private static readonly (float, float)[] s_lockRing =
        {
            (0f, -0.003f), (0.05f, 0.0035f), (0.13f, 0.0062f), (0.36f, 0.0062f), (0.40f, 0.0030f), (0.48f, 0.0030f), (0.52f, 0.0055f),
            (0.58f, 0.0030f), (0.66f, 0.0062f), (0.88f, 0.0062f), (0.96f, 0.0030f), (1f, -0.003f)
        };
        private static readonly (float, float)[] s_webbing = { (0f, -0.002f), (0.04f, 0.0022f), (0.46f, 0.0026f), (0.5f, 0.0016f), (0.54f, 0.0026f), (0.96f, 0.0022f), (1f, -0.002f) };
        private static readonly (float, float)[] s_gaiter = { (0f, -0.002f), (0.08f, 0.0022f), (0.9f, 0.0030f), (1f, -0.002f) };

        private void ArmParts(Vector3 bindUp, Transform arm, Transform fore, Transform hand, bool left)
        {
            float turn = left ? TopLeft : TopRight;
            var up = Frame(arm, fore.position, bindUp, turn);
            var low = Frame(fore, hand.position, bindUp, turn);
            var face = Quaternion.Inverse(fore.rotation) * low.rot;
            if (left) { _foreLeft = fore; _faceLeft = face; } else { _foreRight = fore; _faceRight = face; }

            // ---- elbow: thin bellows either side of the joint
            Band("ElbowUp", up, 0.86f, 0.062f, Bellows(4, 0.0048f), KindRubber, 0.09f, 0.055f);
            Band("ElbowLow", low, 0.135f, 0.056f, Bellows(4, 0.0045f), KindRubber, 0.085f, 0.05f);

            // ---- a webbing strap with a buckle
            const float strapAt = 0.40f;
            Band("Strap", low, strapAt, 0.024f, s_webbing, KindDark);
            var s = Sleeve(low, strapAt, 0.022f, 0.085f, 0.045f);
            Vector3 on = Vector3.Lerp(low.from, low.to, strapAt);
            Vector3 buckle = on + (low.top * Mathf.Sin(70f * Mathf.Deg2Rad) + low.across * Mathf.Cos(70f * Mathf.Deg2Rad)) * (Toward(s, 70f) + 0.0045f);
            var tilt = Quaternion.AngleAxis(left ? -20f : 20f, low.axis) * low.rot;
            Part("Buckle", Shapes.RoundedBox("SuitBuckle", new Vector3(0.021f, 0.030f, 0.007f), 0.0025f), low.bone, buckle, tilt, KindMetal);
            Part("BuckleBar", Shapes.RoundedBox("SuitBuckleBar", new Vector3(0.025f, 0.007f, 0.0085f), 0.0025f), low.bone, buckle, tilt, KindRubber);

            // ---- the wrist unit on the left, the checklist card on the right
            float at = 0.69f;
            var g = Sleeve(low, at, 0.03f, 0.085f, 0.043f);
            Vector3 c = Vector3.Lerp(low.from, low.to, at) + low.top * (Toward(g, 90f) + 0.0045f);
            if (left)
            {
                Band("UnitBand", low, at, 0.030f, s_webbing, KindDark);
                Part("WristCase", Shapes.RoundedBox("SuitWristCase", new Vector3(0.044f, 0.058f, 0.014f), 0.005f), low.bone, c + low.top * 0.002f, low.rot, KindHard);
                Part("WristBezel", Shapes.RoundedBox("SuitWristBezel", new Vector3(0.038f, 0.043f, 0.004f), 0.0015f), low.bone, c + low.top * 0.0092f - low.axis * 0.004f, low.rot, KindRubber);
                Part("WristScreen", Shapes.Plate("SuitWristScreen", 0.033f, 0.037f), low.bone, c + low.top * 0.0115f - low.axis * 0.004f, low.rot, KindScreen);
                for (int i = -1; i <= 1; i++)
                    Part("WristKey", Shapes.RoundedBox("SuitWristKey", new Vector3(0.008f, 0.006f, 0.005f), 0.002f), low.bone, c + low.top * 0.0095f + low.axis * 0.022f + low.across * (i * 0.012f), low.rot, KindMetal);
            }
            else
            {
                Band("CardBandA", low, at - 0.085f, 0.008f, s_webbing, KindRubber);
                Band("CardBandB", low, at + 0.085f, 0.008f, s_webbing, KindRubber);
                Part("CardBack", Shapes.RoundedBox("SuitCardBack", new Vector3(0.052f, 0.064f, 0.0045f), 0.0016f), low.bone, c, low.rot, KindDark);
                Part("Card", Shapes.Plate("SuitCard", 0.047f, 0.058f), low.bone, c + low.top * 0.0027f, low.rot, KindCard);
                Part("CardClip", Shapes.RoundedBox("SuitCardClip", new Vector3(0.022f, 0.007f, 0.005f), 0.0018f), low.bone, c + low.top * 0.004f - low.axis * 0.030f, low.rot, KindMetal);
            }

            // ---- wrist: short bellows, a gaiter and the glove's locking ring with its two latches
            Band("WristBellows", low, 0.845f, 0.030f, Bellows(3, 0.0038f), KindRubber, 0.07f, 0.036f);
            Band("Gaiter", low, 0.910f, 0.012f, s_gaiter, KindDark, 0.07f, 0.035f);
            Band("LockRing", low, 0.958f, 0.022f, s_lockRing, KindMetal, 0.07f, 0.034f);
            var w = Sleeve(low, 0.958f, 0.02f, 0.075f, 0.036f);
            Vector3 ring = Vector3.Lerp(low.from, low.to, 0.958f);
            foreach (float a in new[] { 90f, 205f })
            {
                Vector3 out_ = low.across * Mathf.Cos(a * Mathf.Deg2Rad) + low.top * Mathf.Sin(a * Mathf.Deg2Rad);
                Part("Latch", Shapes.RoundedBox("SuitLatch", new Vector3(0.012f, 0.016f, 0.0055f), 0.002f), low.bone, ring + out_ * (Toward(w, a) + 0.0068f),
                    Quaternion.LookRotation(out_, low.axis), KindDark);
            }
        }

        // ------------------------------------------------------------------ the wrist unit's screen and the card

        private static Material s_screen, s_card;

        private static Texture2D Drawn(string name, int w, int h, System.Func<int, int, Color32> at)
        {
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++) px[y * w + x] = at(x, y);
            var t = Made(new Texture2D(w, h, TextureFormat.RGBA32, true) { name = name, anisoLevel = 8, hideFlags = HideFlags.DontSave });
            t.SetPixels32(px);
            t.Apply(true, true);
            return t;
        }

        // rows of broken dashes read as writing at arm's length
        private static bool Writing(int x, int y, int left, int right, int row, int seed) =>
            x >= left && x < right && y % row >= 2 && y % row < row - 2 && Hash(x / 3, y / row, seed) > 0.30f && Hash(x, y / 2, seed + 1) > 0.12f;

        private static void ScreenAndCard(Material src)
        {
            if (s_screen != null) return;
            s_screen = Plain(src, "M_SuitScreen", Color.white, 0f, 0.82f);
            s_screen.SetTexture("_BaseColorMap", Drawn("SuitScreen", 96, 112, (x, y) =>
            {
                Color32 dark = new Color32(14, 22, 18, 255), lit = new Color32(120, 205, 150, 255), amber = new Color32(215, 160, 60, 255);
                if (y > 96 && y < 106 && x > 6 && x < 90) return Writing(x, y, 8, 88, 11, 5) ? amber : dark;
                // three bars: air, power, pressure
                for (int i = 0; i < 3; i++)
                {
                    int y0 = 58 + i * 12;
                    if (y >= y0 && y < y0 + 7 && x >= 26 && x < 88) return x < 26 + (i == 0 ? 54 : i == 1 ? 40 : 60) && x % 6 < 4 ? lit : new Color32(30, 52, 40, 255);
                    if (y >= y0 && y < y0 + 7 && x >= 8 && x < 20) return Writing(x, y + 2, 8, 20, 9, 9 + i) ? lit : dark;
                }
                return Writing(x, y, 8, y % 24 < 12 ? 70 : 86, 12, 21) && y < 50 && y > 8 ? lit : dark;
            }));
            s_card = Plain(src, "M_SuitCard", Color.white, 0f, 0.24f);
            s_card.SetTexture("_BaseColorMap", Drawn("SuitCard", 128, 160, (x, y) =>
            {
                float soil = Noise(new Vector3(x * 0.05f, y * 0.05f, 2f)) * 0.7f + Noise(new Vector3(x * 0.3f, y * 0.3f, 4f)) * 0.3f;
                Color paper = Color.Lerp(new Color(0.66f, 0.62f, 0.52f), new Color(0.36f, 0.27f, 0.18f), Mathf.InverseLerp(0.45f, 0.8f, soil));
                Color ink = new Color(0.10f, 0.09f, 0.08f);
                if (y > 138 && y < 154) return Writing(x, y, 10, 118, 16, 31) ? paper : ink;      // the head line
                if (y < 130 && y > 10 && x > 10 && x < 20) return y % 14 > 3 && y % 14 < 12 && (x < 12 || x > 17 || y % 14 < 6 || y % 14 > 9) ? ink : paper;
                return y < 130 && y > 10 && Writing(x, y, 28, 70 + (int)(Hash(y / 14, 3, 7) * 48f), 14, 41) ? ink : paper;
            }));
        }
    }
}
