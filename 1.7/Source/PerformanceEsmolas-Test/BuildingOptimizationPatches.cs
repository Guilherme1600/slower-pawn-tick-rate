using HarmonyLib;
using RimWorld;
using System.Reflection;
using System.Runtime.CompilerServices;
using Verse;

namespace PerformanceEsmolas
{
    // ==========================================
    // BIOFERRITE HARVESTER 250-TICK CACHE & PATCHES
    // ==========================================
    public static class BioferriteHarvesterWorkingCache
    {
        private class HarvesterCacheEntry
        {
            public int lastUpdateTick = -99999;
            public float cachedRate;
        }

        private static readonly ConditionalWeakTable<Building_BioferriteHarvester, HarvesterCacheEntry> cache
            = new ConditionalWeakTable<Building_BioferriteHarvester, HarvesterCacheEntry>();

        /// <summary>
        /// Gets 250-tick staggered cached BioferritePerDay rate float.
        /// Re-evaluates on harvester.IsHashIntervalTick(250) to stagger calculations across harvesters.
        /// </summary>
        public static float GetBioferritePerDay(Building_BioferriteHarvester harvester)
        {
            if (!harvester.Power.PowerOn)
            {
                return 0f;
            }

            HarvesterCacheEntry entry = cache.GetOrCreateValue(harvester);

            if (entry.lastUpdateTick < 0 || harvester.IsHashIntervalTick(250))
            {
                entry.lastUpdateTick = Find.TickManager.TicksGame;
                entry.cachedRate = EvaluateBioferritePerDay(harvester);
            }

            return entry.cachedRate;
        }

        public static bool FastIsWorking(Building_BioferriteHarvester harvester)
        {
            return GetBioferritePerDay(harvester) != 0f;
        }

        private static float EvaluateBioferritePerDay(Building_BioferriteHarvester harvester)
        {
            var platforms = harvester.Platforms;
            if (platforms == null) return 0f;

            float total = 0f;
            for (int i = 0; i < platforms.Count; i++)
            {
                Building_HoldingPlatform platform = platforms[i] as Building_HoldingPlatform;
                if (platform != null && platform.Occupied)
                {
                    total += CompProducesBioferrite.BioferritePerDay(platform.HeldPawn);
                }
            }
            return total;
        }
    }

    /// <summary>
    /// Fast IsWorking() patch for Bioferrite Harvester.
    /// Uses 250-tick staggered cached rate, bypassing vanilla BioferritePerDay getter loop on 99.6% of ticks.
    /// </summary>
    [HarmonyPatch(typeof(Building_BioferriteHarvester), nameof(Building_BioferriteHarvester.IsWorking))]
    public static class BioferriteHarvester_IsWorking_Optimization_Patch
    {
        [HarmonyPrefix]
        public static bool Prefix(Building_BioferriteHarvester __instance, ref bool __result)
        {
            if (!PerformanceEsmolasMod.settings.enableBuildingOptimization)
            {
                return true;
            }

            __result = BioferriteHarvesterWorkingCache.FastIsWorking(__instance);
            return false; // Return 250-tick staggered cached boolean result immediately
        }
    }

    /// <summary>
    /// Optimizes BioferriteHarvester.BioferritePerDay getter by using the 250-tick staggered cache.
    /// Used by Tick() resource accumulation (line 185) and GetInspectString().
    /// </summary>
    [HarmonyPatch]
    public static class BioferriteHarvester_BioferritePerDay_Optimization_Patch
    {
        [HarmonyTargetMethod]
        public static MethodBase TargetMethod() => AccessTools.PropertyGetter(typeof(Building_BioferriteHarvester), "BioferritePerDay");

        [HarmonyPrefix]
        public static bool Prefix(Building_BioferriteHarvester __instance, ref float __result)
        {
            if (!PerformanceEsmolasMod.settings.enableBuildingOptimization)
            {
                return true;
            }

            __result = BioferriteHarvesterWorkingCache.GetBioferritePerDay(__instance);
            return false; // Return 250-tick staggered cached float rate immediately
        }
    }

