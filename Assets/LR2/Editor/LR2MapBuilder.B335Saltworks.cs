using System.Collections.Generic;
using System.IO;
using LR2.AI;
using LR2.Audio;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using LR2.Game;
using LR2.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using static LR2.EditorTools.LR2EditorUtil;

namespace LR2.EditorTools;

/// <summary>
/// B335 Saltworks (plan: Docs/AI_Collaboration/specs/B335_saltworks.md): the 24-point organic play area, its edge and the
/// pockets the extra room gives. The outline is clockwise (x right, z up); area about 3,084 m2 against the old 2,598 m2
/// clip rectangle (+18.7 %). The north side stays a quay (jersey barriers and a low ruin on the slab), the east is a toppled
/// container arc, the south and west are broken wall remnants, rubble berms and a bent fence in the north-west.
/// All randomness here comes from a local System.Random: the builder's shared R() is never called in this file.
/// </summary>
public static partial class LR2MapBuilder
{
    private static readonly Vector2[] SaltworksOutline = Reshape(new[]
    {
        new Vector2(-31f, 13f),     // 0  north-west fence stretch starts
        new Vector2(-29.5f, 20.5f),
        new Vector2(-23f, 24.2f),   // 2  quay west
        new Vector2(-13f, 25.4f),
        new Vector2(-6f, 25f),      // 4  cove where the lip has fallen
        new Vector2(2f, 26f),
        new Vector2(12f, 25.6f),
        new Vector2(20f, 24.6f),    // 7  crane footing
        new Vector2(26f, 21.5f),
        new Vector2(31f, 15f),      // 9  east container arc starts
        new Vector2(32f, 6f),
        new Vector2(31.5f, -4f),
        new Vector2(32.5f, -13f),
        new Vector2(30.5f, -21.5f), // 13 roadblock corner
        new Vector2(25.5f, -26.3f),
        new Vector2(17f, -26.8f),   // 15 south remnants
        new Vector2(7f, -26f),      // 16 culvert mouth
        new Vector2(-3f, -26.8f),
        new Vector2(-13f, -26.2f),
        new Vector2(-21f, -25.2f),
        new Vector2(-28f, -19.5f),
        new Vector2(-31.5f, -12f),  // 21 west bank
        new Vector2(-32f, -3f),
        new Vector2(-31f, 6f),
    },
        // B341 lobes (+) and bays (-) per point, from Logs/LR2_OutlineRoom
        2.5f, 3.5f, 2.5f, 0f, 0f, 0f, 0f, 0f, 1f, 4f, 3f, 1f, 0f, 0f, -1.5f, 0f, 1.5f, 2.5f, 3f, 2f, -1f, -1.5f, 0f, 0f);

    /// <summary>Edge style per outline segment (index = start point), by the plan's table.</summary>
    private static EdgeKind B335SaltworksKind(int i, Vector2 a, Vector2 b)
    {
        switch (i)
        {
            case 0: return EdgeKind.Fence;        // bent chain-link over the north-west berm
            case 1: return EdgeKind.Berm;
            case 2: return EdgeKind.Barrier;      // collapsed quay lip: jerseys and a low ruin
            case 3: return EdgeKind.Berm;         // the cove
            case 4: case 5: case 6: return EdgeKind.Barrier;
            case 7: case 8: return EdgeKind.Berm; // crane footing, rubble scramble
            case 9: case 10: case 12: return EdgeKind.Containers;
            case 11: return EdgeKind.Berm;        // earth and rubble in the gap of the arc
            case 13: return EdgeKind.Roadblock;   // blocked road in the south-east corner
            case 14: case 16: case 17: case 19: case 21: return EdgeKind.Ruin;
            case 15: case 18: case 20: case 22: return EdgeKind.Berm;
            default: return EdgeKind.Fence;       // 23: west fence meeting the north-west
        }
    }

