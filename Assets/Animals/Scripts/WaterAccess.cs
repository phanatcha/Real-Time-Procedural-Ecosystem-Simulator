using Boreal.TerrainGeneration;
using UnityEngine;

namespace Boreal.Animals
{
    // How an animal moves in water. Every animal can wade in shallow water, but slowly and at a steep energy cost.
    // Deep water needs a swimming ability of at least deepWaterAbility, which comes from fins (and a little from
    // long legs; see AnimalBodyPlan). The better the swimmer, the faster it moves in water and the less extra
    // energy water costs it, so even small fins pay off in the shallows.
    [System.Serializable]
    public struct WaterMovement
    {
        [Tooltip("Speed in water with no swimming ability, as a fraction of the animal's gene speed.")]
        public float wadingSpeed;
        [Tooltip("Speed in water at full swimming ability, as a fraction of the animal's gene speed.")]
        public float swimmingSpeed;
        [Tooltip("Energy use in water with no swimming ability, as a multiple of the animal's normal energy use.")]
        public float wadingEnergyCost;
        [Tooltip("Swimming ability needed to enter deep water. From this ability on, water costs no extra energy.")]
        [Range(0f, 1f)] public float deepWaterAbility;

        public static WaterMovement Default => new WaterMovement
        {
            wadingSpeed = 0.3f,
            swimmingSpeed = 1.3f,
            wadingEnergyCost = 4f,
            deepWaterAbility = 0.5f
        };

        public bool CanSwimDeepWater(float swimmingAbility) => swimmingAbility >= deepWaterAbility;

        // Fraction of the gene speed the animal moves at in water.
        public float SpeedMultiplier(float swimmingAbility) =>
            Mathf.Max(0.01f, Mathf.Lerp(wadingSpeed, swimmingSpeed, Mathf.Clamp01(swimmingAbility)));

        // Multiple of the animal's normal energy use while it is in water.
        public float EnergyMultiplier(float swimmingAbility)
        {
            float progress = deepWaterAbility > 0f ? Mathf.Clamp01(swimmingAbility / deepWaterAbility) : 1f;
            return Mathf.Max(0f, Mathf.Lerp(wadingEnergyCost, 1f, progress));
        }

        // What a metre of water costs the animal's route planning compared with a metre of land: how much longer it
        // takes, times how much more energy it burns. Routes then only cross water when it saves enough walking.
        // landSpeedMultiplier is the body's effect on land speed (legs, plates, fins). Unity needs costs of at least 1.
        public float PathCost(float swimmingAbility, float landSpeedMultiplier)
        {
            float slowdown = Mathf.Max(0.01f, landSpeedMultiplier) / SpeedMultiplier(swimmingAbility);
            return Mathf.Max(1f, slowdown * EnergyMultiplier(swimmingAbility));
        }
    }

    // Where water is and which parts of it an animal may use. HabitatNavigation builds the water surface into the
    // NavMesh as extra areas, and each animal's area mask and costs come from its swimming ability. Rivers and lakes
    // have areas of their own, because they freeze in winter: while they are frozen every animal may walk on them as
    // on land, without the NavMesh being rebuilt.
    public static class WaterAccess
    {
        // NavMesh areas of the water surface. Areas 0-2 are Unity's Walkable, Not Walkable and Jump. These are used
        // by number, so the project's Navigation settings don't need to name them. Dead zones (see SeaBiomes) are
        // deep water with their own area, so routes can be charged extra for crossing them. Fresh water (rivers and
        // lakes, see FreshWater) is shallow or deep like the sea, and never a dead zone.
        public const int ShallowWaterArea = 3;
        public const int DeepWaterArea = 4;
        public const int DeadZoneArea = 5;
        public const int FreshShallowWaterArea = 6;
        public const int FreshDeepWaterArea = 7;
        // Coastal land flooded at high tide (0 to +0.5 m above mean sea level) and shallow sea bed uncovered at low
        // tide (-0.5 to 0 m), item 77. Their access and path costs flip with the tide without rebuilding the NavMesh.
        public const int LowShoreArea = 8;
        public const int TidalFlatArea = 9;
        public const int FreshWaterAreas = (1 << FreshShallowWaterArea) | (1 << FreshDeepWaterArea);
        public const int WaterAreas = (1 << ShallowWaterArea) | (1 << DeepWaterArea) | (1 << DeadZoneArea) |
                                      (1 << TidalFlatArea) | FreshWaterAreas;
        public const int ShallowWaterAreas = (1 << ShallowWaterArea) | (1 << FreshShallowWaterArea) | (1 << TidalFlatArea);
        public const int AllAreas = -1;
        public const int LandAreas = AllAreas & ~WaterAreas;
        public const int WadingAreas = AllAreas & ~((1 << DeepWaterArea) | (1 << DeadZoneArea) | (1 << FreshDeepWaterArea));

        // Increments whenever ice or the tide flips which NavMesh areas are dry, wadeable or deep, so animals only
        // update their NavMeshAgent masks and costs when something actually changed.
        public static int StateVersion { get; private set; }

