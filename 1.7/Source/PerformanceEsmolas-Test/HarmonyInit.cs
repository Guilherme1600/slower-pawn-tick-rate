using System.Reflection;
using HarmonyLib;
using Verse;
using System;
using RimWorld;

namespace PerformanceEsmolas
{
    [StaticConstructorOnStartup]
    public static class HarmonyInit
    {
        private static Harmony harmonyInstance;

        static HarmonyInit()
        {
            harmonyInstance = new Harmony("Arkymn.PerformanceEsmolas");
            
            // Dynamic
            if (ModsConfig.IdeologyActive)
            {
                harmonyInstance.CreateClassProcessor(typeof(IdeoManagerPatch)).Patch();
                if (PerformanceEsmolasMod.settings.enableIdeoManagerThrottle)
                {
                    Log.Message("IdeoManagerThrottleInitialized".Translate());
                }
            }

            // Dynamic
            harmonyInstance.CreateClassProcessor(typeof(MothballOptimizationPatch)).Patch();
            if (PerformanceEsmolasMod.settings.enableMothballOptimization)
            {
                Log.Message("MothballOptimizationInitialized".Translate());
            }

            // Startup
            if (ModsConfig.RoyaltyActive && PerformanceEsmolasMod.settings.enableMeditationThrottle)
            {
                harmonyInstance.CreateClassProcessor(typeof(MeditationTickPerformancePatch)).Patch();
                harmonyInstance.CreateClassProcessor(typeof(MakeNewToilsPerformancePatch)).Patch();
                harmonyInstance.CreateClassProcessor(typeof(VanillaAnimaGrassProgressPatch)).Patch();
                harmonyInstance.CreateClassProcessor(typeof(MeditationStatPatches)).Patch();
                LongEventHandler.ExecuteWhenFinished(() => VleAnimaGrassProgressPatch.TryApply(harmonyInstance));
                Log.Message("MeditationThrottleInitialized".Translate());
            }

            // Startup
            if (PerformanceEsmolasMod.settings.enablePlantSwayOptimization)
            {
                harmonyInstance.CreateClassProcessor(typeof(GlobalTextureAtlasManager_BakeStaticAtlases_Patch)).Patch();
                Log.Message("PlantSwayOptimizationInitialized".Translate());
            }

            // Dynamic
            harmonyInstance.CreateClassProcessor(typeof(StatThrottlePatch)).Patch();
            if (PerformanceEsmolasMod.settings.enableStatCacheThrottle)
            {
                Log.Message("StatCacheThrottleInitialized".Translate());
            }

            // Dynamic
            if (ModsConfig.AnomalyActive)
            {
                harmonyInstance.CreateClassProcessor(typeof(BioferriteHarvester_IsWorking_Optimization_Patch)).Patch();
                harmonyInstance.CreateClassProcessor(typeof(BioferriteHarvester_BioferritePerDay_Optimization_Patch)).Patch();
            }
            if (ModsConfig.IdeologyActive)
            {
                harmonyInstance.CreateClassProcessor(typeof(SleepAccelerator_CompTick_Optimization_Patch)).Patch();
            }
            if (PerformanceEsmolasMod.settings.enableBuildingOptimization)
            {
                Log.Message("BuildingOptimizationInitialized".Translate());
            }

            // Dynamic
            harmonyInstance.CreateClassProcessor(typeof(Container_RegisterAllTickability_Patch)).Patch();
            harmonyInstance.CreateClassProcessor(typeof(Container_DeRegisterAllTickability_Patch)).Patch();
            if (PerformanceEsmolasMod.settings.enableStaticContainerOptimization)
            {
                Log.Message("StaticContainerOptimizationInitialized".Translate());
            }
        }
    }
}
