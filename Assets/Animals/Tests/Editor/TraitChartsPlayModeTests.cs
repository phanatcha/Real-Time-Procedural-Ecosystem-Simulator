using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.TestTools;

namespace Boreal.Animals.Tests
{
    public class TraitChartsPlayModeTests
    {
        string tempDirectory;

        [UnityTest]
        public IEnumerator TheViewSamplesInheritedGenesIgnoresSeasonalEffectsAndPaintsEveryTab()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode(ReloadsDomain);

            tempDirectory = Path.Combine(Path.GetTempPath(), "boreal-trait-charts-" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDirectory);

            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.transform.localScale = new Vector3(6f, 1f, 6f);
            var sources = new List<NavMeshBuildSource>
            {
                new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.Mesh,
                    sourceObject = ground.GetComponent<MeshFilter>().sharedMesh,
                    transform = ground.transform.localToWorldMatrix,
                    area = 0
                }
            };
            Bounds bounds = ground.GetComponent<Renderer>().bounds;
            bounds.Expand(new Vector3(2f, 10f, 2f));
            NavMesh.AddNavMeshData(UnityEngine.AI.NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByID(0), sources, bounds, Vector3.zero, Quaternion.identity));

            SpeciesManager manager = new GameObject("Species Manager").AddComponent<SpeciesManager>();
            manager.simulationSpeed = 5f;
            SeasonClock clock = manager.gameObject.AddComponent<SeasonClock>();
            clock.easeInYears = 0f;
            clock.startOfYear = 0.75f; // Mid-winter: snow/cold alter live speed & temperature, never inherited genes.
            clock.logSeasonSummaries = false;

            TraitChartsView view = manager.gameObject.AddComponent<TraitChartsView>();
            view.sampleInterval = 1f;
            view.visible = true;

            AnimalGenome genome = AnimalGenome.Create();
            genome[AnimalGene.MoveSpeed] = 12f;
            genome[AnimalGene.VisionRadius] = 110f;
            genome[AnimalGene.DietAffinity] = 0.2f;
            genome[AnimalGene.MaturityTime] = 200f;
            genome[AnimalGene.MaxLifespan] = 1200f;
            genome[AnimalGene.AgeingOnset] = 1200f;
            genome[AnimalGene.Torpor] = 0f;
            genome[AnimalGene.MarkerA] = 0.5f;
            genome[AnimalGene.MarkerB] = 0.5f;
            genome[AnimalGene.MarkerC] = 0.5f;
            genome.SetPerk(AnimalPerk.ThickFur, true);

            GameObject animalObj = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            animalObj.SetActive(false);
            NavMeshAgent agent = animalObj.AddComponent<NavMeshAgent>();
            agent.radius = 1.1f;
            agent.height = 2f;
            animalObj.AddComponent<UtilityDecisionPolicy>();
            AnimalTemperature temp = animalObj.AddComponent<AnimalTemperature>();
            temp.torpor = 1f;
            SeekFood animal = animalObj.AddComponent<SeekFood>();
            animal.PrepareFromOffscreenPopulation(genome, "Founders", Color.cyan, 0, 50f, 0.9f);
            animalObj.SetActive(true);

            // Simulate snow slowing the live NavMeshAgent while the genome's MoveSpeed stays 12.
            yield return null;
            yield return null;
            agent.speed = 4f;

            float deadline = Time.time + 5f;
            while (view.Book.All.Samples.Count < 2 && Time.time < deadline) yield return null;

            Assert.GreaterOrEqual(view.Book.All.Samples.Count, 2, "TraitChartsView did not record periodic samples.");
            TraitSample latest = view.Book.All.LatestNonEmpty();
            Assert.IsNotNull(latest);
            Assert.AreEqual(12f, latest.Mean(AnimalGene.MoveSpeed), 1e-3f, "Charts must sample inherited genome traits, not slowed live movement.");
            Assert.AreEqual(1f, latest.AtMinShare(AnimalGene.Torpor), 1e-3f);

            foreach (TraitChartsView.Tab tab in new[] { TraitChartsView.Tab.Headline, TraitChartsView.Tab.OtherGenes, TraitChartsView.Tab.LoadAndPerks })
            {
                view.activeTab = tab;
                string png = Path.Combine(tempDirectory, tab + ".png");
                Assert.IsTrue(view.SaveChart(png), $"Failed to render tab {tab}.");
                Assert.IsTrue(File.Exists(png));
                Assert.Greater(new FileInfo(png).Length, 100);
            }
            string otherTxt = File.ReadAllText(Path.Combine(tempDirectory, TraitChartsView.Tab.OtherGenes + ".txt"));
            StringAssert.Contains("Torpor", otherTxt);
            StringAssert.Contains("min]", otherTxt);
        }

        static bool ReloadsDomain => !EditorSettings.enterPlayModeOptionsEnabled ||
            (EditorSettings.enterPlayModeOptions & EnterPlayModeOptions.DisableDomainReload) == 0;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (!string.IsNullOrEmpty(tempDirectory) && Directory.Exists(tempDirectory))
            {
                Directory.Delete(tempDirectory, true);
            }
            if (Application.isPlaying) yield return new ExitPlayMode();
        }
    }
}
