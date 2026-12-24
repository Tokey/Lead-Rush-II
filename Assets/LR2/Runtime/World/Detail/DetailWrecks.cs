using System.Collections.Generic;
using UnityEngine;

namespace LR2.World.Detail
{
    /// <summary>
    /// B335 (owner: "Redesign all maps to have organic actual area ... Use or make assets"): the big things at the edges of the
    /// maps: burnt cars, a tram, a bus, a truck and a broken skyline. Look only: no collider, everything stands behind the player
    /// clip or on top of what already blocks, far from any way of play. Places per map in DetailWrecks.Places.cs.
    /// </summary>
    internal sealed partial class DetailWrecks : DetailFamily
    {
        public override string Id => "wrecks";
        public override int Budget => 90000;

        /// <summary>Distances at which parts end: <see cref="Near"/> only at the first level, <see cref="Mid"/> up to the second.</summary>
        private const float Near = 14f, Mid = 32f;

        // once for a map: the first piece of ground draws all of it, ground never breaks
        public override bool Takes(DetailHost h, DetailMap map)
        {
            foreach (var o in map.Hosts) if (o.Kind == HostKind.Ground && !o.Destructible && !o.Breakable) return o == h;
            return false;
        }

        public override void Draw(DetailHost h, DetailMap map, DetailSink s) => Places(map.Name, s);

        /// <summary>World matrix of something that stands on (x, y, z), its nose yaw degrees from +x towards -z, pitched nose up and
        /// rolled.</summary>
        private static Matrix4x4 At(float x, float y, float z, float yaw, float pitch = 0f, float roll = 0f)
        {
            var q = Quaternion.AngleAxis(yaw, Vector3.up) * Quaternion.AngleAxis(pitch, Vector3.forward) * Quaternion.AngleAxis(roll, Vector3.right);
            return DetailSink.Matrix(new Vector3(x, y, z), q);
        }
    }
}