    // ==========================================
    // SLEEP ACCELERATOR 60HZ SMOOTH MOTE OPTIMIZATION PATCH
    // ==========================================
    public static class SleepAcceleratorOptimizationCache
    {
        private static readonly AccessTools.FieldRef<CompFacilityInUse, bool> operatingAtHighPowerRef =
            AccessTools.FieldRefAccess<CompFacilityInUse, bool>("operatingAtHighPower");

        private static readonly AccessTools.FieldRef<CompFacilityInUse, Effecter> effecterInUseRef =
            AccessTools.FieldRefAccess<CompFacilityInUse, Effecter>("effecterInUse");

        private class SleepAcceleratorCacheEntry
        {
            public CompFacility facility;
            public Thing linkedBedInUse;
            public int lastCheckTick = -99999;
        }

        private static readonly ConditionalWeakTable<CompFacilityInUse, SleepAcceleratorCacheEntry> cache
            = new ConditionalWeakTable<CompFacilityInUse, SleepAcceleratorCacheEntry>();

        public static bool OptimizeCompTick(CompFacilityInUse comp)
        {
            if (comp.parent == null || comp.parent.def == null || comp.parent.def.defName != "SleepAccelerator")
            {
                return true; // Not a Sleep Accelerator, run vanilla
            }

            CompPowerTrader power = comp.PowerTrader;
            SleepAcceleratorCacheEntry entry = cache.GetOrCreateValue(comp);
            int currentTick = Find.TickManager.TicksGame;

            // Staggered update: Re-evaluate bed occupancy using IsHashIntervalTick(60) to spread out checks across frames
            if (entry.lastCheckTick < 0 || comp.parent.IsHashIntervalTick(60))
            {
                entry.lastCheckTick = currentTick;

                if (entry.facility == null) entry.facility = comp.parent.TryGetComp<CompFacility>();

                Thing foundBed = null;
                if (power != null && power.PowerOn && entry.facility != null && entry.facility.LinkedBuildings != null)
                {
                    var linked = entry.facility.LinkedBuildings;
                    for (int i = 0; i < linked.Count; i++)
                    {
                        if (linked[i] is Building_Bed bed && bed.AnyOccupants)
                        {
                            foundBed = bed;
                            break; // Early exit on first occupied bed
                        }
                    }
                }
                entry.linkedBedInUse = foundBed;

                // Update PowerOutput ONLY when power state actually changes
                bool inUse = entry.linkedBedInUse != null;
                operatingAtHighPowerRef(comp) = inUse;
                if (comp.Props.inUsePowerConsumption != null && power != null)
                {
                    float num = inUse ? comp.Props.inUsePowerConsumption.Value : power.Props.PowerConsumption;
                    if (power.PowerOutput != -num)
                    {
                        power.PowerOutput = -num;
                    }
                }
            }

            // EVERY SINGLE FRAME (60Hz): Tick visual effecters and particle motes for liquid-smooth 60 FPS animation!
            if (comp.Props.effectInUse != null)
            {
                ref Effecter effecterInUse = ref effecterInUseRef(comp);
                if (entry.linkedBedInUse != null)
                {
                    if (effecterInUse == null)
                    {
                        effecterInUse = comp.Props.effectInUse.Spawn();
                        effecterInUse.Trigger(comp.parent, entry.linkedBedInUse, -1);
                    }
                    effecterInUse.EffectTick(comp.parent, entry.linkedBedInUse);
                }
                else if (effecterInUse != null)
                {
                    effecterInUse.Cleanup();
                    effecterInUse = null;
                }
            }

            return false;
        }
    }

    /// <summary>
    /// Smooth 60Hz Sleep Accelerator optimization patch.
    /// Uses vanilla's comp.PowerTrader cached property, keeps particle motes ticking at 60 FPS,
    /// caches bed scans (0.25s) and prevents redundant 60Hz PowerOutput re-assignments.
    /// </summary>
    [HarmonyPatch(typeof(CompFacilityInUse), nameof(CompFacilityInUse.CompTick))]
    public static class SleepAccelerator_CompTick_Optimization_Patch
    {
        [HarmonyPrefix]
        public static bool Prefix(CompFacilityInUse __instance)
        {
            if (!PerformanceEsmolasMod.settings.enableBuildingOptimization)
            {
                return true;
            }

            return SleepAcceleratorOptimizationCache.OptimizeCompTick(__instance);
        }
    }
}
