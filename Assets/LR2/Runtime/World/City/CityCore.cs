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
                var box = c.Solid(home, b.name, b.Centre, b.Size, Quaternion.identity, b.surface, CityDressing.Owns(b.name) || CityArchitecture.Draws(b.name) ? null : b.mat, b.kind == CityPlan.Kind.Lid,
                    inside != Vector3.zero ? CityMat.Plaster : (CityMat?)null, inside);
                if (b.kind == CityPlan.Kind.Lid) RoadLid = box;
            }
            foreach (var b in CityPlan.Sheets) c.Solid(sheets, b.name, b.Centre, b.Size, Quaternion.identity, b.surface, b.mat, true);
            foreach (var p in CityDressing.Posts()) c.Solid(street, p.name, p.centre, p.size, SurfaceType.Metal, null);
            foreach (var s in CityPlan.Stairs) Steps(c, stairs, s);
            Clip(c);
            Physics.SyncTransforms();
            foreach (var s in CityPlan.Stairs) Rails(c, s);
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
            var mat = metal ? CityMat.MetalRust : CityMat.Concrete;
            c.Solid(home, s.name, mid, new Vector3(s.width, Thick, len), turn, metal ? SurfaceType.Metal : SurfaceType.Concrete, null, false);
            if (!metal) c.Draw(mat, CityMeshes.Box(new Vector3(s.width, 0.12f, len), mid), Matrix4x4.TRS(mid - turn * Vector3.up * 0.12f, turn, Vector3.one));
            int n = Mathf.Max(3, Mathf.RoundToInt(run.y / 0.18f));
            var level = Quaternion.LookRotation(flat.normalized);
            float going = flat.magnitude / n, rise = run.y / n;
            var step = CityMeshes.Box(new Vector3(s.width, rise, going + 0.02f), s.foot);
            if (metal)
            {
                // folded plate between two channels: from below one sees the steps, not a ramp
                Vector3 ahead = flat.normalized, side = Vector3.Cross(Vector3.up, ahead);
                float inner = s.width - 0.1f;
                Mesh tread = CityMeshes.Box(new Vector3(inner, 0.035f, going + 0.045f), s.foot), riser = CityMeshes.Box(new Vector3(inner, rise, 0.012f), s.foot), lip = CityMeshes.Box(new Vector3(inner, 0.05f, 0.012f), s.foot);
                Mesh web = CityMeshes.Box(new Vector3(0.012f, 0.27f, len + 0.12f), mid), flange = CityMeshes.Box(new Vector3(0.07f, 0.014f, len + 0.12f), mid);
                for (int i = 0; i < n; i++)
                {
                    Vector3 top = s.foot + ahead * (going * (i + 0.5f)) + Vector3.up * (rise * (i + 1) - 0.04f);
                    c.Draw(mat, tread, Matrix4x4.TRS(top - Vector3.up * 0.0175f - ahead * 0.0225f, level, Vector3.one));
                    c.Draw(CityMat.MetalDark, lip, Matrix4x4.TRS(top - Vector3.up * 0.026f - ahead * (going * 0.5f + 0.047f), level, Vector3.one));
                    c.Draw(mat, riser, Matrix4x4.TRS(top - Vector3.up * (rise * 0.5f + 0.02f) - ahead * (going * 0.5f), level, Vector3.one));
                }
                foreach (float e in new[] { -1f, 1f })
                {
                    Vector3 at = mid + side * (e * (s.width * 0.5f - 0.03f)) + turn * Vector3.up * 0.06f;
                    c.Draw(mat, web, Matrix4x4.TRS(at, turn, Vector3.one));
                    foreach (float u in new[] { -0.135f, 0.135f }) c.Draw(mat, flange, Matrix4x4.TRS(at + turn * Vector3.up * u - side * (e * 0.03f), turn, Vector3.one));
                }
                return;
            }
            for (int i = 0; i < n; i++)
                c.Draw(mat, step, Matrix4x4.TRS(s.foot + flat.normalized * (going * (i + 0.5f)) + Vector3.up * (rise * (i + 0.5f) - 0.04f), level, Vector3.one));
        }

        /// <summary>A handrail on every side of a stair that no wall closes, with an invisible wall in it for the feet (rounds pass): 12-30, bots that
        /// cut the corner at the foot fell off the side half way up, and a person who strafes would too.</summary>
        private static void Rails(CityContext c, CityPlan.Stair s)
        {
            Vector3 run = s.head - s.foot, side = Vector3.Cross(Vector3.up, run).normalized;
            var turn = Quaternion.LookRotation(run.normalized, Vector3.Cross(run, Vector3.Cross(Vector3.up, run)).normalized);
            float len = run.magnitude;
            var home = CityContext.Child(c.Structures, "PlayerClip");
            for (int k = -1; k <= 1; k += 2)
            {
                Vector3 edge = side * (k * (s.width * 0.5f + 0.03f));
                int shut = 0;
                for (int i = 0; i < 4; i++)
                    if (Physics.Raycast(s.foot + run * (0.3f + 0.2f * i) + Vector3.up * 0.9f, side * k, s.width * 0.5f + 0.4f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) shut++;
                if (shut >= 3) continue;
                const float From = 0.8f;
                Vector3 mid = s.foot + run.normalized * ((len + From) * 0.5f) + edge;
                var go = new GameObject("Clip_Rail");
                go.transform.SetParent(home, false);
                go.transform.SetPositionAndRotation(mid + Vector3.up * 0.62f, turn);
                go.layer = LR2Layers.PlayerClip;
                go.AddComponent<BoxCollider>().size = new Vector3(0.06f, 1.24f, len - From);
                foreach (float h in new[] { 0.98f, 0.52f })
                {
                    float thick = h > 0.6f ? 0.05f : 0.035f;
                    c.Draw(CityMat.MetalDark, CityMeshes.Box(new Vector3(thick, thick, len - From), mid), Matrix4x4.TRS(mid + Vector3.up * h, turn, Vector3.one));
                }
                int posts = Mathf.Max(2, Mathf.RoundToInt((len - From) / 1.5f) + 1);
                for (int i = 0; i < posts; i++)
                {
                    Vector3 at = s.foot + run.normalized * Mathf.Lerp(From + 0.03f, len - 0.03f, i / (posts - 1f)) + edge + Vector3.up * 0.42f;
                    c.Draw(CityMat.MetalDark, CityMeshes.Box(new Vector3(0.045f, 1.12f, 0.045f), at), Matrix4x4.TRS(at, Quaternion.LookRotation(new Vector3(run.x, 0f, run.z).normalized), Vector3.one));
                }
            }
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
