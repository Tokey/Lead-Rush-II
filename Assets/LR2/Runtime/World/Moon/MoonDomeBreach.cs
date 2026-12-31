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

        public float maxHealth = 120f;
        public int State { get; private set; } // 0 intact, 1 cracked, 2 breached

        private float _hp;
        private float _breachedAt = -1f;
        private float _crackAtFlag = -1f;
        private Vector3 _breachPos;
        private Vector3 _breachOut;
        private ParticleSystem _vapor;
        private ParticleSystem _shards;
        private ParticleSystem _inrush;

        private void Awake()
        {
            _hp = maxHealth;
        }

        public void DamagePanel(MoonDomePanel panel, float amount)
        {
            if (State >= 2 || NetWorld.On) return;      // damage of domes is not sent: in net games they stay whole
            _hp -= Mathf.Max(0f, amount);
            if (State == 0 && _hp <= maxHealth * 0.55f)
            {
                State = 1;
                SwapPanelsToCracked();
                MoonAmbience.PlayCrack(panel.at);
                Debug.Log($"[LR2] MOON dome cracked: {domeName}");
            }
            if (_hp <= 0f)
            {
                TriggerBreach(panel);
            }
        }

        private void SwapPanelsToCracked()
        {
            if (panels == null) return;
            var cracked = MoonMaterials.Get(MoonMat.GlassCracked);
            for (int i = 0; i < panels.Length; i++)
                if (panels[i] != null && panels[i].panelRenderer != null)
                    panels[i].panelRenderer.sharedMaterial = cracked;
        }

        private void TriggerBreach(MoonDomePanel panel)
        {
            State = 2;
            _breachedAt = Time.time;
            _breachPos = panel != null ? panel.at : center + Vector3.up * 4f;
            _breachOut = (_breachPos - center).normalized;

            if (panel != null) { _breachPos = panel.Shatter(); _breachOut = (_breachPos - center).normalized; }
            if (airVolume != null) airVolume.SetPressurized(false);

            if (normalLights != null)
                for (int i = 0; i < normalLights.Length; i++)
                    if (normalLights[i] != null) normalLights[i].enabled = false;
            if (emergencyLights != null)
                for (int i = 0; i < emergencyLights.Length; i++)
                    if (emergencyLights[i] != null) emergencyLights[i].enabled = true;

            SpawnVaporPlume();
            SpawnInrush();
            SpawnGlassShards();
            MoonAmbience.PlayDecompression(_breachPos);
            Debug.Log($"[LR2] MOON dome breached: {domeName} (air venting) at t={Time.timeSinceLevelLoad:F0} hole {_breachPos.ToString("F1")}");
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
            if (isAtrium) _crackAtFlag = LR2RunFlags.Number("-lr2MoonCrackAt", -1f);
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
                    TriggerBreach(panels[0]);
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
                    if (emergencyLights[i] != null) emergencyLights[i].intensity = 1400000f * pulse;
            }
        }
    }
}
