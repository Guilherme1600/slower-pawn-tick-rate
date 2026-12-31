using UnityEngine;
using Verse;

namespace PerformanceEsmolas
{
    public class PerformanceEsmolasMod : Mod
    {
        public static PerformanceEsmolasSettings settings;
        private bool? initialMothballState;

        public PerformanceEsmolasMod(ModContentPack content) : base(content)
        {
            settings = GetSettings<PerformanceEsmolasSettings>();
        }

        public override string SettingsCategory()
        {
            return "PerformanceEsmolas".Translate();
        }

        public override void DoSettingsWindowContents(Rect inRect)
        {
            if (initialMothballState == null)
            {
                initialMothballState = settings.enableMothballOptimization;
            }

            Listing_Standard listingStandard = new Listing_Standard();
            listingStandard.Begin(inRect);

            if (listingStandard.ButtonText("Pawn performance profiler (includes animals)"))
            {
                Find.WindowStack.Add(new PawnProfilerWindow());
            }
            listingStandard.Gap();

            // Mothball Optimization
            var mothballRect = listingStandard.GetRect(24f);
            Widgets.CheckboxLabeled(mothballRect, "MothballOptimization".Translate(), ref settings.enableMothballOptimization);
            if (Mouse.IsOver(mothballRect))
            {
                Widgets.DrawHighlight(mothballRect);
                TooltipHandler.TipRegion(mothballRect, "MothballOptimizationTooltip".Translate());
            }
            listingStandard.Gap();

            // Meditation Throttle
            var medRect = listingStandard.GetRect(24f);
            Widgets.CheckboxLabeled(medRect, "MeditationThrottle".Translate(), ref settings.enableMeditationThrottle);
            if (Mouse.IsOver(medRect))
            {
                Widgets.DrawHighlight(medRect);
                TooltipHandler.TipRegion(medRect, "MeditationThrottleTooltip".Translate());
            }
            listingStandard.Gap();

            // IdeoManager Throttle
            var ideoRect = listingStandard.GetRect(24f);
            Widgets.CheckboxLabeled(ideoRect, "IdeoManagerThrottle".Translate(), ref settings.enableIdeoManagerThrottle);
            if (Mouse.IsOver(ideoRect))
            {
                Widgets.DrawHighlight(ideoRect);
                TooltipHandler.TipRegion(ideoRect, "IdeoManagerThrottleTooltip".Translate());
            }
            listingStandard.Gap();

            // Plant Sway Optimization
            var plantSwayRect = listingStandard.GetRect(24f);
            Widgets.CheckboxLabeled(plantSwayRect, "PlantSwayOptimization".Translate(), ref settings.enablePlantSwayOptimization);
            if (Mouse.IsOver(plantSwayRect))
            {
                Widgets.DrawHighlight(plantSwayRect);
                TooltipHandler.TipRegion(plantSwayRect, "PlantSwayOptimizationTooltip".Translate());
            }
            listingStandard.Gap();

            // Building Optimization (Bioferrite Harvesters, Sleep Accelerators, Neural Superchargers)
            var buildingRect = listingStandard.GetRect(24f);
            Widgets.CheckboxLabeled(buildingRect, "BuildingOptimization".Translate(), ref settings.enableBuildingOptimization);
            if (Mouse.IsOver(buildingRect))
            {
                Widgets.DrawHighlight(buildingRect);
                TooltipHandler.TipRegion(buildingRect, "BuildingOptimizationTooltip".Translate());
            }
            listingStandard.Gap();

            // Static Container Optimization (Outfit Stands, Bookcases)
            var containerRect = listingStandard.GetRect(24f);
            Widgets.CheckboxLabeled(containerRect, "StaticContainerOptimization".Translate(), ref settings.enableStaticContainerOptimization);
            if (Mouse.IsOver(containerRect))
            {
                Widgets.DrawHighlight(containerRect);
                TooltipHandler.TipRegion(containerRect, "StaticContainerOptimizationTooltip".Translate());
            }
            listingStandard.Gap();

            // Button Row: Experimental
            listingStandard.Label(" ");
            Rect buttonRow = new Rect(0f, listingStandard.CurHeight, inRect.width, 30f);
            float buttonWidth = 180f;

            bool prevShowExperimental = settings.showExperimental;

            if (Widgets.ButtonText(new Rect(buttonRow.x, buttonRow.y, buttonWidth, 29f), "Experimental".Translate()))
            {
                settings.showExperimental = !settings.showExperimental;

                if (!settings.showExperimental && prevShowExperimental)
                {
                    settings.debugMode = false;
                }
            }

            listingStandard.Gap(40f);

            // Experimental Section
            if (settings.showExperimental)
            {
                float sectionHeight = inRect.height - listingStandard.CurHeight - 20f;
                Rect expRect = new Rect(-10f, listingStandard.CurHeight, inRect.width + 20f, sectionHeight);
                
                Widgets.DrawBoxSolid(expRect, new Color(1f, 1f, 0f, 0.05f));
                GUI.color = new Color(1f, 1f, 0f, 0.3f);
                Widgets.DrawBox(expRect, 2);
                GUI.color = Color.white;

                listingStandard.Gap(10f);

                listingStandard.CheckboxLabeled("Debug".Translate(), ref settings.debugMode);
                listingStandard.CheckboxLabeled("StatCacheThrottle".Translate(), ref settings.enableStatCacheThrottle, "StatCacheThrottleTooltip".Translate());

                if (settings.enableStatCacheThrottle)
                {
                    listingStandard.Gap();
                    // Stat Cache Throttling Header Row
                    Rect headerRect = listingStandard.GetRect(30f);
                    float gap = 5f;
                    
                    float toggleWidth = 250f; 
                    float addBtnWidth = 100f;
                    float resetBtnWidth = 150f;
                    float inputWidth = headerRect.width - toggleWidth - addBtnWidth - resetBtnWidth - (gap * 3);
                    
                    float curX = headerRect.x;

                    if (Widgets.ButtonText(new Rect(curX, headerRect.y, toggleWidth, 29f), "StatCacheThrottling".Translate()))
                    {
                        showStatThrottles = !showStatThrottles;
                    }
                    curX += toggleWidth + gap;

                    if (showStatThrottles)
                    {
                        if (Widgets.ButtonText(new Rect(curX, headerRect.y, addBtnWidth, 29f), "AddStat".Translate()))
                        {
                            if (!string.IsNullOrEmpty(statToAdd) && !settings.statThrottles.ContainsKey(statToAdd))
                            {
                                settings.statThrottles[statToAdd] = 0;
                                statToAdd = string.Empty;
                            }
                        }
                        curX += addBtnWidth + gap;

                        statToAdd = Widgets.TextField(new Rect(curX, headerRect.y, inputWidth, 29f), statToAdd);
                        if (string.IsNullOrEmpty(statToAdd))
                        {
                            Text.Anchor = TextAnchor.MiddleLeft;
                            GUI.color = Color.gray;
                            Widgets.Label(new Rect(curX + 5f, headerRect.y, inputWidth - 5f, 29f), "AddStatPrompt".Translate());
                            GUI.color = Color.white;
                            Text.Anchor = TextAnchor.UpperLeft;
                        }
                        curX += inputWidth + gap;

                        if (Widgets.ButtonText(new Rect(curX, headerRect.y, resetBtnWidth, 29f), "ResetToDefaults".Translate()))
                        {
                            settings.statThrottles.Clear();
                            foreach (var kvp in defaultThrottles)
                            {
                                settings.statThrottles[kvp.Key] = kvp.Value;
                            }
                        }

                        listingStandard.Gap(10f);

                        Rect outRect = listingStandard.GetRect(inRect.height - listingStandard.CurHeight - 30f);
                        var allStats = new System.Collections.Generic.List<string>(settings.statThrottles.Keys);
                        allStats.Sort();
                        
                        Rect viewRect = new Rect(0f, 0f, outRect.width - 16f, allStats.Count * 35f);
                        Widgets.BeginScrollView(outRect, ref scrollPosition, viewRect);
                        Listing_Standard listingScroll = new Listing_Standard();
                        listingScroll.Begin(viewRect);

                        string toDelete = null;

                        foreach (string statName in allStats)
                        {
                            int totalTicks = settings.statThrottles[statName];
                            
                            int days = totalTicks / 60000;
                            int hours = (totalTicks % 60000) / 2500;
                            int ticks = totalTicks % 2500;

                            Rect lineRect = listingScroll.GetRect(30f);
                            float scrollX = lineRect.x;
                            
                            Rect deleteRect = new Rect(scrollX, lineRect.y + 5f, 20f, 20f);
                            GUI.color = Color.red;
                            if (Widgets.ButtonText(deleteRect, "X"))
                            {
                                toDelete = statName;
                            }
                            GUI.color = Color.white;
                            scrollX += 35f;

                            Text.Anchor = TextAnchor.MiddleLeft;

                            Rect nameRect = new Rect(scrollX, lineRect.y, 200f, lineRect.height);
                            Widgets.Label(nameRect, statName.Translate());
                            scrollX += 210f;

                            float fieldWidth = 60f;
                            float labelWidth = 50f;

                            string dBuf = daysBuffers.TryGetValue(statName, out string db) ? db : days.ToString();
                            Widgets.TextFieldNumeric<int>(new Rect(scrollX, lineRect.y, fieldWidth, lineRect.height), ref days, ref dBuf, 0, 999999);
                            daysBuffers[statName] = dBuf;
                            scrollX += fieldWidth + 5f;
                            Widgets.Label(new Rect(scrollX, lineRect.y, labelWidth, lineRect.height), "Days".Translate());
                            scrollX += labelWidth + 10f;

                            string hBuf = hoursBuffers.TryGetValue(statName, out string hb) ? hb : hours.ToString();
                            Widgets.TextFieldNumeric<int>(new Rect(scrollX, lineRect.y, fieldWidth, lineRect.height), ref hours, ref hBuf, 0, 23);
                            hoursBuffers[statName] = hBuf;
                            scrollX += fieldWidth + 5f;
                            Widgets.Label(new Rect(scrollX, lineRect.y, labelWidth, lineRect.height), "Hours".Translate());
                            scrollX += labelWidth + 10f;

                            string tBuf = ticksBuffers.TryGetValue(statName, out string tb) ? tb : ticks.ToString();
                            Widgets.TextFieldNumeric<int>(new Rect(scrollX, lineRect.y, fieldWidth, lineRect.height), ref ticks, ref tBuf, 0, 2499);
                            ticksBuffers[statName] = tBuf;
                            scrollX += fieldWidth + 5f;
                            Widgets.Label(new Rect(scrollX, lineRect.y, labelWidth, lineRect.height), "Ticks".Translate());

                            Text.Anchor = TextAnchor.UpperLeft;

                            int newTotal = (days * 60000) + (hours * 2500) + ticks;
                            if (newTotal != totalTicks)
                            {
                                settings.statThrottles[statName] = newTotal;
                            }
                        }

                        if (toDelete != null)
                        {
                            settings.statThrottles.Remove(toDelete);
                            daysBuffers.Remove(toDelete);
                            hoursBuffers.Remove(toDelete);
                            ticksBuffers.Remove(toDelete);
                        }

                        listingScroll.End();
                        Widgets.EndScrollView();
                    }
                }
            }

            listingStandard.End();
            base.DoSettingsWindowContents(inRect);
        }

