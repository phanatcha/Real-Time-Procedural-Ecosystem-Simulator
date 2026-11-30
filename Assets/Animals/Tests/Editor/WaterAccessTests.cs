using NUnit.Framework;

namespace Boreal.Animals.Tests
{
    public class WaterAccessTests
    {
        const float Tolerance = 0.0001f;
        const float WadingDepth = 1f;

        static readonly WaterMovement Water = WaterMovement.Default;

        [Test]
        public void FinsCanSproutByDefault()
        {
            Assert.IsTrue(BodyPlanMutation.Default.allowFins);
        }

        [Test]
        public void PlainBodyCanOnlyWade()
        {
            float ability = AnimalBodyPlan.Evaluate(CreateFounder()).swimmingAbility;

            Assert.AreEqual(0f, ability);
            Assert.IsFalse(Water.CanSwimDeepWater(ability));
        }

        [Test]
        public void FullTailFinReachesDeepWater()
        {
            AnimalGenome genome = CreateFounder();
            genome.SetPart(BodySite.Tail, BodyPartType.Fins, 1f);
            float ability = AnimalBodyPlan.Evaluate(genome).swimmingAbility;

            Assert.That(ability, Is.EqualTo(AnimalBodyPlan.TailFinSwimming).Within(Tolerance));
            Assert.IsTrue(Water.CanSwimDeepWater(ability));
        }

        [Test]
        public void FinsAddUpInProportionToTheirSize()
        {
            AnimalGenome genome = CreateFounder();
            genome.SetPart(BodySite.Back, BodyPartType.Fins, 0.5f);
            genome.SetPart(BodySite.FrontPair, BodyPartType.Fins, 0.4f);
            float expected = 0.5f * AnimalBodyPlan.BackFinSwimming + 0.4f * AnimalBodyPlan.PairedFinSwimming;

            Assert.That(AnimalBodyPlan.Evaluate(genome).swimmingAbility, Is.EqualTo(expected).Within(Tolerance));
        }

        [Test]
        public void LegsAloneHelpWadingButNeverReachDeepWater()
        {
            AnimalGenome genome = CreateFounder();
            genome.SetPart(BodySite.FrontPair, BodyPartType.Legs, 1f);
            genome.SetPart(BodySite.MiddlePair, BodyPartType.Legs, 1f);
            genome.SetPart(BodySite.RearPair, BodyPartType.Legs, 1f);
            float ability = AnimalBodyPlan.Evaluate(genome).swimmingAbility;

            Assert.That(ability, Is.EqualTo(AnimalBodyPlan.LegWadingSwimming).Within(Tolerance));
            Assert.IsFalse(Water.CanSwimDeepWater(ability));
        }

        [Test]
        public void SwimmingAbilityIsCappedAtOne()
        {
            AnimalGenome genome = CreateFounder();
            genome.SetPart(BodySite.Back, BodyPartType.Fins, 1f);
            genome.SetPart(BodySite.Tail, BodyPartType.Fins, 1f);
            genome.SetPart(BodySite.FrontPair, BodyPartType.Fins, 1f);
            genome.SetPart(BodySite.MiddlePair, BodyPartType.Fins, 1f);
            genome.SetPart(BodySite.RearPair, BodyPartType.Fins, 1f);

            Assert.AreEqual(1f, AnimalBodyPlan.Evaluate(genome).swimmingAbility);
        }

        [Test]
        public void SwimmersMoveMuchFasterInWaterThanWaders()
        {
            Assert.That(Water.SpeedMultiplier(0f), Is.EqualTo(Water.wadingSpeed).Within(Tolerance));
            Assert.That(Water.SpeedMultiplier(1f), Is.EqualTo(Water.swimmingSpeed).Within(Tolerance));
            Assert.Greater(Water.SpeedMultiplier(0.5f), Water.SpeedMultiplier(0.2f));
            Assert.Greater(Water.SpeedMultiplier(1f), 3f * Water.SpeedMultiplier(0f));
        }

        [Test]
        public void WadingDrainsEnergyFastAndSwimmersPayNoExtra()
        {
            Assert.That(Water.EnergyMultiplier(0f), Is.EqualTo(Water.wadingEnergyCost).Within(Tolerance));
            Assert.Greater(Water.EnergyMultiplier(0f), Water.EnergyMultiplier(0.25f));
            Assert.That(Water.EnergyMultiplier(Water.deepWaterAbility), Is.EqualTo(1f).Within(Tolerance));
            Assert.That(Water.EnergyMultiplier(1f), Is.EqualTo(1f).Within(Tolerance));
        }

