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
/// B335 Test Range: organic play-area outline (a rounded superellipse, bounding box about 70 x 70 m, area about 4127 m2, +14.6 %
/// over the old 60 x 60) and its edge. Plan: Docs/AI_Collaboration/specs/B335_testrange.md. The interior (17 centre blocks, deck,
/// shatter yard, baffles, spawns, flags) keeps its exact coordinates; only the shell changes. The two teams spawn opposite
/// each other, so the outline is point-symmetric and the edge style is chosen by the half-ring index (same on both sides).
/// </summary>
public static partial class LR2MapBuilder
{
    // 16 points of the half ring (counter-clockwise from the east), mirrored by PointSymmetric into 32. Segments 4.7-10.5 m.
    private static readonly Vector2[] B335TestRangeOutline = PointSymmetric(
        new Vector2(34.5f, 0.0f), new Vector2(35.5f, 10.5f), new Vector2(33.0f, 17.0f), new Vector2(30.0f, 22.0f),
        new Vector2(27.0f, 27.5f), new Vector2(21.5f, 29.5f), new Vector2(16.5f, 32.0f), new Vector2(9.0f, 33.0f),
        new Vector2(0.0f, 34.5f), new Vector2(-10.5f, 35.0f), new Vector2(-16.5f, 32.5f), new Vector2(-22.5f, 30.5f),
        new Vector2(-26.0f, 27.0f), new Vector2(-31.0f, 22.0f), new Vector2(-33.5f, 18.0f), new Vector2(-34.5f, 10.0f));

    // Style per half-ring segment (index % 16): earth bank at the lean-to side, container wreck line and a roadblock in the
    // NE/SW diagonal, Jersey lines at the spawn shoulders, backstop berms behind the spawns, collapsed wall, bent fence.
    private static readonly EdgeKind[] B335TestRangeKinds =
    {
        EdgeKind.Berm, EdgeKind.Berm, EdgeKind.Containers, EdgeKind.Roadblock,
        EdgeKind.Barrier, EdgeKind.Barrier, EdgeKind.Berm, EdgeKind.Berm,
        EdgeKind.Berm, EdgeKind.Barrier, EdgeKind.Ruin, EdgeKind.Ruin,
        EdgeKind.Ruin, EdgeKind.Fence, EdgeKind.Fence, EdgeKind.Fence,
    };

    private static void B335TestRangeEdge()
    {
        BuildOrganicEdge((i, a, b) => B335TestRangeKinds[i % B335TestRangeKinds.Length], 3350, _m.wallPlaster, 4.5f);

        // Extra breakable cover in the new apron, point-symmetric (fair for both teams), off the x = 0 sight line and
        // 4.5 m or more from the edge. Local random only, never R().
        var rnd = new System.Random(33501);
        float Rn(float lo, float hi) => (float)(lo + rnd.NextDouble() * (hi - lo));
        var apron = Child(_structures, "ApronCover");
        int n = 0;
        foreach (var (x, z, jersey) in new[] { (27.5f, 15.5f, false), (24.5f, 22f, true), (30f, 12f, false) })
        {
            for (int s = 0; s < 2; s++)
            {
                float sg = s == 0 ? 1f : -1f;
                var pos = new Vector3(x * sg, 0f, z * sg);
                float yaw = Rn(-35f, 35f) + (s == 0 ? 0f : 180f);
                if (jersey)
                    PropOrBox("SM_Jersey", $"Barricade_Apron{n}", _props, pos, yaw, 1f, new Vector3(2.4f, 1.04f, 0.75f), _m.concrete, SurfaceType.Concrete);
                else
                    PropOrBox("SM_Crate_01", $"Crate_Apron{n}", apron, pos, yaw, 1f, new Vector3(0.95f, 0.9f, 0.95f), _m.wood, SurfaceType.Wood);
                n++;
            }
        }
        Debug.Log($"[LR2] B335 TestRange edge done: {B335TestRangeOutline.Length} outline points, {n} apron cover pieces");
    }
}
