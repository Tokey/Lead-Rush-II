using System.Collections;
using LR2.Core;
using UnityEngine;
using UnityEngine.SceneManagement;
using Sheet = LR2.World.LR2BigDetail.Sheet;
using Detail = LR2.World.LR2BigDetail;

namespace LR2.Game
{
    /// <summary>
    /// The meshes and the painted material that all drones share. Made once, when the first map with a match has loaded: the shapes
    /// and the paint are worked out on other threads, so that no drone's spawn pays for them.
    /// </summary>
    internal static class OrbDroneLook
    {
        public static Mesh Near, Far, Rotor, Slits;
        public static Material Body, RangeMaterial;
        private static bool s_started;

        public static bool Ready => Near != null && Body != null;

        public static bool Old => (LR2Edition.Research && LR2RunFlags.HasFlag("-lr2OldDrone"))
                                  || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            Near = Far = Rotor = Slits = null;
            Body = RangeMaterial = null;
            s_started = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Watch()
        {
            SceneManager.sceneLoaded -= Loaded;
            SceneManager.sceneLoaded += Loaded;
        }

        private static void Loaded(Scene scene, LoadSceneMode mode)
        {
            if (!Old) new GameObject("[LR2 drone look]").AddComponent<Waiter>();
        }

        private sealed class Waiter : MonoBehaviour
        {
            private IEnumerator Start()
            {
                for (int i = 0; i < 600 && MatchManager.Instance == null; i++) yield return null;
                if (MatchManager.Instance != null) Prepare();
                Destroy(gameObject);
            }
        }

        public static void Prepare()
        {
            // a map's photographed rust and a lit material of the map are what the paint starts from
            if (s_started || Old || !Detail.HasSource) return;
            s_started = true;
            var home = new GameObject("[LR2 drone surfaces]");
            Object.DontDestroyOnLoad(home);
            var by = Detail.OwnerOn(home);
            var rust = Detail.Rust();
            var sheet = new Sheet(1024, 1024, OrbDroneShape.Atlas, OrbDroneShape.Atlas);
            Body = Detail.Painted(by, "drone", sheet, new Vector2(OrbDroneShape.Atlas, OrbDroneShape.Atlas), new Color(0.16f, 0.17f, 0.14f), () => OrbDroneShape.Paint(sheet, rust));
            Detail.KeepGrain(by, Body);
            OrbDroneShape shape = null;
            by.Shape(() => shape = new OrbDroneShape(), () =>
            {
                Near = shape.Mesh(by, shape.near, "LR2 drone", Vector3.zero);
                Far = shape.Mesh(by, shape.far, "LR2 drone far", Vector3.zero);
                Rotor = shape.Mesh(by, shape.rotor, "LR2 drone rotor", Vector3.zero);
                Slits = shape.Mesh(by, shape.slits, "LR2 drone light band", Vector3.zero);
                Debug.Log($"[LR2] drone look: {Triangles(Near)} triangles near, {Triangles(Far)} far, rotor {Triangles(Rotor)}, light band {Triangles(Slits)}, drawn out to {Reach(shape.near):0.000} m (rotor {Reach(shape.rotor):0.000})");
            });
        }

        // the farthest drawn point from the middle, in the drone's metres
        private static float Reach(LR2.World.LR2SteelShape s)
        {
            float far = 0f;
            foreach (var v in s.V) far = Mathf.Max(far, v.magnitude);
            return far * OrbDroneShape.Drawn;
        }

        private static long Triangles(Mesh m)
        {
            long n = 0;
            for (int i = 0; i < m.subMeshCount; i++) n += m.GetIndexCount(i);
            return n / 3;
        }
    }
}

namespace LR2.World
{
    internal static partial class LR2BigDetail
    {
        /// <summary>True when there is a lit material to copy (the drone's surfaces wait for it).</summary>
        internal static bool HasSource => Source() != null;

        /// <summary>For a material that outlives its map: the shared grain, made again under its own owner if a map took it along.</summary>
        internal static void KeepGrain(Owned by, Material m)
        {
            if (m == null) return;
            var grain = Grain(by);
            if (by.made.Contains(grain)) return;
            s_grain = null;
            m.SetTexture("_DetailMap", Grain(by));
        }
    }
}
