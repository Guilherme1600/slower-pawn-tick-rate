using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace PerformanceEsmolas
{
    public static class MeditationThrottleSettings
    {
        public const int FocusCacheStaleAfterTicks = 180;
        public const int FailOnCheckFrequency = 30;
        public const int MeditationTickFrequency = 100;
        public const int AnimaGrassTickFrequency = 120;
    }

    public static class AnimaGrassProgressUtility
    {
        private static readonly AccessTools.FieldRef<CompSpawnSubplant, int> meditationTicksToday =
            AccessTools.FieldRefAccess<CompSpawnSubplant, int>("meditationTicksToday");

        public static void AddProgressThrottled(CompSpawnSubplant comp, float progressPerTick, bool ignoreMultiplier)
        {
            comp.AddProgress(progressPerTick * MeditationThrottleSettings.AnimaGrassTickFrequency, ignoreMultiplier);
            if (ModsConfig.RoyaltyActive)
            {
                // AddProgress already counts one tick; account for the rest of the interval.
                meditationTicksToday(comp) += MeditationThrottleSettings.AnimaGrassTickFrequency - 1;
            }
        }
    }

    [HarmonyPatch]
    public static class VanillaAnimaGrassProgressPatch
    {
        [HarmonyTargetMethod]
        public static MethodBase TargetMethod()
        {
            MethodInfo currentVersionMethod = AccessTools.Method(typeof(JobDriver_Meditate), "<MakeNewToils>b__16_3");
            if (currentVersionMethod != null)
            {
                return currentVersionMethod;
            }

            // Compiler-generated lambda ordinals can change between RimWorld builds.
            // The meditation pre-tick callback is the largest parameterless void lambda in MakeNewToils.
            return AccessTools.GetDeclaredMethods(typeof(JobDriver_Meditate))
                .Where(method => method.Name.StartsWith("<MakeNewToils>b__", StringComparison.Ordinal) &&
                    method.ReturnType == typeof(void) && method.GetParameters().Length == 0)
                .OrderByDescending(method => method.GetMethodBody()?.GetILAsByteArray()?.Length ?? 0)
                .FirstOrDefault();
        }

        [HarmonyTranspiler]
        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator il)
        {
            var meditationTick = AccessTools.Method(typeof(JobDriver_Meditate), "MeditationTick");
            var pawnField = AccessTools.Field(typeof(JobDriver), nameof(JobDriver.pawn));
            var addProgress = AccessTools.Method(typeof(CompSpawnSubplant), nameof(CompSpawnSubplant.AddProgress), new[] { typeof(float), typeof(bool) });
            var addProgressThrottled = AccessTools.Method(typeof(AnimaGrassProgressUtility), nameof(AnimaGrassProgressUtility.AddProgressThrottled));
            var isHashIntervalTick = AccessTools.Method(typeof(Gen), nameof(Gen.IsHashIntervalTick), new[] { typeof(Thing), typeof(int) });
            var matcher = new CodeMatcher(instructions, il);

            matcher.MatchStartForward(new CodeMatch(code =>
                (code.opcode == OpCodes.Call || code.opcode == OpCodes.Callvirt) && Equals(code.operand, meditationTick)));
            bool foundMeditationTickCall = matcher.IsValid;

            matcher.Start().MatchStartForward(
                new CodeMatch(code => (code.opcode == OpCodes.Call || code.opcode == OpCodes.Callvirt) && Equals(code.operand, addProgress)));
            bool foundAddProgressCall = matcher.IsValid;

            // Do not throttle unless both the skip and compensation points were found.
            if (!foundMeditationTickCall || !foundAddProgressCall)
            {
                Log.Warning("VanillaAnimaGrassPatchFailed".Translate());
                return matcher.InstructionEnumeration();
            }

            var skipGrassScan = il.DefineLabel();
            matcher.End().AddLabels(new[] { skipGrassScan });

            matcher.Start().MatchEndForward(new CodeMatch(code =>
                (code.opcode == OpCodes.Call || code.opcode == OpCodes.Callvirt) && Equals(code.operand, meditationTick)));
            matcher.Advance(1).Insert(
                new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(OpCodes.Ldfld, pawnField),
                new CodeInstruction(OpCodes.Ldc_I4, MeditationThrottleSettings.AnimaGrassTickFrequency),
                new CodeInstruction(OpCodes.Call, isHashIntervalTick),
                new CodeInstruction(OpCodes.Brfalse, skipGrassScan)
            );

            matcher.Start().MatchEndForward(
                new CodeMatch(code => (code.opcode == OpCodes.Call || code.opcode == OpCodes.Callvirt) && Equals(code.operand, addProgress)));
            matcher.Set(OpCodes.Call, addProgressThrottled);

            return matcher.InstructionEnumeration();
        }
    }

    public static class VleAnimaGrassProgressPatch
    {
        private const string VlePatchTypeName = "VanillaExplorationExpanded.VanillaExplorationExpanded_JobDriver_Meditate_MeditationTick_Patch";
        private const string AncientAnimaTreeDefName = "VEE_Plant_TreeAnima_Ancient";
        private static ThingDef ancientAnimaTreeDef;

        public static void TryApply(Harmony harmony)
        {
            Type vlePatchType = AccessTools.TypeByName(VlePatchTypeName);
            MethodInfo originalAddGrass = vlePatchType == null ? null : AccessTools.Method(vlePatchType, "AddGrass");
            if (originalAddGrass == null)
            {
                return;
            }

            ancientAnimaTreeDef = DefDatabase<ThingDef>.GetNamedSilentFail(AncientAnimaTreeDefName);
            if (ancientAnimaTreeDef == null)
            {
                Log.Warning("VleAncientAnimaTreeDefMissing".Translate());
                return;
            }

            MethodInfo meditationTick = AccessTools.Method(typeof(JobDriver_Meditate), "MeditationTick");
            harmony.Unpatch(meditationTick, originalAddGrass);
            harmony.Patch(
                meditationTick,
                postfix: new HarmonyMethod(typeof(VleAnimaGrassProgressPatch), nameof(AddGrassThrottled)));

        }

        public static void AddGrassThrottled(JobDriver_Meditate __instance)
        {
            Pawn pawn = __instance.pawn;
            if (!pawn.IsHashIntervalTick(MeditationThrottleSettings.AnimaGrassTickFrequency) ||
                !MeditationFocusDefOf.Natural.CanPawnUse(pawn))
            {
                return;
            }

            int num = GenRadial.NumCellsInRadius(MeditationUtility.FocusObjectSearchRadius);
            for (int i = 0; i < num; i++)
            {
                IntVec3 cell = pawn.Position + GenRadial.RadialPattern[i];
                if (!cell.InBounds(pawn.Map))
                {
                    continue;
                }

                Plant plant = cell.GetPlant(pawn.Map);
                if (plant != null && plant.def == ancientAnimaTreeDef)
                {
                    CompSpawnSubplant comp = plant.TryGetComp<CompSpawnSubplant>();
                    if (comp != null)
                    {
                        AnimaGrassProgressUtility.AddProgressThrottled(
                            comp,
                            JobDriver_Meditate.AnimaTreeSubplantProgressPerTick,
                            false);
                    }
                }
            }
        }
    }

    public static class MeditationFocusStrengthCache
    {
        private class ThingCache { public float value; public int tick; }
        
        private static readonly ConditionalWeakTable<Pawn, Dictionary<int, ThingCache>> cache = new ConditionalWeakTable<Pawn, Dictionary<int, ThingCache>>();

        public static bool TryGet(Pawn pawn, Thing thing, out float value)
        {
            if (cache.TryGetValue(pawn, out var dict) && dict.TryGetValue(thing.thingIDNumber, out var entry))
            {

                int jitter = thing.thingIDNumber % 20; 
                int staleThreshold = MeditationThrottleSettings.FocusCacheStaleAfterTicks + jitter;

                if (GenTicks.TicksGame - entry.tick < staleThreshold)
                {
                    value = entry.value;
                    return true;
                }
            }
            value = 0f;
            return false;
        }

        public static void Store(Pawn pawn, Thing thing, float value)
        {
            if (!cache.TryGetValue(pawn, out var dict))
            {
                dict = new Dictionary<int, ThingCache>();
                cache.Add(pawn, dict);
            }
            
            if (dict.TryGetValue(thing.thingIDNumber, out var entry))
            {
                entry.value = value;
                entry.tick = GenTicks.TicksGame;
            }
            else
            {
                dict[thing.thingIDNumber] = new ThingCache { value = value, tick = GenTicks.TicksGame };
            }
        }
    }

    [HarmonyPatch(typeof(JobDriver_Meditate), "MeditationTick")]
    public static class MeditationTickPerformancePatch
    {
        public static void UnthrottledNotifyMeditated(Pawn pawn)
        {
            if (ModsConfig.RoyaltyActive && pawn.psychicEntropy != null)
            {
                pawn.psychicEntropy.Notify_Meditated();
            }
        }

        [HarmonyTranspiler]
        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator il)
        {
            var matcher = new CodeMatcher(instructions, il);
            var endLabel = il.DefineLabel();
            var pawnField = AccessTools.Field(typeof(JobDriver), nameof(JobDriver.pawn));

            matcher.End();
            matcher.AddLabels(new[] { endLabel });

            matcher.Start();
            matcher.Insert(
                new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(OpCodes.Ldfld, pawnField),
                new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(MeditationTickPerformancePatch), nameof(UnthrottledNotifyMeditated)))
            );

            matcher.Advance(3);
            matcher.Insert(
                new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(OpCodes.Ldfld, pawnField),
                new CodeInstruction(OpCodes.Ldc_I4, MeditationThrottleSettings.MeditationTickFrequency),
                new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(Gen), nameof(Gen.IsHashIntervalTick), new[] { typeof(Thing), typeof(int) })),
                new CodeInstruction(OpCodes.Brfalse, endLabel)
            );

            // skills.Learn(SkillDefOf.Intellectual, 0.018000001f, false, false);
            matcher.Start().MatchStartForward(
                new CodeMatch(OpCodes.Ldc_R4),
                new CodeMatch(OpCodes.Ldc_I4_0),
                new CodeMatch(OpCodes.Ldc_I4_0),
                new CodeMatch(i => i.opcode == OpCodes.Callvirt && ((MethodInfo)i.operand).Name == "Learn")
            );
            if (matcher.IsValid)
            {
                matcher.SetOperandAndAdvance(0.018000001f * MeditationThrottleSettings.MeditationTickFrequency);
            }
            else Log.Warning("MeditationSkillPatchFailed".Translate());

            // GainComfortFromCellIfPossible(1, false);
            matcher.Start().MatchStartForward(
                new CodeMatch(OpCodes.Ldc_I4_1),
                new CodeMatch(OpCodes.Ldc_I4_0),
                new CodeMatch(i => (i.opcode == OpCodes.Call || i.opcode == OpCodes.Callvirt) && ((MethodInfo)i.operand).Name == "GainComfortFromCellIfPossible")
            );
            if (matcher.IsValid)
            {
                matcher.SetInstruction(new CodeInstruction(OpCodes.Ldc_I4, MeditationThrottleSettings.MeditationTickFrequency));
            }
            else Log.Warning("MeditationComfortPatchFailed".Translate());

            // JoyTickCheckEnd(this.pawn, 1, JoyTickFullJoyAction.None, 1f, null);
            matcher.Start().MatchStartForward(
                new CodeMatch(OpCodes.Ldc_I4_1),
                new CodeMatch(OpCodes.Ldc_I4_2),
                new CodeMatch(OpCodes.Ldc_R4, 1f),
                new CodeMatch(OpCodes.Ldnull),
                new CodeMatch(i => (i.opcode == OpCodes.Call || i.opcode == OpCodes.Callvirt) && ((MethodInfo)i.operand).Name == "JoyTickCheckEnd")
            );

            if (matcher.IsValid)
            {
                matcher.SetInstruction(new CodeInstruction(OpCodes.Ldc_I4, MeditationThrottleSettings.MeditationTickFrequency));
            }
            else Log.Warning("MeditationJoyPatchFailed".Translate());

            // GainPsyfocus_NewTemp(1, this.Focus.Thing);
            matcher.Start().MatchStartForward(
                new CodeMatch(OpCodes.Ldc_I4_1),
                new CodeMatch(OpCodes.Ldarg_0),
                new CodeMatch(i => (i.opcode == OpCodes.Call || i.opcode == OpCodes.Callvirt) && ((MethodInfo)i.operand).Name == "get_Focus")
            );
            if (matcher.IsValid)
            {
                matcher.SetInstruction(new CodeInstruction(OpCodes.Ldc_I4, MeditationThrottleSettings.MeditationTickFrequency));
            }
            else Log.Warning("MeditationPsyfocusPatchFailed".Translate());

            // 7. Remove Notify_Meditated()
            matcher.Start().MatchStartForward(
                new CodeMatch(i => i.opcode == OpCodes.Callvirt && ((MethodInfo)i.operand).Name == "Notify_Meditated")
            );
            if (matcher.IsValid)
            {
                matcher.Advance(-3);
                matcher.RemoveInstructions(4);
            }
            else Log.Warning("MeditationNotifyCleanupFailed".Translate());

            return matcher.InstructionEnumeration();
        }
    }

    [HarmonyPatch(typeof(JobDriver_Meditate), "MakeNewToils", MethodType.Enumerator)]
    public static class MakeNewToilsPerformancePatch
    {
        public static Toil FailOnThrottled(this Toil toil, Func<bool> condition)
        {
            toil.AddEndCondition(() =>
            {
                if (toil.GetActor().IsHashIntervalTick(MeditationThrottleSettings.FailOnCheckFrequency))
                {
                    if (condition())
                    {
                        return JobCondition.Incompletable;
                    }
                }
                return JobCondition.Ongoing;
            });
            return toil;
        }

        [HarmonyTranspiler]
        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var failOnVanilla = AccessTools.GetDeclaredMethods(typeof(ToilFailConditions))
                .First(m => m.Name == "FailOn" && m.IsGenericMethodDefinition && m.GetParameters().Length == 2)
                .MakeGenericMethod(typeof(Toil));

            var failOnThrottled = AccessTools.Method(typeof(MakeNewToilsPerformancePatch), nameof(FailOnThrottled));

            var matcher = new CodeMatcher(instructions);

            while (matcher.MatchStartForward(new CodeMatch(OpCodes.Call, failOnVanilla)).IsValid)
            {
                matcher.SetOperandAndAdvance(failOnThrottled);
            }

            return matcher.InstructionEnumeration();
        }
    }

    [HarmonyPatch(typeof(StatExtension), nameof(StatExtension.GetStatValueForPawn))]
    public static class MeditationStatPatches
    {
        [HarmonyPrefix]
        public static bool Prefix(Thing thing, StatDef stat, Pawn pawn, ref float __result, ref bool __state)
        {
            if (stat == StatDefOf.MeditationFocusStrength && thing != null && pawn != null)
            {
                if (MeditationFocusStrengthCache.TryGet(pawn, thing, out float cachedVal))
                {
                    __result = cachedVal;
                    return false;
                }
                __state = true;
            }
            return true;
        }

        [HarmonyPostfix]
        public static void Postfix(Thing thing, Pawn pawn, float __result, bool __state)
        {
            if (__state)
            {
                MeditationFocusStrengthCache.Store(pawn, thing, __result);
            }
        }
    }
}
