using HarmonyLib;
using RimWorld;
using Verse;

namespace PerformanceEsmolas
{
    [HarmonyPatch(typeof(Ideo), nameof(Ideo.IdeoTick))]
    public static class IdeoManagerPatch
    {
        [HarmonyPrefix]
        public static bool Prefix(Ideo __instance)
        {
            if (!PerformanceEsmolasMod.settings.enableIdeoManagerThrottle)
            {
                return true;
            }

            if (Faction.OfPlayer.ideos.Has(__instance))
            {
                return true;
            }

            return __instance.GetHashCode() % 250 == Find.TickManager.TicksGame % 250;
        }
    }
}
