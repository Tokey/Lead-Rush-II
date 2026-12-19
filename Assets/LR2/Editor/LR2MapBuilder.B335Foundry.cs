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
    private static readonly Vector2[] B335FoundryOutline = PointSymmetric(
        new Vector2(-17f, 31f), new Vector2(-9.5f, 32.3f), new Vector2(-1.5f, 32.5f), new Vector2(7f, 31.8f),
        new Vector2(14f, 30.6f), new Vector2(20.5f, 28.5f), new Vector2(26.5f, 24.5f), new Vector2(30.5f, 18.5f),
        new Vector2(32.8f, 11f), new Vector2(33.4f, 3f), new Vector2(32f, -4.5f), new Vector2(31.2f, -12.5f),
        new Vector2(29.5f, -19.5f), new Vector2(25.5f, -25.5f));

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
    }
}
