using HarmonyLib;
using Verse;

namespace SlowerPawnTickRate
{
    [HarmonyPatch(typeof(Thing), "get_UpdateRateTicks")]
    public static class UpdateRateTicks_ThingPatch
    {
        public static void Postfix(Thing __instance, ref int __result)
        {
            if (__instance is Pawn pawn)
            {
                return;
            }

            __result *= SlowerPawnTickRate.Settings.thingTickSlowdown;
        }
    }
}
