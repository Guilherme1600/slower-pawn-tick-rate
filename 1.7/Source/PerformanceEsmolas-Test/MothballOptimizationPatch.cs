using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using System;
using System.Collections.Generic;
using Verse;

namespace PerformanceEsmolas
{
    [StaticConstructorOnStartup]
    public static class MothballCache
    {
        internal static readonly HashSet<HediffDef> AllowedDefs;

        static MothballCache()
        {
            AllowedDefs = PrepareAllowedDefs();
        }

        private static HashSet<HediffDef> PrepareAllowedDefs()
        {
            var hashSet = new HashSet<HediffDef>();
            foreach (var def in DefDatabase<HediffDef>.AllDefsListForReading)
            {
                if (def.lethalSeverity < 0f &&
                    !CausesBleeding(def) &&
                    !LosesSeverityPerDay(def) &&
                    (!HasLifeThreateningStage(def) || !HasBlockingCompProperties(def)))
                {
                    hashSet.Add(def);
                }
            }
            return hashSet;
        }

        private static bool HasBlockingCompProperties(HediffDef def)
        {
            if (def.minSeverity > 0f) return false;
           
            if (def.comps != null)
            {
                foreach (var props in def.comps)
                {
                    if (props.compClass != null && typeof(HediffComp_TendDuration).IsAssignableFrom(props.compClass))
                    {
                        if (props is HediffCompProperties_TendDuration tendProps && !tendProps.showTendQuality)
                            continue;
                       
                        return true;
                    }
                }
            }
            return false;
        }

        private static bool LosesSeverityPerDay(HediffDef def)
        {
            if (def.minSeverity > 0f) return false;

            if (def.comps != null)
            {
                foreach (var props in def.comps)
                {
                    if (props is HediffCompProperties_SeverityPerDay severityProps)
                    {
                        if (severityProps.severityPerDay <= -0.35f || severityProps.severityPerDayRange.max <= -0.35f)
                            return true;
                    }
                }
            }
            return false;
        }

        public static bool HasLifeThreateningStage(HediffDef def)
        {
            if (def.stages != null)
            {
                foreach (var stage in def.stages)
                {
                    if (stage.lifeThreatening)
                        return true;
                }
            }
            return false;
        }

        private static bool CausesBleeding(HediffDef def)
        {
            return def.injuryProps != null && def.injuryProps.bleedRate > 0.001f;
        }
    }

    [HarmonyPatch(typeof(WorldPawns), "DefPreventingMothball")]
    public static class MothballOptimizationPatch
    {
        [HarmonyPostfix]
        public static void Postfix(Pawn p, WorldPawns __instance, ref HediffDef __result)
        {
            if (!PerformanceEsmolasMod.settings.enableMothballOptimization || __result == null)
            {
                return;
            }

            var hediffs = p.health.hediffSet.hediffs;

            for (var i = 0; i < hediffs.Count; i++)
            {
                var hediff = hediffs[i];

                if (!hediff.def.AlwaysAllowMothball && !hediff.IsPermanent())
                {
                    if (!AllowMothball(hediff))
                    {
                        var situation = __instance.GetSituation(p);
                        if ((!(hediff is Hediff_MissingPart) || hediff.Bleeding) &&
                            (!hediff.def.allowMothballIfLowPriorityWorldPawn || !IsLowPriority(situation)))
                        {
                            __result = hediff.def;
                            return;
                        }
                    }
                }
            }

            __result = null;
        }

        private static bool IsLowPriority(WorldPawnSituation situation)
        {
            return situation == WorldPawnSituation.Free ||
                   situation == WorldPawnSituation.ForSaleBySettlement ||
                   situation == WorldPawnSituation.FactionLeader ||
                   situation == WorldPawnSituation.Kidnapped;
        }

        public static bool AllowMothball(Hediff hediff)
        {
            if (!hediff.Visible)
                return true;

            if (MothballCache.AllowedDefs.Contains(hediff.def))
            {
                if ((hediff.CurStage == null || !hediff.CurStage.lifeThreatening) &&
                    (hediff.SummaryHealthPercentImpact < 0.01f) &&
                    (!hediff.Bleeding))
                {
                    if (!HasBlockingComp(hediff) || !MothballCache.HasLifeThreateningStage(hediff.def))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool HasBlockingComp(Hediff hediff)
        {
            if (hediff.def.minSeverity > 0f) return false;

            if (hediff is HediffWithComps hediffWithComps && hediffWithComps.comps != null)
            {
                foreach (var comp in hediffWithComps.comps)
                {
                    if (comp is HediffComp_TendDuration)
                    {
                        if (comp.props is HediffCompProperties_TendDuration props && !props.showTendQuality)
                            continue;
                       
                        return true;
                    }
                }
            }
            return false;
        }

        public static void RevertMothballedPawns()
        {
            if (Current.ProgramState != ProgramState.Playing || Find.WorldPawns == null) return;

            var worldPawns = Find.WorldPawns;
            var pawnsMothballed = Traverse.Create(worldPawns).Field<HashSet<Pawn>>("pawnsMothballed").Value;
            var pawnsAlive = Traverse.Create(worldPawns).Field<HashSet<Pawn>>("pawnsAlive").Value;
            var defPreventingMethod = Traverse.Create(worldPawns).Method("DefPreventingMothball", new[] { typeof(Pawn) });

            if (pawnsMothballed == null || pawnsAlive == null || !defPreventingMethod.MethodExists()) return;

            var pawnsToWake = new List<Pawn>();

            foreach (var p in pawnsMothballed)
            {
                var preventingDef = defPreventingMethod.GetValue<HediffDef>(p);
                if (preventingDef != null)
                {
                    pawnsToWake.Add(p);
                }
            }

            foreach (var p in pawnsToWake)
            {
                pawnsMothballed.Remove(p);
                pawnsAlive.Add(p);
            }
           
            if (pawnsToWake.Count > 0 && PerformanceEsmolasMod.settings.showExperimental && PerformanceEsmolasMod.settings.debugMode)
            {
                Log.Message("RevertedPawns".Translate(pawnsToWake.Count));
            }
        }
    }
}
