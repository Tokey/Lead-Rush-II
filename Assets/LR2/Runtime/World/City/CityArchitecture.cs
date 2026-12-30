namespace LR2.World.City
{
    /// <summary>Lane B: facades, storeys above the play area, interiors, the ring and the far skyline. Visual only.</summary>
    public static partial class CityArchitecture
    {
        public static void Build(CityContext c)
        {
            CityGrey.Build(c);      // A0's grey stand-ins; lane B takes this line out when its own fronts stand
        }
    }
}
