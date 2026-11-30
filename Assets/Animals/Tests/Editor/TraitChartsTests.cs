using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Boreal.Animals.Tests
{
    public class TraitChartsTests
    {
        const float Tolerance = 1e-4f;

        [Test]
        public void NeutralBandScalesByMutationStyleAndClampsAtGeneLimits()
        {
            TraitCharts.NeutralBand(AnimalGene.MoveSpeed, 6f, 0.1f, out float speedLow, out float speedHigh);
            Assert.AreEqual(6f * Mathf.Exp(-0.1f), speedLow, Tolerance);
            Assert.AreEqual(6f * Mathf.Exp(0.1f), speedHigh, Tolerance);

            TraitCharts.NeutralBand(AnimalGene.PreferredTemperature, 2f, 0.1f, out float tempLow, out float tempHigh);
            Assert.AreEqual(1f, tempLow, Tolerance);
            Assert.AreEqual(3f, tempHigh, Tolerance);

            // Torpor starts at its minimum (0), so the lower side clamps at 0 while the upper side moves by drift.
            TraitCharts.NeutralBand(AnimalGene.Torpor, 0f, 0.08f, out float torporLow, out float torporHigh);
            Assert.AreEqual(0f, torporLow, Tolerance);
            Assert.AreEqual(0.08f, torporHigh, Tolerance);
        }

        [Test]
        public void HistogramsNeutralComparisonAndLimitsDescribeInheritedDistributions()
        {
            var history = new TraitHistory("A");
            AnimalGenome f1 = Founder();
            AnimalGenome f2 = Founder();
            history.Add(new TraitSample(0f, new[] { f1, f2 }, false));

            // Markers drift by +0.05 (so neutral speed band is 6 * exp(±0.05) ≈ [5.71, 6.31]); speed rises to 9.0.
            AnimalGenome herb = Founder();
            herb[AnimalGene.MarkerA] = 0.55f;
            herb[AnimalGene.MoveSpeed] = 8f;
            herb[AnimalGene.DietAffinity] = 0.1f;
            herb.SetPerk(AnimalPerk.ThickFur, true);
            herb.TryAddHarmfulMutation(100f);

            AnimalGenome carn = Founder();
            carn[AnimalGene.MarkerA] = 0.55f;
            carn[AnimalGene.MoveSpeed] = 10f;
            carn[AnimalGene.DietAffinity] = 0.85f;
            carn.TryAddHarmfulMutation(100f);
            carn.TryAddHarmfulMutation(100f);

            var second = new TraitSample(40f, new[] { herb, carn }, true);
            history.Add(second);

            Assert.AreEqual(0.05f, history.MarkerStepDrift(1), Tolerance);
            Assert.AreEqual(1, history.CompareLatestToNeutral(AnimalGene.MoveSpeed), "Speed moved well above the marker band.");
            Assert.AreEqual(0, history.CompareLatestToNeutral(AnimalGene.MarkerA), "Markers never flag themselves as selected.");
            Assert.AreEqual(0.5f, second.ShareBetween(AnimalGene.DietAffinity, 0.0f, 0.25f), Tolerance);
            Assert.AreEqual(0.5f, second.ShareBetween(AnimalGene.DietAffinity, 0.75f, 1.0f), Tolerance);
            Assert.AreEqual(1f, second.AtMinShare(AnimalGene.Torpor), Tolerance);
            Assert.AreEqual(1.5f, second.loadMean, Tolerance);
            Assert.AreEqual(1, second.loadMin);
            Assert.AreEqual(0.5f, second.PerkShare(AnimalPerk.ThickFur), Tolerance);
        }

        [Test]
        public void HistoryBookDecimatesKeepingBaselineAndRetainsExtinctSpecies()
        {
            var book = new TraitHistoryBook(maxSamples: 8);
            for (int step = 0; step < 14; step++)
            {
                var list = new List<(string, AnimalGenome)>();
                AnimalGenome a = Founder();
                a[AnimalGene.BodyHeight] = 1f + step * 0.02f;
                list.Add(("Alpha", a));
                if (step < 5)
                {
                    AnimalGenome b = Founder();
                    b[AnimalGene.DietAffinity] = 0.7f;
                    list.Add(("Beta", b));
                }
                book.RecordSample(step * 10f, list, winter: step % 4 == 3);
            }

            Assert.LessOrEqual(book.All.Samples.Count, 8);
            Assert.AreEqual(1f, book.All.StartMean(AnimalGene.BodyHeight), Tolerance, "Decimation must keep the founding baseline.");
            CollectionAssert.AreEqual(new[] { "Alpha", "Beta" }, book.SpeciesNames);
            TraitHistory beta = book.ForSpecies("Beta");
            Assert.IsNotNull(beta);
            TraitSample lastLivingBeta = beta.LatestNonEmpty();
            Assert.IsNotNull(lastLivingBeta, "Extinct species keeps its living trait history.");
            Assert.AreEqual(0.7f, lastLivingBeta.Mean(AnimalGene.DietAffinity), Tolerance);
            Assert.AreEqual(0, beta.Samples[beta.Samples.Count - 1].count, "Samples after extinction have count 0 rather than fake zeros.");
        }

        static AnimalGenome Founder()
        {
            AnimalGenome g = AnimalGenome.Create();
            g[AnimalGene.MoveSpeed] = 6f;
            g[AnimalGene.BodyBulk] = 1f;
            g[AnimalGene.BodyHeight] = 1f;
            g[AnimalGene.VisionRadius] = 110f;
            g[AnimalGene.MaturityTime] = 45f;
            g[AnimalGene.DietAffinity] = 0.15f;
            g[AnimalGene.PreferredTemperature] = 2f;
            g[AnimalGene.ColdTolerance] = 18f;
            g[AnimalGene.HeatTolerance] = 16f;
            g[AnimalGene.Torpor] = 0f;
            g[AnimalGene.LitterSize] = 1f;
            g[AnimalGene.MarkerA] = 0.5f;
            g[AnimalGene.MarkerB] = 0.5f;
            g[AnimalGene.MarkerC] = 0.5f;
            return g;
        }
    }
}
