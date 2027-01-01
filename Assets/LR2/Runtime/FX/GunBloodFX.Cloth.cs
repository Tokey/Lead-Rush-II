using System.Collections.Generic;
using LR2.Core;
using UnityEngine;

namespace LR2.FX
{
    /// <summary>
    /// 12-19 (user: "why did u not do the blood drop and water droplets stuff on cloths and guns yet? that must be done.", B306 item 5):
    /// rain and blood on the sleeves and gloves the player sees in first person.
    /// <para>Once a life the drawn body is measured: points on the forearms and hands (the vertices each of those bones carries most,
    /// kept in the bone's own space, so they follow the arms as they move). A drop lands only on a point the camera sees right now
    /// (in the picture, its face turned to the eye) and rides that bone.</para>
    /// <para>Rain under an open sky lands about 4 beads a second on them in a downpour (tops of the arms only); on cloth a bead soaks in
    /// within 5 to 14 s (the soak darkening of LR2SoldierWet does the rest), on a glove it stays up to 22 s. A bead that lands on one
    /// already there joins it. Blood: a hit on the player throws a few drops on them, a kill or hit within 3.4 m throws the other
    /// one's blood on the gloves and sleeves; on cloth it soaks in, so it darkens from wet red to a dried brown over 20 s and stays
    /// about a minute. Cleared at death and respawn.</para>
    /// Off: <c>-lr2NoClothDrops</c>.
    /// </summary>
    public partial class GunBloodFX
    {
        private struct ArmSpot { public Transform bone; public Vector3 local, normal; public bool glove; public Renderer r; public int sub; public Vector2 uv; }
        private struct ClothDrop
        {
            public GameObject go; public Renderer r; public Transform bone;
            public float age, life, size, invScale, flat, long_; public bool water, splat; public Color fresh;
        }

        private const int MaxClothWater = 36, MaxClothBlood = 22;
        private const float ClothWaterPerSecond = 4f;
        private static readonly int ClothColorId = Shader.PropertyToID("_BaseColor"), ClothSmoothId = Shader.PropertyToID("_Smoothness");
        // q136 pictures: on the camo sleeve the darker red hardly showed
        private static readonly Color FreshBlood = new Color(0.25f, 0.008f, 0.006f, 1f), DryBlood = new Color(0.10f, 0.018f, 0.008f, 1f);

        private readonly List<ArmSpot> _armSpots = new List<ArmSpot>(2048);
        private static readonly List<int> s_armTris = new List<int>(4096);
        private readonly List<ClothDrop> _clothDrops = new List<ClothDrop>(64);
        private readonly List<int> _seenSpots = new List<int>(1024), _litSpots = new List<int>(1024);
        private readonly int[] _clothCounts = new int[6];
        private int _clothSeen, _clothLit;

        private string ClothDiag() =>
            $"{(_clothCounts[0] == 1 ? "rain" : "blood")}: arm points {_armSpots.Count}, {_clothSeen} seen ({_clothLit} in the sun); too near or far {_clothCounts[1]}, turned away {_clothCounts[2]}, not facing up {_clothCounts[3]}, off the picture {_clothCounts[4]}, behind the gun {_clothCounts[5]}";
        private Object _armsOf;
        private int _armLayer;
        private float _clothWaterDue, _nextClothWater, _nextMeasure, _nextTint;
        private bool _measureLogged;
        private Material _clothBloodMat, _clothWetMat;
        private MaterialPropertyBlock _clothBlock;
        private static int s_clothOn = -1;

        private static bool ClothOn =>
            GunDropsEnabled && (s_clothOn < 0 ? s_clothOn = LR2RunFlags.HasFlag("-lr2NoClothDrops") ? 0 : 1 : s_clothOn) == 1;

        /// <summary>The bone carries a forearm or a hand (fingers included) of the drawn rig (mixamorig:LeftForeArm and so on).</summary>
        private static int ArmBone(Transform b)
        {
            if (b == null) return 0;
            string n = b.name;
            int c = n.LastIndexOf(':');
            if (c >= 0) n = n.Substring(c + 1);
            if (n == "LeftForeArm" || n == "RightForeArm") return 1;
            if (n.StartsWith("LeftHand", System.StringComparison.Ordinal) || n.StartsWith("RightHand", System.StringComparison.Ordinal)) return 2;
            return 0;
        }

