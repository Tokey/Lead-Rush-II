using Unity.Jobs;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// B290: wall meshes made before they are needed. Meshing a part of a wall and cooking its collider takes 3 to 14 ms, which was
    /// seen as a stutter in the frame a wall came down. What the wall looks like after the fall is known while the pieces are being
    /// made, so its parts are meshed then, one per frame, and their colliders are cooked on a worker thread. The skin that comes off
    /// further out is for the look only and is done the same way after the hole is there.
    /// </summary>
    public sealed partial class CellWall
    {
        private struct CookJob : IJob
        {
            public EntityId mesh;
            public MeshColliderCookingOptions options;
            public void Execute() => Physics.BakeMesh(mesh, false, options);
        }

        private JobHandle Cook(Mesh m, int k) =>
            m.vertexCount > 0 ? new CookJob { mesh = m.GetEntityId(), options = _segs[k].mc.cookingOptions }.Schedule() : default;

        private void PutMesh(int k, Mesh mesh)
        {
            var seg = _segs[k];
            if (_dressed) { PutDressed(k, mesh); return; }
            var old = seg.mf.sharedMesh;
            var oldShape = seg.mc.sharedMesh;
            mesh.name = "B324 " + name + " part " + k;
            // a new mesh each time, so the ray tracing structure takes the new shape
            seg.mf.sharedMesh = Crested(mesh, mesh);
            seg.mc.sharedMesh = null;
            seg.mc.sharedMesh = mesh.vertexCount > 0 ? mesh : null;
            seg.mr.enabled = mesh.vertexCount > 0;
            if (old != null) Destroy(old);
            if (oldShape != null && oldShape != old) Destroy(oldShape);       // a crested wall draws a copy
        }

        // ------------------------------------------------------------------------------------------------ what stands after a fall

        /// <summary>While set, <see cref="SetEmpty"/> only clears the cell: the cells are a copy.</summary>
        private bool _tryOut;
        private bool[] _standing;
        private Mesh[] _standMesh;
        private bool[] _standWanted;
        private JobHandle _standCook;
        private bool _standBusy;
        private int _standAt, _standSkin, _standExit, _aheadUsed;
        private int _fallNo;                                 // the number this fall got when it was found: another wall may fall before it

        /// <summary>One step towards the wall as it stands after the waiting fall; true when all of it is made and cooked.</summary>
        private bool StandingReady()
        {
            if (!_jagged) return true;
            if (!_standBusy)
            {
                WorkOutStanding();
                return false;
            }
            while (_standAt < _segs.Length && !_standWanted[_standAt]) _standAt++;
            if (_standAt < _segs.Length)
            {
                int k = _standAt++;
                var keep = _solid;
                int skin = _skinStep;
                _solid = _standing;
                _skinStep = _standSkin;
                try { _standMesh[k] = BuildSegment(_segs[k].c0, _segs[k].c1); }
                finally { _solid = keep; _skinStep = skin; }
                _standCook = JobHandle.CombineDependencies(_standCook, Cook(_standMesh[k], k));
                JobHandle.ScheduleBatchedJobs();
                return false;
            }
            if (!_standCook.IsCompleted) return false;
            _standCook.Complete();
            return true;
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
        private void WorkOutStanding()
        {
            if (_standing == null || _standing.Length != _solid.Length) _standing = new bool[_solid.Length];
            if (_standMesh == null) { _standMesh = new Mesh[_segs.Length]; _standWanted = new bool[_segs.Length]; }
            System.Array.Copy(_solid, _standing, _solid.Length);
            var keep = _solid;
            _solid = _standing;
            _tryOut = true;
            foreach (int k in _fallLeaves) _standing[k] = false;
            // the edge crumbles the same way in LetGo: it follows from the cells and the number of this fall
            RoughenFacets(Mathf.Max(0, _pendingFi0 - 4), Mathf.Min(_nu - 1, _pendingFi1 + 4), Mathf.Max(0, _pendingFj0 - 4), Mathf.Min(_nv - 1, _pendingFj1 + 4));
            _tryOut = false;
            _solid = keep;
            if (_netGo) NetStandingEdge();

            System.Array.Clear(_standWanted, 0, _standWanted.Length);
            int more = 0;
            for (int j = 0; j < _nv; j++)
                for (int i = 0; i < _nu; i++)
                {
                    int q = j * _nu + i;
                    if (!_solid[q] || _standing[q]) continue;
                    more++;
                    int k = i / _segCols, at = i % _segCols;
                    _standWanted[k] = true;
                    if (at == 0 && k > 0) _standWanted[k - 1] = true;
                    if (at == _segCols - 1 && k < _segs.Length - 1) _standWanted[k + 1] = true;
                }
            _standSkin = HasCore ? Mathf.Max(_skinStep, SkinStepFor(_emptied + more)) : _skinStep;
            _standExit = _exitFace;
            _standAt = 0;
            _aheadUsed = 0;
            _standCook = default;
            _standBusy = true;
        }

        /// <summary>The part made before, or null when it was not made or the wall was hit again since.</summary>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
        private Mesh TakeStanding(int k)
        {
            if (!_standBusy || _standMesh[k] == null || _skinStep != _standSkin || _exitFace != _standExit) return null;
            int reach = SkinReach + 1, i0 = Mathf.Max(0, _segs[k].c0 - reach), i1 = Mathf.Min(_nu, _segs[k].c1 + reach);
            for (int j = 0; j < _nv; j++)
                for (int q = j * _nu + i0, end = j * _nu + i1; q < end; q++)
                    if (_solid[q] != _standing[q]) return null;
            _standCook.Complete();
            var m = _standMesh[k];
            _standMesh[k] = null;
            _aheadUsed++;
            return m;
        }

        private void DropStanding()
        {
            if (!_standBusy) return;
            _standCook.Complete();
            for (int k = 0; k < _standMesh.Length; k++)
            {
                if (_standMesh[k] != null) Destroy(_standMesh[k]);
                _standMesh[k] = null;
            }
            _standBusy = false;
        }

        // ------------------------------------------------------------------------------------------------ skin coming off, for the look

        private int _skinOf = -1;
        private bool _skinStale;
        private static int s_skinFrame = -1;
        private Mesh _skinMesh;
        private JobHandle _skinCook;

        /// <summary>One part of the wall per frame, in the frames in which no part has to be rebuilt.</summary>
        private void SkinLater()
        {
            if (_skinOf >= 0)
            {
                if (!_skinCook.IsCompleted) return;
                _skinCook.Complete();
                if (_skinStale) Destroy(_skinMesh); else PutMesh(_skinOf, _skinMesh);
                _skinMesh = null;
                _skinOf = -1;
                return;
            }
            if (!_anySkin || _anyDirty || _fallWaiting || s_workFrame == Time.frameCount || s_skinFrame == Time.frameCount) return;
            s_skinFrame = Time.frameCount;
            for (int k = 0; k < _segs.Length; k++)
            {
                if (!_segs[k].skin) continue;
                long from = LR2.Core.LR2HitchLog.Begin;
                _segs[k].skin = false;
                if (_dressed)
                {
                    // only the drawn skin came off: the collider's cells and the steel are as they were, so no rebuild or cook
                    var look = BuildJagged(_segs[k].c0, _segs[k].c1, 0, _nv, false);
                    look.name = "B324 " + name + " part " + k;
                    var old = _segs[k].mf.sharedMesh;
                    _segs[k].mf.sharedMesh = Crested(look, _segs[k].mc.sharedMesh);
                    if (old != null && old != _segs[k].mc.sharedMesh) Destroy(old);
                    LR2.Core.LR2HitchLog.Took("wall skin", from);
                    return;
                }
                _skinMesh = BuildSegment(_segs[k].c0, _segs[k].c1);
                _skinCook = Cook(_skinMesh, k);
                JobHandle.ScheduleBatchedJobs();
                _skinOf = k;
                _skinStale = false;
                LR2.Core.LR2HitchLog.Took("wall skin", from);
                return;
            }
            _anySkin = false;
        }

        private void DropSkin()
        {
            if (_skinOf < 0) return;
            _skinCook.Complete();
            if (_skinMesh != null) Destroy(_skinMesh);
            _skinMesh = null;
            _skinOf = -1;
        }
    }
}
