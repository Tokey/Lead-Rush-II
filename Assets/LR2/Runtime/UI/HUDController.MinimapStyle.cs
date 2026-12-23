using LR2.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Glyph = LR2.UI.MinimapGlyphs.Glyph;

namespace LR2.UI
{
    /// <summary>
    /// B331 stage 3: the minimap's look. Icon shapes from MinimapGlyphs on the pooled icons, your arrow with a soft view
    /// wedge in place of the old text triangle, a worn bezel with fixed notches, and an N that turns with the map. Range
    /// (30, 40 or 55 m) and north-up come from the settings, not from the saved HUD prefab. Everything here is made at
    /// run time, so the saved UI prefab needs no rebuild for it.
    /// </summary>
    public partial class HUDController
    {
        private bool _minimapStyled;
        private Image _mapArrow, _mapCone;
        private TMP_Text _mapNorth;
        private float _mapTurn;

        /// <summary>The minimap's range now, in metres (settings: close 30, normal 40, wide 55).</summary>
        public float MinimapRangeMeters => LR2Settings.MinimapRangeMeters;

        /// <summary>The minimap's root on the HUD canvas (null before the first layout), for pictures.</summary>
        public RectTransform MinimapRect => _minimapRoot;

        /// <summary>QA: run the minimap once now and read how it is turned.</summary>
        public bool QaMinimapAngles(out float mapZ, out float arrowZ, out float yaw)
        {
            mapZ = arrowZ = yaw = 0f;
            if (_soldier == null || minimapRotator == null) return false;
            UpdateMinimap();
            if (_mapArrow == null) return false;
            yaw = _soldier.Yaw;
            mapZ = minimapRotator.localEulerAngles.z;
            arrowZ = _mapArrow.rectTransform.localEulerAngles.z;
            return true;
        }

        private void EnsureMinimapStyle()
        {
            if (_minimapStyled || minimapRotator == null || minimapIconRoot == null) return;
            _minimapStyled = true;
            var mask = minimapRotator.parent;
            var root = mask != null ? mask.parent : null;
            if (root == null) return;
            Color accent = Accent;

            // view wedge: inside the mask, under every icon
            _mapCone = NewMapImage("PlayerViewCone", mask, Glyph.Cone, 150f, new Color(accent.r, accent.g, accent.b, 0.2f));
            _mapCone.transform.SetSiblingIndex(minimapIconRoot.GetSiblingIndex());

            // the arrow replaces the old text triangle, at the same place in the drawing order
            var oldArrow = root.Find("PlayerArrow");
            _mapArrow = NewMapImage("PlayerArrowGlyph", root, Glyph.PlayerArrow, 22f, accent);
            if (oldArrow != null)
            {
                _mapArrow.transform.SetSiblingIndex(oldArrow.GetSiblingIndex());
                oldArrow.gameObject.SetActive(false);
            }

            // the floor-plan picture is light: the backing outside its edge goes nearly opaque so the world does not show through
            var back = root.Find("MapBack") != null ? root.Find("MapBack").GetComponent<Image>() : null;
            if (back != null) back.color = new Color(0.03f, 0.035f, 0.04f, 0.88f);

            var ring = root.Find("Ring") != null ? root.Find("Ring").GetComponent<Image>() : null;
            if (ring != null)
            {
                ring.sprite = MinimapGlyphs.Get(Glyph.Frame);
                ring.color = Color.white;
            }

            if (compassTemplate != null)
            {
                _mapNorth = Instantiate(compassTemplate, minimapRotator);
                _mapNorth.name = "NorthMark";
                _mapNorth.gameObject.SetActive(true);
                _mapNorth.text = "N";
                _mapNorth.fontSize = 19f;
                _mapNorth.fontStyle = FontStyles.Bold;
                _mapNorth.alignment = TextAlignmentOptions.Center;
                _mapNorth.color = new Color(1f, 1f, 1f, 1f);
                LR2UIPolish.OnScene(_mapNorth);
                _mapNorth.raycastTarget = false;
                var nrt = _mapNorth.rectTransform;
                nrt.anchorMin = nrt.anchorMax = nrt.pivot = new Vector2(0.5f, 0.5f);
                nrt.sizeDelta = new Vector2(26f, 26f);
                nrt.anchoredPosition = new Vector2(0f, 82f); // clear of the bezel notches (they start at 102 px)
                nrt.localScale = Vector3.one;
                _mapNorth.enabled = true;
            }
        }

