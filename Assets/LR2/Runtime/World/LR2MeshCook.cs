using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// Mesh colliders of a map that is built at load: physics prepares ("cooks") each mesh on another thread while the building
    /// goes on, and <see cref="Flush"/> gives the meshes to their colliders. Flush before the first ray that should meet them.
    /// </summary>
    public sealed class LR2MeshCook
    {
        private const MeshColliderCookingOptions Options = MeshColliderCookingOptions.CookForFasterSimulation | MeshColliderCookingOptions.EnableMeshCleaning
            | MeshColliderCookingOptions.WeldColocatedVertices | MeshColliderCookingOptions.UseFastMidphase;

        private readonly List<(MeshCollider col, Mesh mesh, Task task)> _open = new List<(MeshCollider, Mesh, Task)>();

        public void Add(MeshCollider col, Mesh mesh, bool convex = false)
        {
            col.cookingOptions = Options;
            col.convex = convex;
            var id = mesh.GetEntityId();
            _open.Add((col, mesh, Task.Run(() => Physics.BakeMesh(id, convex, Options))));
        }

        public void Flush()
        {
            foreach (var (col, mesh, task) in _open)
            {
                try { task.Wait(); }
                catch (System.Exception e) { Debug.LogWarning($"[LR2] mesh {mesh.name} was not cooked ahead: {e.GetBaseException().Message}"); }
                if (col != null) col.sharedMesh = mesh;   // not cooked ahead: physics does it here
            }
            _open.Clear();
        }
    }
}
