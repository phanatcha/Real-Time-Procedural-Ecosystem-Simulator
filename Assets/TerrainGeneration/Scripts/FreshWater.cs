using UnityEngine;

namespace Boreal.TerrainGeneration
{
    // Rivers and lakes are fresh water; the sea is salt. Animals drink fresh water, and only fresh water freezes. Both
    // come from how strongly the terrain carved a point as river or lake. A lake's water reaches out to where its carving
    // starts, where its strength is still tiny, so any lake strength counts; rivers fade out into the sea, so a river
    // only counts where it is cut in clearly.
    public static class FreshWater
    {
        // Highest above mean sea level that tides and tsunamis reach (item 77), so coastal water tiles and sea masks cover it.
        public const float MaxSeaRise = 6f;

        // 0 for the sea, 1 for a river or lake, blending over a short band where a river meets the sea.
        public static float Amount(float riverStrength, float lakeStrength)
        {
            return Mathf.Max(Mathf.Clamp01(lakeStrength * 100f), Mathf.Clamp01((riverStrength - 0.02f) / 0.06f));
        }

        public static bool IsFresh(float riverStrength, float lakeStrength) => Amount(riverStrength, lakeStrength) >= 0.5f;

        // True when a land point near waterHeight sits on a salt-sea coast rather than an inland lake or river bank.
        public static bool IsSeaShore(TerrainEnvironmentSampler sampler, in EnvironmentSample sample, float waterHeight)
        {
            if (sampler == null || !sample.isValid || IsFresh(sample.riverStrength, sample.lakeStrength)) return false;

            Vector2 origin = new Vector2(sample.position.x, sample.position.z);
            float[] radii = { 8f, 20f, 36f };
            bool sawFresh = false;
            for (int r = 0; r < radii.Length; r++)
            {
                float radius = radii[r];
                for (int d = 0; d < 8; d++)
                {
                    float angle = d * (Mathf.PI * 0.25f);
                    Vector2 check = origin + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                    if (!sampler.TrySample(check, out EnvironmentSample nearby) || !nearby.isValid) continue;
                    if (!nearby.isWater && nearby.position.y > waterHeight) continue;
                    if (!IsFresh(nearby.riverStrength, nearby.lakeStrength)) return true;
                    sawFresh = true;
                }
            }

            return !sawFresh && sample.position.y <= waterHeight;
        }

        // 1 on the salt sea and low coastal land open to it (up to MaxSeaRise above waterHeight), 0 on rivers, lakes,
        // their banks and inland hollows, so tides and tsunamis move the sea and its wet shore while fresh water stays still.
        public static float[,] SeaMask(HeightMap heightMap, float waterHeight, float worldSpacing,
            TerrainEnvironmentSampler sampler, Vector2 chunkCentre, float chunkWorldSize, out bool hasAnyWaterOrSeaCoast)
        {
            hasAnyWaterOrSeaCoast = false;
            if (heightMap.values == null) return null;

            int width = heightMap.values.GetLength(0);
            int height = heightMap.values.GetLength(1);
            float[,] sea = new float[width, height];
            if (float.IsInfinity(waterHeight) || float.IsNaN(waterHeight)) return sea;

            float[,] fresh = new float[width, height];
            float ceiling = waterHeight + MaxSeaRise + 2f;
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    float h = heightMap.values[x, y];
                    float r = heightMap.riverStrengthValues != null ? heightMap.riverStrengthValues[x, y] : 0f;
                    float l = heightMap.lakeStrengthValues != null ? heightMap.lakeStrengthValues[x, y] : 0f;
                    float f = Amount(r, l);
                    fresh[x, y] = f;
                    if (h <= waterHeight)
                    {
                        hasAnyWaterOrSeaCoast = true;
                        if (f < 0.5f) sea[x, y] = 1f - f;
                    }
                }
            }

