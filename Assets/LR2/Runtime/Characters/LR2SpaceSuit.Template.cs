using System.Collections.Generic;
using UnityEngine;

namespace LR2.Characters
{
    /// <summary>
    /// B430: the first man of a body mesh is measured and his parts are built; the others get copies of them on the same bones.
    /// Measuring and building cost 20 to 150 ms a man, a copy costs well under a millisecond.
    /// </summary>
    public sealed partial class LR2SpaceSuit
    {
        private struct Spot { public string bone; public bool ofHead; public Vector3 at; public Quaternion rot; public Vector3 scale; }

        private sealed class Template
        {
            public readonly List<(string name, Spot spot, Mesh mesh, int kind, bool own, UnityEngine.Rendering.ShadowCastingMode shadow)> parts =
                new List<(string, Spot, Mesh, int, bool, UnityEngine.Rendering.ShadowCastingMode)>(40);
            public Spot helm, pack;
            public float helmRadius;
        }

        private static readonly Dictionary<(Mesh, Mesh), Template> s_templates = new Dictionary<(Mesh, Mesh), Template>();

        private (Mesh, Mesh) TemplateKey => (_body.sharedMesh, _head != null ? _head.sharedMesh : null);

        private static string Short(string name) => name.Substring(name.LastIndexOf(':') + 1);

        private Spot SpotOf(Transform bone, Vector3 at, Quaternion rot, Vector3 scale) => new Spot
        {
            bone = bone != null ? Short(bone.name) : null, ofHead = bone != null && _head != null && System.Array.IndexOf(_head.bones, bone) >= 0,
            at = at, rot = rot, scale = scale
        };

        private void KeepTemplate()
        {
            var t = new Template { helmRadius = _helmRadius };
            foreach (var (r, kind) in _kinds)
            {
                var tr = r.transform;
                Made(r.GetComponent<MeshFilter>().sharedMesh);      // the glass: it was not merged
                t.parts.Add((r.name, SpotOf(tr.parent, tr.localPosition, tr.localRotation, tr.localScale), r.GetComponent<MeshFilter>().sharedMesh,
                    kind, _own.Contains(r), r.shadowCastingMode));
            }
            t.helm = SpotOf(_helmBone, _helmAt, Quaternion.identity, Vector3.one);
            t.pack = SpotOf(_packBone, _packAt, _packRot, Vector3.one);
            s_templates[TemplateKey] = t;
        }

        private bool FromTemplate()
        {
            if (!s_templates.TryGetValue(TemplateKey, out var t) || t.parts.Count == 0 || t.parts[0].mesh == null) return false;
            var head = _head != null ? BonesOf(_head) : null;
            Transform Find(in Spot s) => s.bone == null ? null : s.ofHead ? head != null && head.TryGetValue(s.bone, out var h) ? h : null : Bone(s.bone);
            foreach (var p in t.parts) if (Find(p.spot) == null) return false;     // another rig: measure it
            foreach (var p in t.parts)
            {
                var r = Part(p.name.Substring(5), p.mesh, Find(p.spot), Vector3.zero, Quaternion.identity, p.kind, p.own);
                var tr = r.transform;
                tr.localPosition = p.spot.at; tr.localRotation = p.spot.rot; tr.localScale = p.spot.scale;
                r.shadowCastingMode = p.shadow;
                if (p.kind == KindVisor) _visor = r;
            }
            _helmBone = Find(t.helm); _helmAt = t.helm.at; _helmRadius = t.helmRadius;
            _packBone = Find(t.pack); _packAt = t.pack.at; _packRot = t.pack.rot;
            return true;
        }
    }
}