        [Test]
        public void WaterRoutesCostWadersMostAndNeverLessThanLand()
        {
            float wader = Water.PathCost(0f, 1f);
            float leggyWader = Water.PathCost(0f, 2f);
            float smallFins = Water.PathCost(0.25f, 1f);
            float swimmer = Water.PathCost(1f, 0.9f);

            // A finless capsule pays for both being slow (0.3) and burning energy four times as fast.
            Assert.That(wader, Is.EqualTo(Water.wadingEnergyCost / Water.wadingSpeed).Within(Tolerance));
            Assert.Greater(leggyWader, wader, "legs make land relatively quicker, so water looks worse");
            Assert.Greater(wader, smallFins);
            Assert.Greater(smallFins, swimmer);
            Assert.AreEqual(1f, swimmer);
        }

        [Test]
        public void OnlySwimmersMayUseDeepWater()
        {
            int wader = WaterAccess.AreaMask(false);
            int swimmer = WaterAccess.AreaMask(true);

            Assert.AreNotEqual(0, wader & (1 << WaterAccess.ShallowWaterArea));
            Assert.AreEqual(0, wader & (1 << WaterAccess.DeepWaterArea));
            Assert.AreEqual(0, wader & (1 << WaterAccess.DeadZoneArea), "dead zones are deep water");
            Assert.AreNotEqual(0, wader & 1, "land stays open");
            Assert.AreNotEqual(0, swimmer & (1 << WaterAccess.DeepWaterArea));
            Assert.AreNotEqual(0, swimmer & (1 << WaterAccess.DeadZoneArea));
            Assert.AreEqual(0, WaterAccess.LandAreas & WaterAccess.WaterAreas);
            Assert.AreNotEqual(0, WaterAccess.WaterAreas & (1 << WaterAccess.DeadZoneArea));
        }

        [Test]
        public void DeepWaterTouchingADeadZoneIsDeadZone()
        {
            WaterAccess.Corner deep = WaterAccess.Corner.Water(15f);
            WaterAccess.Corner dead = WaterAccess.Corner.Water(15f, deadZone: true);

            Assert.AreEqual(WaterAccess.Surface.DeadZone, WaterAccess.ClassifyTriangle(deep, dead, deep, WadingDepth));
            Assert.AreEqual(WaterAccess.Surface.DeepWater, WaterAccess.ClassifyTriangle(deep, deep, deep, WadingDepth));
            Assert.AreEqual(WaterAccess.DeadZoneArea, WaterAccess.AreaOf(WaterAccess.Surface.DeadZone));
        }

        [Test]
        public void ShallowWaterIsNeverADeadZone()
        {
            WaterAccess.Corner shallowButMarked = WaterAccess.Corner.Water(0.5f, deadZone: true);

            Assert.AreEqual(WaterAccess.Surface.ShallowWater,
                            WaterAccess.ClassifyTriangle(shallowButMarked, shallowButMarked, shallowButMarked, WadingDepth));
        }

        [Test]
        public void TrianglesWithoutWaterAreLand()
        {
            WaterAccess.Corner land = WaterAccess.Corner.Land;

            Assert.AreEqual(WaterAccess.Surface.Land, WaterAccess.ClassifyTriangle(land, land, land, WadingDepth));
        }

        [Test]
        public void AnyUnusableCornerLeavesAHole()
        {
            WaterAccess.Corner land = WaterAccess.Corner.Land;
            WaterAccess.Corner water = WaterAccess.Corner.Water(0.5f);
            WaterAccess.Corner cliff = WaterAccess.Corner.Unusable;

            Assert.AreEqual(WaterAccess.Surface.None, WaterAccess.ClassifyTriangle(land, land, cliff, WadingDepth));
            Assert.AreEqual(WaterAccess.Surface.None, WaterAccess.ClassifyTriangle(water, cliff, water, WadingDepth));
        }

        [Test]
        public void WaterNoDeeperThanTheWadingDepthIsShallow()
        {
            WaterAccess.Corner shallow = WaterAccess.Corner.Water(0.4f);
            WaterAccess.Corner edge = WaterAccess.Corner.Water(WadingDepth);

            Assert.AreEqual(WaterAccess.Surface.ShallowWater,
                            WaterAccess.ClassifyTriangle(shallow, edge, shallow, WadingDepth));
        }

        [Test]
        public void AnyDeepCornerMakesDeepWater()
        {
            WaterAccess.Corner shallow = WaterAccess.Corner.Water(0.4f);
            WaterAccess.Corner deep = WaterAccess.Corner.Water(WadingDepth + 0.1f);

            Assert.AreEqual(WaterAccess.Surface.DeepWater,
                            WaterAccess.ClassifyTriangle(shallow, shallow, deep, WadingDepth));
        }

