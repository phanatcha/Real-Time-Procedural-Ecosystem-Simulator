using System;
using System.Collections.Generic;
using UnityEngine;

namespace Boreal.Animals
{
    // Pure data model for the in-game trait charts (item 30): samples inherited genomes over simulated time (never
    // seasonal speed or temperature modifiers), builds per-gene histograms across time, maps the neutral marker genes
    // (item 56) into a grey expected-drift band in each gene's own mutation units, and flags genes where many animals
    // pile up at the minimum or maximum limit (item 54). Keeps extinct species' histories alongside living ones.
    public static class TraitCharts
    {
        public const int BinCount = 48;
        public const int LoadBinCount = 24;
        public const int DefaultMaxSamples = 360;
        public const float LimitWarningShare = 0.2f;

        public static readonly AnimalGene[] HeadlineGenes =
        {
            AnimalGene.MoveSpeed,
            AnimalGene.VisionRadius,
            AnimalGene.DietAffinity,
            AnimalGene.BodyBulk,
            AnimalGene.BodyHeight,
            AnimalGene.MaturityTime,
            AnimalGene.PreferredTemperature,
            AnimalGene.ColdTolerance,
            AnimalGene.SexualDrive,
            AnimalGene.Nocturnality,
            AnimalGene.NightVision,
            AnimalGene.AgeingOnset
        };

        public static readonly AnimalGene[] OtherGenes =
        {
            AnimalGene.Strength,
            AnimalGene.MaxEnergy,
            AnimalGene.MaxStamina,
            AnimalGene.MaxHealth,
            AnimalGene.MaxLifespan,
            AnimalGene.HeatTolerance,
            AnimalGene.BreedingThreshold,
            AnimalGene.Torpor,
            AnimalGene.MutationRate,
            AnimalGene.LitterSize,
            AnimalGene.Boldness,
            AnimalGene.MarkerA,
            AnimalGene.MarkerB,
            AnimalGene.MarkerC
        };

        public static readonly AnimalGene[] Markers =
        {
            AnimalGene.MarkerA,
            AnimalGene.MarkerB,
            AnimalGene.MarkerC
        };

        public static readonly AnimalPerk[] RealPerks =
        {
            AnimalPerk.ThickFur,
            AnimalPerk.Venom,
            AnimalPerk.Camouflage,
            AnimalPerk.Regeneration,
            AnimalPerk.ScavengerGut,
            AnimalPerk.Glow
        };

        public static bool IsMarker(AnimalGene gene) =>
            gene == AnimalGene.MarkerA || gene == AnimalGene.MarkerB || gene == AnimalGene.MarkerC;

        public static bool UsesLogBins(AnimalGeneDefinition definition) =>
            definition.style == GeneMutationStyle.Proportional && definition.minimum > 0f;

        // Maps a gene value into [0, 1] across the gene's allowed range: log-spaced for positive proportional genes so
        // every bin spans the same number of mutation steps, linear otherwise.
        public static float Normalize(AnimalGene gene, float value)
        {
            AnimalGeneDefinition def = AnimalGenome.GetDefinition(gene);
            float clamped = def.Clamp(value);
            if (UsesLogBins(def))
            {
                float denom = Mathf.Log(def.maximum / def.minimum);
                return denom > 1e-6f ? Mathf.Clamp01(Mathf.Log(clamped / def.minimum) / denom) : 0f;
            }
            float span = def.maximum - def.minimum;
            return span > 1e-6f ? Mathf.Clamp01((clamped - def.minimum) / span) : 0f;
        }

        public static int ValueToBin(AnimalGene gene, float value) =>
            Mathf.Clamp(Mathf.FloorToInt(Normalize(gene, value) * BinCount), 0, BinCount - 1);

