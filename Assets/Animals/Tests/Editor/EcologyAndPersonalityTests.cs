using System.Collections;
using System.Collections.Generic;
using Boreal.Animals.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.TestTools;

namespace Boreal.Animals.Tests
{
    // Tests for the nutrient cycle (item 25), contagious disease & outbreak god tool (item 50), inherited boldness
    // personality gene (item 17), and standalone desktop build scene configuration.
    public class EcologyAndPersonalityTests
    {
        const string Species = "Test";
        const float Tolerance = 1e-4f;

        [UnityTearDown]
        public IEnumerator LeavePlayMode()
        {
            EnergyLedger.End();
            if (Application.isPlaying) yield return new ExitPlayMode();
        }

        static bool ReloadsDomain => !EditorSettings.enterPlayModeOptionsEnabled ||
                                     (EditorSettings.enterPlayModeOptions & EnterPlayModeOptions.DisableDomainReload) == 0;

        [Test]
        public void DesktopBuildResolvesEnabledMainTerrainScene()
        {
            string[] scenes = DesktopBuild.ResolveBuildScenes();
            Assert.IsNotEmpty(scenes);
            CollectionAssert.Contains(scenes, DesktopBuild.DefaultScenePath);
        }

        // Item 50: Poisson transmission probability 1 - exp(-hazard * dt) makes cumulative survival over any simulated
        // interval mathematically identical at 1x (0.02 s steps) and 50x (0.5 s steps).
        [Test]
        public void DiseaseTransmissionChanceIsInvariantAcrossOneXAndFiftyXStepSizes()
        {
            const float hazard = 0.08f;
            const float totalSeconds = 15f;

            double survival1x = 1.0;
            int steps1x = Mathf.RoundToInt(totalSeconds / 0.02f);
            for (int i = 0; i < steps1x; i++)
            {
                survival1x *= 1.0 - SeekFood.InfectionChance(hazard, 0.02f);
            }

            double survival50x = 1.0;
            int steps50x = Mathf.RoundToInt(totalSeconds / 0.5f);
            for (int i = 0; i < steps50x; i++)
            {
                survival50x *= 1.0 - SeekFood.InfectionChance(hazard, 0.5f);
            }

            double exact = System.Math.Exp(-hazard * totalSeconds);
            Assert.AreEqual(exact, survival1x, 1e-5, "1x steps match continuous-time survival.");
            Assert.AreEqual(exact, survival50x, 1e-5, "50x steps match continuous-time survival.");
            Assert.AreEqual(survival1x, survival50x, 1e-5, "1x and 50x step sizes spread identically.");
        }