        // How far rivers and lakes have frozen over, 0-1, set by the season clock. They bear an animal's weight once
        // they are covered (1), and stay walkable while they thaw until half the ice has gone, so animals out on the
        // ice in spring have time to reach the shore.
        public const float ThawedBelowIce = 0.5f;
        public static float IceCover { get; private set; }
        public static bool FreshWaterFrozen { get; private set; }

        public static void SetIce(float cover)
        {
            IceCover = Mathf.Clamp01(cover);
            bool wasFrozen = FreshWaterFrozen;
            if (IceCover >= 0.999f) FreshWaterFrozen = true;
            else if (IceCover < ThawedBelowIce) FreshWaterFrozen = false;
            if (FreshWaterFrozen != wasFrozen) StateVersion++;
        }

        // Sea-level offset in metres from the daily tide and any tsunami (item 77). Hysteresis keeps animals from
        // dithering as the water crosses each band: low tide uncovers the tidal flat, high tide floods the low shore,
        // and a tsunami deeper than WadingDepth closes flooded coastal bands to non-swimmers.
        public const float ExposeFlatBelowTide = -0.18f;
        public const float FloodFlatAboveTide = -0.10f;
        public const float FloodLowShoreAboveTide = 0.18f;
        public const float DryLowShoreBelowTide = 0.10f;

        public static float TideOffset { get; private set; }
        public static bool TidalFlatExposed { get; private set; }
        public static bool LowShoreFlooded { get; private set; }
        public static bool TidalFlatDeep { get; private set; }
        public static bool LowShoreDeep { get; private set; }
        public static bool SeaShallowsDeep { get; private set; }

        public static void SetTide(float seaOffset)
        {
            TideOffset = seaOffset;
            bool exposed = TidalFlatExposed;
            if (seaOffset <= ExposeFlatBelowTide) exposed = true;
            else if (seaOffset > FloodFlatAboveTide) exposed = false;

            bool shoreFlooded = LowShoreFlooded;
            if (seaOffset >= FloodLowShoreAboveTide) shoreFlooded = true;
            else if (seaOffset < DryLowShoreBelowTide) shoreFlooded = false;

            float flatDeepThreshold = WadingDepth - DayCycle.SpringTide;
            bool flatDeep = TidalFlatDeep;
            if (seaOffset > flatDeepThreshold + 0.05f) flatDeep = true;
            else if (seaOffset < flatDeepThreshold - 0.05f) flatDeep = false;

            bool shoreDeep = LowShoreDeep;
            if (seaOffset > WadingDepth + 0.05f) shoreDeep = true;
            else if (seaOffset < WadingDepth - 0.05f) shoreDeep = false;

            bool shallowsDeep = SeaShallowsDeep;
            if (seaOffset > 0.55f) shallowsDeep = true;
            else if (seaOffset < 0.45f) shallowsDeep = false;

            if (exposed != TidalFlatExposed || shoreFlooded != LowShoreFlooded ||
                flatDeep != TidalFlatDeep || shoreDeep != LowShoreDeep || shallowsDeep != SeaShallowsDeep)
            {
                TidalFlatExposed = exposed;
                LowShoreFlooded = shoreFlooded;
                TidalFlatDeep = flatDeep;
                LowShoreDeep = shoreDeep;
                SeaShallowsDeep = shallowsDeep;
                StateVersion++;
            }
        }

        // Areas closed to non-swimmers right now because a tsunami or high water has made them deeper than wadingDepth.
        public static int ClosedSurgeAreas =>
            (TidalFlatDeep ? 1 << TidalFlatArea : 0) |
            (LowShoreDeep ? 1 << LowShoreArea : 0) |
            (SeaShallowsDeep ? 1 << ShallowWaterArea : 0);

