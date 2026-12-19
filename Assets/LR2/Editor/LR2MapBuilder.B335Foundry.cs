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
/// B335 Foundry: organic play area (plan: Docs/AI_Collaboration/specs/B335_foundry.md). The two teams spawn opposite each other
/// (north hall / south shed), so the outline is point-symmetric: 14 points and their mirror, 28 points, 3657 m2 (old square 3136 m2,
/// +16.6 %). Segments are 6.8 to 10.1 m. Style per segment (segment j and its mirror j+14 share a style):
/// 0-1 slag heaps (Berm), 2-3 broken gantry masonry (Ruin), 4-6 settling-basin fence (Fence), 7-9 cut slag cliff (tall Ruin),
/// 10 blocked road (Roadblock), 11 jersey line (Barrier), 12-13 container curve (Containers).
/// </summary>
public static partial class LR2MapBuilder
{
    // half ring, clockwise from the north-west; PointSymmetric adds the mirror half
    private static readonly Vector2[] B335FoundryOutline = Reshape(PointSymmetric(
        new Vector2(-17f, 31f), new Vector2(-9.5f, 32.3f), new Vector2(-1.5f, 32.5f), new Vector2(7f, 31.8f),
        new Vector2(14f, 30.6f), new Vector2(20.5f, 28.5f), new Vector2(26.5f, 24.5f), new Vector2(30.5f, 18.5f),
        new Vector2(32.8f, 11f), new Vector2(33.4f, 3f), new Vector2(32f, -4.5f), new Vector2(31.2f, -12.5f),
        new Vector2(29.5f, -19.5f), new Vector2(25.5f, -25.5f)),
        // B341 lobes (+) and bays (-) per half-ring point, from Logs/LR2_OutlineRoom
        2.5f, 1.5f, -2f, -2f, 0.5f, 2f, 0.5f, -1.5f, 0f, 2f, 2f, 0f, -1f, -0.5f);

    private static readonly EdgeKind[] B335FoundryKinds =
    {
        EdgeKind.Berm, EdgeKind.Berm, EdgeKind.Ruin, EdgeKind.Ruin, EdgeKind.Fence, EdgeKind.Fence, EdgeKind.Fence,
        EdgeKind.Ruin, EdgeKind.Ruin, EdgeKind.Ruin, EdgeKind.Roadblock, EdgeKind.Barrier, EdgeKind.Containers, EdgeKind.Containers,
    };

    /// <summary>Edge along the Foundry outline, plus the extra cover the bigger area gets. Call after the buildings, before AddPlayerClipBox.</summary>
    private static void B335FoundryEdge()
    {
        BuildOrganicEdge((i, a, b) => B335FoundryKinds[i % B335FoundryKinds.Length], 335, _m.concrete, 5.2f);

        // new cover in the grown area; every piece is mirrored through the centre (fair for both teams) and skipped
        // when it would sit outside the line or closer than 3 m to it
        var rnd = new System.Random(3350);
        int placed = 0, skipped = 0;
        void Pair(string prefab, float x, float z, float yaw, string fallback, Vector3 size, Material mat, SurfaceType surf)
        {
            for (int s = 0; s < 2; s++)
            {
                float px = s == 0 ? x : -x, pz = s == 0 ? z : -z, py = yaw + (s == 0 ? 0f : 180f);
                if (!InPlay(px, pz) || DistanceToOutline(_outline, new Vector2(px, pz)) < 3f) { skipped++; continue; }
                PropOrBox(prefab, fallback + placed, _props, new Vector3(px, 0f, pz), py + (float)(rnd.NextDouble() * 6.0 - 3.0), 1f, size, mat, surf);
                placed++;
            }
        }
        var jersey = new Vector3(2.4f, 1.04f, 0.75f);
        var crate = new Vector3(0.95f, 0.9f, 0.95f);
        var gas = new Vector3(0.5f, 1.4f, 0.5f);
        // west and east flank lanes (behind the container maze / past the catwalk end)
        Pair("SM_Jersey", -29f, -4.5f, 80f, "Barricade_Jersey", jersey, _m.concrete, SurfaceType.Concrete);
        Pair("SM_Gascylender", -26.5f, -3.5f, 0f, "Gas_Cylinder", gas, _m.rust, SurfaceType.Metal);
        Pair("SM_Crate_01", -29f, 3f, 15f, "Crate_Flank", crate, _m.wood, SurfaceType.Wood);
        // the ring route behind the halls (bay doors at x = +-7 open into it)
        Pair("SM_Jersey", 16.5f, 26.2f, 20f, "Barricade_Jersey", jersey, _m.concrete, SurfaceType.Concrete);
        Pair("SM_Jersey", -9f, 28f, 100f, "Barricade_Jersey", jersey, _m.concrete, SurfaceType.Concrete);
        Pair("SM_Gascylender", 4.5f, 28.6f, 0f, "Gas_Cylinder", gas, _m.rust, SurfaceType.Metal);
        Pair("SM_Crate_01", -14f, 27.6f, 40f, "Crate_Ring", crate, _m.wood, SurfaceType.Wood);

        // two neutral spawns and patrol points in the flank lanes (mirror of each other)
        AddSpawn(new Vector3(-26.5f, 0.05f, -9f), 90f, TeamId.None, false, false);
        AddSpawn(new Vector3(26.5f, 0.05f, 9f), -90f, TeamId.None, false, false);
        AddTac(new Vector3(-26.5f, 0.05f, -9f), TacticalPointType.Patrol, 0.6f, false);
        AddTac(new Vector3(26.5f, 0.05f, 9f), TacticalPointType.Patrol, 0.6f, false);

        Debug.Log($"[LR2] B335 Foundry: {B335FoundryOutline.Length} outline points, extra cover {placed} placed, {skipped} skipped");
        B339FoundryCover();
        LobeCover(3412, true);   // B341: cover in the new lobes
    }

