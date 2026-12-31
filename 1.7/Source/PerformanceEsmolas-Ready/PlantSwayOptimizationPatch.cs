using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using System.Collections.Generic;

namespace PerformanceEsmolas
{
    [HarmonyPatch(typeof(GlobalTextureAtlasManager), nameof(GlobalTextureAtlasManager.BakeStaticAtlases))]
    public static class GlobalTextureAtlasManager_BakeStaticAtlases_Patch
    {
        public static void Prefix()
        {
            if (!PerformanceEsmolasMod.settings.enablePlantSwayOptimization)
            {
                return;
            }

            foreach (ThingDef def in DefDatabase<ThingDef>.AllDefsListForReading)
            {
                if (def.category == ThingCategory.Plant && def.plant != null && def.drawerType != DrawerType.RealtimeOnly)
                {
                    TextureAtlasGroup textureAtlasGroup = def.category.ToAtlasGroup();

                    def.plant.leaflessGraphic?.TryInsertIntoAtlas(textureAtlasGroup);
                    def.plant.immatureGraphic?.TryInsertIntoAtlas(textureAtlasGroup);
                    def.plant.pollutedGraphic?.TryInsertIntoAtlas(textureAtlasGroup);
                    def.plant.leaflessImmatureGraphic?.TryInsertIntoAtlas(textureAtlasGroup);
                    def.plant.snowOverlayGraphic?.TryInsertIntoAtlas(textureAtlasGroup);
                    def.plant.leaflessSnowOverlayGraphic?.TryInsertIntoAtlas(textureAtlasGroup);
                    def.plant.immatureSnowOverlayGraphic?.TryInsertIntoAtlas(textureAtlasGroup);
                }
                else if (def.graphicData != null && def.graphicData.shaderType != null && def.graphicData.shaderType.defName == "TransparentPlant")
                {
                    def.graphic?.TryInsertIntoAtlas(TextureAtlasGroup.Plant);
                }
            }
        }
    }

    [StaticConstructorOnStartup]
    public static class WindManager_Optimization_Bootstrapper
    {
        static WindManager_Optimization_Bootstrapper()
        {
            if (PerformanceEsmolasMod.settings.enablePlantSwayOptimization)
            {
                LongEventHandler.QueueLongEvent(WindManager_Optimization_Patcher.OptimizeMaterialsList, "InitializingPlantSwayOptimization", false, null);
            }
        }
    }

    public static class WindManager_Optimization_Patcher
    {
        public static void OptimizeMaterialsList()
        {
            var materialListField = AccessTools.Field(typeof(WindManager), "plantMaterials");
            if (materialListField == null) return;

            var activeMaterials = (List<Material>)materialListField.GetValue(null);
            if (activeMaterials == null) return;

            var optimizedMaterials = new List<Material>(activeMaterials);
            optimizedMaterials.RemoveAll(mat => mat == null || !mat.name.Contains("TextureAtlas"));

            materialListField.SetValue(null, optimizedMaterials);
        }
    }
}