        // Dry ground (including the exposed tidal flat at low tide, excluding the flooded low shore at high tide), plus
        // frozen rivers and lakes: where an animal that can't swim may choose to wander or rest.
        public static int WalkableAreas
        {
            get
            {
                int areas = LandAreas;
                if (LowShoreFlooded) areas &= ~(1 << LowShoreArea);
                if (TidalFlatExposed && !TidalFlatDeep) areas |= 1 << TidalFlatArea;
                if (FreshWaterFrozen) areas |= FreshWaterAreas;
                return areas;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            IceCover = 0f;
            FreshWaterFrozen = false;
            TideOffset = 0f;
            TidalFlatExposed = false;
            LowShoreFlooded = false;
            TidalFlatDeep = false;
            LowShoreDeep = false;
            SeaShallowsDeep = false;
            StateVersion = 0;
        }

        // How far above the water level the NavMesh may sit and still count as water. The NavMesh stores heights in
        // small steps, so its flat water surface can end up slightly above the true level.
        public const float SurfaceTolerance = 0.4f;

        // Height of the mean water surface in the current world, set by HabitatNavigation. Negative infinity when there
        // is no water to use, so nothing counts as being in water.
        public static float SurfaceHeight { get; set; } = float.NegativeInfinity;

        // Current height of the salt sea, moving with tides and tsunamis; rivers and lakes stay at SurfaceHeight.
        public static float CurrentSeaHeight => HasWater ? SurfaceHeight + TideOffset : float.NegativeInfinity;

        public static bool HasWater => !float.IsNegativeInfinity(SurfaceHeight);

        // Water up to this deep is shallow enough for every animal to wade, set by HabitatNavigation with the surface.
        public static float WadingDepth { get; set; } = 1f;

        // True when an animal whose NavMesh position is at this height is on the mean water surface.
        public static bool IsInWater(float navigationHeight) => navigationHeight <= SurfaceHeight + SurfaceTolerance;

        // The areas an animal may travel through: deep water only if it can swim there, or once rivers and lakes have
        // frozen over, on their ice; coastal bands deeper than wadingDepth during a surge also close to non-swimmers.
        public static int AreaMask(bool canSwimDeepWater)
        {
            if (canSwimDeepWater) return AllAreas;
            int mask = (FreshWaterFrozen ? WadingAreas | (1 << FreshDeepWaterArea) : WadingAreas) & ~ClosedSurgeAreas;
            return mask;
        }

        public enum Surface
        {
            None,
            Land,
            ShallowWater,
            DeepWater,
            DeadZone,
            FreshShallowWater,
            FreshDeepWater,
            LowShore,
            TidalFlat
        }

        // One corner of a navigation triangle: land an animal can stand on (perhaps on the low tidal shore), water of
        // some depth (perhaps on the tidal flat, in a dead zone, or fresh), or neither (a cliff, or outside the habitat).
        public readonly struct Corner
        {
            public readonly bool usable;
            public readonly bool isWater;
            public readonly float depth;
            public readonly bool deadZone;
            public readonly bool fresh;
            public readonly bool lowShore;
            public readonly bool tidalFlat;

            Corner(bool usable, bool isWater, float depth, bool deadZone, bool fresh, bool lowShore, bool tidalFlat)
            {
                this.usable = usable;
                this.isWater = isWater;
                this.depth = depth;
                this.deadZone = deadZone;
                this.fresh = fresh;
                this.lowShore = lowShore;
                this.tidalFlat = tidalFlat;
            }

            public static Corner Unusable => default;
            public static Corner Land => new Corner(true, false, 0f, false, false, false, false);
            public static Corner LowShore => new Corner(true, false, 0f, false, false, true, false);
            public static Corner TidalFlat(float depth) =>
                new Corner(true, true, Mathf.Max(0f, depth), false, false, false, true);
            public static Corner Water(float depth, bool deadZone = false, bool fresh = false) =>
                new Corner(true, true, Mathf.Max(0f, depth), deadZone && !fresh, fresh, false, false);
        }

        // The surface a navigation triangle becomes. Any unusable corner leaves a hole. A triangle with no water is
        // land, or LowShore when any corner sits in the high-tide shore band. A triangle whose water corners all lie on
        // the tidal flat (including the ramp onto the shore) is TidalFlat. Deeper salt or fresh water classifies as
        // shallow, deep or dead zone; where a river meets the sea, the sea wins, so river mouths never freeze across.
        public static Surface ClassifyTriangle(Corner a, Corner b, Corner c, float wadingDepth)
        {
            if (!a.usable || !b.usable || !c.usable) return Surface.None;
            if (!a.isWater && !b.isWater && !c.isWater)
            {
                return a.lowShore || b.lowShore || c.lowShore ? Surface.LowShore : Surface.Land;
            }

            bool fresh = (!a.isWater || a.fresh) && (!b.isWater || b.fresh) && (!c.isWater || c.fresh);
            float deepest = Mathf.Max(a.depth, Mathf.Max(b.depth, c.depth));
            bool onTidalFlat = !fresh && deepest <= DayCycle.SpringTide &&
                               (a.tidalFlat || b.tidalFlat || c.tidalFlat) &&
                               (!a.isWater || a.tidalFlat) && (!b.isWater || b.tidalFlat) && (!c.isWater || c.tidalFlat);
            if (onTidalFlat) return Surface.TidalFlat;
            if (deepest <= wadingDepth) return fresh ? Surface.FreshShallowWater : Surface.ShallowWater;
            if (fresh) return Surface.FreshDeepWater;
            return a.deadZone || b.deadZone || c.deadZone ? Surface.DeadZone : Surface.DeepWater;
        }

        public static int AreaOf(Surface surface) => surface switch
        {
            Surface.ShallowWater => ShallowWaterArea,
            Surface.DeepWater => DeepWaterArea,
            Surface.DeadZone => DeadZoneArea,
            Surface.FreshShallowWater => FreshShallowWaterArea,
            Surface.FreshDeepWater => FreshDeepWaterArea,
            Surface.LowShore => LowShoreArea,
            Surface.TidalFlat => TidalFlatArea,
            _ => 0
        };

        // Rivers and lakes; the sea is salt.
        public static bool IsFresh(in EnvironmentSample sample)
        {
            return sample.isValid && sample.isWater && FreshWater.IsFresh(sample.riverStrength, sample.lakeStrength);
        }
    }
}
