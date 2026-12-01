
using System.Collections.Generic;
using System.Text;
using Boreal.World;
using UnityEngine;

namespace Boreal.Animals
{
    public enum AgentDeathCause
    {
        Starvation,
        Predation,
        OldAge,
        Other,
        ColdExposure,
        HeatExposure,
        // Bit a venomous animal.
        Venom,
        // Ran out of water (item 27).
        Thirst,
        // Burned or overcome by heat in a wildfire (item 79).
        Fire
    }

    // Animals kept as numbers away from the camera (see OffscreenPopulationBridge). They keep their species
    // alive, so a species with no animals on screen is not extinct.
    public interface IOffscreenPopulation
    {
        int TotalOffscreen { get; }
        int CountOffscreen(string speciesName);
        IEnumerable<string> OffscreenSpecies { get; }
    }

    // One species' history. Trait values are the living members' averages, refreshed at every species
    // census; after extinction they keep the last averages.
    [System.Serializable]
    public sealed class SpeciesTelemetryRecord
    {
        public string speciesName;
        public string parentSpeciesName;
        public Color color;
        [Tooltip("Simulated seconds since the simulation started.")]
        public float originTime;
        [Tooltip("Simulated seconds since the simulation started, or -1 while the species survives.")]
        public float extinctionTime = -1f;
        // Where its first members were when it was named, the gene, body site or perk that set them furthest apart
        // from the species they left, and the species it merged back into, if it did (item 64).
        public Vector3 originPosition;
        public string splitTrait = "";
        public string mergedInto = "";
        [Tooltip("Lowest (x) and highest (y) values among the living members at the last census.")]
        public Vector2 dietRange;
        public Vector2 bodyBulkRange;
        public Vector2 bodyHeightRange;
        public float dietAffinity;
        public string dietClassification;
        public float strength;
        public float bodyBulk;
        public float bodyHeight;
        public float bodyMassFactor;
        public float feedingReach;
        public float maxStamina;
        public float maturityTime;
        public float maxLifespan;
        public float preferredTemperature;
        public float coldTolerance;
        public float heatTolerance;
        public float sexualDrive;
        [Tooltip("Share of maximum energy members need before they breed.")]
        public float breedingThreshold;
        public float torpor;
        [Tooltip("Average mutation rate gene: how many times the base mutation chances members' children mutate at.")]
        public float mutationRate;
        [Tooltip("Average litter size gene: how many young a member's birth has on average.")]
        public float litterSize;
        [Tooltip("Average boldness gene (0 cautious to 1 bold, item 17).")]
        public float boldness;
        [Tooltip("Average number of harmful mutations carried, each adding to energy use.")]
        public float harmfulMutations;
        [Tooltip("Average generation of the living members at the last census. Founders are generation 0.")]
        public float averageGeneration;
        [Tooltip("Highest generation among the living members at the last census.")]
        public int highestGeneration;
        [Tooltip("Share of the living members with each perk (0-1), indexed by AnimalPerk.")]
        public float[] perkShares = new float[AnimalGenome.PerkCount];
        public int births;
        public int deaths;
        public int starvationDeaths;
        public int predationDeaths;
        public int oldAgeDeaths;
        public int coldExposureDeaths;
        public int heatExposureDeaths;
        public int venomDeaths;
        public int thirstDeaths;
        [Tooltip("Deaths in wildfires (item 79).")]
        public int fireDeaths;
        public int fightResponses;
        public int fleeResponses;
        public int reproductionEvents;
        public int breedingWaitEpisodes;
        public double breedingWaitSeconds;
        public int mutatedOffspring;
        [Tooltip("Births with two parents. The rest are clones.")]
        public int sexualOffspring;
        // Young whose parents were more than half the species threshold apart, and young of a parent of another
        // species (item 63).
        public int hybridOffspring;
        public int crossSpeciesOffspring;
        public int plantMeals;
        public int meatMeals;
        public float rawPlantEnergyConsumed;
        public float rawMeatEnergyConsumed;
        public float digestiblePlantEnergyGained;
        public float digestibleMeatEnergyGained;
        public int successfulKills;
    }

    public class SpeciesManager : MonoBehaviour
    {
        public static SpeciesManager Instance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null;
        }

        [Header("Simulation Controls")]
        [Tooltip("Requested simulation speed. 1 = normal speed, 50 = 50x fast-forward, and 0 pauses the simulation.")]
        [InspectorName("Requested Simulation Speed")]
        [Range(0f, 50f)]
        public float simulationSpeed = 1f;

        [Header("Fast-Forward Performance")]
        [Tooltip("Scales the physics timestep up to the protected-mode threshold. Speeds above the threshold are always CPU-budgeted.")]
        public bool optimizePhysicsForFastForward = true;
        [Tooltip("Largest allowed physics step below protected fast-forward. 0.2 keeps 20x mode at about 100 physics steps per real second.")]
        [Min(0.02f)] public float maximumSimulationFixedStep = 0.2f;
        [Tooltip("Speeds above this value use the protected high-speed physics budget.")]
        [Range(1f, 49f)] public float protectedFastForwardThreshold = 20f;
        [Tooltip("Target upper limit for physics updates per real second in protected fast-forward.")]
        [Min(10f)] public float protectedPhysicsStepsPerRealSecond = 100f;
        [Tooltip("Maximum simulated time Unity may process in one rendered frame during protected fast-forward. If the computer falls behind, achieved speed drops instead of creating an unlimited catch-up workload.")]
        [Min(0.02f)] public float protectedMaximumDeltaTime = 1f;

        [Header("Fast-Forward Safety")]
        [Tooltip("Pauses protected fast-forward after sustained severe frame-rate loss or when the emergency population ceiling is reached.")]
        public bool enableSafetyPause = true;
        [Tooltip("Protected fast-forward pauses if measured frame rate remains below this value for the grace period.")]
        [Min(1f)] public float minimumSafeFrameRate = 10f;
        [Tooltip("How long severe frame-rate loss must persist before the safety pause activates.")]
        [Min(0.5f)] public float lowFrameRateGracePeriod = 3f;
        [Tooltip("Emergency population ceiling for protected fast-forward. Set to 0 to disable. Births are never silently blocked.")]
        [Min(0)] public int emergencyPopulationLimit = 500;

        [Header("Runtime Speed Diagnostics")]
        [SerializeField, Tooltip("Speed currently applied after safety handling.")]
        private float appliedSimulationSpeed = 1f;
        [SerializeField, Tooltip("Measured simulated seconds advanced per real second.")]
        private float achievedSimulationSpeed = 1f;
        [SerializeField] private float measuredFrameRate;
        [SerializeField] private bool protectedFastForwardActive;
        [SerializeField] private bool safetyPaused;
        [SerializeField, TextArea] private string lastSafetyPauseReason;

