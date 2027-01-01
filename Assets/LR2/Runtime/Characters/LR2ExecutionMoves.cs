using UnityEngine;

namespace LR2.Characters
{
    /// <summary>B444: the ways of the knife executions as short tracks (seconds, x, y, z), all in the attacker's frame: x right, y up, z away from
    /// him, metres and degrees (turn about x: + tips away from him; about y: + to the right; about z: + tips to the left).</summary>
    internal static class LR2ExecutionMoves
    {
        internal enum Part : byte { Chest, Belly, Neck, Head }

        /// <summary>A soft way through points, without swinging past them.</summary>
        internal readonly struct Track
        {
            private readonly Vector4[] _k;
            public Track(params float[] v)
            {
                _k = new Vector4[v.Length / 4];
                for (int i = 0; i < _k.Length; i++) _k[i] = new Vector4(v[i * 4 + 1], v[i * 4 + 2], v[i * 4 + 3], v[i * 4]);
            }

            public Vector3 At(float t)
            {
                if (_k == null || _k.Length == 0) return Vector3.zero;
                int n = _k.Length;
                if (t <= _k[0].w) return _k[0];
                if (t >= _k[n - 1].w) return _k[n - 1];
                int i = 0;
                while (_k[i + 1].w < t) i++;
                float span = _k[i + 1].w - _k[i].w, u = (t - _k[i].w) / span;
                Vector3 r = default;
                for (int c = 0; c < 3; c++)
                {
                    float a = _k[i][c], b = _k[i + 1][c], ma = Slope(i, c) * span, mb = Slope(i + 1, c) * span, u2 = u * u, u3 = u2 * u;
                    r[c] = (2f * u3 - 3f * u2 + 1f) * a + (u3 - 2f * u2 + u) * ma + (3f * u2 - 2f * u3) * b + (u3 - u2) * mb;
                }
                return r;
            }

            private float Slope(int i, int c)
            {
                if (i == 0 || i == _k.Length - 1) return 0f;
                float a = (_k[i][c] - _k[i - 1][c]) / (_k[i].w - _k[i - 1].w), b = (_k[i + 1][c] - _k[i][c]) / (_k[i + 1].w - _k[i].w);
                return a * b > 0f ? 2f * a * b / (a + b) : 0f;
            }
        }

        /// <summary>One blow: drawn back from <c>from</c>, in the body from <c>enter</c> to <c>leave</c>.</summary>
        internal struct Stroke
        {
            public float from, enter, leave;
            public Part part;
            public Vector3 at, dir, wide;       // skin point beside the bone, way of the blade, how far aside it is drawn back
            public float draw, depth, roll, twist;
        }

        internal sealed class Way
        {
            public Track hip, lean, curl, head, fight, legs, arms;      // the man; arms: left to the throat, right used, right to the wound
            public Track body, trunk, stride, eye, eyeTurn, follow;     // the attacker
            public Stroke[] strokes;
            public Part grip;
            public Vector3 gripAt, gripFingers, gripPalm, gripElbow, shove;
            public float gripCurl, letGo;
        }

        internal static Way Get(byte id) => All[id < All.Length ? id : 0];

        private static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);

