using System;
using System.Collections.Generic;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World.Jungle
{
    /// <summary>
    /// GPU-instanced renderer for mass jungle ferns, understory clumps, and canopy fronds.
    /// Splits instances into 24 m spatial cells, frustum-culls using pre-allocated <see cref="Plane"/> array,
    /// buckets by distance into 3 LODs (&lt; 28 m, 28–60 m, 60–160 m), and submits via <see cref="Graphics.RenderMeshInstanced"/>
    /// with zero per-frame heap allocations. Placed on RT plant layers 27/28 so ray-traced bounce light skips them.
    /// Serializable so it survives the editor bake cleanly.
    /// </summary>
    public sealed class JungleFoliageRenderer : MonoBehaviour
    {
        [Serializable]
        public sealed class Cell
        {
            public Bounds bounds;
            public bool leafLayer;
            public Matrix4x4[] matrices = Array.Empty<Matrix4x4>();
        }

        [SerializeField] private Mesh _lod0, _lod1, _lod2;
        [SerializeField] private Material _material;
        [SerializeField] private List<Cell> _cells = new List<Cell>();

        private readonly List<(Matrix4x4 m, bool leaf)> _pending = new List<(Matrix4x4, bool)>();
        private readonly Plane[] _planes = new Plane[6];
        private readonly Matrix4x4[] _buf0 = new Matrix4x4[1023], _buf1 = new Matrix4x4[1023], _buf2 = new Matrix4x4[1023];
        private readonly Matrix4x4[] _bufLeaf = new Matrix4x4[1023];
        private RenderParams _rp0, _rp1, _rp2, _rpLeaf;
        private bool _paramsReady;

        public void Init(Mesh lod0, Mesh lod1, Mesh lod2, Material mat)
        {
            _lod0 = lod0; _lod1 = lod1; _lod2 = lod2; _material = mat;
        }

        public void Add(Matrix4x4 matrix, bool leafLayer) => _pending.Add((matrix, leafLayer));

        public void BuildCells()
        {
            _cells.Clear();
            var map = new Dictionary<(int x, int z, bool leaf), List<Matrix4x4>>();
            for (int i = 0; i < _pending.Count; i++)
            {
                var p = _pending[i];
                Vector3 pos = p.m.GetColumn(3);
                var key = (Mathf.FloorToInt(pos.x / 24f), Mathf.FloorToInt(pos.z / 24f), p.leaf);
                if (!map.TryGetValue(key, out var list)) map[key] = list = new List<Matrix4x4>(32);
                list.Add(p.m);
            }
            foreach (var kv in map)
            {
                var list = kv.Value;
                Bounds b = new Bounds(list[0].GetColumn(3), Vector3.one * 6f);
                for (int i = 1; i < list.Count; i++) b.Encapsulate((Vector3)list[i].GetColumn(3));
                b.Expand(4f);
                _cells.Add(new Cell { bounds = b, leafLayer = kv.Key.leaf, matrices = list.ToArray() });
            }
            _pending.Clear();
        }

        private void EnsureParams()
        {
            if (_paramsReady || _material == null) return;
            _paramsReady = true;
            _material.enableInstancing = true;
            _rp0 = MakeParams(LR2RtPlants.GroundLayer, ShadowCastingMode.On);
            _rp1 = MakeParams(LR2RtPlants.GroundLayer, ShadowCastingMode.Off);
            _rp2 = MakeParams(LR2RtPlants.GroundLayer, ShadowCastingMode.Off);
            _rpLeaf = MakeParams(LR2RtPlants.LeafLayer, ShadowCastingMode.On);
        }

        private RenderParams MakeParams(int layer, ShadowCastingMode shadows) => new RenderParams(_material)
        {
            layer = layer,
            shadowCastingMode = shadows,
            receiveShadows = true,
            lightProbeUsage = LightProbeUsage.BlendProbes,
            worldBounds = new Bounds(Vector3.zero, Vector3.one * 400f),
        };

        private void LateUpdate()
        {
            if (_cells.Count == 0 || _lod0 == null || _material == null) return;
            Camera cam = LR2Math.CachedMainCamera();
            if (cam == null) return;
            EnsureParams();

            GeometryUtility.CalculateFrustumPlanes(cam, _planes);
            Vector3 eye = cam.transform.position;
            int n0 = 0, n1 = 0, n2 = 0, nl = 0;

            for (int c = 0; c < _cells.Count; c++)
            {
                var cell = _cells[c];
                if (!GeometryUtility.TestPlanesAABB(_planes, cell.bounds)) continue;
                float sq = (cell.bounds.center - eye).sqrMagnitude;
                if (sq > 25600f) continue; // > 160 m cull

                var mats = cell.matrices;
                if (cell.leafLayer)
                {
                    for (int i = 0; i < mats.Length; i++)
                    {
                        _bufLeaf[nl++] = mats[i];
                        if (nl == 1023) { Graphics.RenderMeshInstanced(_rpLeaf, sq < 3600f ? _lod1 : _lod2, 0, _bufLeaf, nl); nl = 0; }
                    }
                    continue;
                }

                if (sq < 784f) // < 28 m
                {
                    for (int i = 0; i < mats.Length; i++)
                    {
                        _buf0[n0++] = mats[i];
                        if (n0 == 1023) { Graphics.RenderMeshInstanced(_rp0, _lod0, 0, _buf0, n0); n0 = 0; }
                    }
                }
                else if (sq < 3600f) // 28..60 m
                {
                    for (int i = 0; i < mats.Length; i++)
                    {
                        _buf1[n1++] = mats[i];
                        if (n1 == 1023) { Graphics.RenderMeshInstanced(_rp1, _lod1, 0, _buf1, n1); n1 = 0; }
                    }
                }
                else
                {
                    for (int i = 0; i < mats.Length; i++)
                    {
                        _buf2[n2++] = mats[i];
                        if (n2 == 1023) { Graphics.RenderMeshInstanced(_rp2, _lod2, 0, _buf2, n2); n2 = 0; }
                    }
                }
            }

            if (n0 > 0) Graphics.RenderMeshInstanced(_rp0, _lod0, 0, _buf0, n0);
            if (n1 > 0) Graphics.RenderMeshInstanced(_rp1, _lod1, 0, _buf1, n1);
            if (n2 > 0) Graphics.RenderMeshInstanced(_rp2, _lod2, 0, _buf2, n2);
            if (nl > 0) Graphics.RenderMeshInstanced(_rpLeaf, _lod1, 0, _bufLeaf, nl);
        }
    }
}
