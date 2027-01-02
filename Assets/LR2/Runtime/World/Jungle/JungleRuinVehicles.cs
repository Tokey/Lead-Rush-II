using System.Collections.Generic;
using LR2.Combat;
using LR2.World.Jungle;
using UnityEngine;

namespace LR2.World.Detail
{
    /// <summary>Lends the burnt vehicles of the other maps to the jungle: drawn into a sink of their own.</summary>
    internal sealed partial class DetailWrecks
    {
        internal static void JungleTruck(DetailSink s, Matrix4x4 world, int seed) => Truck(s, world, seed);
        internal static void JungleCar(DetailSink s, Matrix4x4 world, int seed) => Car(s, world, CarBody.Estate, seed, true);
    }
}

namespace LR2.World.Jungle
{
    internal sealed partial class Ruin
    {
        public void Vehicles()
        {
            // a truck that did not get away, on the east edge; a burnt car by the strip's west side
            Vehicle("Truck", On(42.4f, 10.4f), -87f, 303, true);
            Vehicle("Jeep", On(16.3f, -15.5f), -62f, 118, false);
            Rng = C.Rng("vehicles");
            K.World();
            Rubble(On(42f, 14.6f), 1.4f, 18, 0.2f, RM.Black);
            Litter(On(40.3f, 8.8f), 1.6f, 14);
            Litter(On(15.2f, -13.8f), 1.5f, 12);
            Jerrycan(On(40.6f, 13.4f), 15f, true);
        }

        private void Vehicle(string name, Vector3 at, float yaw, int seed, bool truck)
        {
            var home = Home;
            LR2Later.Do(() => MakeVehicle(name, home, at, yaw, seed, truck));
        }

        private void MakeVehicle(string name, Transform home, Vector3 at, float yaw, int seed, bool truck)
        {
            var sink = new Detail.DetailSink();
            var world = Detail.DetailSink.Matrix(at, Quaternion.AngleAxis(yaw, Vector3.up));
            sink.Start(new Detail.DetailHost { ToWorld = Matrix4x4.identity, Name = name, Path = name }, "jungle", Detail.DetailLod.Cell);
            if (truck) Detail.DetailWrecks.JungleTruck(sink, world, seed); else Detail.DetailWrecks.JungleCar(sink, world, seed);
            sink.End();

            // the near level, and a coarse one for the distance
            var go = new GameObject(name);
            go.transform.SetParent(home, false);
            var lods = new List<LOD>();
            var box = new Bounds(at, Vector3.zero);
            bool first = true;
            int[] levels = { 1, 3 };
            float[] until = { 0.12f, 0.008f };
            for (int l = 0; l < levels.Length; l++)
            {
                var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>();
                var subs = new SortedDictionary<int, List<int>>();
                foreach (var piece in sink.Pieces)
                    foreach (var part in piece.Parts)
                    {
                        var index = part.Index[Mathf.Min(levels[l], part.Index.Length - 1)];
                        if (index.Count == 0) continue;
                        if (!subs.TryGetValue((int)part.Mat, out var t)) subs[(int)part.Mat] = t = new List<int>();
                        var map = new Dictionary<int, int>();
                        foreach (int i in index)
                        {
                            if (!map.TryGetValue(i, out int k)) { map[i] = k = v.Count; v.Add(part.P[i]); n.Add(part.N[i]); uv.Add(part.Uv[i]); }
                            t.Add(k);
                        }
                    }
                var mesh = new Mesh { name = name + "_" + l, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv);
                mesh.subMeshCount = subs.Count;
                var mats = new Material[subs.Count];
                int s = 0;
                foreach (var kv in subs)
                {
                    // the triangles' corners come in any order: the normals say which way they face
                    var t = kv.Value;
                    for (int i = 0; i + 2 < t.Count; i += 3)
                        if (Vector3.Dot(Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]), n[t[i]] + n[t[i + 1]] + n[t[i + 2]]) < 0f) (t[i + 1], t[i + 2]) = (t[i + 2], t[i + 1]);
                    mesh.SetTriangles(t, s);
                    mats[s++] = VehicleMat((Detail.DetailMat)kv.Key);
                }
                mesh.RecalculateBounds();
                mesh.RecalculateTangents();
                C.MergedMeshes.Add(mesh);
                var part0 = new GameObject(name + "_LOD" + l);
                part0.transform.SetParent(go.transform, false);
                part0.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = part0.AddComponent<MeshRenderer>();
                r.sharedMaterials = mats;
                lods.Add(new LOD(until[l], new Renderer[] { r }));
                if (first) { box = mesh.bounds; first = false; }
            }
            var group = go.AddComponent<LODGroup>();
            group.SetLODs(lods.ToArray());
            group.RecalculateBounds();
            var q = Quaternion.Euler(0f, yaw, 0f);
            if (truck)
            {
                Solid("Truck_Body", at + Vector3.up * 1.25f, new Vector3(7.4f, 1.4f, 2.4f), q, SurfaceType.Metal);
                Solid("Truck_Cab", at + q * new Vector3(2.55f, 2.45f, 0f), new Vector3(2.0f, 1.2f, 2.4f), q, SurfaceType.Metal);
                Solid("Truck_Under", at + Vector3.up * 0.3f, new Vector3(6.6f, 0.6f, 2.0f), q, SurfaceType.Metal);
            }
            else
            {
                Solid("Jeep_Body", at + Vector3.up * 0.55f, new Vector3(4.5f, 0.9f, 1.75f), q, SurfaceType.Metal);
                Solid("Jeep_Cab", at + q * new Vector3(-0.8f, 1.25f, 0f), new Vector3(2.4f, 0.5f, 1.6f), q, SurfaceType.Metal);
            }
        }

        private Material VehicleMat(Detail.DetailMat m)
        {
            switch (m)
            {
                case Detail.DetailMat.Rust: return RuinMats.Get(C, RM.Rust);
                case Detail.DetailMat.Paint: return RuinMats.Get(C, RM.Olive);
                case Detail.DetailMat.Sheet: return RuinMats.Get(C, RM.Tin);
                case Detail.DetailMat.Concrete: return RuinMats.Get(C, RM.Stone);
                case Detail.DetailMat.Wood: return RuinMats.Get(C, RM.WoodDark);
                case Detail.DetailMat.Rubber:
                case Detail.DetailMat.Glass: return RuinMats.Get(C, RM.Black);
                default: return RuinMats.Get(C, RM.Iron);
            }
        }
    }
}