        // Translates the neutral markers' maximum drift from their starting values (in marker units, stepScale = 1)
        // into the equivalent neutral drift band around a gene's starting mean, respecting proportional vs additive
        // mutation steps and clamping to the gene's limits.
        public static void NeutralBand(AnimalGene gene, float startValue, float markerStepDrift, out float low, out float high)
        {
            AnimalGeneDefinition def = AnimalGenome.GetDefinition(gene);
            float d = Mathf.Max(0f, markerStepDrift);
            float clampedStart = def.Clamp(startValue);
            if (def.style == GeneMutationStyle.Proportional && clampedStart > def.stepScale)
            {
                low = def.Clamp(clampedStart * Mathf.Exp(-d));
                high = def.Clamp(clampedStart * Mathf.Exp(d));
            }
            else
            {
                float step = Mathf.Max(0.0001f, def.stepScale);
                low = def.Clamp(clampedStart - d * step);
                high = def.Clamp(clampedStart + d * step);
            }
        }

        public static string ShortName(AnimalGene gene) => gene switch
        {
            AnimalGene.MoveSpeed => "Speed",
            AnimalGene.Strength => "Strength",
            AnimalGene.BodyBulk => "Bulk",
            AnimalGene.BodyHeight => "Height",
            AnimalGene.VisionRadius => "Vision",
            AnimalGene.MaxEnergy => "Energy cap",
            AnimalGene.MaxStamina => "Stamina",
            AnimalGene.MaxHealth => "Health",
            AnimalGene.MaturityTime => "Maturity",
            AnimalGene.MaxLifespan => "Lifespan",
            AnimalGene.DietAffinity => "Diet",
            AnimalGene.PreferredTemperature => "Pref temp",
            AnimalGene.ColdTolerance => "Cold tol",
            AnimalGene.HeatTolerance => "Heat tol",
            AnimalGene.SexualDrive => "Sex drive",
            AnimalGene.BreedingThreshold => "Breed bar",
            AnimalGene.Torpor => "Torpor",
            AnimalGene.MutationRate => "Mut rate",
            AnimalGene.LitterSize => "Litter",
            AnimalGene.Nocturnality => "Nocturnal",
            AnimalGene.NightVision => "Night eyes",
            AnimalGene.AgeingOnset => "Age onset",
            AnimalGene.Boldness => "Boldness",
            AnimalGene.MarkerA => "Marker A",
            AnimalGene.MarkerB => "Marker B",
            AnimalGene.MarkerC => "Marker C",
            _ => gene.ToString()
        };

        public static string FormatValue(AnimalGene gene, float value) => gene switch
        {
            AnimalGene.MaturityTime or AnimalGene.MaxLifespan or AnimalGene.AgeingOnset => $"{value:0}s",
            AnimalGene.PreferredTemperature or AnimalGene.ColdTolerance or AnimalGene.HeatTolerance => $"{value:0.#}°",
            AnimalGene.VisionRadius or AnimalGene.MaxEnergy or AnimalGene.MaxStamina or AnimalGene.MaxHealth or AnimalGene.Strength => $"{value:0.#}",
            AnimalGene.MoveSpeed => $"{value:0.#}",
            AnimalGene.MutationRate => $"{value:0.##}x",
            _ => $"{value:0.##}"
        };
    }

    // One point-in-time snapshot of inherited traits for a group of live genomes.
    public sealed class TraitSample
    {
        public readonly float time;
        public readonly int count;
        public readonly bool winter;
        readonly float[] means;
        readonly float[] minimums;
        readonly float[] maximums;
        readonly int[] atMinimums;
        readonly int[] atMaximums;
        readonly ushort[] bins;
        public readonly float loadMean;
        public readonly int loadMin;
        public readonly int loadMax;
        readonly ushort[] loadBins;
        readonly float[] perkShares;

