using LR2.Combat;
using LR2.Core;
using LR2.Game;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World.Moon
{
    /// <summary>
    /// B434: crackable dome state machine (intact -> cracked + whistle -> breached decompression).
    /// On breach: swaps out air via <see cref="LR2AirVolume.SetPressurized(false)"/>, sprays white
    /// vapor plume into vacuum for 6 s, throws glass shards under 1.62 m/s^2 gravity, gently pulls
    /// nearby soldiers outward for 3 s, and flips dome lights to pulsing emergency red beacons.
    /// Supports <c>-lr2MoonCrackAt &lt;seconds&gt;</c> for automated testing (Atrium dome).
    /// </summary>
    public sealed class MoonDomeBreach : MonoBehaviour
    {
        public string domeName = "Dome";
        public LR2AirVolume airVolume;
        public Vector3 center;
        public float radius = 8f;
        public bool isAtrium;
        public MoonDomePanel[] panels;
        public Light[] normalLights;
        public Light[] emergencyLights;

        /// <summary>0 whole, 1 cracked, 2 breached.</summary>
        public int State { get; private set; }

        // harm a pane takes: a star, crazing, and what bursts it; the last counts only what has not healed away,
        // so stray rounds spread over minutes never do it: about twenty rifle rounds into one pane in a few seconds, or a grenade
        private const float StarAt = 45f, CrazeAt = 260f, BurstAt = 600f, Heals = 45f, HealsAfter = 0.8f;
        private const float BlastKills = 2.4f, BlastReach = 5f;

        private float _breachedAt = -1f;
        private float _crackAtFlag = -1f;
        private Vector3 _breachPos;
        private Vector3 _breachOut;
        private ParticleSystem _vapor;
        private ParticleSystem _shards;
        private ParticleSystem _inrush;

        /// <summary>A burst pane is the event of the second half: by the clock or by the score.</summary>
        public static bool SecondHalf
        {
            get
            {
                var mm = MatchManager.Instance;
                if (mm == null || mm.Settings == null) return false;
                float time = mm.Settings.timeLimitSeconds > 1f ? mm.ElapsedPlayingSeconds / mm.Settings.timeLimitSeconds : 0f;
                int lead = Mathf.Max(mm.GetTeamScore(TeamId.Alpha), mm.GetTeamScore(TeamId.Bravo));
                return Mathf.Max(time, lead / (float)Mathf.Max(1, mm.ScoreLimit)) >= 0.5f;
            }
        }

        /// <summary>A round hit a pane. Only the deciding PC counts; the others are told each step.</summary>
        public void Harm(MoonDomePanel panel, int pane, float amount, Vector3 point)
        {
            if (NetWorld.Shows) return;
            var p = panel.panes[pane];
            float now = Time.time;
            p.stress = Mathf.Max(0f, p.stress - Mathf.Max(0f, now - p.last - HealsAfter) * Heals) + Mathf.Max(0f, amount);
            p.total += Mathf.Max(0f, amount);
            p.last = now;
            int step = p.stress >= BurstAt && SecondHalf ? 3 : p.total >= CrazeAt ? 2 : p.total >= StarAt ? 1 : 0;
            if (step > p.step) Step(panel, pane, step, point);
        }

        /// <summary>Every blast of the game (grenade, drum): close to a pane it bursts it in the second half, farther it cracks.</summary>
        public static void OnBlast(Vector3 at, float power)
        {
            if (NetWorld.Shows) return;
            foreach (var d in MoonStructures.Domes)
            {
                if (d == null || d.panels == null || (at - d.center).sqrMagnitude > (d.radius + BlastReach + 2f) * (d.radius + BlastReach + 2f)) continue;
                foreach (var panel in d.panels)
                    for (int i = 0; i < panel.panes.Count; i++)
                    {
                        var p = panel.panes[i];
                        float far = Vector3.Distance(at, p.mid);
                        if (p.step >= 3 || far > BlastReach * power) continue;
                        // nothing between the blast and the pane but glass: no crack through walls or from across the dome
                        if (Physics.Linecast(at, Vector3.Lerp(p.mid, at, 0.12f), LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
                        int step = far <= BlastKills * power && SecondHalf ? 3 : far <= BlastKills * power + 1f ? 2 : 1;
                        if (step > p.step) d.Step(panel, i, step, Vector3.Lerp(p.mid, at, 0.15f));
                    }
            }
        }

        private void Step(MoonDomePanel panel, int pane, int step, Vector3 point)
        {
            Apply(panel.quad, pane, step, point, false);
            if (NetWorld.Decides) NetWorld.DomePane(MoonStructures.Domes.IndexOf(this), panel.quad, pane, step, point);
        }

        /// <summary>The step of a pane as it is shown on every PC; <paramref name="quiet"/>: it happened before this player came.</summary>
        public void Apply(int quad, int pane, int step, Vector3 point, bool quiet)
        {
            if (panels == null || quad < 0 || quad >= panels.Length || pane < 0 || pane >= panels[quad].panes.Count) return;
            var panel = panels[quad];
            if (step <= panel.panes[pane].step) return;
            panel.Show(pane, step, point);
            if (!quiet) MoonAmbience.PlayCrack(panel.panes[pane].mid);
            if (State == 0) { State = 1; Debug.Log($"[LR2] MOON dome cracked: {domeName} at t={Time.timeSinceLevelLoad:F0}"); }
            if (step == 3 && State < 2) TriggerBreach(panel.panes[pane].mid, quiet);
        }

        private void TriggerBreach(Vector3 hole, bool quiet)
        {
            State = 2;
            _breachedAt = quiet ? -100f : Time.time;
            _breachPos = hole;
            _breachOut = (_breachPos - center).normalized;
            if (airVolume != null) airVolume.SetPressurized(false);

            if (normalLights != null)
                for (int i = 0; i < normalLights.Length; i++)
                    if (normalLights[i] != null) normalLights[i].enabled = false;
            if (emergencyLights != null)
                for (int i = 0; i < emergencyLights.Length; i++)
                    if (emergencyLights[i] != null) emergencyLights[i].enabled = true;
            var shot = LR2Edition.Research ? LR2RunFlags.Text("-lr2MoonBreachShot", null) : null;
            if (!string.IsNullOrEmpty(shot)) StartCoroutine(BreachShot(shot, quiet));
            if (quiet)
            {
                Debug.Log($"[LR2] MOON dome found breached: {domeName} hole {_breachPos.ToString("F1")}");
                return;
            }

            SpawnVaporPlume();
            SpawnInrush();
            SpawnGlassShards();
            MoonAmbience.PlayDecompression(_breachPos);
            Debug.Log($"[LR2] MOON dome breached: {domeName} (air venting) at t={Time.timeSinceLevelLoad:F0} hole {_breachPos.ToString("F1")}");
        }

        // test: the same fixed view of the hole on every PC, 1.5 s and 9 s after the breach (or after joining)
        private System.Collections.IEnumerator BreachShot(string folder, bool quiet)
        {
            System.IO.Directory.CreateDirectory(folder);
            // inside the dome, 3.8 m short of the hole and level with it (the life support stack fills the middle)
            var from = _breachPos + (new Vector3(center.x, _breachPos.y, center.z) - _breachPos).normalized * 3.8f;
            for (int n = 0; n < 2; n++)
            {
                yield return new WaitForSeconds(n == 0 ? (quiet ? 6f : 1.5f) : 7.5f);
                var go = new GameObject("BreachShotCamera");
                go.transform.SetPositionAndRotation(from, Quaternion.LookRotation(_breachPos - from));
                var cam = go.AddComponent<Camera>();
                cam.depth = 90f;
                cam.fieldOfView = 70f;
                for (int f = 0; f < 40; f++) yield return null;     // exposure and history settle
                ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(folder, n == 0 ? "breach_early.png" : "breach_late.png"));
                for (int f = 0; f < 3; f++) yield return null;
                Destroy(go);
            }
        }

        private void SpawnVaporPlume()
        {
            var mat = MoonBreachFx.Puff;
            if (mat == null) return;
            var go = new GameObject("BreachVapor");
            go.transform.SetParent(transform, false);
            go.transform.SetPositionAndRotation(_breachPos, Quaternion.LookRotation(_breachOut));
            _vapor = go.AddComponent<ParticleSystem>();
            var main = _vapor.main;
            main.loop = true;
            main.duration = 6f;
            main.maxParticles = 240;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 1.3f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(5f, 16f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.8f, 2.8f);
            main.startColor = new Color(0.78f, 0.8f, 0.82f, 0.6f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, 6.28f);
            MoonBreachFx.Fade(_vapor);
            var sh = _vapor.shape;
            sh.shapeType = ParticleSystemShapeType.Cone;
            sh.angle = 26f;
            sh.radius = 0.8f;
            var em = _vapor.emission;
            em.rateOverTime = 150f;
            _vapor.GetComponent<ParticleSystemRenderer>().sharedMaterial = mat;
        }

        // the air of the room rushing to the hole: streaks of mist that start around it, inside, and fly into it
        private void SpawnInrush()
        {
            var mat = MoonBreachFx.Puff;
            if (mat == null) return;
            var go = new GameObject("BreachInrush");
            go.transform.SetParent(transform, false);
            go.transform.position = _breachPos - _breachOut * 0.4f;
            _inrush = go.AddComponent<ParticleSystem>();
            var main = _inrush.main;
            main.loop = true;
            main.duration = 6f;
            main.maxParticles = 160;
            main.startLifetime = 0.45f;
            main.startSpeed = -8f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.45f);
            main.startColor = new Color(0.8f, 0.82f, 0.84f, 0.5f);
            MoonBreachFx.Fade(_inrush);
            var sh = _inrush.shape;
            sh.shapeType = ParticleSystemShapeType.Sphere;
            sh.radius = 3.6f;
            sh.radiusThickness = 0.3f;
            var em = _inrush.emission;
            em.rateOverTime = 220f;
            var r = _inrush.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.velocityScale = 0.09f;
            r.lengthScale = 2.2f;
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        private void SpawnGlassShards()
        {
            var mat = MoonBreachFx.Sliver;
            if (mat == null) return;
            var go = new GameObject("BreachShards");
            go.transform.SetParent(transform, false);
            go.transform.SetPositionAndRotation(_breachPos, Quaternion.LookRotation(_breachOut));
            _shards = go.AddComponent<ParticleSystem>();
            var main = _shards.main;
            main.loop = false;
            main.duration = 0.25f;
            main.maxParticles = 140;
            main.gravityModifier = LR2World.Gravity / 9.81f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.5f, 6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 11f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.02f, 0.2f);
            main.startColor = new Color(0.7f, 0.82f, 0.86f, 0.95f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, 6.28f);
            var spin = _shards.rotationOverLifetime;
            spin.enabled = true;
            spin.z = new ParticleSystem.MinMaxCurve(-7f, 7f);
            var em = _shards.emission;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, 130) });
            var r = _shards.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        // not in Awake: the dome is not yet told there which one it is
        private void Start()
        {
            if (isAtrium && LR2Edition.Research) _crackAtFlag = LR2RunFlags.Number("-lr2MoonCrackAt", -1f);
            // for pictures: a starred, a crazed and a burst pane side by side on the grow dome
            if (domeName == "Dome_A_Hab" && LR2Edition.Research && LR2RunFlags.HasFlag("-lr2MoonGlassShow")) Invoke(nameof(ShowGlass), 3f);
        }

        private void ShowGlass()
        {
            var at = new[] { new Vector3(-7f, 2.4f, 2.5f), new Vector3(-7f, 2.4f, -1f), new Vector3(-5.5f, 3f, -4.5f) };
            for (int step = 1; step <= 3; step++)
            {
                Vector3 want = center + at[step - 1];
                int quad = -1, pane = -1;
                float best = float.MaxValue;
                for (int q = 0; q < panels.Length; q++)
                {
                    int i = panels[q].Nearest(want);
                    if (i < 0 || (panels[q].panes[i].mid - want).sqrMagnitude >= best) continue;
                    best = (panels[q].panes[i].mid - want).sqrMagnitude; quad = q; pane = i;
                }
                if (quad >= 0) Apply(quad, pane, step, panels[quad].panes[pane].mid, false);
            }
        }

        private void Update()
        {
            if (State < 2 && _crackAtFlag >= 0f && isAtrium)
            {
                var mm = MatchManager.Instance;
                float elapsed = mm != null ? mm.ElapsedPlayingSeconds : Time.timeSinceLevelLoad;
                if (elapsed >= _crackAtFlag && panels != null && panels.Length > 0)
                {
                    _crackAtFlag = -1f;
                    int i = panels[0].Nearest(panels[0].at);
                    // by the deciding PC's path, so that in a network match the others are told, as with a real burst
                    if (i >= 0 && !NetWorld.Shows) Step(panels[0], i, 3, panels[0].panes[i].mid);
                }
                return;
            }
            if (State < 2) return;

            float since = Time.time - _breachedAt;
            // Shut off vapor jet after 6 s when room reaches vacuum
            if (_vapor != null && since >= 6f)
            {
                var em = _vapor.emission;
                em.rateOverTime = 0f;
                if (_inrush != null) { var i2 = _inrush.emission; i2.rateOverTime = 0f; }
            }

            // Gentle 3 s outward decompression pull inside 6 m (never kills or flings unfairly)
            if (since < 3f)
            {
                var all = Combatant.All;
                for (int i = 0; i < all.Count; i++)
                {
                    var c = all[i];
                    if (c == null || !c.IsAlive) continue;
                    // only who is in the dome with the air: nobody outside is drawn to the hole through the other panes
                    Vector3 off = c.Position - center;
                    if (off.x * off.x + off.z * off.z > radius * radius) continue;
                    Vector3 toBreach = _breachPos - c.Position;
                    float dist = toBreach.magnitude;
                    if (dist < 0.4f || dist > 6f) continue;
                    var cc = c.GetComponent<CharacterController>();
                    if (cc != null && cc.enabled)
                    {
                        float pull = 3.2f * (1f - dist / 6f) * (1f - since / 3f);
                        cc.Move(toBreach.normalized * (pull * Time.deltaTime));
                    }
                }
            }

            // Pulse red emergency lights inside breached dome
            if (emergencyLights != null)
            {
                float pulse = 0.2f + 0.8f * Mathf.Pow(0.5f + 0.5f * Mathf.Sin(since * 5.2f), 2f);
                for (int i = 0; i < emergencyLights.Length; i++)
                    if (emergencyLights[i] != null) emergencyLights[i].intensity = 420000f * pulse;
            }
        }
    }
}
