using System.Collections.Generic;
using LR2.Core;
using LR2.FX;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// 12-23: window panes behind the dust of <see cref="LR2DustSim"/>. HDRP draws glass after the dust, so a pane far behind a thick cloud stood
    /// sharp and dark in front of it. Each pane fades by what gets through the dust from the eye to it, the number the bots see by. This glass
    /// shows the picture behind it (with the dust in it) through its tint, so the tint goes too, and with its index of refraction the mirror image.
    /// Works only while there is dust; a quarter of the panes is asked in each frame.
    /// </summary>
    internal sealed class LR2DustGlass : MonoBehaviour
    {
        private sealed class Pane { public MeshRenderer r; public int part; public Color colour, tint; public float ior; public float shown = 1f, wanted = 1f; public bool set; }

        private static readonly int s_colour = Shader.PropertyToID("_BaseColor"), s_keeps = Shader.PropertyToID("_EnableBlendModePreserveSpecularLighting"),
            s_tint = Shader.PropertyToID("_TransmittanceColor"), s_ior = Shader.PropertyToID("_Ior");
        private const float Reach = 90f;
        private readonly List<Pane> _panes = new List<Pane>();
        private static readonly List<Material> s_mats = new List<Material>(8);
        private MaterialPropertyBlock _block;
        private bool _known, _any;
        private int _turn;

        private void LateUpdate()
        {
            bool busy = LR2DustSim.Busy;
            if (!busy && !_any) { _known = false; return; }
            if (!_known) Find();
            Vector3 eye = LR2ParticleLightSync.ViewPosition;
            float step = Time.deltaTime * 6f;
            _turn = (_turn + 1) & 3;
            _any = false;
            for (int i = 0; i < _panes.Count; i++)
            {
                var p = _panes[i];
                if (p.r == null) continue;                  // shot out
                if (!busy) p.wanted = 1f;
                else if ((i & 3) == _turn)
                {
                    Vector3 at = p.r.bounds.center;
                    p.wanted = (at - eye).sqrMagnitude < Reach * Reach ? LR2DustSim.Through(eye, at) : 1f;
                    p.wanted *= p.wanted;                   // the bots see by coarse blocks of dust, a little thinner than it looks
                    if (p.wanted > 0.98f) p.wanted = 1f;
                }
                if (p.shown != p.wanted) { p.shown = Mathf.MoveTowards(p.shown, p.wanted, step); Show(p); }
                _any |= p.set;
            }
        }

        private void Show(Pane p)
        {
            // a mesh that was broken or rebuilt may have fewer materials now than when it was looked through
            if (p.part > 0) { p.r.GetSharedMaterials(s_mats); if (p.part >= s_mats.Count) { p.set = false; p.r = null; return; } }
            if (p.shown >= 1f)
            {
                if (p.set) p.r.SetPropertyBlock(null, p.part);
                p.set = false;
                return;
            }
            // the shine goes with it: this glass normally keeps its reflections however clear it is
            _block ??= new MaterialPropertyBlock();
            var c = p.colour;
            c.a *= p.shown;
            _block.SetColor(s_colour, c);
            _block.SetFloat(s_keeps, 0f);
            _block.SetColor(s_tint, Color.Lerp(Color.white, p.tint, p.shown));
            _block.SetFloat(s_ior, Mathf.Lerp(1f, p.ior, p.shown));
            p.r.SetPropertyBlock(_block, p.part);
            p.set = true;
        }

        private static void Clear(Pane p)
        {
            if (p.r == null || !p.set) return;
            p.r.GetSharedMaterials(s_mats);
            if (p.part < s_mats.Count) p.r.SetPropertyBlock(null, p.part);
        }

        private void Find()
        {
            _known = true;
            foreach (var p in _panes) Clear(p);
            _panes.Clear();
            foreach (var r in FindObjectsByType<MeshRenderer>())
            {
                r.GetSharedMaterials(s_mats);
                for (int i = 0; i < s_mats.Count; i++)
                {
                    // the detail of the maps has its panes as one part of a larger mesh
                    var m = s_mats[i];
                    if (m == null || m.renderQueue < 2700 || !m.name.Contains("Glass") || !m.HasProperty(s_colour) || !m.HasProperty(s_keeps)) continue;
                    // a pane of the map: larger than a sight, with nobody else writing into it, and not carried by a soldier
                    if (r.HasPropertyBlock() || r.bounds.size.sqrMagnitude < 0.06f || r.GetComponentInParent<LR2.Combat.Combatant>() != null) break;
                    _panes.Add(new Pane { r = r, part = i, colour = m.GetColor(s_colour), tint = m.HasProperty(s_tint) ? m.GetColor(s_tint) : Color.white, ior = m.HasProperty(s_ior) ? m.GetFloat(s_ior) : 1.5f });
                }
            }
        }

        private void OnDestroy()
        {
            foreach (var p in _panes) Clear(p);
        }
    }
}
