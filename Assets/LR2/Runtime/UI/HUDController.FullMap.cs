using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Glyph = LR2.UI.MinimapGlyphs.Glyph;

namespace LR2.UI
{
    /// <summary>
    /// B331 stage 4 (specs/B331.md): hold [M] (or the pad's Back button) for the whole map over the screen; you keep moving
    /// and shooting, and it closes on release. North up, the same floor-plan picture and shapes as the minimap: the named
    /// areas (the flag anchors' sector names), your side's spawns, ammo crates, the grenade station, the flag, team mates
    /// turned to where they face, the fire, sighting and killer marks, and you with your view wedge. Built on first use and
    /// drawn only while open, so it costs nothing otherwise. Never in the aim lab, the pause menu, chat, a killcam, a blind
    /// Turing round or at the match end.
    /// </summary>
    public partial class HUDController
    {
        private const float FullMapFade = 0.08f;      // s, in and out
        private const float FullMapHeight = 0.78f;    // of the HUD's height
        private const float FullMapMaxWidth = 0.86f;  // of the HUD's width
        private const float FullMapDown = 24f;        // below the middle: the compass and the first lines of the feed stay free
        private const float ChatRight = 496f;         // the chat box ends at 484 from the left; the map begins beside it where it can

        private RectTransform _fullRoot, _fullFrame, _fullIconRoot;
        private RawImage _fullImage;
        private CanvasGroup _fullGroup;
        private Image _fullYou, _fullCone;
        private TMP_Text _fullTitle, _fullNorth;
        private readonly List<Image> _fullIcons = new List<Image>(32);
        private readonly List<TMP_Text> _fullLabels = new List<TMP_Text>(8);
        private float _fullAlpha;
        private bool _fullQaOpen;
        private GameMenuController _menu;
        private float _menuLookAt;
        private string _fullTitleSector;

        private InputAction _mapKey;

        /// <summary>The "Map" binding (M and the pad's Back by default; rebound in the keybinds tab) as a hold.</summary>
        private void BindFullMapKey()
        {
            _mapKey?.Disable();
            _mapKey?.Dispose();
            _mapKey = new InputAction("FullMap", InputActionType.Button, LR2Bindings.GetPrimaryBindingPath("Map", "<Keyboard>/m"));
            _mapKey.AddBinding("<Gamepad>/select");
            _mapKey.Enable();
        }

        /// <summary>True while the full map is (being) shown.</summary>
        public bool IsFullMapOpen => _fullAlpha > 0.001f;

        /// <summary>QA and pictures: hold the full map open (or let go) without a key.</summary>
        public void QaShowFullMap(bool open) => _fullQaOpen = open;

        /// <summary>
        /// QA: open the full map at once, draw it, read it, and shut it again in the same call. Gives how far your arrow
        /// sits from where your position maps to (px), its turn against -yaw (degrees), the icons and area names shown,
        /// and whether it was closed before and after.
        /// </summary>
        public bool QaFullMapCheck(out float posErrPx, out float turnErr, out int icons, out int labels, out bool closedBefore, out bool closedAfter)
        {
            posErrPx = turnErr = float.NaN;
            icons = labels = 0;
            closedBefore = !IsFullMapOpen;
            closedAfter = false;
            var data = MinimapData.Current;
            if (_soldier == null || data == null || data.mapTexture == null) return false;
            _fullQaOpen = true;
            _fullAlpha = 1f;
            UpdateFullMap();
            bool drawn = _fullRoot != null && _fullRoot.gameObject.activeSelf;
            if (drawn)
            {
                Vector2 size = _fullIconRoot.sizeDelta;
                Vector2 uv = data.WorldToUV(_soldier.transform.position);
                Vector2 want = new Vector2((uv.x - 0.5f) * size.x, (uv.y - 0.5f) * size.y);
                posErrPx = (_fullYou.rectTransform.anchoredPosition - want).magnitude;
                turnErr = Mathf.Abs(Mathf.DeltaAngle(_fullYou.rectTransform.localEulerAngles.z, -_soldier.Yaw));
                foreach (var i in _fullIcons) if (i.gameObject.activeSelf) icons++;
                foreach (var t in _fullLabels) if (t.gameObject.activeSelf) labels++;
            }
            _fullQaOpen = false;
            _fullAlpha = 0f;
            UpdateFullMap();
            closedAfter = !IsFullMapOpen && (_fullRoot == null || !_fullRoot.gameObject.activeSelf);
            return drawn;
        }

