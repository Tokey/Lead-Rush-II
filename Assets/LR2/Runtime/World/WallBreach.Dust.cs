using System.Collections.Generic;
using LR2.Combat;
using LR2.FX;
using UnityEngine;

namespace LR2.World
{
    /// <summary>B352: the wall's side of its dust. Every cell that leaves the wall without falling as a piece is noted, and at the
    /// end of the frame the whole lot goes up as dust, bits and flakes in the frame the wall changes (<see cref="LR2WallDust"/>).</summary>
    public sealed partial class CellWall
    {
        private readonly List<int> _dustCells = new List<int>();
        /// <summary>True while fire takes cells away. Not while a map loads, and not for the cells of a piece that falls.</summary>
        private bool _dustOn;
        private float _dustPower = 1f;
        /// <summary>Unit vector through the wall, away from the last shot or blast.</summary>
        private Vector3 _through = Vector3.forward;

        internal LR2WallDust.Kind DustKind => DustOf(Kind);

        /// <summary>What a struck object is made of, by its wall or by the name of its material.</summary>
        internal static LR2WallDust.Kind DustKindOf(Transform struck, LR2.Combat.SurfaceType surface)
        {
            var wall = struck.GetComponentInParent<CellWall>();
            if (wall != null) return wall.DustKind;
            var m = struck.TryGetComponent(out Renderer r) ? r.sharedMaterial : null;
            return DustOf(KindOf(m != null ? m.name : "", surface));
        }

        private static LR2WallDust.Kind DustOf(WallKind kind)
        {
            switch (kind)
            {
                case WallKind.Brick: return LR2WallDust.Kind.Brick;
                case WallKind.Render: return LR2WallDust.Kind.Render;
                case WallKind.PlankH:
                case WallKind.PlankV: return LR2WallDust.Kind.Wood;
                case WallKind.Sheet: return LR2WallDust.Kind.Metal;
                default: return LR2WallDust.Kind.Concrete;
            }
        }

        /// <summary>Loose rubble shows the inside of the wall, not its painted face.</summary>
        private Material RubbleMat { get { var m = DrawnMaterials; return HasCore && m.Length > 1 ? m[1] : m[0]; } }

        private void SetThrough(Vector3 dir)
        {
            Vector3 t = WorldAxisT;
            bool forward = Vector3.Dot(dir, t) >= 0f;
            _through = forward ? t : -t;
            // rounds that go towards +t leave through the front face (0). The first cell that leaves settles it for good: the shape must
            // follow from the cells and this one face, or a replay that jumps in would draw another wall
            if (!_exitFixed && _emptied == 0) _exitFace = forward ? 0 : 1;
        }

        private void FlushDust()
        {
            var places = LR2WallDust.Places;
            places.Clear();
            int step = Mathf.Max(1, _dustCells.Count / 160);
            for (int n = 0; n < _dustCells.Count; n += step)
            {
                int k = _dustCells[n];
                places.Add(PlaneToWorld((k % _nu + 0.5f) * _cu, (k / _nu + 0.5f) * _cv, 0f));
            }
            LR2WallDust.Broke(DustKind, _through, _thick, _dustCells.Count * _cu * _cv, _dustPower);
            _dustCells.Clear();
            _dustPower = 1f;
        }

        /// <summary>The line along which the marked chunks part from the wall that stays.</summary>
        private void SeamPlaces(int i0, int i1, int j0, int j1)
        {
            var places = LR2WallDust.Places;
            places.Clear();
            for (int j = j0; j <= j1; j++)
                for (int i = i0; i <= i1; i++)
                {
                    int k = j * _nu + i;
                    if (!_solid[k] || !_take.Contains(_chunk[k])) continue;
                    bool seam = Stays(i - 1, j) || Stays(i + 1, j) || Stays(i, j - 1) || Stays(i, j + 1);
                    if (seam || (i * 7 + j * 13) % 41 == 0) places.Add(PlaneToWorld((i + 0.5f) * _cu, (j + 0.5f) * _cv, 0f));
                }
        }

        private bool Stays(int i, int j) => S(i, j) && !_take.Contains(_chunk[j * _nu + i]);
    }
}
