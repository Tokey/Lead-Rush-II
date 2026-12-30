using UnityEngine;

namespace LR2.World.City
{
    public static partial class CityDressing
    {
        /// <summary>B426: black fans on the wall over the windows of the storeys that burn (<see cref="CityFires"/>): over every window its own,
        /// and one wide one over the lot.</summary>
        private static void FireSoot(CityContext c, DressKit k)
        {
            int n = 0;
            foreach (var s in CityFires.Built)
            {
                var way = Quaternion.LookRotation(s.out_);
                void Fan(float x, float y, float w, float h, float off)
                {
                    k.Place(s.At(x, 0f, 0f));
                    k.Picture(Vector3.up * (y + h * 0.5f) + s.out_ * off, new Vector2(w, h), way, DressSheet.Mark.Soot, DressMat.Mark);
                    n++;
                }
                foreach (var w in s.windows)
                {
                    if (!k.Chance(0.85f)) continue;
                    float wide = w.z - w.x, high = k.R(2.6f, 4.6f) * (0.7f + 0.4f * s.power);
                    Fan((w.x + w.z) * 0.5f + k.R(-0.15f, 0.15f), w.w - 0.15f, wide * k.R(1.35f, 1.9f), high, 0.05f + 0.004f * (n % 5));
                }
                if (s.top) Fan(s.wide * 0.5f + k.R(-0.4f, 0.4f), s.high - 0.3f, s.wide * 1.15f, 4.5f + 4f * s.power, 0.035f);
            }
        }
    }
}
