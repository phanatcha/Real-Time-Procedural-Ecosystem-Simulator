using System.Collections.Generic;
using UnityEngine;

namespace Boreal.Animals
{
    // Part of SeekFood (see SeekFood.cs). Contagious illness (item 50): susceptible animals catch an illness from close
    // neighbours found through SpeciesManager's perception grid (item 37), stay ill for a fixed simulated duration (with
    // higher metabolic upkeep, slower movement and no breeding), then recover into temporary immunity. Transmission uses
    // a continuous-time Poisson hazard over simulated deltaTime so 1x and 50x fast-forward spread identically.
    public partial class SeekFood
    {
        [Header("Contagious Disease")]
        [Tooltip("Metres within which an infected neighbour can pass on its illness (item 50).")]
        [Min(0f)] public float diseaseContactRadius = 16f;
        [Tooltip("Transmission hazard per simulated second from a touching infected neighbour, tapering to half at the edge of the contact radius.")]
        [Min(0f)] public float diseaseTransmissionRate = 0.08f;
        [Tooltip("Simulated seconds an infected animal stays ill before recovering.")]
        [Min(1f)] public float diseaseDuration = 40f;
        [Tooltip("Simulated seconds a recovered animal stays immune to catching the illness again.")]
        [Min(0f)] public float diseaseImmunityDuration = 120f;
        [Tooltip("Upkeep energy multiplier while ill (1.35 adds 35% metabolic drain).")]
        [Min(1f)] public float diseaseEnergyMultiplier = 1.35f;
        [Tooltip("Movement speed multiplier while ill.")]
        [Range(0.1f, 1f)] public float diseaseSpeedMultiplier = 0.85f;

        private static int activeInfectedCount;
        private static readonly List<SeekFood> nearbyDiseaseBuffer = new List<SeekFood>();

        [System.NonSerialized] private float illnessRemaining;
        [System.NonSerialized] private float immunityRemaining;
        [System.NonSerialized] private bool countedAsInfected;

        public static int ActiveInfectedCount => activeInfectedCount;

        public bool IsInfected => illnessRemaining > 0f;
        public bool IsImmune => !IsInfected && immunityRemaining > 0f;
        public bool IsSusceptible => !IsInfected && !IsImmune;
        public float IllnessRemaining => Mathf.Max(0f, illnessRemaining);
        public float ImmunityRemaining => Mathf.Max(0f, immunityRemaining);
        public float DiseaseEnergyMultiplier => IsInfected ? Mathf.Max(1f, diseaseEnergyMultiplier) : 1f;
        public float DiseaseSpeedMultiplier => IsInfected ? Mathf.Clamp(diseaseSpeedMultiplier, 0.1f, 1f) : 1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetDiseaseStatics()
        {
            activeInfectedCount = 0;
            nearbyDiseaseBuffer.Clear();
        }

        // Exact memoryless probability 1 - exp(-hazard * deltaTime) so splitting simulated time into 1x or 50x steps
        // yields the same cumulative transmission probability.
        public static float InfectionChance(float hazardPerSecond, float deltaTime)
        {
            if (hazardPerSecond <= 0f || deltaTime <= 0f) return 0f;
            return 1f - Mathf.Exp(-hazardPerSecond * deltaTime);
        }

        // Infects this animal if it is susceptible (or unconditionally when force is true, as from a god-tool outbreak).
        public bool Infect(float customDuration = 0f, bool force = false)
        {
            if (isDying || (!force && !IsSusceptible))
            {
                return false;
            }

            float duration = customDuration > 0f ? customDuration : Mathf.Max(1f, diseaseDuration);
            illnessRemaining = duration;
            immunityRemaining = 0f;
            if (!countedAsInfected)
            {
                countedAsInfected = true;
                activeInfectedCount++;
            }

            if (seekingMate) StopMateSearch();
            if (currentState == State.Courting) EndCourtship();
            SpeciesManager.Instance?.NoteInfection();
            return true;
        }

        public void Cure(bool grantImmunity = true)
        {
            if (!IsInfected && !countedAsInfected) return;
            illnessRemaining = 0f;
            ClearDiseaseCount();
            if (grantImmunity)
            {
                immunityRemaining = Mathf.Max(immunityRemaining, Mathf.Max(0f, diseaseImmunityDuration));
            }
        }

        internal void ResetDiseaseForNewborn()
        {
            illnessRemaining = 0f;
            immunityRemaining = 0f;
            countedAsInfected = false;
        }

        void ClearDiseaseCount()
        {
            if (!countedAsInfected) return;
            countedAsInfected = false;
            activeInfectedCount = Mathf.Max(0, activeInfectedCount - 1);
        }

        public void TickDisease(float deltaTime)
        {
            if (deltaTime <= 0f || isDying) return;

            if (illnessRemaining > 0f)
            {
                illnessRemaining -= deltaTime;
                if (illnessRemaining <= 0f)
                {
                    illnessRemaining = 0f;
                    ClearDiseaseCount();
                    immunityRemaining = Mathf.Max(0f, diseaseImmunityDuration);
                }
                return;
            }

            if (immunityRemaining > 0f)
            {
                immunityRemaining = Mathf.Max(0f, immunityRemaining - deltaTime);
                return;
            }

            // Fast exit when no animal anywhere in the world is currently infected.
            if (activeInfectedCount <= 0 || diseaseContactRadius <= 0f || diseaseTransmissionRate <= 0f)
            {
                return;
            }

            SpeciesManager manager = SpeciesManager.Instance;
            if (manager == null) return;

            float hazard = MeasureNeighbourDiseaseHazard(manager);
            if (hazard > 0f && Random.value < InfectionChance(hazard, deltaTime))
            {
                Infect();
            }
        }

        public float MeasureNeighbourDiseaseHazard(SpeciesManager manager)
        {
            if (manager == null || diseaseContactRadius <= 0f || diseaseTransmissionRate <= 0f) return 0f;

            float radius = diseaseContactRadius;
            float radiusSq = radius * radius;
            manager.FindAgentsNear(transform.position, radius, nearbyDiseaseBuffer);
            float hazard = 0f;
            for (int i = 0; i < nearbyDiseaseBuffer.Count; i++)
            {
                SeekFood other = nearbyDiseaseBuffer[i];
                if (other == null || other == this || !other.IsAlive || !other.IsInfected) continue;
                float distSq = (transform.position - other.transform.position).sqrMagnitude;
                if (distSq > radiusSq) continue;
                float distance = Mathf.Sqrt(distSq);
                float proximity = 1f - 0.5f * (distance / radius);
                hazard += diseaseTransmissionRate * proximity;
            }
            return hazard;
        }
    }
}
