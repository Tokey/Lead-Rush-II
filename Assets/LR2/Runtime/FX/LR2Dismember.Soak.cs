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
        private const int MaxSoaks = 14, MaxSoakSkins = 20, MaxWounds = 14;      // 14 wounds: the shader's arrays
        private static readonly float[] s_soakAt = { 0f, 0.25f, 0.7f, 1.5f, 3f, 5f };
        private static readonly float[] s_soakGrow = { 0.45f, 0.6f, 0.74f, 0.86f, 0.95f, 1f };
        // wounds of blades and rounds: blood round the place only, the stain grows for some seconds and runs down a little
        private const float WoundGrowSeconds = 5f, WoundStep = 0.09f;
        private static readonly Vector4 s_woundMix = new Vector4(-1f, 0f, 0f, 0f), s_woundEdge = new Vector4(11f, 38f, 1.2f, 0.6f), s_woundSpray = new Vector4(2.1f, 0.72f, 74f, 0.82f);
        private static readonly Color s_woundDry = new Color(0.024f, 0.0040f, 0.0022f);    // redder than the browns of the camouflage
        // the own sleeve is seen dim and close, on a green-brown cloth: fresh blood a shade brighter there
        private static readonly Vector4 s_ownThin = new Vector4(0.046f, 0.0036f, 0.0030f), s_ownThick = new Vector4(0.016f, 0.0013f, 0.0011f);
        private static readonly Vector4[] s_woundNow = new Vector4[14];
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

        /// <summary>One wound that bleeds into the cloth. The place is kept in the bone's own frame, so it stays where it is however the
        /// body moves.</summary>
        private sealed class Wound
        {
            public Transform bone;
            public Vector3 local;
            public float reach, from, run, runFrom, born;    // the stain grows from "from" to "reach" (metres) after "born"
            public float first;                     // when it was made (born starts again with every new hit in the place)
            public Wound of;                        // the replay's copy: whose it is
            public float healed, healthAt;          // 0 fresh .. 1 dried and shrunk; health (0..1) right after it
            public int hits = 1;
            public int side = -1;                   // a limb wound: 0 left, 1 right; it soaks that side's half of the uniform only
            public float cap = MostReach;           // as big as the part it sits on takes
            public float at;                        // the replay's copy: the time of the hit it shows
            public List<(float t, float from, float reach, float runFrom, float run, int hits)> past;     // after every hit, for the replay
        }

        private struct SoakDraw { public int side; public Vector4 down; public SkinnedMeshRenderer skin; public Transform rigid; public Transform[] bones; public Matrix4x4[] binds; public float metres; public Mesh mesh; public int sub; public Matrix4x4 toMetres; public Vector4[] cuts; public int cutCount; }
        private sealed class SoakSkin { public int side; public Material was, now; public Texture baseMap; public RenderTexture map; public readonly List<SoakDraw> draws = new List<SoakDraw>(4); }

        private sealed class SoakSet
        {
            public bool stab;           // wounds mode: blood round the wounds only (rounds, blades, splinters)
            public bool living;         // a living man's set: it is baked by TickWounds and keeps the cloth as matt as it was
            public bool own;            // the local player's own body
            public List<Wound> wounds;  // of a living man: the list of his SoldierWounds
            public int version, placed = -1, cap = 1024;
            public float nextBake;
            public readonly List<SoakSkin> skins = new List<SoakSkin>(MaxSoakSkins);
            public readonly List<(Renderer r, Material[] was, Material[] now, Mesh wasMesh, Mesh nowMesh)> worn = new List<(Renderer, Material[], Material[], Mesh, Mesh)>(16);
            public float since, seed;
            public int step;
            public bool killcam;
            public Transform root;

            public void Wear(bool soaked)
            {
                // the parted mesh has other material slots: the rain's blocks on them are taken off and set again
                if (worn.Count > 0 && worn[0].r != null) LR2.World.LR2SoldierWet.Recollect(worn[0].r);
                for (int i = 0; i < worn.Count; i++)
                {
                    var (r, was, now, wasMesh, nowMesh) = worn[i];
                    if (r == null) continue;
                    if (nowMesh != null && r is SkinnedMeshRenderer smr) smr.sharedMesh = soaked ? nowMesh : wasMesh;
                    r.sharedMaterials = soaked ? now : was;
                }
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

        /// <summary>His clothes are the soaked copies now: whoever dresses him anew would wash them.</summary>
        public static bool IsSoaked(SoldierController soldier) =>
            soldier != null && soldier.TryGetComponent<SoldierDismemberState>(out var state) && state.soak != null;

        /// <summary>B444: a stab: the clothes soak from the place of <paramref name="wound"/> (a bone of the body that is seen).</summary>
        public static void SoakWound(SoldierController soldier, Transform wound, Vector3 at, float reach, uint seed)
        {
            if (soldier == null || wound == null || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            var w = WoundsOf(soldier);
            if (w == null) return;
            w.seed = seed;
            w.Add(new Wound { bone = wound, local = wound.InverseTransformPoint(at), reach = reach, from = reach * 0.22f, run = reach * 0.9f, born = Time.time,
                              healthAt = soldier.Health != null ? soldier.Health.Normalized : 0f }, merge: false);
        }

        /// <summary>The same on the body of the replay.</summary>
        internal static void SoakKillcamWound(Transform root, Transform wound, Vector3 at, float reach, uint seed)
        {
            if (root == null || wound == null) return;
            var w = new Wound { bone = wound, local = wound.InverseTransformPoint(at), reach = reach, from = reach * 0.22f, run = reach * 0.9f, born = Time.time };
            var set = KillcamWoundSet(root);
            if (set != null) { AddTo(set, w); return; }
            var rig = BuildRig(root);
            if (rig.hips == null) return;
            EnsureRunner();
            SoakBody(root, rig, 0, seed, killcam: true, new List<Wound>(MaxWounds) { w });
        }

        private static SoakSet KillcamWoundSet(Transform root)
        {
            for (int i = 0; i < s_soaks.Count; i++)
                if (s_soaks[i].killcam && s_soaks[i].stab && s_soaks[i].root == root) return s_soaks[i];
            return null;
        }

        private static void AddTo(SoakSet set, Wound w)
        {
            if (set.wounds.Count >= MaxWounds) set.wounds.RemoveAt(0);
            set.wounds.Add(w);
            set.version++;
            set.nextBake = 0f;
        }

        /// <summary>No room for one more soaked body: a living man far off gives up his copy first (he gets it again when he comes near),
        /// then the oldest of all.</summary>
        private static void MakeSoakRoom()
        {
            while (s_soaks.Count >= MaxSoaks)
            {
                var cam = Camera.main;
                SoakSet away = null; float far = -1f;
                for (int i = 0; i < s_soaks.Count && cam != null; i++)
                {
                    var s = s_soaks[i];
                    if (!s.living || s.root == null) continue;
                    float d = (s.root.position - cam.transform.position).sqrMagnitude;
                    if (d > far) { far = d; away = s; }
                }
                (away ?? s_soaks[0]).Release();
            }
        }

        /// <summary>Puts the soaked copies on everything <paramref name="root"/> wears. Call before bones are hidden and pieces are made.</summary>
        private static SoakSet SoakBody(Transform root, BoneRig rig, ushort mask, uint seed, bool killcam, List<Wound> wounds = null, bool living = false, int cap = 1024)
        {
            if (ReducedBlood || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || SoakMaterial() == null) return null;
            // the drenched picture of a torn body takes over the stains of its replay copy
            for (int i = s_soaks.Count - 1; killcam && mask != 0 && i >= 0; i--) if (s_soaks[i].killcam && s_soaks[i].root == root) s_soaks[i].Release();
            MakeSoakRoom();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var set = new SoakSet { since = Time.time, seed = seed % 977, killcam = killcam, stab = wounds != null, root = root, wounds = wounds, living = living, cap = cap };

            var cutBones = new List<Transform>(8);
            for (int s = 0; s < CutSiteCount; s++)
                if (HasCut(mask, (CutSite)s)) { var b = rig.Get(Specs[s].segA); if (b != null) cutBones.Add(b); }
            if ((mask & MaskHeadBurst) != 0 && rig.head != null) cutBones.Add(rig.head);
            if (cutBones.Count == 0 && wounds == null) return null;

            var all = new List<Renderer>(32);
            root.GetComponentsInChildren(false, all);
            foreach (var r in all)
            {
                if (r == null || (!r.enabled && !LR2.World.KillcamDirector.HidesLive(r)) || r.name.StartsWith("Mark ", StringComparison.Ordinal)) continue;
                if (r.GetComponentInParent<LR2.Weapons.LR2Item>(true) != null) continue;
                Mesh mesh; Matrix4x4 toMetres; Vector4 down = Vector3.down; var cuts = new Vector4[s_soakCuts.Length]; int n = 0;
                Transform[] skinBones = null; Matrix4x4[] skinBinds = null; Transform rigid = null;
                if (r is SkinnedMeshRenderer smr)
                {
                    mesh = smr.sharedMesh;
                    if (mesh == null) continue;
                    if (!BindScale(smr, out float metres, out var bones, out var binds)) continue;
                    skinBones = bones; skinBinds = binds;
                    toMetres = Matrix4x4.Scale(Vector3.one * metres);
                    if (set.stab) down = RestDown(rig, bones, binds);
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
                    rigid = r.transform;
                    toMetres = r.transform.localToWorldMatrix;
                    foreach (var c in cutBones) if (n < cuts.Length) { Vector3 p = c.position; cuts[n++] = new Vector4(p.x, p.y, p.z, 0.03f); }
                }
                else continue;

                var was = r.sharedMaterials;
                Material[] now = null;
                // left and right share places in the uniform's picture: for single wounds each side gets its own picture
                Mesh sides = set.stab && r is SkinnedMeshRenderer && was.Length == mesh.subMeshCount ? SidesOf((SkinnedMeshRenderer)r) : null;
                int parts = sides != null ? 2 : 1;
                for (int i = 0; i < was.Length; i++)
                {
                    for (int side = 0; side < parts; side++)
                    {
                        // blood hardly ever reaches the face mask: one small picture for both its halves
                        bool face = set.living && IsFaceMask(was[i]);
                        var skin = SkinOf(set, was[i], face ? 0 : side, face ? 512 : set.cap);
                        if (skin == null) continue;
                        int sub = i * parts + side;
                        if (side > 0) cuts = (Vector4[])cuts.Clone();
                        if (i < mesh.subMeshCount) skin.draws.Add(new SoakDraw { side = sides != null && !face ? side : -1, mesh = sides != null ? sides : mesh, sub = sub, toMetres = toMetres, cuts = cuts, cutCount = n, down = down, skin = r as SkinnedMeshRenderer, rigid = rigid, bones = skinBones, binds = skinBinds, metres = r is SkinnedMeshRenderer ? toMetres.m00 : 1f });
                        if (now == null)
                        {
                            now = new Material[was.Length * parts];
                            for (int m = 0; m < now.Length; m++) now[m] = was[m / parts];
                        }
                        now[sub] = skin.now;
                    }
                }
                if (now == null) continue;
                set.worn.Add((r, was, now, sides != null ? mesh : null, sides));
            }
            if (set.skins.Count == 0) return null;
            // the head wears the uniform's picture too, and where the two share a place in it the last one drawn wins: the body, where
            // the wounds mostly are, is drawn last (seen: a hit in the arm left no mark, the clean head was drawn over it)
            foreach (var s in set.skins) s.draws.Sort((a, b) => a.mesh.bounds.size.sqrMagnitude.CompareTo(b.mesh.bounds.size.sqrMagnitude));
            if (!s_soakSaid)
            {
                s_soakSaid = true;
                string what = "";
                foreach (var s in set.skins) what += $" {s.was.name}({(s.baseMap != null ? s.baseMap.width : 0)}->{s.map.width}, {s.draws.Count} parts)";
                Debug.Log($"[LR2] SOAK: {set.worn.Count} renderers,{what}");
            }
            s_soaks.Add(set);
            double put = clock.Elapsed.TotalMilliseconds;
            Bake(set, set.stab ? 1f : s_soakGrow[0]);
            set.step = 1;
            double baked = clock.Elapsed.TotalMilliseconds;
            set.Wear(true);
            if (s_soakTimes++ < 12) Debug.Log(FormattableString.Invariant($"[LR2] SOAK time: {put:0.0} ms to prepare, {baked - put:0.0} to draw, {clock.Elapsed.TotalMilliseconds - baked:0.0} to wear"));
            return set;
        }

        /// <summary>Down in the resting shape of a mesh: from the head to the hips.</summary>
        private static Vector4 RestDown(BoneRig rig, Transform[] bones, Matrix4x4[] binds)
        {
            int Known(Transform b) { int at = -1; for (var up = b; up != null && at < 0; up = up.parent) at = Array.IndexOf(bones, up); return at; }
            int h = Known(rig.hips), n = Known(rig.head);
            if (h < 0 || n < 0 || h == n) return Vector3.down;
            Vector3 d = binds[h].inverse.MultiplyPoint3x4(Vector3.zero) - binds[n].inverse.MultiplyPoint3x4(Vector3.zero);
            return d.magnitude > 1e-6f ? (Vector4)(d / d.magnitude) : (Vector4)Vector3.down;
        }

        /// <summary>The places of the wounds, taken over into the resting shape of every mesh.</summary>
        private static void PlaceWounds(SoakSet set)
        {
            set.placed = set.version;
            var root = set.root;
            for (int k = 0; k < set.wounds.Count; k++)
            {
                var w = set.wounds[k];
                Vector3 at = w.bone != null ? w.bone.TransformPoint(w.local) : Vector3.zero;
                for (int i = 0; i < set.skins.Count; i++)
                {
                    var draws = set.skins[i].draws;
                    for (int j = 0; j < draws.Count; j++)
                    {
                        var d = draws[j];
                        Vector3 p = new Vector3(99f, 99f, 99f);
                        if (w.bone != null && d.bones != null)
                        {
                            int b = -1;
                            for (var up = w.bone; up != null && b < 0 && up != root.parent; up = up.parent) b = Array.IndexOf(d.bones, up);
                            if (b >= 0) p = d.binds[b].inverse.MultiplyPoint3x4(d.bones[b].InverseTransformPoint(at)) * d.metres;
                        }
                        else if (w.bone != null && d.rigid != null) p = d.toMetres.MultiplyPoint3x4(d.rigid.InverseTransformPoint(at));
                        // the other half of the uniform: a leg or arm wound does not reach across to the unhurt one
                        if (w.side >= 0 && d.side >= 0 && d.side != w.side) p = new Vector3(99f, 99f, 99f);
                        d.cuts[k] = new Vector4(p.x, p.y, p.z, 0f);
                    }
                }
            }
        }

        private static float Grown(Wound w) => 1f - Mathf.Exp(-(Time.time - w.born + 0.05f) * 1.1f);
        // healed: about three quarters of the size and nine tenths of the strength are left, dried dark (less could not be seen in the camouflage)
        private static float RadiusNow(Wound w) => Mathf.Lerp(w.from, w.reach, Grown(w)) * Mathf.Lerp(1f, 0.76f, w.healed);
        private static bool Growing(SoakSet s, float now) { for (int i = 0; i < s.wounds.Count; i++) if (now - s.wounds[i].born < WoundGrowSeconds) return true; return false; }
        private static void WoundsNow(SoakSet set)
        {
            for (int k = 0; k < set.wounds.Count; k++)
            {
                var w = set.wounds[k];
                s_woundNow[k] = new Vector4(Mathf.Lerp(1f, 0.92f, w.healed), w.healed, Mathf.Lerp(w.runFrom, w.run, Grown(w)), 0f);
            }
        }

        private static bool IsFaceMask(Material m) => m != null && m.name.IndexOf("FaceMask", StringComparison.OrdinalIgnoreCase) >= 0;

        private static SoakSkin SkinOf(SoakSet set, Material m, int side = 0, int cap = 1024)
        {
            if (m == null || !m.HasProperty(BaseMapId) || m.renderQueue >= 2600) return null;    // goggles and other glass stay
            for (int i = 0; i < set.skins.Count; i++) if (set.skins[i].was == m && set.skins[i].side == side) return set.skins[i];
            if (set.skins.Count >= MaxSoakSkins) return null;
            var map = m.GetTexture(BaseMapId);
            int size = map == null ? 256 : Mathf.Clamp(Mathf.Max(map.width, map.height) / 2, 256, Mathf.Min(cap, set.cap));
            var rt = SpareMap(size, map != null ? map.wrapMode : TextureWrapMode.Repeat) ?? new RenderTexture(size, size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
            {
                name = "LR2 soaked cloth", useMipMap = true, autoGenerateMips = false, anisoLevel = 4, filterMode = FilterMode.Trilinear,
                wrapMode = map != null ? map.wrapMode : TextureWrapMode.Repeat, hideFlags = HideFlags.HideAndDontSave
            };
            if (!rt.IsCreated()) rt.Create();
            var now = new Material(m) { name = m.name + " soaked", hideFlags = HideFlags.HideAndDontSave };
            now.SetTexture(BaseMapId, rt);
            // wet with blood it shines a little; dry earth in it keeps that down. A living man with a few stains is not shiny all over
            if (set.living) { }
            else if (now.HasProperty(RemapMinSoakId)) now.SetFloat(RemapMinSoakId, Mathf.Max(now.GetFloat(RemapMinSoakId), 0.24f));
            if (!set.living && now.HasProperty(RemapMaxSoakId)) now.SetFloat(RemapMaxSoakId, Mathf.Max(now.GetFloat(RemapMaxSoakId), 0.62f));
            if (!set.living && now.HasProperty(SmoothSoakId)) now.SetFloat(SmoothSoakId, Mathf.Max(now.GetFloat(SmoothSoakId), 0.42f));
            var skin = new SoakSkin { side = side, was = m, now = now, baseMap = map, map = rt };
            set.skins.Add(skin);
            return skin;
        }

        private static readonly List<(RenderTexture map, float free)> s_spareMaps = new List<(RenderTexture, float)>(24);
        private const int MostSpare = 8;
        private static RenderTexture SpareMap(int size, TextureWrapMode wrap)
        {
            for (int i = 0; i < s_spareMaps.Count; i++)
            {
                var (map, free) = s_spareMaps[i];
                if (map == null) { s_spareMaps.RemoveAt(i--); continue; }
                // more lie spare than any fight needs: the memory goes back
                if (i >= MostSpare && Time.time >= free) { s_spareMaps.RemoveAt(i--); UnityEngine.Object.Destroy(map); continue; }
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
            // the split mesh and one posed copy are made at load, not at the first hit of a fight
            if (WoundStains) { SidesOf(smr); WarmPose(smr); }
            var parted = WoundStains ? SidesOf(smr) : null;
            for (int have = s_spareMaps.Count + s_soaks.Count * 2; have < 4 || parted != null; have++)
            {
                var set = new SoakSet { seed = have, stab = parted != null, wounds = parted != null ? new List<Wound>() : null };
                foreach (var m in smr.sharedMaterials) if (SkinOf(set, m) != null) break;
                if (set.skins.Count == 0) return;
                // one draw of the parted mesh as well: the pass on the body is built at load, not at the first wound of a map
                if (parted != null) set.skins[0].draws.Add(new SoakDraw { mesh = parted, sub = 0, toMetres = Matrix4x4.identity, cuts = new Vector4[s_soakCuts.Length], down = Vector3.down });
                Bake(set, 1f);
                set.Release();
                parted = null;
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
            if (set.stab && set.placed != set.version) PlaceWounds(set);
            var cmd = CommandBufferPool.Get("LR2 soak cloth");
            cmd.SetGlobalFloat(SoakGrowId, grow);
            cmd.SetGlobalFloat(SoakSeedId, set.seed);
            cmd.SetGlobalVector("_SoakThin", set.own ? s_ownThin : s_soakThin); cmd.SetGlobalVector("_SoakThick", set.own ? s_ownThick : s_soakThick); cmd.SetGlobalVector("_SoakMix", set.stab ? s_woundMix : s_soakMix);
            if (set.stab)
            {
                cmd.SetGlobalVector("_SoakEdge", s_woundEdge); cmd.SetGlobalVector("_SoakSpray", s_woundSpray); cmd.SetGlobalVector("_SoakDry", (Vector4)s_woundDry);
                WoundsNow(set);
                cmd.SetGlobalVectorArray("_SoakWounds", s_woundNow);
            }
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
                    if (set.stab) { for (int k = 0; k < set.wounds.Count; k++) d.cuts[k].w = RadiusNow(set.wounds[k]); cmd.SetGlobalVector("_SoakDown", d.down); }
                    cmd.SetGlobalVectorArray(SoakCutsId, d.cuts);
                    cmd.SetGlobalFloat(SoakCountId, set.stab ? set.wounds.Count : d.cutCount);
                    cmd.DrawMesh(d.mesh, Matrix4x4.identity, mat, d.sub, 1);
                }
                cmd.GenerateMips(s.map);
            }
            Graphics.ExecuteCommandBuffer(cmd);
            CommandBufferPool.Release(cmd);
        }

        private static bool TickSoaks(float now)
        {
            for (int i = 0; i < s_soaks.Count; i++)
            {
                var s = s_soaks[i];
                if (s.living) continue;
                if (s.stab)
                {
                    if (now < s.nextBake || !Growing(s, now)) continue;
                    s.nextBake = now + WoundStep; Bake(s, 1f);
                    return true;
                }
                if (s.step >= s_soakAt.Length || now < s.since + s_soakAt[s.step]) continue;
                while (s.step + 1 < s_soakAt.Length && now >= s.since + s_soakAt[s.step + 1]) s.step++;
                { int g = s.step++; Bake(s, s_soakGrow[g]); }
                return true;     // one body a frame
            }
            return false;
        }

        /// <summary>A map was left. Each soldier gave his pictures back when he was destroyed (Restore), but the spare ones belong to no scene:
        /// up to two for each of fourteen bodies stayed in the memory of the graphics card, through the menu and into the next match.</summary>
        private static void FreeSoaksOfTheGone()
        {
            float before = SoakMegabytes();
            int bodies = 0, maps = 0;
            for (int i = s_soaks.Count - 1; i >= 0; i--)
                if (s_soaks[i].root == null) { s_soaks[i].Release(); bodies++; }        // copies of a killcam that was cut off
            for (int i = s_spareMaps.Count - 1; i >= 4; i--)        // four are kept for the first wounds (WarmSoak makes as many)
            {
                if (s_spareMaps[i].map != null) UnityEngine.Object.Destroy(s_spareMaps[i].map);
                s_spareMaps.RemoveAt(i); maps++;
            }
            if (bodies + maps > 0) Debug.Log(FormattableString.Invariant($"[LR2] SOAK: map left, {maps} spare pictures let go ({bodies} bodies left over), {before:0} MB before, {SoakMegabytes():0} MB now"));
        }

        private static void ReleaseKillcamSoaks()
        {
            for (int i = s_soaks.Count - 1; i >= 0; i--) if (s_soaks[i].killcam) s_soaks[i].Release();
        }
    }
}
