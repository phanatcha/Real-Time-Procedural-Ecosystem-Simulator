using System.Collections;
using System.Collections.Generic;
using Boreal.World;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.TestTools;

namespace Boreal.Animals.Tests
{
    // Tides, tidal-flat mussels/seaweed and tsunamis in Play Mode (item 77), using a single baked NavMesh whose
    // LowShore and TidalFlat areas flip dynamically without rebuilding navigation.
    public class TidePlayModeTests
    {
        const string Species = "Coastal";

        [UnityTest]
        public IEnumerator LandAnimalsForageTidalFlatMusselsAndSeaweedAtLowTideWithoutNavMeshRebuild()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode(ReloadsDomain);
            yield return RunTidalFlatForagingScenario();
        }

        static IEnumerator RunTidalFlatForagingScenario()
        {
            WaterAccess.SurfaceHeight = 0f;
            WaterAccess.WadingDepth = 1f;

            // One baked NavMesh with three adjoining strips: Land (x -30..-10), LowShore (x -10..10), TidalFlat (x 10..35).
            GameObject dryLand = CreateStrip("Land", new Vector3(-20f, 0.8f, 0f), new Vector2(20f, 30f));
            GameObject lowShore = CreateStrip("Low Shore", new Vector3(0f, 0.25f, 0f), new Vector2(22f, 30f));
            GameObject tidalFlat = CreateStrip("Tidal Flat", new Vector3(22f, -0.3f, 0f), new Vector2(26f, 30f));
            BakeAreas(
                (dryLand, 0),
                (lowShore, WaterAccess.LowShoreArea),
                (tidalFlat, WaterAccess.TidalFlatArea));

            StartSimulation(6f);

            // Start under a deep surge: non-swimmer cannot reach food on the submerged flat.
            WaterAccess.SetTide(2.2f);
            FoodItem seaweed = CreateTidalFood(new Vector3(22f, -0.3f, -3f), TidalFood.Seaweed, FoodType.Plant, 60f);
            FoodItem mussels = CreateTidalFood(new Vector3(24f, -0.3f, 3f), TidalFood.Mussels, FoodType.Meat, 75f);
            AnimalGenome omnivore = Genome(dietAffinity: 0.5f);
            SeekFood forager = CreateAnimal(new Vector3(-18f, 0.8f, 0f), omnivore, energyFraction: 0.25f);
            yield return null;
            yield return null;

            Assert.IsFalse(forager.CanReachFood(seaweed), "Deep surge water must block non-swimmers from tidal-flat food.");
            Assert.IsFalse(forager.CanReachFood(mussels), "Deep surge water must block non-swimmers from mussels.");

            // Flip to spring low tide (-0.45 m) without touching or rebuilding the NavMesh!
            WaterAccess.SetTide(-0.45f);
            Assert.IsTrue(WaterAccess.TidalFlatExposed);
            Assert.IsTrue(forager.CanReachFood(seaweed));
            Assert.IsTrue(forager.CanReachFood(mussels));

            bool walkedDryOnFlat = false;
            float deadline = Time.time + 25f;
            while (forager != null && (seaweed != null || mussels != null) && Time.time < deadline)
            {
                if (forager.transform.position.x > 13f && !forager.IsInWater) walkedDryOnFlat = true;
                yield return null;
            }

            Assert.IsNotNull(forager);
            Assert.IsTrue(seaweed == null || mussels == null, "The land animal never ate either tidal-flat food at low tide.");
            Assert.IsTrue(walkedDryOnFlat, "The animal should walk dry-footed across the exposed tidal flat at low tide.");
        }