        // Item 17: Boldness is inherited, recorded in trait charts and life records, leaves founders (0.5) at exact 1x
        // baseline multipliers, and separates cautious vs bold fight, flee, forage-under-threat, hunt and wander choices.
        [Test]
        public void BoldnessGeneShapesWanderFleeFightForagingAndHuntingDecisions()
        {
            CollectionAssert.Contains(TraitCharts.OtherGenes, AnimalGene.Boldness);
            CollectionAssert.Contains(LifeRecords.Header().Split(','), nameof(AnimalGene.Boldness));

            List<GameObject> temp = new List<GameObject>();
            try
            {
                SeekFood cautious = CreateEditModeAnimal("Cautious", boldness: 0f, temp);
                SeekFood balanced = CreateEditModeAnimal("Balanced", boldness: 0.5f, temp);
                SeekFood bold = CreateEditModeAnimal("Bold", boldness: 1f, temp);

                Assert.AreEqual(balanced.wanderRadius, balanced.EffectiveWanderRadius, Tolerance);
                Assert.AreEqual(balanced.fleeDistance, balanced.EffectiveFleeDistance, Tolerance);
                Assert.Greater(bold.EffectiveWanderRadius, balanced.EffectiveWanderRadius);
                Assert.Less(cautious.EffectiveWanderRadius, balanced.EffectiveWanderRadius);
                Assert.Greater(cautious.EffectiveFleeDistance, bold.EffectiveFleeDistance);

                UtilityDecisionPolicy policy = balanced.gameObject.AddComponent<UtilityDecisionPolicy>();

                // 1) Fight vs flee against a slightly stronger active attacker (power ratio ~0.80, between bold's 0.675
                //    threshold and cautious's 1.125 threshold).
                SeekFood attacker = CreateEditModeAnimal("Attacker", boldness: 0.5f, temp);
                attacker.strength = 31f;
                attacker.currentHealth = 100f;
                attacker.currentStamina = 100f;

                AnimalPerception closeThreat = new AnimalPerception { threats = new List<AnimalThreat>() };
                closeThreat.threats.Add(new AnimalThreat(attacker, distance: 4f, isActivelyHunting: true, recentlyAttacked: false));

                AnimalDecision boldThreatChoice = policy.Decide(bold, closeThreat);
                AnimalDecision cautiousThreatChoice = policy.Decide(cautious, closeThreat);
                Assert.AreEqual(AgentIntent.FightThreat, boldThreatChoice.intent, "Bold animal stands and fights an even threat.");
                Assert.AreEqual(AgentIntent.Flee, cautiousThreatChoice.intent, "Cautious animal flees the same threat.");

                // 2) Foraging with an unengaged predator near the outer edge of vision (80 m of 100 m vision):
                //    bold animal keeps heading for food, cautious animal flees; once actively hunted, bold responds too.
                GameObject plantObj = new GameObject("Plant");
                temp.Add(plantObj);
                FoodItem plant = plantObj.AddComponent<FoodItem>();
                plant.Configure(FoodType.Plant, 60f);

                SeekFood distantPredator = CreateEditModeAnimal("DistantPredator", boldness: 0.5f, temp);
                distantPredator.strength = 120f;

                AnimalPerception distantPassive = new AnimalPerception
                {
                    nearestPlant = plant,
                    nearestPlantDistance = 8f,
                    threats = new List<AnimalThreat>
                    {
                        new AnimalThreat(distantPredator, distance: 80f, isActivelyHunting: false, recentlyAttacked: false)
                    }
                };

                Assert.AreEqual(AgentIntent.SeekPlant, policy.Decide(bold, distantPassive).intent,
                                "Bold animal keeps foraging while a distant threat is not hunting it.");
                Assert.AreEqual(AgentIntent.Flee, policy.Decide(cautious, distantPassive).intent,
                                "Cautious animal flees as soon as any predator enters view.");

                AnimalPerception distantHunting = new AnimalPerception
                {
                    nearestPlant = plant,
                    nearestPlantDistance = 8f,
                    threats = new List<AnimalThreat>
                    {
                        new AnimalThreat(distantPredator, distance: 80f, isActivelyHunting: true, recentlyAttacked: false)
                    }
                };
                Assert.AreEqual(AgentIntent.Flee, policy.Decide(bold, distantHunting).intent,
                                "Bold animal still flees once an overwhelming predator actively hunts it.");

                // 3) Hunting dangerous prey where injury risk tips net utility across minimumFoodUtility.
                SeekFood boldHunter = CreateEditModeAnimal("BoldHunter", boldness: 1f, temp);
                SeekFood cautiousHunter = CreateEditModeAnimal("CautiousHunter", boldness: 0f, temp);
                boldHunter.dietAffinity = cautiousHunter.dietAffinity = 1f;
                boldHunter.currentEnergy = cautiousHunter.currentEnergy = 40f;
                boldHunter.maxEnergy = cautiousHunter.maxEnergy = 150f;
                boldHunter.strength = cautiousHunter.strength = 30f;
                boldHunter.attackEnergyCost = cautiousHunter.attackEnergyCost = 8f;

                SeekFood toughPrey = CreateEditModeAnimal("ToughPrey", boldness: 0.5f, temp);
                toughPrey.dietAffinity = 0f;
                toughPrey.strength = 80f;
                toughPrey.currentHealth = 30f;
                toughPrey.maxHealth = 30f;
                toughPrey.currentEnergy = 30f;

                UtilityDecisionPolicy huntPolicy = boldHunter.gameObject.AddComponent<UtilityDecisionPolicy>();
                huntPolicy.injuryRiskWeight = 0.15f;
                huntPolicy.minimumFoodUtility = 5f;

                AnimalPerception huntPerception = new AnimalPerception
                {
                    nearestPrey = toughPrey,
                    nearestPreyDistance = 6f
                };

                Assert.AreEqual(AgentIntent.HuntPrey, huntPolicy.Decide(boldHunter, huntPerception).intent);
                Assert.AreEqual(AgentIntent.Wander, huntPolicy.Decide(cautiousHunter, huntPerception).intent);
            }
            finally
            {
                foreach (GameObject go in temp)
                {
                    if (go != null) Object.DestroyImmediate(go);
                }
            }
        }