        private static readonly Way[] All =
        {
            // 0: from behind, fist in the collar, dragged off his heels, twice into the kidneys, thrown down to the left
            new Way
            {
                hip = new Track(0f, 0,0,0,  .16f, 0,0,.03f,  .36f, -.02f,-.07f,-.15f,  .62f, .02f,-.09f,-.12f,  .84f, .01f,-.05f,-.10f,  1.06f, -.05f,-.16f,-.06f,  1.34f, -.30f,-.42f,.16f,  1.60f, -.46f,-.66f,.34f),
                lean = new Track(0f, 0,0,0,  .16f, 3,0,0,  .36f, -13,-8,3,  .62f, -8,-12,4,  .84f, -10,-14,3,  1.06f, -4,-26,10,  1.34f, 20,-58,24,  1.60f, 48,-80,30),
                curl = new Track(0f, 0,0,0,  .18f, 6,0,0,  .38f, -16,8,-6,  .62f, 2,10,-10,  .84f, -20,14,-8,  1.10f, 12,8,-4,  1.60f, 26,0,6),
                head = new Track(0f, 0,0,0,  .16f, 8,0,0,  .34f, -24,10,8,  .62f, 6,-8,-6,  .84f, -28,14,8,  1.10f, 18,4,10,  1.60f, 30,0,14),
                fight = new Track(0f, 0,0,0,  .20f, 1,0,0,  .60f, .9f,0,0,  .90f, .5f,0,0,  1.2f, .15f,0,0,  1.6f, 0,0,0),
                legs = new Track(0f, 1,0,0,  1.05f, 1,0,0,  1.25f, .2f,0,0,  1.6f, 0,0,0),
                arms = new Track(0f, 0,0,0,  .16f, .1f,.1f,0,  .38f, .9f,.8f,.1f,  .66f, 1,1,.8f,  1.0f, .7f,1,1,  1.4f, .1f,.3f,1,  1.6f, 0,0,1),
                body = new Track(0f, 0,0,0,  .16f, 0,-.05f,.16f,  .36f, 0,-.07f,.05f,  .52f, .02f,-.08f,.13f,  .80f, .02f,-.05f,.13f,  1.06f, -.02f,-.10f,.08f,  1.40f, -.06f,-.16f,.16f,  1.95f, 0,0,0),
                trunk = new Track(0f, 0,0,0,  .16f, 14,16,0,  .36f, 2,26,0,  .42f, 12,-16,0,  .62f, 8,18,0,  .74f, 14,-22,0,  1.06f, 4,18,0,  1.36f, 26,-26,0,  1.95f, 0,0,0),
                stride = new Track(0f, 0,0,0,  .16f, 0,0,.24f,  1.5f, -.04f,0,.26f,  1.95f, 0,0,0),
                eye = new Track(0f, 0,0,0,  .15f, .01f,-.04f,.13f,  .36f, .06f,-.02f,-.05f,  .46f, .05f,-.05f,.05f,  .62f, .07f,-.03f,-.02f,  .78f, .05f,-.07f,.07f,  1.06f, .02f,-.05f,.0f,  1.38f, -.10f,-.20f,.12f,  1.62f, -.08f,-.16f,.08f,  1.95f, 0,0,0),
                eyeTurn = new Track(0f, 0,0,0,  .15f, 3,-2,-3,  .36f, -5,4,5,  .46f, 4,-3,-5,  .62f, -2,3,3,  .78f, 5,-4,-7,  1.06f, -3,4,5,  1.38f, 5,-7,10,  1.70f, 1,-1,2,  1.95f, 0,0,0),
                follow = new Track(0f, 0,0,0,  .3f, .35f,0,0,  1.0f, .5f,0,0,  1.35f, .9f,0,0,  1.6f, .85f,0,0,  1.95f, 0,0,0),
                strokes = new[]
                {
                    new Stroke { from = .08f, enter = .42f, leave = .56f, part = Part.Belly, at = V(.14f,.12f,-.13f), dir = V(-.70f,.14f,.70f), wide = V(.14f,-.06f,0), draw = .30f, depth = .15f, roll = 0f, twist = 18f },
                    new Stroke { from = .58f, enter = .78f, leave = 1.04f, part = Part.Neck, at = V(.075f,.02f,-.03f), dir = V(-.88f,-.28f,.38f), wide = V(.12f,.08f,0), draw = .30f, depth = .14f, roll = -8f, twist = 48f },
                },
                grip = Part.Neck, gripAt = V(-.095f,-.03f,-.085f), gripFingers = V(.35f,.55f,.75f), gripPalm = V(.75f,-.45f,.25f), gripElbow = V(-.65f,-.80f,0), gripCurl = .92f, letGo = 1.32f, shove = V(-.16f,-.10f,.22f),
            },
            // 1: from behind, hand over the mouth, head back, the blade into the side of the neck, lowered to the ground
            new Way
            {
                hip = new Track(0f, 0,0,0,  .18f, 0,0,.02f,  .42f, -.03f,-.05f,-.17f,  .70f, .02f,-.09f,-.17f,  1.0f, .0f,-.16f,-.14f,  1.30f, .12f,-.38f,-.02f,  1.72f, .30f,-.68f,.14f),
                lean = new Track(0f, 0,0,0,  .18f, 2,0,0,  .42f, -15,6,-4,  .70f, -12,10,-6,  1.0f, -10,16,-8,  1.30f, 2,34,-20,  1.72f, 22,56,-38),
                curl = new Track(0f, 0,0,0,  .20f, 4,0,0,  .44f, -20,-8,6,  .72f, -14,-10,8,  1.0f, -10,-6,8,  1.4f, 14,0,0,  1.72f, 24,0,-8),
                head = new Track(0f, 0,0,0,  .16f, 4,0,0,  .36f, -34,-14,10,  .70f, -30,-18,14,  1.0f, -24,-14,12,  1.4f, 14,-4,-8,  1.72f, 26,0,-14),
                fight = new Track(0f, 0,0,0,  .22f, 1,0,0,  .55f, 1,0,0,  .85f, .6f,0,0,  1.2f, .2f,0,0,  1.7f, 0,0,0),
                legs = new Track(0f, 1,0,0,  .95f, 1,0,0,  1.25f, .2f,0,0,  1.7f, 0,0,0),
                arms = new Track(0f, 0,0,0,  .18f, .1f,.1f,0,  .40f, 1,.9f,0,  .85f, 1,1,0,  1.15f, .6f,.8f,.1f,  1.5f, .1f,.2f,.5f,  1.7f, 0,0,1),
                body = new Track(0f, 0,0,0,  .18f, 0,-.03f,.17f,  .42f, 0,-.05f,.04f,  .60f, .02f,-.04f,.09f,  1.0f, .02f,-.08f,.05f,  1.40f, .05f,-.22f,.14f,  2.05f, 0,0,0),
                trunk = new Track(0f, 0,0,0,  .18f, 10,20,0,  .42f, -4,22,0,  .56f, 8,-14,0,  1.0f, 4,6,0,  1.45f, 28,14,0,  2.05f, 0,0,0),
                stride = new Track(0f, 0,0,0,  .18f, 0,0,.22f,  1.6f, 0,0,.24f,  2.05f, 0,0,0),
                eye = new Track(0f, 0,0,0,  .17f, .03f,-.02f,.13f,  .42f, .09f,.01f,-.07f,  .56f, .06f,-.03f,.03f,  .80f, .07f,-.03f,.0f,  1.05f, .06f,-.05f,-.02f,  1.45f, .10f,-.24f,.10f,  1.70f, .08f,-.20f,.08f,  2.05f, 0,0,0),
                eyeTurn = new Track(0f, 0,0,0,  .17f, 2,-3,-3,  .42f, -6,3,6,  .56f, 4,-4,-5,  .80f, 1,-2,-3,  1.05f, -3,4,5,  1.45f, 4,5,-9,  1.75f, 1,1,-2,  2.05f, 0,0,0),
                follow = new Track(0f, 0,0,0,  .3f, .3f,0,0,  1.0f, .45f,0,0,  1.4f, .9f,0,0,  1.7f, .85f,0,0,  2.05f, 0,0,0),
                strokes = new[]
                {
                    new Stroke { from = .10f, enter = .54f, leave = 1.02f, part = Part.Neck, at = V(.075f,.0f,-.02f), dir = V(-.80f,-.46f,.38f), wide = V(.05f,.10f,0), draw = .30f, depth = .13f, roll = -10f, twist = 40f },
                },
                grip = Part.Head, gripAt = V(-.075f,-.005f,.115f), gripFingers = V(.95f,.10f,-.10f), gripPalm = V(.05f,.0f,-1f), gripElbow = V(-.85f,-.55f,0), gripCurl = .42f, letGo = 1.44f, shove = V(.10f,-.12f,.10f),
            },
            // 2: from his left, helmet seized and turned, down into the collarbone, on his knees, pushed over
            new Way
            {
                hip = new Track(0f, 0,0,0,  .16f, .03f,0,.02f,  .38f, -.04f,-.08f,-.10f,  .60f, 0,-.24f,-.10f,  .95f, 0,-.34f,-.08f,  1.20f, .06f,-.46f,.06f,  1.55f, .16f,-.70f,.30f),
                lean = new Track(0f, 0,0,0,  .16f, 0,-6,-4,  .38f, -8,-34,6,  .60f, 4,-48,4,  .95f, 0,-54,2,  1.20f, 6,-58,-10,  1.55f, -46,-64,-18),
                curl = new Track(0f, 0,0,0,  .20f, 0,-10,-6,  .40f, 10,-16,8,  .60f, 22,-10,4,  .95f, 12,-6,2,  1.2f, -8,0,-6,  1.55f, -18,0,-10),
                head = new Track(0f, 0,0,0,  .16f, 0,-10,-12,  .36f, 14,-26,20,  .60f, 24,-12,10,  .95f, -18,-8,14,  1.2f, -22,0,-8,  1.55f, -10,0,-14),
                fight = new Track(0f, 0,0,0,  .20f, 1,0,0,  .55f, .9f,0,0,  .85f, .4f,0,0,  1.2f, .1f,0,0,  1.6f, 0,0,0),
                legs = new Track(0f, 1,0,0,  1.0f, 1,0,0,  1.2f, .2f,0,0,  1.6f, 0,0,0),
                arms = new Track(0f, 0,0,0,  .18f, .2f,.1f,0,  .40f, .8f,.8f,0,  .90f, .9f,1,.2f,  1.2f, .3f,.4f,.4f,  1.55f, 0,0,1),
                body = new Track(0f, 0,0,0,  .16f, 0,-.03f,.15f,  .38f, 0,.0f,.04f,  .52f, .02f,-.14f,.12f,  .95f, .01f,-.18f,.10f,  1.22f, 0,-.12f,.02f,  1.34f, 0,-.08f,.16f,  1.90f, 0,0,0),
                trunk = new Track(0f, 0,0,0,  .16f, 8,18,0,  .38f, -6,28,0,  .52f, 26,-18,0,  .95f, 22,-8,0,  1.20f, 6,20,0,  1.34f, 16,-20,0,  1.90f, 0,0,0),
                stride = new Track(0f, 0,0,0,  .16f, 0,0,.24f,  1.5f, 0,0,.24f,  1.90f, 0,0,0),
                eye = new Track(0f, 0,0,0,  .15f, .02f,-.02f,.12f,  .38f, .04f,.05f,-.06f,  .52f, .02f,-.12f,.07f,  .95f, .02f,-.16f,.03f,  1.18f, .02f,-.10f,-.05f,  1.34f, 0,-.13f,.12f,  1.90f, 0,0,0),
                eyeTurn = new Track(0f, 0,0,0,  .15f, 2,-3,-4,  .38f, -7,3,6,  .52f, 6,-3,-6,  .95f, 2,2,-3,  1.18f, -4,3,5,  1.34f, 5,-3,-5,  1.90f, 0,0,0),
                follow = new Track(0f, 0,0,0,  .3f, .4f,0,0,  .6f, .7f,0,0,  1.4f, .85f,0,0,  1.6f, .8f,0,0,  1.90f, 0,0,0),
                strokes = new[]
                {
                    new Stroke { from = .08f, enter = .50f, leave = 1.02f, part = Part.Neck, at = V(.06f,-.04f,-.07f), dir = V(-.22f,-.90f,.40f), wide = V(.08f,.05f,-.03f), draw = .34f, depth = .16f, roll = 0f, twist = 46f },
                },
                grip = Part.Head, gripAt = V(-.10f,.07f,-.05f), gripFingers = V(.20f,.55f,.80f), gripPalm = V(.95f,-.10f,-.15f), gripElbow = V(-.75f,-.75f,0), gripCurl = .38f, letGo = 1.20f, shove = V(.10f,-.02f,.34f),
            },
            // 3: from his right, far collar hooked, up under the ribs, lifted onto his toes, thrown to the left
            new Way
            {
                hip = new Track(0f, 0,0,0,  .16f, -.03f,0,.02f,  .36f, 0,-.06f,-.14f,  .50f, 0,.03f,-.10f,  .85f, 0,.05f,-.10f,  1.08f, -.08f,-.12f,-.04f,  1.36f, -.34f,-.44f,.12f,  1.60f, -.52f,-.68f,.26f),
                lean = new Track(0f, 0,0,0,  .16f, 0,6,4,  .36f, 6,30,-4,  .50f, -10,38,0,  .85f, -14,40,2,  1.08f, 4,28,12,  1.36f, 14,-6,42,  1.60f, 24,-20,62),
                curl = new Track(0f, 0,0,0,  .20f, 4,8,4,  .38f, 18,8,-6,  .52f, -14,6,-4,  .85f, -18,8,-2,  1.1f, 18,0,8,  1.60f, 26,0,14),
                head = new Track(0f, 0,0,0,  .16f, 0,8,8,  .36f, 20,8,-8,  .52f, -28,6,4,  .85f, -30,10,6,  1.1f, 20,0,12,  1.60f, 24,0,18),
                fight = new Track(0f, 0,0,0,  .20f, 1,0,0,  .55f, .9f,0,0,  .85f, .6f,0,0,  1.15f, .15f,0,0,  1.6f, 0,0,0),
                legs = new Track(0f, 1,0,0,  1.05f, 1,0,0,  1.25f, .2f,0,0,  1.6f, 0,0,0),
                arms = new Track(0f, 0,0,0,  .18f, .1f,.2f,0,  .40f, .8f,.9f,.6f,  .85f, .9f,1,.9f,  1.15f, .4f,.8f,1,  1.6f, 0,0,1),
                body = new Track(0f, 0,0,0,  .16f, 0,-.05f,.15f,  .36f, .02f,-.14f,.04f,  .50f, .02f,-.02f,.13f,  .85f, .01f,.0f,.10f,  1.10f, 0,-.06f,.06f,  1.40f, -.06f,-.14f,.12f,  1.95f, 0,0,0),
                trunk = new Track(0f, 0,0,0,  .16f, 10,16,0,  .36f, 14,28,0,  .50f, -4,-22,0,  .85f, -8,-16,0,  1.10f, 4,20,0,  1.38f, 20,-34,0,  1.95f, 0,0,0),
                stride = new Track(0f, 0,0,0,  .16f, 0,0,.24f,  1.5f, -.04f,0,.24f,  1.95f, 0,0,0),
                eye = new Track(0f, 0,0,0,  .15f, .02f,-.04f,.11f,  .36f, .05f,-.10f,-.04f,  .50f, .04f,.03f,.05f,  .85f, .05f,.04f,.0f,  1.08f, .04f,-.02f,-.03f,  1.40f, -.09f,-.20f,.10f,  1.62f, -.06f,-.15f,.08f,  1.95f, 0,0,0),
                eyeTurn = new Track(0f, 0,0,0,  .15f, 3,-2,3,  .36f, 5,3,5,  .50f, -7,-3,-6,  .85f, -4,1,-3,  1.08f, 0,4,4,  1.40f, 5,-8,11,  1.70f, 1,-1,2,  1.95f, 0,0,0),
                follow = new Track(0f, 0,0,0,  .3f, .4f,0,0,  1.0f, .45f,0,0,  1.35f, .9f,0,0,  1.6f, .85f,0,0,  1.95f, 0,0,0),
                strokes = new[]
                {
                    new Stroke { from = .08f, enter = .48f, leave = 1.04f, part = Part.Belly, at = V(.08f,.13f,-.14f), dir = V(-.55f,.52f,.65f), wide = V(.10f,-.12f,0), draw = .32f, depth = .17f, roll = 0f, twist = 55f },
                },
                grip = Part.Neck, gripAt = V(-.12f,-.02f,-.12f), gripFingers = V(.45f,.45f,.75f), gripPalm = V(.70f,-.50f,.25f), gripElbow = V(-.65f,-.80f,0), gripCurl = .92f, letGo = 1.34f, shove = V(-.20f,-.10f,.18f),
            },
            // 4: from the front, palm into the chest, low into the belly, again under the breastbone, shoved off: he stumbles back and falls
            new Way
            {
                hip = new Track(0f, 0,0,0,  .14f, 0,-.01f,.06f,  .34f, .02f,-.05f,.02f,  .48f, 0,-.05f,-.04f,  .64f, .02f,-.07f,-.02f,  .92f, 0,-.03f,-.06f,  1.10f, 0,-.08f,.04f,  1.34f, .06f,-.20f,.46f,  1.62f, .10f,-.50f,.80f),
                lean = new Track(0f, 0,0,0,  .14f, 8,0,0,  .34f, 2,-5,0,  .48f, -10,6,0,  .64f, -4,8,3,  .92f, -8,10,2,  1.10f, 4,6,0,  1.34f, 24,12,-4,  1.62f, 54,18,-8),
                curl = new Track(0f, 0,0,0,  .16f, 12,0,0,  .34f, 0,-6,0,  .48f, -26,6,0,  .64f, -16,10,4,  .82f, -30,6,0,  1.1f, -8,0,0,  1.34f, -22,0,4,  1.62f, 6,0,0),
                head = new Track(0f, 0,0,0,  .16f, -16,0,0,  .34f, 0,8,0,  .48f, -24,4,4,  .64f, 8,-8,-4,  .82f, -26,6,4,  1.1f, 6,0,0,  1.34f, -28,0,6,  1.62f, 10,0,0),
                fight = new Track(0f, 0,0,0,  .20f, 1,0,0,  .60f, .8f,0,0,  .95f, .4f,0,0,  1.2f, .1f,0,0,  1.6f, 0,0,0),
                legs = new Track(0f, 1,0,0,  1.40f, 1,0,0,  1.55f, .1f,0,0),
                arms = new Track(0f, 0,0,0,  .18f, .3f,.3f,0,  .40f, .7f,.8f,.6f,  .90f, .8f,1,.9f,  1.2f, .4f,.9f,1,  1.45f, .1f,.3f,.8f,  1.62f, 0,0,.5f),
                body = new Track(0f, 0,0,0,  .14f, 0,-.04f,.14f,  .32f, .01f,-.06f,.04f,  .46f, .02f,-.09f,.14f,  .62f, .02f,-.05f,.05f,  .80f, .02f,-.04f,.15f,  1.10f, 0,-.02f,.02f,  1.24f, 0,-.05f,.18f,  1.85f, 0,0,0),
                trunk = new Track(0f, 0,0,0,  .14f, 12,14,0,  .32f, 2,26,0,  .46f, 14,-18,0,  .62f, 6,16,0,  .80f, 12,-22,0,  1.10f, -4,18,0,  1.24f, 18,-24,0,  1.85f, 0,0,0),
                stride = new Track(0f, 0,0,0,  .16f, 0,0,.22f,  1.4f, 0,0,.24f,  1.85f, 0,0,0),
                eye = new Track(0f, 0,0,0,  .14f, .01f,-.03f,.10f,  .32f, .04f,-.02f,-.07f,  .46f, .04f,-.06f,.04f,  .62f, .05f,-.02f,-.05f,  .80f, .04f,-.05f,.05f,  1.08f, .02f,0,-.08f,  1.24f, 0,-.06f,.14f,  1.50f, 0,-.05f,.12f,  1.85f, 0,0,0),
                eyeTurn = new Track(0f, 0,0,0,  .14f, 3,-3,-4,  .32f, -3,4,4,  .46f, 5,-3,-6,  .62f, -2,3,3,  .80f, 5,-4,-7,  1.08f, -5,4,5,  1.24f, 5,-4,-6,  1.50f, 0,0,0,  1.85f, 0,0,0),
                follow = new Track(0f, 0,0,0,  .3f, .35f,0,0,  1.0f, .45f,0,0,  1.4f, .85f,0,0,  1.6f, .8f,0,0,  1.85f, 0,0,0),
                strokes = new[]
                {
                    new Stroke { from = .06f, enter = .44f, leave = .58f, part = Part.Belly, at = V(.06f,.08f,-.15f), dir = V(-.62f,.22f,.75f), wide = V(.12f,-.08f,0), draw = .30f, depth = .15f, roll = 0f, twist = 14f },
                    new Stroke { from = .60f, enter = .78f, leave = 1.06f, part = Part.Chest, at = V(.03f,-.06f,-.17f), dir = V(-.55f,.34f,.76f), wide = V(.12f,-.10f,0), draw = .28f, depth = .16f, roll = 6f, twist = 58f },
                },
                grip = Part.Neck, gripAt = V(-.075f,-.075f,-.125f), gripFingers = V(.30f,.80f,.45f), gripPalm = V(.35f,-.40f,.85f), gripElbow = V(-.60f,-.85f,0), gripCurl = .88f, letGo = 1.14f, shove = V(.02f,-.02f,.40f),
            },
            // 5: he kneels or crouches: head pressed down, the blade down into the nape, pushed flat
            new Way
            {
                hip = new Track(0f, 0,0,0,  .16f, 0,-.04f,.03f,  .40f, 0,-.10f,.0f,  .60f, .01f,-.16f,.03f,  .95f, 0,-.20f,.04f,  1.20f, .03f,-.34f,.16f,  1.45f, .06f,-.50f,.30f),
                lean = new Track(0f, 0,0,0,  .16f, 10,0,0,  .40f, 8,-6,3,  .60f, 24,4,4,  .95f, 22,6,4,  1.20f, 42,8,6,  1.45f, 66,10,8),
                curl = new Track(0f, 0,0,0,  .16f, 14,0,0,  .40f, 6,-6,-4,  .60f, 24,4,2,  .95f, 12,6,2,  1.45f, 18,0,4),
                head = new Track(0f, 0,0,0,  .16f, 24,0,0,  .40f, 26,-8,-6,  .60f, 34,6,4,  .95f, 8,8,6,  1.45f, 16,0,6),
                fight = new Track(0f, 0,0,0,  .18f, 1,0,0,  .50f, .9f,0,0,  .80f, .4f,0,0,  1.2f, .1f,0,0,  1.45f, 0,0,0),
                legs = new Track(0f, 1,0,0,  .9f, .6f,0,0,  1.15f, 0,0,0),
                arms = new Track(0f, 0,0,0,  .20f, .2f,.2f,0,  .45f, .7f,.6f,0,  .90f, .8f,.7f,0,  1.45f, 0,0,.5f),
                body = new Track(0f, 0,0,0,  .16f, 0,-.10f,.14f,  .40f, 0,-.10f,.05f,  .54f, .01f,-.24f,.13f,  .95f, .01f,-.26f,.10f,  1.18f, 0,-.16f,.06f,  1.75f, 0,0,0),
                trunk = new Track(0f, 0,0,0,  .16f, 22,12,0,  .40f, 8,26,0,  .54f, 36,-18,0,  .95f, 34,-10,0,  1.18f, 14,14,0,  1.75f, 0,0,0),
                stride = new Track(0f, 0,0,0,  .16f, 0,0,.22f,  1.3f, 0,0,.24f,  1.75f, 0,0,0),
                eye = new Track(0f, 0,0,0,  .16f, .02f,-.07f,.10f,  .40f, .05f,-.04f,-.03f,  .54f, .03f,-.18f,.08f,  .95f, .03f,-.18f,.05f,  1.18f, .03f,-.10f,.0f,  1.38f, .02f,-.10f,.06f,  1.75f, 0,0,0),
                eyeTurn = new Track(0f, 0,0,0,  .16f, 3,-2,-3,  .40f, -4,3,5,  .54f, 6,-3,-7,  .95f, 2,1,-3,  1.18f, -4,3,4,  1.75f, 0,0,0),
                follow = new Track(0f, 0,0,0,  .25f, .7f,0,0,  1.3f, .85f,0,0,  1.75f, 0,0,0),
                strokes = new[]
                {
                    new Stroke { from = .08f, enter = .52f, leave = 1.00f, part = Part.Neck, at = V(.03f,.0f,-.08f), dir = V(-.10f,-.86f,.50f), wide = V(.08f,.06f,-.04f), draw = .36f, depth = .15f, roll = 0f, twist = 40f },
                },
                grip = Part.Head, gripAt = V(-.06f,.11f,-.07f), gripFingers = V(.20f,.10f,.97f), gripPalm = V(.25f,-.90f,.20f), gripElbow = V(-.85f,-.25f,-.2f), gripCurl = .36f, letGo = 1.14f, shove = V(0,-.10f,.16f),
            },
            // 6: he lies: a knee beside him, shoulder torn up, twice into the ribs and the neck, dropped
            new Way
            {
                hip = new Track(0f, 0,0,0,  .22f, 0,0,0,  .44f, 0,.02f,-.03f,  1.0f, 0,.01f,-.02f,  1.4f, 0,0,0),
                lean = new Track(0f, 0,0,0,  .44f, -10,-6,-14,  1.0f, -8,-6,-10,  1.4f, 0,0,0),
                curl = new Track(0f, 0,0,0,  .22f, 4,0,0,  .44f, -22,-8,-18,  .60f, -10,-4,-12,  .82f, -24,-8,-16,  1.1f, -8,-4,-8,  1.35f, 4,0,0),
                head = new Track(0f, 0,0,0,  .22f, 10,0,0,  .44f, -30,-10,-8,  .60f, -4,8,-4,  .82f, -32,-10,-8,  1.1f, 0,0,0,  1.35f, 10,0,0),
                fight = new Track(0f, 0,0,0,  .24f, 1,0,0,  .65f, .8f,0,0,  1.0f, .3f,0,0,  1.3f, 0,0,0),
                legs = new Track(0f, 0,0,0),
                arms = new Track(0f, 0,0,0,  .26f, .1f,.1f,0,  .50f, .3f,.5f,.2f,  .95f, .3f,.5f,.2f,  1.35f, 0,0,.4f),
                body = new Track(0f, 0,0,0,  .22f, 0,-.24f,.10f,  .44f, 0,-.22f,.02f,  .52f, .01f,-.30f,.10f,  .68f, .01f,-.24f,.03f,  .84f, .01f,-.32f,.10f,  1.14f, 0,-.22f,.02f,  1.75f, 0,0,0),
                trunk = new Track(0f, 0,0,0,  .22f, 26,8,0,  .44f, 16,26,0,  .52f, 36,-16,0,  .68f, 20,22,0,  .84f, 38,-20,0,  1.14f, 18,12,0,  1.75f, 0,0,0),
                stride = new Track(0f, 0,0,0,  .22f, -.04f,0,.26f,  1.3f, -.04f,0,.26f,  1.75f, 0,0,0),
                eye = new Track(0f, 0,0,0,  .22f, .02f,-.16f,.08f,  .44f, .05f,-.12f,-.02f,  .52f, .04f,-.22f,.06f,  .68f, .05f,-.14f,.0f,  .84f, .04f,-.24f,.07f,  1.14f, .03f,-.14f,.0f,  1.36f, .02f,-.10f,.02f,  1.75f, 0,0,0),
                eyeTurn = new Track(0f, 0,0,0,  .22f, 3,-2,-3,  .44f, -4,4,6,  .52f, 5,-3,-6,  .68f, -2,3,4,  .84f, 6,-4,-8,  1.14f, -4,3,4,  1.75f, 0,0,0),
                follow = new Track(0f, 0,0,0,  .25f, .85f,0,0,  1.35f, .9f,0,0,  1.75f, 0,0,0),
                strokes = new[]
                {
                    new Stroke { from = .10f, enter = .50f, leave = .64f, part = Part.Chest, at = V(.12f,.09f,-.05f), dir = V(-.25f,-.88f,.40f), wide = V(.08f,.04f,-.04f), draw = .34f, depth = .14f, roll = 0f, twist = 12f },
                    new Stroke { from = .66f, enter = .82f, leave = 1.08f, part = Part.Neck, at = V(.05f,.05f,-.04f), dir = V(-.20f,-.90f,.38f), wide = V(.08f,.04f,-.04f), draw = .32f, depth = .14f, roll = 6f, twist = 48f },
                },
                grip = Part.Neck, gripAt = V(-.12f,.06f,-.10f), gripFingers = V(.45f,-.25f,.85f), gripPalm = V(.55f,-.75f,-.20f), gripElbow = V(-.85f,-.10f,-.3f), gripCurl = .9f, letGo = 1.12f, shove = V(0,-.10f,.06f),
            },
        };
    }
}