        private static Image NewMapImage(string name, Transform parent, Glyph g, float px, Color col)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.raycastTarget = false;
            img.sprite = MinimapGlyphs.Get(g);
            img.color = col;
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(px, px);
            return img;
        }

        /// <summary>
        /// Turns the map, your arrow, the view wedge and the N for this frame and returns the turn the icons get.
        /// Heading up: the map turns by your yaw and the arrow points up. North up: the map stays and the arrow turns.
        /// </summary>
        private Quaternion ApplyMinimapTurn(float yaw)
        {
            EnsureMinimapStyle();
            bool north = LR2Settings.MinimapNorthUp;
            _mapTurn = north ? 0f : yaw;
            minimapRotator.localEulerAngles = new Vector3(0f, 0f, _mapTurn);
            var facing = Quaternion.Euler(0f, 0f, north ? -yaw : 0f);
            if (_mapArrow != null) _mapArrow.rectTransform.localRotation = facing;
            if (_mapCone != null) _mapCone.rectTransform.localRotation = facing;
            if (_mapNorth != null) _mapNorth.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -_mapTurn); // reads upright
            return north ? Quaternion.identity : Quaternion.Euler(0f, -yaw, 0f);
        }

        /// <summary>Screen turn for something facing <paramref name="worldYaw"/> on the map as it is turned now.</summary>
        private float MapFacing(float worldYaw) => _mapTurn - worldYaw;

        /// <summary>Keeps an icon of <paramref name="px"/> wholly inside the round map.</summary>
        private Vector2 PinToRim(Vector2 p, float px, out bool pinned)
        {
            float max = minimapRadius - px * 0.5f - 1f;
            pinned = p.sqrMagnitude > max * max;
            return pinned ? p.normalized * max : p;
        }

        private static readonly Color SupplyPlate = new Color(0.03f, 0.035f, 0.04f, 0.88f);
        private static readonly Color AmmoColor = new Color(0.95f, 0.96f, 0.92f, 1f);
        private static readonly Color CoolingText = new Color(0.8f, 0.82f, 0.84f, 1f);
        private static readonly Color LabelStrip = new Color(0.02f, 0.024f, 0.03f, 0.92f);
        private static readonly Color CoolingOnPlate = new Color(0.62f, 0.64f, 0.66f, 0.75f);

        /// <summary>Ammo white, grenades orange, grey while it fills up again.</summary>
        private static Color SupplyColor(LR2.Game.AmmoCrate crate) =>
            !crate.IsReady ? CoolingOnPlate : crate.IsGrenadeStation ? GrenadeStationColor : AmmoColor;

        /// <summary>
        /// Pooled icons change role from frame to frame (mate, mark, crate): shape, size, turn and scale are all set on
        /// every use, so nothing from the last role is left on it.
        /// </summary>
        private static void SetGlyph(Image icon, Glyph g, float px, float rotZ, Color col)
        {
            var sp = MinimapGlyphs.Get(g);
            if (icon.sprite != sp) icon.sprite = sp;
            var rt = icon.rectTransform;
            var size = new Vector2(px, px);
            if (rt.sizeDelta != size) rt.sizeDelta = size;
            var rot = Quaternion.Euler(0f, 0f, rotZ);
            if (rt.localRotation != rot) rt.localRotation = rot;
            if (rt.localScale != Vector3.one) rt.localScale = Vector3.one;
            icon.color = col;
        }
    }
}