    /// <summary>B339: breakable cover clusters (jersey, crates, thin wooden walls) near the unbreakable-only areas, point-mirrored, plus roofed shelters.</summary>
    private static void B339FoundryCover()
    {
        // keep-outs: rectangles (xmin, xmax, zmin, zmax) and discs (x, z, radius)
        var rects = new List<Vector4>
        {
            new Vector4(-7.2f, 7.2f, -15.8f, 15.8f),                       // trench + ramps
            new Vector4(-14.5f, 14.5f, 15.2f, 25.8f), new Vector4(-14.5f, 14.5f, -25.8f, -15.2f),   // halls
            new Vector4(15.8f, 19.2f, 9.6f, 14.8f), new Vector4(15.8f, 19.2f, -14.8f, -9.6f),        // catwalk stairs
            new Vector4(-19.4f, -12.6f, 4.4f, 7.6f), new Vector4(-19.6f, -12.4f, -7.8f, -4.2f),      // containers W1, W2
            new Vector4(-24.6f, -21.4f, -3.4f, 3.4f),                       // container W3
            new Vector4(15.3f, 23.8f, 5.3f, 8.7f),                          // big pipe
            new Vector4(16.9f, 18.1f, -8.6f, -7.4f), new Vector4(16.9f, 18.1f, 7.4f, 8.6f), new Vector4(16.9f, 18.1f, -0.6f, 0.6f), // pillars
        };
        var discs = new List<Vector3>();
        void D(float x, float z, float r) => discs.Add(new Vector3(x, z, r));
        foreach (var sp in new[] { (-3.8f, -20.5f), (-1.3f, -22.5f), (1.3f, -22.5f), (3.8f, -20.5f), (-3.8f, 20.5f), (-1.3f, 22.5f), (1.3f, 22.5f), (3.8f, 20.5f),
                                   (0f, 18f), (0f, -18f), (19f, 0f), (-16f, 0f), (-26.5f, -9f), (26.5f, 9f) }) D(sp.Item1, sp.Item2, 3.6f);
        foreach (var fl in new[] { (0f, 0f), (0f, 17.5f), (0f, -17.5f), (-16f, 0f), (18f, 0f), (-10.5f, -5.5f), (10.5f, 5.5f), (-15f, 3f), (15f, -3f) }) D(fl.Item1, fl.Item2, 2.8f);
        foreach (var pr in new[] { (-8.5f, 4f), (-8.5f, -4f), (8.5f, 4f), (8.5f, -4f), (-12f, 0f), (12f, 0f), (11.5f, 9f), (-11.5f, -9f), (-20f, 12f), (20f, -12f),
                                   (-8.5f, 11f), (8.5f, -11f), (-13.5f, -5.5f), (11.5f, 6.5f), (14.5f, -12.5f), (15.2f, 12.8f), (15.8f, 15.2f), (15.8f, -15.2f),
                                   (-29f, -4.5f), (29f, 4.5f), (-26.5f, -3.5f), (26.5f, 3.5f), (-29f, 3f), (29f, -3f),
                                   (16.5f, 26.2f), (-16.5f, -26.2f), (-9f, 28f), (9f, -28f), (4.5f, 28.6f), (-4.5f, -28.6f), (-14f, 27.6f), (14f, -27.6f) }) D(pr.Item1, pr.Item2, 1.9f);

        bool Free(float x, float z, float r)
        {
            if (!InPlay(x, z) || DistanceToOutline(_outline, new Vector2(x, z)) < 3.2f) return false;
            foreach (var q in rects) if (x > q.x - r && x < q.y + r && z > q.z - r && z < q.w + r) return false;
            foreach (var d in discs) if ((x - d.x) * (x - d.x) + (z - d.y) * (z - d.y) < (d.z + r) * (d.z + r)) return false;
            return true;
        }

        int clusters = 0, pieces = 0, shelters = 0;
        var jersey = new Vector3(2.4f, 1.04f, 0.75f);
        var crate = new Vector3(0.95f, 0.95f, 0.95f);
        var rnd = new System.Random(3390);
        float J() => (float)(rnd.NextDouble() * 8.0 - 4.0);

        // piece kinds: 0 jersey (crouch), 1 crate (crouch), 3 wooden wall (stand high, thin CellWall)
        void Piece(int kind, float x, float z, float yaw, ref bool any)
        {
            for (int s = 0; s < 2; s++)
            {
                float px = s == 0 ? x : -x, pz = s == 0 ? z : -z, py = yaw + (s == 0 ? 0f : 180f);
                float r = kind == 0 ? 1.3f : (kind == 3 ? 1.2f : 0.8f);
                if (!Free(px, pz, r)) continue;
                var pos = new Vector3(px, 0f, pz);
                if (kind == 0) PropOrBox("SM_Jersey", "Barricade_Jersey_B339", _props, pos, py + J(), 1f, jersey, _m.concrete, SurfaceType.Concrete);
                else if (kind == 1) PropOrBox("SM_Crate_01", "Crate_B339", _props, pos, py + J(), 1f, crate, _m.wood, SurfaceType.Wood);
                else Box("CoverWall_B339_" + pieces, _structures, new Vector3(px, 1.0f, pz), new Vector3(2.4f, 2.0f, 0.14f), _m.wood, LR2Layers.Default, SurfaceType.Wood, py);
                pieces++; any = true;
            }
        }
        void Cluster(float cx, float cz, float yaw)
        {
            bool any = false;
            Quaternion q = Quaternion.Euler(0f, yaw, 0f);
            void P(int kind, float lx, float lz, float ly) { var o = q * new Vector3(lx, 0f, lz); Piece(kind, cx + o.x, cz + o.z, yaw + ly, ref any); }
            P(0, 0f, 0f, 90f);
            P(1, 1.9f, 1.2f, 20f);
            P(3, -0.4f, -2.6f, 0f);
            if (any) clusters++;
        }
        // clusters (each is also mirrored through the centre when both spots are free)
        Cluster(13.5f, -4.6f, 0f);      // east middle, beside the trench
        Cluster(24f, 10f, 20f);         // east, past the catwalk end
        Cluster(21.5f, -8f, 90f);       // east, under/behind the catwalk deck
        Cluster(-21f, -10.5f, 10f);     // west behind the containers
        Cluster(-23f, -16.5f, 40f);     // south-west empty corner
        Cluster(-10.5f, -12.5f, 0f);    // west of the south ramp
        Cluster(-14f, 12.5f, 160f);     // north-west courtyard
        Cluster(21f, -20f, 30f);        // south-east yard
        Cluster(27.5f, -1f, 90f);       // east flank lane
        Cluster(-17f, 20f, 0f);         // north-west yard, beside the hall
        Cluster(9.5f, -12.5f, 90f);     // south of the east ramp

        // roofed shelters (lean-to booths): three thin wooden walls, plank roof, two thin posts; roof bottom 2.5 m
        void Shelter(float cx, float cz, float yaw, int n)
        {
            for (int s = 0; s < 2; s++)
            {
                float sx = s == 0 ? cx : -cx, sz = s == 0 ? cz : -cz, sy = yaw + (s == 0 ? 0f : 180f);
                if (!Free(sx, sz, 2.4f)) continue;
                Quaternion q = Quaternion.Euler(0f, sy, 0f);
                Vector3 W(float lx, float lz) { var o = q * new Vector3(lx, 0f, lz); return new Vector3(sx + o.x, 0f, sz + o.z); }
                string t = n + (s == 0 ? "a" : "b");
                Box("ShelterWall_Back" + t, _structures, W(0f, -1.5f) + Vector3.up * 1.25f, new Vector3(3.2f, 2.5f, 0.14f), _m.wood, LR2Layers.Default, SurfaceType.Wood, sy);
                Box("ShelterWall_L" + t, _structures, W(-1.55f, 0f) + Vector3.up * 1.25f, new Vector3(0.14f, 2.5f, 2.8f), _m.wood, LR2Layers.Default, SurfaceType.Wood, sy);
                Box("ShelterWall_R" + t, _structures, W(1.55f, -0.7f) + Vector3.up * 1.25f, new Vector3(0.14f, 2.5f, 1.4f), _m.wood, LR2Layers.Default, SurfaceType.Wood, sy);   // half side: open doorway toward the front
                Box("Barricade_ShelterRoof" + t, _structures, W(0f, 0f) + Vector3.up * 2.56f, new Vector3(3.5f, 0.12f, 3.2f), _m.wood, LR2Layers.Default, SurfaceType.Wood, sy);
                foreach (float lx in new[] { -1.55f, 1.55f })
                    Box("Barricade_ShelterPost" + t, _structures, W(lx, 1.4f) + Vector3.up * 1.25f, new Vector3(0.14f, 2.5f, 0.14f), _m.darkMetal, LR2Layers.Default, SurfaceType.Metal, sy);
                PropOrBox("SM_Crate_01", "Crate_Shelter", _props, W(0.5f, -0.85f), sy + 10f, 1f, crate, _m.wood, SurfaceType.Wood);
                shelters++; pieces += 7;
            }
        }
        Shelter(24f, -16.5f, 270f, 1);
        Shelter(24.5f, 17f, 180f, 2);
        Debug.Log($"[LR2] B339 Foundry cover: {clusters} clusters, {pieces} pieces, {shelters} shelters");
    }
}
