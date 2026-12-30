using LR2.Combat;
using LR2.Core;
using Unity.AI.Navigation;
using UnityEngine;

namespace LR2.World.City
{
    /// <summary>Lane A: everything that stops feet and rounds, from <see cref="CityPlan"/>. In grey until the architecture draws it.</summary>
    public static class CityCore
    {
        /// <summary>The piece of road over the station that the street breach takes away (a collider with its own renderer).</summary>
        public static BoxCollider RoadLid { get; private set; }

        public static void Build(CityContext c)
        {
            RoadLid = null;
            Transform ground = CityContext.Child(c.Structures, "Ground"), blocks = CityContext.Child(c.Structures, "Blocks"), edges = CityContext.Child(c.Structures, "Edges"),
                deck = CityContext.Child(c.Structures, "Deck"), station = CityContext.Child(c.Structures, "Subway"), street = CityContext.Child(c.Props, "Street"),
                stairs = CityContext.Child(c.Structures, "Stairs"), sheets = CityContext.Child(c.Structures, "Sheets");
            foreach (var b in CityPlan.Solids)
            {
                string part = b.name.Length > 2 ? b.name.Substring(2) : b.name;
                var home = b.kind == CityPlan.Kind.Ground || b.kind == CityPlan.Kind.Lid ? ground
                    : b.kind == CityPlan.Kind.Edge ? edges
                    : part.StartsWith("Deck") || part.StartsWith("Plank") ? deck
                    : b.min.y < -1.5f ? station
                    : b.kind == CityPlan.Kind.Hard || b.kind == CityPlan.Kind.Low ? street : blocks;
                Vector3 inside = b.kind == CityPlan.Kind.Wall ? Inside(b) : Vector3.zero;
                var box = c.Solid(home, b.name, b.Centre, b.Size, Quaternion.identity, b.surface, CityDressing.Owns(b.name) ? null : b.mat, b.kind == CityPlan.Kind.Lid,
                    inside != Vector3.zero ? CityMat.Plaster : (CityMat?)null, inside);
                if (b.kind == CityPlan.Kind.Lid) RoadLid = box;
            }
            foreach (var b in CityPlan.Sheets) c.Solid(sheets, b.name, b.Centre, b.Size, Quaternion.identity, b.surface, b.mat, true);
            foreach (var p in CityDressing.Posts()) c.Solid(street, p.name, p.centre, p.size, SurfaceType.Metal, null);
            foreach (var s in CityPlan.Stairs) Steps(c, stairs, s);
            Clip(c);
        }

        /// <summary>For an outer wall of a block with rooms: the way into the room. Zero for every other box.</summary>
        public static Vector3 Inside(CityPlan.Box b)
        {
            Vector3 m = b.Centre, s = b.Size;
            foreach (var f in CityPlan.Blocks)
            {
                if (f.name == "T" || f.name == "K2" || !f.Holds(m) || m.y < 0f) continue;
                if (s.x < 0.45f && Mathf.Abs(b.min.x - f.x0) < 0.01f) return Vector3.right;
                if (s.x < 0.45f && Mathf.Abs(b.max.x - f.x1) < 0.01f) return Vector3.left;
                if (s.z < 0.45f && Mathf.Abs(b.min.z - f.z0) < 0.01f) return Vector3.forward;
                if (s.z < 0.45f && Mathf.Abs(b.max.z - f.z1) < 0.01f) return Vector3.back;
            }
            return Vector3.zero;
        }

        /// <summary>One smooth slope for the feet, and the steps one sees over it.</summary>
        private static void Steps(CityContext c, Transform home, CityPlan.Stair s)
        {
            const float Thick = 0.3f;
            Vector3 run = s.head - s.foot, flat = new Vector3(run.x, 0f, run.z);
            float len = run.magnitude;
            var turn = Quaternion.LookRotation(run.normalized, Vector3.Cross(run, Vector3.Cross(Vector3.up, run)).normalized);
            Vector3 mid = (s.foot + s.head) * 0.5f - turn * Vector3.up * (Thick * 0.5f);
            bool metal = s.name.Contains("Yard") || s.name.Contains("K2") || s.name.Contains("_T_");
            var mat = metal ? CityMat.MetalRust : s.name.Contains("Sub") ? CityMat.Tile : CityMat.Concrete;
            c.Solid(home, s.name, mid, new Vector3(s.width, Thick, len), turn, metal ? SurfaceType.Metal : SurfaceType.Concrete, null, false);
            c.Draw(mat, CityMeshes.Box(new Vector3(s.width, 0.12f, len), mid), Matrix4x4.TRS(mid - turn * Vector3.up * 0.12f, turn, Vector3.one));
            int n = Mathf.Max(3, Mathf.RoundToInt(run.y / 0.18f));
            var level = Quaternion.LookRotation(flat.normalized);
            float going = flat.magnitude / n, rise = run.y / n;
            var step = CityMeshes.Box(new Vector3(s.width, rise, going + 0.02f), s.foot);
            for (int i = 0; i < n; i++)
                c.Draw(mat, step, Matrix4x4.TRS(s.foot + flat.normalized * (going * (i + 0.5f)) + Vector3.up * (rise * (i + 0.5f) - 0.04f), level, Vector3.one));
        }

        /// <summary>The invisible walls round the play area, and its ceiling.</summary>
        private static void Clip(CityContext c)
        {
            const float High = 17f, Low = -6f;
            var home = CityContext.Child(c.Structures, "PlayerClip");
            void Wall(Vector3 at, Vector3 size, bool noNav)
            {
                var go = new GameObject("Clip");
                go.transform.SetParent(home, false);
                go.transform.localPosition = at;
                go.layer = LR2Layers.PlayerClip;
                go.AddComponent<BoxCollider>().size = size;
                if (noNav) go.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
            }
            float x = CityPlan.HalfX, z = CityPlan.HalfZ, h = High - Low, y = (High + Low) * 0.5f;
            Wall(new Vector3(-x - 0.2f, y, 0f), new Vector3(0.4f, h, z * 2f + 2f), false);
            Wall(new Vector3(x + 0.2f, y, 0f), new Vector3(0.4f, h, z * 2f + 2f), false);
            Wall(new Vector3(0f, y, -z - 0.2f), new Vector3(x * 2f + 2f, h, 0.4f), false);
            Wall(new Vector3(0f, y, z + 0.2f), new Vector3(x * 2f + 2f, h, 0.4f), false);
            Wall(new Vector3(0f, High + 0.2f, 0f), new Vector3(x * 2f + 2f, 0.4f, z * 2f + 2f), true);
        }
    }
}
