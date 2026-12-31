using HarmonyLib;
using RimWorld.Planet;
using Verse;

namespace SlowerPawnTickRate
{
    [HarmonyPatch(typeof(WorldObject), "get_UpdateRateTicks")]
    public static class UpdateRateTicks_WorldObjectPatch
    {
        public static void Postfix(ref int __result)
        {
            __result *= SlowerPawnTickRate.Settings.worldObjectTickSlowdown;
        }
    }
}
