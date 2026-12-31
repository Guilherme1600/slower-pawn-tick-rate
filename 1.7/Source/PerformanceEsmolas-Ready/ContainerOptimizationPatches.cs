using HarmonyLib;
using RimWorld;
using Verse;

namespace PerformanceEsmolas
{
    // ==========================================
    // STATIC CONTAINER TICKER REMOVAL (OUTFIT STANDS & BOOKCASES)
    // ==========================================
    /// <summary>
    /// Prevents OutfitStands and Bookcases from registering into TickManager's tick lists when spawned.
    /// In vanilla RimWorld, TickManager hardcodes ALL IThingHolder buildings into tickListNormal (60Hz),
    /// forcing them to tick stored static items (apparel, weapons, books) every single frame.
    /// By preventing ticker registration at spawn time, Verse.Thing.DoTick remains COMPLETELY UNPATCHED.
    /// </summary>
    [HarmonyPatch(typeof(TickManager), nameof(TickManager.RegisterAllTickabilityFor))]
    public static class Container_RegisterAllTickability_Patch
    {
        [HarmonyPrefix]
        public static bool Prefix(Thing t)
        {
            if (!PerformanceEsmolasMod.settings.enableStaticContainerOptimization)
            {
                return true;
            }

            if (t is Building_OutfitStand || t is Building_Bookcase)
            {
                return false; // Prevent registering in tick lists on spawn
            }

            return true;
        }
    }

    [HarmonyPatch(typeof(TickManager), nameof(TickManager.DeRegisterAllTickabilityFor))]
    public static class Container_DeRegisterAllTickability_Patch
    {
        [HarmonyPrefix]
        public static bool Prefix(Thing t)
        {
            if (!PerformanceEsmolasMod.settings.enableStaticContainerOptimization)
            {
                return true;
            }

            if (t is Building_OutfitStand || t is Building_Bookcase)
            {
                return false; // Prevent deregistering from tick lists on despawn
            }

            return true;
        }
    }
}
