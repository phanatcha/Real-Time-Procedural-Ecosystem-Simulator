using Boreal.TerrainGeneration;
using UnityEngine;

namespace Boreal.World
{
    // The time of day the whole world shares, as WorldSeason shares the season. The Animals day clock publishes it;
    // without one it is always midday, so nothing changes for systems that read it.
    public static class WorldDay
    {
        public static DayState Current { get; set; } = DayCycle.Neutral;

        // Whether day and night are running. Without them nothing swings through the day: it is always midday, at the
        // day's average temperature.
        public static bool IsRunning { get; set; }

        // Whether the daily astronomical tide is running (item 77).
        public static bool TidesRunning { get; set; }

        // Extra sea-level shift in metres from a tsunami (item 77): negative while the sea draws back, positive at the crest.
        public static float SurgeOffset { get; set; }

        // Extra vertical reach of the wet shore on the sea coast, left behind as high water or a tsunami recedes.
        public static float WetShoreExtra { get; set; }

        // Total sea-level offset in metres relative to mean sea level; rivers and lakes ignore it.
        public static float SeaOffset => (IsRunning && TidesRunning ? Current.tide : 0f) + SurgeOffset;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Reset()
        {
            Current = DayCycle.Neutral;
            IsRunning = false;
            TidesRunning = false;
            SurgeOffset = 0f;
            WetShoreExtra = 0f;
        }
    }
}