        private bool WantsFullMap()
        {
            if (_fullQaOpen) return true;
            if (_mapKey == null || !_mapKey.IsPressed()) return false;
            if (!Application.isFocused || _soldier == null || _soldier.IsDead) return false;
            if (MatchManager.IsAimLabActive || TacticalChatSystem.IsTyping || LR2.World.KillcamDirector.IsPlaying) return false;
            if (HudScoreFixEnabled && (GameMenuController.ScoreboardShown || OrderWheel.IsOpen)) return false;
            var es = UnityEngine.EventSystems.EventSystem.current;
            if (es != null && es.currentSelectedGameObject != null && es.currentSelectedGameObject.GetComponent<TMP_InputField>() != null) return false;
            if (LR2.Game.TuringTestRunner.IsBlindActive) return false;
            var mm = MatchManager.Instance;
            if (mm != null && mm.State == MatchState.Ended) return false;
            if (_menu == null && Time.unscaledTime >= _menuLookAt)
            {
                _menu = FindAnyObjectByType<GameMenuController>();
                _menuLookAt = Time.unscaledTime + 1f;
            }
            return _menu == null || !_menu.IsPaused;
        }

        /// <summary>Once a frame from Update: fade the full map in or out, and draw it while it shows.</summary>
        private void UpdateFullMap()
        {
            bool want = WantsFullMap() && MinimapData.Current != null && MinimapData.Current.mapTexture != null;
            float target = want ? 1f : 0f;
            if (_fullRoot == null && !want) return;
            _fullAlpha = Mathf.MoveTowards(_fullAlpha, target, Time.unscaledDeltaTime / FullMapFade);
            if (_fullRoot == null) BuildFullMap();
            if (_fullRoot == null) return;
            _fullGroup.alpha = _fullAlpha;
            bool show = _fullAlpha > 0.001f;
            if (_fullRoot.gameObject.activeSelf != show) _fullRoot.gameObject.SetActive(show);
            if (show) DrawFullMap();
        }