        private void MeasureArms()
        {
            _armSpots.Clear();
            // review q143: colours of materials gone with an earlier body
            {
                var dead = new List<Material>();
                foreach (var k in _meanOf.Keys) if (k == null) dead.Add(k);
                foreach (var k in _mapOf.Keys) if (k == null && !dead.Contains(k)) dead.Add(k);
                foreach (var k in dead) { _meanOf.Remove(k); _mapOf.Remove(k); }
            }
            _armsOf = _soldier;
            if (_soldier == null) return;
            var baked = new Mesh();
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            string seen = "";
            foreach (var smr in _soldier.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr == null || smr.sharedMesh == null || !smr.enabled || !smr.gameObject.activeInHierarchy || smr.forceRenderingOff
                    || smr.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly
                    || smr.name.StartsWith("Mark ", System.StringComparison.Ordinal)
                    || smr.GetComponentInParent<LR2.Weapons.LR2Item>(true) != null) continue;
                // q135: the body mesh reports not readable, yet its bone weights come back (q133 measured 1407 points), so try them
                var bones = smr.bones;
                var weights = smr.sharedMesh.boneWeights;
                if (bones == null || weights == null || weights.Length == 0) { seen += $" {smr.name}(no bone weights)"; continue; }
                var kind = new int[bones.Length];
                bool any = false;
                for (int b = 0; b < bones.Length; b++) { kind[b] = ArmBone(bones[b]); any |= kind[b] > 0; }
                if (!any) continue;
                smr.BakeMesh(baked, false);    // in the renderer's space without its scale, as SoldierMarkings does
                baked.GetVertices(verts);
                baked.GetNormals(norms);
                baked.GetUVs(0, uvs);
                // which sub-mesh (so which material: sleeve, glove, skin) each point belongs to, for the colour of water on it
                var subOf = new int[verts.Count];
                for (int sm = 0; sm < baked.subMeshCount; sm++)
                {
                    baked.GetTriangles(s_armTris, sm);
                    foreach (int vi in s_armTris) if (vi >= 0 && vi < subOf.Length) subOf[vi] = sm;
                }
                var m = Matrix4x4.TRS(smr.transform.position, smr.transform.rotation, Vector3.one);
                int before = _armSpots.Count;
                for (int i = 0; i < verts.Count && i < weights.Length; i++)
                {
                    var bw = weights[i];
                    int bi = bw.boneIndex0;
                    // q136: only points (nearly) carried by one bone; a point shared with the elbow moves off its place as the arm bends,
                    // and a drop put there ends inside the sleeve
                    if (bi < 0 || bi >= bones.Length || kind[bi] == 0 || bw.weight0 < 0.85f || i >= norms.Count) continue;
                    Transform bone = bones[bi];
                    Vector3 p = m.MultiplyPoint3x4(verts[i]);
                    Vector3 n = m.MultiplyVector(norms[i]).normalized;
                    _armSpots.Add(new ArmSpot
                    {
                        bone = bone, local = bone.InverseTransformPoint(p), normal = bone.InverseTransformDirection(n), glove = kind[bi] == 2,
                        r = smr, sub = subOf[i], uv = i < uvs.Count ? uvs[i] : Vector2.zero,
                    });
                }
                if (_armSpots.Count > before) { _armLayer = smr.gameObject.layer; seen += $" {smr.name}({_armSpots.Count - before})"; }
            }
            Destroy(baked);
            // thin a dense mesh to about 3000 points (enough for 5 mm drops)
            if (_armSpots.Count > 3000)
            {
                int step = Mathf.CeilToInt(_armSpots.Count / 3000f), w = 0;
                for (int i = 0; i < _armSpots.Count; i += step) _armSpots[w++] = _armSpots[i];
                _armSpots.RemoveRange(w, _armSpots.Count - w);
            }
            if (_armSpots.Count > 0 || !_measureLogged)
                Debug.Log($"[LR2] Cloth drops: {_armSpots.Count} points on the arms and hands:{(seen.Length > 0 ? seen : " none")}");
            _measureLogged = true;    // the retries while the arms are not drawn stay quiet
        }

