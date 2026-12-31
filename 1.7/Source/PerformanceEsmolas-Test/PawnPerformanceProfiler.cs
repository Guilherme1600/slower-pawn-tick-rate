using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Text;
using System.Threading;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace PerformanceEsmolas
{
    public enum PawnProfileMode { GameTickOnly, PawnTotals, PathFollowing, JobDrivers, Components, StatusEffecters, Needs }

    // Session-only instrumentation. No dependency on Dubs, no changes to pawn simulation.
    public static class PawnPerformanceProfiler
    {
        private const string HarmonyId = "Arkymn.PerformanceEsmolas.PawnProfiler";
        private static readonly Harmony Hooks = new Harmony(HarmonyId);
        private static readonly Dictionary<MethodBase, Func<object, Pawn>> Owners = new Dictionary<MethodBase, Func<object, Pawn>>();
        private static readonly Dictionary<MethodBase, Dictionary<int, Measurement>> Rows = new Dictionary<MethodBase, Dictionary<int, Measurement>>();
        private static readonly Dictionary<string, Dictionary<int, Measurement>> DetailedRows = new Dictionary<string, Dictionary<int, Measurement>>();
        private static readonly Dictionary<MethodBase, Dictionary<Type, string>> RuntimeLabels = new Dictionary<MethodBase, Dictionary<Type, string>>();
        private static readonly Queue<PawnProfileMode> PendingPasses = new Queue<PawnProfileMode>();
        private static readonly Dictionary<int, PawnInfo> Pawns = new Dictionary<int, PawnInfo>();
        private static readonly List<Frame> Stack = new List<Frame>(64);
        private static readonly List<double> TickTimes = new List<double>();
        private static readonly List<string> Coverage = new List<string>();
        private static readonly List<string> Failures = new List<string>();
        private static int mainThread, targetTicks;
        private static int startingGameTick, startingMapCount;
        private static string startingSpeed;
        private static bool finishRequested;
        private static Game capturedGame;
        private static DateTime started;
        private static PawnProfileMode mode;
        private static string suiteId = "Single pass";
        private static int suiteTicks;
        public static int WarmupRemaining { get; private set; }
        public static int PassNumber { get; private set; }
        public static int PassCount { get; private set; }
        public static bool Active { get; private set; }
        public static int CapturedTicks { get; private set; }
        public static string LastReport { get; private set; }
        public static string Status { get; private set; } = "Ready";
        public static string ReportDirectory => Path.Combine(GenFilePaths.SaveDataFolderPath, "PerformanceEsmolas", "PawnProfiles");

        private sealed class PawnInfo
        {
            public int Id;
            public string Name, Group, Species, Map;
            public readonly Dictionary<string, long> Jobs = new Dictionary<string, long>();
        }

        private sealed class Measurement
        {
            public PawnInfo Pawn;
            public string Method;
            public long Calls, Elapsed, Self, Max, Errors, HookOverhead;
        }

        private struct Frame
        {
            public Measurement Row;
            public long Start, Entered, Children;
            public bool GameTick;
            public bool Record;
        }

        public static void Start(int ticks)
        {
            Start(ticks, PawnProfileMode.PawnTotals);
        }

        public static void Start(int ticks, PawnProfileMode selectedMode)
        {
            if (Active) return;
            PendingPasses.Clear();
            suiteId = "Single pass";
            PassNumber = 0;
            PassCount = 1;
            StartPass(ticks, selectedMode);
        }

        public static void StartSuite(int ticks)
        {
            if (Active || Current.Game == null || Find.CurrentMap == null) return;
            PendingPasses.Clear();
            suiteId = Guid.NewGuid().ToString("N");
            suiteTicks = ticks;
            foreach (PawnProfileMode pass in Enum.GetValues(typeof(PawnProfileMode))) PendingPasses.Enqueue(pass);
            // A second totals pass helps reveal population/activity drift across the suite.
            PendingPasses.Enqueue(PawnProfileMode.PawnTotals);
            PassNumber = 0;
            PassCount = PendingPasses.Count;
            StartPass(ticks, PendingPasses.Dequeue());
        }

        private static void StartPass(int ticks, PawnProfileMode selectedMode)
        {
            if (Active || Current.Game == null || Find.CurrentMap == null) return;
            Rows.Clear(); Pawns.Clear(); Stack.Clear(); TickTimes.Clear();
            DetailedRows.Clear(); RuntimeLabels.Clear();
            Owners.Clear(); Coverage.Clear(); Failures.Clear();
            mode = selectedMode;
            PassNumber++;
            WarmupRemaining = 1000;
            CapturedTicks = 0;
            targetTicks = Math.Max(1, Math.Min(30000, ticks));
            mainThread = Thread.CurrentThread.ManagedThreadId;
            capturedGame = Current.Game;
            startingGameTick = Find.TickManager.TicksGame;
            startingMapCount = Find.Maps.Count;
            startingSpeed = Find.TickManager.CurTimeSpeed.ToString();
            finishRequested = false;
            started = DateTime.UtcNow;
            try
            {
                Add(AccessTools.Method(typeof(TickManager), "DoSingleTick"));
                if (!Owners.ContainsKey(AccessTools.Method(typeof(TickManager), "DoSingleTick")))
                    throw new InvalidOperationException("Could not instrument the game tick.");
                if (mode != PawnProfileMode.GameTickOnly)
                {
                    Add(AccessTools.Method(typeof(Thing), "DoTick"));
                    if (!Owners.ContainsKey(AccessTools.Method(typeof(Thing), "DoTick")))
                        throw new InvalidOperationException("Could not instrument complete pawn ticks.");
                    foreach (MethodInfo method in FocusTargets(mode, GenTypes.AllTypes))
                    {
                        Add(method, AccessTools.Field(method.DeclaringType, "pawn"));
                    }
                }
                Active = true;
                Status = "Pass " + PassNumber + "/" + PassCount + " " + mode + ": " + targetTicks + " measured ticks";
                Log.Message("[Performance Esmolas] " + Status + ", after 1,000 warm-up ticks. Close settings and unpause. Suite: " + suiteId);
            }
            catch (Exception e)
            {
                Hooks.UnpatchAll(HarmonyId);
                Active = false;
                PendingPasses.Clear();
                Status = "Could not start: " + e.Message;
                Log.Error("[Performance Esmolas] " + Status);
            }
        }

        // Exact method names avoid profiling getters/setters merely ending in "Tick".
        private static IEnumerable<MethodInfo> FocusTargets(PawnProfileMode selectedMode, IEnumerable<Type> loadedTypes)
        {
            Type baseType;
            string[] names;
            switch (selectedMode)
            {
                case PawnProfileMode.PathFollowing:
                    baseType = typeof(Verse.AI.Pawn_PathFollower); names = new[] { "PatherTick" }; break;
                case PawnProfileMode.JobDrivers:
                    baseType = typeof(Verse.AI.JobDriver); names = new[] { "DriverTick", "DriverTickInterval" }; break;
                case PawnProfileMode.Components:
                    baseType = typeof(ThingComp); names = new[] { "CompTick", "CompTickInterval", "CompTickRare", "CompTickLong" }; break;
                case PawnProfileMode.StatusEffecters:
                    baseType = AccessTools.TypeByName("Verse.PawnStatusEffecters"); names = new[] { "EffectersTick" }; break;
                case PawnProfileMode.Needs:
                    baseType = typeof(Need); names = new[] { "NeedInterval" }; break;
                default: yield break;
            }
            if (baseType == null) { Failures.Add("Status effecter type unavailable in this game build."); yield break; }
            foreach (Type type in loadedTypes.Where(t => t != null && !t.ContainsGenericParameters && baseType.IsAssignableFrom(t)).Concat(new[] { baseType }).Distinct())
                foreach (MethodInfo method in type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    if (!method.IsAbstract && !method.ContainsGenericParameters && !method.IsSpecialName && names.Contains(method.Name)) yield return method;
            if (selectedMode == PawnProfileMode.JobDrivers)
                foreach (string name in new[] { "DetermineNextJob", "TryFindAndStartJob", "DetermineNextConstantThinkTreeJob" })
                {
                    MethodInfo method = AccessTools.Method(typeof(Verse.AI.Pawn_JobTracker), name);
                    if (method != null) yield return method;
                }
        }

        private static void Add(MethodInfo method, FieldInfo owner = null)
        {
            if (method == null) { Failures.Add("Missing method"); return; }
            if (Owners.ContainsKey(method)) return;
            try
            {
                var prefix = new HarmonyMethod(typeof(PawnPerformanceProfiler), nameof(Begin)) { priority = Priority.First };
                var finalizer = new HarmonyMethod(typeof(PawnPerformanceProfiler), nameof(End)) { priority = Priority.Last };
                Func<object, Pawn> getter = null;
                if (owner != null && owner.FieldType == typeof(Pawn))
                {
                    var instance = Expression.Parameter(typeof(object), "instance");
                    getter = Expression.Lambda<Func<object, Pawn>>(Expression.Field(Expression.Convert(instance, owner.DeclaringType), owner), instance).Compile();
                }
                Hooks.Patch(method, prefix: prefix, finalizer: finalizer);
                Owners.Add(method, getter);
                Coverage.Add(method.DeclaringType.FullName + "." + method.Name);
            }
            catch (Exception e)
            {
                Failures.Add(method.DeclaringType.FullName + "." + method.Name + ": " + e.Message);
            }
        }

        private static PawnInfo Info(Pawn pawn)
        {
            PawnInfo info;
            if (Pawns.TryGetValue(pawn.thingIDNumber, out info)) return info;
            string group = pawn.RaceProps.Animal ? (pawn.Faction == Faction.OfPlayer ? "Colony animals" : "Other animals") :
                pawn.IsSlaveOfColony ? "Slaves" : pawn.IsPrisonerOfColony ? "Prisoners" :
                pawn.IsColonistPlayerControlled ? "Free colonists" : pawn.IsColonyMech ? "Colony mechs" : "Other pawns";
            info = new PawnInfo { Id = pawn.thingIDNumber, Name = pawn.LabelShort, Group = group,
                Species = pawn.def.defName, Map = pawn.Map == null ? "Unspawned" : pawn.Map.uniqueID.ToString(CultureInfo.InvariantCulture) };
            Pawns.Add(info.Id, info);
            return info;
        }

        private static void Begin(object __instance, MethodBase __originalMethod, out int __state)
        {
            __state = -1;
            if (!Active || finishRequested || Thread.CurrentThread.ManagedThreadId != mainThread) return;
            // DoTick is shared with buildings/plants. Avoid timestamps and lookups for them.
            if (__instance is Thing && !(__instance is Pawn)) return;
            var comp = __instance as ThingComp;
            if (comp != null && !(comp.parent is Pawn)) return;
            long entered = Stopwatch.GetTimestamp();
            bool gameTick = __instance is TickManager;
            if (!gameTick && Stack.Count == 0) return;
            Pawn pawn = __instance as Pawn;
            if (comp != null) pawn = comp.parent as Pawn;
            if (!gameTick && pawn == null)
            {
                Func<object, Pawn> owner;
                if (Owners.TryGetValue(__originalMethod, out owner) && owner != null)
                    pawn = owner(__instance);
            }
            if (!gameTick && pawn == null) return;
            PawnInfo info = pawn == null ? null : Info(pawn);
            Dictionary<int, Measurement> methodRows;
            string label = null;
            bool detailed = __instance is Verse.AI.JobDriver || comp != null || __instance is Need;
            if (detailed)
            {
                Dictionary<Type, string> labels;
                if (!RuntimeLabels.TryGetValue(__originalMethod, out labels)) RuntimeLabels.Add(__originalMethod, labels = new Dictionary<Type, string>());
                Type runtimeType = __instance.GetType();
                if (!labels.TryGetValue(runtimeType, out label))
                {
                    label = __originalMethod.DeclaringType.FullName + "." + __originalMethod.Name + " [" + runtimeType.FullName + "]";
                    labels.Add(runtimeType, label);
                }
                if (!DetailedRows.TryGetValue(label, out methodRows)) DetailedRows.Add(label, methodRows = new Dictionary<int, Measurement>());
            }
            else if (!Rows.TryGetValue(__originalMethod, out methodRows))
                Rows.Add(__originalMethod, methodRows = new Dictionary<int, Measurement>());
            Measurement row;
            int id = info == null ? -1 : info.Id;
            if (!methodRows.TryGetValue(id, out row))
            {
                row = new Measurement { Pawn = info, Method = label ?? (__originalMethod.DeclaringType.FullName + "." + __originalMethod.Name) };
                methodRows.Add(id, row);
            }
            if (__originalMethod.DeclaringType == typeof(Thing) && info != null && WarmupRemaining == 0 && (CapturedTicks + info.Id) % 250 == 0)
            {
                string job = pawn.CurJobDef == null ? "(none)" : pawn.CurJobDef.defName;
                long count;
                info.Jobs.TryGetValue(job, out count);
                info.Jobs[job] = count + 1;
            }
            __state = Stack.Count;
            Stack.Add(new Frame { Row = row, GameTick = gameTick, Entered = entered, Start = Stopwatch.GetTimestamp(), Record = WarmupRemaining == 0 });
        }

        // A finalizer closes scopes even when the original or another Harmony patch throws.
        // It returns the original exception unchanged.
        private static Exception End(Exception __exception, int __state)
        {
            if (__state < 0 || Thread.CurrentThread.ManagedThreadId != mainThread) return __exception;
            long end = Stopwatch.GetTimestamp();
            if (__state != Stack.Count - 1)
            {
                finishRequested = true;
                Failures.Add("Unbalanced timing scopes; capture stopped.");
                Stack.Clear();
                return __exception;
            }
            Frame frame = Stack[__state];
            Stack.RemoveAt(__state);
            long elapsed = end - frame.Start;
            if (frame.Record)
            {
                frame.Row.Calls++;
                frame.Row.Elapsed += elapsed;
                frame.Row.Self += Math.Max(0, elapsed - frame.Children);
                frame.Row.Max = Math.Max(frame.Row.Max, elapsed);
                if (__exception != null) frame.Row.Errors++;
            }
            long overhead = Math.Max(0, Stopwatch.GetTimestamp() - frame.Entered - elapsed);
            if (frame.Record) frame.Row.HookOverhead += overhead;
            if (Stack.Count > 0)
            {
                Frame parent = Stack[Stack.Count - 1];
                // Remove the child's measured body AND its measured bookkeeping span
                // from parent self time, instead of labeling that bookkeeping as game work.
                parent.Children += elapsed + overhead;
                Stack[Stack.Count - 1] = parent;
            }
            if (frame.GameTick)
            {
                if (!frame.Record) { WarmupRemaining = Math.Max(0, WarmupRemaining - 1); return __exception; }
                TickTimes.Add(Milliseconds(elapsed));
                CapturedTicks++;
                if (CapturedTicks >= targetTicks) finishRequested = true;
            }
            return __exception;
        }

        public static void Update()
        {
            if (Active && (finishRequested || Current.Game != capturedGame)) Finish(finishRequested && Current.Game == capturedGame);
        }

        public static void Stop()
        {
            Finish(false);
        }

        private static void Finish(bool continueSuite)
        {
            if (!Active) return;
            Active = false;
            try
            {
                Hooks.UnpatchAll(HarmonyId);
                Export();
                Status = "Saved " + CapturedTicks + " ticks";
                Log.Message("[Performance Esmolas] Pawn profile saved: " + LastReport);
            }
            catch (Exception e)
            {
                continueSuite = false;
                Status = "Export/cleanup failed: " + e.Message;
                Log.Error("[Performance Esmolas] " + Status);
            }
            Stack.Clear();
            capturedGame = null;
            if (continueSuite && PendingPasses.Count > 0) StartPass(suiteTicks, PendingPasses.Dequeue());
            else PendingPasses.Clear();
        }

        private static double Milliseconds(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;
        private static string Number(double value) => value.ToString("F6", CultureInfo.InvariantCulture);
        private static string Csv(string value) => "\"" + (value ?? "").Replace("\"", "\"\"") + "\"";
        private static IEnumerable<Measurement> Measurements => Rows.Values.Concat(DetailedRows.Values).SelectMany(r => r.Values).Where(r => r.Calls > 0);

        private static void Export()
        {
            string directory = Path.Combine(ReportDirectory, started.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-" + mode + "-" + Guid.NewGuid().ToString("N").Substring(0, 6));
            Directory.CreateDirectory(directory);
            double divisor = Math.Max(1, CapturedTicks);
            var text = new StringBuilder();
            text.AppendLine("Performance Esmolas — pawn profile");
            text.AppendLine("Profiler format: 2; mode: " + mode + "; suite: " + suiteId);
            text.AppendLine("Pass: " + PassNumber + " / " + PassCount);
            text.AppendLine("Warm-up ticks excluded: " + (1000 - WarmupRemaining));
            text.AppendLine("Started UTC: " + started.ToString("O"));
            text.AppendLine("Game version: " + VersionControl.CurrentVersionString);
            text.AppendLine("Game ticks captured: " + CapturedTicks + " / " + targetTicks);
            text.AppendLine("Starting game tick: " + startingGameTick + "; speed: " + startingSpeed + "; maps: " + startingMapCount);
            text.AppendLine("Wall seconds (includes pauses): " + Number((DateTime.UtcNow - started).TotalSeconds));
            text.AppendLine("All maps; identity/group recorded on first observation, including warm-up. Jobs sampled once every 250 game ticks per pawn, staggered.");
            text.AppendLine("Inclusive times contain child probe overhead. Self excludes instrumented child bodies AND their measured bookkeeping spans; other wrapper overhead and patches remain included.");
            text.AppendLine("Estimated probe ms is measured setup/finalizer bookkeeping only, not full instrumentation cost. Do not subtract it to claim an unprofiled baseline.");
            text.AppendLine("Main thread only. Background path calculation, rendering, and indirect map-level pawn costs are not attributed to pawns.");
            text.AppendLine("DoTick is the pawn total (normal + interval + rare work); never add it to its children. DoTick self is unbroken remainder, not a named subsystem.");
            text.AppendLine("GameTickOnly installs no pawn hooks. PawnTotals adds only Thing.DoTick. Focused passes add only the selected subsystem.");
            text.AppendLine("Suite passes run consecutively in an evolving simulation; differences are not causal A/B savings. Compare beginning/end PawnTotals and repeat from the same save.");
            text.AppendLine("Methods that throw are included with error counts. Repeat captures and validate optimizations without profiling.");
            text.AppendLine("Measured instrumented calls: " + Measurements.Sum(r => r.Calls));
            text.AppendLine("Estimated bookkeeping ms/game tick: " + Number(Milliseconds(Measurements.Sum(r => r.HookOverhead)) / divisor));
            if (TickTimes.Count > 0)
            {
                var sorted = TickTimes.OrderBy(x => x).ToArray();
                text.AppendLine("Game tick ms: mean=" + Number(TickTimes.Average()) + " p95=" + Number(sorted[(int)Math.Ceiling(sorted.Length * 0.95) - 1]) + " max=" + Number(sorted.Last()));
            }
            var systems = new StringBuilder("group,method,pawns,calls,inclusive_ms,self_ms,inclusive_ms_per_game_tick,self_ms_per_game_tick,errors,estimated_probe_ms\n");
            foreach (var group in Measurements.Where(r => r.Pawn != null).GroupBy(r => r.Pawn.Group).OrderBy(g => g.Key))
            {
                text.AppendLine();
                text.AppendLine(group.Key + " (" + group.Select(r => r.Pawn.Id).Distinct().Count() + " observed pawns)");
                var totals = group.Where(r => r.Method == "Verse.Thing.DoTick").ToList();
                text.AppendLine("Pawn DoTick total ms/game tick: " + Number(Milliseconds(totals.Sum(r => r.Elapsed)) / divisor));
                if (totals.Count > 0)
                    text.AppendLine("Mean DoTick ms per observed pawn call: " + Number(Milliseconds(totals.Sum(r => r.Elapsed)) / Math.Max(1, totals.Sum(r => r.Calls))));
                if (TickTimes.Sum() > 0)
                    text.AppendLine("Measured DoTick share of whole game tick time: " + Number(100.0 * Milliseconds(totals.Sum(r => r.Elapsed)) / TickTimes.Sum()) + "% (instrumented)");
                text.AppendLine("Largest systems by self ms/game tick:");
                foreach (var system in group.GroupBy(r => r.Method).OrderByDescending(g => g.Sum(r => r.Self)))
                {
                    double inclusive = Milliseconds(system.Sum(r => r.Elapsed));
                    double self = Milliseconds(system.Sum(r => r.Self));
                    systems.AppendLine(string.Join(",", Csv(group.Key), Csv(system.Key), system.Select(r => r.Pawn.Id).Distinct().Count().ToString(), system.Sum(r => r.Calls).ToString(), Number(inclusive), Number(self), Number(inclusive / divisor), Number(self / divisor), system.Sum(r => r.Errors).ToString(), Number(Milliseconds(system.Sum(r => r.HookOverhead)))));
                }
                foreach (var system in group.Where(r => r.Method != "Verse.Thing.DoTick").GroupBy(r => r.Method).OrderByDescending(g => g.Sum(r => r.Self)).Take(12))
                    text.AppendLine("  " + Number(Milliseconds(system.Sum(r => r.Self)) / divisor) + "  " + system.Key);
            }
            var details = new StringBuilder("group,pawn_id,name,species,map,method,calls,inclusive_ms,self_ms,max_call_ms,errors,estimated_probe_ms\n");
            foreach (Measurement row in Measurements.Where(r => r.Pawn != null).OrderByDescending(r => r.Elapsed))
                details.AppendLine(string.Join(",", Csv(row.Pawn.Group), row.Pawn.Id.ToString(), Csv(row.Pawn.Name), Csv(row.Pawn.Species), Csv(row.Pawn.Map), Csv(row.Method), row.Calls.ToString(), Number(Milliseconds(row.Elapsed)), Number(Milliseconds(row.Self)), Number(Milliseconds(row.Max)), row.Errors.ToString(), Number(Milliseconds(row.HookOverhead))));
            var jobs = new StringBuilder("group,pawn_id,name,species,job,observed_samples\n");
            foreach (PawnInfo pawn in Pawns.Values)
                foreach (var job in pawn.Jobs.OrderByDescending(j => j.Value))
                    jobs.AppendLine(string.Join(",", Csv(pawn.Group), pawn.Id.ToString(), Csv(pawn.Name), Csv(pawn.Species), Csv(job.Key), job.Value.ToString()));
            text.AppendLine();
            text.AppendLine("Coverage (" + Coverage.Count + " methods):");
            foreach (string method in Coverage) text.AppendLine(method);
            text.AppendLine("Skipped methods / diagnostics:");
            foreach (string failure in Failures) text.AppendLine(failure);
            text.AppendLine("Active mods:");
            foreach (ModContentPack mod in LoadedModManager.RunningModsListForReading) text.AppendLine(mod.PackageId + " | " + mod.Name);
            var settings = PerformanceEsmolasMod.settings;
            text.AppendLine("Esmolas settings:");
            foreach (FieldInfo field in settings.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public))
                if (field.FieldType == typeof(bool)) text.AppendLine(field.Name + "=" + field.GetValue(settings));
            foreach (var throttle in settings.statThrottles.OrderBy(k => k.Key)) text.AppendLine("StatThrottle." + throttle.Key + "=" + throttle.Value);
            File.WriteAllText(Path.Combine(directory, "systems.csv"), systems.ToString(), Encoding.UTF8);
            var species = new StringBuilder("group,species,method,pawns,calls,inclusive_ms_per_game_tick,self_ms_per_game_tick\n");
            foreach (var entry in Measurements.Where(r => r.Pawn != null).GroupBy(r => new { r.Pawn.Group, r.Pawn.Species, r.Method }).OrderByDescending(g => g.Sum(r => r.Elapsed)))
                species.AppendLine(string.Join(",", Csv(entry.Key.Group), Csv(entry.Key.Species), Csv(entry.Key.Method), entry.Count().ToString(), entry.Sum(r => r.Calls).ToString(), Number(Milliseconds(entry.Sum(r => r.Elapsed)) / divisor), Number(Milliseconds(entry.Sum(r => r.Self)) / divisor)));
            File.WriteAllText(Path.Combine(directory, "species.csv"), species.ToString(), Encoding.UTF8);
            File.WriteAllText(Path.Combine(directory, "pawns.csv"), details.ToString(), Encoding.UTF8);
            File.WriteAllText(Path.Combine(directory, "jobs.csv"), jobs.ToString(), Encoding.UTF8);
            File.WriteAllText(Path.Combine(directory, "ticks.csv"), "sample,ms\n" + string.Join("\n", TickTimes.Select((ms, i) => (i + 1) + "," + Number(ms))), Encoding.UTF8);
            LastReport = Path.Combine(directory, "summary.txt");
            File.WriteAllText(LastReport, text.ToString(), Encoding.UTF8);
        }
    }

    public sealed class PawnProfilerComponent : GameComponent
    {
        public PawnProfilerComponent(Game game) { }
        public override void GameComponentUpdate() { PawnPerformanceProfiler.Update(); }
    }

    public sealed class PawnProfilerWindow : Window
    {
        private bool runSuite = true;
        private PawnProfileMode selectedMode = PawnProfileMode.PawnTotals;
        public override Vector2 InitialSize => new Vector2(690f, 570f);
        public PawnProfilerWindow() { doCloseX = true; closeOnClickedOutside = true; }
        public override void DoWindowContents(Rect inRect)
        {
            var listing = new Listing_Standard();
            listing.Begin(inRect);
            listing.Label("Pawn performance profiler");
            listing.Label("Lightweight totals and separate focused passes for all pawns and animals. Each pass excludes 1,000 warm-up ticks. Close settings and unpause after starting.");
            listing.Gap();
            listing.Label(PawnPerformanceProfiler.Status + (PawnPerformanceProfiler.Active ? " — " + PawnPerformanceProfiler.CapturedTicks + " captured; warm-up remaining: " + PawnPerformanceProfiler.WarmupRemaining : ""));
            if (PawnPerformanceProfiler.Active)
            {
                if (listing.ButtonText("Stop suite and export current partial capture")) PawnPerformanceProfiler.Stop();
            }
            else if (Current.Game != null && Find.CurrentMap != null)
            {
                listing.CheckboxLabeled("Automatic suite (8 separate passes)", ref runSuite);
                if (runSuite)
                    listing.Label("Game-tick reference, pawn totals, paths, job drivers, components, status effecters, needs, then pawn totals again. Reports share a suite ID. Activity can change between passes.");
                else if (listing.ButtonText("Pass: " + selectedMode))
                {
                    var options = new List<FloatMenuOption>();
                    foreach (PawnProfileMode option in Enum.GetValues(typeof(PawnProfileMode)))
                    {
                        PawnProfileMode choice = option;
                        options.Add(new FloatMenuOption(choice.ToString(), () => selectedMode = choice));
                    }
                    Find.WindowStack.Add(new FloatMenu(options));
                }
                if (listing.ButtonText(runSuite ? "Quick suite: 2,000 measured ticks/pass (24,000 total)" : "Capture 2,000 measured ticks")) StartCapture(2000);
                if (listing.ButtonText(runSuite ? "Standard suite: 10,000 measured ticks/pass (88,000 total)" : "Capture 10,000 measured ticks")) StartCapture(10000);
                if (listing.ButtonText(runSuite ? "Long suite: 30,000 measured ticks/pass (248,000 total)" : "Capture 30,000 measured ticks")) StartCapture(30000);
            }
            else listing.Label("Load a map to begin a capture.");
            listing.Gap();
            if (listing.ButtonText("Open report folder"))
            {
                Directory.CreateDirectory(PawnPerformanceProfiler.ReportDirectory);
                Application.OpenURL(new Uri(PawnPerformanceProfiler.ReportDirectory + Path.DirectorySeparatorChar).AbsoluteUri);
            }
            listing.Label("Exports per pass: summary, systems, species, pawns, sampled jobs and tick timings. Driver/component/need rows identify runtime types, including mod implementations. Disable Dubs profiling during capture.");
            listing.End();
        }

        private void StartCapture(int ticks)
        {
            if (runSuite) PawnPerformanceProfiler.StartSuite(ticks);
            else PawnPerformanceProfiler.Start(ticks, selectedMode);
        }
    }
}
