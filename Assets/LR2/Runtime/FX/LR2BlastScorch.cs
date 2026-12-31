using LR2.Combat;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.FX
{
    /// <summary>
    /// B220: what a blast leaves on the ground. After a grenade (user 12-18: "The grenade should throw up some debris and put a
    /// suitable hole in the ground"): a shallow pit (a decal with a normal map; broken concrete on a hard floor, about 0.5 m
    /// across, turned earth in soil, about 0.9 m), soot around it with the streaks the burst threw out and the pocks of its
    /// fragments, and pieces of the floor that fly up and fall back. After a fuel drum or a gas bottle a wider charred patch.
    /// Smaller soot marks go on the walls the blast reached. The marks stay 75 s and fade over 8 s; a ring of 32 decals and
    /// one of 40 pieces, the oldest taken when full.
    /// <para>
    /// Decal layers are off in the HDRP assets, so a projector prints on everything inside its box and its angle fade does
    /// nothing. The floor box therefore reaches only 12 cm below the floor and 24 cm above it (the sole of a boot standing in it
    /// at most), and a wall box 9 cm on either side of the wall. Water and cloth get no mark, as with the bullet decals. The
    /// pit is drawn only: nothing is dug out of the floor, so paths, cover and the NavMesh stay as they are.
    /// </para>
    /// The materials come from <c>LR2ContentBuilder.BuildBlastMarks</c> (the decal shader keeps normal mapping only in variants
    /// a material of the build uses); without them the soot is made here and the pit is left out. Live play only:
    /// <c>-lr2ScorchV2</c> turns it on in automated runs, <c>-lr2ScorchOff</c> turns it off everywhere.
    /// </summary>
    public static class LR2BlastScorch
    {
        public static bool Enabled => s_enabled ??= !LR2RunFlags.HasFlag("-lr2ScorchOff") &&
                                                    (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2ScorchV2"));
        private static bool? s_enabled;

        private const int Pool = 32, WallRays = 12, MaxWallMarks = 4, TextureSize = 256, Pieces = 40;
        private const float Stay = 75f, Fade = 8f, PieceLife = 7f;

        private static GameObject s_root;
        private static DecalProjector[] s_decals;
        private static float[] s_born, s_strength;
        private static int s_next;
        private static Material s_frag, s_fuel, s_pit, s_pitSoil;
        private static Rigidbody[] s_pieces;
        private static float[] s_pieceDie;
        private static Vector3[] s_pieceSize;
        private static int s_pieceNext;
        private static uint s_seq = 1u;
        private static readonly Vector3[] s_wallAt = new Vector3[MaxWallMarks];

        /// <summary>Blasts marked so far, floor, pit and wall marks placed, pieces thrown (checks).</summary>
        public static int Blasts { get; private set; }
        public static int FloorMarks { get; private set; }
        public static int Pits { get; private set; }
        public static int WallMarks { get; private set; }
        public static int Thrown { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_enabled = null; s_root = null; s_decals = null; s_born = null; s_strength = null; s_next = 0; s_seq = 1u;
            s_frag = s_fuel = s_pit = s_pitSoil = null;
            s_pieces = null; s_pieceDie = null; s_pieceSize = null; s_pieceNext = 0;
            s_grit = null; s_gritMesh = null; s_gritLook = null; s_gritNext = 0;
            Blasts = FloorMarks = Pits = WallMarks = Thrown = 0;
        }

        /// <summary>
        /// Marks the floor under <paramref name="pos"/> and the walls within <paramref name="radius"/> of it. A blast higher than
        /// half a metre over the floor leaves a fainter mark and no pit, none from 1.7 m up.
        /// </summary>
        public static void Mark(Vector3 pos, float radius, bool fuel)
        {
            if (!Enabled || radius <= 0.1f || !Ensure()) return;
            Blasts++;
            var soot = fuel ? s_fuel : s_frag;
            int mask = LR2Layers.EnvironmentMask;
            if (Physics.Raycast(pos + Vector3.up * 0.3f, Vector3.down, out RaycastHit floor, 2.3f, mask, QueryTriggerInteraction.Ignore)
                && floor.normal.y > 0.6f)
            {
                var surface = SurfaceDetector.Detect(floor.collider);
                float strength = 1f - Mathf.Clamp01((pos.y - floor.point.y - 0.5f) / 1.2f);
                if (strength > 0.05f && SurfaceDecalPolicy.ShouldProject(surface))
                {
                    Vector3 at = floor.point + floor.normal * 0.06f;
                    bool soil = surface == SurfaceType.Dirt;
                    var pit = soil ? s_pitSoil : s_pit;
                    if (!fuel && pit != null && strength > 0.6f)
                    {
                        float pitSize = (soil ? 1.75f : 1.05f) * Mathf.Lerp(0.88f, 1.12f, Next());
                        Place(pit, at, Down(floor.normal), new Vector3(pitSize, pitSize, 0.36f), 1f);
                        Pits++;
                    }
                    float size = radius * 2f * Mathf.Lerp(0.9f, 1.1f, Next());
                    Place(soot, at, Down(floor.normal), new Vector3(size, size, 0.36f), strength);
                    FloorMarks++;
                    if (!fuel && strength > 0.5f) Throw(floor.point, floor.normal, PieceMaterial(floor.collider), soil ? 18 : 14, soil);
                    if (!fuel && strength > 0.5f && LR2RealFx.Blast) Grit(floor.point, floor.normal);
                }
            }
            // the walls the burst reached: rays around it a little above the floor, the first thing each one meets
            int walls = 0;
            float reach = radius * 1.15f;
            Vector3 from = pos + Vector3.up * 0.25f;
            float start = Next();
            for (int i = 0; i < WallRays && walls < MaxWallMarks; i++)
            {
                float yaw = (i + start) / WallRays * 360f, lift = Next() * 14f;
                Vector3 dir = Quaternion.Euler(-lift, yaw, 0f) * Vector3.forward;
                if (!Physics.Raycast(from, dir, out RaycastHit hit, reach, mask, QueryTriggerInteraction.Ignore)) continue;
                if (Mathf.Abs(hit.normal.y) > 0.6f || hit.distance < 0.05f) continue;
                if (!SurfaceDecalPolicy.ShouldProject(SurfaceDetector.Detect(hit.collider))) continue;
                bool near = false;
                for (int k = 0; k < walls && !near; k++) near = (s_wallAt[k] - hit.point).sqrMagnitude < radius * radius * 0.2f;
                if (near) continue;
                float close = 1f - hit.distance / reach;
                float size = radius * (0.5f + 1.1f * close);
                Vector3 up = Vector3.ProjectOnPlane(Vector3.up, hit.normal);
                if (up.sqrMagnitude < 1e-4f) up = Vector3.forward;
                var rot = Quaternion.LookRotation(-hit.normal, up) * Quaternion.Euler(0f, 0f, Next() * 360f);
                // a thin wall in a frame: the mark lies on the sheet, not on the face of the frame, and goes with the sheet
                Vector3 mark = hit.point;
                var sheet = World.LR2SheetWalls.SheetAt(hit.collider, ref mark, hit.normal);
                s_sheet[Place(soot, mark + hit.normal * 0.02f, rot, new Vector3(size, size, 0.18f), Mathf.Lerp(0.45f, 1f, close))] = sheet;
                s_wallAt[walls++] = hit.point;
                WallMarks++;
            }
        }

        public static string Describe() =>
            $"blast marks: {Blasts} blasts, {FloorMarks} floor, {Pits} pits, {WallMarks} wall, {Thrown} pieces thrown, decals shown {Shown()}, " +
            $"materials {(s_pit != null ? "built" : "soot only (made at run time)")}";

        private static Quaternion Down(Vector3 normal) => Quaternion.LookRotation(-normal, Quaternion.Euler(0f, Next() * 360f, 0f) * Vector3.forward);

        private static int Shown()
        {
            if (s_decals == null) return 0;
            int n = 0;
            foreach (var d in s_decals) if (d != null && d.gameObject.activeSelf) n++;
            return n;
        }

        private static readonly World.LR2SheetWalls.Panel[] s_sheet = new World.LR2SheetWalls.Panel[Pool];

        private static int Place(Material mat, Vector3 at, Quaternion rot, Vector3 size, float strength)
        {
            int i = s_next;
            s_next = (s_next + 1) % Pool;
            var dp = s_decals[i];
            if (dp == null)
            {
                // made inactive first, as ImpactSystem does: a projector enabled without a material registers an empty decal set
                var go = new GameObject("Blast mark " + i);
                go.SetActive(false);
                go.transform.SetParent(s_root.transform, false);
                dp = go.AddComponent<DecalProjector>();
                dp.pivot = Vector3.zero;
                dp.drawDistance = 120f;
                dp.fadeScale = 0.9f;
                s_decals[i] = dp;
            }
            dp.material = mat;
            dp.transform.SetPositionAndRotation(at, rot);
            dp.size = size;
            dp.fadeFactor = strength;
            s_born[i] = Time.time;
            s_strength[i] = strength;
            s_sheet[i] = null;
            if (!dp.gameObject.activeSelf) dp.gameObject.SetActive(true);
            return i;
        }

        /// <summary>The material of the floor that was hit, for the pieces; none for terrain and decals.</summary>
        private static Material PieceMaterial(Collider c)
        {
            if (c == null) return null;
            var r = c.GetComponent<Renderer>();
            if (r == null) r = c.GetComponentInParent<Renderer>();
            if (r == null) return null;
            var m = r.sharedMaterial;
            if (m == null || m.shader == null) return null;
            string s = m.shader.name;
            return s.Contains("Terrain") || s.Contains("Decal") ? null : m;
        }

        /// <summary>Pieces of the floor: up 5 to 11 m/s (over the ball of smoke) and out 1.5 to 5 m/s, 5 to 14 cm, then they lie a few
        /// seconds and shrink away. hud59: at 2 to 8 cm and 3 to 8 m/s none could be seen in the smoke from 9 m.</summary>
        private static void Throw(Vector3 at, Vector3 up, Material mat, int count, bool soil)
        {
            if (mat == null) return;
            for (int n = 0; n < count; n++)
            {
                int i = s_pieceNext;
                s_pieceNext = (s_pieceNext + 1) % Pieces;
                var rb = s_pieces[i];
                if (rb == null) rb = s_pieces[i] = Piece(i);
                var piece = rb.gameObject;
                piece.GetComponent<Renderer>().sharedMaterial = mat;
                float k = soil ? 1.15f : 1f;
                Vector3 size = new Vector3(Mathf.Lerp(0.05f, 0.14f, Next()), Mathf.Lerp(0.03f, 0.08f, Next()), Mathf.Lerp(0.05f, 0.12f, Next())) * k;
                s_pieceSize[i] = size;
                piece.transform.localScale = size;
                float a = Next() * Mathf.PI * 2f;
                Vector3 side = Vector3.ProjectOnPlane(new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)), up).normalized;
                piece.transform.SetPositionAndRotation(at + up * 0.06f + side * Mathf.Lerp(0.05f, 0.3f, Next()), Quaternion.Euler(Next() * 360f, Next() * 360f, Next() * 360f));
                if (!piece.activeSelf) piece.SetActive(true);
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
                rb.AddForce(up * Mathf.Lerp(5f, 11f, Next()) + side * Mathf.Lerp(1.5f, 5f, Next()), ForceMode.VelocityChange);
                rb.AddTorque(new Vector3(Next() - 0.5f, Next() - 0.5f, Next() - 0.5f) * 24f, ForceMode.VelocityChange);
                s_pieceDie[i] = Time.time + PieceLife * Mathf.Lerp(0.8f, 1.2f, Next());
                Thrown++;
            }
        }

        private static Rigidbody Piece(int i)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "Blast piece " + i;
            go.layer = LR2Layers.Debris;
            go.transform.SetParent(s_root.transform, false);
            var rb = go.AddComponent<Rigidbody>();
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.mass = 0.3f;
            rb.linearDamping = 0.05f;
            rb.angularDamping = 0.4f;
            return rb;
        }

        private static void Tick()
        {
            float now = Time.time;
            if (s_decals != null)
            {
                for (int i = 0; i < Pool; i++)
                {
                    var dp = s_decals[i];
                    if (dp == null || !dp.gameObject.activeSelf) continue;
                    float left = 1f - Mathf.Clamp01((now - s_born[i] - Stay) / Fade);
                    // left in the air by a sheet that is gone it lay on the bushes behind, which it draws white
                    if (left > 0f && s_sheet[i] != null && s_sheet[i].OpenAt(dp.transform.position)) left = 0f;
                    if (left <= 0f) { s_sheet[i] = null; dp.gameObject.SetActive(false); continue; }
                    dp.fadeFactor = s_strength[i] * left;
                }
            }
            if (s_grit != null)
                for (int i = 0; i < GritSlots; i++)
                    if (s_grit[i] != null && s_grit[i].activeSelf && now - s_gritBorn[i] > Stay) s_grit[i].SetActive(false);
            if (s_pieces != null)
            {
                for (int i = 0; i < Pieces; i++)
                {
                    var rb = s_pieces[i];
                    if (rb == null || !rb.gameObject.activeSelf) continue;
                    float left = s_pieceDie[i] - now;
                    if (left <= 0f) { rb.gameObject.SetActive(false); continue; }
                    if (left < 0.5f) rb.transform.localScale = s_pieceSize[i] * (left / 0.5f);
                }
            }
        }

        private sealed class Runner : MonoBehaviour
        {
            private void LateUpdate() => Tick();
        }

        private static bool Ensure()
        {
            if (s_root != null) return true;
            var lib = LR2FxLibrary.Instance;
            if (lib == null) return false;
            if (s_frag == null && LR2RealFx.Blast && lib.blastScorch != null) s_frag = StarMaterial(lib.blastScorch);
            if (s_frag == null) s_frag = lib.blastScorch != null ? lib.blastScorch : lib.lightningScorch != null ? RuntimeMaterial(lib.lightningScorch, false, 2200001u) : null;
            if (s_fuel == null) s_fuel = lib.fuelScorch != null ? lib.fuelScorch : lib.lightningScorch != null ? RuntimeMaterial(lib.lightningScorch, true, 2200002u) : null;
            if (s_frag == null || s_fuel == null) return false;
            s_pit = lib.blastCrater;
            s_pitSoil = lib.blastCraterSoil != null ? lib.blastCraterSoil : lib.blastCrater;
            s_root = new GameObject("[LR2 Blast marks]");
            s_root.AddComponent<Runner>();
            s_decals = new DecalProjector[Pool];
            s_born = new float[Pool];
            s_strength = new float[Pool];
            s_next = 0;
            s_pieces = new Rigidbody[Pieces];
            s_pieceDie = new float[Pieces];
            s_pieceSize = new Vector3[Pieces];
            s_pieceNext = 0;
            return true;
        }

        /// <summary>The picture of the mark is still being drawn on its thread.</summary>
        public static bool Baking
        {
            get { if (!Enabled) return false; Prewarm(); return s_star != null && !s_star.IsCompleted; }
        }

        /// <summary>Makes the marks' materials, projectors, loose pieces and the bits of floor while a map starts; one projector is
        /// shown for a tenth of a second at <paramref name="at"/>, too small to be seen.</summary>
        public static void Warm(Vector3 at)
        {
            if (!Enabled || !Ensure()) return;
            for (int i = 0; i < Pieces; i++)
                if (s_pieces[i] == null) { s_pieces[i] = Piece(i); s_pieces[i].gameObject.SetActive(false); }
            foreach (var mat in new[] { s_frag, s_fuel, s_pit, s_pitSoil })
            {
                if (mat == null) continue;
                int i = s_next;
                Place(mat, at, Quaternion.identity, Vector3.one * 0.001f, 0.001f);
                s_born[i] = Time.time - Stay - Fade + 0.1f;
            }
            if (!LR2RealFx.Blast) return;
            if (s_gritLook == null)
            {
                var shader = Shader.Find("HDRP/Lit");
                if (shader == null) return;
                s_gritLook = GritLook(shader);
            }
            if (s_gritMesh == null) s_gritMesh = new Mesh[3];
            for (int k = 0; k < s_gritMesh.Length; k++)
                if (s_gritMesh[k] == null) s_gritMesh[k] = GritMesh(k);
        }

        private static Material GritLook(Shader shader)
        {
            var m = new Material(shader) { name = "LR2 blast grit", hideFlags = HideFlags.DontSave };
            m.SetColor("_BaseColor", new Color(0.16f, 0.14f, 0.12f, 1f));
            m.SetFloat("_Smoothness", 0.18f);
            return m;
        }

        private static System.Threading.Tasks.Task<Color32[]> s_star;

        /// <summary>The mark's picture takes a tenth of a second to draw: done once on another thread, well before the first grenade.</summary>
        public static void Prewarm()
        {
            if (LR2Blast.Enabled && LR2Blast.Grit) LR2BlastTex.Begin();      // B420: the smoke and flame pictures of the blasts, on other threads
            if (s_star == null && LR2RealFx.Blast) s_star = System.Threading.Tasks.Task.Run(() => StarPixels(512, 2200011u));
        }

        private static Material StarMaterial(Material like)
        {
            var tex = new Texture2D(512, 512, TextureFormat.RGBA32, true, false)
            { name = "LR2 burst mark", wrapMode = TextureWrapMode.Clamp, anisoLevel = 4, hideFlags = HideFlags.DontSave };
            Prewarm();
            tex.SetPixels32(s_star.Result);      // long done in a match: it is started by the first round that lands
            tex.Apply(true, true);
            var m = new Material(like) { name = tex.name + " (runtime)", hideFlags = HideFlags.DontSave };
            if (m.HasProperty("_BaseColorMap")) m.SetTexture("_BaseColorMap", tex);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
            return m;
        }

        /// <summary>
        /// The mark of a grenade on hard ground: a black, torn middle with a pale scoured spot where it lay, a star of narrow
        /// rays of different reach, specks of thrown dirt, and a faint ring of pale dust that settled round it, so the mark
        /// reads on dark asphalt too.
        /// </summary>
        public static Color32[] StarPixels(int size, uint seed)
        {
            var px = new Color32[size * size];
            Color black = new Color(0.014f, 0.012f, 0.011f), soot = new Color(0.07f, 0.06f, 0.05f), dust = new Color(0.34f, 0.30f, 0.25f);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size * 2f - 1f, v = (y + 0.5f) / size * 2f - 1f;
                    float r = Mathf.Sqrt(u * u + v * v);
                    if (r >= 0.985f) { px[y * size + x] = new Color32(0, 0, 0, 0); continue; }
                    float a = Mathf.Atan2(v, u);
                    float n = Grid(u, v, 11f, seed + 1u, 0.4f), fine = Grid(u, v, 60f, seed + 2u, 1.2f);
                    // the middle
                    float e = 0.17f + 0.16f * (Around(a, 11, seed) - 0.5f) + 0.08f * (Around(a, 37, seed + 3u) - 0.5f) + 0.07f * (n - 0.5f);
                    float core = Smooth(e + 0.07f, e - 0.05f, r);
                    // the rays: two sets, narrow, thinning outward
                    float ray = 0f;
                    for (int k = 0; k < 2; k++)
                    {
                        int cells = k == 0 ? 37 : 89;
                        uint s2 = seed + 5u + (uint)k * 3u;
                        float on = Smooth(0.60f + 0.16f * r, 0.80f + 0.16f * r, Around(a + 0.035f * (n - 0.5f), cells, s2));
                        float reach = 0.30f + 0.66f * Around(a, cells / 2, s2 + 1u);
                        ray = Mathf.Max(ray, on * Smooth(reach, reach * 0.4f, r) * (k == 0 ? 0.95f : 0.7f));
                    }
                    ray *= 0.6f + 0.4f * fine;
                    float specks = Smooth(0.72f, 0.80f, Grid(u, v, 42f, seed + 9u, 0.9f)) * Smooth(0.85f, 0.25f, r) * 0.8f;
                    float halo = Smooth(0.14f, 0.34f, r) * Smooth(0.92f, 0.45f, r) * Smooth(0.35f, 0.75f, Grid(u, v, 5f, seed + 12u, 1.7f)) * 0.42f * (0.6f + 0.8f * fine);
                    float dark = Mathf.Clamp01(Mathf.Max(core * (0.82f + 0.18f * fine), Mathf.Max(ray, specks)));
                    float scour = Smooth(0.075f, 0.03f, r + 0.04f * (n - 0.5f)) * 0.75f;
                    Color c = Color.Lerp(black, soot, Mathf.Clamp01(r * 1.6f + (n - 0.5f)));
                    float alpha = Mathf.Max(dark, halo);
                    if (halo > dark) c = Color.Lerp(c, dust, (halo - dark) / Mathf.Max(halo, 1e-3f));
                    c = Color.Lerp(c, dust, scour);
                    px[y * size + x] = new Color32(To8(c.r), To8(c.g), To8(c.b), To8(Mathf.Clamp01(Mathf.Max(alpha, scour)) * 0.95f * Smooth(0.985f, 0.9f, r)));
                }
            return px;
        }

        // ------------------------------------------------------------------ grit that stays

        private const int GritSlots = 8, GritBits = 90;
        private static GameObject[] s_grit;
        private static Mesh[] s_gritMesh;
        private static Material s_gritLook;
        private static int s_gritNext;

        /// <summary>Broken bits of the floor lying round the burst, up to 2.2 m: drawn only, no collider. They stay as long as the marks.</summary>
        private static void Grit(Vector3 at, Vector3 up)
        {
            if (s_gritLook == null)
            {
                var shader = Shader.Find("HDRP/Lit");
                if (shader == null) return;
                s_gritLook = GritLook(shader);
            }
            if (s_gritMesh == null) s_gritMesh = new Mesh[3];
            if (s_grit == null) s_grit = new GameObject[GritSlots];
            int i = s_gritNext;
            s_gritNext = (s_gritNext + 1) % GritSlots;
            if (s_grit[i] == null)
            {
                var go = new GameObject("Blast grit " + i);
                go.transform.SetParent(s_root.transform, false);
                go.AddComponent<MeshFilter>();
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = s_gritLook;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                s_grit[i] = go;
            }
            int k = i % s_gritMesh.Length;
            if (s_gritMesh[k] == null) s_gritMesh[k] = GritMesh(k);
            s_grit[i].GetComponent<MeshFilter>().sharedMesh = s_gritMesh[k];
            s_grit[i].transform.SetPositionAndRotation(at, Quaternion.FromToRotation(Vector3.up, up) * Quaternion.Euler(0f, Next() * 360f, 0f));
            s_grit[i].SetActive(true);
            s_gritBorn[i] = Time.time;
        }

        private static readonly float[] s_gritBorn = new float[GritSlots];

        private static Mesh GritMesh(int which)
        {
            var rnd = new System.Random(880 + which);
            float R(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
            var verts = new Vector3[GritBits * 12];
            var tris = new int[GritBits * 12];
            for (int n = 0; n < GritBits; n++)
            {
                float dist = 0.15f + 2.05f * Mathf.Pow(R(0f, 1f), 1.5f), ang = R(0f, 6.283f);
                float s = n < 8 ? R(0.03f, 0.06f) : R(0.006f, 0.024f);
                var c = new Vector3(Mathf.Cos(ang) * dist, s * 0.25f, Mathf.Sin(ang) * dist);
                var turn = Quaternion.Euler(0f, R(0f, 360f), 0f);
                Vector3 a0 = c + turn * new Vector3(s, -0.2f * s, 0f), a1 = c + turn * new Vector3(-0.5f * s, -0.2f * s, 0.8f * s),
                        a2 = c + turn * new Vector3(-0.6f * s, -0.2f * s, -0.7f * s), top = c + turn * new Vector3(R(-0.3f, 0.3f) * s, R(0.4f, 0.8f) * s, R(-0.3f, 0.3f) * s);
                int v = n * 12;
                Vector3[] f = { a0, top, a1, a1, top, a2, a2, top, a0, a0, a1, a2 };
                for (int j = 0; j < 12; j++) { verts[v + j] = f[j]; tris[v + j] = v + j; }
            }
            var mesh = new Mesh { name = "LR2 blast grit " + which, hideFlags = HideFlags.DontSave, vertices = verts, triangles = tris };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Material RuntimeMaterial(Material like, bool fuel, uint seed)
        {
            var tex = new Texture2D(TextureSize, TextureSize, TextureFormat.RGBA32, true, false)
            {
                name = fuel ? "LR2 fuel scorch" : "LR2 frag scorch",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 4,
                hideFlags = HideFlags.DontSave,
            };
            tex.SetPixels32(ScorchPixels(TextureSize, fuel, seed));
            tex.Apply(true, true);
            var m = new Material(like) { name = tex.name + " (runtime)", hideFlags = HideFlags.DontSave };
            if (m.HasProperty("_BaseColorMap")) m.SetTexture("_BaseColorMap", tex);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.05f);   // burnt ground is matt
            return m;
        }

        /// <summary>
        /// The soot, sRGB colour with coverage in alpha: a body with a ragged edge and patchy soot inside, narrow rays the burst
        /// threw out (tapering, of different reach, missing in some sectors), and for a grenade the pocks of fragments (a fresh
        /// light chip with a dark rim); for fuel a wider, blacker patch with drops splashed around it.
        /// </summary>
        public static Color32[] ScorchPixels(int size, bool fuel, uint seed)
        {
            var px = new Color32[size * size];
            Color core = fuel ? new Color(0.018f, 0.016f, 0.015f) : new Color(0.026f, 0.023f, 0.021f);
            Color rim = fuel ? new Color(0.07f, 0.058f, 0.047f) : new Color(0.10f, 0.085f, 0.068f);
            Color chip = new Color(0.36f, 0.345f, 0.33f);
            float edge = fuel ? 0.60f : 0.40f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size * 2f - 1f, v = (y + 0.5f) / size * 2f - 1f;
                    float r = Mathf.Sqrt(u * u + v * v);
                    if (r >= 0.985f) { px[y * size + x] = new Color32(0, 0, 0, 0); continue; }
                    float a = Mathf.Atan2(v, u);
                    float e = edge + 0.10f * Around(a, 5, seed) + 0.05f * Around(a, 13, seed + 1u) - 0.075f
                              + 0.12f * (Grid(u, v, 7f, seed + 7u, 0.5f) - 0.5f) + 0.06f * (Grid(u, v, 19f, seed + 8u, 1.3f) - 0.5f);
                    float body = Smooth(e + 0.03f, e - 0.05f, r);
                    float g = 0.5f * Grid(u, v, 5f, seed + 4u, 0.3f) + 0.3f * Grid(u, v, 13f, seed + 5u, 1.1f) + 0.2f * Grid(u, v, 29f, seed + 6u, 2.2f);
                    float gc = Smooth(0.2f, 0.8f, g);
                    // a grainy edge: burnt residue breaks up in specks where it thins out
                    float grain = Grid(u, v, 90f, seed + 21u, 0.6f);
                    body *= Mathf.Lerp(1f, Smooth(0.30f, 0.52f, grain), Smooth(e - 0.14f, e, r));
                    float ray = 0f;
                    int layers = fuel ? 1 : 2;
                    for (int k = 0; k < layers; k++)
                    {
                        int cells = fuel ? 29 : (k == 0 ? 61 : 131);
                        uint s2 = seed + (k == 0 ? 2u : 9u);
                        float rv = Smooth(0.42f + 0.25f * r, 0.58f + 0.22f * r, Around(a, cells, s2));
                        float reach = (fuel ? 0.70f : 0.55f) + 0.40f * Around(a, cells, s2 + 1u);
                        rv *= Smooth(reach, reach - 0.30f, r) * Smooth(0.1f, 0.3f, r);
                        rv *= 0.55f + 0.45f * Grid(r * 16f, a * 6f + k * 3f, 1f, seed + 11u + (uint)k, 0f);
                        if (!fuel) rv *= Smooth(0.2f, 0.55f, Around(a, 9, seed + 20u));
                        ray = Mathf.Max(ray, rv * (k == 0 ? 1f : 0.8f));
                    }
                    float cover = Mathf.Max(body * (0.8f + 0.2f * gc), ray * (fuel ? 0.6f : 0.9f) * (0.75f + 0.25f * gc) * Mathf.Lerp(1f, Smooth(0.25f, 0.5f, grain), 0.5f));
                    if (fuel)
                    {
                        float drops = Smooth(0.68f, 0.74f, Grid(u + 0.15f * Grid(u, v, 6f, seed + 13u, 0f), v, 15f, seed + 12u, 0.8f));
                        cover = Mathf.Max(cover, drops * Smooth(0.92f, 0.62f, r) * Smooth(0.35f, 0.55f, r) * 0.8f);
                    }
                    float chipT = 0f;
                    if (!fuel)
                    {
                        const float cell = 0.06f;
                        float cx = Mathf.Floor(u / cell), cy = Mathf.Floor(v / cell);
                        uint h = Hash((uint)(int)(cx + 512f) * 73856093u ^ (uint)(int)(cy + 512f) * 19349663u ^ seed * 83492791u);
                        float density = 0.16f * Smooth(0.15f, 0.4f, r) * Smooth(0.95f, 0.5f, r);
                        if ((h & 0xffff) / 65535f < density)
                        {
                            float ox = ((h >> 16) & 0xff) / 255f, oy = ((h >> 24) & 0xff) / 255f;
                            float rad = 0.006f + 0.008f * ((h >> 8) & 0xff) / 255f;
                            float dx = u - (cx + 0.2f + 0.6f * ox) * cell, dy = v - (cy + 0.2f + 0.6f * oy) * cell;
                            float d = Mathf.Sqrt(dx * dx + dy * dy);
                            float ring = Smooth(rad * 1.5f, rad * 0.9f, d);
                            if (ring > 0.01f) { cover = Mathf.Max(cover, ring * 0.9f); chipT = Smooth(rad * 0.8f, rad * 0.45f, d); }
                        }
                    }
                    cover = Mathf.Clamp01(cover) * (fuel ? 0.96f : 0.95f) * Smooth(0.985f, 0.9f, r);
                    if (!fuel) cover *= 0.5f + 0.5f * Smooth(0.05f, 0.16f, r);   // half open over the pit (hud61: fully open, its lip read as a pale patch in the black)
                    Color c = Color.Lerp(core, rim, Mathf.Clamp01(Smooth(0.05f, 0.9f, r) * (0.6f + 0.4f * g)));
                    c = Color.Lerp(c, chip, chipT);
                    px[y * size + x] = new Color32(To8(c.r), To8(c.g), To8(c.b), To8(cover));
                }
            }
            return px;
        }

        /// <summary>
        /// The pit: a bowl with an uneven edge, a low lip of thrown material, broken ground inside and clumps around it. Returns
        /// the colour (a light multiplier, darker deep in the bowl; the material tints it) with coverage in alpha, and in
        /// <paramref name="normal"/> a tangent space normal map (RGB = n * 0.5 + 0.5) for a pit 32 % of the half width deep:
        /// walls of about 50 degrees.
        /// </summary>
        public static Color32[] CraterPixels(int size, uint seed, out Color32[] normal)
        {
            var hgt = new float[size * size];
            var px = new Color32[size * size];
            normal = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size * 2f - 1f, v = (y + 0.5f) / size * 2f - 1f;
                    float r = Mathf.Sqrt(u * u + v * v), a = Mathf.Atan2(v, u);
                    float rb = 0.48f + 0.12f * (Around(a, 7, seed) - 0.5f) + 0.07f * (Grid(u, v, 5f, seed + 1u, 0.4f) - 0.5f);
                    float q = r / rb;
                    float bowl = q < 1f ? -Mathf.Pow(1f - q * q, 0.85f) : 0f;
                    float lip = 0.28f * Mathf.Exp(-Sq((r - rb * 1.1f) / 0.085f)) * (0.5f + 0.5f * Grid(u, v, 8f, seed + 2u, 1.1f));
                    float inside = Smooth(rb * 1.25f, rb * 0.85f, r);
                    float rough = inside * ((Grid(u, v, 22f, seed + 3u, 0.7f) - 0.5f) * 0.16f + (Grid(u, v, 45f, seed + 4u, 1.9f) - 0.5f) * 0.08f);
                    float clump = Smooth(0.70f, 0.80f, Grid(u, v, 16f, seed + 5u, 2.3f)) * Smooth(rb * 1.05f, rb * 1.3f, r) * Smooth(0.95f, 0.7f, r);
                    float fade = Smooth(0.97f, 0.85f, r);
                    hgt[y * size + x] = (bowl + lip + rough + clump * 0.10f) * fade;
                    float cover = Mathf.Max(inside * 0.9f, Mathf.Max(lip / 0.28f * 0.75f, clump * 0.8f)) * fade;
                    // hud60: a light bowl read as a pale spot, not a hole. The bowl darkens toward its middle (shadow and soot
                    // that the walls keep from the sky), the lip and fresh chips round it are lighter than the floor
                    float ao = q < 1.05f ? Mathf.Lerp(0.32f, 1f, Smooth(0.25f, 1.05f, q)) : 1f;   // hud61: the dark middle was 5 cm wide
                    float soot = q < 1.1f ? 1f - 0.35f * Smooth(0.55f, 0.75f, Grid(u, v, 12f, seed + 7u, 1.3f)) * Smooth(1.1f, 0.6f, q) : 1f;
                    float chips = Smooth(0.78f, 0.86f, Grid(u, v, 60f, seed + 8u, 0.3f)) * Smooth(0.75f, 1.0f, q) * Smooth(1.45f, 1.1f, q);
                    float shade = (0.78f + 0.22f * Grid(u, v, 10f, seed + 6u, 0.9f)) * (1f + 0.30f * bowl) * ao * soot * (1f + 0.15f * lip / 0.28f + 0.10f * clump + 0.30f * chips);
                    byte s8 = To8(Mathf.Clamp01(shade));
                    px[y * size + x] = new Color32(s8, s8, s8, To8(cover));
                }
            }
            const float depth = 0.32f;   // hud59: 0.17 hardly showed; 0.32 of the half width gives walls of about 50 degrees
            float perPixel = size / 4f * depth;   // slope in half widths: (h[x+1] - h[x-1]) / (2 * 2 / size), times the depth
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int xl = Mathf.Max(0, x - 1), xr = Mathf.Min(size - 1, x + 1), yd = Mathf.Max(0, y - 1), yu = Mathf.Min(size - 1, y + 1);
                    float sx = (hgt[y * size + xr] - hgt[y * size + xl]) * perPixel, sy = (hgt[yu * size + x] - hgt[yd * size + x]) * perPixel;
                    Vector3 n = new Vector3(-sx, -sy, 1f).normalized;
                    normal[y * size + x] = new Color32(To8(n.x * 0.5f + 0.5f), To8(n.y * 0.5f + 0.5f), To8(n.z * 0.5f + 0.5f), 255);
                }
            }
            return px;
        }

        private static float Sq(float x) => x * x;

        private static byte To8(float f) => (byte)Mathf.Clamp(Mathf.RoundToInt(f * 255f), 0, 255);

        private static float Smooth(float from, float to, float x)
        {
            float t = Mathf.Clamp01((x - from) / (to - from));
            return t * t * (3f - 2f * t);
        }

        private static uint Hash(uint x)
        {
            x ^= x >> 16; x *= 0x7feb352du; x ^= x >> 15; x *= 0x846ca68bu; x ^= x >> 16;
            return x;
        }

        private static float H01(uint x) => (Hash(x) & 0xffffff) / 16777215f;

        /// <summary>Smooth noise around a circle with <paramref name="cells"/> values, 0..1, closing on itself.</summary>
        private static float Around(float angle, int cells, uint seed)
        {
            float t = (angle / (2f * Mathf.PI) + 0.5f) * cells;
            int i = Mathf.FloorToInt(t);
            float f = t - i;
            f = f * f * (3f - 2f * f);
            int i0 = ((i % cells) + cells) % cells, i1 = (i0 + 1) % cells;
            return Mathf.Lerp(H01((uint)i0 * 2654435761u ^ seed * 40503u), H01((uint)i1 * 2654435761u ^ seed * 40503u), f);
        }

        /// <summary>Value noise, 0..1, on a square grid of <paramref name="freq"/> cells per unit, turned by <paramref name="turn"/>
        /// radians so that the octaves do not line up along the axes.</summary>
        private static float Grid(float u, float v, float freq, uint seed, float turn)
        {
            float cs = Mathf.Cos(turn), sn = Mathf.Sin(turn);
            float x = (u * cs - v * sn) * freq + 37.1f, y = (u * sn + v * cs) * freq + 11.7f;
            int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y);
            float fx = x - ix, fy = y - iy;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            float V(int a, int b) => H01((uint)(a + 4096) * 73856093u ^ (uint)(b + 4096) * 19349663u ^ seed * 83492791u);
            return Mathf.Lerp(Mathf.Lerp(V(ix, iy), V(ix + 1, iy), fx), Mathf.Lerp(V(ix, iy + 1), V(ix + 1, iy + 1), fx), fy);
        }

        private static float Next() => H01(s_seq++ * 0x9e3779b9u ^ 0x2201u);
    }
}