        private void UpdateClothDrops(float dt)
        {
            if (!ClothOn) return;
            if (_soldier == null || _player == null) return;
            if (!ReferenceEquals(_armsOf, _soldier)) { ClearClothDrops(); MeasureArms(); _nextMeasure = Time.time + 1f; }
            else if (_armSpots.Count == 0 && Time.time >= _nextMeasure) { MeasureArms(); _nextMeasure = Time.time + 1f; }   // the arms were not drawn yet

            var ws = LR2.World.WeatherSystem.Instance;
            bool open = ws != null && !ws.CameraIndoors && ws.EffectiveRain > 0.1f && _player.IsAlive && !LR2.World.KillcamDirector.IsPlaying;
            if (open)
            {
                _clothWaterDue += dt * ws.EffectiveRain * ClothWaterPerSecond;
                if (Time.time >= _nextClothWater && _clothWaterDue >= 1f)
                {
                    _nextClothWater = Time.time + 0.4f;
                    int n = Mathf.Min(5, Mathf.FloorToInt(_clothWaterDue));
                    _clothWaterDue -= n;
                    LandOnCloth(n, true, 0.5f);
                }
            }
            else _clothWaterDue = 0f;

            bool tint = Time.time >= _nextTint;
            if (tint) _nextTint = Time.time + 0.1f;
            for (int i = _clothDrops.Count - 1; i >= 0; i--)
            {
                var d = _clothDrops[i];
                if (d.go == null || d.bone == null) { if (d.go != null) Destroy(d.go); _clothDrops.RemoveAt(i); continue; }
                d.age += dt;
                if (d.age >= d.life) { Destroy(d.go); _clothDrops.RemoveAt(i); continue; }
                float keep;
                if (d.water)
                {
                    // a bead on cloth soaks in from the start, slowly, then quickly at the end
                    float t = d.age / d.life;
                    keep = Mathf.Sqrt(Mathf.Clamp01(1f - t * t));
                }
                else
                {
                    keep = Mathf.Clamp01((d.life - d.age) / 3f);    // a stain stays, then fades in its last 3 s
                    // drying, ten times a second, until it is dry (the last step lands on the dry colour)
                    if (tint && d.age < 20.2f && d.r != null)
                    {
                        _clothBlock ??= new MaterialPropertyBlock();
                        d.r.GetPropertyBlock(_clothBlock);
                        float dry = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(d.age / 20f));
                        _clothBlock.SetColor(ClothColorId, Color.Lerp(d.fresh, Color.Lerp(d.fresh, DryBlood, 0.7f), dry));
                        // q138: fresh blood is wet and catches the light, which is what shows it on dark cloth; it dulls as it dries
                        _clothBlock.SetFloat(ClothSmoothId, Mathf.Lerp(d.splat ? 0.48f : 0.84f, 0.2f, dry));
                        d.r.SetPropertyBlock(_clothBlock);
                    }
                }
                float sc = d.size * d.invScale * keep;
                d.go.transform.localScale = d.splat ? new Vector3(sc, sc * d.long_, sc) : new Vector3(sc, sc, sc * d.flat);
                _clothDrops[i] = d;
            }
        }

        /// <summary>Lands drops on the points of the arms the camera sees now; water only on what faces up.</summary>
        private void LandOnCloth(int count, bool water, float severity)
        {
            if (!ClothOn || _armSpots.Count == 0 || _soldier == null || _soldier.IsDead) return;
            Camera cam = _soldier.ViewCamera;
            if (cam == null || !cam.isActiveAndEnabled) return;
            if (_clothBloodMat == null && _gunSplatMat != null)
            {
                _clothBloodMat = new Material(_gunSplatMat) { hideFlags = HideFlags.HideAndDontSave, name = "LR2_ClothBlood" };
                if (_clothBloodMat.HasProperty("_Smoothness")) _clothBloodMat.SetFloat("_Smoothness", 0.32f);   // soaked into cloth
                if (_clothBloodMat.HasProperty("_BaseColor")) _clothBloodMat.SetColor("_BaseColor", FreshBlood);
            }
            if (_clothWetMat == null && _gunSplatMat != null)
            {
                // rain on cloth soaks in: a dark wet spot with a little sheen, not a bead
                _clothWetMat = new Material(_gunSplatMat) { hideFlags = HideFlags.HideAndDontSave, name = "LR2_ClothWet" };
                // q139: (0.045, 0.05, 0.035) drew black stars on the sleeve; wet olive cloth is darker, not black
                if (_clothWetMat.HasProperty("_Smoothness")) _clothWetMat.SetFloat("_Smoothness", 0.62f);
                if (_clothWetMat.HasProperty("_BaseColor")) _clothWetMat.SetColor("_BaseColor", new Color(0.10f, 0.11f, 0.068f, 1f));
            }
            Vector3 eye = cam.transform.position;
            // q137: the gun's box in the picture also held the left glove in front of the handguard, and no drop landed at all. Every
            // point the eye sees is listed instead, with the gun's own top (its height map) tested along the line to the eye.
            _seenSpots.Clear();
            _litSpots.Clear();
            // q138: the eye looks nearly along the forearm, so the sleeve is always seen at a slant; at 0.35 only 16 of 1070 points
            // passed, most on the glove's shaded side, where dark red on dark cloth did not show. A slant down to 0.12 is let in, and
            // what faces the sun is chosen first.
            var sunLight = LR2.World.WeatherSystem.Instance != null ? LR2.World.WeatherSystem.Instance.SunLight : null;
            Vector3 toSun = sunLight != null && sunLight.isActiveAndEnabled && sunLight.intensity > 0f ? -sunLight.transform.forward : Vector3.zero;
            int far = 0, away = 0, notUp = 0, off = 0, behind = 0;
            for (int i = 0; i < _armSpots.Count; i++)
            {
                var s = _armSpots[i];
                if (s.bone == null) continue;
                Vector3 p = s.bone.TransformPoint(s.local);
                Vector3 n = s.bone.TransformDirection(s.normal).normalized;
                Vector3 toEye = eye - p;
                float dist = toEye.magnitude;
                if (dist < 0.12f || dist > 1.2f) { far++; continue; }
                if (Vector3.Dot(n, toEye / dist) < 0.12f) { away++; continue; }  // turned away from the eye, or seen edge-on
                if (water && n.y < 0.15f) { notUp++; continue; }                 // rain lands on what faces up
                Vector3 vp = cam.WorldToViewportPoint(p);
                if (vp.z <= 0f || vp.x < 0.04f || vp.x > 0.96f || vp.y < 0.04f || vp.y > 0.96f) { off++; continue; }
                if (BehindGun(eye, p)) { behind++; continue; }
                _seenSpots.Add(i);
                if (Vector3.Dot(n, toSun) > 0.15f) _litSpots.Add(i);
            }
            _clothCounts[0] = water ? 1 : 0; _clothCounts[1] = far; _clothCounts[2] = away; _clothCounts[3] = notUp; _clothCounts[4] = off; _clothCounts[5] = behind;
            _clothSeen = _seenSpots.Count; _clothLit = _litSpots.Count;
            if (_seenSpots.Count == 0) return;
            var pick = _litSpots.Count >= 6 && Random.value < 0.75f ? _litSpots : _seenSpots;

            for (int k = 0; k < count; k++)
            {
                {
                    var s = _armSpots[pick[Random.Range(0, pick.Count)]];
                    Vector3 p = s.bone.TransformPoint(s.local);

                    // water: on a glove a bead (2.4-5 mm) now and then, on cloth a wet spot (5-11 mm) where the drop soaked in
                    bool bead = water && s.glove && Random.value < 0.5f;
                    float size = water
                        ? (bead ? 0.0024f + 0.0026f * Mathf.Pow(Random.value, 2f) : Random.Range(0.005f, 0.011f))
                        : Random.value < 0.3f ? Random.Range(0.004f, 0.007f) : Random.Range(0.010f, 0.022f) * Mathf.Lerp(0.85f, 1.2f, severity);
                    bool splat = water ? !bead : size > 0.0085f;
                    if (water && bead && JoinCloth(p, size)) continue;

                    // review q139: the oldest of the kind goes only when a new drop is made (not when a bead joins one)
                    int cap = water ? MaxClothWater : MaxClothBlood, same = 0, oldest = -1;
                    for (int q = 0; q < _clothDrops.Count; q++)
                        if (_clothDrops[q].water == water) { same++; if (oldest < 0) oldest = q; }
                    if (same >= cap && oldest >= 0)
                    {
                        if (_clothDrops[oldest].go != null) Destroy(_clothDrops[oldest].go);
                        _clothDrops.RemoveAt(oldest);
                    }

                    float inv = 1f / Mathf.Max(1e-4f, s.bone.lossyScale.x);
                    var go = new GameObject(water ? "[LR2_ClothWater]" : "[LR2_ClothBlood]");
                    go.layer = _armLayer;
                    go.transform.SetParent(s.bone, false);
                    Vector3 nl = s.normal.normalized;
                    go.transform.localPosition = s.local + nl * (0.0015f * inv);
                    Vector3 look = splat ? -nl : nl;
                    Vector3 hint = Mathf.Abs(look.y) > 0.95f ? Vector3.forward : Vector3.up;
                    // blood: a third of the drops ran a little, down the sleeve as it is held now
                    bool run = !water && splat && _runMeshes != null && Random.value < 0.25f;
                    float turn = run ? Random.Range(-12f, 12f) : Random.Range(0f, 360f);
                    if (run) hint = s.bone.InverseTransformDirection(Vector3.up);
                    go.transform.localRotation = Quaternion.LookRotation(look, hint) * Quaternion.Euler(0f, 0f, turn);
                    go.AddComponent<MeshFilter>().sharedMesh = run ? _runMeshes[Random.Range(0, _runMeshes.Length)] : splat ? (water ? SoakMesh : SplatMesh) : _sphereMesh;
                    float long_ = water || !splat ? 1f : run ? Random.Range(0.95f, 1.25f) : Random.Range(0.6f, 1.5f);
                    // soaked in: the cloth's own weave still tints it
                    Color fresh = FreshBlood;
                    if (!water && splat)
                    {
                        Color cloth = WetColourAt(MaterialOf(s.r, s.sub), s.uv, 1f);
                        fresh = Color.Lerp(new Color(cloth.r * 0.5f, cloth.g * 0.08f, cloth.b * 0.06f, 1f), FreshBlood, 0.55f);
                    }
                    var mr = go.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = water ? (splat && _clothWetMat != null ? _clothWetMat : _gunWaterMat)
                                      : splat ? (_clothBloodMat != null ? _clothBloodMat : _gunSplatMat) : _gunBeadMat;
                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    // q141: rain soaking in, or a bead on a glove, is the colour of the cloth under it, wet (was one dark olive)
                    if (water) SetWetColour(mr, WetColourAt(MaterialOf(s.r, s.sub), s.uv, s.glove && !splat ? 0.8f : 0.6f));
                    else if (splat) SetWetColour(mr, fresh);
                    float flat = water ? 0.45f : 0.3f;
                    float sc = size * inv;
                    go.transform.localScale = splat ? new Vector3(sc, sc * long_, sc) : new Vector3(sc, sc, sc * flat);
                    _clothDrops.Add(new ClothDrop
                    {
                        go = go, r = mr, bone = s.bone, size = size, invScale = inv, flat = flat, water = water, splat = splat, long_ = long_, fresh = fresh,
                        life = water ? (s.glove ? Random.Range(10f, 22f) : Random.Range(5f, 14f)) : Random.Range(45f, 80f),
                    });
                }
            }
        }

        /// <summary>True when the gun lies between the eye and a point (world space), as the right glove under the receiver does:
        /// the line to the eye passes under the top of the gun (its height map) and less than 7 cm under it, inside its body.</summary>
        private bool BehindGun(Vector3 eyeWorld, Vector3 pWorld)
        {
            if (_grid == null || _gridRoot == null || _soldier == null || _soldier.ActiveItem == null || _gridRoot != _soldier.ActiveItem.transform) return false;
            Vector3 e = _gridRoot.InverseTransformPoint(eyeWorld), q = _gridRoot.InverseTransformPoint(pWorld);
            Vector3 d = e - q;
            float len = d.magnitude;
            if (len < 1e-4f) return false;
            d /= len;
            // only the part of the line over the map (a box in x and z) can pass under the gun
            float gx = GridNx * 0.5f * GridCell, t0 = 0f, t1 = len;
            if (!Slab(q.x, d.x, -gx, gx, ref t0, ref t1) || !Slab(q.z, d.z, _gridZ0, _gridZ0 + _gridNz * GridCell, ref t0, ref t1)) return false;
            for (float s = t0 + GridCell * 0.5f; s < t1; s += GridCell * 0.5f)
            {
                Vector3 r = q + d * s;
                float top = GridAt(r.x, r.z);
                if (top > GridNone + 1f && r.y < top - 0.0015f && r.y > top - 0.07f) return true;
            }
            return false;
        }

        private static bool Slab(float o, float d, float lo, float hi, ref float t0, ref float t1)
        {
            if (Mathf.Abs(d) < 1e-6f) return o >= lo && o <= hi;
            float a = (lo - o) / d, b = (hi - o) / d;
            if (a > b) { float t = a; a = b; b = t; }
            t0 = Mathf.Max(t0, a);
            t1 = Mathf.Min(t1, b);
            return t0 < t1;
        }

        /// <summary>A bead of rain landing on one already on the arm makes it bigger instead.</summary>
        private bool JoinCloth(Vector3 world, float size)
        {
            for (int j = 0; j < _clothDrops.Count; j++)
            {
                var o = _clothDrops[j];
                if (!o.water || o.splat || o.go == null) continue;
                float reach = (o.size + size) * 0.5f;
                if ((o.go.transform.position - world).sqrMagnitude > reach * reach) continue;
                o.size = Mathf.Min(0.006f, Mathf.Sqrt(o.size * o.size + size * size));
                o.life = Mathf.Max(o.life, o.age + 6f);
                _clothDrops[j] = o;
                return true;
            }
            return false;
        }

        /// <summary>Checks: the drops on the gun and on the arms right now.</summary>
        public string DescribeDrops()
        {
            int gw = 0, gb = 0, cw = 0, cb = 0;
            foreach (var d in _gunDrops) if (d.go != null && d.go.activeSelf && d.size > 0f) { if (d.water) gw++; else gb++; }
            foreach (var d in _clothDrops) if (d.go != null) { if (d.water) cw++; else cb++; }
            // where the blood is in the picture (viewport x,y), to see that the player sees it
            string at = "";
            var cam = _soldier != null ? _soldier.ViewCamera : null;
            if (cam != null)
                foreach (var d in _gunDrops)
                    if (!d.water && d.go != null && d.go.activeSelf && d.size > 0f && at.Length < 160)
                    {
                        Vector3 v = cam.WorldToViewportPoint(d.go.transform.position);
                        at += System.FormattableString.Invariant($" ({v.x:0.00},{v.y:0.00} {d.size * 1000f:0.0}mm{(d.bead ? "" : " splat")})");
                    }
            if (RunoffOn)
            {
                _sim.Count(out int rs, out int rr, out int rh, out int rf, out int rb);
                gb += rb;
                gw += rs + rr + rh + rf - rb;
            }
            string arm = "";
            if (cam != null)
                foreach (var d in _clothDrops)
                    if (d.go != null && arm.Length < 200)
                    {
                        Vector3 v = cam.WorldToViewportPoint(d.go.transform.position);
                        arm += System.FormattableString.Invariant($" ({v.x:0.00},{v.y:0.00}{(d.water ? " w" : " b")})");
                    }
            return $"gun drops {gw} water, {gb} blood; arm drops {cw} water, {cb} blood; arm points {_armSpots.Count}"
                + (at.Length > 0 ? "; gun blood at" + at : "") + (arm.Length > 0 ? "; arm drops at" + arm : "")
                + $"; [{RunoffDiag()}] [{GunDiag()}] [{ClothDiag()}]";
        }

        /// <summary>Checks: blood as from a kill at arm's length, on the gun and the arms.</summary>
        public void TestBlood()
        {
            BindPlayer();
            SplashGunDroplets(5, 0.8f);
            LandOnCloth(4, false, 0.8f);
        }

        private void ClearClothDrops()
        {
            foreach (var d in _clothDrops) if (d.go != null) Destroy(d.go);
            _clothDrops.Clear();
        }
    }
}
