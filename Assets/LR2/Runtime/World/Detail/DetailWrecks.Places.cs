namespace LR2.World.Detail
{
    internal sealed partial class DetailWrecks
    {
        /// <summary>
        /// Where the things stand on each map. Everything is behind the player clip, or above head height on what already blocks, and
        /// where walls are higher than a car it lies on top of a container or behind the see-through fence, so that it is seen.
        /// </summary>
        private static void Places(string map, DetailSink s)
        {
            switch (map)
            {
                case "Test":
                    Car(s, At(0f, 0f, 0f, 0f), CarBody.Hatch, 11, true); Own(s);
                    Car(s, At(0f, 0f, 6f, 0f), CarBody.Estate, 29, true); Own(s);
                    Car(s, At(0f, 0f, 12f, 0f), CarBody.Van, 47, true); Own(s);
                    Bus(s, At(20f, 0f, 0f, 0f), 5, true); Own(s);
                    Tram(s, At(40f, 0f, 0f, 0f), 7); Own(s);
                    Truck(s, At(62f, 0f, 0f, 0f), 9); Own(s);
                    break;

                case "Deadsector":
                    // behind the fences of the south east (three) and north west (one) shoulders, half sunk in the rubble there
                    Car(s, At(35.3f, 0.3f, -12.1f, 95f, 3f, -5f), CarBody.Estate, 101, false); Own(s);
                    Car(s, At(29.3f, 0.45f, -25.9f, 139f, -4f, 7f), CarBody.Hatch, 102, false); Own(s);
                    Car(s, At(33.2f, 0.4f, -19.8f, 116f, 5f, 4f), CarBody.Van, 103, false); Own(s);
                    Car(s, At(-33.1f, 0.3f, 19.8f, -64f, -3f, -8f), CarBody.Hatch, 104, false); Own(s);
                    // thrown on top of the containers of the south and east ends
                    Car(s, At(-1.3f, 2.46f, -36.3f, -164f, 0f, 2f), CarBody.Hatch, 105, false); Own(s);
                    Car(s, At(35f, 2.68f, -4.7f, 93f, 2f, 5f), CarBody.Estate, 106, false); Own(s);
                    // the bus on its roof across the container at the north end
                    Bus(s, At(1.9f, 2.7f, 35.1f, 31f, 2f), 201, false); Own(s);
                    // the tram off its rails at the west end, its nose up on the last container
                    Tram(s, At(-38.7f, 1.65f, 9.6f, 40f, 15f, 6f), 202); Own(s);
                    DeadsectorSky(s);
                    break;

                case "Saltworks":
                    // cars on the containers of the south east corner
                    Car(s, At(28.7f, 2.5f, -24.5f, 146f, 0f, -3f), CarBody.Hatch, 301, false); Own(s);
                    Car(s, At(32.6f, 2.56f, -19.8f, 103f, 1f, 2f), CarBody.Van, 302, false); Own(s);
                    // the truck that ran up onto the container from outside
                    Truck(s, At(36.5f, 1.32f, -15.9f, -169f, 28f), 303); Own(s);
                    SaltworksSky(s);
                    break;

                case "TestRange":
                    Car(s, At(32.4f, 2.57f, 22.1f, -130f, 0f, 3f), CarBody.Estate, 401, false); Own(s);
                    Car(s, At(-29.8f, 2.48f, -25.6f, 61f, 1f, -2f), CarBody.Hatch, 402, false); Own(s);
                    break;

                case "Foundry":
                    FoundrySky(s);
                    break;
            }
        }

        // every vehicle is one mesh of its own, not cut into the shared cells: one renderer (two with shadow and without)
        private static void Own(DetailSink s)
        {
            int number = 1;
            foreach (var p in s.Pieces) number = System.Math.Max(number, p.Group < 100 ? p.Group + 1 : 1);
            foreach (var p in s.Pieces) if (p.Group == 0) p.Group = number;
        }

        // the eight tidy boxes of the old skyline are hidden at run time (LR2Detail); this is the broken city in their place.
        // The big buildings at 49 m west, east and north stay, so the towers stand behind and between them.
        private static void DeadsectorSky(DetailSink s)
        {
            Tower(s, -62f, -27f, 13f, 11f, 11, DetailMat.Concrete, 501, 8f);
            Tower(s, -78f, 19f, 17f, 13f, 15, DetailMat.Paint, 502, -14f);
            Tower(s, -55f, 52f, 11f, 11f, 9, DetailMat.Concrete, 503, 27f);
            Tower(s, -24f, 72f, 15f, 10f, 13, DetailMat.Concrete, 504, -6f, 3.5f);
            Tower(s, 13f, 98f, 16f, 16f, 17, DetailMat.Paint, 505, 19f);
            Tower(s, 43f, 61f, 12f, 12f, 8, DetailMat.Concrete, 506, -31f);
            Tower(s, 74f, 33f, 14f, 12f, 14, DetailMat.Paint, 507, 11f);
            Tower(s, 66f, -13f, 11f, 9f, 10, DetailMat.Concrete, 508, -9f);
            Tower(s, 92f, -44f, 18f, 14f, 15, DetailMat.Concrete, 509, 24f);
            Tower(s, 33f, -64f, 14f, 11f, 12, DetailMat.Concrete, 510, 15f, -4f);
            Tower(s, -9f, -83f, 17f, 12f, 16, DetailMat.Paint, 511, -22f);
            Tower(s, -41f, -60f, 10f, 10f, 7, DetailMat.Concrete, 512, 38f);
            Crane(s, -68f, -5f, 36f, -35f, 520);
        }

        private static void SaltworksSky(DetailSink s)
        {
            Chimney(s, 68f, -44f, 34f, 1.8f, 601);
            Chimney(s, 75f, -35f, 27f, 1.5f, 602);
            Silos(s, -70f, -36f, 32f, 4, 3.4f, 17f, 603);
            Silos(s, 68f, 38f, -58f, 3, 3f, 15f, 604);
            Gantry(s, -66f, 36f, 58f, 17f, 17f, 605);
            Chimney(s, -30f, -76f, 38f, 2f, 606);
        }

        private static void FoundrySky(DetailSink s)
        {
            Chimney(s, -62f, -40f, 36f, 2f, 701);
            Chimney(s, -71f, -31f, 28f, 1.5f, 702);
            Chimney(s, 57f, 49f, 32f, 1.7f, 703);
            Silos(s, 66f, -36f, 62f, 4, 3.2f, 16f, 704);
            Silos(s, -58f, 47f, 40f, 3, 3f, 18f, 705);
            Gantry(s, 4f, -66f, 0f, 20f, 18f, 706);
        }
    }
}
