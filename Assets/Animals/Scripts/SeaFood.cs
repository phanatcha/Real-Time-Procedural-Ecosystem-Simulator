using UnityEngine;

namespace Boreal.Animals
{
    // How much food one sea biome grows, compared with plants on land.
    [System.Serializable]
    public struct SeaFoodYield
    {
        [Tooltip("Chance that a plant cell in this biome holds food.")]
        [Range(0f, 1f)] public float chance;
        [Tooltip("Nutrition of each plant, as a multiple of the Food Spawner's base nutrition.")]
        [Min(0f)] public float nutrition;
        [Tooltip("Time to regrow once eaten, as a multiple of the Food Spawner's base regrowth time.")]
        [Min(0.1f)] public float regrowth;

        public SeaFoodYield(float chance, float nutrition, float regrowth)
        {
            this.chance = chance;
            this.nutrition = nutrition;
            this.regrowth = regrowth;
        }

        public static SeaFoodYield None => default;
    }

    // Intertidal food anchored on the tidal flat (item 77), uncovered for land animals at low tide.
    public enum TidalFood : byte
    {
        None,
        Seaweed,
        Mussels
    }

    // What grows in the sea: one kind of plant per biome (see SeaBiomes), plus seaweed and mussels on the tidal flat
    // (item 77), each with its own density, richness and regrowth time. All of them grow best in cold water, since the
    // sea's surface is at most a few degrees above freezing. Dead zones grow nothing.
    [System.Serializable]
    public struct SeaFoodRules
    {
        [Tooltip("Seagrass meadows: modest food on the sandy shallows.")]
        public SeaFoodYield seagrass;
        [Tooltip("Kelp forests: plentiful food along rocky coasts, the sea's main food source.")]
        public SeaFoodYield kelp;
        [Tooltip("Cold-water reefs: the richest food, in patches, slow to regrow.")]
        public SeaFoodYield reef;
        [Tooltip("Plankton in the open sea: sparse and poor, so crossing it takes energy reserves.")]
        public SeaFoodYield plankton;
        [Tooltip("Bladderwrack seaweed on the tidal flat (item 77): plant food uncovered at low tide.")]
        public SeaFoodYield seaweed;
        [Tooltip("Mussel beds on stones of the tidal flat (item 77): stationary meat uncovered at low tide.")]
        public SeaFoodYield mussels;

        [Header("Growth Temperature")]
        [Tooltip("Sea plants stop growing at or below this surface temperature, in degrees Celsius.")]
        public float minimumGrowthTemperature;
        [Tooltip("Sea plants grow fastest between this temperature and the next.")]
        public float optimalGrowthTemperatureMin;
        public float optimalGrowthTemperatureMax;
        [Tooltip("Sea plants stop growing at or above this temperature.")]
        public float maximumGrowthTemperature;

        // Starting values, to be tuned in Unity. Measured on seed FOREST-001, the sea's surface ranges from about
        // -6.5 to +4.3 C, so even the coldest water still grows some food, at about a third of the best rate.
        public static SeaFoodRules Default => new SeaFoodRules
        {
            seagrass = new SeaFoodYield(0.4f, 0.8f, 1f),
            kelp = new SeaFoodYield(0.6f, 1.2f, 1f),
            reef = new SeaFoodYield(0.5f, 2f, 2f),
            plankton = new SeaFoodYield(0.03f, 0.6f, 1f),
            seaweed = new SeaFoodYield(0.55f, 1f, 0.9f),
            mussels = new SeaFoodYield(0.45f, 1.3f, 1.4f),
            minimumGrowthTemperature = -10f,
            optimalGrowthTemperatureMin = 0f,
            optimalGrowthTemperatureMax = 10f,
            maximumGrowthTemperature = 20f
        };

        public SeaFoodYield Yield(SeaBiome biome) => biome switch
        {
            SeaBiome.SeagrassMeadow => seagrass,
            SeaBiome.KelpForest => kelp,
            SeaBiome.ColdWaterReef => reef,
            SeaBiome.OpenSea => plankton,
            _ => SeaFoodYield.None
        };

        public SeaFoodYield TidalYield(TidalFood kind) => kind switch
        {
            TidalFood.Seaweed => seaweed,
            TidalFood.Mussels => mussels,
            _ => SeaFoodYield.None
        };

        // Chooses mussels on rockier tidal flats and scattered erratic boulders, and bladderwrack seaweed elsewhere.
        public static TidalFood ChooseTidalFood(SeaBiome biome, float patchRoll)
        {
            if (biome == SeaBiome.None || biome == SeaBiome.DeadZone) return TidalFood.None;
            bool rocky = biome == SeaBiome.KelpForest || biome == SeaBiome.ColdWaterReef;
            return (rocky ? patchRoll < 0.65f : patchRoll < 0.35f) ? TidalFood.Mussels : TidalFood.Seaweed;
        }

        // Fraction of the fastest regrowth at this surface temperature: zero outside the growth range, rising to 1
        // across the optimal range and falling back to zero above it.
        public float GrowthRate(float surfaceCelsius)
        {
            float minimum = minimumGrowthTemperature;
            float maximum = Mathf.Max(minimum + 0.01f, maximumGrowthTemperature);
            float optimalMin = Mathf.Clamp(optimalGrowthTemperatureMin, minimum, maximum);
            float optimalMax = Mathf.Clamp(optimalGrowthTemperatureMax, optimalMin, maximum);
            if (float.IsNaN(surfaceCelsius) || surfaceCelsius <= minimum || surfaceCelsius >= maximum) return 0f;
            if (surfaceCelsius < optimalMin) return Mathf.InverseLerp(minimum, optimalMin, surfaceCelsius);
            return surfaceCelsius <= optimalMax ? 1f : 1f - Mathf.InverseLerp(optimalMax, maximum, surfaceCelsius);
        }

        // Plankton by the time of day (item 76): zooplankton rise to the surface to feed at night and sink by day to hide
        // from fish (diel vertical migration), and bright moonlight keeps them deeper. As a multiple of the open sea's
        // nutrition: half by day, one and a half on a moonless night, 1.1 under a full moon high in the sky, and in
        // between through twilight. Over a year the average is about 1, more in the long winter nights, less in summer.
        public const float PlanktonByDay = 0.5f;
        public const float PlanktonOnADarkNight = 1.5f;
        public const float PlanktonUnderAFullMoon = 1.1f;

        public static float PlanktonAtSurface(float daylight, float moonlight)
        {
            float night = Mathf.Lerp(PlanktonOnADarkNight, PlanktonUnderAFullMoon, Mathf.Clamp01(moonlight));
            return Mathf.Lerp(night, PlanktonByDay, Mathf.Clamp01(daylight));
        }

        public static string PlantName(SeaBiome biome) => biome switch
        {
            SeaBiome.SeagrassMeadow => "Seagrass",
            SeaBiome.KelpForest => "Kelp",
            SeaBiome.ColdWaterReef => "Reef",
            SeaBiome.OpenSea => "Plankton",
            _ => "Plant"
        };

        public static string TidalName(TidalFood kind) => kind switch
        {
            TidalFood.Seaweed => "Seaweed",
            TidalFood.Mussels => "Mussels",
            _ => "Plant"
        };
    }
}