        [Test]
        public void ShoreRampsAreWaterOfTheirDeepestCorner()
        {
            WaterAccess.Corner land = WaterAccess.Corner.Land;

            Assert.AreEqual(WaterAccess.Surface.ShallowWater,
                            WaterAccess.ClassifyTriangle(land, land, WaterAccess.Corner.Water(0.3f), WadingDepth));
            Assert.AreEqual(WaterAccess.Surface.DeepWater,
                            WaterAccess.ClassifyTriangle(land, WaterAccess.Corner.Water(4f), land, WadingDepth),
                            "a shore that drops straight into deep water is only open to swimmers");
        }

        // Rivers and lakes have areas of their own so they can freeze; where a river meets the sea, the sea wins.
        [Test]
        public void FreshWaterHasItsOwnAreasAndTheSeaWinsAtRiverMouths()
        {
            WaterAccess.Corner land = WaterAccess.Corner.Land;
            WaterAccess.Corner freshShallow = WaterAccess.Corner.Water(0.4f, fresh: true);
            WaterAccess.Corner freshDeep = WaterAccess.Corner.Water(4f, deadZone: true, fresh: true);
            WaterAccess.Corner sea = WaterAccess.Corner.Water(0.4f);

            Assert.AreEqual(WaterAccess.Surface.FreshShallowWater,
                            WaterAccess.ClassifyTriangle(land, freshShallow, freshShallow, WadingDepth));
            Assert.AreEqual(WaterAccess.Surface.FreshDeepWater,
                            WaterAccess.ClassifyTriangle(freshShallow, freshDeep, freshDeep, WadingDepth),
                            "lakes are never dead zones, so their ice has no holes");
            Assert.AreEqual(WaterAccess.Surface.ShallowWater, WaterAccess.ClassifyTriangle(freshShallow, sea, sea, WadingDepth));
            Assert.AreEqual(WaterAccess.FreshShallowWaterArea, WaterAccess.AreaOf(WaterAccess.Surface.FreshShallowWater));
            Assert.AreEqual(WaterAccess.FreshDeepWaterArea, WaterAccess.AreaOf(WaterAccess.Surface.FreshDeepWater));
            Assert.AreEqual(0, WaterAccess.LandAreas & WaterAccess.FreshWaterAreas);
        }

        // Frozen over, rivers and lakes are open to every animal and somewhere to wander to; they stay walkable while
        // the ice thaws until half of it has gone.
        [Test]
        public void FrozenRiversAndLakesCanBeWalkedUntilHalfTheIceHasGone()
        {
            try
            {
                int deepFresh = 1 << WaterAccess.FreshDeepWaterArea;
                WaterAccess.SetIce(0.9f);
                Assert.IsFalse(WaterAccess.FreshWaterFrozen, "thin ice doesn't bear an animal");
                Assert.AreEqual(0, WaterAccess.AreaMask(false) & deepFresh);
                Assert.AreEqual(WaterAccess.LandAreas, WaterAccess.WalkableAreas);

                WaterAccess.SetIce(1f);
                Assert.IsTrue(WaterAccess.FreshWaterFrozen);
                Assert.AreNotEqual(0, WaterAccess.AreaMask(false) & deepFresh);
                Assert.AreEqual(0, WaterAccess.AreaMask(false) & (1 << WaterAccess.DeepWaterArea), "the sea never freezes");
                Assert.AreNotEqual(0, WaterAccess.WalkableAreas & deepFresh);

                WaterAccess.SetIce(0.6f);
                Assert.IsTrue(WaterAccess.FreshWaterFrozen, "thawing ice still bears an animal");
                WaterAccess.SetIce(0.4f);
                Assert.IsFalse(WaterAccess.FreshWaterFrozen);
            }
            finally
            {
                WaterAccess.SetIce(0f);
            }
        }

        [Test]
        public void NothingIsInWaterWithoutAWaterSurface()
        {
            float previous = WaterAccess.SurfaceHeight;
            try
            {
                WaterAccess.SurfaceHeight = float.NegativeInfinity;
                Assert.IsFalse(WaterAccess.HasWater);
                Assert.IsFalse(WaterAccess.IsInWater(-1000f));

                WaterAccess.SurfaceHeight = 27.9f;
                Assert.IsTrue(WaterAccess.IsInWater(27.9f));
                Assert.IsTrue(WaterAccess.IsInWater(27.9f + WaterAccess.SurfaceTolerance * 0.5f));
                Assert.IsFalse(WaterAccess.IsInWater(29f));
            }
            finally
            {
                WaterAccess.SurfaceHeight = previous;
            }
        }