        [Header("Perception")]
        [Tooltip("Side of the square cells animals are filed into, in world units. An animal looking for prey, " +
                 "threats or mates only checks the animals in the cells its vision covers, not every animal.")]
        [Min(8f)] public float perceptionCellSize = 64f;

        [Header("Telemetry")]
        [Tooltip("Enables individual birth and death messages. Leave off for large or fast simulations. " +
                 "Speciation and extinction are always logged because they are rare.")]
        public bool logLifecycleEvents;
        public bool logTelemetryToConsole;
        [Min(1f)] public float telemetryLogInterval = 30f;

        // Chosen by neutral drift (SpeciesSplitCalibrationTests: 250 animals cloning with the default mutation rates
        // and no selection) so the first species splits after about 50 to 55 generations, with about 12 species alive 200
        // to 300 generations in. It was 0.03 until perks and the sexual drive gene arrived. Perks flip both ways, so
        // under drift each spreads to about half the animals and two animals differ in about two of them; at 0.03
        // the first split then came after about 20 generations. With sexual reproduction and partners chosen
        // nearby, 0.05 splits a little later, after about 60 generations; in a population where every animal can meet
        // every other, it rarely splits at all. The breeding threshold and torpor genes brought the first split from
        // about 55 generations to 50 and were kept at 0.05. The mutation rate gene moved it back to about 55: lineages
        // whose rate drifts up diverge faster, but one more gene makes every other difference count a little less.
        // The nocturnality gene (founders at 0.35) brought it from about 56 generations to 51.5 and was kept at 0.05.
        // Making perks rarer to gain (0.2% per birth) than to lose (2%, item 62) moved it to 66.5: under drift a perk
        // now reaches only a few per cent of the animals, so perks add much less to the distance between two animals.
        // Kept at 0.05 while still within the calibration's band, then the ageing onset gene (item 68) moved it to 71
        // and the glow perk (item 76) to 65.5, near the top of the 40 to 75 band. Lowered to 0.045 here and in the
        // Terrain scene's Species Manager, which puts the median first split at 59.5 generations (runs 26 to 84).
        // Re-run the calibration after adding a gene, body site or perk, or changing a mutation chance.
        public const float DefaultSpeciationThreshold = 0.045f;

        [Header("Speciation")]
        [Tooltip("Genetic distance at which animals count as separate species: 0 means identical and 1 means " +
                 "opposite ends of every gene's range. Lower values produce more species. The default, 0.045, " +
                 "splits the first species after about 60 generations of neutral drift.")]
        [Range(0.005f, 0.5f)] public float speciationThreshold = DefaultSpeciationThreshold;
        [Tooltip("Simulated seconds between checks for species that have drifted into separate groups.")]
        [Min(1f)] public float speciesCensusInterval = 10f;
        [Tooltip("A separated group becomes its own species once it has at least this many members.")]
        [Min(1)] public int minimumNewSpeciesSize = 3;
        [Tooltip("A group must be found apart at this many censuses in a row before it is named a species (item 64): " +
                 "six is a minute of simulated time at the default interval. One in-between animal that links two " +
                 "groups for a moment, or its death, no longer makes or unmakes a species. 1 splits at once, as before.")]
        [Min(1)] public int splitPersistenceCensuses = 6;
        [Tooltip("Two species merge back into one when their closest members stay within this share of the speciation " +
                 "threshold for as many censuses in a row. Well inside the threshold, so a species doesn't flicker at " +
                 "the edge. 0 never merges, as before.")]
        [Range(0f, 1f)] public float mergeBelowThresholdShare = 0.7f;

        readonly SpeciesSplitTracker splitTracker = new SpeciesSplitTracker();
        readonly Dictionary<(string, string), int> closeSpeciesStreaks = new Dictionary<(string, string), int>();
        // Species named and species merged back since the world began (item 64).
        public int SpeciesSplits { get; private set; }
        public int SpeciesMerges { get; private set; }

        [Header("Population Ceiling")]
        [Tooltip("Animals stop giving birth while the population is this large, so an open world stays " +
                 "affordable to simulate. Set to 0 to disable. With a sea ceiling it counts animals on land only.")]
        [Min(0)] public int populationCeiling = 400;
        [Tooltip("A separate ceiling for animals in the water, so a crowded sea cannot stop births on land, or the " +
                 "other way round. Animals at sea are never kept as off-screen numbers, so without this they could " +
                 "fill the whole ceiling. 0 counts animals in water toward the ceiling above, as before.")]
        [Min(0)] public int seaPopulationCeiling = 200;

        private int currentSpeciesIndex;
        private float telemetryTimer;
        private float censusTimer;
        private bool isShuttingDown;
        // Newborns register on their first frame, so births are counted here until then. Otherwise every
        // parent in a busy frame sees room under the ceiling and the population overshoots it.
        private int pendingBirths;
        private int seaPopulation;
        private int seaPopulationFrame = -1;
        private float baseFixedDeltaTime;
        private float baseMaximumDeltaTime;
        private float performanceMeasurementRealTime;
        private float performanceMeasurementSimulatedTime;
        private float lastPerformanceSampleDuration;
        private float lowFrameRateDuration;
        private int performanceMeasurementFrames;

        private readonly Dictionary<string, int> speciesPopulation = new Dictionary<string, int>();
        private readonly Dictionary<string, Color> speciesColors = new Dictionary<string, Color>();
        private readonly HashSet<string> assignedSpeciesNames = new HashSet<string>();
        private readonly HashSet<SeekFood> activeAgents = new HashSet<SeekFood>();
        // The active animals by position, for FindAgentsNear.
        private SpatialGrid<SeekFood> agentGrid;
        private int agentGridFrame = -1;
        private bool agentGridStale = true;
        private float agentGridMargin;
        private readonly Dictionary<string, SpeciesTelemetryRecord> telemetry = new Dictionary<string, SpeciesTelemetryRecord>();

        public IReadOnlyDictionary<string, int> SpeciesPopulation => speciesPopulation;
        public IReadOnlyDictionary<string, SpeciesTelemetryRecord> Telemetry => telemetry;
        public IEnumerable<SeekFood> ActiveAgents => activeAgents;
        public bool IsActiveAgent(SeekFood agent) => agent != null && activeAgents.Contains(agent);
        // Animals on screen. Off-screen animals are in OffscreenPopulation.
        public int TotalPopulation { get; private set; }
        public IOffscreenPopulation OffscreenPopulation { get; set; }
        public int OffscreenTotal => OffscreenPopulation == null ? 0 : OffscreenPopulation.TotalOffscreen;