            // A beach chunk whose shoreline sits just inside the neighbouring chunk still needs its sea reach seeded.
            if (sampler != null && chunkWorldSize > 0f && heightMap.minValue <= ceiling)
            {
                float half = chunkWorldSize * 0.5f + Mathf.Max(8f, worldSpacing * 4f);
                for (int edgeY = -1; edgeY <= 1; edgeY++)
                {
                    for (int edgeX = -1; edgeX <= 1; edgeX++)
                    {
                        if (edgeX == 0 && edgeY == 0) continue;
                        int gx = edgeX < 0 ? 0 : edgeX > 0 ? width - 1 : width / 2;
                        int gy = edgeY < 0 ? height - 1 : edgeY > 0 ? 0 : height / 2;
                        if (heightMap.values[gx, gy] > ceiling) continue;
                        Vector2 outside = chunkCentre + new Vector2(edgeX * half, edgeY * half);
                        if (!sampler.TrySample(outside, out EnvironmentSample sample) || !sample.isValid) continue;
                        if (sample.isWater || sample.position.y <= waterHeight)
                        {
                            float f = Amount(sample.riverStrength, sample.lakeStrength);
                            fresh[gx, gy] = Mathf.Max(fresh[gx, gy], f);
                            if (f < 0.5f) sea[gx, gy] = Mathf.Max(sea[gx, gy], 1f - f);
                        }
                    }
                }
            }

            float decay = Mathf.Max(0.004f, Mathf.Max(0.5f, worldSpacing) / 120f);
            for (int pass = 0; pass < 2; pass++)
            {
                for (int y = 0; y < height; y++)
                {
                    for (int x = 1; x < width; x++)
                    {
                        if (heightMap.values[x, y] > ceiling) continue;
                        sea[x, y] = Mathf.Max(sea[x, y], sea[x - 1, y] - decay);
                        fresh[x, y] = Mathf.Max(fresh[x, y], fresh[x - 1, y] - decay);
                    }
                    for (int x = width - 2; x >= 0; x--)
                    {
                        if (heightMap.values[x, y] > ceiling) continue;
                        sea[x, y] = Mathf.Max(sea[x, y], sea[x + 1, y] - decay);
                        fresh[x, y] = Mathf.Max(fresh[x, y], fresh[x + 1, y] - decay);
                    }
                }
                for (int x = 0; x < width; x++)
                {
                    for (int y = 1; y < height; y++)
                    {
                        if (heightMap.values[x, y] > ceiling) continue;
                        sea[x, y] = Mathf.Max(sea[x, y], sea[x, y - 1] - decay);
                        fresh[x, y] = Mathf.Max(fresh[x, y], fresh[x, y - 1] - decay);
                    }
                    for (int y = height - 2; y >= 0; y--)
                    {
                        if (heightMap.values[x, y] > ceiling) continue;
                        sea[x, y] = Mathf.Max(sea[x, y], sea[x, y + 1] - decay);
                        fresh[x, y] = Mathf.Max(fresh[x, y], fresh[x, y + 1] - decay);
                    }
                }
            }

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    float h = heightMap.values[x, y];
                    if (h <= waterHeight)
                    {
                        float r = heightMap.riverStrengthValues != null ? heightMap.riverStrengthValues[x, y] : 0f;
                        float l = heightMap.lakeStrengthValues != null ? heightMap.lakeStrengthValues[x, y] : 0f;
                        sea[x, y] = 1f - Amount(r, l);
                    }
                    else if (sea[x, y] <= 0.01f)
                    {
                        sea[x, y] = 0f;
                    }
                    else
                    {
                        float mask = Mathf.Clamp01(0.5f + (sea[x, y] - fresh[x, y]) * 4f) * Mathf.Clamp01(sea[x, y] * 4f);
                        sea[x, y] = mask;
                        if (mask > 0.01f && h <= waterHeight + MaxSeaRise) hasAnyWaterOrSeaCoast = true;
                    }
                }
            }

            return sea;
        }
    }
}