        // Item 25: Carcasses return nutrients to nearby soil when eaten (waste share) or rotted away (100%), without
        // firing spuriously when removed on teardown.
        [UnityTest]
        public IEnumerator CarcassConsumptionAndDecayFertiliseNearbySoil()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode(ReloadsDomain);
            yield return VerifyCarcassSoilFertility();
        }

        static IEnumerator VerifyCarcassSoilFertility()
        {
            FoodSpawner spawner = new GameObject("Food Spawner").AddComponent<FoodSpawner>();
            spawner.fertilityRadius = 25f;
            spawner.fertilityPerHundredEnergy = 1f;
            spawner.maxFertilityBonus = 2f;
            spawner.fertilityHalfLifeSeconds = 120f;
            yield return null;

            Vector3 mealSpot = new Vector3(0f, 0f, 0f);
            FoodItem eatenCarcass = FoodItem.CreateCarcass(mealSpot, 100f, Species, lifetime: 60f, scale: 1f);
            Assert.IsNotNull(eatenCarcass);
            Assert.IsTrue(eatenCarcass.IsCarcass);
            Assert.IsTrue(eatenCarcass.TryConsume(out float gained));
            Assert.AreEqual(100f, gained, Tolerance);

            float mealFertility = spawner.FertilityAt(mealSpot);
            Assert.AreEqual(FoodItem.CarcassMealNutrientShare, mealFertility, 0.02f,
                            "Consuming a 100-energy carcass returns CarcassMealNutrientShare to the soil beneath it.");
            Assert.AreEqual(0f, spawner.FertilityAt(new Vector3(40f, 0f, 0f)), Tolerance,
                            "Soil outside fertilityRadius stays unfertilised.");

            Vector3 rotSpot = new Vector3(100f, 0f, 0f);
            FoodItem rottingCarcass = FoodItem.CreateCarcass(rotSpot, 100f, Species, lifetime: 10f, scale: 1f, spoiledLifetime: 5f);
            rottingCarcass.temperatureAffectsSpoilage = false;
            rottingCarcass.AdvanceSpoilage(10f);
            Assert.IsTrue(rottingCarcass.IsSpoiled, "Carcass enters spoiled stage first.");
            Assert.AreEqual(0f, spawner.FertilityAt(rotSpot), Tolerance, "Still-present spoiled carcass has not decomposed yet.");
            rottingCarcass.AdvanceSpoilage(5f);
            Assert.Greater(spawner.FertilityAt(rotSpot), mealFertility * 2f,
                           "An uneaten carcass that finishes rotting returns its full nutrition to the soil.");

            // Direct destruction (as on scene teardown) must not dump phantom nutrients.
            Vector3 teardownSpot = new Vector3(-100f, 0f, 0f);
            FoodItem leftover = FoodItem.CreateCarcass(teardownSpot, 100f, Species, lifetime: 60f, scale: 1f);
            Object.DestroyImmediate(leftover.gameObject);
            Assert.AreEqual(0f, spawner.FertilityAt(teardownSpot), Tolerance);
        }

