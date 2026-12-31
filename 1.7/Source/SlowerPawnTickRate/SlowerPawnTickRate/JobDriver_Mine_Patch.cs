using System;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace SlowerPawnTickRate
{
    // Fixes the mining speed issues caused by throttled tick rates (e.g. 60 ticks/update).
    // 1. Preserves "lost time" (overflow) when resetting the counter.
    // 2. "Catch Up" mechanism: if the overflow is large enough for multiple hits, execute them immediately.

    public static class MinePatchHelper
    {
        public static bool IsRecursion = false;
    }

    [HarmonyPatch(typeof(JobDriver_Mine), "ResetTicksToPickHit")]
    public static class JobDriver_Mine_ResetTicksToPickHit_Patch
    {
        public static void Prefix(JobDriver_Mine __instance, out int __state)
        {
            __state = 0;

            var field = AccessTools.Field(typeof(JobDriver_Mine), "ticksToPickHit");
            if (field != null)
            {
                int currentTicks = (int)field.GetValue(__instance);
                if (currentTicks > -100 && currentTicks <= 0)
                {
                    __state = currentTicks;
                }
            }
        }

        public static void Postfix(JobDriver_Mine __instance, int __state)
        {
            if (__state < 0)
            {
                var field = AccessTools.Field(typeof(JobDriver_Mine), "ticksToPickHit");
                if (field != null)
                {
                    int newTicks = (int)field.GetValue(__instance);
                    if (newTicks + __state > -100) 
                    {
                         field.SetValue(__instance, newTicks + __state);
                    }
                }
            }
        }
    }

    [HarmonyPatch(typeof(JobDriver_Mine), "DoDamage")]
    public static class JobDriver_Mine_DoDamage_Patch
    {
        private static MethodInfo doDamageInfo = AccessTools.Method(typeof(JobDriver_Mine), "DoDamage");
        private static FieldInfo ticksField = AccessTools.Field(typeof(JobDriver_Mine), "ticksToPickHit");

        public static bool Prefix(JobDriver_Mine __instance, Thing target, Toil mine, Pawn actor)
        {
            // Prevent infinite recursion from own calls
            if (MinePatchHelper.IsRecursion) return true;

            if (ticksField == null || doDamageInfo == null) return true;

            int ticksToPickHit = (int)ticksField.GetValue(__instance);
            
            // Calculate Hit Cost (ticks per hit)
            // Duplicate the logic from ResetTicksToPickHit to find the cost
            float speed = actor.GetStatValue(StatDefOf.MiningSpeed, true, -1);
            if (speed < 0.6f && actor.Faction != Faction.OfPlayer) speed = 0.6f;
            int hitCost = (int)Math.Round(100f / speed);

            // Safety check to avoid division by zero
            if (hitCost <= 0) hitCost = 100;

            // Check how many EXTRA hits it can afford with the negative overflow
            // Example: Ticks -160, Cost 50.
            // -160 / 50 = -3 (integer division). So 3 extra hits.
            // Use -ticksToPickHit because it's negative.
            int extraHits = 0;
            if (ticksToPickHit < 0)
            {
                 extraHits = (-ticksToPickHit) / hitCost;
            }

            if (extraHits > 0)
            {
                MinePatchHelper.IsRecursion = true;
                try
                {
                    for (int i = 0; i < extraHits; i++)
                    {
                        if (target.Destroyed) break;
                        
                        doDamageInfo.Invoke(__instance, new object[] { target, mine, actor, target.Position });
                    }
                }
                finally
                {
                    MinePatchHelper.IsRecursion = false;
                }

                // Consume the ticks used
                // Example: used 3 hits * 50 = 150.
                // Ticks -160 + 150 = -10.
                // This leaves the remainder for the Postfix to handle.
                int ticksConsumed = extraHits * hitCost;
                ticksField.SetValue(__instance, ticksToPickHit + ticksConsumed);
            }

            if (target.Destroyed) return false;

            return true;
        }
    }
}