        public TraitSample(float time, IReadOnlyList<AnimalGenome> genomes, bool winter)
        {
            this.time = time;
            this.winter = winter;
            int n = genomes != null ? genomes.Count : 0;
            count = n;
            int geneCount = AnimalGenome.GeneCount;
            means = new float[geneCount];
            minimums = new float[geneCount];
            maximums = new float[geneCount];
            atMinimums = new int[geneCount];
            atMaximums = new int[geneCount];
            bins = new ushort[geneCount * TraitCharts.BinCount];
            loadBins = new ushort[TraitCharts.LoadBinCount];
            perkShares = new float[AnimalGenome.PerkCount];
            if (n == 0) return;

            for (int g = 0; g < geneCount; g++)
            {
                AnimalGene gene = (AnimalGene)g;
                AnimalGeneDefinition def = AnimalGenome.GetDefinition(gene);
                double sum = 0.0;
                float min = float.PositiveInfinity, max = float.NegativeInfinity;
                int atMin = 0, atMax = 0;
                int binOffset = g * TraitCharts.BinCount;
                for (int i = 0; i < n; i++)
                {
                    float v = genomes[i][gene];
                    sum += v;
                    if (v < min) min = v;
                    if (v > max) max = v;
                    if (v <= def.minimum) atMin++;
                    else if (v >= def.maximum) atMax++;
                    int b = TraitCharts.ValueToBin(gene, v);
                    if (bins[binOffset + b] < ushort.MaxValue) bins[binOffset + b]++;
                }
                means[g] = (float)(sum / n);
                minimums[g] = min;
                maximums[g] = max;
                atMinimums[g] = atMin;
                atMaximums[g] = atMax;
            }

            long loadSum = 0;
            int minLoad = int.MaxValue, maxLoad = 0;
            int[] perkCounts = new int[AnimalGenome.PerkCount];
            for (int i = 0; i < n; i++)
            {
                AnimalGenome genome = genomes[i];
                int load = Mathf.Max(0, genome.HarmfulMutations);
                loadSum += load;
                if (load < minLoad) minLoad = load;
                if (load > maxLoad) maxLoad = load;
                int lb = Mathf.Min(load, TraitCharts.LoadBinCount - 1);
                if (loadBins[lb] < ushort.MaxValue) loadBins[lb]++;
                for (int p = 0; p < perkCounts.Length; p++)
                {
                    if (genome.HasPerk((AnimalPerk)p)) perkCounts[p]++;
                }
            }
            loadMean = (float)loadSum / n;
            loadMin = minLoad == int.MaxValue ? 0 : minLoad;
            loadMax = maxLoad;
            for (int p = 0; p < perkCounts.Length; p++) perkShares[p] = (float)perkCounts[p] / n;
        }

        public float Mean(AnimalGene gene) => means[(int)gene];
        public float Minimum(AnimalGene gene) => minimums[(int)gene];
        public float Maximum(AnimalGene gene) => maximums[(int)gene];
        public int AtMinimum(AnimalGene gene) => atMinimums[(int)gene];
        public int AtMaximum(AnimalGene gene) => atMaximums[(int)gene];
        public float AtMinShare(AnimalGene gene) => count > 0 ? (float)atMinimums[(int)gene] / count : 0f;
        public float AtMaxShare(AnimalGene gene) => count > 0 ? (float)atMaximums[(int)gene] / count : 0f;
        public float PerkShare(AnimalPerk perk) => perkShares[(int)perk];

        // Share of sampled animals whose gene falls inside [lowValue, highValue].
        public float ShareBetween(AnimalGene gene, float lowValue, float highValue)
        {
            if (count <= 0) return 0f;
            int b0 = TraitCharts.ValueToBin(gene, Mathf.Min(lowValue, highValue));
            int b1 = TraitCharts.ValueToBin(gene, Mathf.Max(lowValue, highValue));
            int offset = (int)gene * TraitCharts.BinCount;
            int total = 0;
            for (int b = b0; b <= b1; b++) total += bins[offset + b];
            return (float)total / count;
        }

        public float LoadShareBetween(int lowCount, int highCount)
        {
            if (count <= 0) return 0f;
            int b0 = Mathf.Clamp(Mathf.Min(lowCount, highCount), 0, TraitCharts.LoadBinCount - 1);
            int b1 = Mathf.Clamp(Mathf.Max(lowCount, highCount), 0, TraitCharts.LoadBinCount - 1);
            int total = 0;
            for (int b = b0; b <= b1; b++) total += loadBins[b];
            return (float)total / count;
        }
    }

