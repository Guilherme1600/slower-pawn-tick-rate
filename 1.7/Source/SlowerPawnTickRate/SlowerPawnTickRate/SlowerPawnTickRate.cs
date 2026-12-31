using UnityEngine;
using Verse;

namespace SlowerPawnTickRate
{
    public class SlowerPawnTickRate : Mod
    {
        public static SlowerPawnTickRateSettings Settings;

        public SlowerPawnTickRate(ModContentPack content) : base(content)
        {
            Settings = GetSettings<SlowerPawnTickRateSettings>();
        }

        public override void DoSettingsWindowContents(Rect inRect)
        {
            Settings.DoSettingsWindowContents(inRect);
        }

        public override string SettingsCategory()
        {
            return "Slower Pawn Tick Rate";
        }
    }
}
