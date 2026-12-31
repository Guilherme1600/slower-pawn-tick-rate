// Standalone .NET Framework smoke test. Does not launch RimWorld or load a save.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Serialization;
using System.Threading;
using HarmonyLib;
using PerformanceEsmolas;
using Verse;

public sealed class ProfilerProbe
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public int Normal() { return 42; }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public int Throws() { throw new InvalidOperationException("original"); }
}

public sealed class ProfilerCompA : ThingComp
{
    public override void CompTick() { }
    public int LastTick { get { return 1; } }
}

public sealed class ProfilerCompB : ThingComp
{
    public override void CompTickInterval(int delta) { }
}

public static class PawnProfilerSmokeTest
{
    private static readonly Type Profiler = typeof(PawnPerformanceProfiler);
    private const BindingFlags PrivateStatic = BindingFlags.NonPublic | BindingFlags.Static;
    private static object Call(string name, params object[] args) { return Profiler.GetMethod(name, PrivateStatic).Invoke(null, args); }
    private static void Set(string field, object value) { Profiler.GetField(field, PrivateStatic).SetValue(null, value); }
    private static void Assert(bool condition, string message) { if (!condition) throw new Exception(message); }
    private static long Count(object row, string field) { return (long)row.GetType().GetField(field).GetValue(row); }
    public static int Main()
    {
        try
        {
            MethodInfo normal = typeof(ProfilerProbe).GetMethod("Normal");
            MethodInfo throws = typeof(ProfilerProbe).GetMethod("Throws");
            Call("Add", normal, null);
            Call("Add", throws, null);
            var probe = new ProfilerProbe();
            Assert(probe.Normal() == 42, "Harmony instrumentation changed return value");
            try { probe.Throws(); throw new Exception("Exception was swallowed"); }
            catch (InvalidOperationException e) { Assert(e.Message == "original", "Original exception changed"); }
            Console.WriteLine("PASS: Harmony prefix/finalizer compatibility, return and exception preservation");

            object manager = FormatterServices.GetUninitializedObject(typeof(TickManager));
            object[] inactive = { manager, normal, -99 };
            Call("Begin", inactive);
            Assert((int)inactive[2] == -1, "Inactive profiler opened a scope");
            Set("<Active>k__BackingField", true);
            Set("mainThread", Thread.CurrentThread.ManagedThreadId);
            Set("targetTicks", 1);
            Set("<WarmupRemaining>k__BackingField", 2);
            for (int i = 0; i < 2; i++)
            {
                object[] warmup = { manager, normal, -99 };
                Call("Begin", warmup);
                Call("End", null, warmup[2]);
                Assert(PawnPerformanceProfiler.CapturedTicks == 0, "Warm-up was counted as a measured tick");
            }
            Assert(PawnPerformanceProfiler.WarmupRemaining == 0, "Warm-up never completed");
            Console.WriteLine("PASS: warm-up ticks excluded and transition to measurement");
            object[] root = { manager, normal, -99 };
            Call("Begin", root);
            object[] child = { manager, throws, -99 };
            Call("Begin", child);
            var stack = (IList)Profiler.GetField("Stack", PrivateStatic).GetValue(null);
            object childFrame = stack[1];
            Type frameType = childFrame.GetType();
            frameType.GetField("GameTick").SetValue(childFrame, false);
            stack[1] = childFrame;
            object childRow = frameType.GetField("Row").GetValue(childFrame);
            object rootRow = frameType.GetField("Row").GetValue(stack[0]);
            var original = new InvalidOperationException("test");
            Assert(ReferenceEquals(Call("End", original, child[2]), original), "Exception identity changed");
            Call("End", null, root[2]);
            Assert(stack.Count == 0, "Timing stack was not emptied");
            Assert(Count(childRow, "Errors") == 1 && Count(childRow, "Calls") == 1, "Exception timing lost");
            Assert(Count(rootRow, "Self") == Math.Max(0, Count(rootRow, "Elapsed") - Count(childRow, "Elapsed") - Count(childRow, "HookOverhead")), "Child bookkeeping was attributed to parent game work");
            Assert(PawnPerformanceProfiler.CapturedTicks == 1, "Game tick not counted");
            Assert((bool)Profiler.GetField("finishRequested", PrivateStatic).GetValue(null), "Capture did not reach limit");
            object[] afterLimit = { manager, normal, -99 };
            Call("Begin", afterLimit);
            Assert((int)afterLimit[2] == -1, "Capture exceeded limit");
            Console.WriteLine("PASS: nested inclusive/self accounting, thrown-call accounting, bounded capture");
            Set("finishRequested", false);
            Set("targetTicks", 100);
            Type infoType = Profiler.GetNestedType("PawnInfo", BindingFlags.NonPublic);
            object info = Activator.CreateInstance(infoType, true);
            infoType.GetField("Id").SetValue(info, 12345);
            var infoMap = (IDictionary)Profiler.GetField("Pawns", PrivateStatic).GetValue(null);
            infoMap.Add(12345, info);
            var pawn = (Pawn)FormatterServices.GetUninitializedObject(typeof(Pawn));
            pawn.thingIDNumber = 12345;
            var compA = new ProfilerCompA { parent = pawn };
            var compB = new ProfilerCompB { parent = pawn };
            MethodInfo compBase = typeof(ThingComp).GetMethod("CompTick");
            object[] runtimeRoot = { manager, normal, -99 };
            Call("Begin", runtimeRoot);
            foreach (ThingComp comp in new ThingComp[] { compA, compB })
            {
                object[] componentScope = { comp, compBase, -99 };
                Call("Begin", componentScope);
                Assert((int)componentScope[2] >= 0, "Pawn-owned component was skipped");
                Call("End", null, componentScope[2]);
            }
            var buildingComp = new ProfilerCompA { parent = (ThingWithComps)FormatterServices.GetUninitializedObject(typeof(ThingWithComps)) };
            object[] skipped = { buildingComp, compBase, -99 };
            Call("Begin", skipped);
            Assert((int)skipped[2] == -1, "Non-pawn component entered collector");
            Call("End", null, runtimeRoot[2]);
            var detailed = (IDictionary)Profiler.GetField("DetailedRows", PrivateStatic).GetValue(null);
            Assert(detailed.Count == 2, "Inherited component calls were not split by runtime type");
            var types = new[] { typeof(ThingComp), typeof(ProfilerCompA), typeof(ProfilerCompB) };
            var componentTargets = ((IEnumerable<MethodInfo>)Call("FocusTargets", PawnProfileMode.Components, types)).ToArray();
            Assert(componentTargets.Contains(typeof(ProfilerCompA).GetMethod("CompTick")), "Mod component override missing");
            Assert(componentTargets.Contains(typeof(ProfilerCompB).GetMethod("CompTickInterval")), "Mod interval override missing");
            Assert(componentTargets.All(m => !m.IsSpecialName), "Focused mode included a getter");
            foreach (PawnProfileMode selection in new[] { PawnProfileMode.GameTickOnly, PawnProfileMode.PawnTotals })
                Assert(!((IEnumerable<MethodInfo>)Call("FocusTargets", selection, types)).Any(), "Totals/reference mode included subsystem hooks");
            Console.WriteLine("PASS: runtime component attribution, non-pawn exclusion, exact focus targets, lean totals/reference");
            int workerState = 0;
            var worker = new Thread(() => { object[] args = { manager, normal, -99 }; Call("Begin", args); workerState = (int)args[2]; });
            worker.Start(); worker.Join();
            Assert(workerState == -1, "Background thread entered main-thread collector");
            Assert((string)Call("Csv", "a,\"b\"\n") == "\"a,\"\"b\"\"\n\"", "CSV quoting failed");
            Console.WriteLine("PASS: thread exclusion and CSV quoting");
            Set("<Active>k__BackingField", false);
            // Validate real target signatures. Patching these in a standalone CLR process
            // triggers Unity ECall resolution and must instead be verified in RimWorld.
            foreach (var target in new[] { AccessTools.Method(typeof(TickManager), "DoSingleTick"), AccessTools.Method(typeof(Thing), "DoTick"),
                AccessTools.DeclaredMethod(typeof(Pawn), "Tick"), AccessTools.DeclaredMethod(typeof(Pawn), "TickInterval"),
                AccessTools.DeclaredMethod(typeof(ThingWithComps), "Tick"), AccessTools.DeclaredMethod(typeof(ThingWithComps), "TickInterval"),
                AccessTools.DeclaredMethod(typeof(ThingWithComps), "TickRare"), AccessTools.Method(typeof(VerbTracker), "VerbsTick"),
                AccessTools.Method(typeof(Pawn_HealthTracker), "HealthTick"), AccessTools.Method(typeof(Pawn_HealthTracker), "HealthTickInterval") })
            {
                Assert(target != null, "Game target missing");
                Assert(!target.IsStatic && !target.IsAbstract && !target.ContainsGenericParameters && target.ReturnType == typeof(void), "Incompatible game target: " + target);
            }
            Assert(((IList)Profiler.GetField("Failures", PrivateStatic).GetValue(null)).Count == 0, "Instrumentation reported skipped methods");
            new Harmony("Arkymn.PerformanceEsmolas.PawnProfiler").UnpatchAll("Arkymn.PerformanceEsmolas.PawnProfiler");
            Assert(Harmony.GetPatchInfo(normal) == null || !Harmony.GetPatchInfo(normal).Owners.Contains("Arkymn.PerformanceEsmolas.PawnProfiler"), "Session patches were not removed");
            Console.WriteLine("PASS: real game target signatures and fixture session hook removal");
            Console.WriteLine("All pawn profiler smoke tests passed.");
            return 0;
        }
        catch (Exception e) { Console.WriteLine(e); return 1; }
    }
}