    // Time series of TraitSamples for all animals or for one species, decimating by 2x when full so long runs fit.
    public sealed class TraitHistory
    {
        public readonly string name;
        readonly int maxSamples;
        readonly List<TraitSample> samples = new List<TraitSample>();
        readonly float[] startMeans = new float[AnimalGenome.GeneCount];
        bool hasBaseline;

        public IReadOnlyList<TraitSample> Samples => samples;
        public bool HasBaseline => hasBaseline;
        public float LatestTime => samples.Count > 0 ? samples[samples.Count - 1].time : 0f;

        public TraitHistory(string name, int maxSamples = TraitCharts.DefaultMaxSamples)
        {
            this.name = name;
            this.maxSamples = Mathf.Max(8, maxSamples);
        }

        public TraitSample LatestNonEmpty()
        {
            for (int i = samples.Count - 1; i >= 0; i--)
                if (samples[i].count > 0) return samples[i];
            return null;
        }

        public float StartMean(AnimalGene gene) => startMeans[(int)gene];

        internal void ResetInternal()
        {
            samples.Clear();
            Array.Clear(startMeans, 0, startMeans.Length);
            hasBaseline = false;
        }

        public void Add(TraitSample sample)
        {
            if (sample == null) return;
            if (!hasBaseline && sample.count > 0)
            {
                for (int g = 0; g < AnimalGenome.GeneCount; g++) startMeans[g] = sample.Mean((AnimalGene)g);
                hasBaseline = true;
            }
            samples.Add(sample);
            if (samples.Count > maxSamples)
            {
                // Keep index 0 (the founding baseline) and every second point after it.
                for (int i = samples.Count - 2; i >= 1; i -= 2) samples.RemoveAt(i);
            }
        }

        // Largest absolute drift of MarkerA, MarkerB and MarkerC from their starting means at sample index s.
        public float MarkerStepDrift(int sampleIndex)
        {
            if (!hasBaseline || sampleIndex < 0 || sampleIndex >= samples.Count) return 0f;
            TraitSample s = samples[sampleIndex];
            if (s.count <= 0) return 0f;
            float drift = 0f;
            foreach (AnimalGene marker in TraitCharts.Markers)
            {
                drift = Mathf.Max(drift, Mathf.Abs(s.Mean(marker) - startMeans[(int)marker]));
            }
            return drift;
        }

        public void NeutralBandAt(int sampleIndex, AnimalGene gene, out float low, out float high)
        {
            float start = hasBaseline ? startMeans[(int)gene] : AnimalGenome.GetDefinition(gene).minimum;
            TraitCharts.NeutralBand(gene, start, MarkerStepDrift(sampleIndex), out low, out high);
        }

        // -1 when the latest mean sits below the neutral marker band, +1 when above it, 0 inside (or for markers).
        public int CompareLatestToNeutral(AnimalGene gene)
        {
            if (!hasBaseline || TraitCharts.IsMarker(gene)) return 0;
            for (int i = samples.Count - 1; i >= 0; i--)
            {
                TraitSample s = samples[i];
                if (s.count <= 0) continue;
                NeutralBandAt(i, gene, out float low, out float high);
                float mean = s.Mean(gene);
                if (mean < low - 1e-4f) return -1;
                if (mean > high + 1e-4f) return 1;
                return 0;
            }
            return 0;
        }

