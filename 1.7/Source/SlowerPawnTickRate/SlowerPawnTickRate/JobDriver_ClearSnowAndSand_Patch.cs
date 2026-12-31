using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using RimWorld;
using Verse;
using Verse.AI;
using HarmonyLib;

namespace SlowerPawnTickRate
{
    public static class JobDriver_ClearSnowAndSand_Patch
    {
        public static void Patch(Harmony harmony)
        {
            // Search for the anonymous method in JobDriver_ClearSnowAndSand
            var nestedTypes = typeof(JobDriver_ClearSnowAndSand).GetNestedTypes(BindingFlags.NonPublic | BindingFlags.Instance);
            MethodInfo targetMethod = null;

            foreach (var type in nestedTypes)
            {
                if (!type.Name.Contains("<>")) continue;

                var methods = type.GetMethods(BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public);
                foreach (var method in methods)
                {
                    // Looking for the tickIntervalAction delegate: void <MakeNewToils>b__... (int delta)
                    if (method.Name.Contains("MakeNewToils") && method.ReturnType == typeof(void))
                    {
                        var parameters = method.GetParameters();
                        if (parameters.Length == 1 && parameters[0].ParameterType == typeof(int))
                        {
                            targetMethod = method;
                            break;
                        }
                    }
                }
                if (targetMethod != null) break;
            }

            if (targetMethod != null)
            {
                harmony.Patch(targetMethod, transpiler: new HarmonyMethod(typeof(JobDriver_ClearSnowAndSand_Patch), nameof(Transpiler)));
            }
            else
            {
                Log.Error("[SlowerPawnTickRate] Could not find anonymous method for JobDriver_ClearSnowAndSand patch!");
            }
        }

        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var matcher = new CodeMatcher(instructions);

            var workDoneField = AccessTools.Field(typeof(JobDriver_ClearSnowAndSand), "workDone");

            // Look for the sequence: ldfld workDone, ldloc.s (statValue), add
            // We want to insert 'ldarg.1 (delta), conv.r4, mul' before the 'add'.
            matcher.MatchForward(false,
                new CodeMatch(OpCodes.Ldfld, workDoneField),
                new CodeMatch(i => i.IsLdloc()),
                new CodeMatch(OpCodes.Add)
            );

            if (matcher.IsValid)
            {
                matcher.Advance(2); // Position at 'Add'
                matcher.InsertAndAdvance(
                    new CodeInstruction(OpCodes.Ldarg_1), // arg 1 is 'delta' for the anonymous method
                    new CodeInstruction(OpCodes.Conv_R4),
                    new CodeInstruction(OpCodes.Mul)
                );
            }
            else
            {
                Log.Error("[SlowerPawnTickRate] JobDriver_ClearSnowAndSand Transpiler failed to find match!");
            }

            return matcher.InstructionEnumeration();
        }
    }
}