        [Test]
        public void LowShoreAndTidalFlatTrianglesHaveTheirOwnAreas()
        {
            WaterAccess.Corner land = WaterAccess.Corner.Land;
            WaterAccess.Corner lowShore = WaterAccess.Corner.LowShore;
            WaterAccess.Corner tidalFlat = WaterAccess.Corner.TidalFlat(0.3f);
            WaterAccess.Corner deeperSea = WaterAccess.Corner.Water(0.8f);

            Assert.AreEqual(WaterAccess.Surface.LowShore, WaterAccess.ClassifyTriangle(land, lowShore, land, WadingDepth));
            Assert.AreEqual(WaterAccess.Surface.TidalFlat,
                            WaterAccess.ClassifyTriangle(lowShore, tidalFlat, tidalFlat, WadingDepth));
            Assert.AreEqual(WaterAccess.Surface.ShallowWater,
                            WaterAccess.ClassifyTriangle(tidalFlat, deeperSea, tidalFlat, WadingDepth),
                            "beyond the spring low-tide mark the bed stays under shallow water");
            Assert.AreEqual(WaterAccess.LowShoreArea, WaterAccess.AreaOf(WaterAccess.Surface.LowShore));
            Assert.AreEqual(WaterAccess.TidalFlatArea, WaterAccess.AreaOf(WaterAccess.Surface.TidalFlat));
        }

        [Test]
        public void TideFlipsLowShoreAndTidalFlatAccessAndTsunamiClosesThemToWaders()
        {
            int lowShoreBit = 1 << WaterAccess.LowShoreArea;
            int tidalFlatBit = 1 << WaterAccess.TidalFlatArea;
            int freshShallowBit = 1 << WaterAccess.FreshShallowWaterArea;
            try
            {
                WaterAccess.SetTide(0f);
                Assert.IsFalse(WaterAccess.TidalFlatExposed);
                Assert.IsFalse(WaterAccess.LowShoreFlooded);
                Assert.AreNotEqual(0, WaterAccess.WalkableAreas & lowShoreBit, "low shore is dry at mean sea level");
                Assert.AreEqual(0, WaterAccess.WalkableAreas & tidalFlatBit, "tidal flat is submerged at mean sea level");
                Assert.AreNotEqual(0, WaterAccess.AreaMask(false) & tidalFlatBit, "waders may still wade the flat");

                WaterAccess.SetTide(-0.45f);
                Assert.IsTrue(WaterAccess.TidalFlatExposed);
                Assert.AreNotEqual(0, WaterAccess.WalkableAreas & tidalFlatBit, "low tide opens the tidal flat as dry ground");
                WaterAccess.SetTide(-0.14f);
                Assert.IsTrue(WaterAccess.TidalFlatExposed, "hysteresis keeps the flat open while tide turns");

                WaterAccess.SetTide(0.45f);
                Assert.IsFalse(WaterAccess.TidalFlatExposed);
                Assert.IsTrue(WaterAccess.LowShoreFlooded);
                Assert.AreEqual(0, WaterAccess.WalkableAreas & lowShoreBit, "high tide floods the low shore");
                Assert.AreNotEqual(0, WaterAccess.AreaMask(false) & lowShoreBit, "high tide on the low shore is still wadeable");

                WaterAccess.SetTide(2.5f);
                Assert.IsTrue(WaterAccess.TidalFlatDeep);
                Assert.IsTrue(WaterAccess.LowShoreDeep);
                Assert.AreEqual(0, WaterAccess.AreaMask(false) & tidalFlatBit, "tsunami closes deep flat to non-swimmers");
                Assert.AreEqual(0, WaterAccess.AreaMask(false) & lowShoreBit, "tsunami closes deep low shore to non-swimmers");
                Assert.AreNotEqual(0, WaterAccess.AreaMask(true) & tidalFlatBit, "swimmers still cross everything");
                Assert.AreNotEqual(0, WaterAccess.AreaMask(false) & freshShallowBit, "inland lakes and rivers do not surge");
            }
            finally
            {
                WaterAccess.SetTide(0f);
            }
        }

        static AnimalGenome CreateFounder()
        {
            AnimalGenome genome = AnimalGenome.Create();
            genome[AnimalGene.BodyBulk] = 1f;
            genome[AnimalGene.BodyHeight] = 1f;
            return genome;
        }
    }
}
