using System.Collections;
using System.Collections.Generic;
using System.IO;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    /// <summary>
    /// B424 design spike, changes nothing in play: <c>-lr2TinSpike dir</c> (with <c>-lr2Look</c>; <c>-lr2TinMap</c>, <c>-lr2TinWall</c> part of the
    /// wall's path) draws one wall as a sheet with holes, a beam and a spot per hole, takes pictures from an own camera and quits. Not the
    /// feature: the method of <c>Logs/real1/v93/walls/SPEC.md</c> tried in the rough.
    /// </summary>
    internal sealed class LR2TinSpike : MonoBehaviour
    {
        private static bool s_started;

        internal static void Ensure()
        {
            if (s_started || !LR2RunFlags.HasFlag("-lr2TinSpike")) return;
            s_started = true;
            var go = new GameObject("[LR2 Tin Spike]");
            DontDestroyOnLoad(go);
            go.AddComponent<LR2TinSpike>();
        }

        private struct Hole { public Vector2 c; public float r, seed; }
        private readonly List<Hole> _holes = new List<Hole>();
        private readonly List<Vector3> _v = new List<Vector3>();
        private readonly List<int> _t = new List<int>();
        private Vector3 _origin, _along, _inward;

        private float Field(float u, float v)
        {
            float best = 1f;
            foreach (var h in _holes)
            {
                float dx = u - h.c.x, dy = v - h.c.y;
                float far = dx * dx + dy * dy; if (far > 16f * h.r * h.r) { continue; }
                float a = Mathf.Atan2(dy, dx);
                float reach = h.r * (0.6f + 0.8f * Mathf.PerlinNoise(h.seed + Mathf.Cos(a) * 2.3f, h.seed + Mathf.Sin(a) * 2.3f));
                best = Mathf.Min(best, Mathf.Sqrt(dx * dx + dy * dy) - reach);
            }
            return best;
        }

        /// <summary>Corrugation: a wave of 7.6 cm, straight between columns a quarter wave wide.</summary>
        private Vector3 At(float u, float v)
        {
            const float quarter = 0.019f;
            float q = u / quarter; int k = Mathf.FloorToInt(q + 0.0001f);
            float d = Mathf.Lerp(Mathf.Sin(k * Mathf.PI * 0.5f), Mathf.Sin((k + 1) * Mathf.PI * 0.5f), q - k) * 0.009f;
            return _origin + _along * u + Vector3.up * v + _inward * d;
        }

        private void Tri(Vector2 a, Vector2 b, Vector2 c)
        {
            int n = _v.Count;
            _v.Add(At(a.x, a.y)); _v.Add(At(b.x, b.y)); _v.Add(At(c.x, c.y));
            _t.Add(n); _t.Add(n + 1); _t.Add(n + 2);
        }

        /// <summary>The part of a triangle outside every hole (straight cut on each edge).</summary>
        private void Clipped(Vector2 a, Vector2 b, Vector2 c)
        {
            float fa = Field(a.x, a.y), fb = Field(b.x, b.y), fc = Field(c.x, c.y);
            var p = new List<Vector2>(4);
            void Edge(Vector2 x, float fx, Vector2 y, float fy)
            {
                if (fx >= 0f) p.Add(x);
                if (fx >= 0f != fy >= 0f) p.Add(Vector2.Lerp(x, y, fx / (fx - fy)));
            }
            Edge(a, fa, b, fb); Edge(b, fb, c, fc); Edge(c, fc, a, fa);
            for (int i = 2; i < p.Count; i++) Tri(p[0], p[i - 1], p[i]);
        }

        /// <summary>A rectangle of the sheet: split while the edge of a hole may cross it, down to 6 mm; then cut by the field.</summary>
        private void Split(float u0, float v0, float u1, float v1)
        {
            float w = u1 - u0, h = v1 - v0, f = Field((u0 + u1) * 0.5f, (v0 + v1) * 0.5f), reach = 0.5f * Mathf.Sqrt(w * w + h * h);
            var p00 = new Vector2(u0, v0); var p10 = new Vector2(u1, v0); var p11 = new Vector2(u1, v1); var p01 = new Vector2(u0, v1);
            if (f < -reach) return;                                  // all of it is hole
            if (f > reach) { Tri(p00, p01, p11); Tri(p00, p11, p10); return; }
            if (h > 0.0065f && h >= w) { float m = (v0 + v1) * 0.5f; Split(u0, v0, u1, m); Split(u0, m, u1, v1); return; }
            if (w > 0.0065f) { float m = (u0 + u1) * 0.5f; Split(u0, v0, m, v1); Split(m, v0, u1, v1); return; }
            Clipped(p00, p01, p11); Clipped(p00, p11, p10);
        }

        private Mesh Sheet(float len, float height)
        {
            const float cw = 0.019f, ch = 0.076f;
            int nu = Mathf.RoundToInt(len / cw), nv = Mathf.RoundToInt(height / ch);
            float du = len / nu, dv = height / nv;
            // Field() knows a hole only within twice its radius, so a cell is offered to it only near one
            for (int i = 0; i < nu; i++)
                for (int j = 0; j < nv; j++)
                {
                    bool near = false;
                    float cu = (i + 0.5f) * du, cv = (j + 0.5f) * dv;
                    foreach (var h in _holes) if (Mathf.Abs(h.c.x - cu) < h.r * 1.5f + du && Mathf.Abs(h.c.y - cv) < h.r * 1.5f + dv) { near = true; break; }
                    if (near) Split(i * du, j * dv, (i + 1) * du, (j + 1) * dv);
                    else { var p00 = new Vector2(i * du, j * dv); var p11 = new Vector2((i + 1) * du, (j + 1) * dv); Tri(p00, new Vector2(p00.x, p11.y), p11); Tri(p00, p11, new Vector2(p11.x, p00.y)); }
                }
            var m = new Mesh { indexFormat = IndexFormat.UInt32 };
            m.SetVertices(_v);
            m.SetTriangles(_t, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        private static GameObject Draw(string name, Mesh mesh, Material mat, bool shadows)
        {
            var go = new GameObject(name);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = shadows ? ShadowCastingMode.TwoSided : ShadowCastingMode.Off;
            return go;
        }

        private static Material Additive(Texture2D tex, float intensity)
        {
            var m = new Material(Shader.Find("LR2/ParticleUnlit"));
            m.SetTexture("_MainTex", tex);
            m.SetColor("_Color", Color.white);
            m.SetFloat("_Intensity", intensity);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.One);
            m.SetFloat("_SoftFade", 0.15f);
            return m;
        }

        /// <summary>Across: a soft profile. Along: streaks of thicker and thinner air.</summary>
        private static Texture2D BeamTexture()
        {
            var t = new Texture2D(64, 256, TextureFormat.RGBA32, true, true) { wrapModeU = TextureWrapMode.Clamp, wrapModeV = TextureWrapMode.Repeat };
            for (int y = 0; y < 256; y++)
                for (int x = 0; x < 64; x++)
                {
                    float s = (x - 31.5f) / 32f;
                    float across = Mathf.Exp(-s * s * 5f) * Mathf.Clamp01(1f - s * s);
                    float ang = y / 256f * Mathf.PI * 2f;
                    float n = 0.45f + 1.1f * Mathf.PerlinNoise(x * 0.07f + Mathf.Cos(ang) * 2.5f + 9f, Mathf.Sin(ang) * 2.5f + 9f);
                    t.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(across * n * 0.8f)));
                }
            t.Apply();
            return t;
        }

        private static Texture2D SpotTexture()
        {
            var t = new Texture2D(64, 64, TextureFormat.RGBA32, true, true) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++)
                {
                    float r = new Vector2(x - 31.5f, y - 31.5f).magnitude / 32f;
                    t.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01((1f - r) * 2.2f)));
                }
            t.Apply();
            return t;
        }

        private IEnumerator Start()
        {
            string dir = LR2RunFlags.Text("-lr2TinSpike", ".");
            string map = LR2RunFlags.Text("-lr2TinMap", "LR2_Saltworks"), part = LR2RunFlags.Text("-lr2TinWall", "Boundary#");
            Directory.CreateDirectory(dir);
            yield return new WaitForSecondsRealtime(3f);
            SceneManager.LoadScene(map);
            yield return new WaitForSecondsRealtime(12f);

            var scene = SceneManager.GetActiveScene();
            BoxCollider box = null;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var b in root.GetComponentsInChildren<BoxCollider>(false))
                    if (box == null && WallBreach.PathOf(b.transform, true).Contains(part)) box = b;
            if (box == null) { Debug.Log("[LR2] TIN spike: no wall " + part); Application.Quit(); yield break; }
            Light sun = null;
            foreach (var l in Object.FindObjectsByType<Light>()) if (l.type == LightType.Directional && l.enabled && (sun == null || l.intensity > sun.intensity)) sun = l;
            Vector3 travel = sun.transform.forward;

            var tr = box.transform;
            Vector3 s = tr.lossyScale;
            bool lenZ = s.z > s.x;
            float len = lenZ ? s.z : s.x, thick = lenZ ? s.x : s.z, height = s.y;
            _along = lenZ ? tr.forward : tr.right;
            Vector3 n = lenZ ? tr.right : tr.forward;
            _inward = Vector3.Dot(n, travel) > 0f ? n : -n;       // the side the sun comes out on
            _origin = tr.position - _along * len * 0.5f - Vector3.up * height * 0.5f + _inward * (thick * 0.5f + 0.012f);

            var rnd = new System.Random(5);
            float Rand(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
            for (int i = 0; i < 100; i++)
            {
                bool burst = i % 3 != 0;
                Vector2 c = burst ? new Vector2(len * (i % 2 == 0 ? 0.3f : 0.65f) + Rand(-0.6f, 0.6f), 1.5f + Rand(-0.45f, 0.45f)) : new Vector2(Rand(0.2f, len - 0.2f), Rand(0.6f, height - 0.3f));
                _holes.Add(new Hole { c = c, r = Rand(0.014f, 0.03f), seed = Rand(0f, 90f) });
            }
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var mesh = Sheet(len, height);
            double meshMs = clock.Elapsed.TotalMilliseconds;

            var own = box.GetComponent<MeshRenderer>();
            Material tin = null;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var r in root.GetComponentsInChildren<MeshRenderer>(false))
                    if (tin == null && r.sharedMaterial != null && (r.sharedMaterial.name.Contains("RustPlate") || r.sharedMaterial.name.Contains("WT_Sheet"))) tin = r.sharedMaterial;
            tin = new Material(tin != null ? tin : own.sharedMaterial);
            if (tin.HasProperty("_DoubleSidedEnable")) { tin.SetFloat("_DoubleSidedEnable", 1f); tin.EnableKeyword("_DOUBLESIDED_ON"); tin.SetFloat("_CullMode", 0f); tin.SetFloat("_CullModeForward", 0f); }
            own.enabled = false;
            var sheet = Draw("spike sheet", mesh, tin, true);

            // beams and spots
            var bv = new List<Vector3>(); var bu = new List<Vector2>(); var bc = new List<Color>(); var bt = new List<int>();
            var sv = new List<Vector3>(); var su = new List<Vector2>(); var sc = new List<Color>(); var st = new List<int>();
            var camGo = new GameObject("spike camera");
            var cam = camGo.AddComponent<Camera>();
            camGo.AddComponent<HDAdditionalCameraData>();
            cam.depth = 100f; cam.fieldOfView = 62f; cam.nearClipPlane = 0.05f;
            Vector3 mid = _origin + _along * len * 0.5f + Vector3.up * 1.2f;
            Vector3 flat = Vector3.ProjectOnPlane(travel, Vector3.up).normalized;
            Vector3 eye = mid + _inward * 4.2f - _along * len * 0.55f; eye.y = _origin.y + 1.8f;
            if (Physics.Linecast(mid + _inward * 0.3f, eye, out var block, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) eye = block.point + (mid - eye).normalized * 0.3f;
            camGo.transform.position = eye;
            camGo.transform.rotation = Quaternion.LookRotation(mid + _inward * 1.2f - Vector3.up * 0.3f - eye);

            Color warm = new Color(1f, 0.72f, 0.42f);
            int lit = 0; float scroll = 0f;
            foreach (var h in _holes)
            {
                Vector3 from = At(h.c.x, h.c.y);
                if (Physics.Raycast(from - _inward * (thick + 0.08f), -travel, 150f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
                lit++;
                bool landed = Physics.Raycast(from + travel * 0.03f, travel, out var hit, 8f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore);
                float length = landed ? hit.distance : 8f;
                const int parts = 6;
                int start = bv.Count;
                scroll += 0.137f;
                for (int k = 0; k <= parts; k++)
                {
                    float f = k / (float)parts, t = f * length;
                    Vector3 p = from + travel * t;
                    Vector3 side = Vector3.Cross(travel, p - eye).normalized * (h.r * 1.1f + t * 0.012f);
                    var c = warm; c.a = Mathf.Lerp(0.8f, landed ? 0.35f : 0f, f);
                    bv.Add(p - side); bu.Add(new Vector2(0f, t * 0.35f + scroll)); bc.Add(c);
                    bv.Add(p + side); bu.Add(new Vector2(1f, t * 0.35f + scroll)); bc.Add(c);
                    if (k == parts) continue;
                    int q = start + k * 2;
                    bt.Add(q); bt.Add(q + 2); bt.Add(q + 1); bt.Add(q + 1); bt.Add(q + 2); bt.Add(q + 3);
                }
                if (!landed) continue;
                Vector3 nn = hit.normal, ax = Vector3.ProjectOnPlane(travel, nn);
                float stretch = 1f / Mathf.Max(0.25f, -Vector3.Dot(travel, nn)), rad = h.r + length * 0.012f;
                Vector3 a1 = ax.sqrMagnitude > 1e-4f ? ax.normalized : Vector3.Cross(nn, Vector3.up).normalized, a2 = Vector3.Cross(nn, a1);
                Vector3 o = hit.point + nn * 0.006f;
                int w = sv.Count;
                sv.Add(o - a1 * rad * stretch - a2 * rad); sv.Add(o + a1 * rad * stretch - a2 * rad); sv.Add(o + a1 * rad * stretch + a2 * rad); sv.Add(o - a1 * rad * stretch + a2 * rad);
                su.Add(new Vector2(0, 0)); su.Add(new Vector2(1, 0)); su.Add(new Vector2(1, 1)); su.Add(new Vector2(0, 1));
                for (int k = 0; k < 4; k++) sc.Add(warm);
                st.Add(w); st.Add(w + 1); st.Add(w + 2); st.Add(w); st.Add(w + 2); st.Add(w + 3);
            }
            var bm = new Mesh(); bm.SetVertices(bv); bm.SetUVs(0, bu); bm.SetColors(bc); bm.SetTriangles(bt, 0);
            var sm = new Mesh(); sm.SetVertices(sv); sm.SetUVs(0, su); sm.SetColors(sc); sm.SetTriangles(st, 0);
            float gain = LR2RunFlags.Number("-lr2TinGain", 0.6f);
            var beams = Draw("spike beams", bm, Additive(BeamTexture(), gain), false);
            var spots = Draw("spike spots", sm, Additive(SpotTexture(), gain * 2.5f), false);
            Debug.Log($"[LR2] TIN spike {WallBreach.PathOf(tr, true)} len {len:F1} h {height:F1} thick {thick:F2} holes {_holes.Count} lit {lit} sheet {mesh.triangles.Length / 3} tris {meshMs:F1} ms sun travel {travel:F2} inward {_inward:F2} eye {eye:F1}");

            yield return new WaitForSecondsRealtime(5f);
            IEnumerator Shot(string name)
            {
                yield return new WaitForSecondsRealtime(1.2f);
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, name + ".png"));
                yield return new WaitForSecondsRealtime(0.8f);
            }
            yield return Shot("a_beams");
            beams.SetActive(false); spots.SetActive(false);
            yield return Shot("b_no_beams_real_light_only");
            beams.SetActive(true); spots.SetActive(true);
            camGo.transform.position = mid + _inward * 3.0f + _along * 0.3f + Vector3.up * 0.4f;
            camGo.transform.rotation = Quaternion.LookRotation(mid - camGo.transform.position);
            yield return Shot("c_facing_wall");
            // one hole from 45 cm, and straight through it
            var first = _holes[1];
            Vector3 at = At(first.c.x, first.c.y);
            camGo.transform.position = at + _inward * 0.45f + _along * 0.05f;
            camGo.transform.rotation = Quaternion.LookRotation(at - camGo.transform.position);
            beams.SetActive(false); spots.SetActive(false);
            yield return Shot("d_hole_close");
            Application.Quit();
        }
    }
}