    /// <summary>Builds the Saltworks edge, the breakable cover in the new pockets and the clip strips.
    /// Called from BuildBoundary (after every building, before the background and the gameplay).</summary>
    private static void B335SaltworksEdge()
    {
        BuildOrganicEdge(B335SaltworksKind, 335101, _m.wallPlaster, 5.4f);

        // Breakable cover in the extra room: west back lane, east back alley, the quay corners. Local random only.
        var rnd = new System.Random(335102);
        float Rn(float lo, float hi) => (float)(lo + rnd.NextDouble() * (hi - lo));
        int n = 0;
        void Crate(float x, float z)
        {
            PropOrBox(rnd.NextDouble() < 0.5 ? "SM_Crate_01" : "SM_Crate_02", $"Crate_B335_{n}", _props, G(new Vector3(x, 0f, z)), Rn(0f, 90f), Rn(0.95f, 1.05f),
                new Vector3(0.95f, 0.9f, 0.95f), _m.wood, SurfaceType.Wood);
            n++;
        }
        void Jersey(float x, float z, float yaw)
        {
            PropOrBox("SM_Jersey", $"Barricade_Jersey_B335_{n}", _props, G(new Vector3(x, 0f, z)), yaw + Rn(-6f, 6f), 1f,
                new Vector3(2.4f, 1.04f, 0.75f), _m.concrete, SurfaceType.Concrete);
            n++;
        }
        void Barrels(float x, float z)
        {
            Prop("SM_Barrel_01", _props, G(new Vector3(x, 0f, z)), Rn(0f, 360f), 1f, true, SurfaceType.Metal);
            Prop("SM_Barrel_02", _props, G(new Vector3(x + 0.8f, 0f, z + 0.35f)), Rn(0f, 360f), 1f, true, SurfaceType.Metal);
            n++;
        }
        // west back lane (x -31..-26.3): a jersey and crates breaking the long line along the workshop wall
        Jersey(-29.0f, -9.5f, 80f);
        Crate(-28.6f, 4.5f);
        Crate(-29.0f, -3.8f);
        Barrels(-28.0f, -13.5f);
        // east back alley (x 27..32)
        Jersey(29.0f, -8f, 95f);
        Crate(29.2f, 3f);
        Barrels(28.2f, -12.5f);
        // quay corners that the polygon gave back
        Crate(-22.5f, 19.5f);
        Crate(23.5f, 19.2f);
        Debug.Log($"[LR2] B335 Saltworks extra cover: {n} breakable groups, outline area {Mathf.Abs(SignedArea(SaltworksOutline)):F0} m2");

        AddPlayerClipBox(PlayMin, PlayMax, 12f);   // one strip per outline segment (outline is set), plus the roof
        B339SaltworksCover();
        LobeCover(3414, false);   // B341: cover in the new lobes
    }

