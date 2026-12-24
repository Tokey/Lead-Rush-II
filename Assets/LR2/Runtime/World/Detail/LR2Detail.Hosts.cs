using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LR2.World.Detail
{
    /// <summary>
    /// Reads the things of the map, with the same rules as the host lists that the families are drawn and tested with (hosts.py): props with
    /// levels of their own are one thing, everything else with a box is one, what is drawn without a box belongs to the thing above it.
    /// <c>-lr2DetailDump</c> writes the list, to compare the two.
    /// </summary>
    public sealed partial class LR2Detail
    {
        private static readonly string[] NotThese = { "Clip", "MoveBlock", "RampCollider", "StairPocket", "IndoorVolume", "BurningBarrel", "RS_WarDebris", "RS_DirtDrifts", "Water", "LaneX", "LaneZ", "Line", "RangeLine" };
        /// <summary>Made while the game runs or by the build (RS_RoofBits, Editor/LR2RoofBits), not part of the map; with everything under it.</summary>
        private static readonly string[] NotOfTheMap = { "RS_RoofBits", "B324", "B329", "[LR2", "LR2D_", "BigFall", "OldStack", "Stack", "LR2 ", "Old bullet hole", "Stain " };
        private readonly Dictionary<int, List<Renderer>> _drawnBy = new Dictionary<int, List<Renderer>>();

        private sealed class Reading
        {
            public readonly List<DetailSource> all = new List<DetailSource>();
            public readonly List<List<Renderer>> drawn = new List<List<Renderer>>();
            public readonly Queue<(Transform t, string path, int depth, int above)> next = new Queue<(Transform, string, int, int)>();
            /// <summary>Lamps by path: the parts of a lamp belong to its body.</summary>
            public readonly Dictionary<string, int> lamps = new Dictionary<string, int>();
        }

        private List<DetailSource> Collect(Scene scene)
        {
            var r = new Reading();
            foreach (var root in scene.GetRootGameObjects())
                if (root.activeInHierarchy && root.transform.Find("Environment") != null) r.next.Enqueue((root.transform, root.name, 1, -1));
            // by depth, so that a thing is there before its parts
            while (r.next.Count > 0)
            {
                var (t, path, depth, above) = r.next.Dequeue();
                Read(r, t, path, depth, above);
            }
            // parts of lamps that came before the body
            foreach (var s in r.all)
                if (s.Of < 0 && !s.Solid && LampOf(s.Path, out string lamp) && r.lamps.TryGetValue(lamp, out int body) && r.all[body] != s) s.Of = body;
            // hosts are numbered in the order of the list, as DetailMap does it
            int id = 0;
            var ids = new int[r.all.Count];
            for (int i = 0; i < ids.Length; i++) ids[i] = r.all[i].Of < 0 ? id++ : -1;
            for (int i = 0; i < ids.Length; i++)
            {
                int o = i, guard = 0;
                while (r.all[o].Of >= 0 && guard++ < 8) o = r.all[o].Of;
                if (ids[o] < 0) continue;
                if (!_drawnBy.TryGetValue(ids[o], out var l)) _drawnBy[ids[o]] = l = new List<Renderer>(1);
                l.AddRange(r.drawn[i]);
            }
            return r.all;
        }

        private static bool Starts(string s, string[] any) { foreach (var a in any) if (s.StartsWith(a, StringComparison.Ordinal)) return true; return false; }
        private static bool LampOf(string path, out string lamp)
        {
            lamp = null;
            int a = path.IndexOf("/Lamp_", StringComparison.Ordinal);
            if (a < 0) return false;
            int b = path.IndexOf('/', a + 1);
            lamp = b < 0 ? path : path.Substring(0, b);
            return true;
        }

        private static void Read(Reading r, Transform t, string path, int depth, int above)
        {
            var go = t.gameObject;
            string n = t.name;
            if (!go.activeSelf || Starts(n, NotOfTheMap) || n == "Background" || n == "Nature") return;
            bool elsewhere = depth == 2 && (n == "Gameplay" || n == "Systems" || n == "Lighting" || n == "PostFX");
            int me = above;
            if (depth > 1 && IsProp(t, n))
            {
                me = Prop(r, t, path);
                // a drum inside another one: the prop that is really drawn
                foreach (Transform c in t) if (c.gameObject.activeSelf && c.name.StartsWith("RS_SM_", StringComparison.Ordinal)) Prop(r, c, path + "/" + c.name);
                return;
            }
            if (depth > 1 && !elsewhere && !Starts(n, NotThese) && !path.Contains("/Gameplay/") && !path.Contains("/Systems/") && !path.Contains("/Lighting/") && !path.Contains("/PostFX/") && !path.Contains("PlayerClip"))
                me = Thing(r, t, n, path, above);
            foreach (Transform c in t) r.next.Enqueue((c, path + "/" + c.name, depth + 1, me));
        }

        /// <summary>A prop of a pack: its levels and its shape are below it.</summary>
        private static bool IsProp(Transform t, string n)
        {
            if (n.StartsWith("LR2_AmmoCrate", StringComparison.Ordinal) || n.StartsWith("LR2_GrenadeStation", StringComparison.Ordinal)) return true;
            if (t.TryGetComponent(out LODGroup _)) return true;
            return (n.StartsWith("SM_", StringComparison.Ordinal) || n == "Mesh") && !(t.TryGetComponent(out BoxCollider b) && (b.size - Vector3.one).sqrMagnitude < 0.01f);
        }

        private static int Prop(Reading r, Transform t, string path)
        {
            string n = t.name;
            // the modular one takes their place, and none of the players' stations is touched
            if (n.StartsWith("SM_Trashcan", StringComparison.OrdinalIgnoreCase) || n.IndexOf("ScansFactory", StringComparison.Ordinal) >= 0) return -1;
            var s = new DetailSource { Path = path, Solid = true, Drawn = true, Destructible = t.GetComponentInParent<DestructibleProp>() != null, Object = t };
            var drawn = new List<Renderer>();
            Transform look = t.Find("RS_Visual");
            MeshRenderer first = null;
            bool station = n.StartsWith("LR2_", StringComparison.Ordinal);
            foreach (var m in (look != null ? look : t).GetComponentsInChildren<MeshRenderer>(false))
            {
                if (first == null) first = m;
                // the placards and the ready strip of a station stay as they are: not replaced, so never turned into casters only
                if (station && (m.name.StartsWith("Stencil", StringComparison.Ordinal) || m.name.StartsWith("Strip", StringComparison.Ordinal))) continue;
                if (m.enabled && !m.name.StartsWith("LR2D_", StringComparison.Ordinal) && (look != null || !Under(m.transform, t, "RS_SM_"))) drawn.Add(m);
            }
            var box = look == null && !station ? t.GetComponentInChildren<BoxCollider>() : null;
            // the drawn mesh of a jersey barrier or a range column has loose stones beside it: the collider is the thing itself
            if (n.StartsWith("SM_ConcreteColumn", StringComparison.Ordinal)) box = t.GetComponentInChildren<BoxCollider>();
            MeshCollider hull = n.StartsWith("SM_Jersey", StringComparison.Ordinal) && t.TryGetComponent(out MeshCollider mc) && !mc.isTrigger && mc.sharedMesh != null ? mc : null;
            if (station) Box(s, t, new Vector3(0f, 0.25f, 0f), new Vector3(0.94f, 0.5f, 0.52f));
            else if (box != null && !box.isTrigger) Box(s, box.transform, box.center, box.size);
            else if (hull != null) Box(s, hull.transform, hull.sharedMesh.bounds.center, hull.sharedMesh.bounds.size);
            else if (first != null) Measure(s, first);
            else return -1;
            if (look != null && first != null) s.Materials = Names(first);
            // both stations are painted like the ammo chest; without a name they would draw as dark metal
            else if (station) s.Materials = new[] { "M_AmmoCrate" };
            r.all.Add(s);
            r.drawn.Add(drawn);
            return r.all.Count - 1;
        }

        private static bool Under(Transform t, Transform top, string name)
        {
            for (; t != null && t != top; t = t.parent) if (t.name.StartsWith(name, StringComparison.Ordinal)) return true;
            return false;
        }

        private static int Thing(Reading r, Transform t, string n, string path, int above)
        {
            t.TryGetComponent(out MeshRenderer own);
            t.TryGetComponent(out CellWall wall);
            BoxCollider box = wall != null ? wall.Box : null;
            if (box == null) foreach (var b in t.GetComponents<BoxCollider>()) if (b.enabled && !b.isTrigger) { box = b; break; }
            bool drawn = own != null && (own.enabled || wall != null);
            var renderers = new List<Renderer>();
            if (drawn) renderers.Add(own);
            if (box != null)
            {
                var s = new DetailSource { Path = path, Solid = true, Destructible = t.TryGetComponent(out DestructibleProp _), Object = t };
                bool lamp = LampOf(path, out string lampPath);
                s.UnitBox = !lamp && (box.size - Vector3.one).magnitude < 0.05f && box.center.magnitude < 0.05f;
                Box(s, t, box.center, box.size);
                if (drawn) s.Materials = Names(own);
                else
                {
                    var look = t.Find("RS_Visual");
                    if (look != null && look.TryGetComponent(out MeshRenderer m) && m.enabled) { s.Materials = Names(m); renderers.Add(m); }
                }
                s.Drawn = drawn || s.Materials.Length > 0;
                if (lamp && !r.lamps.ContainsKey(lampPath)) r.lamps[lampPath] = r.all.Count;
                r.all.Add(s);
                r.drawn.Add(renderers);
                return r.all.Count - 1;
            }
            if (!drawn || n == "RS_Visual" && above >= 0) return above;
            var part = new DetailSource { Path = path, Of = above, Drawn = true, Materials = Names(own), Object = t };
            if (part.Materials.Length == 0) return above;
            Measure(part, own);
            r.all.Add(part);
            r.drawn.Add(renderers);
            return above >= 0 ? above : r.all.Count - 1;
        }

        private static string[] Names(MeshRenderer m)
        {
            m.GetSharedMaterials(s_mats);
            var l = new List<string>(s_mats.Count);
            foreach (var x in s_mats) if (x != null) l.Add(x.name);
            return l.ToArray();
        }

        private static void Box(DetailSource s, Transform t, Vector3 centre, Vector3 size)
        {
            Vector3 k = t.lossyScale;
            s.Size = new Vector3(Mathf.Abs(size.x * k.x), Mathf.Abs(size.y * k.y), Mathf.Abs(size.z * k.z));
            s.ToWorld = DetailSink.Matrix(t.TransformPoint(centre), t.rotation);
        }

        /// <summary>The box of what is drawn. In a build the still things of a map share one big mesh, so only their box along the axes of the
        /// world is known: for a thing that is turned about the upright axis the sides follow from it.</summary>
        private static void Measure(DetailSource s, MeshRenderer m)
        {
            var t = m.transform;
            var mesh = m.TryGetComponent(out MeshFilter f) ? f.sharedMesh : null;
            if (!m.isPartOfStaticBatch && mesh != null) { Box(s, t, mesh.bounds.center, mesh.bounds.size); return; }
            Bounds b = m.bounds;
            Vector3 up = t.up, e = b.size;
            float c = Mathf.Abs(t.right.x), d = Mathf.Abs(t.right.z);
            Vector3 size;
            if (Mathf.Abs(up.y) > 0.99f)
            {
                // ex = c a + d b, ez = d a + c b
                float det = c * c - d * d;
                size = Mathf.Abs(det) > 0.2f ? new Vector3((e.x * c - e.z * d) / det, e.y, (e.z * c - e.x * d) / det) : new Vector3((e.x + e.z) / (2f * (c + d)), e.y, (e.x + e.z) / (2f * (c + d)));
                if (size.x < 0.005f || size.z < 0.005f) size = new Vector3(Mathf.Max(0.005f, size.x), e.y, Mathf.Max(0.005f, size.z));
            }
            else
            {
                // lying or leaning: right when its axes lie along those of the world
                Vector3 Along(Vector3 a) => new Vector3(Mathf.Abs(a.x), Mathf.Abs(a.y), Mathf.Abs(a.z));
                size = new Vector3(Vector3.Dot(Along(t.right), e), Vector3.Dot(Along(up), e), Vector3.Dot(Along(t.forward), e));
            }
            s.Size = size;
            s.ToWorld = DetailSink.Matrix(b.center, t.rotation);
        }

        /// <summary>The list as hosts.py writes it: path, the thing it belongs to, flags, size, matrix, materials.</summary>
        private void Dump(string scene)
        {
            var text = new StringBuilder();
            string N(float v) => v.ToString("0.######", CultureInfo.InvariantCulture);
            foreach (var s in _sources)
            {
                text.Append(s.Path).Append('\t').Append(s.Of).Append('\t').Append(s.Solid ? "S" : "").Append(s.Drawn ? "D" : "").Append(s.Destructible ? "X" : "").Append(s.UnitBox ? "U" : "");
                text.Append('\t').Append(N(s.Size.x)).Append(' ').Append(N(s.Size.y)).Append(' ').Append(N(s.Size.z)).Append('\t');
                for (int r = 0; r < 3; r++) for (int c = 0; c < 4; c++) text.Append(r + c > 0 ? " " : "").Append(N(s.ToWorld[r, c]));
                text.Append('\t').Append(string.Join(";", s.Materials)).Append('\n');
            }
            string folder = LR2.Core.LR2RunFlags.Text("-lr2OutDir", Application.persistentDataPath), file = Path.Combine(folder, "detail_hosts_" + scene.Replace("LR2_", "") + ".txt");
            File.WriteAllText(file, text.ToString());
            Debug.Log($"[LR2] Detail: {_sources.Count} things of the map written to {file}");
        }
    }
}
