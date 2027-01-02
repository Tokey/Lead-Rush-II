using System.Collections;
using LR2.Audio;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using UnityEngine;

namespace LR2.World
{
    public partial class LR2QABotRunner
    {
        partial void RulesWorld(SoldierController player, Vector3 at)
        {
            var r = LR2World.Current;
            Rule($"world {r.Name}: g {N(r.Gravity)} air {r.AirDensity} breathable {r.Breathable} sound {N(r.SoundFactor)} wind {N(r.Wind)} earthDefault {LR2World.IsEarthDefault}");
            Rule($"soldier gravity {N(LR2World.ScaleSoldierGravity(17f))}, jump speed of 5.2 = {N(LR2World.ScaleJumpVelocity(5.2f))}, air control x{N(LR2World.AirControlScale)}, slide brake x{N(LR2World.SlideFrictionScale)}");
            Rule($"dust gravity of -0.01/0/0.3: {N(LR2World.DustGravityModifier(-0.01f))} {N(LR2World.DustGravityModifier(0f))} {N(LR2World.DustGravityModifier(0.3f))}, smoke buoyancy {N(LR2World.BuoyancyScale)}, wind now {N(WeatherSystem.Wind)}, speed of sound {LR2World.SpeedOfSound:0}");
            Rule($"fire burns here {LR2World.SupportsFireAt(at)}");

            // what a sound does at a distance: level and low pass of the voice the game makes for it
            var clip = AudioClip.Create("rules", 22050, 1, 22050, false);
            Vector3 ears = LR2Audio.ListenerPosition;
            void Hear(string tag)
            {
                foreach (var cat in new[] { AudioCategory.Weapons, AudioCategory.Footsteps })
                    foreach (float d in new[] { 2f, 10f, 30f, 80f })
                    {
                        var src = LR2Audio.PlayClip(clip, ears + Vector3.forward * d, 1f, 1f, 3f, 200f, 1f, cat, 10, 0f, null, true);
                        if (src == null) { Rule($"sound {tag} {cat} {d:0} m: culled"); continue; }
                        var lp = src.GetComponent<AudioLowPassFilter>();
                        Rule($"sound {tag} {cat} {d:0} m: volume {N(src.volume)}, low pass {(lp != null && lp.enabled ? lp.cutoffFrequency.ToString("0") : "off")} Hz");
                        src.Stop();
                    }
                var own = LR2Audio.PlaySuitOwn(clip, 0.5f);
                if (own != null) { Rule($"sound {tag} own suit: volume {N(own.volume)}"); own.Stop(); }
            }
            Hear("outside");
            if (!LR2World.Breathable)
            {
                var go = new GameObject("rules air");
                go.transform.position = ears;
                var box = go.AddComponent<LR2AirVolume>();
                box.size = new Vector3(8f, 6f, 8f);
                Rule($"in a pressure room: fire burns {LR2World.SupportsFireAt(ears)}, breathable {LR2AirVolume.BreathableAt(ears)}, sound at ears {N(LR2AirVolume.SoundAt(ears))}, 6 m out {N(LR2AirVolume.SoundAt(ears + Vector3.forward * 6f))}");
                go.SetActive(false);
                Destroy(go);
            }
        }

        private IEnumerator RulesSuit(SoldierController player, Vector3 at)
        {
            var suit = player.Suit;
            var me = player.GetComponent<Combatant>();
            if (suit == null || !suit.SuitActive) { Rule("suit: asleep"); yield break; }
            _cmd = new SoldierInput { absoluteLook = true };
            player.Teleport(at, 0f);
            yield return new WaitForSeconds(1f);
            yield return Snap("suit_hud");
            player.Health.MaxHealth = 100f; player.Health.Heal(100f);
            void Hit(float amount)
            {
                var info = new DamageInfo { amount = amount, type = DamageType.Bullet, zone = HitZone.UpperTorso, weaponName = "Rifle", point = player.transform.position + Vector3.up, normal = Vector3.forward, direction = Vector3.back };
                player.Health.ApplyDamage(ref info);
            }
            Hit(25f);
            float began = Time.time, next = 0f;
            bool shot = false;
            while (Time.time - began < 8f)
            {
                float t = Time.time - began;
                if (t >= next) { Rule($"suit one hit t={N(t)}: air {suit.AirSupply:0.0} leaking {suit.IsLeaking} left {N(suit.LeakRemaining)} kPa {N(suit.AmbientPressureKpa)} health {player.Health.Current:0}"); next += 1f; }
                if (!shot && t > 0.8f) { shot = true; yield return Snap("suit_leak"); }
                yield return null;
            }
            // hit again and again: the air may run out, the man may not die of it
            for (int i = 0; i < 40; i++)
            {
                player.Health.Heal(100f);
                Hit(10f);
                yield return new WaitForSeconds(0.5f);
                if (suit.AirSupply <= 0.01f) break;
            }
            yield return Snap("suit_empty");
            player.Health.Heal(100f); Hit(5f);
            yield return new WaitForSeconds(8f);
            Rule($"suit after many hits: air {suit.AirSupply:0.0} leaking {suit.IsLeaking} health {player.Health.Current:0} alive {player.Health.IsAlive}");
            player.Health.MaxHealth = 1000f; player.Health.Heal(1000f);
        }
    }
}
