using System;
using System.Collections.Generic;
using LR2.Characters;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.FX
{
    /// <summary>
    /// 12-31 (owner: "The cloths and all needs to be consistently dirty/blood soaked after dismemberment"): the uniform, skin and gear of a
    /// torn body get a blood-soaked, dirty copy of their colour pictures (<c>Hidden/LR2/SoakCloth</c>), drenched at the wounds and stained all
    /// over. It is put on before the pieces are made, so the body, every cut piece and the stumps carry the same picture. The blood spreads
    /// through the cloth for five seconds. Gone when the soldier comes back. Only drawn, never felt. Off: <c>-lr2NoSoak</c>, and with GORE on OFF.
    /// </summary>
    public static partial class LR2Dismember
    {
        private const int MaxSoaks = 9, MaxSoakSkins = 10;
        private static readonly float[] s_soakAt = { 0f, 0.25f, 0.7f, 1.5f, 3f, 5f };
        private static readonly float[] s_soakGrow = { 0.45f, 0.6f, 0.74f, 0.86f, 0.95f, 1f }, s_stabGrow = { 0.22f, 0.45f, 0.66f, 0.82f, 0.93f, 1f };
        private static readonly Vector4 s_stabMix = new Vector4(0f, 0.57f, 1.05f, 0.30f);      // a stab: no earth, blood round the place only
        private static readonly List<SoakSet> s_soaks = new List<SoakSet>(MaxSoaks + 1);
        private static readonly Vector4[] s_soakCuts = new Vector4[14];
        private static readonly int BaseMapId = Shader.PropertyToID("_BaseColorMap"), SoakBaseId = Shader.PropertyToID("_SoakBase"),
            SoakToMetresId = Shader.PropertyToID("_SoakToMetres"), SoakCutsId = Shader.PropertyToID("_SoakCuts"), SoakCountId = Shader.PropertyToID("_SoakCutCount"),
            SoakGrowId = Shader.PropertyToID("_SoakGrow"), SoakSeedId = Shader.PropertyToID("_SoakSeed"),
            RemapMinSoakId = Shader.PropertyToID("_SmoothnessRemapMin"), RemapMaxSoakId = Shader.PropertyToID("_SmoothnessRemapMax"), SmoothSoakId = Shader.PropertyToID("_Smoothness");
        // linear colours; dirt, share of clean cloth near and far from the wound, metres of drenched cloth
        private static readonly Vector4 s_soakThin = new Vector4(0.056f, 0.0046f, 0.0038f), s_soakThick = new Vector4(0.016f, 0.0016f, 0.0014f), s_soakMix = new Vector4(1.15f, 0.50f, 0.59f, 0.36f);
        private static Material s_soakMat;
        private static bool s_soakTried, s_soakSaid;
        private static int s_soakTimes;

        private struct SoakDraw { public Mesh mesh; public int sub; public Matrix4x4 toMetres; public Vector4[] cuts; public int cutCount; }
        private sealed class SoakSkin { public Material was, now; public Texture baseMap; public RenderTexture map; public readonly List<SoakDraw> draws = new List<SoakDraw>(4); }

        private sealed class SoakSet
        {
            public bool stab;
            public readonly List<SoakSkin> skins = new List<SoakSkin>(MaxSoakSkins);
            public readonly List<(Renderer r, Material[] was, Material[] now)> worn = new List<(Renderer, Material[], Material[])>(16);
            public float since, seed;
            public int step;
            public bool killcam;

            public void Wear(bool soaked)
            {
                for (int i = 0; i < worn.Count; i++)
                    if (worn[i].r != null) worn[i].r.sharedMaterials = soaked ? worn[i].now : worn[i].was;
            }

            /// <summary>The materials stay a moment longer: pieces that are destroyed in this frame are still drawn once.</summary>
            public void Release()
            {
                Wear(false);
                foreach (var s in skins)
                {
                    if (s.now != null) UnityEngine.Object.Destroy(s.now, 0.5f);
                    if (s.map != null) s_spareMaps.Add((s.map, Time.time + 0.5f));
                }
                skins.Clear(); worn.Clear();
                s_soaks.Remove(this);
            }
        }

        private static Material SoakMaterial()
        {
            if (s_soakTried) return s_soakMat;
            s_soakTried = true;
            var shader = LR2RunFlags.HasFlag("-lr2NoSoak") ? null : Resources.Load<Shader>("LR2/LR2_SoakCloth");
            if (shader != null && shader.isSupported) s_soakMat = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            else if (!LR2RunFlags.HasFlag("-lr2NoSoak")) Debug.LogWarning("[LR2] SOAK: no shader, the cloth stays as it is");
            return s_soakMat;
        }

        /// <summary>B444: a stab: the clothes soak from the place of <paramref name="wound"/> (a bone of the body that is seen).</summary>
        public static void SoakWound(SoldierController soldier, Transform wound, uint seed)
        {
            var root = soldier != null && wound != null ? VisualRootOf(soldier) : null;
            if (root == null) return;
            var rig = BuildRig(root);
            if (rig.hips == null) return;
            var state = soldier.GetComponent<SoldierDismemberState>();
            if (state == null) state = soldier.gameObject.AddComponent<SoldierDismemberState>();
            if (state.mask != 0 || state.soak != null) return;
            if (!s_liveStates.Contains(state)) s_liveStates.Add(state);
            EnsureRunner();
            state.soak = SoakBody(root, rig, 0, seed, killcam: false, wound);
        }

        /// <summary>The same on the body of the replay.</summary>
        internal static void SoakKillcamWound(Transform root, Transform wound, uint seed)
        {
            if (root == null || wound == null) return;
            var rig = BuildRig(root);
            if (rig.hips == null) return;
            EnsureRunner();
            SoakBody(root, rig, 0, seed, killcam: true, wound);
        }

        /// <summary>Puts the soaked copies on everything <paramref name="root"/> wears. Call before bones are hidden and pieces are made.</summary>
        private static SoakSet SoakBody(Transform root, BoneRig rig, ushort mask, uint seed, bool killcam, Transform wound = null)
        {
            if (ReducedBlood || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || SoakMaterial() == null) return null;
            while (s_soaks.Count >= MaxSoaks) s_soaks[0].Release();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var set = new SoakSet { since = Time.time, seed = seed % 977, killcam = killcam, stab = wound != null };

            var cutBones = new List<Transform>(8);
            for (int s = 0; s < CutSiteCount; s++)
                if (HasCut(mask, (CutSite)s)) { var b = rig.Get(Specs[s].segA); if (b != null) cutBones.Add(b); }
            if ((mask & MaskHeadBurst) != 0 && rig.head != null) cutBones.Add(rig.head);
            if (wound != null) cutBones.Add(wound);
            if (cutBones.Count == 0) return null;

            var all = new List<Renderer>(32);
            root.GetComponentsInChildren(false, all);
            foreach (var r in all)
            {
                if (r == null || (!r.enabled && !LR2.World.KillcamDirector.HidesLive(r)) || r.name.StartsWith("Mark ", StringComparison.Ordinal)) continue;
                if (r.GetComponentInParent<LR2.Weapons.LR2Item>(true) != null) continue;
                Mesh mesh; Matrix4x4 toMetres; var cuts = new Vector4[s_soakCuts.Length]; int n = 0;
                if (r is SkinnedMeshRenderer smr)
                {
                    mesh = smr.sharedMesh;
                    if (mesh == null) continue;
                    if (!BindScale(smr, out float metres, out var bones, out var binds)) continue;
                    toMetres = Matrix4x4.Scale(Vector3.one * metres);
                    // the wounds in the resting shape of this mesh; the length of a cut limb is not needed, only its beginning
                    foreach (var c in cutBones)
                    {
                        // a bone the mesh does not know (a head bone of the other rig) is found from the next one above it that it knows
                        int at = -1;
                        for (var up = c; up != null && at < 0 && up != root.parent; up = up.parent) at = Array.IndexOf(bones, up);
                        if (at < 0 || n >= cuts.Length) continue;
                        Vector3 rest = bones[at] == c ? Vector3.zero : bones[at].InverseTransformPoint(c.position);
                        Vector3 p = binds[at].inverse.MultiplyPoint3x4(rest) * metres;
                        cuts[n++] = new Vector4(p.x, p.y, p.z, 0.03f);
                    }
                }
                else if (r is MeshRenderer && r.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh != null)
                {
                    mesh = mf.sharedMesh;
                    toMetres = r.transform.localToWorldMatrix;
                    foreach (var c in cutBones) if (n < cuts.Length) { Vector3 p = c.position; cuts[n++] = new Vector4(p.x, p.y, p.z, 0.03f); }
                }
                else continue;

                var was = r.sharedMaterials;
                Material[] now = null;
                for (int i = 0; i < was.Length; i++)
                {
                    var skin = SkinOf(set, was[i]);
                    if (skin == null) continue;
                    if (i < mesh.subMeshCount) skin.draws.Add(new SoakDraw { mesh = mesh, sub = i, toMetres = toMetres, cuts = cuts, cutCount = n });
                    now ??= (Material[])was.Clone();
                    now[i] = skin.now;
                }
                if (now == null) continue;
                set.worn.Add((r, was, now));
            }
            if (set.skins.Count == 0) return null;
            if (!s_soakSaid)
            {
                s_soakSaid = true;
                string what = "";
                foreach (var s in set.skins) what += $" {s.was.name}({(s.baseMap != null ? s.baseMap.width : 0)}->{s.map.width}, {s.draws.Count} parts)";
                Debug.Log($"[LR2] SOAK: {set.worn.Count} renderers,{what}");
            }
            s_soaks.Add(set);
            double put = clock.Elapsed.TotalMilliseconds;
            Bake(set, set.stab ? s_stabGrow[0] : s_soakGrow[0]);
            set.step = 1;
            double baked = clock.Elapsed.TotalMilliseconds;
            set.Wear(true);
            if (s_soakTimes++ < 12) Debug.Log(FormattableString.Invariant($"[LR2] SOAK time: {put:0.0} ms to prepare, {baked - put:0.0} to draw, {clock.Elapsed.TotalMilliseconds - baked:0.0} to wear"));
            return set;
        }

        private static SoakSkin SkinOf(SoakSet set, Material m)
        {
            if (m == null || !m.HasProperty(BaseMapId) || m.renderQueue >= 2600) return null;    // goggles and other glass stay
            for (int i = 0; i < set.skins.Count; i++) if (set.skins[i].was == m) return set.skins[i];
            if (set.skins.Count >= MaxSoakSkins) return null;
            var map = m.GetTexture(BaseMapId);
            int size = map == null ? 256 : Mathf.Clamp(Mathf.Max(map.width, map.height) / 2, 256, 1024);
            var rt = SpareMap(size, map != null ? map.wrapMode : TextureWrapMode.Repeat) ?? new RenderTexture(size, size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
            {
                name = "LR2 soaked cloth", useMipMap = true, autoGenerateMips = false, anisoLevel = 4, filterMode = FilterMode.Trilinear,
                wrapMode = map != null ? map.wrapMode : TextureWrapMode.Repeat, hideFlags = HideFlags.HideAndDontSave
            };
            if (!rt.IsCreated()) rt.Create();
            var now = new Material(m) { name = m.name + " soaked", hideFlags = HideFlags.HideAndDontSave };
            now.SetTexture(BaseMapId, rt);
            // wet with blood it shines a little; dry earth in it keeps that down
            if (now.HasProperty(RemapMinSoakId)) now.SetFloat(RemapMinSoakId, Mathf.Max(now.GetFloat(RemapMinSoakId), 0.24f));
            if (now.HasProperty(RemapMaxSoakId)) now.SetFloat(RemapMaxSoakId, Mathf.Max(now.GetFloat(RemapMaxSoakId), 0.62f));
            if (now.HasProperty(SmoothSoakId)) now.SetFloat(SmoothSoakId, Mathf.Max(now.GetFloat(SmoothSoakId), 0.42f));
            var skin = new SoakSkin { was = m, now = now, baseMap = map, map = rt };
            set.skins.Add(skin);
            return skin;
        }

        private static readonly List<(RenderTexture map, float free)> s_spareMaps = new List<(RenderTexture, float)>(24);
        private static RenderTexture SpareMap(int size, TextureWrapMode wrap)
        {
            for (int i = 0; i < s_spareMaps.Count; i++)
            {
                var (map, free) = s_spareMaps[i];
                if (map == null) { s_spareMaps.RemoveAt(i--); continue; }
                if (map.width != size || Time.time < free) continue;
                s_spareMaps.RemoveAt(i);
                map.wrapMode = wrap;
                return map;
            }
            return null;
        }

        /// <summary>At the start of a map: the shader, the measures of this soldier's meshes and a few pictures are ready before the first death.</summary>
        private static void WarmSoak(SkinnedMeshRenderer smr)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || SoakMaterial() == null) return;
            BindScale(smr, out _, out _, out _);
            for (int have = s_spareMaps.Count + s_soaks.Count * 2; have < 4; have++)
            {
                var set = new SoakSet { seed = have };
                foreach (var m in smr.sharedMaterials) if (SkinOf(set, m) != null) break;
                if (set.skins.Count == 0) return;
                Bake(set, 1f);
                set.Release();
            }
        }

        /// <summary>How many metres one unit of the mesh is, from the longest pair of a bone and its parent, in the resting shape and in the world.</summary>
        private static bool BindScale(SkinnedMeshRenderer smr, out float metres, out Transform[] bones, out Matrix4x4[] binds)
        {
            bones = smr.bones;
            if (s_binds.TryGetValue(smr.sharedMesh, out var known) && known.binds.Length == bones.Length) { metres = known.metres; binds = known.binds; return metres > 0f; }
            bool good = MeasureBind(smr, out metres, bones, out binds);
            s_binds[smr.sharedMesh] = (good ? metres : 0f, binds ?? Array.Empty<Matrix4x4>());
            return good;
        }

        private static readonly Dictionary<Mesh, (float metres, Matrix4x4[] binds)> s_binds = new Dictionary<Mesh, (float, Matrix4x4[])>(16);

        private static bool MeasureBind(SkinnedMeshRenderer smr, out float metres, Transform[] bones, out Matrix4x4[] binds)
        {
            metres = 1f; binds = smr.sharedMesh.bindposes;
            if (bones == null || binds == null || bones.Length == 0 || bones.Length != binds.Length) return false;
            float best = 0f;
            for (int i = 0; i < bones.Length; i++)
            {
                if (bones[i] == null || bones[i].parent == null) continue;
                int up = Array.IndexOf(bones, bones[i].parent);
                if (up < 0) continue;
                float world = Vector3.Distance(bones[i].position, bones[up].position);
                if (world <= best) continue;
                float rest = Vector3.Distance(binds[i].inverse.MultiplyPoint3x4(Vector3.zero), binds[up].inverse.MultiplyPoint3x4(Vector3.zero));
                if (rest < 1e-6f) continue;
                best = world; metres = world / rest;
            }
            return best > 0f;
        }

        private static void Bake(SoakSet set, float grow)
        {
            var mat = SoakMaterial();
            if (mat == null) return;
            var cmd = CommandBufferPool.Get("LR2 soak cloth");
            cmd.SetGlobalFloat(SoakGrowId, grow);
            cmd.SetGlobalFloat(SoakSeedId, set.seed);
            cmd.SetGlobalVector("_SoakThin", s_soakThin); cmd.SetGlobalVector("_SoakThick", s_soakThick); cmd.SetGlobalVector("_SoakMix", set.stab ? s_stabMix : s_soakMix);
            foreach (var s in set.skins)
            {
                if (s.map == null) continue;
                cmd.SetRenderTarget(s.map, 0);
                cmd.SetGlobalTexture(SoakBaseId, s.baseMap != null ? s.baseMap : Texture2D.whiteTexture);
                cmd.DrawProcedural(Matrix4x4.identity, mat, 0, MeshTopology.Triangles, 3);
                foreach (var d in s.draws)
                {
                    if (d.mesh == null) continue;
                    cmd.SetGlobalMatrix(SoakToMetresId, d.toMetres);
                    cmd.SetGlobalVectorArray(SoakCutsId, d.cuts);
                    cmd.SetGlobalFloat(SoakCountId, d.cutCount);
                    cmd.DrawMesh(d.mesh, Matrix4x4.identity, mat, d.sub, 1);
                }
                cmd.GenerateMips(s.map);
            }
            Graphics.ExecuteCommandBuffer(cmd);
            CommandBufferPool.Release(cmd);
        }

        private static void TickSoaks(float now)
        {
            for (int i = 0; i < s_soaks.Count; i++)
            {
                var s = s_soaks[i];
                if (s.step >= s_soakAt.Length || now < s.since + s_soakAt[s.step]) continue;
                while (s.step + 1 < s_soakAt.Length && now >= s.since + s_soakAt[s.step + 1]) s.step++;
                { int g = s.step++; Bake(s, s.stab ? s_stabGrow[g] : s_soakGrow[g]); }
                return;     // one body a frame
            }
        }

        private static void ReleaseKillcamSoaks()
        {
            for (int i = s_soaks.Count - 1; i >= 0; i--) if (s_soaks[i].killcam) s_soaks[i].Release();
        }
    }
}
