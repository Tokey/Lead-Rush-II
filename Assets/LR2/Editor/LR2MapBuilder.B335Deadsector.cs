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
    private static readonly Vector2[] B335DeadsectorOutline = Reshape(PointSymmetric(
        new Vector2(-8.5f, 32f), new Vector2(-3f, 33.5f), new Vector2(4f, 33f), new Vector2(8.5f, 32f),
        new Vector2(14f, 30f), new Vector2(20.5f, 28.5f), new Vector2(26f, 25.5f), new Vector2(28.5f, 21.5f),
        new Vector2(30f, 15f), new Vector2(32f, 8.5f), new Vector2(33.5f, 3f), new Vector2(33f, -4f),
        new Vector2(32f, -8.5f), new Vector2(30f, -15f), new Vector2(28.5f, -21.5f), new Vector2(25.5f, -26f),
        new Vector2(20f, -28.5f), new Vector2(13.5f, -30f)),
        // B341 lobes (+) and bays (-) per half-ring point, from Logs/LR2_OutlineRoom
        2.5f, 2.5f, 0.5f, -1.5f, 0f, -1.5f, 2f, 3.5f, 1f, 0f, 0f, 0f, 1.5f, 3f, 1.5f, 0f, 0f, 0f);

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
        B339DeadsectorCover();
        LobeCover(3413, true);   // B341: cover in the new lobes
    }

    /// <summary>B339: tops up the audit's empty patches with point-mirrored breakable cover and two roofed wooden shelters (4 with mirrors).</summary>
    private static void B339DeadsectorCover()
    {
        var cov = Child(_structures, "CoverB339");
        int pieces = 0, clusters = 0, shelters = 0;
        void PairJersey(string n, float x, float z, float yaw)
        {
            for (int k = 0; k < 2; k++)
            {
                float s = k == 0 ? 1f : -1f;
                PropOrBox("SM_Jersey", $"Barricade_{n}{k}", _props, new Vector3(x * s, 0f, z * s), yaw + 180f * k, 1f,
                    new Vector3(2.4f, 1.04f, 0.75f), _m.concrete, SurfaceType.Concrete);
                pieces++;
            }
            clusters++;
        }
        void PairWall(string n, float x, float z, float len, float h, float yaw)
        {
            for (int k = 0; k < 2; k++)
            {
                float s = k == 0 ? 1f : -1f;
                Box($"LowWall_{n}{k}", cov, new Vector3(x * s, h * 0.5f, z * s), new Vector3(len, h, 0.14f), _m.wood, LR2Layers.Default, SurfaceType.Wood, yaw + 180f * k);
                pieces++;
            }
            clusters++;
        }
        PairJersey("DsA", 7.5f, 16.5f, 80f);
        PairJersey("DsB", 14f, 1.5f, 90f);
        PairJersey("DsC", 17.5f, -5.5f, 90f);
        PairJersey("DsD", 10f, 6f, 100f);
        PairWall("DsE", 7.5f, 4.5f, 2.2f, 1.1f, 0f);
        PairWall("DsF", 11.8f, 28.2f, 2.2f, 1.9f, 0f);

        // Roofed lean-to shelters: back wall, one side wall, plank roof (bottom 2.4 m), corner post. Local frame: +z is the back.
        void Shelter(string n, float x, float z, float yaw)
        {
            var q = Quaternion.Euler(0f, yaw, 0f);
            var c = new Vector3(x, 0f, z);
            Vector3 W(float lx, float y, float lz) => c + q * new Vector3(lx, y, lz);
            Box($"ShelterWallBack_{n}", cov, W(0f, 1.15f, 1.1f), new Vector3(2.8f, 2.3f, 0.12f), _m.wood, LR2Layers.Default, SurfaceType.Wood, yaw);
            Box($"ShelterWallSide_{n}", cov, W(-1.4f, 1.15f, 0f), new Vector3(0.12f, 2.3f, 2.2f), _m.wood, LR2Layers.Default, SurfaceType.Wood, yaw);
            Box($"Barricade_ShelterPost_{n}", cov, W(1.4f, 1.2f, -1.0f), new Vector3(0.15f, 2.4f, 0.15f), _m.wood, LR2Layers.Default, SurfaceType.Wood, yaw);
            Box($"Barricade_ShelterRoof{n}", cov, W(0f, 2.45f, 0f), new Vector3(3.2f, 0.1f, 2.6f), _m.wood, LR2Layers.Default, SurfaceType.Wood, yaw);
            shelters++; clusters++; pieces += 4;
        }
        Shelter("N0", 8f, 26f, 0f);
        Shelter("N1", -8f, -26f, 180f);
        Shelter("E0", 26f, -9.5f, 90f);
        Shelter("E1", -26f, 9.5f, 270f);
        Debug.Log($"[LR2] B339 Deadsector cover: {clusters} clusters, {pieces} pieces, {shelters} shelters");
    }
}
