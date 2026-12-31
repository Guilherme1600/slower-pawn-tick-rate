using HarmonyLib;
using Verse;

namespace SlowerPawnTickRate
{
    [HarmonyPatch(typeof(Thing), "get_MaxTickIntervalRate")]
    public static class MaxTickIntervalRate_ThingPatch
    {
        public static void Postfix(Thing __instance, ref int __result)
        {
            __result = 60;
        }
    }
}
