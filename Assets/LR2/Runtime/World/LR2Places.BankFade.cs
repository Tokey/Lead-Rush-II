using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World
{
    public static partial class LR2Places
    {
        /// <summary>
        /// Where the spoil of a mound ends (B423). The skin used to stop in a line of cut triangles with flakes of it round it, dark on
        /// the pale floor. Now the floor itself is painted with the same earth, in the picture that mixes the layers of the terrain: full
        /// under the skin's edge, then thinning out over 0.3 to 1.5 m in tongues and specks over a faint stain. The mix is drawn at
        /// 5 to 8 cm a dot, and washes of single grains lie over both sides of the line. Only the copy of the terrain made by
        /// <see cref="CutSeaEnd"/> is painted, never the asset. <c>-lr2NoBankFade</c> keeps the cut edge.
        /// </summary>
        private sealed class BankFade
        {
            private const int Res = 2048;
            private Terrain _terrain;
            private TerrainData _data;
            private Vector3 _o, _size;
            private Color _shade;
            private int _litter;
            private readonly byte[] _skin = new byte[Res * Res];
            private readonly List<(Vector3 at, Vector3 away)> _rim = new List<(Vector3, Vector3)>(1024);

            public static BankFade For(Terrain terrain, Color shade)
            {
                var data = terrain.terrainData;
                var layers = data.terrainLayers;
                if (!data.name.EndsWith("(sea end)", System.StringComparison.Ordinal) || layers.Length != 3 || data.alphamapResolution >= Res) return null;
                var f = new BankFade { _terrain = terrain, _data = data, _o = terrain.transform.position, _size = data.size, _shade = shade };
                for (int k = 0; k < layers.Length; k++) if (layers[k].name == "TL_ForestFloor") f._litter = k;
                return f;
            }

            /// <summary>Notes where one square of the skin stands over the floor, and where it goes under.</summary>
            public void Cell(List<Vector3> v, int first, float[] up, int n)
            {
                int over = 0, all = (n + 1) * (n + 1);
                float best = 1f;
                Vector3 rim = default, on = default, off = default;
                for (int e = 0; e < all; e++)
                {
                    var p = v[first + e];
                    if (Mathf.Abs(up[e]) < best) { best = Mathf.Abs(up[e]); rim = p; }
                    if (up[e] < 0f) { off += p; continue; }
                    over++;
                    on += p;
                    int x = Mathf.RoundToInt((p.x - _o.x) / _size.x * (Res - 1)), z = Mathf.RoundToInt((p.z - _o.z) / _size.z * (Res - 1));
                    if (x >= 0 && z >= 0 && x < Res && z < Res) _skin[z * Res + x] = 1;
                }
                if (over > 0 && over < all) _rim.Add((rim, Vector3.ProjectOnPlane(off / (all - over) - on / over, Vector3.up).normalized));
            }

            public void Work(Scene_ map)
            {
                int was = _data.alphamapResolution, kinds = _data.alphamapLayers;
                var old = _data.GetAlphamaps(0, 0, was, was);
                var task = Task.Run(() => Mix(old, was, kinds));
                void Wait()
                {
                    if (!task.IsCompleted) { map.later.Add(Wait); return; }
                    if (task.IsFaulted) { Debug.LogWarning("[LR2] Places, bank fade: " + task.Exception); return; }
                    Paint(map, task.Result, map.Gravel != null && map.Gravel.HasProperty("_MaskMap") ? map.Gravel.GetTexture("_MaskMap") as Texture2D : null);
                }
                map.later.Add(Wait);
                // not from the map's soil stain: whatever picture its copies are given, the player draws the stain itself, pale and speckled
                var lib = LR2.FX.LR2FxLibrary.Instance;
                var source = lib != null ? lib.blastCrater : null;
                if (source == null) return;
                // the washes: pictures first, then the places, a few at a time
                var mats = new Material[3];
                for (int k = 0; k < mats.Length; k++)
                {
                    int at = k;
                    map.later.Add(() =>
                    {
                        var picture = s_patches[9 + at];
                        if (picture == null)
                        {
                            // a tenth of a second each if drawn here
                            var layer = _data.terrainLayers[_litter];
                            Color tint = layer.diffuseRemapMax;
                            tint *= _shade;
                            int seed = 40 + at * 13;
                            var t = PatchPicture(layer, 2.6f, seed);
                            var px = t.GetPixels32();
                            picture = t;
                            map.owned.Add(t);        // goes with the map unless it gets finished
                            var draw = Task.Run(() => PatchCover(px, tint, seed, true));
                            void Hand()
                            {
                                if (!draw.IsCompleted) { map.later.Add(Hand); return; }
                                if (!draw.IsFaulted) t.SetPixels32(px); else t.SetPixels32(new Color32[px.Length]);
                                t.Apply(true, true);
                                // kept for later maps only now: an unload before this left the unmasked picture behind for good
                                s_patches[9 + at] = t;
                                map.owned.Remove(t);
                            }
                            map.later.Add(Hand);
                        }
                        var m = new Material(source) { name = "LR2 places earth wash", hideFlags = HideFlags.DontSave, enableInstancing = true };
                        // colour only: shine and relief stay those of the ground under it, dry and wet
                        m.SetFloat("_DecalMaskMapBlueScale", 0f);
                        m.SetFloat("_MaskBlendSrc", 1f);
                        m.SetFloat("_NormalBlendSrc", 1f);
                        m.SetTexture("_BaseColorMap", picture);
                        m.SetColor("_BaseColor", LR2.Core.LR2RunFlags.HasFlag("-lr2BankFadeShow") ? Color.cyan : Color.white);
                        if (m.HasProperty("_NormalMap")) m.SetTexture("_NormalMap", null);
                        map.owned.Add(m);
                        mats[at] = m;
                    });
                }
                map.later.Add(() =>
                {
                    _terrain.renderingLayerMask |= PatchLayer;
                    var rnd = new System.Random(WallBreach.StableHash(map.name + " wash"));
                    float R(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
                    // over the line itself, and smaller ones further out: there the last grains lie
                    var kept = new List<(Vector3 at, float across)>(1024);
                    for (int ring = 0; ring < 2; ring++)
                    {
                        int first = kept.Count;
                        float apart = ring == 0 ? 0.62f : 0.7f;
                        foreach (var (at, away) in _rim)
                        {
                            var p = at + away * (ring == 0 ? 0f : R(0.45f, 1.05f));
                            bool free = true;
                            for (int i = kept.Count - 1; i >= first && free; i--) free = (kept[i].at - p).sqrMagnitude > apart * apart;
                            if (free) kept.Add((p, ring == 0 ? R(1.1f, 2.5f) : R(0.8f, 1.7f)));
                        }
                    }
                    if (LR2.Core.LR2RunFlags.HasFlag("-lr2BankFadeShow"))
                        foreach (var (at, away) in _rim) Debug.Log($"RIM {at.x:F2} {at.y:F2} {at.z:F2} {away.x:F2} {away.z:F2}");
                    const int Some = 90;
                    for (int from = 0; from < kept.Count; from += Some)
                    {
                        int a = from, b = Mathf.Min(kept.Count, from + Some);
                        map.later.Add(() =>
                        {
                            for (int i = a; i < b; i++)
                            {
                                var p = kept[i].at + new Vector3(R(-0.25f, 0.25f), 0f, R(-0.25f, 0.25f));
                                float u = (p.x - _o.x) / _size.x, w = (p.z - _o.z) / _size.z, across = kept[i].across;
                                p.y = _o.y + _data.GetInterpolatedHeight(u, w);
                                var n = _data.GetInterpolatedNormal(u, w);
                                var go = new GameObject("LR2 places patch");
                                go.SetActive(false);
                                go.transform.SetParent(map.home, false);
                                go.transform.SetPositionAndRotation(p, Quaternion.LookRotation(-n, Quaternion.AngleAxis(R(0f, 360f), n) * Vector3.Cross(n, Vector3.right)));
                                var dp = go.AddComponent<DecalProjector>();
                                dp.material = mats[rnd.Next(mats.Length)];
                                dp.size = new Vector3(across, across * R(0.6f, 1f), 0.4f);
                                dp.pivot = Vector3.zero;
                                dp.fadeFactor = 1f;
                                dp.drawDistance = 60f;
                                dp.decalLayerMask = (UnityEngine.Rendering.HighDefinition.RenderingLayerMask)PatchLayer;
                                go.SetActive(true);
                            }
                        });
                    }
                    map.log.Append($" {kept.Count} washes of earth along {_rim.Count} squares of edge;");
                });
            }

            private void Paint(Scene_ map, Color32[] mix, Texture2D mask)
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var had = _data.terrainLayers;
                var litter = had[_litter];
                // the skin's own tint: a material's is given in sRGB, a layer's is linear
                Color tint = litter.diffuseRemapMax;
                tint = new Color(tint.r * _shade.r, tint.g * _shade.g, tint.b * _shade.b, 1f).linear;
                if (LR2.Core.LR2RunFlags.HasFlag("-lr2BankFadeShow")) tint = Color.magenta;      // for the check: where the paint is
                var earth = new TerrainLayer
                {
                    name = "LR2 spoil", hideFlags = HideFlags.DontSave, diffuseTexture = litter.diffuseTexture, normalMapTexture = litter.normalMapTexture, normalScale = 1.5f,
                    tileSize = litter.tileSize, tileOffset = new Vector2(_o.x, _o.z), smoothness = 0.08f, metallic = 0f, diffuseRemapMax = new Vector4(tint.r, tint.g, tint.b, 1f),
                };
                // from the alpha of the picture (the default) it would be a mirror
                earth.smoothnessSource = TerrainLayerSmoothnessSource.ConstantOnly;
                // the skin's hollows and its dull shine come from a mask picture: the same one here
                if (mask != null)
                {
                    earth.maskMapTexture = mask;
                    earth.maskMapRemapMin = new Vector4(0f, 0.08f, 0f, 0f);
                    earth.maskMapRemapMax = new Vector4(0f, 1f, 1f, 0.16f);
                }
                map.owned.Add(earth);
                var layers = new TerrainLayer[4];
                for (int k = 0; k < 4; k++) layers[k] = k < had.Length ? had[k] : earth;
                _data.alphamapResolution = Res;
                _data.terrainLayers = layers;
                var t = new Texture2D(Res, Res, TextureFormat.RGBA32, false, true) { hideFlags = HideFlags.DontSave };
                t.SetPixelData(mix, 0);
                t.Apply(false, true);
                var rt = RenderTexture.GetTemporary(Res, Res, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
                var before = RenderTexture.active;
                Graphics.Blit(t, rt);
                RenderTexture.active = rt;
                _data.CopyActiveRenderTextureToTexture(TerrainData.AlphamapTextureName, 0, new RectInt(0, 0, Res, Res), Vector2Int.zero, true);
                RenderTexture.active = before;
                RenderTexture.ReleaseTemporary(rt);
                Object.Destroy(t);
                WeatherSystem.AddWetLayer(earth);
                map.log.Append($" earth painted round the mounds ({clock.Elapsed.TotalMilliseconds:F0} ms, {had.Length} layers before);");
            }

            private static float Noise(float x, float z) => Mathf.PerlinNoise(x + 100f, z + 100f);

            /// <summary>Off the main thread: the old mix drawn finer, and the earth by the distance to the skin.</summary>
            private Color32[] Mix(float[,,] old, int was, int kinds)
            {
                float dx = _size.x / (Res - 1), dz = _size.z / (Res - 1), dd = Mathf.Sqrt(dx * dx + dz * dz);
                const float Far = 9f, Most = 1.5f;
                var d = new float[Res * Res];
                for (int i = 0; i < d.Length; i++) d[i] = _skin[i] != 0 ? 0f : Far;
                for (int z = 1; z < Res; z++)
                    for (int x = 1; x < Res - 1; x++)
                    {
                        int i = z * Res + x;
                        d[i] = Mathf.Min(Mathf.Min(d[i], d[i - 1] + dx), Mathf.Min(d[i - Res] + dz, Mathf.Min(d[i - Res - 1], d[i - Res + 1]) + dd));
                    }
                for (int z = Res - 2; z >= 0; z--)
                    for (int x = Res - 2; x > 0; x--)
                    {
                        int i = z * Res + x;
                        d[i] = Mathf.Min(Mathf.Min(d[i], d[i + 1] + dx), Mathf.Min(d[i + Res] + dz, Mathf.Min(d[i + Res - 1], d[i + Res + 1]) + dd));
                    }
                var mix = new Color32[Res * Res];
                float k = (was - 1f) / (Res - 1f);
                Parallel.For(0, Res, new ParallelOptions { MaxDegreeOfParallelism = 3 }, z =>
                {
                    float fz = z * k;
                    int z0 = Mathf.Min(was - 2, (int)fz);
                    fz -= z0;
                    var c = new float[4];
                    for (int x = 0; x < Res; x++)
                    {
                        float fx = x * k;
                        int x0 = Mathf.Min(was - 2, (int)fx);
                        fx -= x0;
                        float earth = 0f, far = d[z * Res + x];
                        if (far < 0.09f) earth = 1f;
                        else if (far < Most)
                        {
                            float wx = x * dx, wz = z * dz;
                            // how far it was washed out here, then the specks in it
                            float reach = Mathf.Lerp(0.35f, Most, Mathf.Clamp01((Noise(wx * 0.55f, wz * 0.55f) - 0.25f) * 2f));
                            float t = Mathf.Clamp01(1f - (far - 0.09f) / reach);
                            float n = Noise(wx * 1.9f, wz * 1.9f) * 0.34f + Noise(wx * 4.7f, wz * 4.7f + 7f) * 0.3f + Noise(wx * 8.7f + 3f, wz * 8.7f) * 0.36f;
                            float cover = Mathf.Clamp01((t * 1.35f - Mathf.Clamp01((n - 0.22f) * 1.8f)) * 3.6f + 0.12f);
                            earth = Mathf.Max(cover * cover * (3f - 2f * cover) * Mathf.Clamp01(t * 5f), t * t * 0.3f);
                        }
                        for (int l = 0; l < 4; l++)
                            c[l] = l < kinds ? (Mathf.Lerp(Mathf.Lerp(old[z0, x0, l], old[z0, x0 + 1, l], fx), Mathf.Lerp(old[z0 + 1, x0, l], old[z0 + 1, x0 + 1, l], fx), fz) * (1f - earth)) : 0f;
                        c[3] += earth;
                        mix[z * Res + x] = new Color32((byte)(c[0] * 255f + 0.5f), (byte)(c[1] * 255f + 0.5f), (byte)(c[2] * 255f + 0.5f), (byte)(c[3] * 255f + 0.5f));
                    }
                });
                return mix;
            }
        }
    }
}
