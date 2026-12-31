using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using LR2.Audio;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using LR2.Game;
using LR2.UI;
using LR2.Weapons;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    /// <summary>
    /// The B436 tweaks staged one after another for a check without a person: <c>-lr2TweakProbe &lt;map scene&gt;</c> plays a match against
    /// bots that stand still, with a made-up mouse and keyboard, and writes a STEP line before each scene. With <c>-lr2SoundLog</c> and
    /// <c>-lr2TweakLog</c> the player log then says what was heard and what fired. Pictures go to <c>-lr2OutDir</c>.
    /// <c>-lr2TweakFlags</c> plays a flag match (the zone cues), else free for all.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public sealed class LR2TweakProbe : MonoBehaviour
    {
        private Mouse _mouse;
        private Keyboard _keyboard;
        private SoldierController _me;
        private Combatant _meC, _bot;
        private readonly List<Combatant> _bots = new List<Combatant>();
        private string _out;

        /// <summary>Asked for by the main menu (a swapped-in runtime runs no new load-time methods).</summary>
        internal static void TryStartFromMenu()
        {
            if (!LR2Edition.Research || !LR2RunFlags.HasFlag("-lr2TweakProbe") || FindAnyObjectByType<LR2TweakProbe>() != null) return;
            var go = new GameObject("[LR2 TweakProbe]");
            DontDestroyOnLoad(go);
            go.AddComponent<LR2TweakProbe>();
        }

        private static void Step(string what) => Debug.Log(FormattableString.Invariant($"[LR2] STEP t={Time.time:F2} {what}"));
        private static void Say(string what) => Debug.Log(FormattableString.Invariant($"[LR2] PROBE t={Time.time:F2} {what}"));
        private static WaitForSeconds Wait(float s) => new WaitForSeconds(s);

        private IEnumerator Start()
        {
            Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
            _out = LR2RunFlags.Text("-lr2OutDir", Application.persistentDataPath);
            string scene = LR2RunFlags.Text("-lr2TweakProbe", "LR2_Deadsector");
            bool flags = LR2RunFlags.HasFlag("-lr2TweakFlags");
            for (int i = 0; i < 5; i++) yield return null;
            SkirmishSetup.Active = true;
            SkirmishSetup.PlayerSpectates = false;
            SkirmishSetup.BlindMode = false;
            bool spots = LR2RunFlags.HasFlag("-lr2TweakSpots");
            SkirmishSetup.Mode = flags ? GameModeType.CaptureTheFlag : GameModeType.FreeForAll;
            SkirmishSetup.Bots.Clear();
            for (int i = 0; i < 3; i++) SkirmishSetup.Bots.Add(new SkirmishBot { team = flags ? TeamId.Bravo : TeamId.None, difficulty = 1 });
            var rules = ScriptableObject.CreateInstance<MatchSettings>();
            rules.mode = SkirmishSetup.Mode;
            rules.scoreLimit = 100;
            rules.timeLimitSeconds = 900f;
            rules.countdownSeconds = 2f;
            rules.spawnOrbs = spots;
            LR2Session.PendingSettings = rules;
            yield return SceneManager.LoadSceneAsync(scene);
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            _mouse = InputSystem.AddDevice<Mouse>("LR2ProbeMouse");
            _keyboard = InputSystem.AddDevice<Keyboard>("LR2ProbeKeyboard");
            while (MatchManager.Instance == null || MatchManager.Instance.State != MatchState.Playing || Combatant.FindLocalPlayer() == null) yield return null;
            Cursor.lockState = CursorLockMode.Locked;
            LR2InputProbe.Driving = true;
            _meC = Combatant.FindLocalPlayer();
            _me = _meC.GetComponent<SoldierController>();
            yield return null;
            StillBots();
            var run = spots ? Spots() : flags ? Flags() : Scenes();
            yield return run;
            Step("end");
            yield return Wait(1f);
            Application.Quit();
        }

        private void Update()
        {
            // a window that lost the pointer reads no look input
            if (LR2InputProbe.Driving && Cursor.lockState != CursorLockMode.Locked && Time.timeScale > 0f) Cursor.lockState = CursorLockMode.Locked;
        }

        private void StillBots()
        {
            _bots.Clear();
            foreach (var c in Combatant.All)
            {
                if (c == null || c == _meC || c.GetComponent<SoldierController>() == null) continue;
                foreach (var b in c.GetComponents<LR2.AI.BotController>()) b.enabled = false;
                var agent = c.GetComponent<UnityEngine.AI.NavMeshAgent>();
                if (agent != null) agent.enabled = false;
                _bots.Add(c);
            }
            _bot = _bots.Count > 0 ? _bots[0] : null;
            Say("bots " + _bots.Count);
        }

        // ------------------------------------------------------------------ made-up keys and mouse

        private readonly HashSet<Key> _held = new HashSet<Key>();
        private void SendKeys()
        {
            var state = new KeyboardState();
            foreach (var k in _held) state.Set(k, true);
            InputSystem.QueueStateEvent(_keyboard, state);
        }
        private void Down(Key k) { _held.Add(k); SendKeys(); }
        private void Up(Key k) { _held.Remove(k); SendKeys(); }
        private IEnumerator Tap(Key k) { Down(k); yield return null; yield return null; Up(k); yield return null; }
        private void Buttons(bool left, bool right, Vector2 scroll = default)
        {
            var m = new MouseState { scroll = scroll };
            if (left) m = m.WithButton(MouseButton.Left);
            if (right) m = m.WithButton(MouseButton.Right);
            InputSystem.QueueStateEvent(_mouse, m);
        }
        private IEnumerator Hold(float seconds) { Buttons(true, false); yield return Wait(seconds); Buttons(false, false); yield return null; }

        // ------------------------------------------------------------------ helpers

        private void Put(SoldierController who, Vector3 at, float yaw)
        {
            var cc = who.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            who.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f));
            if (cc != null) cc.enabled = true;
            Set(who, "Yaw", yaw);
        }

        private static void Set(object o, string name, object value)
        {
            var p = o.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (p != null && p.CanWrite) p.SetValue(o, value);
        }

        private static object Call(object o, string name, params object[] args)
        {
            var m = o.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (m == null) { Say("no method " + name); return null; }
            return m.Invoke(o, args);
        }

        private void Hurt(Combatant victim, float amount, DamageType type, Combatant by)
        {
            var info = new DamageInfo
            {
                amount = amount, type = type, attacker = by, weaponName = "probe", point = victim.transform.position + Vector3.up * 1.3f,
                direction = by != null ? (victim.transform.position - by.transform.position).normalized : Vector3.down,
                normal = Vector3.up, distance = 8f
            };
            victim.GetComponent<Health>().ApplyDamage(ref info);
        }

        private void Shot(string name)
        {
            Directory.CreateDirectory(_out);
            ScreenCapture.CaptureScreenshot(Path.Combine(_out, name + ".png"));
        }

        private IEnumerator Ready()
        {
            while (_me.IsDead) yield return null;
            Cursor.lockState = CursorLockMode.Locked;
            yield return Wait(0.6f);
        }

        /// <summary>The bot 7 m before the player on open ground.</summary>
        private void Face(Combatant bot, float metres)
        {
            Vector3 way = _me.transform.forward;
            Vector3 at = _me.transform.position + way * metres;
            if (UnityEngine.AI.NavMesh.SamplePosition(at, out var hit, 4f, UnityEngine.AI.NavMesh.AllAreas)) at = hit.position;
            Put(bot.GetComponent<SoldierController>(), at, Quaternion.LookRotation(-way).eulerAngles.y);
        }

        private float DrawnMoveMax;
        private void LateUpdate()
        {
            var rig = _me != null ? _me.GetComponentInChildren<BodycamRig>() : null;
            if (rig != null) DrawnMoveMax = Mathf.Max(DrawnMoveMax, rig.DrawnMove.magnitude);
        }

        // ------------------------------------------------------------------ the scenes

        private IEnumerator Scenes()
        {
            Step("15 shield: a fresh spawn is shot at");
            _me.Respawn(_me.transform.position, _me.Yaw);
            yield return Wait(0.3f);
            Shot("15_protected");
            Hurt(_meC, 20f, DamageType.Bullet, _bot);
            yield return null; yield return null;
            Shot("15_blocked");
            var health = _me.Health;
            while (health.IsInvulnerable) yield return null;
            yield return Wait(0.5f);

            Step("T8 armour-only hit");
            Hurt(_meC, 12f, DamageType.Bullet, _bot);
            yield return Wait(0.6f);
            Step("T8 fall damage");
            Hurt(_meC, 20f, DamageType.Fall, null);
            yield return Wait(0.6f);
            Step("27 hit with camera shake 1, then 0");
            float shake = LR2Settings.CameraShake;
            LR2Settings.CameraShake = 1f;
            yield return Wait(0.5f);
            DrawnMoveMax = 0f;
            Hurt(_meC, 30f, DamageType.Bullet, _bot);
            yield return Wait(0.5f);
            Say("drawn move after hit, shake 1: " + DrawnMoveMax.ToString("F4"));
            yield return Wait(0.7f);
            LR2Settings.CameraShake = 0f;
            DrawnMoveMax = 0f;
            Hurt(_meC, 30f, DamageType.Bullet, _bot);
            yield return Wait(0.5f);
            Say("drawn move after hit, shake 0: " + DrawnMoveMax.ToString("F4"));
            LR2Settings.CameraShake = shake;
            Step("T8/19 low health, heartbeat, then regeneration");
            float waited = 0f;
            while (!health.IsRegenerating && waited < 12f) { waited += Time.deltaTime; yield return null; }
            yield return Wait(0.4f);
            Shot("19_regen");
            Say("regenerating " + health.IsRegenerating + " health " + health.Current.ToString("F0"));
            yield return Wait(4f);

            Step("T2 reload, then a reload broken off by a swap");
            _me.Respawn(_me.transform.position, _me.Yaw);
            yield return Ready();
            yield return Hold(0.4f);
            yield return Wait(0.5f);
            yield return Tap(Key.R);
            yield return Wait(3.5f);
            yield return Hold(0.3f);
            yield return Wait(0.3f);
            yield return Tap(Key.R);
            yield return Wait(0.7f);
            Step("T2 swap in the middle of the reload");
            yield return Tap(Key.Digit2);
            yield return Wait(1.5f);
            Step("T2 fire selector on the pistol (semi only)");
            Say("item " + _me.ActiveItem.DisplayName);
            yield return Tap(Key.B);
            yield return Wait(0.6f);
            yield return Tap(Key.Digit1);
            yield return Wait(1.2f);
            Step("T2 fire selector on the rifle");
            Say("item " + _me.ActiveItem.DisplayName);
            yield return Tap(Key.B);
            yield return Wait(0.6f);
            yield return Tap(Key.B);
            yield return Wait(0.6f);

            Step("T4 full auto for 0.8 s, then release");
            var gun = _me.ActiveFirearm;
            yield return Hold(0.8f);
            yield return Wait(0.6f);

            Step("T3 last rounds");
            gun.NetSetAmmo(3, 0);
            yield return Hold(0.8f);
            yield return Wait(0.5f);
            Step("T3 dry fire in the sight");
            Buttons(false, true); yield return Wait(0.5f);
            Buttons(true, true); yield return Wait(0.2f);
            Buttons(false, true); yield return Wait(0.4f);
            Buttons(false, false); yield return Wait(0.4f);
            Step("T3/T12 R with no reserve");
            yield return Tap(Key.R);
            yield return Wait(0.5f);
            Shot("T12_empty_reserve");
            gun.NetSetAmmo(30, 90);

            Step("T5 grenades until the pouch is empty");
            for (int i = 0; i < 4; i++)
            {
                Say("grenades " + _me.GrenadesLeft);
                yield return Tap(Key.G);
                yield return Wait(2.2f);
                if (_me.GrenadesLeft == 0 && i >= 2) break;
            }
            Step("T5 empty pouch");
            yield return Tap(Key.G);
            yield return Wait(3f);
            _me.Respawn(_me.transform.position, _me.Yaw);
            yield return Ready();

            Step("T6 crouch, prone, crawl");
            yield return Tap(Key.C);
            yield return Wait(0.8f);
            yield return Tap(Key.Z);
            yield return Wait(1.5f);
            DrawnMoveMax = 0f;
            Step("28 prone crawl for 3 s");
            Down(Key.W); yield return Wait(3f); Up(Key.W);
            Say("drawn move max while crawling: " + DrawnMoveMax.ToString("F4") + " stance " + _me.Movement.Stance);
            Step("29 rounds fired lying down (soft cases)");
            yield return Hold(1.2f);
            yield return Wait(5f);
            Step("T6 up from prone to crouch");
            yield return Tap(Key.C);
            yield return Wait(1f);
            yield return Tap(Key.C);
            yield return Wait(1.2f);
            Step("T6 jump and land");
            yield return Tap(Key.Space);
            yield return Wait(1.5f);

            Step("24 sprint for 6 s, then stand and get the wind back");
            Vector3 home = _me.transform.position;
            float yaw = _me.Yaw;
            for (int i = 0; i < 6; i++)
            {
                Down(Key.W); Down(Key.LeftShift);
                yield return Wait(1f);
                if (i % 2 == 1) { yaw += 180f; Put(_me, _me.transform.position, yaw); }
            }
            Up(Key.W); Up(Key.LeftShift);
            yield return Wait(6f);
            Put(_me, home, _me.Yaw);
            yield return Wait(0.5f);

            Step("20 quick knife");
            yield return Tap(Key.F);
            yield return Wait(2f);
            Step("31 inspect, the three attachment keys, inspect off, sight key");
            yield return Tap(Key.I);
            yield return Wait(1f);
            yield return Tap(Key.Digit1); yield return Wait(0.6f);
            yield return Tap(Key.Digit2); yield return Wait(0.6f);
            yield return Tap(Key.Digit3); yield return Wait(0.6f);
            yield return Tap(Key.I);
            yield return Wait(1.2f);
            yield return Tap(Key.N);
            yield return Wait(0.6f);
            Step("8 swap three times");
            for (int i = 0; i < 3; i++) { yield return Tap(Key.Digit2); yield return Wait(1f); yield return Tap(Key.Digit1); yield return Wait(1f); }

            Step("T11 wheel up, then wheel down");
            Say("item " + _me.ActiveItem.DisplayName);
            Buttons(false, false, new Vector2(0f, 120f)); yield return null; Buttons(false, false); yield return Wait(1.2f);
            Say("after up: " + _me.ActiveItem.DisplayName);
            Buttons(false, false, new Vector2(0f, -120f)); yield return null; Buttons(false, false); yield return Wait(1.2f);
            Say("after down: " + _me.ActiveItem.DisplayName);
            Buttons(false, false, new Vector2(0f, -120f)); yield return null; Buttons(false, false); yield return Wait(1.2f);
            Say("after down again: " + _me.ActiveItem.DisplayName);
            yield return Tap(Key.Digit1);
            yield return Wait(1f);
            Step("T11 laser key twice");
            yield return Tap(Key.L); yield return Wait(0.5f);
            yield return Tap(Key.L); yield return Wait(0.5f);
            Step("T11 aim as a switch: aim on, then sprint");
            bool toggle = LR2Settings.ToggleAim;
            LR2Settings.ToggleAim = true;
            Buttons(false, true); yield return null; yield return null; Buttons(false, false); yield return Wait(0.6f);
            Say("aiming " + _me.IsAiming);
            Down(Key.W); Down(Key.LeftShift); yield return Wait(0.8f);
            Say("sprinting " + _me.IsSprinting + " aiming " + _me.IsAiming);
            Up(Key.LeftShift); yield return Wait(0.6f); Up(Key.W);
            Say("after the sprint aiming " + _me.IsAiming);
            LR2Settings.ToggleAim = toggle;
            yield return Wait(0.5f);
            Step("T11 order wheel, then Esc");
            var menus = FindAnyObjectByType<GameMenuController>();
            Down(Key.V); yield return Wait(0.4f);
            Say("wheel open " + OrderWheel.IsOpen);
            yield return Tap(Key.Escape);
            yield return new WaitForSecondsRealtime(0.4f);
            Say("after Esc: wheel open " + OrderWheel.IsOpen + " paused " + (menus != null && menus.IsPaused));
            Up(Key.V);
            if (menus != null && menus.IsPaused) menus.Resume();
            yield return Wait(0.5f);

            Step("30/T12 scoreboard");
            Down(Key.Tab); yield return Wait(0.8f);
            Shot("30_scoreboard");
            yield return Wait(0.3f); Up(Key.Tab);
            yield return Wait(0.3f);
            Step("T12 full map");
            yield return Tap(Key.M); yield return Wait(0.8f);
            Shot("T12_fullmap");
            yield return Tap(Key.M); yield return Wait(0.4f);

            yield return Crates();
            yield return Cables();
            yield return Props();
            yield return Lamps();
            yield return Mantle();

            Step("T10 ambience outdoors and indoors");
            foreach (var env in FindObjectsByType<AudioSource>(FindObjectsInactive.Exclude))
                if (env.loop && env.spatialBlend < 0.1f && env.clip != null)
                    Say($"loop {env.clip.name} vol {env.volume:F2} lpf {(env.TryGetComponent(out AudioLowPassFilter f) && f.enabled ? f.cutoffFrequency : -1f):F0} indoor {LR2Audio.ListenerIndoorBlend:F2}");
            Vector3 roofed = FindRoof();
            if (roofed != Vector3.zero)
            {
                Put(_me, roofed, _me.Yaw);
                yield return Wait(2.5f);
                foreach (var env in FindObjectsByType<AudioSource>(FindObjectsInactive.Exclude))
                    if (env.loop && env.spatialBlend < 0.1f && env.clip != null)
                        Say($"loop {env.clip.name} vol {env.volume:F2} lpf {(env.TryGetComponent(out AudioLowPassFilter f) && f.enabled ? f.cutoffFrequency : -1f):F0} indoor {LR2Audio.ListenerIndoorBlend:F2}");
                Put(_me, home, _me.Yaw);
            }
            else Say("no roofed spot found");

            Step("T7 ears ringing, then respawn");
            LR2GunAudio.OnExplosionNearListener(_me.transform.position + _me.transform.forward * 3f, 3f);
            yield return Wait(0.3f);
            Say("muffle cutoff before respawn " + Muffle());
            _me.Respawn(_me.transform.position, _me.Yaw);
            yield return null;
            Say("muffle cutoff after respawn " + Muffle());
            yield return Ready();

            Step("T1 a bot dies and drops its rifle");
            Face(_bot, 6f);
            var botHealth = _bot.GetComponent<Health>();
            while (botHealth.IsInvulnerable) yield return null;
            yield return Wait(0.5f);
            Hurt(_bot, 500f, DamageType.Bullet, _meC);
            yield return Wait(4f);

            yield return Killcam(false);
            yield return Killcam(true);
            yield return Spectator();
        }

        private string Muffle()
        {
            var p = typeof(LR2Audio).GetProperty("MuffleCutoffFloor", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            return p != null ? ((float)p.GetValue(null)).ToString("F0") : "?";
        }

        private Vector3 FindRoof()
        {
            Vector3 from = _me.transform.position;
            for (float r = 4f; r <= 60f; r += 4f)
                for (int a = 0; a < 24; a++)
                {
                    Vector3 at = from + Quaternion.Euler(0f, a * 15f, 0f) * Vector3.forward * r;
                    if (!UnityEngine.AI.NavMesh.SamplePosition(at, out var hit, 2f, UnityEngine.AI.NavMesh.AllAreas)) continue;
                    if (Physics.Raycast(hit.position + Vector3.up * 1.6f, Vector3.up, 6f, LR2Layers.EnvironmentMask)
                        && Physics.Raycast(hit.position + Vector3.up * 1.6f, Vector3.forward, 6f, LR2Layers.EnvironmentMask)
                        && Physics.Raycast(hit.position + Vector3.up * 1.6f, Vector3.back, 6f, LR2Layers.EnvironmentMask)) return hit.position;
                }
            return Vector3.zero;
        }

        private IEnumerator Crates()
        {
            AmmoCrate ammo = null, frag = null;
            foreach (var c in AmmoCrate.All) if (c.IsGrenadeStation) frag = c; else ammo = c;
            if (ammo == null) { Say("no ammo crate on this map"); yield break; }
            Step("17 ammo crate: F when full");
            _me.Respawn(_me.transform.position, _me.Yaw);
            yield return Ready();
            Vector3 beside = ammo.transform.position + new Vector3(2.2f, 0f, 0f);
            Put(_me, beside, 270f);
            yield return Wait(0.5f);
            yield return Tap(Key.E);
            yield return Tap(Key.F);
            yield return Wait(1f);
            Step("17 ammo crate: take");
            _me.ActiveFirearm?.NetSetAmmo(10, 10);
            Put(_me, ammo.transform.position, 270f);
            yield return Wait(1.2f);
            Say("ready " + ammo.IsReady);
            Step("17 ammo crate: F while cooling");
            yield return Tap(Key.E);
            yield return Wait(0.6f);
            Put(_me, beside, 270f);
            yield return Wait(0.3f);
            Shot("17_cooling");
            Step("17 ammo crate: cooldown runs out");
            yield return Wait(ammo.Cooldown - 1.5f);
            Shot("17_ready");
            yield return Wait(2f);
            if (frag != null)
            {
                Step("17 grenade station");
                yield return Tap(Key.G);
                yield return Wait(2.5f);
                Say("grenades " + _me.GrenadesLeft);
                Put(_me, frag.transform.position, _me.Yaw);
                yield return Wait(0.12f);
                Shot("17_frags");
                yield return Wait(0.8f);
                Say("grenades " + _me.GrenadesLeft);
            }
        }

        private IEnumerator Cables()
        {
            var cables = LR2ShortCircuit.Cables;
            if (cables.Count == 0) { Say("no bare cable on this map"); yield break; }
            var field = typeof(LR2ShortCircuit).GetField("_end", BindingFlags.Instance | BindingFlags.NonPublic);
            var cable = cables[0];
            Vector3 end = (Vector3)field.GetValue(cable);
            Step("22 a bot stands at a bare cable");
            Put(_bot.GetComponent<SoldierController>(), end - Vector3.up * 0.3f, 0f);
            yield return Wait(3f);
        }

        private IEnumerator Props()
        {
            var seen = new HashSet<SurfaceType>();
            foreach (var p in FindObjectsByType<DestructibleProp>(FindObjectsInactive.Exclude))
            {
                if (p.explosive || !(p.surface == SurfaceType.Concrete || p.surface == SurfaceType.Plastic || p.surface == SurfaceType.Wood) || !seen.Add(p.surface)) continue;
                Step("23 break a " + p.surface + " prop: " + p.name);
                Vector3 at = p.transform.position;
                if (UnityEngine.AI.NavMesh.SamplePosition(at + Vector3.forward * 3f, out var hit, 4f, UnityEngine.AI.NavMesh.AllAreas)) Put(_me, hit.position, Quaternion.LookRotation(at - hit.position).eulerAngles.y);
                yield return Wait(0.6f);
                var info = new DamageInfo { amount = 5000f, type = DamageType.Bullet, attacker = _meC, point = at + Vector3.up * 0.4f, direction = _me.transform.forward, normal = -_me.transform.forward };
                p.ApplyDamage(ref info);
                yield return Wait(1f);
            }
            Say("surfaces broken " + string.Join(",", seen));
        }

        private IEnumerator Lamps()
        {
            var lamps = FindObjectsByType<LR2Lamp>(FindObjectsInactive.Exclude);
            if (lamps.Length == 0) { Say("no lamp on this map"); yield break; }
            Step("T9 break a lamp");
            var lamp = lamps[0];
            foreach (var l in lamps)
                if ((l.transform.position - _me.transform.position).sqrMagnitude < (lamp.transform.position - _me.transform.position).sqrMagnitude) lamp = l;
            Put(_me, _me.transform.position, Quaternion.LookRotation(Vector3.ProjectOnPlane(lamp.transform.position - _me.transform.position, Vector3.up)).eulerAngles.y);
            yield return Wait(0.5f);
            Call(lamp, "Break", lamp.transform.position, _me.transform.forward, "probe", _meC);
            yield return Wait(3f);
        }

        private IEnumerator Mantle()
        {
            Step("25 a climb over a ledge");
            _me.Respawn(_me.transform.position, _me.Yaw);
            yield return Ready();
            var move = _me.Movement;
            Vector3 home = _me.transform.position;
            var method = typeof(SoldierMovement).GetMethod("TryStartMantle", BindingFlags.Instance | BindingFlags.NonPublic);
            bool found = false;
            for (float r = 2f; r <= 40f && !found; r += 1f)
                for (int a = 0; a < 36 && !found; a++)
                {
                    Vector3 at = home + Quaternion.Euler(0f, a * 10f, 0f) * Vector3.forward * r;
                    if (!UnityEngine.AI.NavMesh.SamplePosition(at, out var hit, 0.6f, UnityEngine.AI.NavMesh.AllAreas)) continue;
                    for (int d = 0; d < 4 && !found; d++)
                    {
                        Put(_me, hit.position, d * 90f);
                        Physics.SyncTransforms();
                        found = (bool)method.Invoke(move, null);
                    }
                }
            if (!found) { Say("no ledge found"); Put(_me, home, _me.Yaw); yield break; }
            DrawnMoveMax = 0f;
            yield return Wait(1.5f);
            Say("mantle done state " + move.State + " drawn move max " + DrawnMoveMax.ToString("F4"));
            Put(_me, home, _me.Yaw);
            yield return Wait(0.5f);
        }

        private IEnumerator Killcam(bool skip)
        {
            Step(skip ? "16 killcam, left with the jump key" : "16 killcam, watched");
            _me.Respawn(_me.transform.position, _me.Yaw);
            yield return Ready();
            Face(_bot, 9f);
            while (_me.Health.IsInvulnerable) yield return null;
            yield return Wait(1f);
            Hurt(_meC, 500f, DamageType.Bullet, _bot);
            float t = 0f;
            while (!KillcamDirector.IsPlaying && t < 6f) { t += Time.deltaTime; yield return null; }
            float began = Time.time;
            Say("killcam playing " + KillcamDirector.IsPlaying);
            yield return Wait(0.7f);
            if (!skip)
            {
                Shot("16_bar_early");
                yield return Wait(0.9f);
                Shot("16_bar_later");
            }
            else yield return Tap(Key.Space);
            while (KillcamDirector.IsPlaying) yield return null;
            Say("killcam lasted " + (Time.time - began).ToString("F2") + " s, dead " + _me.IsDead);
            yield return Wait(0.2f);
            if (skip) Shot("16_after_skip");
            while (_me.IsDead) yield return null;
            Say("respawned " + (Time.time - began).ToString("F2") + " s after the killcam began");
            yield return Wait(1f);
        }

        private IEnumerator Spectator()
        {
            Step("T14/21/32 spectator");
            SpectatorCamera.Ensure();
            yield return Wait(0.5f);
            var cam = SpectatorCamera.Instance;
            if (cam == null) { Say("no spectator camera"); yield break; }
            var watched = _bot;
            Call(cam, "SetTarget", watched);
            cam.SetView((int)SpectatorCamera.ViewMode.Eye);
            yield return Wait(1.5f);
            Say("view " + cam.CurrentView + " heard first person " + watched.GetComponent<SoldierController>().IsHeardFirstPerson);
            Step("21 a round passes the watched soldier, then one hits him");
            var hp = watched.GetComponent<Health>();
            while (hp.IsInvulnerable) yield return null;
            var near = typeof(Ballistics).GetMethod("ProcessNearMisses", BindingFlags.Static | BindingFlags.NonPublic);
            Vector3 head = watched.HeadPosition;
            Vector3 side = watched.transform.right * 0.8f;
            near.Invoke(null, new object[] { _meC, head + side + watched.transform.forward * 20f, head + side - watched.transform.forward * 5f, false });
            yield return Wait(0.6f);
            Hurt(watched, 20f, DamageType.Bullet, _meC);
            yield return Wait(1f);
            Step("32 free flight: wheel up twice");
            cam.SetView((int)SpectatorCamera.ViewMode.Free);
            yield return Wait(0.3f);
            for (int i = 0; i < 2; i++) { Buttons(false, false, new Vector2(0f, 120f)); yield return null; Buttons(false, false); yield return Wait(0.3f); }
            Vector3 from = cam.transform.position;
            Down(Key.W); yield return Wait(1f); Up(Key.W);
            Say("free flight 1 s: " + Vector3.Distance(from, cam.transform.position).ToString("F1") + " m");
        }

        // ------------------------------------------------------------------ the spots of the H5 review, by picture

        private Camera _eye;
        private void Look(Vector3 from, Vector3 at, float fov = 55f)
        {
            if (_eye == null)
            {
                var go = new GameObject("Probe eye");
                _eye = go.AddComponent<Camera>();
                _eye.depth = 100f;
                _eye.nearClipPlane = 0.02f;
                go.AddComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData>();
            }
            _eye.enabled = true;
            _eye.fieldOfView = fov;
            _eye.transform.SetPositionAndRotation(from, Quaternion.LookRotation(at - from));
        }

        private IEnumerator Spots()
        {
            yield return Ready();
            _me.Health.MaxArmor = 0f;
            Step("posts: which lamps were never found on a wall, and are they lit after 25 s");
            yield return Wait(25f);
            var runner = typeof(LR2WarLights).GetField("s_runner", BindingFlags.Static | BindingFlags.NonPublic)?.GetValue(null);
            var list = runner == null ? null : runner.GetType().GetField("_posts", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(runner) as IList;
            if (list != null)
            {
                int all = 0, loose = 0, gone = 0, shown = 0;
                foreach (object o in list)
                {
                    var t = o.GetType();
                    bool held = (bool)t.GetField("held").GetValue(o), lost = (bool)t.GetField("gone").GetValue(o);
                    Vector3 at = (Vector3)t.GetField("at").GetValue(o), normal = (Vector3)t.GetField("normal").GetValue(o);
                    all++;
                    if (lost) gone++;
                    if (!held) loose++;
                    if (!held && !lost && shown < 3)
                    {
                        Look(at + normal * 3.2f + Vector3.down * 0.5f, at);
                        yield return Wait(1.2f);
                        Shot("spot_post_" + shown++);
                        yield return Wait(0.3f);
                    }
                }
                Say($"posts {all}, never on a wall {loose}, dark {gone}");
                int k = 0;
                foreach (object o in list)
                {
                    var t = o.GetType();
                    if (!(bool)t.GetField("held").GetValue(o)) continue;
                    Vector3 at = (Vector3)t.GetField("at").GetValue(o), normal = (Vector3)t.GetField("normal").GetValue(o);
                    Look(at + normal * 3.2f + Vector3.down * 0.5f, at);
                    yield return Wait(1.2f);
                    Shot("spot_post_held_" + k);
                    yield return Wait(0.3f);
                    if (++k >= 2) break;
                }
            }
            else Say("no war posts");

            Step("wall top beside a hole");
            var walls = new List<BoxCollider>();
            foreach (var box in FindObjectsByType<BoxCollider>(FindObjectsInactive.Exclude))
            {
                if (!CellWall.IsWallShape(box.transform, box, out bool onZ) || box.GetComponent<MeshRenderer>() == null) continue;
                var s = box.transform.lossyScale;
                SurfaceType surf = SurfaceDetector.Detect(box);
                if (surf != SurfaceType.Concrete || s.y < 1.2f || s.y > 3.2f || Mathf.Max(s.x, s.z) < 3f || Mathf.Min(s.x, s.z) < 0.15f) continue;
                walls.Add(box);
            }
            walls.Sort((a, b) => (a.transform.position - _me.transform.position).sqrMagnitude.CompareTo((b.transform.position - _me.transform.position).sqrMagnitude));
            Say("concrete walls " + walls.Count);
            int opened = 0;
            foreach (var box in walls)
            {
                if (opened >= 4) break;
                var tf = box.transform;
                var s = tf.lossyScale;
                bool onZ = s.z > s.x;
                Vector3 along = onZ ? tf.forward : tf.right, through = onZ ? tf.right : tf.forward;
                float thick = onZ ? s.x : s.z;
                Vector3 centre = tf.position;
                float top = centre.y + s.y * 0.5f;
                Vector3 side = through;
                if (Physics.Raycast(new Vector3(centre.x, top - 0.3f, centre.z) + side * (thick * 0.5f + 0.02f), side, 2.6f, LR2Layers.EnvironmentMask))
                    side = -side;
                Vector3 front = new Vector3(centre.x, top - 0.2f, centre.z) + side * (thick * 0.5f);
                if (!Physics.Raycast(front + side * 2.4f, -side, out var hit, 3f, LR2Layers.EnvironmentMask) || hit.collider != box) continue;
                Look(front + side * 2.2f + along * 0.5f + Vector3.up * 0.55f, front + Vector3.down * 0.15f, 45f);
                yield return Wait(0.8f);
                Shot("spot_wall_" + opened + "_before");
                yield return Wait(0.3f);
                for (int i = 0; i < 40; i++)
                {
                    var col = box.enabled ? (Collider)box : null;
                    Vector3 p = hit.point + along * (((i % 3) - 1) * 0.04f) + Vector3.up * (((i / 3 % 3) - 1) * 0.04f);
                    if (col == null && Physics.Raycast(p + side * 1f, -side, out var again, 1.5f, LR2Layers.EnvironmentMask)) col = again.collider;
                    if (col != null) WallBreach.OnBulletHit(col, p, side, -side, SurfaceType.Concrete, _meC);
                }
                yield return Wait(2f);
                Shot("spot_wall_" + opened + "_after");
                yield return Wait(0.3f);
                Look(front + side * 1.1f + along * 1.1f + Vector3.up * 0.45f, front, 45f);
                yield return Wait(0.8f);
                Shot("spot_wall_" + opened + "_slant");
                yield return Wait(0.3f);
                Say("wall " + box.name + " holes so far " + WallBreach.HolesOpened);
                opened++;
            }

            Step("tracer light on a short shot");
            if (walls.Count > 0)
            {
                var tracers = FindAnyObjectByType<LR2TracerFx>();
                for (int w = 0; w < walls.Count; w++)
                {
                    var tf = walls[w].transform;
                    var s = tf.lossyScale;
                    Vector3 through = s.z > s.x ? tf.right : tf.forward;
                    float thick = Mathf.Min(s.x, s.z);
                    Vector3 face = tf.position + through * (thick * 0.5f);
                    face.y = tf.position.y - s.y * 0.5f + 1.2f;
                    if (!Physics.Raycast(face + through * 1.4f, -through, out var hit, 2f, LR2Layers.EnvironmentMask) || hit.collider != walls[w]) continue;
                    Vector3 from = hit.point + through * 1.2f;
                    Look(from + through * 1.2f + Vector3.Cross(through, Vector3.up) * 1.6f + Vector3.up * 0.3f, hit.point + through * 0.5f);
                    yield return Wait(0.8f);
                    for (int i = 0; i < 6; i++)
                    {
                        Ballistics.Fire(_meC, _me.ActiveFirearm != null ? _me.ActiveFirearm.Definition : null, from, -through, from, true, null);
                        yield return null;
                        var lamps = tracers != null ? typeof(LR2TracerFx).GetField("_lamps", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(tracers) as Light[] : null;
                        if (lamps != null)
                            foreach (var l in lamps)
                                if (l != null && l.enabled) Say("tracer lamp " + Vector3.Dot(l.transform.position - hit.point, through).ToString("F2") + " m before the wall (shot of 1.2 m)");
                        Shot("spot_tracer_" + i);
                        yield return Wait(0.25f);
                    }
                    break;
                }
            }

            Step("blast lumps");
            if (_eye != null) _eye.enabled = false;
            Vector3 ground = _me.transform.position + _me.transform.forward * 7f;
            if (UnityEngine.AI.NavMesh.SamplePosition(ground, out var spot, 5f, UnityEngine.AI.NavMesh.AllAreas)) ground = spot.position;
            Look(ground - _me.transform.forward * 4.5f + Vector3.up * 1.1f, ground + Vector3.up * 0.4f, 55f);
            yield return Wait(0.8f);
            LR2Blast.Frag(ground + Vector3.up * 0.1f);
            float began = Time.time;
            float[] at_ = { 0.25f, 0.55f, 0.9f, 1.4f, 2.2f };
            for (int i = 0; i < at_.Length; i++)
            {
                while (Time.time - began < at_[i]) yield return null;
                Shot("spot_blast_" + i);
            }
            yield return Wait(2f);

            Step("drone body");
            OrbDrone drone = null;
            for (float t = 0f; t < 20f && drone == null; t += 0.5f) { drone = FindAnyObjectByType<OrbDrone>(); yield return Wait(0.5f); }
            if (drone == null) { Say("no drone"); yield break; }
            yield return Wait(4f);
            for (int i = 0; i < 3 && drone != null; i++)
            {
                Vector3 c = drone.transform.position;
                Look(c + Quaternion.Euler(0f, i * 120f, 0f) * new Vector3(0f, 0.25f, 1.1f), c, 45f);
                yield return Wait(0.35f);
                if (drone != null) Look(drone.transform.position + Quaternion.Euler(0f, i * 120f, 0f) * new Vector3(0f, 0.25f, 1.1f), drone.transform.position, 45f);
                yield return null;
                Shot("spot_drone_" + i);
                yield return Wait(0.3f);
            }
        }

        private IEnumerator Flags()
        {
            var zone = FlagZoneController.Instance;
            if (zone == null) { Say("no flag zone"); yield break; }
            yield return Ready();
            var pos = typeof(FlagZoneController).GetField("_activePos", BindingFlags.Instance | BindingFlags.NonPublic);
            Vector3 home = _me.transform.position;
            Vector3 at = (Vector3)pos.GetValue(zone);
            Step("18 far from the zone while a bot takes it");
            for (int i = 0; i < 40 && Vector3.Distance(_me.transform.position, at) < 48f; i++)
                if (UnityEngine.AI.NavMesh.SamplePosition(at + Quaternion.Euler(0f, i * 37f, 0f) * Vector3.forward * 55f, out var far, 6f, UnityEngine.AI.NavMesh.AllAreas)) Put(_me, far.position, 0f);
            Say("distance to zone " + Vector3.Distance(_me.transform.position, at).ToString("F0"));
            Put(_bot.GetComponent<SoldierController>(), at, 0f);
            yield return Wait(4f);
            Step("18 a second bot contests it");
            yield return Wait(1f);
            Step("18 walk into the core");
            Put(_bot.GetComponent<SoldierController>(), home, 0f);
            yield return Wait(2.5f);
            at = (Vector3)pos.GetValue(zone);
            Put(_me, at, 0f);
            yield return Wait(3f);
            Shot("18_core");
        }
    }
}