        private void BuildFullMap()
        {
            Transform parent = hudGroup != null ? hudGroup.transform : transform;
            var go = new GameObject("FullMap", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            _fullRoot = (RectTransform)go.transform;
            _fullRoot.anchorMin = Vector2.zero;
            _fullRoot.anchorMax = Vector2.one;
            _fullRoot.offsetMin = _fullRoot.offsetMax = Vector2.zero;
            _fullGroup = go.AddComponent<CanvasGroup>();
            _fullGroup.blocksRaycasts = false;
            _fullGroup.interactable = false;

            // a light dim over the world, so the map reads but the fight stays in view round it
            var dim = new GameObject("Dim", typeof(RectTransform)).AddComponent<Image>();
            dim.transform.SetParent(_fullRoot, false);
            dim.raycastTarget = false;
            dim.color = new Color(0f, 0f, 0f, 0.35f);
            var drt = dim.rectTransform;
            drt.anchorMin = Vector2.zero; drt.anchorMax = Vector2.one; drt.offsetMin = drt.offsetMax = Vector2.zero;

            var frame = new GameObject("Frame", typeof(RectTransform)).AddComponent<Image>();
            frame.transform.SetParent(_fullRoot, false);
            frame.raycastTarget = false;
            frame.color = new Color(0.03f, 0.035f, 0.04f, 0.78f);
            _fullFrame = frame.rectTransform;
            _fullFrame.anchorMin = _fullFrame.anchorMax = _fullFrame.pivot = new Vector2(0.5f, 0.5f);

            _fullImage = new GameObject("Map", typeof(RectTransform)).AddComponent<RawImage>();
            _fullImage.transform.SetParent(_fullFrame, false);
            _fullImage.raycastTarget = false;
            _fullImage.color = new Color(1f, 1f, 1f, 0.86f);
            var irt = _fullImage.rectTransform;
            irt.anchorMin = irt.anchorMax = irt.pivot = new Vector2(0.5f, 0.5f);

            _fullIconRoot = new GameObject("Icons", typeof(RectTransform)).GetComponent<RectTransform>();
            _fullIconRoot.SetParent(_fullFrame, false);
            _fullIconRoot.anchorMin = _fullIconRoot.anchorMax = _fullIconRoot.pivot = new Vector2(0.5f, 0.5f);
            _fullIconRoot.sizeDelta = Vector2.zero;

            Color accent = Accent;
            _fullCone = NewMapImage("YouCone", _fullIconRoot, Glyph.Cone, 120f, new Color(accent.r, accent.g, accent.b, 0.22f));
            _fullYou = NewMapImage("You", _fullIconRoot, Glyph.PlayerArrow, 24f, accent);

            if (compassTemplate != null)
            {
                _fullTitle = NewFullLabel(_fullFrame, 20f);
                _fullTitle.alignment = TextAlignmentOptions.Left;
                _fullTitle.rectTransform.pivot = new Vector2(0f, 0f);
                _fullTitle.rectTransform.sizeDelta = new Vector2(900f, 28f);
                _fullNorth = NewFullLabel(_fullFrame, 22f);
                _fullNorth.text = "N";
                _fullNorth.color = Accent;
            }
            _fullRoot.gameObject.SetActive(false);

            // the map goes over the HUD, but the crosshair and the hitmarker stay over the map (review wf_2f4f3485-4f7):
            // you keep shooting with it open
            if (crosshairGroup != null && crosshairGroup.transform.parent == parent) crosshairGroup.transform.SetAsLastSibling();
            if (hitmarker != null && hitmarker.transform.parent == parent) hitmarker.transform.SetAsLastSibling();
            if (HudScoreFixEnabled)
            {
                if (_hitFeedback != null && _hitFeedback.transform.parent == parent) _hitFeedback.transform.SetAsLastSibling();
                if (_grenadeRoot != null && _grenadeRoot.parent == parent) _grenadeRoot.SetAsLastSibling();
                if (damageIndicatorRoot != null && damageIndicatorRoot.parent == parent) damageIndicatorRoot.SetAsLastSibling();
            }
            // more than three kills in a few seconds: the lines have plates of their own and stay readable on the map
            if (killFeedRoot != null && killFeedRoot.parent == parent) killFeedRoot.SetAsLastSibling();
        }

        private TMP_Text NewFullLabel(Transform parent, float size)
        {
            var t = Instantiate(compassTemplate, parent);
            t.name = "FullMapLabel";
            t.gameObject.SetActive(true);
            t.enabled = true;
            t.text = "";
            t.fontSize = size;
            t.fontStyle = FontStyles.Bold;
            t.alignment = TextAlignmentOptions.Center;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.raycastTarget = false;
            t.color = new Color(0.94f, 0.94f, 0.9f, 0.95f);
            t.outlineWidth = 0.22f;
            t.outlineColor = new Color32(0, 0, 0, 220);
            var rt = t.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(300f, 28f);
            rt.localScale = Vector3.one;
            rt.localRotation = Quaternion.identity;
            return t;
        }

        private readonly Dictionary<TMP_Text, Image> _strips = new Dictionary<TMP_Text, Image>(16);

        /// <summary>A dark strip right behind a label, as wide as its words: white and grey text stays readable on the light map.</summary>
        private void Strip(TMP_Text t, bool fits)
        {
            if (!_strips.TryGetValue(t, out var strip))
            {
                strip = NewMapImage("FullMapStrip", t.transform.parent, Glyph.Dot, 10f, LabelStrip);
                strip.sprite = null;                                        // a plain rectangle
                strip.transform.SetSiblingIndex(t.transform.GetSiblingIndex());
                _strips[t] = strip;
                fits = false;
            }
            if (!strip.gameObject.activeSelf) strip.gameObject.SetActive(true);
            strip.rectTransform.anchoredPosition = t.rectTransform.anchoredPosition;
            if (!fits) strip.rectTransform.sizeDelta = new Vector2(t.preferredWidth + 12f, t.fontSize + 5f);
        }

        private void HideLabel(TMP_Text t)
        {
            if (t.gameObject.activeSelf) t.gameObject.SetActive(false);
            if (_strips.TryGetValue(t, out var strip) && strip.gameObject.activeSelf) strip.gameObject.SetActive(false);
        }

        private Image FullIcon(int index)
        {
            while (_fullIcons.Count <= index)
            {
                var img = NewMapImage("FullIcon", _fullIconRoot, Glyph.Dot, 12f, Color.white);
                img.transform.SetSiblingIndex(_fullCone.transform.GetSiblingIndex());   // under you and your wedge
                _fullIcons.Add(img);
            }
            return _fullIcons[index];
        }

        private sealed class SupplyText { public TMP_Text text; public int said = int.MinValue; public bool grenades; }
        private readonly List<SupplyText> _supplyLabels = new List<SupplyText>(8);

        /// <summary>The line under a crate. <paramref name="say"/>: 0 only the name, above 0 the metres plus one, below 0 the seconds until it
        /// is full again. A new text only when it says something else.</summary>
        private void SupplyLabel(int index, Vector2 at, bool grenades, int say, bool ready)
        {
            while (_supplyLabels.Count <= index) _supplyLabels.Add(new SupplyText { text = NewFullLabel(_fullIconRoot, 17f) });
            var l = _supplyLabels[index];
            if (!l.text.gameObject.activeSelf) l.text.gameObject.SetActive(true);
            l.text.rectTransform.anchoredPosition = at;
            bool same = l.said == say && l.grenades == grenades;
            if (!same)
            {
                l.said = say;
                l.grenades = grenades;
                string name = grenades ? "GRENADES" : "AMMO";
                l.text.text = say == 0 ? name : say > 0 ? $"{name}  {say - 1} m" : $"{name}  {-say} s";
            }
            Strip(l.text, same);
            l.text.color = !ready ? CoolingText : grenades ? GrenadeStationColor : AmmoColor;
        }

        private TMP_Text FullLabel(int index)
        {
            while (_fullLabels.Count <= index) _fullLabels.Add(NewFullLabel(_fullIconRoot, 18f));
            return _fullLabels[index];
        }

        private void DrawFullMap()
        {
            var data = MinimapData.Current;
            if (data == null || data.mapTexture == null || _soldier == null) return;

            // fit the map's own shape into 80 % of the HUD's height and at most 86 % of its width
            Rect area = _fullRoot.rect;
            Vector2 world = new Vector2(Mathf.Max(1f, data.WorldSize.x), Mathf.Max(1f, data.WorldSize.y));
            float h = area.height * FullMapHeight, w = h * world.x / world.y;
            if (w > area.width * FullMapMaxWidth) { w = area.width * FullMapMaxWidth; h = w * world.y / world.x; }
            var size = new Vector2(w, h);
            _fullFrame.sizeDelta = size + new Vector2(16f, 16f);
            float leftEdge = (area.width - w) * 0.5f - 8f;
            _fullFrame.anchoredPosition = new Vector2(Mathf.Clamp(ChatRight - leftEdge, 0f, Mathf.Max(0f, leftEdge - 20f)), -FullMapDown);
            _fullImage.texture = data.mapTexture;
            _fullImage.rectTransform.sizeDelta = size;
            _fullIconRoot.sizeDelta = size;
            float scale = w / world.x;   // px per metre
            float iconScale = Mathf.Clamp(scale / 9f, 0.85f, 1.5f);
            Vector2 Px(Vector3 p)
            {
                Vector2 uv = data.WorldToUV(p);
                return new Vector2((uv.x - 0.5f) * w, (uv.y - 0.5f) * h);
            }

            if (_fullTitle != null)
            {
                var flag0 = FlagZoneController.Instance;
                string sector = flag0 != null ? flag0.ActiveSectorName : null;
                if (sector != _fullTitleSector)
                {
                    _fullTitleSector = sector;
                    _fullTitle.text = sector != null ? "OBJECTIVE  " + sector : "";
                }
                _fullTitle.rectTransform.anchoredPosition = new Vector2(-w * 0.5f, h * 0.5f + 12f);
                _fullNorth.rectTransform.anchoredPosition = new Vector2(0f, h * 0.5f - 18f); // inside: above the map it stood on the marks of the compass
                Strip(_fullNorth, _strips.ContainsKey(_fullNorth));
            }

            int used = 0;
            float now = Time.time;
            // your side's spawns, faint: where you come back in
            if (_player != null && _player.Team != TeamId.None)
                for (int si = 0; si < SpawnPoint.All.Count; si++)
                {
                    var sp = SpawnPoint.All[si];
                    if (sp == null || sp.team != _player.Team) continue;
                    var icon = FullIcon(used++);
                    icon.gameObject.SetActive(true);
                    icon.rectTransform.anchoredPosition = Px(sp.transform.position);
                    SetGlyph(icon, Glyph.Dot, 7f * iconScale, 0f, new Color(Friendly.r, Friendly.g, Friendly.b, 0.45f));
                }
            // ammo and grenades: a mark on a dark plate with its name; the nearest of each says how far, an empty one how long it still takes
            AmmoCrate nearAmmo = NearestSupply(grenades: false), nearGrenades = NearestSupply(grenades: true);
            int supplies = 0;
            for (int ac = 0; ac < AmmoCrate.All.Count; ac++)
            {
                var crate = AmmoCrate.All[ac];
                if (crate == null || !crate.gameObject.activeInHierarchy) continue;
                bool station = crate.IsGrenadeStation;
                Vector2 at = Px(crate.transform.position);
                var plate = FullIcon(used++);
                plate.gameObject.SetActive(true);
                plate.rectTransform.anchoredPosition = at;
                SetGlyph(plate, Glyph.Plate, 32f * iconScale, 0f, SupplyPlate);
                var icon = FullIcon(used++);
                icon.gameObject.SetActive(true);
                icon.rectTransform.anchoredPosition = at;
                SetGlyph(icon, station ? Glyph.Grenade : Glyph.Crate, 24f * iconScale, 0f, SupplyColor(crate));
                if (compassTemplate == null) continue;
                int say = !crate.IsReady ? -Mathf.Max(1, Mathf.CeilToInt(crate.CooldownLeft01 * crate.Cooldown))
                    : crate == nearAmmo || crate == nearGrenades ? 1 + Mathf.RoundToInt(Vector3.Distance(crate.transform.position, _soldier.transform.position)) : 0;
                SupplyLabel(supplies++, at - new Vector2(0f, 16f * iconScale + 13f), station, say, crate.IsReady);
            }
            for (int i = supplies; i < _supplyLabels.Count; i++)
                HideLabel(_supplyLabels[i].text);
            var flag = FlagZoneController.Instance;
            if (flag != null)
            {
                var icon = FullIcon(used++);
                icon.gameObject.SetActive(true);
                icon.rectTransform.anchoredPosition = Px(flag.ActiveFlagPosition);
                SetGlyph(icon, Glyph.Flag, 22f * iconScale, 0f,
                    flag.State == FlagZoneController.ZoneState.Contested ? Accent : (flag.Progress >= 0f ? Friendly : Enemy));
            }
            // the marks: where enemies fired, sightings, your killer (places, so they never turn)
            for (int i = 0; i < _marks.Count; i++)
            {
                var m = _marks[i];
                var glyph = m.kind == DetectionMarkKind.Shot ? Glyph.FireDiamond
                    : m.kind == DetectionMarkKind.Spotted ? Glyph.SolidDiamond : Glyph.Cross;
                float px = (m.kind == DetectionMarkKind.Shot ? 16f : m.kind == DetectionMarkKind.Spotted ? 13f : 18f) * iconScale;
                var icon = FullIcon(used++);
                icon.gameObject.SetActive(true);
                icon.rectTransform.anchoredPosition = Px(m.position);
                Color col = MarkColor(m.kind);
                col.a *= MarkAlpha(m, now);
                SetGlyph(icon, glyph, px, 0f, col);
                if (m.kind == DetectionMarkKind.Revenge) icon.rectTransform.localScale = Vector3.one * (1f + 0.15f * Mathf.Sin(Time.unscaledTime * 8f));
            }
            // team mates turned to where they face; drones only near you, as on the minimap
            Vector3 me = _soldier.transform.position;
            var all = Combatant.All;
            for (int ci = 0; ci < all.Count; ci++)
            {
                var c = all[ci];
                if (c == null || c == _player || !c.IsAlive) continue;
                bool drone = c.Team == TeamId.Hostile;
                bool friendly = _player != null && !TeamUtil.AreHostile(_player, c);
                if (drone)
                {
                    Vector3 d = c.Position - me;
                    if (d.x * d.x + d.z * d.z >= 15f * 15f) continue;
                }
                else if (!friendly) continue;
                var icon = FullIcon(used++);
                icon.gameObject.SetActive(true);
                icon.rectTransform.anchoredPosition = Px(c.Position);
                if (drone) SetGlyph(icon, Glyph.Dot, 10f * iconScale, 0f, TeamUtil.DroneColor);
                else SetGlyph(icon, Glyph.MateArrow, 15f * iconScale, -c.transform.eulerAngles.y, TeamUtil.ColorFor(_player, c));
            }
            for (int i = used; i < _fullIcons.Count; i++)
                if (_fullIcons[i].gameObject.activeSelf) _fullIcons[i].gameObject.SetActive(false);

            // the named areas, the objective's own in the accent colour
            int labels = 0;
            string active = flag != null ? flag.ActiveSectorName : null;
            if (compassTemplate != null)
            for (int fi = 0; fi < FlagAnchor.All.Count; fi++)
            {
                var a = FlagAnchor.All[fi];
                if (a == null || string.IsNullOrEmpty(a.sectorName)) continue;
                var t = FullLabel(labels++);
                if (!t.gameObject.activeSelf) t.gameObject.SetActive(true);
                bool same = t.text == a.sectorName;
                if (!same) t.text = a.sectorName;
                Vector2 at = Px(a.transform.position) + new Vector2(0f, 20f * iconScale);
                for (int ac = 0; ac < AmmoCrate.All.Count; ac++)            // a crate in the way: the name goes over its mark
                {
                    var crate = AmmoCrate.All[ac];
                    if (crate == null || !crate.gameObject.activeInHierarchy) continue;
                    Vector2 c = Px(crate.transform.position), d = at - c;
                    float half = t.preferredWidth * 0.5f + 6f, over = 16f * iconScale + 13f; // the name and what stands under the mark are 23 high
                    if (Mathf.Abs(d.x) < half + 60f && d.y > -over - 24f && d.y < over) at.y = c.y + over;
                }
                t.rectTransform.anchoredPosition = at;
                Strip(t, same);
                t.color = a.sectorName == active ? Accent : new Color(0.94f, 0.94f, 0.9f, 0.9f);
            }
            for (int i = labels; i < _fullLabels.Count; i++)
                HideLabel(_fullLabels[i]);

            // you, last, on top: north up, so the arrow and the wedge turn by your heading
            float yaw = _soldier.Yaw;
            Vector2 you = Px(me);
            var rot = Quaternion.Euler(0f, 0f, -yaw);
            _fullYou.rectTransform.anchoredPosition = you;
            _fullYou.rectTransform.localRotation = rot;
            _fullYou.rectTransform.sizeDelta = Vector2.one * 24f * iconScale;
            _fullCone.rectTransform.anchoredPosition = you;
            _fullCone.rectTransform.localRotation = rot;
            _fullCone.rectTransform.sizeDelta = Vector2.one * 110f * iconScale;
            _fullCone.transform.SetAsLastSibling();
            _fullYou.transform.SetAsLastSibling();
        }
    }
}