        // Species with animals on screen or off it.
        public int SpeciesAliveCount
        {
            get
            {
                if (OffscreenPopulation == null) return speciesPopulation.Count;

                int count = speciesPopulation.Count;
                foreach (string speciesName in OffscreenPopulation.OffscreenSpecies)
                {
                    if (!speciesPopulation.ContainsKey(speciesName)) count++;
                }

                return count;
            }
        }
        // Animals in the water right now, counted at most once a frame.
        public int SeaPopulation
        {
            get
            {
                if (seaPopulationFrame != Time.frameCount)
                {
                    seaPopulationFrame = Time.frameCount;
                    seaPopulation = 0;
                    foreach (SeekFood agent in activeAgents)
                    {
                        if (agent != null && agent.IsInWater) seaPopulation++;
                    }
                }

                return seaPopulation;
            }
        }
        // The animals populationCeiling counts: those on land while the sea has its own ceiling, otherwise all.
        public int LandPopulation => seaPopulationCeiling > 0 ? TotalPopulation - SeaPopulation : TotalPopulation;
        public bool IsAtPopulationCeiling =>
            populationCeiling > 0 && LandPopulation + pendingBirths >= populationCeiling;
        public bool IsAtSeaPopulationCeiling => seaPopulationCeiling > 0
            ? SeaPopulation + pendingBirths >= seaPopulationCeiling
            : IsAtPopulationCeiling;

        // Whether a parent here must wait to give birth: one in the water answers to the sea's ceiling, others to the
        // land's.
        public bool IsAtPopulationCeilingFor(bool inWater) => inWater ? IsAtSeaPopulationCeiling : IsAtPopulationCeiling;
        // Simulated time (Time.time) when the current world's history began.
        public float WorldStartTime { get; private set; }
        // Time does not distinguish regenerations while paused, or two resets in one frame.
        public int WorldRevision { get; private set; }
        public int BreedingWaitEpisodes { get; private set; }
        public double BreedingWaitSeconds { get; private set; }
        // Deaths in this world while it was night (the day clock's daylight under half), for the run recorder.
        public int DeathsAtNight { get; private set; }
        // Contagious disease cases started in this world (item 50).
        public int TotalInfections { get; private set; }

        public void NoteInfection() => TotalInfections++;
        public void InvalidatePerceptionGrid() => agentGridStale = true;

        [Header("God Tools")]
        [Tooltip("Multiplies every mutation chance at birth for all animals, on top of each animal's mutation rate " +
                 "gene. God tools raise it for a while (item 31); a new world puts it back to 1.")]
        [Min(0f)] public float mutationMultiplier = 1f;

        // Something done to the world from outside the simulation, such as a god tool, with the simulated time it
        // happened at. The run recorder saves them, so experiments can be repeated.
        public struct SimulationEvent
        {
            public float time;
            public string kind;
            public string detail;
        }

        readonly List<SimulationEvent> events = new List<SimulationEvent>();
        public IReadOnlyList<SimulationEvent> Events => events;

        public void RecordEvent(string kind, string detail)
        {
            float time = Mathf.Max(0f, Time.time - WorldStartTime);
            events.Add(new SimulationEvent { time = time, kind = kind, detail = detail });
            Debug.Log($"Event at {time:0} s: {kind}, {detail}", this);
        }
        // Life records (item 57). Raised as an animal dies, while it can still be read, and when one leaves to become
        // an off-screen number. IDs count up from 1 in each world.
        public event System.Action<SeekFood, AgentDeathCause> AnimalDied;
        public event System.Action<SeekFood> AnimalLeft;
        int nextAnimalId;

        // Refreshed at every species census. Founders are generation 0.
        public float AverageGeneration { get; private set; }
        public int HighestGeneration { get; private set; }
        public bool ShouldLogLifecycleEvents => logLifecycleEvents;
        public float AppliedSimulationSpeed => appliedSimulationSpeed;
        public float AchievedSimulationSpeed => achievedSimulationSpeed;
        public float MeasuredFrameRate => measuredFrameRate;
        public bool IsProtectedFastForwardActive => protectedFastForwardActive;
        public bool IsSafetyPaused => safetyPaused;
        public string LastSafetyPauseReason => lastSafetyPauseReason;

        void Update()
        {
            float requestedSpeed = Mathf.Clamp(simulationSpeed, 0f, 50f);
            float protectedThreshold = Mathf.Clamp(protectedFastForwardThreshold, 1f, 49f);

            if (safetyPaused && (!enableSafetyPause || requestedSpeed <= protectedThreshold))
            {
                ResumeAfterSafetyPause();
            }

            ApplyTimeSettings(requestedSpeed, protectedThreshold);
            bool completedPerformanceSample = UpdatePerformanceDiagnostics();
            EvaluateFastForwardSafety(requestedSpeed, protectedThreshold,
                                      completedPerformanceSample);

            if (logTelemetryToConsole)
            {
                telemetryTimer += Time.deltaTime;
                if (telemetryTimer >= telemetryLogInterval)
                {
                    telemetryTimer -= telemetryLogInterval;
                    LogTelemetrySnapshot();
                }
            }

            censusTimer += Time.deltaTime;
            if (censusTimer >= Mathf.Max(1f, speciesCensusInterval))
            {
                censusTimer = 0f;
                RunSpeciesCensus();
            }
        }

