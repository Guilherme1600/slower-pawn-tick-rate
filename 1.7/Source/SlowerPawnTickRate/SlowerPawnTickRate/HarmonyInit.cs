using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace SlowerPawnTickRate
{
    [StaticConstructorOnStartup]
    internal static class HarmonyInit
    {
        public static bool OdysseyIsActive;

        public static void CheckCompatibleMods()
        {
            OdysseyIsActive = ModLister.HasActiveModWithName("RimWorld: Odyssey");
        }

        static HarmonyInit()
        {
            CheckCompatibleMods();

            var harmony = new Harmony("Arkymn.SlowerPawnTickRate");
            var settings = SlowerPawnTickRate.Settings;

            if (settings.applyToSlaves)
            {
                harmony.Patch(
                    original: AccessTools.PropertyGetter(typeof(Pawn), "UpdateRateTicks"),
                    postfix: new HarmonyMethod(typeof(UpdateRateTicks_SlavesPatch), nameof(UpdateRateTicks_SlavesPatch.Postfix))
                );
                if (settings.debugLog)
                    Log.Message("[SlowerPawnTickRate] Patched UpdateRateTicks for slaves.");
            }

            if (settings.applyToAnimals)
            {
                harmony.Patch(
                    original: AccessTools.PropertyGetter(typeof(Pawn), "UpdateRateTicks"),
                    postfix: new HarmonyMethod(typeof(UpdateRateTicks_AnimalsPatch), nameof(UpdateRateTicks_AnimalsPatch.Postfix))
                );
                if (settings.debugLog)
                    Log.Message("[SlowerPawnTickRate] Patched UpdateRateTicks for animals.");
            }

            if (settings.applyToAllPawns)
            {
                harmony.Patch(
                    original: AccessTools.PropertyGetter(typeof(Pawn), "UpdateRateTicks"),
                    postfix: new HarmonyMethod(typeof(UpdateRateTicks_AllPawnsPatch), nameof(UpdateRateTicks_AllPawnsPatch.Postfix))
                );
                if (settings.debugLog)
                    Log.Message("[SlowerPawnTickRate] Patched UpdateRateTicks for all pawns.");
            }

            if (settings.applyToThings)
            {
                harmony.Patch(
                    original: AccessTools.PropertyGetter(typeof(Thing), "UpdateRateTicks"),
                    postfix: new HarmonyMethod(typeof(UpdateRateTicks_ThingPatch), nameof(UpdateRateTicks_ThingPatch.Postfix))
                );
                if (settings.debugLog)
                    Log.Message("[SlowerPawnTickRate] Patched UpdateRateTicks for things.");
            }

            if (settings.applyToWorldObjects)
            {
                harmony.Patch(
                    original: AccessTools.PropertyGetter(typeof(WorldObject), "UpdateRateTicks"),
                    postfix: new HarmonyMethod(typeof(UpdateRateTicks_WorldObjectPatch), nameof(UpdateRateTicks_WorldObjectPatch.Postfix))
                );
                if (settings.debugLog)
                    Log.Message("[SlowerPawnTickRate] Patched UpdateRateTicks for world objects.");
            }

            if (settings.applyToSlaves || settings.applyToAnimals || settings.applyToAllPawns || settings.applyToThings || settings.applyToWorldObjects)
            {
                harmony.Patch(
                    original: AccessTools.PropertyGetter(typeof(Thing), "MaxTickIntervalRate"),
                    postfix: new HarmonyMethod(typeof(MaxTickIntervalRate_ThingPatch), nameof(MaxTickIntervalRate_ThingPatch.Postfix))
                );
                if (settings.debugLog)
                    Log.Message("[SlowerPawnTickRate] Patched MaxTickIntervalRate for things.");

                // Keep Mining Fix active always (implied by user request) if any slow down logic is active
                // Patch ResetTicksToPickHit
                harmony.Patch(
                    original: AccessTools.Method(typeof(JobDriver_Mine), "ResetTicksToPickHit"),
                    prefix: new HarmonyMethod(typeof(JobDriver_Mine_ResetTicksToPickHit_Patch), nameof(JobDriver_Mine_ResetTicksToPickHit_Patch.Prefix)),
                    postfix: new HarmonyMethod(typeof(JobDriver_Mine_ResetTicksToPickHit_Patch), nameof(JobDriver_Mine_ResetTicksToPickHit_Patch.Postfix))
                );

                // Patch DoDamage
                harmony.Patch(
                    original: AccessTools.Method(typeof(JobDriver_Mine), "DoDamage"),
                    prefix: new HarmonyMethod(typeof(JobDriver_Mine_DoDamage_Patch), nameof(JobDriver_Mine_DoDamage_Patch.Prefix))
                );

                if (settings.debugLog)
                    Log.Message("[SlowerPawnTickRate] Patched JobDriver_Mine (Mining Speed Fix).");

                // // Patch JobDriver_ClearSnowAndSand
                // JobDriver_ClearSnowAndSand_Patch.Patch(harmony);
                // if (settings.debugLog)
                //     Log.Message("[SlowerPawnTickRate] Patched JobDriver_ClearSnowAndSand (Clear Speed Fix).");
            }
        }
    }
}
