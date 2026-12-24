using System.Collections.Generic;
using LR2.Combat;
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
