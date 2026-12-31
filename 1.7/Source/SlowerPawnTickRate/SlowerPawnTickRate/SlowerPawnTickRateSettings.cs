using System;
using UnityEngine;
using Verse;

namespace SlowerPawnTickRate
{
    public class SlowerPawnTickRateSettings : ModSettings
    {
        public bool debugLog = false;
        public bool showExperimental = false;

        public bool applyToSlaves = false;
        public int slaveTickSlowdown = 10;

        public bool applyToAnimals = false;
        public int animalTickSlowdown = 5;

        public bool applyToAllPawns = true;
        public int pawnTickSlowdown = 10;

        public bool applyToThings = false;
        public int thingTickSlowdown = 5;

        public bool applyToWorldObjects = false;
        public int worldObjectTickSlowdown = 5;



        public override void ExposeData()
        {
            Scribe_Values.Look(ref applyToSlaves, "applyToSlaves", false);
            Scribe_Values.Look(ref slaveTickSlowdown, "slaveTickSlowdown", 10);

            Scribe_Values.Look(ref applyToAnimals, "applyToAnimals", false);
            Scribe_Values.Look(ref animalTickSlowdown, "animalTickSlowdown", 5);

            Scribe_Values.Look(ref applyToAllPawns, "applyToAllPawns", true);
            Scribe_Values.Look(ref pawnTickSlowdown, "pawnTickSlowdown", 10);

            Scribe_Values.Look(ref applyToThings, "applyToThings", false);
            Scribe_Values.Look(ref thingTickSlowdown, "thingTickSlowdown", 5);

            Scribe_Values.Look(ref applyToWorldObjects, "applyToWorldObjects", false);
            Scribe_Values.Look(ref worldObjectTickSlowdown, "worldObjectTickSlowdown", 5);

            Scribe_Values.Look(ref debugLog, "debugLog", false);
            Scribe_Values.Look(ref showExperimental, "showExperimental", false);
        }

        public void DoSettingsWindowContents(Rect inRect)
        {
            Listing_Standard listing = new Listing_Standard();
            listing.Begin(inRect);

            listing.Label("SlowerPawnTickRate.PawnTickSlowdownLabel".Translate().Colorize(ColoredText.TipSectionTitleColor));

            // All pawns (mutually exclusive with slaves/animals)
            bool prevApplyToAll = applyToAllPawns;
            listing.CheckboxLabeled("SlowerPawnTickRate.ApplyToAllPawns".Translate(), ref applyToAllPawns);
            if (applyToAllPawns && !prevApplyToAll)
            {
                applyToSlaves = false;
                applyToAnimals = false;
            }

            if (applyToAllPawns)
            {
                listing.Label("SlowerPawnTickRate.AllPawnMultiplier".Translate(pawnTickSlowdown));
                pawnTickSlowdown = (int)listing.Slider(pawnTickSlowdown, 1f, 20f);
                pawnTickSlowdown = Mathf.Clamp(pawnTickSlowdown, 1, 20);
            }

            // Slaves
            bool prevApplyToSlaves = applyToSlaves;
            listing.CheckboxLabeled("SlowerPawnTickRate.ApplyToSlaves".Translate(), ref applyToSlaves);
            if (applyToSlaves && !prevApplyToSlaves)
            {
                applyToAllPawns = false;
            }

            if (applyToSlaves)
            {
                listing.Label("SlowerPawnTickRate.SlaveMultiplier".Translate(slaveTickSlowdown));
                slaveTickSlowdown = (int)listing.Slider(slaveTickSlowdown, 1f, 20f);
                slaveTickSlowdown = Mathf.Clamp(slaveTickSlowdown, 1, 20);
            }

            // Animals
            bool prevApplyToAnimals = applyToAnimals;
            listing.CheckboxLabeled("SlowerPawnTickRate.ApplyToAnimals".Translate(), ref applyToAnimals);
            if (applyToAnimals && !prevApplyToAnimals)
            {
                applyToAllPawns = false;
            }

            if (applyToAnimals)
            {
                listing.Label("SlowerPawnTickRate.AnimalMultiplier".Translate(animalTickSlowdown));
                animalTickSlowdown = (int)listing.Slider(animalTickSlowdown, 1f, 20f);
                animalTickSlowdown = Mathf.Clamp(animalTickSlowdown, 1, 20);
            }

            // Button Row: Reset + Experimental
            listing.Label(" ");
            Rect buttonRow = new Rect(0f, listing.CurHeight, inRect.width, 30f);
            float buttonWidth = 180f;

            if (Widgets.ButtonText(new Rect(buttonRow.x, buttonRow.y, buttonWidth, 29f), "SlowerPawnTickRate.ResetButton".Translate()))
            {
                debugLog = false;
                showExperimental = false;

                applyToSlaves = false;
                slaveTickSlowdown = 10;

                applyToAnimals = false;
                animalTickSlowdown = 5;

                applyToAllPawns = true;
                pawnTickSlowdown = 10;

                applyToThings = false;
                thingTickSlowdown = 5;

                applyToWorldObjects = false;
                worldObjectTickSlowdown = 5;
            }

            bool prevShowExperimental = showExperimental;

            if (Widgets.ButtonText(new Rect(buttonRow.x + buttonWidth + 10f, buttonRow.y, buttonWidth, 29f), "SlowerPawnTickRate.ExperimentalToggle".Translate()))
            {
                showExperimental = !showExperimental;

                if (!showExperimental && prevShowExperimental)
                {
                    // Reset experimental settings
                    debugLog = false;
                    applyToThings = false;
                    thingTickSlowdown = 5;
                    applyToWorldObjects = false;
                    worldObjectTickSlowdown = 5;
                }
            }


            listing.Gap(40f); // Adjust for button spacing
            
            // Experimental Section
            if (showExperimental)
            {
                // Debug log

                listing.CheckboxLabeled("SlowerPawnTickRate.DebugLog".Translate(), ref debugLog);

                // Thing section
                listing.Label(" ");
                listing.Label("SlowerPawnTickRate.ThingSectionLabel".Translate().Colorize(ColoredText.TipSectionTitleColor));
                listing.CheckboxLabeled("SlowerPawnTickRate.ApplyToThings".Translate(), ref applyToThings);
                if (applyToThings)
                {
                    listing.Label("SlowerPawnTickRate.ThingMultiplier".Translate(thingTickSlowdown));
                    thingTickSlowdown = (int)listing.Slider(thingTickSlowdown, 1f, 20f);
                    thingTickSlowdown = Mathf.Clamp(thingTickSlowdown, 1, 20);
                }

                // World objects
                listing.Label(" ");
                listing.Label("SlowerPawnTickRate.WorldObjectSectionLabel".Translate().Colorize(ColoredText.TipSectionTitleColor));
                listing.CheckboxLabeled("SlowerPawnTickRate.ApplyToWorldObjects".Translate(), ref applyToWorldObjects);
                if (applyToWorldObjects)
                {
                    listing.Label("SlowerPawnTickRate.WorldObjectMultiplier".Translate(worldObjectTickSlowdown));
                    worldObjectTickSlowdown = (int)listing.Slider(worldObjectTickSlowdown, 1f, 20f);
                    worldObjectTickSlowdown = Mathf.Clamp(worldObjectTickSlowdown, 1, 20);
                }
            }

            listing.End();
        }
    }
}
