using UnityEngine;

namespace LR2.FX
{
    /// <summary>
    /// D60: the materials runtime effects use, saved as assets by LR2ContentBuilder.BuildFx under Resources so player builds
    /// include them. Fire, smoke, mist and barrel heat used to build HDRP/Unlit transparent materials at runtime; a player
    /// build strips the shader variants no built material uses, so those effects rendered as opaque quads ("the flames and
    /// the smokes are literal not see through boxes", user 11-18). FireHazard also looked for M_FX_Spark/M_FX_Smoke under
    /// Resources, where they never were. These materials use LR2/ParticleUnlit (no keywords, nothing to strip) or a validated
    /// HDRP template, with the Unity Particle Pack flipbooks (fire 6x6, steam 8x8) when that pack is installed.
    /// </summary>
    public class LR2FxLibrary : ScriptableObject
    {
        public const string ResourcePath = "LR2/FXLibrary";

        [Header("Fire hazard")]
        public Material fire;
        public Vector2Int fireTiles = Vector2Int.one;
        public Material smoke;
        public Vector2Int smokeTiles = Vector2Int.one;
        public Material embers;
        [Tooltip("B87: soft additive glow at the base of a fire.")]
        public Material fireGlow;

        [Header("Capture zone (B100)")]
        [Tooltip("HDRP decal: crisp dashed outer capture ring, projected onto whatever ground is below.")]
        public Material zoneRingOuter;
        [Tooltip("HDRP decal: solid inner core ring.")]
        public Material zoneRingCore;

        [Header("Atmosphere")]
        public Material mist;
        public Vector2Int mistTiles = Vector2Int.one;

        [Header("Weapon heat")]
        public Material barrelSmoke;
        public Vector2Int barrelSmokeTiles = Vector2Int.one;
        public Material muzzleHeat;
        public Material heatHaze;

        [Header("Weapon FX v2 (B242), filled by LR2WeaponFxBuilder")]
        [Tooltip("LR2/ParticleLit material on the 4x4 gas atlas (sixteen different soft puffs): steam of pipes and of the capture tower.")]
        public Material smokeLit;
        public Vector2Int smokeLitTiles = new Vector2Int(4, 4);
        [Tooltip("Unit tube along -z (u = 1 at the muzzle) for the glowing barrel, and its additive heat-ramp material.")]
        public Mesh barrelGlowMesh;
        public Material barrelGlowMat;
        [Tooltip("B273: the burning rounds (LR2/Tracer), drawn by LR2TracerFx.")]
        public Material tracer;
        [Tooltip("Oval chain link (also the pin ring) and the tag of the gun charm, with their materials.")]
        public Mesh ornamentLinkMesh;
        public Mesh ornamentTagMesh;
        public Material ornamentChainMat;
        public Material ornamentTagMat;

        [Header("Storm (B289)")]
        [Tooltip("HDRP decal: the burnt branching figure a ground strike leaves.")]
        public Material lightningScorch;
        [Tooltip("HDRP decal, emission only: the glowing core of a fresh strike mark; fades as it cools.")]
        public Material lightningGlow;
        [Tooltip("B220, HDRP decal: the soot a grenade leaves on the floor and on the walls near it (LR2ContentBuilder.BuildBlastMarks).")]
        public Material blastScorch;
        [Tooltip("B220, HDRP decal: the wider charred patch of a fuel drum or a gas bottle.")]
        public Material fuelScorch;
        [Tooltip("B220, HDRP decal with a normal map: the shallow pit a grenade blows into a hard floor (broken concrete, light).")]
        public Material blastCrater;
        [Tooltip("B220, HDRP decal with a normal map: the same pit in soil (turned earth, dark).")]
        public Material blastCraterSoil;
        [Tooltip("B326, HDRP Lit, double-sided, cut out where torn: a red range flag.")]
        public Material clothFlag;
        [Tooltip("B326: torn olive canvas.")]
        public Material clothCanvas;
        [Tooltip("B326: a faded blue tarp.")]
        public Material clothTarp;
        [Tooltip("B326: an off-white sheet.")]
        public Material clothSheet;
        [Tooltip("B294, HDRP Lit: the dark coated glass of a scope lens seen from outside the beam. Takes the reflections of the place (ray traced when they are).")]
        public Material scopeGlass;
        [Tooltip("B297, HDRP Lit, transparent with its mirror light kept: the second surface on the pane of a holographic or red dot sight.")]
        public Material sightMirror;
        [Tooltip("B298: the steel of the suppressor that LR2SuppressorPart builds for guns without one of their own.")]
        public Material suppressorSteel;

        [Header("Broken walls (B352)")]
        [Tooltip("The inside of a broken wall and its rubble: brick walls (also under a coat), concrete and blocks, the coat itself.")]
        public Material wallCoreRed;
        public Material wallCoreGrey;
        /// <summary>The mortar of a brick wall, seen where the break runs along a joint.</summary>
        public Material wallMortar;
        /// <summary>Not drawn itself: keeps the variant of HDRP/Lit in the build that falling pieces use (the picture fixed to the piece).</summary>
        public Material wallPiece;
        public Material wallCoat;
        [Tooltip("The brickwork that shows where the coat of render has come off.")]
        public Material wallBareBrick;
        [Tooltip("Splinters of broken boards.")]
        public Material wallSplinter;

        [Header("Unity Particle Pack (B112, re-materialised by PackFx)")]
        public GameObject packExplosion;        // TinyExplosion: gas cylinders and other explosive props
        public GameObject packEnergyExplosion;  // EnergyExplosion: seeker drones
        public GameObject packSparks;           // ElectricalSparks: shorting light fittings
        public GameObject packSteam;            // PressurisedSteam: a punctured pipe vents
        public GameObject packSteamStatic;      // PressurizedSteamStatic: standing leaks on pipe runs

        private static LR2FxLibrary _instance;
        private static bool _loaded;

        public static LR2FxLibrary Instance
        {
            get
            {
                if (!_loaded)
                {
                    _loaded = true;
                    _instance = Resources.Load<LR2FxLibrary>(ResourcePath);
                }
                return _instance;
            }
        }

        /// <summary>Plays a flipbook sheet once over each particle's life; turns the module off for a single image.</summary>
        public static void ApplyFlipbook(ParticleSystem ps, Vector2Int tiles, float cycles = 1f)
        {
            if (ps == null) return;
            var sheet = ps.textureSheetAnimation;
            if (tiles.x * tiles.y <= 1)
            {
                sheet.enabled = false;
                return;
            }
            sheet.enabled = true;
            sheet.mode = ParticleSystemAnimationMode.Grid;
            sheet.numTilesX = Mathf.Max(1, tiles.x);
            sheet.numTilesY = Mathf.Max(1, tiles.y);
            sheet.animation = ParticleSystemAnimationType.WholeSheet;
            sheet.timeMode = ParticleSystemAnimationTimeMode.Lifetime;
            sheet.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0f, 1f, 0.999f));
            sheet.cycleCount = Mathf.Max(1, Mathf.RoundToInt(cycles));
        }

        /// <summary>Sets a material's tint on whichever colour property its shader has.</summary>
        public static void SetTint(Material m, Color c)
        {
            if (m == null) return;
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_UnlitColor")) m.SetColor("_UnlitColor", c);
        }
    }
}
