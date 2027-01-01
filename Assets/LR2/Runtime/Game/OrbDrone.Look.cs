using System.Collections;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.Game
{
    /// <summary>
    /// The drone's body as it is drawn: plates with seams over a dark core, a light band in a trench round the middle, a sensor eye,
    /// a rotor in a shroud and a guard ring (<see cref="OrbDroneShape"/>). For the eye only: the collider, the aim point and the flight
    /// are those of <see cref="OrbDrone"/>. <c>-lr2OldDrone</c> (Research edition) shows the plain ball.
    /// </summary>
    public partial class OrbDrone
    {
        private Vector3? _faceAt;

        private void Start() => Show();

        /// <summary>Gives the drone its body (the picture run calls it for a drone that it holds still).</summary>
        internal void Show() => StartCoroutine(Dress());

        private IEnumerator Dress()
        {
            if (OrbDroneLook.Old) yield break;
            OrbDroneLook.Prepare();
            // before the map's lit materials are there Prepare does nothing: asked again, but seldom and not for ever, as each
            // such try looks through all loaded materials
            for (int f = 1; !OrbDroneLook.Ready; f++)
            {
                yield return null;
                if (f % 60 == 0 && f <= 600) OrbDroneLook.Prepare();
            }
            if (_dead) yield break;
            var shell = transform.Find("Shell");
            if (shell == null || !shell.TryGetComponent(out MeshFilter filter) || !shell.TryGetComponent(out MeshRenderer body)) yield break;
            Material eye = null;
            if (spinner != null)
                foreach (var r in spinner.GetComponentsInChildren<Renderer>())
                {
                    eye = r.sharedMaterial;
                    r.enabled = false;
                }
            if (eye == null) eye = OrbDroneLook.Body;
            var skin = OrbDroneLook.Body;
            if (_rangeTargetMode) skin = RangeSkin(OrbDroneLook.Body);

            shell.localScale = Vector3.one * OrbDroneShape.Drawn;
            filter.sharedMesh = OrbDroneLook.Near;
            body.sharedMaterials = new[] { skin, OrbDroneLook.Body, eye };
            var far = Piece(shell, "Far", OrbDroneLook.Far, true, skin, OrbDroneLook.Body, eye);
            var rotor = Piece(shell, "Rotor", OrbDroneLook.Rotor, false, OrbDroneLook.Body);
            var slits = Piece(shell, "Slits", OrbDroneLook.Slits, false, eye);

            var lod = gameObject.AddComponent<LODGroup>();
            lod.SetLODs(new[] { new LOD(0.06f, new Renderer[] { body, rotor }), new LOD(0f, new Renderer[] { far }) });
            lod.RecalculateBounds();

            var live = shell.gameObject.AddComponent<Live>();
            live.drone = this;
            live.rotor = rotor.transform;
            live.slits = slits.transform;
        }

        private static MeshRenderer Piece(Transform parent, string name, Mesh mesh, bool shadows, params Material[] mats)
        {
            var go = new GameObject(name) { layer = parent.gameObject.layer };
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = mats;
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            return r;
        }

        /// <summary>The range target's plates glow cyan; seams, ring and rotor stay dark, so its shape reads.</summary>
        private Material RangeSkin(Material from)
        {
            if (OrbDroneLook.RangeMaterial == null)
            {
                var m = new Material(from) { name = "AimLabRangeDrone_Look", hideFlags = HideFlags.DontSave };
                Color cyan = new Color(0.08f, 0.86f, 1.0f, 1f);
                // the paint under the tint is dark: the tint is raised so that the target is as bright as the plain cyan ball was
                m.SetColor("_BaseColor", cyan * 2.4f);
                m.SetColor("_EmissiveColor", cyan * 600f);
                OrbDroneLook.RangeMaterial = m;
            }
            return OrbDroneLook.RangeMaterial;
        }

        /// <summary>Turns the eye to what the drone is after, leans it into its flight, spins rotor and light band.</summary>
        private sealed class Live : MonoBehaviour
        {
            internal OrbDrone drone;
            internal Transform rotor, slits;
            private float _turned;

            private void Update()
            {
                if (drone == null || drone._dead) return;
                float dt = Time.deltaTime;
                _turned = Mathf.Repeat(_turned + 1300f * dt, 360f);
                rotor.localRotation = Quaternion.Euler(0f, _turned, 0f);
                if (drone.spinner != null) slits.localRotation = drone.spinner.localRotation;

                Vector3? at = drone._faceAt;
                if (drone._rangeTargetMode && Camera.main != null) at = Camera.main.transform.position;
                Vector3 v = drone._velocity;
                Vector3 to = at.HasValue ? at.Value - transform.position : v;
                if (to.sqrMagnitude < 0.04f) return;
                to.Normalize();
                to.y = Mathf.Clamp(to.y, -0.45f, 0.45f);
                Quaternion face = Quaternion.LookRotation(to);
                Vector3 lean = Quaternion.Inverse(face) * v;
                face *= Quaternion.Euler(Mathf.Clamp(lean.z * 2.2f, -10f, 10f), 0f, Mathf.Clamp(-lean.x * 2.6f, -12f, 12f));
                transform.rotation = Quaternion.Slerp(transform.rotation, face, 1f - Mathf.Exp(-7f * dt));
            }
        }
    }
}
