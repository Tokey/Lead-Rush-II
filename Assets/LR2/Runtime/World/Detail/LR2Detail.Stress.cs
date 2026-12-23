using System.Collections.Generic;
using LR2.Core;
using UnityEngine;

namespace LR2.World.Detail
{
    /// <summary>
    /// <c>-lr2DetailStress n</c>: n triangles (300,000 when no number follows) that always stand in view, at level 0, about as dense on the
    /// screen as real detail: 48 groups of small boxes and bars from 5 to 30 m before the eye. With <c>-lr2CompareAB stress</c> the log says
    /// what they cost; the budget of the families comes from that.
    /// </summary>
    public sealed partial class LR2Detail
    {
        private GameObject _stress;
        /// <summary>For <c>-lr2CompareAB stress</c>.</summary>
        public static bool StressHidden { set { if (Instance != null && Instance._stress != null) Instance._stress.SetActive(!value); } }

        private void MakeStress()
        {
            if (!LR2RunFlags.HasFlag("-lr2DetailStress")) return;
            int want = Mathf.Clamp((int)LR2RunFlags.Number("-lr2DetailStress", 300000f), 1000, 5000000), blocks = 48, made = 0;
            _stress = new GameObject("LR2D_stress");
            _stress.transform.SetParent(transform, false);
            var rings = new[] { 5f, 9f, 16f, 30f };
            for (int b = 0; b < blocks; b++)
            {
                float far = rings[b % 4], turn = ((b / 4) + 0.5f) / 12f * 90f - 45f;
                Vector3 way = new Vector3(Mathf.Sin(turn * Mathf.Deg2Rad), 0f, Mathf.Cos(turn * Mathf.Deg2Rad));
                var host = new DetailHost { Id = -1 - b, Seed = DetailRng.Hash(b, 911), Name = "stress", Path = "stress", Size = Vector3.one, ToWorld = Matrix4x4.identity };
                var sink = new DetailSink();
                sink.Start(host, "stress", DetailLod.Cell);
                var rnd = new DetailRng(host.Seed);
                var group = new DetailPack.Group { Name = "stress " + b, Lod = DetailLod.Cell, Origin = way * far };
                sink.Begin(b % 2 == 0 ? DetailMat.DarkMetal : DetailMat.Concrete);
                int sum = 0;
                // counted in batches: the sink knows its triangles when a piece is closed
                while (sum < want / blocks)
                {
                    sink.Begin(b % 2 == 0 ? DetailMat.DarkMetal : DetailMat.Concrete);
                    for (int i = 0; i < 20; i++)
                    {
                        Vector3 c = way * (far * rnd.Range(0.92f, 1.08f)) + Vector3.Cross(Vector3.up, way) * (far * rnd.Range(-0.065f, 0.065f)) + Vector3.up * (far * rnd.Range(-0.3f, 0.3f));
                        float s = far * 0.012f;
                        var q = Quaternion.Euler(rnd.Range(0f, 360f), rnd.Range(0f, 360f), 0f);
                        if (i % 2 == 0) DetailKit.Box(sink, c, new Vector3(s * rnd.Range(0.6f, 1.4f), s, s), q, s * 0.12f);
                        else DetailKit.Rod(sink, c - q * Vector3.up * s, c + q * Vector3.up * s, s * 0.3f);
                    }
                    sink.End();
                    sum += sink.Pieces[sink.Pieces.Count - 1].Triangles(0);
                }
                foreach (var p in sink.Pieces) group.Pieces.Add((p, host));
                var m = DetailPack.OneLevel(DetailPack.Make(group), 0);
                made += m.Triangles(0);
                ToMesh(m, false, out var mesh);
                var go = new GameObject("LR2D_stress" + b) { layer = LR2Layers.Default };
                go.transform.SetParent(_stress.transform, false);
                go.transform.localPosition = m.Origin;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.sharedMaterial = MaterialNamed(m.Subs[0].Material);
            }
            Debug.Log($"[LR2] Detail: stress test with {made} triangles in {blocks} renderers before the eye");
        }

        /// <summary>
        /// A thing whose levels are easy to tell apart, for the check that Unity picks them: five bars of 1 m at level 0, one less at every
        /// next level. Its curve is made as for all detail. <paramref name="steps"/>: the distances at which the levels should change for a
        /// view of 1440 lines and 60 degrees.
        /// </summary>
        internal MeshRenderer LevelProbe(out float[] steps, out float diameter)
        {
            var host = new DetailHost { Id = -1000, Name = "probe", Path = "probe", Size = Vector3.one * 5f, ToWorld = Matrix4x4.identity };
            var sink = new DetailSink();
            sink.Start(host, "probe", DetailLod.Cell);
            sink.Begin(DetailMat.Concrete);
            for (int l = 0; l < sink.Levels; l++)
            {
                sink.Level(l);
                for (int i = 0; i < 5; i++) if (i < 5 - l) DetailKit.One(sink, l, new Vector3(i - 2f, 0f, 0f), new Vector3(0.6f, 5f, 0.6f), Quaternion.identity, DetailKit.Faces.None);
            }
            sink.End();
            var group = new DetailPack.Group { Name = "probe", Lod = DetailLod.Cell };
            group.Pieces.Add((sink.Pieces[0], host));
            var d = DetailPack.Make(group);
            bool good = ToMesh(d, false, out var mesh);
            var go = new GameObject("LR2D_probe") { layer = LR2Layers.Default };
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = MaterialNamed("M_LR2_DarkMetal");
            steps = new float[sink.Levels];
            for (int l = 1; l < steps.Length; l++) steps[l] = d.FirstStep * d.Lod.From[l] / d.Lod.From[1];
            diameter = (d.Max - d.Min).magnitude;
            Debug.Log($"[LR2] Detail: level probe, levels taken {good} ({mesh.lodCount}), curve {mesh.lodSelectionCurve.lodSlope:0.000} {mesh.lodSelectionCurve.lodBias:0.000}, threshold {QualitySettings.meshLodThreshold}");
            return r;
        }

        private void FollowEye()
        {
            var cam = Camera.main;
            if (cam == null) return;
            _stress.transform.SetPositionAndRotation(cam.transform.position, Quaternion.Euler(0f, cam.transform.eulerAngles.y, 0f));
        }
    }
}
