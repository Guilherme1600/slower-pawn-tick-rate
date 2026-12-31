using HarmonyLib;
using Verse;

namespace SlowerPawnTickRate
{
    [HarmonyPatch(typeof(Pawn), "UpdateRateTicks", MethodType.Getter)]
    public static class UpdateRateTicks_SlavesPatch
    {
        public static void Postfix(Pawn __instance, ref int __result)
        {
            if (__instance.IsSlave && !__instance.Drafted)
                __result *= SlowerPawnTickRate.Settings.slaveTickSlowdown;
        }
    }

    [HarmonyPatch(typeof(Pawn), "UpdateRateTicks", MethodType.Getter)]
    public static class UpdateRateTicks_AnimalsPatch
    {
        public static void Postfix(Pawn __instance, ref int __result)
        {
            if (__instance.RaceProps.Animal)
                __result *= SlowerPawnTickRate.Settings.animalTickSlowdown;
        }
    }

    [HarmonyPatch(typeof(Pawn), "UpdateRateTicks", MethodType.Getter)]
    public static class UpdateRateTicks_AllPawnsPatch
    {
        public static void Postfix(Pawn __instance, ref int __result)
        {
            if (!__instance.Drafted)
                __result *= SlowerPawnTickRate.Settings.pawnTickSlowdown;
        }
    }
}
