# Pawn profiler, format 2

Implemented in **PerformanceEsmolas-Test**. Ready is unchanged.
RimWorld loads `1.6/Assemblies/PerformanceEsmolasTest.dll`; restart after installation.
Profiling measures simulation and does not change pawn behavior or tick rates. Dubs is not required.

## Recommended capture

1. Load the save and open Performance Esmolas settings.
2. Click **Pawn performance profiler (includes animals)**.
3. Keep **Automatic suite (8 separate passes)** enabled.
4. Run the quick suite (2,000 measured ticks/pass) for validation, or standard suite (10,000/pass) for analysis.
5. Close settings and unpause. The suite switches passes and exports automatically.
6. Use **Open report folder** afterward. Every report in the suite has the same suite ID and a pass number.

Each pass excludes 1,000 warm-up ticks. The standard suite therefore runs for 88,000 game ticks.
Stopping manually cancels remaining passes and exports the measured portion of the current pass.
Changing games cancels the remaining suite. Export or startup failure also cancels it.
Disable Dubs profiling during capture to avoid stacked instrumentation.

For one pass, disable the automatic suite checkbox and select a mode.

## Modes

| Mode | Instrumentation beyond the game tick |
|---|---|
| GameTickOnly | None: reference game-tick timings, no pawn rows |
| PawnTotals | Thing.DoTick for pawns: total normal, interval, and nested rare work |
| PathFollowing | Pawn totals plus PatherTick, including available subclass overrides |
| JobDrivers | Pawn totals plus DriverTick/DriverTickInterval by runtime driver type, and job selection entry points |
| Components | Pawn totals plus individual CompTick/CompTickInterval/rare/long methods by runtime type, for directly pawn-owned components |
| StatusEffecters | Pawn totals plus PawnStatusEffecters.EffectersTick |
| Needs | Pawn totals plus individual NeedInterval implementations by runtime need type |

The automatic suite runs in the above order and repeats PawnTotals at the end as pass 8.
Focused discovery includes loaded mod subclasses and concrete methods declared on abstract base classes.
Inherited implementations are labeled with their runtime type; separate base and override calls remain distinct.
Exact method names exclude unrelated getters, setters, and helpers.
Owners use cached compiled field accessors, avoiding reflection GetValue on every call.
Non-pawn things/components are rejected before timestamp or report-row lookup.
The broad version-1 tracker/Pawn.Tick/VerbTracker hooks have been removed.

## Reports

Files are under `<RimWorld save-data folder>/PerformanceEsmolas/PawnProfiles/<UTC timestamp>-<mode>-<unique suffix>/`.

- `summary.txt`: mode, suite/pass, warm-up, tick statistics, group pawn totals, focus rankings, measured bookkeeping, exact coverage, diagnostics, mods, and Esmolas settings.
- `systems.csv`: aggregate group/method costs, calls, inclusive/self time, errors, estimated probe bookkeeping.
- `species.csv`: group/species/method totals.
- `pawns.csv`: individual pawn/method costs, species/map, maximum call time, errors, estimated probe bookkeeping.
- `jobs.csv`: staggered current-job observations once every 250 game ticks per pawn. The format-2 count column is `observed_samples`; observations are not job CPU time.
- `ticks.csv`: measured execution time of each measured DoSingleTick, milliseconds.

Groups distinguish free colonists, slaves, prisoners, colony animals, other animals, colony mechs, and other pawns.
Identity/group/map are cached on first observation, including warm-up. Only rows with measured calls are exported.

## Interpretation

PawnTotals is the least-instrumented pawn measurement; compare it with each focused pass.
Inclusive times in focused passes still contain child instrumentation overhead.
Self time excludes each measured child's execution plus its measured setup/finalizer bookkeeping span.
This avoids attributing that measured bookkeeping to parent game logic, but does not remove all generated Harmony wrapper overhead.
`estimated_probe_ms` is partial measured bookkeeping, not a complete overhead estimate or a correction to an unprofiled baseline.
Thing.DoTick self is the unbroken remainder of pawn work outside the selected focus, not a named expensive system.
Do not add inclusive parent and child rows together.

The simulation evolves between consecutive passes: animals move, pawns change jobs, weather changes, and incidents happen.
Differences between passes are not causal A/B savings. Compare the two PawnTotals passes for drift and repeat from the same save when needed.
Format-1 broad captures are not directly comparable to format-2 focused captures.

All maps are covered on the main simulation thread. Rendering, background path calculation, and indirect map-level pawn costs are not attributed.
The components pass deliberately excludes components on apparel/equipment/buildings rather than guessing an owner.
The path pass measures following/requests, not worker-thread path solving. Status effecters are tick-maintained visual/status work, not all rendering.
The job pass identifies driver types and selection entry points; it does not yet break down each individual workgiver.
Additional mod patches on these methods are included; skipped targets and exceptions must be checked before trusting a capture.

## Validation

`Validation/PawnProfilerSmokeTest.cs` is excluded from the mod build and runs in a standalone .NET Framework process.
It checks Harmony fixture bindings, return/exception preservation, warm-up exclusion, capture bounds, nested accounting including
child bookkeeping, runtime component attribution, non-pawn exclusion, exact target selection, thread exclusion, CSV quoting,
game target signatures, and hook removal.
Unity's native engine calls prevent executing a real save in this runner. Actual suite transitions, exports, and installed game hooks require in-game validation.