        private static Vector2 scrollPosition = Vector2.zero;
        private static bool showStatThrottles = false;
        private static string statToAdd = string.Empty;
        private static System.Collections.Generic.Dictionary<string, string> daysBuffers = new System.Collections.Generic.Dictionary<string, string>();
        private static System.Collections.Generic.Dictionary<string, string> hoursBuffers = new System.Collections.Generic.Dictionary<string, string>();
        private static System.Collections.Generic.Dictionary<string, string> ticksBuffers = new System.Collections.Generic.Dictionary<string, string>();

        public static readonly System.Collections.Generic.Dictionary<string, int> defaultThrottles = new System.Collections.Generic.Dictionary<string, int>
        {
            { "Beauty", 120 },
            { "BeautyOutdoors", 60 },
            { "BedRestEffectiveness", 60},
            { "ComfyTemperatureMax", 60 },
            { "ComfyTemperatureMin", 60 },
            { "DeteriorationRate", 120 },
            { "DoorOpenSpeed", 120 },
            { "Insulation_Cold", 60000 },
            { "Insulation_Heat", 60000 },
            { "MarketValueIgnoreHp", 60000 },
            { "MaxNutrition", 600 },
            { "MechBandwidth", 300 },
            { "MechFormingSpeed", 2500 },
            { "MeleeDamageFactor", 30 },
            { "MentalBreakThreshold", 60 },
            { "MoveSpeed", 30 },
            { "PainShockThreshold", 60 },
            { "PsychicSensitivity", 30 },
            { "ResearchSpeed", 60 },
            { "TerrorSource", 60 },
            { "VacuumResistance", 30 },
            { "WastepacksPerRecharge", 60000 },
            { "WorkSpeedGlobal", 30 },
            { "WorkTableWorkSpeedFactor", 60 },
        };

        public override void WriteSettings()
        {
            base.WriteSettings();
            
            if (initialMothballState == true && !settings.enableMothballOptimization)
            {
                MothballOptimizationPatch.RevertMothballedPawns();
            }
            
            initialMothballState = null;

            StatThrottlePatch.RegisterThrottles();
        }
    }
}
