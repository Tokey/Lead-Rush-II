using LR2.Combat;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.FX
{
    /// <summary>
    /// Blood that stays: a picture of real spatter (a ragged blot, drops thrown outward with tails, fine specks) for the wall
    /// behind a hit, and a dark glossy pool that grows slowly under a body once it lies still. Both are copies of the blood
    /// decal with pictures made here at run time, so nothing new is in the build. Own number sequence; nothing from
    /// UnityEngine.Random. <c>-lr2OldBlood</c> turns it off.
    /// </summary>
    public sealed class LR2BloodStains : MonoBehaviour
    {
        private const int Pools = 24;
        private const float Grow = 11f, Stay = 70f, Fade = 8f;

        private struct Waiting { public Combatant victim; public Rigidbody torso; public Vector3 was; public float since, still; public bool used; }
        private struct Pool { public DecalProjector dp; public float born, size, aspect; public bool on, fast; }

        private static Material s_splat, s_pool;
        private static LR2BloodStains s_instance;
        private static bool s_listening;
        private static readonly System.Random Rnd = new System.Random(7741);

        private readonly Waiting[] _waiting = new Waiting[16];
        private readonly Pool[] _pools = new Pool[Pools];
        private int _nextPool;
        private float _tick;

        /// <summary>Pools laid so far (checks).</summary>
        public static int Laid { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { s_instance = null; s_listening = false; s_splat = s_pool = null; Laid = 0; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void ListenFromTheStart()
        {
            if (!LR2RealFx.Blood) return;
            Watch();
            // both pictures are drawn at the start: at the first death they made one long frame in the middle of a fight
            if (Application.isBatchMode) return;
            var lib = SurfaceLibrary.Instance;
            if (lib == null || lib.bloodDecal == null) return;
            Splat(lib.bloodDecal);
            MakePool(lib.bloodDecal);
        }

        private static void MakePool(Material like)
        {
            if (s_pool == null) s_pool = Make(like, PoolTexture(512), "LR2 blood pool", new Color(0.21f, 0.010f, 0.010f, 1f), 0.80f);
        }

        /// <summary>From the first blood on, every death is followed until the body rests.</summary>
        public static void Watch()
        {
            if (s_listening) return;
            s_listening = true;
            GameEvents.Killed -= OnKilled;
            GameEvents.Killed += OnKilled;
        }

        public static Material Splat(Material like)
        {
            if (s_splat == null && like != null) s_splat = Make(like, SplatAtlas(512), "LR2 blood splatter", new Color(0.24f, 0.012f, 0.015f, 1f), 0.68f);
            Gloss(s_splat, 0.68f, 0.08f);
            return s_splat;
        }

        /// <summary>Blood boils dry where there is no air to breathe: on Mars and the moon it has the dull face of a dried stain. Wet, it gave
        /// the bare low sun back as white patches.</summary>
        private static void Gloss(Material m, float wet, float dry)
        {
            if (m == null || !m.HasProperty("_Smoothness")) return;
            float now = LR2World.Breathable ? wet : dry;
            if (!Mathf.Approximately(m.GetFloat("_Smoothness"), now)) m.SetFloat("_Smoothness", now);
        }

        public static void ClearPools()
        {
            if (s_instance == null) return;
            for (int i = 0; i < Pools; i++)
                if (s_instance._pools[i].on) { s_instance._pools[i].on = false; s_instance._pools[i].dp.gameObject.SetActive(false); }
            System.Array.Clear(s_instance._waiting, 0, s_instance._waiting.Length);
        }

        private static void OnKilled(KillEvent e)
        {
            // the event is cleared and subscribed anew by whoever needs it; a body without a ragdoll gets no pool
            if (!LR2RealFx.Blood || LR2Dismember.ReducedBlood || e.victim == null) return;
            if (s_instance == null) s_instance = new GameObject("[LR2 Blood Pools]").AddComponent<LR2BloodStains>();
            var w = s_instance._waiting;
            for (int i = 0; i < w.Length; i++)
            {
                if (w[i].used) continue;
                w[i] = new Waiting { used = true, victim = e.victim, since = Time.time };
                return;
            }
        }

        /// <summary>The bodies of each man seen so far, the torso first: asked once, for reading a name makes garbage.</summary>
        private readonly System.Collections.Generic.Dictionary<Combatant, Rigidbody[]> _bodies = new System.Collections.Generic.Dictionary<Combatant, Rigidbody[]>(32);

        private Rigidbody Torso(Combatant c)
        {
            if (!_bodies.TryGetValue(c, out var bodies))
            {
                if (_bodies.Count > 64) _bodies.Clear();     // men of maps long left
                bodies = c.GetComponentsInChildren<Rigidbody>(true);
                var ranks = new int[bodies.Length];
                for (int i = 0; i < bodies.Length; i++)
                {
                    string n = bodies[i].name.ToLowerInvariant();
                    ranks[i] = n.Contains("spine") || n.Contains("chest") ? -3 : n.Contains("pelvis") || n.Contains("hips") ? -2 : -1;
                }
                System.Array.Sort(ranks, bodies);
                _bodies[c] = bodies;
            }
            foreach (var b in bodies)
                if (b != null && !b.isKinematic) return b;
            return null;
        }

        private void Update()
        {
            float now = Time.time;
            _tick -= Time.deltaTime;
            if (_tick > 0f) return;
            _tick = 0.1f;
            for (int i = 0; i < _waiting.Length; i++)
            {
                var w = _waiting[i];
                if (!w.used) continue;
                if (w.victim == null || now - w.since > 9f) { _waiting[i].used = false; continue; }
                if (now - w.since < 0.5f) continue;
                if (w.torso == null) { w.torso = Torso(w.victim); if (w.torso != null) w.was = w.torso.position; _waiting[i] = w; continue; }
                if (!w.torso.gameObject.activeInHierarchy || w.torso.isKinematic) { _waiting[i].used = false; continue; }   // up again
                Vector3 at = w.torso.position;
                w.still = (at - w.was).sqrMagnitude < 0.03f * 0.03f ? w.still + 0.1f : 0f;
                w.was = at;
                _waiting[i] = w;
                if (w.still < 0.8f) continue;
                _waiting[i].used = false;
                Lay(at);
            }
            for (int i = 0; i < Pools; i++)
            {
                var p = _pools[i];
                if (!p.on) continue;
                float age = now - p.born;
                if (age > Stay + Fade) { _pools[i].on = false; p.dp.gameObject.SetActive(false); continue; }
                if (age <= Grow + 0.2f)
                {
                    // fast at first, then creeping
                    float k = 1f - Mathf.Clamp01(age / (p.fast ? Grow * 0.45f : Grow));
                    float s = p.size * (p.fast ? 0.40f + 0.60f * (1f - k * k) : 0.22f + 0.78f * (1f - k * k));
                    p.dp.size = new Vector3(s, s * p.aspect, 0.28f);
                }
                else if (age > Stay) p.dp.fadeFactor = 1f - (age - Stay) / Fade;
            }
        }

        /// <summary>B441: lays a spreading blood pool at a severed stump or settled limb using the existing pool ring buffer.</summary>
        public static void LayPoolAt(Vector3 worldPos, float sizeScale = 1f)
        {
            if (!LR2RealFx.Blood || LR2Dismember.ReducedBlood) return;
            if (s_instance == null) s_instance = new GameObject("[LR2 Blood Pools]").AddComponent<LR2BloodStains>();
            s_instance.Lay(worldPos, sizeScale);
        }

        private void Lay(Vector3 torso, float sizeScale = 1f)
        {
            if (!Physics.Raycast(torso + Vector3.up * 0.3f, Vector3.down, out var hit, 1.1f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)
                || hit.normal.y < 0.85f) return;
            var surface = SurfaceDetector.Detect(hit.collider);
            if (!SurfaceDecalPolicy.ShouldProject(surface)) return;
            if (s_pool == null)
            {
                var lib = SurfaceLibrary.Instance;
                if (lib == null || lib.bloodDecal == null) return;
                MakePool(lib.bloodDecal);
            }
            Gloss(s_pool, 0.80f, 0.12f);
            int i = _nextPool;
            _nextPool = (_nextPool + 1) % Pools;
            var p = _pools[i];
            if (p.dp == null)
            {
                var go = new GameObject("Blood pool " + i);
                go.SetActive(false);    // a projector enabled without a material registers an empty decal set
                go.transform.SetParent(transform, false);
                p.dp = go.AddComponent<DecalProjector>();
                p.dp.pivot = Vector3.zero;
                p.dp.drawDistance = 60f;
                p.dp.fadeScale = 0.9f;
            }
            p.fast = sizeScale > 1.1f;     // out of an open wound
            p.born = Time.time;
            p.on = true;
            p.size = Mathf.Lerp(1.3f, 1.8f, (float)Rnd.NextDouble()) * Mathf.Clamp(sizeScale, 0.35f, 1.8f);
            p.aspect = Mathf.Lerp(0.7f, 1f, (float)Rnd.NextDouble());
            // it runs out from one side of the trunk, not from the middle under it
            float aside = (float)Rnd.NextDouble() * 6.283f;
            Vector3 middle = hit.point + Vector3.ProjectOnPlane(new Vector3(Mathf.Cos(aside), 0f, Mathf.Sin(aside)), hit.normal) * 0.45f;
            p.dp.material = s_pool;
            // the box reaches 12 cm each way: an uneven floor, and no more of the body than lies in the blood
            // the picture's runs go downhill; on a floor that is dead level, any way
            Vector3 down = Vector3.ProjectOnPlane(Vector3.down, hit.normal);
            Vector3 any = Quaternion.Euler(0f, (float)Rnd.NextDouble() * 360f, 0f) * Vector3.forward;
            p.dp.transform.SetPositionAndRotation(middle + hit.normal * 0.02f,
                Quaternion.LookRotation(-hit.normal, down.sqrMagnitude > 3e-4f ? down : any));
            p.dp.size = new Vector3(p.size * 0.22f, p.size * 0.22f * p.aspect, 0.28f);
            p.dp.fadeFactor = 1f;
            p.dp.gameObject.SetActive(true);
            _pools[i] = p;
            Laid++;
        }

        private static Material Make(Material like, Texture2D tex, string name, Color colour, float smooth)
        {
            var m = new Material(like) { name = name + " (runtime)", hideFlags = HideFlags.DontSave };
            if (m.HasProperty("_BaseColorMap")) m.SetTexture("_BaseColorMap", tex);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", colour);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            // full strength, and the gloss only where the colour is (with the mask's own alpha and no mask the whole box shines)
            if (m.HasProperty("_DecalBlend")) m.SetFloat("_DecalBlend", 1f);
            if (m.HasProperty("_MaskBlendSrc")) m.SetFloat("_MaskBlendSrc", 0f);
            return m;
        }

        // ------------------------------------------------------------------ the pictures

        private static float Range(System.Random r, float a, float b) => a + (b - a) * (float)r.NextDouble();

        /// <summary>A soft-edged capsule from a (radius ra) to b (radius rb), laid over what is there.</summary>
        private static void Stroke(float[] cover, int size, Vector2 a, Vector2 b, float ra, float rb, float strength)
        {
            float r = Mathf.Max(ra, rb) + 1.5f;
            int x0 = Mathf.Max(0, (int)(Mathf.Min(a.x, b.x) - r)), x1 = Mathf.Min(size - 1, (int)(Mathf.Max(a.x, b.x) + r));
            int y0 = Mathf.Max(0, (int)(Mathf.Min(a.y, b.y) - r)), y1 = Mathf.Min(size - 1, (int)(Mathf.Max(a.y, b.y) + r));
            Vector2 ab = b - a;
            float len = Mathf.Max(ab.sqrMagnitude, 1e-4f);
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    var p = new Vector2(x, y);
                    float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / len);
                    float d = (p - a - ab * t).magnitude - Mathf.Lerp(ra, rb, t);
                    float c = Mathf.Clamp01(0.6f - d) * strength;
                    if (c > cover[y * size + x]) cover[y * size + x] = c;
                }
        }

        private static Vector2 Turn(float a) => new Vector2(Mathf.Cos(a), Mathf.Sin(a));

        /// <summary>Four spatters in one picture, two by two.</summary>
        private static Texture2D SplatAtlas(int size)
        {
            var cover = new float[size * size];
            var r = new System.Random(1931);
            int half = size / 2;
            for (int k = 0; k < 4; k++)
            {
                var mid = new Vector2((k & 1) * half + half * 0.5f + Range(r, -10f, 10f), (k >> 1) * half + half * 0.5f + Range(r, -10f, 10f));
                // the blot: overlapping drops of many sizes, not one circle
                for (int i = 0; i < 46; i++)
                {
                    Vector2 at = mid + Turn(Range(r, 0f, 6.283f)) * Mathf.Pow(Range(r, 0f, 1f), 1.3f) * half * 0.17f;
                    Stroke(cover, size, at, at + Turn(Range(r, 0f, 6.283f)) * Range(r, 0f, 9f), Range(r, 2f, 9f), Range(r, 1f, 5f), Range(r, 0.75f, 1f));
                }
                // drops thrown out of it, drawn out along their way with a round end
                for (int i = 0; i < 90; i++)
                {
                    float a = Range(r, 0f, 6.283f), far = half * Mathf.Lerp(0.13f, 0.45f, Mathf.Pow(Range(r, 0f, 1f), 1.6f));
                    Vector2 dir = Turn(a), at = mid + dir * far;
                    float rad = Range(r, 0.8f, 3.4f) * (1.15f - far / (half * 0.55f));
                    Stroke(cover, size, at - dir * Range(r, 1f, 5f) * rad, at, rad * 0.25f, rad, Range(r, 0.7f, 1f));
                }
                for (int i = 0; i < 260; i++)
                {
                    Vector2 at = mid + Turn(Range(r, 0f, 6.283f)) * Range(r, half * 0.1f, half * 0.47f);
                    Stroke(cover, size, at, at, Range(r, 0.2f, 1f), 0.2f, Range(r, 0.4f, 0.95f));
                }
            }
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float thick = Mathf.PerlinNoise(x * 0.045f, y * 0.045f);
                    byte v = (byte)(255f * Mathf.Lerp(0.55f, 1f, thick));
                    px[y * size + x] = new Color32(v, v, v, (byte)(cover[y * size + x] * Mathf.Lerp(0.82f, 1f, thick) * 255f));
                }
            return Finish(px, size, "LR2 blood splatter");
        }

        /// <summary>A pool: deep and near black with a thinner red rim, a lumpy uneven body and one or two narrow runs that leave it
        /// down the picture's +v (the projector is turned so that this is downhill).</summary>
        private static Texture2D PoolTexture(int size)
        {
            var cover = new float[size * size];
            var r = new System.Random(4127);
            float half = size * 0.5f;
            // the runs: thin, wandering, thinner toward the end, so none ends in a round knob
            for (int i = 0; i < 2; i++)
            {
                var at = new Vector2(half * (i == 0 ? 0.92f : 1.24f), half * (i == 0 ? 1.05f : 0.9f));
                float way = 1.5708f + (i == 0 ? Range(r, -0.2f, 0.2f) : Range(r, -0.75f, -0.45f));
                int legs = i == 0 ? 11 : 7;
                for (int k = 0; k < legs; k++)
                {
                    Vector2 next = at + Turn(way + Range(r, -0.35f, 0.35f)) * half * 0.072f;
                    float from = Mathf.Lerp(0.052f, 0.006f, k / (float)legs), to = Mathf.Lerp(0.052f, 0.006f, (k + 1) / (float)legs);
                    Stroke(cover, size, at, next, half * from * (i == 0 ? 1f : 0.75f), half * to * (i == 0 ? 1f : 0.75f), 1f);
                    at = next;
                }
            }
            for (int i = 0; i < 11; i++)
            {
                Vector2 at = new Vector2(half, half * 0.85f) + Turn(Range(r, 0f, 6.283f)) * half * Range(r, 0.55f, 0.75f);
                Stroke(cover, size, at, at, half * Range(r, 0.004f, 0.014f), 0.5f, 1f);
            }
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size * 2f - 1f, v = (y + 0.5f) / size * 2f - 1f;
                    // the place is pushed about before it is measured: lobes and bays of many sizes, none of them a finger
                    float wu = u + (Mathf.PerlinNoise(31f + u * 2.3f, 7f + v * 2.3f) - 0.5f) * 0.42f + (Mathf.PerlinNoise(u * 6f + 3f, v * 6f + 19f) - 0.5f) * 0.17f;
                    float wv = v + (Mathf.PerlinNoise(13f + u * 2.3f, 47f + v * 2.3f) - 0.5f) * 0.42f + (Mathf.PerlinNoise(u * 6f + 23f, v * 6f + 5f) - 0.5f) * 0.17f;
                    // three overlapping ovals of unlike size
                    float edge = Mathf.Max(Oval(wu + 0.02f, wv + 0.14f, 0.56f, 0.46f), Mathf.Max(Oval(wu - 0.27f, wv - 0.03f, 0.32f, 0.3f), Oval(wu + 0.3f, wv + 0.33f, 0.27f, 0.22f)));
                    edge += (Mathf.PerlinNoise(u * 26f + 7f, v * 26f + 2f) - 0.5f) * 0.035f;
                    float deep = Mathf.Clamp01(edge / 0.02f);
                    float a = Mathf.Max(deep, cover[y * size + x]) * Mathf.Clamp01((0.97f - Mathf.Sqrt(u * u + v * v)) / 0.03f);
                    byte s = (byte)(255f * Mathf.Lerp(1f, 0.55f, Mathf.Clamp01(edge / 0.2f)));   // thin and redder at the rim, near black where deep
                    px[y * size + x] = new Color32(s, s, s, (byte)(a * 250f));
                }
            return Finish(px, size, "LR2 blood pool");
        }

        /// <summary>About how far inside an oval of half axes a and b (negative outside).</summary>
        private static float Oval(float x, float y, float a, float b) => (1f - Mathf.Sqrt(x * x / (a * a) + y * y / (b * b))) * Mathf.Min(a, b);

        private static Texture2D Finish(Color32[] px, int size, string name)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true, false) { name = name, wrapMode = TextureWrapMode.Clamp, anisoLevel = 4, hideFlags = HideFlags.DontSave };
            tex.SetPixels32(px);
            tex.Apply(true, true);
            return tex;
        }
    }
}