        // Item 50: Crowded herds suffer far larger outbreaks than scattered animals, illness raises upkeep & blocks
        // breeding, recovered animals become immune, and EnergyLedger stays exact with zero violations.
        [UnityTest]
        public IEnumerator ContagiousOutbreakHitsCrowdedHerdHarderStopsBreedingAndPreservesEnergyLedger()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode(ReloadsDomain);
            yield return VerifyContagiousOutbreak();
        }

        static IEnumerator VerifyContagiousOutbreak()
        {
            BakeNavMesh(CreateGround(Vector3.zero, 600f));
            SpeciesManager manager = new GameObject("Species Manager").AddComponent<SpeciesManager>();
            manager.simulationSpeed = 1f;
            GodTools tools = new GameObject("God Tools").AddComponent<GodTools>();
            Assert.IsNotNull(tools);

            const int groupSize = 12;
            List<SeekFood> crowded = new List<SeekFood>();
            List<SeekFood> scattered = new List<SeekFood>();
            List<SeekFood> all = new List<SeekFood>();

            for (int i = 0; i < groupSize; i++)
            {
                float angle = i * Mathf.PI * 2f / groupSize;
                // Crowded herd clustered within 5 m around (-150, 0, 0), well inside diseaseContactRadius (16 m).
                Vector3 herdPos = new Vector3(-150f + Mathf.Cos(angle) * 4f, 0f, Mathf.Sin(angle) * 4f);
                SeekFood herdMember = CreatePlayModeAnimal(herdPos, energyFraction: 0.95f);
                herdMember.wanderRadius = 2f;
                herdMember.diseaseDuration = 20f;
                herdMember.diseaseImmunityDuration = 90f;
                herdMember.diseaseTransmissionRate = 0.2f;
                crowded.Add(herdMember);
                all.Add(herdMember);

                // Scattered animals spaced 32 m apart along z at x = +150, outside the 16 m contact radius.
                Vector3 lonePos = new Vector3(150f, 0f, -180f + i * 32f);
                SeekFood loneMember = CreatePlayModeAnimal(lonePos, energyFraction: 0.95f);
                loneMember.wanderRadius = 1f;
                loneMember.diseaseDuration = 20f;
                loneMember.diseaseImmunityDuration = 90f;
                loneMember.diseaseTransmissionRate = 0.2f;
                scattered.Add(loneMember);
                all.Add(loneMember);
            }

            yield return null;
            EnergyLedger.Begin(all);

            SeekFood healthyBaseline = scattered[groupSize - 1];
            float healthyDrain = healthyBaseline.CurrentEnergyDrainPerSecond;

            // Start an outbreak of 1 patient zero in the crowded herd via GodTools, and 1 in the scattered group.
            int startedCrowded = GodTools.StartOutbreak(manager, new Vector3(-150f, 0f, 0f), 1);
            Assert.AreEqual(1, startedCrowded);
            Assert.IsTrue(scattered[0].Infect());

            SeekFood patientZero = null;
            foreach (SeekFood m in crowded) if (m.IsInfected) patientZero = m;
            Assert.IsNotNull(patientZero);
            Assert.AreEqual(healthyDrain * patientZero.diseaseEnergyMultiplier, patientZero.CurrentEnergyDrainPerSecond, 0.02f,
                            "Infected animal pays higher metabolic upkeep.");
            Assert.IsFalse(patientZero.IsAvailableAsMate, "Infected animal stops offering courtship.");

            int birthsWhileIll = manager.Telemetry[Species].reproductionEvents;
            // Advance 24 simulated seconds in deterministic 0.25 s steps (enough for secondary cases and patientZero's recovery).
            Random.State savedRandom = Random.state;
            Random.InitState(4242);
            try
            {
                for (int step = 0; step < 96; step++)
                {
                    manager.InvalidatePerceptionGrid();
                    for (int i = 0; i < all.Count; i++)
                    {
                        all[i].TickDisease(0.25f);
                    }
                }
            }
            finally
            {
                Random.state = savedRandom;
            }

            Assert.IsFalse(patientZero.IsInfected, "Patient zero recovered after its 20 s illness duration.");
            Assert.IsTrue(patientZero.IsImmune, "Recovered animal enters temporary immunity.");
            Assert.IsFalse(patientZero.Infect(), "Immune animal resists reinfection.");

            int crowdedEverAffected = 0;
            foreach (SeekFood m in crowded) if (m.IsInfected || m.IsImmune) crowdedEverAffected++;
            int scatteredEverAffected = 0;
            foreach (SeekFood m in scattered) if (m.IsInfected || m.IsImmune) scatteredEverAffected++;

            Assert.GreaterOrEqual(crowdedEverAffected, 6, "Outbreak sweeps through the crowded herd.");
            Assert.AreEqual(1, scatteredEverAffected, "Outbreak fails to jump across widely scattered animals.");
            Assert.AreEqual(birthsWhileIll, 0, "High-energy infected animals do not breed while ill.");

            // Let two real frames run so SeekFood.Update drains upkeep through EnergyLedger while secondary cases are ill.
            yield return null;
            yield return null;
            Assert.AreEqual(0, EnergyLedger.Violations, EnergyLedger.Report(all));
            Assert.AreEqual(0.0, EnergyLedger.Gap(all), 1e-2, EnergyLedger.Report(all));
        }

        static SeekFood CreateEditModeAnimal(string name, float boldness, List<GameObject> cleanup)
        {
            GameObject go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer), typeof(NavMeshAgent));
            cleanup.Add(go);
            AnimalTemperature temp = go.AddComponent<AnimalTemperature>();
            temp.preferredTemperature = 20f;
            SeekFood animal = go.AddComponent<SeekFood>();
            animal.boldness = boldness;
            animal.maxHealth = 100f;
            animal.currentHealth = 100f;
            animal.maxStamina = 100f;
            animal.currentStamina = 100f;
            animal.maxEnergy = 150f;
            animal.currentEnergy = 75f;
            animal.strength = 25f;
            animal.moveSpeed = 12f;
            animal.visionRadius = 100f;
            animal.wanderRadius = 50f;
            animal.fleeDistance = 40f;
            animal.dietAffinity = 0.15f;
            return animal;
        }

        static GameObject CreateGround(Vector3 centre, float size)
        {
            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.position = centre;
            ground.transform.localScale = new Vector3(size / 10f, 1f, size / 10f);
            return ground;
        }

        static void BakeNavMesh(params GameObject[] grounds)
        {
            List<NavMeshBuildSource> sources = new List<NavMeshBuildSource>();
            Bounds bounds = new Bounds(grounds[0].transform.position, Vector3.zero);
            foreach (GameObject ground in grounds)
            {
                sources.Add(new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.Mesh,
                    sourceObject = ground.GetComponent<MeshFilter>().sharedMesh,
                    transform = ground.transform.localToWorldMatrix,
                    area = 0
                });
                bounds.Encapsulate(ground.GetComponent<Renderer>().bounds);
            }
            bounds.Expand(new Vector3(2f, 10f, 2f));
            NavMeshData data = UnityEngine.AI.NavMeshBuilder.BuildNavMeshData(
                NavMesh.GetSettingsByID(0), sources, bounds, Vector3.zero, Quaternion.identity);
            NavMesh.AddNavMeshData(data);
        }

        static SeekFood CreatePlayModeAnimal(Vector3 position, float energyFraction)
        {
            AnimalGenome genome = AnimalGenome.Create();
            genome[AnimalGene.MoveSpeed] = 6f;
            genome[AnimalGene.Strength] = 25f;
            genome[AnimalGene.BodyBulk] = 1f;
            genome[AnimalGene.BodyHeight] = 1f;
            genome[AnimalGene.VisionRadius] = 80f;
            genome[AnimalGene.MaxEnergy] = 150f;
            genome[AnimalGene.MaxStamina] = 100f;
            genome[AnimalGene.MaxHealth] = 100f;
            genome[AnimalGene.MaturityTime] = 5f;
            genome[AnimalGene.MaxLifespan] = 1200f;
            genome[AnimalGene.AgeingOnset] = 1200f;
            genome[AnimalGene.DietAffinity] = 0.15f;
            genome[AnimalGene.PreferredTemperature] = 20f;
            genome[AnimalGene.ColdTolerance] = 25f;
            genome[AnimalGene.HeatTolerance] = 25f;
            genome[AnimalGene.SexualDrive] = 0.5f;
            genome[AnimalGene.BreedingThreshold] = 0.8f;
            genome[AnimalGene.MutationRate] = 1f;
            genome[AnimalGene.Boldness] = 0.5f;

            GameObject animal = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            animal.SetActive(false);
            animal.name = "Test Animal";
            animal.transform.position = position;

            NavMeshAgent agent = animal.AddComponent<NavMeshAgent>();
            agent.radius = 0.8f;
            agent.height = 2f;
            agent.baseOffset = 0f;
            agent.angularSpeed = 240f;
            agent.acceleration = 36f;
            animal.AddComponent<UtilityDecisionPolicy>().minimumFoodUtility = 0.05f;
            animal.AddComponent<AnimalTemperature>();

            SeekFood behaviour = animal.AddComponent<SeekFood>();
            behaviour.foodInteractionRange = 5f;
            behaviour.attackRange = 5f;
            behaviour.baseFeedingReach = 5f;
            behaviour.enableThirst = false;
            behaviour.PrepareFromOffscreenPopulation(genome, Species, Color.green, 0, 20f, energyFraction);
            animal.SetActive(true);
            return behaviour;
        }
    }
}
