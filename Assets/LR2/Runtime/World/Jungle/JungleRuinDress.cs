using UnityEngine;

namespace LR2.World.Jungle
{
    /// <summary>Gives the two things that move in a match (the temple's lintel, the hanging span) the look of what stands round them.</summary>
    public static class JungleRuinDress
    {
        public static void Events(JungleContext c)
        {
            var events = c.Structures.Find("Events");
            if (events == null) return;
            var r = new Ruin(c);
            Put(c, events.Find("Event_TempleLintel"), r, r.LintelShape);
            Put(c, events.Find("Event_BridgeSpan"), r, r.SpanShape);
        }

        private static void Put(JungleContext c, Transform t, Ruin r, System.Action<Vector3> draw)
        {
            if (t == null) return;
            var filter = t.GetComponent<MeshFilter>();
            var renderer = t.GetComponent<MeshRenderer>();
            if (filter == null || renderer == null) return;
            Vector3 size = t.localScale;
            r.K.World();
            draw(size);
            filter.sharedMesh = r.K.Bake(c, size, out var mats);
            renderer.sharedMaterials = mats;
        }
    }

    internal sealed partial class Ruin
    {
        // round the middle of the box, x y z as the box's own
        public void LintelShape(Vector3 s)
        {
            Rng = C.Rng("lintel");
            K.Use(RM.Stone);
            Block(Vector3.zero, s - new Vector3(0.05f, 0.04f, 0.02f), Quaternion.identity, 0.06f, 0.6f);
            foreach (float side in new[] { -1f, 1f })
            {
                Vector3 n = Vector3.right * side, face = n * (s.x * 0.5f - 0.025f);
                for (int i = 0; i < 4; i++) Motif(new[] { 6, 0, 0, 6 }[i], face + Vector3.forward * ((i - 1.5f) * 0.86f), Vector3.forward * side, Vector3.up, n, 0.72f, 0.56f);
                K.Use(RM.StoneDark);
                foreach (float y in new[] { -0.4f, 0.4f }) Block(face + Vector3.up * y, new Vector3(0.09f, 0.09f, s.z - 0.1f), Quaternion.identity, 0.015f, 0.4f);
                Burst(face + Vector3.forward * F(-1f, 1f), n, 0.4f, 6);
                K.Use(RM.Stone);
            }
            for (int i = 0; i < 4; i++) Moss(new Vector3(F(-0.2f, 0.2f), s.y * 0.5f - 0.02f, F(-1.6f, 1.6f)), Vector3.up, 0.35f, 0.4f);
        }

        public void SpanShape(Vector3 s)
        {
            Rng = C.Rng("span");
            float a = -s.x * 0.5f;
            while (a < s.x * 0.5f - 0.05f)
            {
                float w = Mathf.Min(F(0.22f, 0.3f), s.x * 0.5f - a);
                K.Use(Chance(0.35f) ? RM.Wood : RM.WoodDark);
                Block(new Vector3(a + w * 0.5f, s.y * 0.5f - 0.05f, F(-0.05f, 0.05f)), new Vector3(w - 0.025f, 0.09f, s.z + F(-0.15f, 0.15f)), Yaw(F(-2f, 2f)), 0.012f, 0.25f);
                a += w;
            }
            foreach (float z in new[] { -s.z * 0.42f, s.z * 0.42f }) Girder(new Vector3(-s.x * 0.5f, -0.04f, z), new Vector3(s.x * 0.5f, -0.04f, z), 0.2f);
            K.Use(RM.Rust);
            for (float x = -s.x * 0.45f; x < s.x * 0.5f; x += 1.1f) K.Beam(new Vector3(x, -0.09f, -s.z * 0.42f), new Vector3(x + 0.6f, -0.09f, s.z * 0.42f), 0.06f, 0.04f);
        }
    }
}