        // Y-axis range for plotting a gene: either the full genome limits or zoomed cleanly around observed values and
        // the neutral band with a sensible minimum span so flat genes don't magnify rounding noise.
        public void PlotRange(AnimalGene gene, bool fullLimits, out float plotMin, out float plotMax)
        {
            AnimalGeneDefinition def = AnimalGenome.GetDefinition(gene);
            if (fullLimits || !hasBaseline)
            {
                plotMin = def.minimum;
                plotMax = def.maximum;
                return;
            }

            float low = startMeans[(int)gene], high = low;
            for (int i = 0; i < samples.Count; i++)
            {
                TraitSample s = samples[i];
                if (s.count <= 0) continue;
                low = Mathf.Min(low, s.Minimum(gene));
                high = Mathf.Max(high, s.Maximum(gene));
                NeutralBandAt(i, gene, out float nLow, out float nHigh);
                low = Mathf.Min(low, nLow);
                high = Mathf.Max(high, nHigh);
            }

            float minSpan = def.style == GeneMutationStyle.Proportional
                ? Mathf.Max((def.maximum - def.minimum) * 0.08f, Mathf.Max(startMeans[(int)gene], def.stepScale) * 0.35f)
                : Mathf.Max((def.maximum - def.minimum) * 0.15f, def.stepScale * 0.35f);
            float span = Mathf.Max(high - low, minSpan);
            float pad = span * 0.08f;
            float mid = 0.5f * (low + high);
            plotMin = def.Clamp(mid - 0.5f * span - pad);
            plotMax = def.Clamp(mid + 0.5f * span + pad);
            if (plotMax - plotMin < 1e-4f)
            {
                plotMin = def.minimum;
                plotMax = def.maximum;
            }
        }
    }

    // Holds the island-wide TraitHistory plus one TraitHistory per species (retaining extinct species).
    public sealed class TraitHistoryBook
    {
        public const string AllScope = "All";

        readonly int maxSamples;
        readonly TraitHistory all;
        readonly Dictionary<string, TraitHistory> bySpecies = new Dictionary<string, TraitHistory>();
        readonly List<string> speciesOrder = new List<string>();
        readonly List<AnimalGenome> scratchAll = new List<AnimalGenome>();
        readonly Dictionary<string, List<AnimalGenome>> scratchGroups = new Dictionary<string, List<AnimalGenome>>();

        public TraitHistory All => all;
        public IReadOnlyList<string> SpeciesNames => speciesOrder;

        public TraitHistoryBook(int maxSamples = TraitCharts.DefaultMaxSamples)
        {
            this.maxSamples = Mathf.Max(8, maxSamples);
            all = new TraitHistory(AllScope, this.maxSamples);
        }

        public void Clear()
        {
            bySpecies.Clear();
            speciesOrder.Clear();
            all.ResetInternal();
        }

        public TraitHistory ForSpecies(string speciesName) =>
            !string.IsNullOrEmpty(speciesName) && bySpecies.TryGetValue(speciesName, out TraitHistory history) ? history : null;

        public void RecordSample(float time, IEnumerable<(string species, AnimalGenome genome)> liveAnimals, bool winter)
        {
            scratchAll.Clear();
            foreach (List<AnimalGenome> list in scratchGroups.Values) list.Clear();

            if (liveAnimals != null)
            {
                foreach ((string species, AnimalGenome genome) entry in liveAnimals)
                {
                    if (entry.genome == null || !entry.genome.IsValid) continue;
                    scratchAll.Add(entry.genome);
                    string key = string.IsNullOrEmpty(entry.species) ? "Unknown" : entry.species;
                    if (!scratchGroups.TryGetValue(key, out List<AnimalGenome> list))
                    {
                        scratchGroups[key] = list = new List<AnimalGenome>();
                    }
                    list.Add(entry.genome);
                    if (!bySpecies.ContainsKey(key))
                    {
                        bySpecies[key] = new TraitHistory(key, maxSamples);
                        speciesOrder.Add(key);
                    }
                }
            }

            all.Add(new TraitSample(time, scratchAll, winter));
            // Every known species (including ones now extinct) receives a sample at the same clock tick so time axes
            // align and extinct histories remain browsable without fabricating traits when count == 0.
            for (int i = 0; i < speciesOrder.Count; i++)
            {
                string species = speciesOrder[i];
                scratchGroups.TryGetValue(species, out List<AnimalGenome> genomes);
                bySpecies[species].Add(new TraitSample(time, genomes, winter));
            }
        }
    }
}
