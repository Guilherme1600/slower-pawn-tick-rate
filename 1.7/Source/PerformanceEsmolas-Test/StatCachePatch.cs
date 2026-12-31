using System;
using System.Collections.Generic;
using System.Collections;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace PerformanceEsmolas
{
    [StaticConstructorOnStartup]
    public static class StatCacheabilityPatch
    {
        static StatCacheabilityPatch()
        {
            if (!PerformanceEsmolasMod.settings.enableStatCacheThrottle) return;
            
            foreach (var kvp in PerformanceEsmolasMod.settings.statThrottles)
            {
                StatDef stat = DefDatabase<StatDef>.GetNamedSilentFail(kvp.Key);
                if (stat != null && !stat.cacheable)
                {
                    stat.cacheable = true;
                    stat.Worker.SetCacheability(stat.immutable);
                }
            }

            StatThrottlePatch.RegisterThrottles();
        }        
    }

    public static class StatThrottlePatch
    {
        private static readonly int[] fastThrottleMap = new int[ushort.MaxValue + 1];

        public static void RegisterThrottles()
        {
            Action<string, int> tryRegisterThrottle = (defName, ticks) =>
            {
                StatDef stat = DefDatabase<StatDef>.GetNamedSilentFail(defName);
                if (stat != null)
                {
                    fastThrottleMap[stat.shortHash] = ticks; 
                }
            };

            foreach (var kvp in PerformanceEsmolasMod.settings.statThrottles)
            {
                tryRegisterThrottle(kvp.Key, kvp.Value);
            }
        }

        private static readonly AccessTools.FieldRef<StatWorker, StatDef> statFieldRef = AccessTools.FieldRefAccess<StatWorker, StatDef>("stat");

        [HarmonyPatch(typeof(StatWorker), nameof(StatWorker.GetValue), new Type[] { typeof(Thing), typeof(bool), typeof(int) })]
        public static void Prefix(StatWorker __instance, Thing thing, ref int cacheStaleAfterTicks)
        {
            if (!PerformanceEsmolasMod.settings.enableStatCacheThrottle) return;
            if (thing == null) return;

            StatDef stat = statFieldRef(__instance);
            if (stat == null || stat.immutable)
            {
                return;
            }

            int throttle = fastThrottleMap[stat.shortHash];
            
            if (throttle > 0 && cacheStaleAfterTicks < throttle)
            {
                cacheStaleAfterTicks = throttle;
            }
        }
    }



}
