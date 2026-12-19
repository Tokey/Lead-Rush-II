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
    private static readonly Vector2[] B335TestRangeOutline = Reshape(PointSymmetric(
        new Vector2(34.5f, 0.0f), new Vector2(35.5f, 10.5f), new Vector2(33.0f, 17.0f), new Vector2(30.0f, 22.0f),
        new Vector2(27.0f, 27.5f), new Vector2(21.5f, 29.5f), new Vector2(16.5f, 32.0f), new Vector2(9.0f, 33.0f),
        new Vector2(0.0f, 34.5f), new Vector2(-10.5f, 35.0f), new Vector2(-16.5f, 32.5f), new Vector2(-22.5f, 30.5f),
        new Vector2(-26.0f, 27.0f), new Vector2(-31.0f, 22.0f), new Vector2(-33.5f, 18.0f), new Vector2(-34.5f, 10.0f)),
        // B341 lobes (+) and bays (-) per half-ring point, from Logs/LR2_OutlineRoom
        1.5f, 2.5f, 1f, 0f, 0f, 0f, 3f, 2.5f, -1.5f, 0f, -1f, 1.5f, 3f, 0.5f, -2f, -2.5f);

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
        B339TestRangeCover();
        LobeCover(3411, true);   // B341: cover in the new lobes
    }

    /// <summary>
    /// B339 Test Range cover pass: training range turned battleground. Clusters (wooden shooting booths, container + crates, garbage
    /// skips with crate stacks, concrete block parapets, two roofed lean-tos). Everything is breakable: pack props under _props,
    /// thin wood walls (CellWalls), Workbench/ConcreteBlock/Crate/Barricade named boxes. Pairs are point-mirrored (x,z) -> (-x,-z).
    /// Local random only; Container() runs under a private _rnd.
    /// </summary>
    private static void B339TestRangeCover()
    {
        var rnd = new System.Random(33901);
        var root = Child(_structures, "B339Cover");
        int clusters = 0, pieces = 0, shelters = 0, uid = 0;

        Vector3 W(Vector3 c, float yaw, float lx, float lz)
        {
            float r = yaw * Mathf.Deg2Rad, cs = Mathf.Cos(r), sn = Mathf.Sin(r);
            return new Vector3(c.x + lx * cs + lz * sn, 0f, c.z - lx * sn + lz * cs);
        }
        void Wood(string nm, Vector3 c, float yaw, float lx, float lz, Vector3 size)
        {
            var p = W(c, yaw, lx, lz); p.y = size.y * 0.5f;
            Box($"{nm}{uid++}", root, p, size, _m.wood, LR2Layers.Default, SurfaceType.Wood, yaw);
            pieces++;
        }
        void Block(Vector3 c, float yaw, float lx, float lz, float lyaw = 0f)
        {
            var p = W(c, yaw, lx, lz); p.y = 0.5f;
            Box($"ConcreteBlock_P{uid++}", root, p, new Vector3(2.4f, 1.0f, 0.5f), _m.concrete, LR2Layers.Default, SurfaceType.Concrete, yaw + lyaw);
            pieces++;
        }
        void Crate(Vector3 c, float yaw, float lx, float lz, float y = 0f, string pf = "SM_Crate_01")
        {
            var p = W(c, yaw, lx, lz); p.y = y;
            PropOrBox(pf, $"Crate_B339_{uid++}", _props, p, yaw + (float)(rnd.NextDouble() * 30 - 15), 0.95f, new Vector3(0.95f, 0.9f, 0.95f), _m.wood, SurfaceType.Wood);
            pieces++;
        }
        void Barrel(Vector3 c, float yaw, float lx, float lz, string pf = "SM_Barrel_01")
        {
            var p = W(c, yaw, lx, lz); p.y = 0f;
            PropOrBox(pf, $"Barrel_B339_{uid++}", _props, p, yaw, 1f, new Vector3(0.6f, 0.95f, 0.6f), _m.rust, SurfaceType.Metal);
            pieces++;
        }
        void Skip(Vector3 c, float yaw)
        {
            var p = W(c, yaw, 0f, 0f); p.y = 0f;
            PropOrBox("SM_Trashcan", $"Crate_Skip_B339_{uid++}", _props, p, yaw, 1f, new Vector3(4f, 1.9f, 2.4f), _m.rust, SurfaceType.Metal);
            pieces++;
        }
        void Booth(Vector3 c, float yaw)
        {
            Wood("BoothBackWall_", c, yaw, 0f, 0.7f, new Vector3(2.8f, 2.2f, 0.12f));
            Wood("BoothDivider_", c, yaw, -1.4f, 0f, new Vector3(0.12f, 1.9f, 1.4f));
            Wood("BoothDivider_", c, yaw, 1.4f, 0f, new Vector3(0.12f, 1.9f, 1.4f));
            Wood("Workbench_Booth_", c, yaw, 0f, -0.75f, new Vector3(2.8f, 1.0f, 0.4f));
        }
        void Shelter(Vector3 c, float yaw)
        {
            // lean-to open to local -z: back wall, two side walls, plank roof (bottom 2.5 m, walk-under)
            Wood("ShelterBackWall_", c, yaw, 0f, 1.2f, new Vector3(3.0f, 2.6f, 0.12f));
            Wood("ShelterSideWall_", c, yaw, -1.44f, 0f, new Vector3(0.12f, 2.6f, 2.4f));
            Wood("ShelterSideWall_", c, yaw, 1.44f, 0f, new Vector3(0.12f, 2.6f, 2.4f));
            var rp = W(c, yaw, 0f, -0.1f); rp.y = 2.56f;
            Box($"Barricade_ShelterRoof{shelters}", _structures, rp, new Vector3(3.4f, 0.12f, 3.0f), _m.wood, LR2Layers.Default, SurfaceType.Wood, yaw);
            pieces++; shelters++;
        }
        void Pair(Vector3 c, float yaw, System.Action<Vector3, float> build)
        {
            build(c, yaw); clusters++;
            build(new Vector3(-c.x, 0f, -c.z), yaw + 180f); clusters++;
        }

        Pair(new Vector3(28.5f, 0f, -3.5f), 90f, (c, y) => Booth(c, y));
        Pair(new Vector3(28.5f, 0f, -13f), 90f, (c, y) =>
        {
            Wood("WoodScreen_", c, y, 0f, 0f, new Vector3(5.0f, 2.0f, 0.2f));
            Crate(c, y, -2f, -3.5f); Crate(c, y, -2f, -3.5f, 0.9f);
            Block(c, y, 2f, -3.5f);
        });
        Pair(new Vector3(10.5f, 0f, 13f), 0f, (c, y) => { Skip(c, y); Crate(c, y, -0.5f, -3.5f); Crate(c, y, -0.5f, -3.5f, 0.9f); });
        Pair(new Vector3(11f, 0f, 5.5f), 90f, (c, y) => { Block(c, y, -2.2f, 0f); Block(c, y, 2.2f, -1.3f); Barrel(c, y, 0f, 1.7f); });
        Pair(new Vector3(20f, 0f, 15.5f), 0f, (c, y) => { Block(c, y, -2.2f, 0f); Block(c, y, 2.2f, -1.3f); Crate(c, y, 0f, 1.9f, 0f, "SM_Crate_02"); });
        Pair(new Vector3(7f, 0f, -29f), 0f, (c, y) => { Skip(c, y); Block(c, y, 0f, 2.6f); Crate(c, y, -3.2f, 0.4f); });
        Pair(new Vector3(-8f, 0f, -28.5f), 180f, (c, y) => Shelter(c, y));   // opens toward the court
        {
            var c = new Vector3(26.5f, 0f, 9f);   // east-only yard (the empty NE quarter)
            Crate(c, 0f, -1f, 0f); Crate(c, 0f, -1f, 0f, 0.9f);
            Block(c, 0f, 1.6f, 0.8f, 90f); Barrel(c, 0f, -0.2f, 2.0f, "SM_Barrel_02"); Barrel(c, 0f, 0.7f, -1.9f);
            clusters++;
        }
        // the yard's point mirror (-26.5, -9) is on the west BigPipe, so the west quarter gets its cover on both sides of the pipe
        // (the cover audit's last open patch, x -33..-24, z -14..-2)
        {
            var w1 = new Vector3(-31f, 0f, -8.5f);
            Crate(w1, 0f, 0f, -1f); Crate(w1, 0f, 0f, -1f, 0.9f);
            Block(w1, 0f, 0.3f, 1.4f, 90f);
            var w2 = new Vector3(-21.5f, 0f, -11f);
            Block(w2, 0f, -1.2f, 0f); Crate(w2, 0f, 1.2f, 0.4f); Barrel(w2, 0f, 0.4f, -1.6f, "SM_Barrel_02");
            clusters += 2;
        }
        Debug.Log($"[LR2] B339 TestRange cover: {clusters} clusters, {pieces} pieces, {shelters} shelters");
    }
}