        [UnityTest]
        public IEnumerator ATsunamiRaisesTheSeaDrownsTrappedCoastalNonSwimmersSparesHighGroundAndSwimmersAndIsRecorded()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode(ReloadsDomain);
            yield return RunTsunamiScenario();
        }

        static IEnumerator RunTsunamiScenario()
        {
            WaterAccess.SurfaceHeight = 0f;
            WaterAccess.WadingDepth = 1f;

            GameObject lowPatch = CreateStrip("Trapped Low Beach", new Vector3(0f, 0f, 0f), new Vector2(8f, 8f));
            GameObject highPatch = CreateStrip("High Bluff", new Vector3(40f, 4.5f, 0f), new Vector2(10f, 10f));
            GameObject seaPatch = CreateStrip("Sea", new Vector3(-40f, 0f, 0f), new Vector2(12f, 12f));
            BakeAreas(
                (lowPatch, WaterAccess.LowShoreArea),
                (highPatch, 0),
                (seaPatch, WaterAccess.DeepWaterArea));

            SpeciesManager manager = StartSimulation(5f);
            GodTools tools = new GameObject("God Tools").AddComponent<GodTools>();

            SeekFood trappedWader = CreateAnimal(new Vector3(0f, 0f, 0f), Genome(dietAffinity: 0.2f), energyFraction: 0.9f);
            SeekFood highGroundWader = CreateAnimal(new Vector3(40f, 4.5f, 0f), Genome(dietAffinity: 0.2f), energyFraction: 0.9f);
            AnimalGenome swimmerGenome = Genome(dietAffinity: 0.2f);
            swimmerGenome.SetPart(BodySite.Tail, BodyPartType.Fins, 1f);
            SeekFood swimmer = CreateAnimal(new Vector3(-40f, 0f, 0f), swimmerGenome, energyFraction: 0.9f);
            yield return null;

            Assert.IsTrue(swimmer.CanSwimDeepWater);
            tools.Apply(GodTools.Kind.Tsunami, 10f, 4.5f);

            bool sawDrawback = false;
            bool sawCrest = false;
            float deadline = Time.time + 14f;
            while (tools.IsTsunamiRunning && Time.time < deadline)
            {
                if (WorldDay.SurgeOffset < -0.4f) sawDrawback = true;
                if (WorldDay.SurgeOffset > 3.5f) sawCrest = true;
                yield return null;
            }
            yield return null;

            Assert.IsTrue(sawDrawback, "Tsunami should draw the sea back before the crest.");
            Assert.IsTrue(sawCrest, "Tsunami should raise the sea to its crest.");
            Assert.AreEqual(0f, WorldDay.SurgeOffset, 1e-4f, "Sea level should return to normal once the tsunami ends.");
            Assert.IsTrue(trappedWader == null, "A non-swimmer trapped on low coastal ground should drown in a 4.5 m tsunami.");
            Assert.IsTrue(highGroundWader != null && highGroundWader.IsAlive, "Animals on high ground must survive the tsunami.");
            Assert.IsTrue(swimmer != null && swimmer.IsAlive, "Deep-water swimmers must ride out the tsunami unharmed.");
            Assert.IsTrue(HasEvent(manager, "tsunami"), "Tsunami start was not recorded.");
            Assert.IsTrue(HasEvent(manager, "tsunami-end"), "Tsunami end was not recorded.");
        }

        [UnityTearDown]
        public IEnumerator LeavePlayMode()
        {
            WaterAccess.SetTide(0f);
            WaterAccess.SurfaceHeight = float.NegativeInfinity;
            WorldDay.Reset();
            if (Application.isPlaying) yield return new ExitPlayMode();
        }

        static bool ReloadsDomain => !EditorSettings.enterPlayModeOptionsEnabled ||
                                     (EditorSettings.enterPlayModeOptions & EnterPlayModeOptions.DisableDomainReload) == 0;

        static bool HasEvent(SpeciesManager manager, string kind)
        {
            foreach (SpeciesManager.SimulationEvent happening in manager.Events)
            {
                if (happening.kind == kind) return true;
            }
            return false;
        }

        static SpeciesManager StartSimulation(float speed)
        {
            SpeciesManager manager = new GameObject("Species Manager").AddComponent<SpeciesManager>();
            manager.simulationSpeed = speed;
            return manager;
        }

        static GameObject CreateStrip(string name, Vector3 centre, Vector2 size)
        {
            GameObject strip = GameObject.CreatePrimitive(PrimitiveType.Plane);
            strip.name = name;
            strip.transform.position = centre;
            strip.transform.localScale = new Vector3(size.x / 10f, 1f, size.y / 10f);
            return strip;
        }

        static void BakeAreas(params (GameObject ground, int area)[] strips)
        {
            List<NavMeshBuildSource> sources = new List<NavMeshBuildSource>();
            Bounds bounds = new Bounds(strips[0].ground.transform.position, Vector3.zero);
            foreach ((GameObject ground, int area) in strips)
            {
                sources.Add(new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.Mesh,
                    sourceObject = ground.GetComponent<MeshFilter>().sharedMesh,
                    transform = ground.transform.localToWorldMatrix,
                    area = area
                });
                bounds.Encapsulate(ground.GetComponent<Renderer>().bounds);
            }

            bounds.Expand(new Vector3(4f, 20f, 4f));
            NavMeshData data = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByID(0), sources, bounds,
                                                               Vector3.zero, Quaternion.identity);
            NavMesh.AddNavMeshData(data);
        }

        static AnimalGenome Genome(float dietAffinity)
        {
            AnimalGenome genome = AnimalGenome.Create();
            genome[AnimalGene.MoveSpeed] = 7f;
            genome[AnimalGene.Strength] = 25f;
            genome[AnimalGene.BodyBulk] = 1f;
            genome[AnimalGene.BodyHeight] = 1f;
            genome[AnimalGene.VisionRadius] = 120f;
            genome[AnimalGene.MaxEnergy] = 150f;
            genome[AnimalGene.MaxStamina] = 100f;
            genome[AnimalGene.MaxHealth] = 60f;
            genome[AnimalGene.MaturityTime] = 200f;
            genome[AnimalGene.MaxLifespan] = 1200f;
            genome[AnimalGene.AgeingOnset] = 1200f;
            genome[AnimalGene.DietAffinity] = dietAffinity;
            genome[AnimalGene.PreferredTemperature] = 10f;
            genome[AnimalGene.ColdTolerance] = 25f;
            genome[AnimalGene.HeatTolerance] = 25f;
            genome[AnimalGene.SexualDrive] = 0f;
            genome[AnimalGene.BreedingThreshold] = 0.95f;
            genome[AnimalGene.MutationRate] = 1f;
            return genome;
        }

        static SeekFood CreateAnimal(Vector3 position, AnimalGenome genome, float energyFraction)
        {
            GameObject animal = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            animal.SetActive(false);
            animal.name = "Coastal Animal";
            animal.transform.position = position;

            NavMeshAgent agent = animal.AddComponent<NavMeshAgent>();
            agent.radius = 0.9f;
            agent.height = 2f;
            agent.baseOffset = 0f;
            agent.angularSpeed = 300f;
            agent.acceleration = 40f;
            animal.AddComponent<UtilityDecisionPolicy>().minimumFoodUtility = 0.02f;
            animal.AddComponent<AnimalTemperature>();

            SeekFood behaviour = animal.AddComponent<SeekFood>();
            behaviour.foodInteractionRange = 4.5f;
            behaviour.attackRange = 4.5f;
            behaviour.baseFeedingReach = 5f;
            behaviour.wanderRadius = 25f;
            behaviour.enableThirst = false;
            behaviour.PrepareFromOffscreenPopulation(genome, Species, Color.cyan, 0, 10f, energyFraction);
            animal.SetActive(true);
            return behaviour;
        }

        static FoodItem CreateTidalFood(Vector3 bedPosition, TidalFood kind, FoodType type, float nutrition)
        {
            GameObject food = GameObject.CreatePrimitive(PrimitiveType.Cube);
            food.SetActive(false);
            food.name = SeaFoodRules.TidalName(kind);
            food.tag = "Food";
            food.transform.position = bedPosition + Vector3.up * 0.25f;
            food.transform.localScale = new Vector3(1.5f, 0.8f, 1.5f);
            food.GetComponent<Collider>().isTrigger = true;
            Rigidbody body = food.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;

            FoodItem item = food.AddComponent<FoodItem>();
            item.Configure(type, nutrition);
            item.heightAboveGround = 0.25f;
            item.seaBiome = SeaBiome.SeagrassMeadow;
            item.tidalFood = kind;
            SeaPlantLooks.DressTidal(food, kind, 0.25f);
            food.SetActive(true);
            return item;
        }
    }
}