    /// <summary>
    /// B339 (user 12-19: "make sure there are stuffs to get under cover in each map, destroyable ofc"): readable breakable cover
    /// clusters (jerseys, crates, crate stacks, wooden screens, a low wall) in the patches the cover audit found far from anything
    /// that breaks, plus two roofed wooden lean-tos to get under. Positions were checked offline against the buildings, containers,
    /// spawns, flags, ammo crates, the grenade station and the 2 m edge band (lanes >= 1.8 m, spawns >= 3 m). Local random only;
    /// the builder's shared R() is never called here.
    /// </summary>
    private static void B339SaltworksCover()
    {
        int clusters = 0, pieces = 0, shelters = 0, n = 0;
        var rnd = new System.Random(339101);
        float Jit(float a) => (float)((rnd.NextDouble() * 2.0 - 1.0) * a);
        // crouch crate (1 m) from the pack, breakable by its name
        void Crate(float x, float z, float yaw, float lift = 0f)
        {
            FittedPackProp($"Crate_B339_{n++}", "SM_Crate_01", _structures, new Vector3(x, GroundY(x, z) + 0.47f + lift, z), new Vector3(1f, 1f, 1f), yaw + Jit(4f), SurfaceType.Wood);
            pieces++;
        }
        // stand-high stack: two crates one on the other (2 m)
        void Stack(float x, float z, float yaw)
        {
            Crate(x, z, yaw);
            float y2 = yaw + 31f;
            FittedPackProp($"Crate_B339_{n++}", "SM_Crate_02", _structures, new Vector3(x + Jit(0.05f), GroundY(x, z) + 1.47f, z + Jit(0.05f)), new Vector3(0.96f, 1f, 0.96f), y2, SurfaceType.Wood);
            pieces++;
        }
        void Jersey(float x, float z, float yaw)
        {
            PropOrBox("SM_Jersey", $"Barricade_Jersey_B339_{n++}", _props, G(new Vector3(x, 0f, z)), yaw + Jit(2f), 1f, new Vector3(2.4f, 1.04f, 0.75f), _m.concrete, SurfaceType.Concrete);
            pieces++;
        }
        // thin wooden wall: a CellWall at runtime (bullets punch holes, grenades blast it)
        void Wood(string nm, float x, float z, float len, float h, float thick, float yaw)
        {
            Box($"{nm}_B339_{n++}", _structures, G(new Vector3(x, 0f, z), h * 0.5f - 0.03f), new Vector3(len, h, thick), _m.wood, LR2Layers.Default, SurfaceType.Wood, yaw);
            pieces++;
        }
        void Screen(float x, float z, float yaw, float len) => Wood("WoodScreen", x, z, len, 2.0f, 0.2f, yaw);
        void LowWall(float x, float z, float yaw, float len) => Wood("WoodLowWall", x, z, len, 1.0f, 0.3f, yaw);
        // roofed lean-to: back wall on one x side, side wall on one z side, one open corner post, plank roof 2.25 m up
        void Shelter(float cx, float cz, float bx, float sz)
        {
            const float w = 3.2f, d = 2.6f, wallH = 2.25f;
            float baseY = -999f;
            foreach (var (ox, oz) in new[] { (0f, 0f), (-1.6f, -1.3f), (1.6f, -1.3f), (-1.6f, 1.3f), (1.6f, 1.3f) })
                baseY = Mathf.Max(baseY, GroundY(cx + ox, cz + oz));
            int id = ++shelters;
            float backX = cx + bx * (w * 0.5f - 0.1f), farX = cx - bx * (w * 0.5f - 0.1f);
            float sideZ = cz + sz * (d * 0.5f - 0.1f), farZ = cz - sz * (d * 0.5f - 0.1f);
            float backInner = cx + bx * (w * 0.5f - 0.16f), sideInner = cz + sz * (d * 0.5f - 0.16f);
            Box($"ShedWallBack_B339_{id}", _structures, new Vector3(backX, baseY + wallH * 0.5f - 0.05f, (farZ + sideInner) * 0.5f),
                new Vector3(0.12f, wallH, Mathf.Abs(sideInner - farZ)), _m.wood, LR2Layers.Default, SurfaceType.Wood, 0f);
            Box($"ShedWallSide_B339_{id}", _structures, new Vector3((farX + backInner) * 0.5f, baseY + wallH * 0.5f - 0.05f, sideZ),
                new Vector3(Mathf.Abs(backInner - farX), wallH, 0.12f), _m.wood, LR2Layers.Default, SurfaceType.Wood, 0f);
            Box($"Barricade_ShelterPost{id}", _structures, new Vector3(farX, baseY + wallH * 0.5f - 0.05f, farZ), new Vector3(0.14f, wallH, 0.14f),
                _m.wood, LR2Layers.Default, SurfaceType.Wood, 0f, bevel: false);
            Box($"Barricade_ShelterRoof{id}", _structures, new Vector3(cx, baseY + wallH - 0.05f + 0.06f, cz), new Vector3(w + 0.3f, 0.12f, d + 0.3f),
                _m.wood, LR2Layers.Default, SurfaceType.Wood, 0f);
            pieces += 4;
            // a crate under the roof so the corner is a real nest
            Crate(cx - bx * 0.4f, cz + sz * 0.3f, 0f);
        }

        // A / A': south-west and north-east pocket (point-mirrored pair)
        Jersey(-22.5f, -16.5f, 0f); Stack(-20.6f, -16.5f, 0f); Screen(-24.0f, -17.4f, 90f, 2.2f); clusters++;
        Jersey(22.5f, 16.5f, 0f); Stack(20.6f, 16.5f, 0f); Screen(24.0f, 17.4f, 90f, 2.2f); clusters++;
        // quay lane behind the west and mid containers
        Crate(-13.5f, 20.4f, 10f); Jersey(-15.3f, 20.5f, 0f); clusters++;
        Crate(-6.8f, 20.6f, 15f); Stack(-7.9f, 20.5f, 0f); clusters++;
        Crate(6.0f, 20.5f, 5f); Crate(7.1f, 20.5f, 30f); clusters++;
        // south-east pocket
        Stack(18.7f, -21.5f, 0f); Jersey(20.5f, -21.5f, 0f); clusters++;
        // north plaza and the open middle
        Jersey(6.5f, 11.5f, 90f); Crate(6.5f, 9.65f, 10f); Stack(6.5f, 13.3f, 0f); clusters++;
        Jersey(-8.5f, 13.4f, 0f); Stack(-10.3f, 13.4f, 0f); clusters++;
        LowWall(-2.5f, 10.5f, 90f, 2.4f); Crate(-2.5f, 12.3f, 0f); clusters++;
        Jersey(14.5f, 9.0f, 90f); Crate(14.5f, 10.85f, 15f); Stack(14.5f, 7.0f, 0f); clusters++;
        Jersey(-9.5f, 6.5f, 90f); Crate(-9.5f, 8.3f, 10f); Stack(-9.5f, 4.7f, 0f); clusters++;
        // between the east container stacks, under the catwalk
        Crate(20.8f, 0.25f, 10f); Stack(19.7f, 0.25f, 0f); clusters++;
        // two lean-tos to get under: north-west corner (open south and east) and south-east corner (open north and west)
        Shelter(-25.4f, 15.2f, -1f, 1f); clusters++;
        Shelter(25.6f, -20.4f, 1f, -1f); clusters++;

        Debug.Log($"[LR2] B339 Saltworks cover: {clusters} clusters, {pieces} pieces, {shelters} shelters");
    }

    /// <summary>The pocket spawns (two per team for 6v6) and the low-weight back-lane patrol points. Called after the
    /// last spawn of BuildGameplay, so the order of the original 16 stays.</summary>
    private static void B335SaltworksSpawns()
    {
        AddSpawn(new Vector3(-28.2f, 0.05f, 1f), 90f, TeamId.Alpha);
        AddSpawn(new Vector3(-28.2f, 0.05f, -6f), 80f, TeamId.Alpha);
        AddSpawn(new Vector3(28.6f, 0.05f, 8f), -90f, TeamId.Bravo);
        AddSpawn(new Vector3(27.6f, 0.05f, -15.5f), -100f, TeamId.Bravo);
        AddTac(new Vector3(-28.8f, 0.05f, -2.5f), TacticalPointType.Patrol, 0.3f);   // west back lane, behind the new workshop door
        AddTac(new Vector3(28.8f, 0.05f, -4f), TacticalPointType.Patrol, 0.3f);      // east back alley
        AddTac(new Vector3(9f, 0.05f, -23.4f), TacticalPointType.Patrol, 0.3f);      // rear alley, at the new warehouse door
    }
}
