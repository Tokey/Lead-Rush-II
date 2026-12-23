using System;
using System.Collections.Generic;
using LR2.Core;
using LR2.World;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.FX
{
    /// <summary>
    /// B290, part 1.8: fired cases stay on the floor. A case flies and rolls as a body for a few seconds as before; when its time is
    /// over and it lies on something that does not move, its shape goes into a mesh of <see cref="Max"/> cases and the body goes back to the
    /// pool. So hundreds of cases cost a few draws, no object and no physics. The oldest gives way when all <see cref="Batches"/> meshes of its kind are full.
    /// Live play; automated runs only with <c>-lr2FloorBrass</c>, off with <c>-lr2NoFloorBrass</c>.
    /// </summary>
    public sealed class LR2FloorBrass : MonoBehaviour
    {
        // every laid case sends its whole mesh to the graphics card again, so the meshes are small
        private const int Max = 25, Batches = 8;   // cases in one mesh, meshes per kind of case

        private static bool? s_enabled;
        public static bool Enabled => s_enabled ??= !LR2RunFlags.HasFlag("-lr2NoFloorBrass") && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null
                                                    && (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2FloorBrass"));
        /// <summary>Cases laid down in this map, for the checks.</summary>
        public static int Laid { get; private set; }

        private static LR2FloorBrass s_instance;
        private static bool s_quitting;

        private struct Corner { public Vector3 at, normal; public Vector4 tangent; public Vector2 uv; }

        private sealed class Kind
        {
            public Mesh mesh;
            public Corner[] shape, placed;
            public int[] starts, counts;      // per part (outside, inside): first index of the part and indices per case
            public int next, lying;
            public Bounds bounds;
        }
        private readonly Dictionary<(Mesh, int), Kind> _kinds = new Dictionary<(Mesh, int), Kind>();
        private readonly Dictionary<Mesh, int> _all = new Dictionary<Mesh, int>();

        private const MeshUpdateFlags Quiet = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers
                                              | MeshUpdateFlags.DontResetBoneBounds;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_enabled = null;
            s_instance = null;
            s_quitting = false;
            Laid = 0;
            Application.quitting -= Quit;
            Application.quitting += Quit;
        }
        private static void Quit() => s_quitting = true;
        /// <summary>A replay jumps: the cases of the later time go.</summary>
        internal static void Clear() { if (s_instance != null) Destroy(s_instance.gameObject); s_instance = null; }

        /// <summary>The time of a flying case is over: it stays when it lies on the ground or on anything else that never moves.</summary>
        internal static void Leave(Transform body)
        {
            if (s_quitting || !Enabled || !body.gameObject.scene.isLoaded) return;
            Vector3 at = body.position;
            if (!Physics.Raycast(at + Vector3.up * 0.03f, Vector3.down, out var hit, 0.05f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)
                || hit.normal.y < 0.7f || hit.collider.attachedRigidbody != null) return;
            // what can break or go away would leave the case in the air
            if (WallBreach.Owners.ContainsKey(hit.collider) || (WallBreach.Enabled && hit.collider is BoxCollider box && CellWall.IsWallShape(box.transform, box, out _))
                || hit.collider.GetComponentInParent<DestructibleProp>() != null
                || hit.collider.GetComponentInParent<LR2DumpsterPart>() != null) return;
            var filter = body.GetComponent<MeshFilter>();
            var look = body.GetComponent<MeshRenderer>();
            if (filter == null || look == null || filter.sharedMesh == null || !filter.sharedMesh.isReadable) return;
            if (s_instance == null)
            {
                // in the map's scene, so it goes with the map
                s_instance = new GameObject("[LR2 Floor Brass]") { layer = LR2Layers.Debris }.AddComponent<LR2FloorBrass>();
                Laid = 0;
            }
            s_instance.Lay(filter.sharedMesh, look.sharedMaterials, body.localToWorldMatrix);
        }

        private void Lay(Mesh source, Material[] materials, Matrix4x4 place)
        {
            _all.TryGetValue(source, out int all);
            _all[source] = all + 1;
            var batch = (source, all / Max % Batches);
            if (!_kinds.TryGetValue(batch, out var k)) _kinds[batch] = k = Make(source, materials);
            if (k == null) return;
            for (int i = 0; i < k.shape.Length; i++)
            {
                Corner c = k.shape[i];
                Vector3 along = place.MultiplyVector(c.tangent).normalized;
                c.at = place.MultiplyPoint3x4(c.at);
                c.normal = place.MultiplyVector(c.normal).normalized;     // the cases are not scaled unevenly
                c.tangent = new Vector4(along.x, along.y, along.z, c.tangent.w);
                k.placed[i] = c;
            }
            k.mesh.SetVertexBufferData(k.placed, 0, k.next * k.shape.Length, k.shape.Length, 0, Quiet);
            var here = new Bounds(place.MultiplyPoint3x4(source.bounds.center), Vector3.one * 0.12f);
            if (k.lying == 0) k.bounds = here; else k.bounds.Encapsulate(here);
            k.next = (k.next + 1) % Max;
            if (k.lying < Max)
            {
                k.lying++;
                for (int p = 0; p < k.starts.Length; p++)
                    k.mesh.SetSubMesh(p, new SubMeshDescriptor(k.starts[p], k.counts[p] * k.lying) { bounds = k.bounds, firstVertex = 0, vertexCount = k.lying * k.shape.Length }, Quiet);
            }
            k.mesh.bounds = k.bounds;
            Laid++;
        }

        private Kind Make(Mesh source, Material[] materials)
        {
            Vector3[] at = source.vertices, normals = source.normals;
            Vector4[] tangents = source.tangents;
            Vector2[] uv = source.uv;
            int n = at.Length, parts = source.subMeshCount;
            if (n == 0 || normals.Length != n) return null;
            var k = new Kind { shape = new Corner[n], placed = new Corner[n], starts = new int[parts], counts = new int[parts] };
            for (int i = 0; i < n; i++)
                k.shape[i] = new Corner { at = at[i], normal = normals[i], tangent = tangents.Length == n ? tangents[i] : new Vector4(1f, 0f, 0f, 1f), uv = uv.Length == n ? uv[i] : Vector2.zero };

            k.mesh = new Mesh { name = "LR2 floor " + source.name, hideFlags = HideFlags.DontSave };
            k.mesh.MarkDynamic();
            k.mesh.SetVertexBufferParams(n * Max,
                new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
                new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3),
                new VertexAttributeDescriptor(VertexAttribute.Tangent, VertexAttributeFormat.Float32, 4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2));
            var lists = new int[parts][];
            int all = 0;
            for (int p = 0; p < parts; p++) { lists[p] = source.GetIndices(p); k.counts[p] = lists[p].Length; all += lists[p].Length * Max; }
            // the indices of every place are written once: a part of a new case comes right after the same part of the case before
            var indices = new NativeArray<int>(all, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            int w = 0;
            for (int p = 0; p < parts; p++)
            {
                k.starts[p] = w;
                for (int c = 0; c < Max; c++)
                    foreach (int v in lists[p]) indices[w++] = v + c * n;
            }
            k.mesh.SetIndexBufferParams(all, IndexFormat.UInt32);
            k.mesh.SetIndexBufferData(indices, 0, 0, all, Quiet);
            indices.Dispose();
            k.mesh.subMeshCount = parts;

            var go = new GameObject(k.mesh.name) { layer = LR2Layers.Debris };
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = k.mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = materials;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.motionVectorGenerationMode = MotionVectorGenerationMode.Camera;
            r.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
            return k;
        }

        private void OnDestroy()
        {
            foreach (var k in _kinds.Values) if (k != null && k.mesh != null) Destroy(k.mesh);
            _kinds.Clear();
        }
    }
}
