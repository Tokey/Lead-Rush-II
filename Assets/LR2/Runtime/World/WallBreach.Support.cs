using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// 12-22, for things that stand on breakable walls (<see cref="LR2OldStack"/>): which columns of a wall still carry, and the
    /// material of a piece that moves. No rule of the walls themselves is in here.
    /// </summary>
    public sealed partial class CellWall
    {
        /// <summary>Cells gone so far; a new number means that something broke.</summary>
        internal int CellsGone => _emptied;
        /// <summary>The same over all walls of the map.</summary>
        internal static int GoneAnywhere => s_goneAnywhere;
        /// <summary>There is wall at this place in the world.</summary>
        internal bool StandsAt(Vector3 at) => SolidAt(at) != 0;
        internal Combatant LastBy => _lastBy;
        /// <summary>Who set off the last blast that opened this wall (null: rounds, or not known).</summary>
        internal Combatant BlastBy => _supportBy;

        /// <summary>Adds the columns that are solid from a held foot to the top (their middles, at the foot); returns how many there were.</summary>
        internal int AddCarrying(List<Vector3> at)
        {
            for (int i = 0; i < _nu; i++)
            {
                bool up = _footHeld == null || _footHeld[i];
                for (int j = 0; up && j < _nv; j++) up = _solid[j * _nu + i];
                if (up) at.Add(PlaneToWorld((i + 0.5f) * _cu, 0f, 0f));
            }
            return _nu;
        }

        /// <summary>The same for a wall that nothing has hit yet.</summary>
        internal static int AddCarrying(Transform wall, List<Vector3> at)
        {
            Vector3 s = wall.lossyScale;
            bool lenZ = s.z > s.x;
            float len = lenZ ? s.z : s.x;
            int n = Mathf.Max(1, Mathf.RoundToInt(len / Cell));
            for (int i = 0; i < n; i++)
            {
                float a = (i + 0.5f) / n - 0.5f;
                at.Add(wall.TransformPoint(lenZ ? new Vector3(0f, -0.5f, a) : new Vector3(a, -0.5f, 0f)));
            }
            return n;
        }

        /// <summary>There is a real cell of wall here: above a broken top, where there never was one, is nothing.</summary>
        internal bool Carries(Vector3 at) => SolidAt(at) > 0;

        /// <summary>
        /// B329 stage 4: something under this wall's feet went (a roof panel under a parapet). Each column that was held is tried again
        /// with the box of InitCollapse. Only what reaches below the foot counts: its own cells and the parapet it meets at a corner
        /// hold nothing.
        /// </summary>
        internal void LoseFeet(Combatant by)
        {
            if (_footHeld == null) return;
            Vector3 half = _lenZ ? new Vector3(_thick * 0.4f, 0.2f, _cu * 0.4f) : new Vector3(_cu * 0.4f, 0.2f, _thick * 0.4f);
            float below = PlaneToWorld(0f, 0f, 0f).y - 0.05f;
            Quaternion rot = transform.rotation;
            bool lost = false;
            for (int i = 0; i < _nu; i++)
            {
                if (!_footHeld[i]) continue;
                int n = Physics.OverlapBoxNonAlloc(PlaneToWorld((i + 0.5f) * _cu, -0.05f, 0f), half, s_touch, rot, LR2Layers.EnvironmentMask | (1 << LR2Layers.Water), QueryTriggerInteraction.Ignore);
                bool held = false;
                for (int k = 0; k < n && !held; k++) held = s_touch[k].bounds.min.y < below && !s_touch[k].transform.IsChildOf(transform);
                if (held) continue;
                _footHeld[i] = false;
                lost = true;
            }
            if (!lost) return;
            _supportDue = true;
            _nextSupport = Time.time + 0.1f;
            if (by != null) _supportBy = _lastBy = by;
        }

        /// <summary>The copy of a wall material that reads the coordinates of the mesh (in metres), for something that moves.</summary>
        internal static Material MovingVersionOf(Material m) => PieceVersionOf(m);

        /// <summary>A blow of something heavy against a building's wall, the same as a blast right at it. Makes the wall breakable first.</summary>
        internal static bool Strike(BoxCollider box, Vector3 at, float power, Combatant by)
        {
            if (box == null || IsOuterWall(box.transform) || NetWorld.On && !NetWorld.Names(box)) return false;
            if (NetWorld.Shows) power = 0f;       // a client makes the wall ready; what it loses comes from the server
            bool made = false;
            if (!box.TryGetComponent(out CellWall wall))
            {
                wall = Make(box, box.gameObject.scene);
                made = wall != null;
            }
            if (wall == null) return false;
            if (power > 0f) wall.OnBlast(at, power, by);
            if (made) wall.RebuildAll();
            return true;
        }
    }
}
