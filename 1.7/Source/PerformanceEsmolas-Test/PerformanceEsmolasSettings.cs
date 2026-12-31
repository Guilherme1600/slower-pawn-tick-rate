using Verse;

namespace PerformanceEsmolas
{
    public class PerformanceEsmolasSettings : ModSettings
    {
        public bool enableMothballOptimization = true;
        public bool enableMeditationThrottle = true;
        public bool enableIdeoManagerThrottle = true;
        public bool enablePlantSwayOptimization = true;
        public bool enableStatCacheThrottle = false;
        public bool enableBuildingOptimization = true;
        public bool enableStaticContainerOptimization = true;
        
        public bool showExperimental = false;
        public bool debugMode = false;

        public override void ExposeData()
        {
            Scribe_Values.Look(ref enableMothballOptimization, "enableMothballOptimization", true);
            Scribe_Values.Look(ref enableMeditationThrottle, "enableMeditationThrottle", true);
            Scribe_Values.Look(ref enableIdeoManagerThrottle, "enableIdeoManagerThrottle", true);
            Scribe_Values.Look(ref enablePlantSwayOptimization, "enablePlantSwayOptimization", true);
            Scribe_Values.Look(ref enableStatCacheThrottle, "enableStatCacheThrottle", false);
            Scribe_Values.Look(ref enableBuildingOptimization, "enableBuildingOptimization", true);
            Scribe_Values.Look(ref enableStaticContainerOptimization, "enableStaticContainerOptimization", true);
            
            Scribe_Values.Look(ref showExperimental, "showExperimental", false);
            Scribe_Values.Look(ref debugMode, "debugMode", false);

            Scribe_Collections.Look(ref statThrottles, "statThrottles", LookMode.Value, LookMode.Value);
            if (statThrottles == null) statThrottles = new System.Collections.Generic.Dictionary<string, int>();

            if (statThrottles.Count == 0 && PerformanceEsmolasMod.defaultThrottles != null)
            {
                foreach (var kvp in PerformanceEsmolasMod.defaultThrottles)
                {
                    statThrottles[kvp.Key] = kvp.Value;
                }
            }

            base.ExposeData();
        }

        public System.Collections.Generic.Dictionary<string, int> statThrottles = new System.Collections.Generic.Dictionary<string, int>();
    }
}