        void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
                baseFixedDeltaTime = Time.fixedDeltaTime;
                baseMaximumDeltaTime = Time.maximumDeltaTime;
            }
            else if (Instance != this)
            {
                Destroy(gameObject);
            }
        }

        // Leaving Play mode destroys every animal; those are not deaths or extinctions.
        void OnApplicationQuit()
        {
            isShuttingDown = true;
        }

        void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
                Time.timeScale = 1f;
                Time.fixedDeltaTime = baseFixedDeltaTime;
                Time.maximumDeltaTime = baseMaximumDeltaTime;
            }
        }

        void ApplyTimeSettings(float requestedSpeed, float protectedThreshold)
        {
            appliedSimulationSpeed = safetyPaused ? 0f : requestedSpeed;
            protectedFastForwardActive = appliedSimulationSpeed > protectedThreshold;
            Time.timeScale = appliedSimulationSpeed;

            if (appliedSimulationSpeed <= 0f)
            {
                Time.fixedDeltaTime = baseFixedDeltaTime;
                Time.maximumDeltaTime = baseMaximumDeltaTime;
                return;
            }

            if (protectedFastForwardActive)
            {
                float physicsBudget = Mathf.Max(10f, protectedPhysicsStepsPerRealSecond);
                Time.fixedDeltaTime = Mathf.Max(baseFixedDeltaTime,
                                                appliedSimulationSpeed / physicsBudget);
                Time.maximumDeltaTime = Mathf.Max(Time.fixedDeltaTime,
                                                  protectedMaximumDeltaTime);
                return;
            }

            Time.fixedDeltaTime = optimizePhysicsForFastForward
                ? Mathf.Min(baseFixedDeltaTime * appliedSimulationSpeed,
                            Mathf.Max(baseFixedDeltaTime, maximumSimulationFixedStep))
                : baseFixedDeltaTime;
            Time.maximumDeltaTime = baseMaximumDeltaTime;
        }

        bool UpdatePerformanceDiagnostics()
        {
            float realDeltaTime = Time.unscaledDeltaTime;
            performanceMeasurementRealTime += realDeltaTime;
            performanceMeasurementSimulatedTime += Time.deltaTime;
            performanceMeasurementFrames++;

            if (performanceMeasurementRealTime < 1f)
            {
                return false;
            }

            achievedSimulationSpeed = performanceMeasurementSimulatedTime /
                                      Mathf.Max(0.001f, performanceMeasurementRealTime);
            measuredFrameRate = performanceMeasurementFrames /
                                Mathf.Max(0.001f, performanceMeasurementRealTime);
            lastPerformanceSampleDuration = performanceMeasurementRealTime;
            performanceMeasurementRealTime = 0f;
            performanceMeasurementSimulatedTime = 0f;
            performanceMeasurementFrames = 0;
            return true;
        }

        void EvaluateFastForwardSafety(float requestedSpeed, float protectedThreshold,
                                       bool completedPerformanceSample)
        {
            if (!enableSafetyPause || safetyPaused || requestedSpeed <= protectedThreshold)
            {
                lowFrameRateDuration = 0f;
                return;
            }

            if (emergencyPopulationLimit > 0 && TotalPopulation >= emergencyPopulationLimit)
            {
                TriggerSafetyPause($"Population reached the emergency ceiling of " +
                                   $"{emergencyPopulationLimit}. Lower the requested speed or " +
                                   "raise the ceiling before resuming.");
                return;
            }

            if (!completedPerformanceSample)
            {
                return;
            }

            if (measuredFrameRate < Mathf.Max(1f, minimumSafeFrameRate))
            {
                lowFrameRateDuration += lastPerformanceSampleDuration;
                if (lowFrameRateDuration >= Mathf.Max(0.5f, lowFrameRateGracePeriod))
                {
                    TriggerSafetyPause($"Frame rate remained below {minimumSafeFrameRate:F0} FPS " +
                                       $"for {lowFrameRateDuration:F0} seconds.");
                }
            }
            else
            {
                lowFrameRateDuration = 0f;
            }
        }

        void TriggerSafetyPause(string reason)
        {
            safetyPaused = true;
            lastSafetyPauseReason = reason;
            appliedSimulationSpeed = 0f;
            protectedFastForwardActive = false;
            Time.timeScale = 0f;
            Time.fixedDeltaTime = baseFixedDeltaTime;
            Time.maximumDeltaTime = baseMaximumDeltaTime;
            Debug.LogWarning($"Fast-forward safety pause: {reason}");
        }

        [ContextMenu("Resume After Safety Pause")]
        public void ResumeAfterSafetyPause()
        {
            safetyPaused = false;
            lastSafetyPauseReason = "";
            lowFrameRateDuration = 0f;
        }

        // Forgets every animal and species so a newly generated world starts a fresh history. Animals
        // destroyed afterwards are no longer registered, so they are not recorded as deaths.
        public void ResetSimulation()
        {
            activeAgents.Clear();
            agentGridStale = true;
            speciesPopulation.Clear();
            speciesColors.Clear();
            assignedSpeciesNames.Clear();
            telemetry.Clear();
            currentSpeciesIndex = 0;
            TotalPopulation = 0;
            pendingBirths = 0;
            telemetryTimer = 0f;
            censusTimer = 0f;
            splitTracker.Clear();
            closeSpeciesStreaks.Clear();
            SpeciesSplits = 0;
            SpeciesMerges = 0;
            WorldStartTime = Time.time;
            WorldRevision++;
            BreedingWaitEpisodes = 0;
            BreedingWaitSeconds = 0;
            DeathsAtNight = 0;
            TotalInfections = 0;
            events.Clear();
            mutationMultiplier = 1f;
            AverageGeneration = 0f;
            HighestGeneration = 0;
            nextAnimalId = 0;
        }

        public string GetNextSpeciesName()
        {
            string name;
            do
            {
                name = SpeciesNameFromIndex(currentSpeciesIndex++);
            }
            while (assignedSpeciesNames.Contains(name));

            assignedSpeciesNames.Add(name);
            return name;
        }

        public static string SpeciesNameFromIndex(int index)
        {
            int number = Mathf.Max(0, index);
            string name = "";

            while (number >= 0)
            {
                name = (char)('A' + (number % 26)) + name;
                number = (number / 26) - 1;
            }

            return name;
        }

        // Daughter species take a clearly distinct hue shift from their parent and steer away from any other currently
        // living species colours so simultaneous species remain easy to tell apart at a glance.
        public static Color GenerateDaughterColor(Color parentColor, IEnumerable<Color> existingColors = null)
        {
            Color.RGBToHSV(parentColor, out float hue, out float saturation, out float brightness);

            List<Vector3> occupied = null;
            if (existingColors != null)
            {
                occupied = new List<Vector3>();
                foreach (Color existing in existingColors)
                {
                    Color.RGBToHSV(existing, out float eh, out float es, out float ev);
                    occupied.Add(new Vector3(eh, es, ev));
                }
            }

            if (occupied == null || occupied.Count == 0)
            {
                float shift = Random.Range(0.18f, 0.42f) * (Random.value < 0.5f ? -1f : 1f);
                return Color.HSVToRGB(
                    Mathf.Repeat(hue + shift, 1f),
                    Mathf.Clamp(saturation + Random.Range(-0.12f, 0.16f), 0.58f, 0.95f),
                    Mathf.Clamp(brightness + Random.Range(-0.12f, 0.16f), 0.60f, 0.95f));
            }

            Color bestColor = parentColor;
            float bestMinScore = -1f;
            const int candidates = 16;
            for (int i = 0; i < candidates; i++)
            {
                float direction = (i & 1) == 0 ? 1f : -1f;
                float shift = Random.Range(0.18f, 0.44f) * direction;
                float ch = Mathf.Repeat(hue + shift, 1f);
                float cs = Mathf.Clamp(saturation + Random.Range(-0.14f, 0.18f), 0.58f, 0.95f);
                float cv = Mathf.Clamp(brightness + Random.Range(-0.14f, 0.18f), 0.60f, 0.95f);

                float minScore = float.MaxValue;
                for (int j = 0; j < occupied.Count; j++)
                {
                    Vector3 other = occupied[j];
                    float dh = Mathf.Abs(ch - other.x);
                    if (dh > 0.5f) dh = 1f - dh; // circular hue distance in [0, 0.5]
                    float ds = cs - other.y;
                    float dv = cv - other.z;
                    float score = dh * dh * 4f + ds * ds * 0.35f + dv * dv * 0.35f;
                    if (score < minScore) minScore = score;
                }

                if (minScore > bestMinScore)
                {
                    bestMinScore = minScore;
                    bestColor = Color.HSVToRGB(ch, cs, cv);
                }
            }

            return bestColor;
        }

        // Fills results with the active animals that may be within radius of position: every one in the grid cells
        // the radius covers. Callers still check exact distances.
        public void FindAgentsNear(Vector3 position, float radius, List<SeekFood> results)
        {
            if (agentGrid == null || agentGridStale || agentGridFrame != Time.frameCount)
            {
                RebuildAgentGrid();
            }

            agentGrid.Query(position, radius + agentGridMargin, results);
        }

        // Animals move every frame, so the grid is rebuilt the first time it is needed in a frame, and again after
        // animals leave.
        void RebuildAgentGrid()
        {
            if (agentGrid == null || agentGrid.CellSize != Mathf.Max(8f, perceptionCellSize))
            {
                agentGrid = new SpatialGrid<SeekFood>(Mathf.Max(8f, perceptionCellSize));
            }
            else
            {
                agentGrid.Clear();
            }

            float fastest = 0f;
            foreach (SeekFood agent in activeAgents)
            {
                if (agent == null) continue;

                agentGrid.Add(agent, agent.transform.position);
                fastest = Mathf.Max(fastest, agent.GetCurrentMovementSpeed());
            }

            // An animal can still move after the grid is built this frame, by at most a frame's travel, so searches
            // reach that much further.
            agentGridMargin = fastest * Time.deltaTime;
            agentGridFrame = Time.frameCount;
            agentGridStale = false;
        }

        // countAsBirth is false for animals arriving from an off-screen population, which were counted already.
        public void RegisterAgent(SeekFood agent, bool countAsBirth = true)
        {
            if (agent == null || !activeAgents.Add(agent))
            {
                return;
            }

            agent.BeginLifeRecord(++nextAnimalId, Mathf.Max(0f, Time.time - WorldStartTime));

            // A newcomer joins this frame's grid where it stands. Animals leaving have the grid rebuilt instead.
            if (agentGrid != null && !agentGridStale && agentGridFrame == Time.frameCount)
            {
                agentGrid.Add(agent, agent.transform.position);
                agentGridMargin = Mathf.Max(agentGridMargin, agent.GetCurrentMovementSpeed() * Time.deltaTime);
            }

            if (pendingBirths > 0) pendingBirths--;
            string speciesName = agent.speciesName;
            Color color = agent.speciesColor;
            assignedSpeciesNames.Add(speciesName);

            if (!speciesPopulation.ContainsKey(speciesName))
            {
                speciesPopulation[speciesName] = 0;
                speciesColors[speciesName] = color;
            }
            bool isFirstLivingMember = speciesPopulation[speciesName] == 0;
            speciesPopulation[speciesName]++;
            TotalPopulation++;
            SpeciesTelemetryRecord telemetryRecord = GetOrCreateTelemetry(speciesName);
            telemetryRecord.extinctionTime = -1f;

            // Until the next census, a brand-new species' traits are its first member's.
            if (isFirstLivingMember)
            {
                BlendTraits(telemetryRecord, agent, 1f);
                WidenTraitRanges(telemetryRecord, agent, true);
                telemetryRecord.averageGeneration = agent.Generation;
                telemetryRecord.highestGeneration = agent.Generation;
            }
            if (countAsBirth) telemetryRecord.births++;
        }

        public void DeregisterAgent(SeekFood agent, AgentDeathCause deathCause)
        {
            if (agent == null || !activeAgents.Remove(agent) || isShuttingDown)
            {
                return;
            }

            agentGridStale = true;
            AnimalDied?.Invoke(agent, deathCause);

            string speciesName = agent.speciesName;
            if (speciesPopulation.ContainsKey(speciesName))
            {
                speciesPopulation[speciesName]--;
                TotalPopulation = Mathf.Max(0, TotalPopulation - 1);
                SpeciesTelemetryRecord record = GetOrCreateTelemetry(speciesName);
                record.deaths++;
                if (WorldDay.Current.IsNight) DeathsAtNight++;
                if (deathCause == AgentDeathCause.Starvation) record.starvationDeaths++;
                if (deathCause == AgentDeathCause.Predation) record.predationDeaths++;
                if (deathCause == AgentDeathCause.OldAge) record.oldAgeDeaths++;
                if (deathCause == AgentDeathCause.ColdExposure) record.coldExposureDeaths++;
                if (deathCause == AgentDeathCause.HeatExposure) record.heatExposureDeaths++;
                if (deathCause == AgentDeathCause.Venom) record.venomDeaths++;
                if (deathCause == AgentDeathCause.Thirst) record.thirstDeaths++;
                if (deathCause == AgentDeathCause.Fire) record.fireDeaths++;

                if (speciesPopulation[speciesName] <= 0)
                {
                    speciesPopulation.Remove(speciesName);
                    bool livesOffscreen = OffscreenPopulation != null && OffscreenPopulation.CountOffscreen(speciesName) > 0;
                    if (!livesOffscreen)
                    {
                        speciesColors.Remove(speciesName);
                        MarkExtinct(record);
                    }
                }
            }
        }

        // Called when a species' last off-screen animals die out while none of it is on screen.
        public void RecordOffscreenExtinction(string speciesName)
        {
            if (speciesPopulation.ContainsKey(speciesName) || !telemetry.TryGetValue(speciesName, out SpeciesTelemetryRecord record))
            {
                return;
            }

            speciesColors.Remove(speciesName);
            MarkExtinct(record);
        }

        void MarkExtinct(SpeciesTelemetryRecord record)
        {
            if (record.extinctionTime >= 0f) return;

            record.extinctionTime = Time.time;
            Debug.Log($"Extinction: species {record.speciesName} died out at {Time.time:F0} simulated seconds.");
        }

        public void UnregisterAgentWithoutDeath(SeekFood agent)
        {
            if (agent == null || !activeAgents.Remove(agent)) return;

            agentGridStale = true;
            AnimalLeft?.Invoke(agent);

            string speciesName = agent.speciesName;
            if (speciesPopulation.TryGetValue(speciesName, out int population))
            {
                population--;
                TotalPopulation = Mathf.Max(0, TotalPopulation - 1);
                if (population > 0)
                {
                    speciesPopulation[speciesName] = population;
                }
                else
                {
                    speciesPopulation.Remove(speciesName);
                }
            }
        }

        public void RecordConsumption(SeekFood agent, FoodType foodType, float rawEnergy, float digestibleEnergy)
        {
            if (agent == null)
            {
                return;
            }

            SpeciesTelemetryRecord record = GetOrCreateTelemetry(agent.speciesName);
            if (foodType == FoodType.Plant)
            {
                record.plantMeals++;
                record.rawPlantEnergyConsumed += rawEnergy;
                record.digestiblePlantEnergyGained += digestibleEnergy;
            }
            else
            {
                record.meatMeals++;
                record.rawMeatEnergyConsumed += rawEnergy;
                record.digestibleMeatEnergyGained += digestibleEnergy;
            }
        }

        // sexual is true for a child of two parents, counted once, for the parent it was born beside.
        public void RecordBreedingWait(SeekFood agent, bool entered, float seconds)
        {
            if (agent == null || !activeAgents.Contains(agent) || seconds <= 0f) return;
            SpeciesTelemetryRecord record = GetOrCreateTelemetry(agent.speciesName);
            if (entered) { BreedingWaitEpisodes++; record.breedingWaitEpisodes++; }
            BreedingWaitSeconds += seconds;
            record.breedingWaitSeconds += seconds;
        }

        // hybrid: the parents were more than half the species threshold apart; crossSpecies: the second parent was of
        // another species (item 63). Both are counted under the first parent's species.
        public void RecordReproduction(SeekFood parent, bool offspringMutated, bool sexual = false, bool hybrid = false,
                                       bool crossSpecies = false)
        {
            if (parent == null)
            {
                return;
            }

            pendingBirths++;
            SpeciesTelemetryRecord record = GetOrCreateTelemetry(parent.speciesName);
            record.reproductionEvents++;
            if (offspringMutated)
            {
                record.mutatedOffspring++;
            }

            if (sexual)
            {
                record.sexualOffspring++;
            }

            if (hybrid) record.hybridOffspring++;
            if (crossSpecies) record.crossSpeciesOffspring++;
        }

        public void RecordKill(SeekFood predator)
        {
            if (predator != null)
            {
                GetOrCreateTelemetry(predator.speciesName).successfulKills++;
            }
        }

        public void RecordThreatResponse(SeekFood agent, bool foughtBack)
        {
            if (agent == null)
            {
                return;
            }

            SpeciesTelemetryRecord record = GetOrCreateTelemetry(agent.speciesName);
            if (foughtBack)
            {
                record.fightResponses++;
            }
            else
            {
                record.fleeResponses++;
            }
        }

        SpeciesTelemetryRecord GetOrCreateTelemetry(string speciesName)
        {
            if (!telemetry.TryGetValue(speciesName, out SpeciesTelemetryRecord record))
            {
                record = new SpeciesTelemetryRecord
                {
                    speciesName = speciesName,
                    originTime = Time.time,
                    color = speciesColors.TryGetValue(speciesName, out Color color) ? color : Color.white
                };
                telemetry.Add(speciesName, record);
            }

            return record;
        }

        // Splits species whose members have drifted into genetically separate groups, then refreshes every
        // species' average traits.
        void RunSpeciesCensus()
        {
            Dictionary<string, List<SeekFood>> membersBySpecies = new Dictionary<string, List<SeekFood>>();
            foreach (SeekFood agent in activeAgents)
            {
                if (agent == null || !agent.IsAlive || agent.Genome == null || !agent.Genome.IsValid)
                {
                    continue;
                }

                if (!membersBySpecies.TryGetValue(agent.speciesName, out List<SeekFood> members))
                {
                    members = new List<SeekFood>();
                    membersBySpecies.Add(agent.speciesName, members);
                }

                members.Add(agent);
            }

            foreach (KeyValuePair<string, List<SeekFood>> species in membersBySpecies)
            {
                SplitSeparatedGroups(species.Key, species.Value);
            }
            splitTracker.EndCensus();
            MergeReconvergedSpecies();

            RefreshAverageTraits();
        }

        // A group splits off when none of its members is within the speciation threshold of anyone outside
        // it, and it has been found apart at Split Persistence Censuses in a row (item 64). The largest group keeps
        // the species name; each other large-enough group becomes a daughter species. Smaller groups stay put until
        // they grow.
        void SplitSeparatedGroups(string speciesName, List<SeekFood> members)
        {
            int minimumSize = Mathf.Max(1, minimumNewSpeciesSize);
            if (members.Count < minimumSize * 2)
            {
                return;
            }

            List<AnimalGenome> genomes = new List<AnimalGenome>(members.Count);
            foreach (SeekFood member in members)
            {
                genomes.Add(member.Genome);
            }

            List<List<int>> groups = AnimalGenome.GroupByDistance(genomes, speciationThreshold);
            for (int groupIndex = 1; groupIndex < groups.Count && groups[groupIndex].Count >= minimumSize; groupIndex++)
            {
                List<int> group = groups[groupIndex];
                List<SpeciesSplitTracker.Member> tracked = new List<SpeciesSplitTracker.Member>(group.Count);
                foreach (int memberIndex in group)
                {
                    SeekFood member = members[memberIndex];
                    tracked.Add(new SpeciesSplitTracker.Member(member.AnimalId, member.FirstParentId, member.SecondParentId));
                }
                if (splitTracker.Observe(tracked) < Mathf.Max(1, splitPersistenceCensuses)) continue;
                splitTracker.Forget(tracked);

                // Where the new species is, and what sets it furthest apart from the rest of its old species.
                List<AnimalGenome> daughterGenomes = new List<AnimalGenome>(group.Count);
                HashSet<int> inGroup = new HashSet<int>(group);
                Vector3 centre = Vector3.zero;
                foreach (int memberIndex in group)
                {
                    daughterGenomes.Add(genomes[memberIndex]);
                    centre += members[memberIndex].transform.position;
                }
                centre /= group.Count;
                List<AnimalGenome> restGenomes = new List<AnimalGenome>(members.Count - group.Count);
                for (int index = 0; index < members.Count; index++)
                {
                    if (!inGroup.Contains(index) && members[index].speciesName == speciesName) restGenomes.Add(genomes[index]);
                }
                string trait = AnimalGenome.MostDifferentTrait(daughterGenomes, restGenomes, out float traitShare);

                string daughterName = GetNextSpeciesName();
                Color parentColor = speciesColors.TryGetValue(speciesName, out Color color) ? color : members[0].speciesColor;
                List<Color> livingColors = new List<Color>(speciesColors.Count + 1) { parentColor };
                foreach (KeyValuePair<string, Color> entry in speciesColors)
                {
                    if (speciesPopulation.TryGetValue(entry.Key, out int count) && count > 0)
                    {
                        livingColors.Add(entry.Value);
                    }
                }
                Color daughterColor = GenerateDaughterColor(parentColor, livingColors);

                speciesColors[daughterName] = daughterColor;
                speciesPopulation[daughterName] = group.Count;
                speciesPopulation[speciesName] -= group.Count;
                SpeciesTelemetryRecord daughter = GetOrCreateTelemetry(daughterName);
                daughter.parentSpeciesName = speciesName;
                daughter.originPosition = centre;
                daughter.splitTrait = trait;
                SpeciesSplits++;
                RecordEvent("speciation", $"{daughterName} from {speciesName}: {group.Count} animals at x {centre.x:0} " +
                                          $"z {centre.z:0}, furthest apart in {trait} ({traitShare:P0} of the distance)");

                foreach (int memberIndex in group)
                {
                    members[memberIndex].AssignSpecies(daughterName, daughterColor);
                }

                Debug.Log($"Speciation: {daughterName} ({group.Count} animals) split from {speciesName} " +
                          $"at {Time.time:F0} simulated seconds.");
            }
        }

        // Two living species whose closest members have stayed well inside the speciation threshold, for as many
        // censuses as a split needs, are one species again (item 64): the smaller joins the larger. Without this a
        // species, once named, stayed apart for good.
        void MergeReconvergedSpecies()
        {
            if (mergeBelowThresholdShare <= 0f)
            {
                closeSpeciesStreaks.Clear();
                return;
            }

            Dictionary<string, List<SeekFood>> bySpecies = new Dictionary<string, List<SeekFood>>();
            foreach (SeekFood agent in activeAgents)
            {
                if (agent == null || !agent.IsAlive || agent.Genome == null || !agent.Genome.IsValid) continue;
                if (!bySpecies.TryGetValue(agent.speciesName, out List<SeekFood> members))
                    bySpecies[agent.speciesName] = members = new List<SeekFood>();
                members.Add(agent);
            }

            HashSet<(string, string)> closeNow = new HashSet<(string, string)>();
            if (bySpecies.Count > 1)
            {
                List<string> names = new List<string>(bySpecies.Keys);
                names.Sort(System.StringComparer.Ordinal);
                Dictionary<string, List<AnimalGenome>> genomesOf = new Dictionary<string, List<AnimalGenome>>();
                foreach (string name in names)
                {
                    List<AnimalGenome> list = new List<AnimalGenome>();
                    foreach (SeekFood member in bySpecies[name]) list.Add(member.Genome);
                    genomesOf[name] = list;
                }

                float mergeBelow = mergeBelowThresholdShare * speciationThreshold;
                for (int i = 0; i < names.Count; i++)
                {
                    for (int j = i + 1; j < names.Count; j++)
                    {
                        if (AnimalGenome.ClosestDistance(genomesOf[names[i]], genomesOf[names[j]], mergeBelow) < mergeBelow)
                            closeNow.Add((names[i], names[j]));
                    }
                }
            }

            List<(string, string)> stale = new List<(string, string)>();
            foreach ((string, string) pair in closeSpeciesStreaks.Keys)
            {
                if (!closeNow.Contains(pair)) stale.Add(pair);
            }
            foreach ((string, string) pair in stale) closeSpeciesStreaks.Remove(pair);

            foreach ((string, string) pair in closeNow)
            {
                closeSpeciesStreaks.TryGetValue(pair, out int streak);
                closeSpeciesStreaks[pair] = ++streak;
                if (streak < Mathf.Max(1, splitPersistenceCensuses)) continue;
                // One of them may have merged into another species earlier in this census.
                if (!bySpecies.TryGetValue(pair.Item1, out List<SeekFood> first) || first.Count == 0 ||
                    !bySpecies.TryGetValue(pair.Item2, out List<SeekFood> second) || second.Count == 0) continue;

                // The larger species keeps its name; of two the same size, the older one.
                bool firstKeeps = first.Count != second.Count
                    ? first.Count > second.Count
                    : GetOrCreateTelemetry(pair.Item1).originTime <= GetOrCreateTelemetry(pair.Item2).originTime;
                string kept = firstKeeps ? pair.Item1 : pair.Item2, absorbed = firstKeeps ? pair.Item2 : pair.Item1;
                List<SeekFood> joining = firstKeeps ? second : first;
                Color keptColor = speciesColors.TryGetValue(kept, out Color color) ? color : bySpecies[kept][0].speciesColor;
                foreach (SeekFood member in joining) member.AssignSpecies(kept, keptColor);
                speciesPopulation[kept] = (speciesPopulation.TryGetValue(kept, out int keptCount) ? keptCount : 0) + joining.Count;
                speciesPopulation.Remove(absorbed);
                speciesColors.Remove(absorbed);
                SpeciesTelemetryRecord record = GetOrCreateTelemetry(absorbed);
                record.mergedInto = kept;
                if (record.extinctionTime < 0f) record.extinctionTime = Time.time;
                bySpecies[kept].AddRange(joining);
                bySpecies[absorbed] = new List<SeekFood>();
                SpeciesMerges++;
                RecordEvent("species merge", $"{absorbed} ({joining.Count} animals) back into {kept}: their closest " +
                                             $"members stayed within {mergeBelowThresholdShare:P0} of the threshold");
            }

            foreach ((string, string) pair in closeNow)
            {
                if (closeSpeciesStreaks.TryGetValue(pair, out int streak) && streak >= Mathf.Max(1, splitPersistenceCensuses))
                    closeSpeciesStreaks.Remove(pair);
            }
        }

        void RefreshAverageTraits()
        {
            Dictionary<string, int> sampleCounts = new Dictionary<string, int>();
            long generationTotal = 0;
            int livingCount = 0;
            int highestGeneration = 0;
            foreach (SeekFood agent in activeAgents)
            {
                if (agent == null || !agent.IsAlive)
                {
                    continue;
                }

                sampleCounts.TryGetValue(agent.speciesName, out int count);
                count++;
                sampleCounts[agent.speciesName] = count;
                SpeciesTelemetryRecord record = GetOrCreateTelemetry(agent.speciesName);
                BlendTraits(record, agent, 1f / count);
                WidenTraitRanges(record, agent, count == 1);
                record.averageGeneration = Mathf.Lerp(record.averageGeneration, agent.Generation, 1f / count);
                record.highestGeneration = count == 1
                    ? agent.Generation : Mathf.Max(record.highestGeneration, agent.Generation);

                generationTotal += agent.Generation;
                livingCount++;
                highestGeneration = Mathf.Max(highestGeneration, agent.Generation);
            }

            AverageGeneration = livingCount > 0 ? (float)generationTotal / livingCount : 0f;
            HighestGeneration = highestGeneration;
        }

        // Variation among members shows evolution long before the averages move or a species splits.
        static void WidenTraitRanges(SpeciesTelemetryRecord record, SeekFood agent, bool isFirstMember)
        {
            if (isFirstMember)
            {
                record.dietRange = new Vector2(agent.dietAffinity, agent.dietAffinity);
                record.bodyBulkRange = new Vector2(agent.bodyBulk, agent.bodyBulk);
                record.bodyHeightRange = new Vector2(agent.bodyHeight, agent.bodyHeight);
                return;
            }

            record.dietRange = Widen(record.dietRange, agent.dietAffinity);
            record.bodyBulkRange = Widen(record.bodyBulkRange, agent.bodyBulk);
            record.bodyHeightRange = Widen(record.bodyHeightRange, agent.bodyHeight);
        }

        static Vector2 Widen(Vector2 range, float value)
        {
            return new Vector2(Mathf.Min(range.x, value), Mathf.Max(range.y, value));
        }

        // Moves the record's traits towards the agent's. A weight of 1 copies the agent, and blending the
        // n-th agent with weight 1/n leaves the record at the average of all n.
        static void BlendTraits(SpeciesTelemetryRecord record, SeekFood agent, float weight)
        {
            record.dietAffinity = Mathf.Lerp(record.dietAffinity, agent.dietAffinity, weight);
            record.dietClassification = SeekFood.ClassifyDiet(record.dietAffinity);
            record.strength = Mathf.Lerp(record.strength, agent.strength, weight);
            record.bodyBulk = Mathf.Lerp(record.bodyBulk, agent.bodyBulk, weight);
            record.bodyHeight = Mathf.Lerp(record.bodyHeight, agent.bodyHeight, weight);
            record.bodyMassFactor = Mathf.Lerp(record.bodyMassFactor, agent.BodyMassFactor, weight);
            record.feedingReach = Mathf.Lerp(record.feedingReach, agent.FeedingReach, weight);
            record.maxStamina = Mathf.Lerp(record.maxStamina, agent.maxStamina, weight);
            record.maturityTime = Mathf.Lerp(record.maturityTime, agent.maturityTime, weight);
            record.maxLifespan = Mathf.Lerp(record.maxLifespan, agent.maxLifespan, weight);
            record.sexualDrive = Mathf.Lerp(record.sexualDrive, agent.sexualDrive, weight);
            record.breedingThreshold = Mathf.Lerp(record.breedingThreshold, agent.reproductionThreshold, weight);
            record.mutationRate = Mathf.Lerp(record.mutationRate, agent.mutationRate, weight);
            record.litterSize = Mathf.Lerp(record.litterSize, agent.litterSize, weight);
            record.boldness = Mathf.Lerp(record.boldness, agent.boldness, weight);
            record.harmfulMutations = Mathf.Lerp(record.harmfulMutations, agent.HarmfulMutations, weight);
            if (record.perkShares == null || record.perkShares.Length != AnimalGenome.PerkCount)
            {
                record.perkShares = new float[AnimalGenome.PerkCount];
            }

            for (int perk = 0; perk < record.perkShares.Length; perk++)
            {
                record.perkShares[perk] = Mathf.Lerp(record.perkShares[perk],
                                                     agent.HasPerk((AnimalPerk)perk) ? 1f : 0f, weight);
            }
            if (agent.ThermalResponse != null)
            {
                record.preferredTemperature = Mathf.Lerp(record.preferredTemperature,
                                                         agent.ThermalResponse.preferredTemperature, weight);
                record.coldTolerance = Mathf.Lerp(record.coldTolerance, agent.ThermalResponse.coldTolerance, weight);
                record.heatTolerance = Mathf.Lerp(record.heatTolerance, agent.ThermalResponse.heatTolerance, weight);
                record.torpor = Mathf.Lerp(record.torpor, agent.ThermalResponse.torpor, weight);
            }
        }

        [ContextMenu("Log Telemetry Snapshot")]
        public void LogTelemetrySnapshot()
        {
            StringBuilder builder = new StringBuilder("Ecosystem telemetry");
            SeasonClock seasons = SeasonClock.Active;
            if (SeasonClock.IsRunning)
            {
                builder.Append($" ({seasons.SeasonName}, year {seasons.Year}, " +
                               $"{100f * seasons.YearProgress:0}% through the year)");
            }
            foreach (SpeciesTelemetryRecord record in telemetry.Values)
            {
                speciesPopulation.TryGetValue(record.speciesName, out int living);
                string lineage = string.IsNullOrEmpty(record.parentSpeciesName)
                    ? "founder"
                    : $"from {record.parentSpeciesName}";
                string lifetime = record.extinctionTime >= 0f
                    ? $"{record.originTime:F0}-{record.extinctionTime:F0}s, extinct"
                    : $"since {record.originTime:F0}s";
                builder.Append($"\n{record.speciesName} [{lineage}, {lifetime}] ");
                builder.Append($"({record.dietClassification}, {record.dietAffinity:F2}, ");
                builder.Append($"strength={record.strength:F1}, bulk={record.bodyBulk:F2}, ");
                builder.Append($"height={record.bodyHeight:F2}, mass={record.bodyMassFactor:F2}, ");
                builder.Append($"reach={record.feedingReach:F1}, stamina={record.maxStamina:F1}, ");
                builder.Append($"maturity={record.maturityTime:F1}s, lifespan={record.maxLifespan:F1}s): ");
                builder.Append($"preferredC={record.preferredTemperature:F1}, coldTolerance={record.coldTolerance:F1}, ");
                builder.Append($"heatTolerance={record.heatTolerance:F1}, sexualDrive={record.sexualDrive:F2}, ");
                builder.Append($"breedingThreshold={record.breedingThreshold:F2}, torpor={record.torpor:F2}, ");
                builder.Append($"mutationRate={record.mutationRate:F2}, harmfulMutations={record.harmfulMutations:F1}, ");
                builder.Append($"perks=[{AnimalPerks.DescribeShares(record.perkShares)}], ");
                builder.Append($"living={living}, births={record.births}, deaths={record.deaths}, ");
                builder.Append($"oldAge={record.oldAgeDeaths}, ");
                builder.Append($"coldExposure={record.coldExposureDeaths}, heatExposure={record.heatExposureDeaths}, ");
                builder.Append($"venom={record.venomDeaths}, thirst={record.thirstDeaths}, fire={record.fireDeaths}, ");
                builder.Append($"fight={record.fightResponses}, flee={record.fleeResponses}, ");
                builder.Append($"offspring={record.reproductionEvents} ({record.sexualOffspring} with two parents), ");
                builder.Append($"plants={record.plantMeals} ");
                builder.Append($"({record.digestiblePlantEnergyGained:F1} energy), meat={record.meatMeals} ");
                builder.Append($"({record.digestibleMeatEnergyGained:F1} energy), kills={record.successfulKills}");
            }

            Debug.Log(builder.ToString());
        }
    }
}
