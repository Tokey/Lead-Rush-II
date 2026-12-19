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
/// B335 Deadsector: organic play area (36 points, point-symmetric, about 3620 m2 against the old 3136 m2 square) with the edge
/// dressed per stretch (see docs B335_deadsector.md): wrecked-road gates on the N and S arms, container rows on the E and W
/// arms, rubble berms on the NE and SW shoulders, ruined facades behind the spawn pockets, bent fence and Jersey line on the SE
/// and NW shoulders. All randomness here comes from a local System.Random, never from R().
/// </summary>
public static partial class LR2MapBuilder
{
    // First half, clockwise (x right, z up); PointSymmetric appends the mirror (-x,-z) so the two spawn pockets are fair.
    private static readonly Vector2[] B335DeadsectorOutline = PointSymmetric(
        new Vector2(-8.5f, 32f), new Vector2(-3f, 33.5f), new Vector2(4f, 33f), new Vector2(8.5f, 32f),
        new Vector2(14f, 30f), new Vector2(20.5f, 28.5f), new Vector2(26f, 25.5f), new Vector2(28.5f, 21.5f),
        new Vector2(30f, 15f), new Vector2(32f, 8.5f), new Vector2(33.5f, 3f), new Vector2(33f, -4f),
        new Vector2(32f, -8.5f), new Vector2(30f, -15f), new Vector2(28.5f, -21.5f), new Vector2(25.5f, -26f),
        new Vector2(20f, -28.5f), new Vector2(13.5f, -30f));

    /// <summary>Edge style of half-outline segment j (segment i and i+18 are point mirrors, so they share a style).</summary>
    private static EdgeKind B335DeadsectorKind(int i)
    {
        switch (i % 18)
        {
            case 1: return EdgeKind.Roadblock;                       // N arm end (S arm by mirror): wrecks across the street
            case 3: case 4: case 5: return EdgeKind.Berm;            // NE shoulder (SW by mirror): fallen facade
            case 9: case 11: return EdgeKind.Barrier;                // E arm sides
            case 10: return EdgeKind.Containers;                     // E arm end (W by mirror): stacked containers, stand-in for the overpass
            case 12: case 13: case 14: case 15: return EdgeKind.Fence; // SE shoulder (NW by mirror): bent fence
            case 16: case 17: return EdgeKind.Barrier;               // Jersey line into the S arm
            default: return EdgeKind.Ruin;                           // 0, 2, 6, 7, 8: ruined facades, rear alleys of the spawn pockets
        }
    }

    private static void B335DeadsectorEdge()
    {
        BuildOrganicEdge((i, a, b) => B335DeadsectorKind(i), 33501, _m.wallPlaster, 5f);

        var rnd = new System.Random(33502);
        float Rn(float lo, float hi) => (float)(lo + rnd.NextDouble() * (hi - lo));
        var gate = Child(_structures, "GateCover");
        var savedRnd = _rnd; _rnd = new System.Random(33503);   // Container() rolls R(): keep the builder's shared rolls unchanged

        // Gate chicane on each arm, 24 m from the centre: a half-blocking container plus a Jersey, barrels and a crate. Breaks the
        // 66 m street lines into pieces and gives the cover-point generator something to find. d = out along the arm, p = across.
        int gi = 0;
        foreach (var d in new[] { new Vector2(0f, 1f), new Vector2(1f, 0f), new Vector2(0f, -1f), new Vector2(-1f, 0f) })
        {
            var p = new Vector2(-d.y, d.x);
            float baseYaw = Mathf.Abs(d.x) > 0.5f ? 90f : 0f;
            Vector3 At(float along, float across) => new Vector3(d.x * along + p.x * across, 0f, d.y * along + p.y * across);
            Container(gate, $"GateContainer{gi}", At(24f, 4.2f), baseYaw + Rn(-12f, 12f), gi % 3);
            PropOrBox("SM_Jersey", $"Barricade_GateJersey{gi}", _props, At(23.2f, -3.0f), baseYaw + Rn(-14f, 14f), 1f, new Vector3(2.4f, 1.04f, 0.75f), _m.concrete, SurfaceType.Concrete);
            Prop("SM_Barrel_01", _props, At(25.6f, -5.6f), Rn(0f, 360f));
            Prop("SM_Barrel_02", _props, At(25.9f, -4.7f), Rn(0f, 360f));
            PropOrBox("SM_Crate_01", $"Crate_Gate{gi}", _props, At(26.2f, -2.4f), Rn(0f, 360f), 1f, new Vector3(0.95f, 0.9f, 0.95f), _m.wood, SurfaceType.Wood);
            gi++;
        }
        _rnd = savedRnd;

        // Point-symmetric pairs of cover in the new space: the NW and SE rear alleys (now 6 m wide) and the shoulder lanes.
        void Pair(string prefab, Vector3 pos, float yaw)
        {
            Prop(prefab, _props, pos, yaw);
            Prop(prefab, _props, new Vector3(-pos.x, pos.y, -pos.z), yaw);
        }
        Pair("SM_Jersey", new Vector3(-26.5f, 0f, 19f), 90f);       // NW alley: half-block
        Pair("SM_Crate_01", new Vector3(-26.5f, 0f, 13.5f), 20f);
        Pair("SM_Barrel_01", new Vector3(-27.2f, 0f, 16.2f), 0f);
        Pair("SM_Jersey", new Vector3(-17f, 0f, 25.8f), 8f);        // shoulder lane between the NW ruin and the fence
        Pair("SM_Crate_01", new Vector3(-14.5f, 0f, 26.2f), -15f);
        Pair("SM_Barrel_02", new Vector3(-19.5f, 0f, 25.6f), 0f);
    }
}
