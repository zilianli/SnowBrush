using System.Collections.Generic;
using Colossal;
using SnowBrush.Systems;

namespace SnowBrush
{
    public class LocaleEN : IDictionarySource
    {
        private readonly Setting m_Setting;

        public LocaleEN(Setting setting)
        {
            m_Setting = setting;
        }

        public IEnumerable<KeyValuePair<string, string>> ReadEntries(IList<IDictionaryEntryError> errors, Dictionary<string, int> indexCounts)
        {
            return new Dictionary<string, string>
            {
                // Prefab name & description in toolbar
                { $"Assets.NAME[{SnowBrushPrefabSystem.PrefabName}]", "Snow Brush" },
                { $"Assets.DESCRIPTION[{SnowBrushPrefabSystem.PrefabName}]", "Hold the left button to build up snow. Right-click to remove it. With natural snow removal enabled, further erasing hides weather snow in that area until you paint there again or clear the brush layer." },

                // Mod Settings
                { m_Setting.GetSettingsLocaleID(), "Snow Brush" },
                { m_Setting.GetOptionTabLocaleID(Setting.MainSection), "Main" },
                { m_Setting.GetOptionGroupLocaleID(Setting.BrushGroup), "Brush Settings" },
                { m_Setting.GetOptionGroupLocaleID(Setting.MaintenanceGroup), "Maintenance" },

                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.AccumulationRate)), "Snow Accumulation Rate" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.AccumulationRate)), "Controls how quickly snow builds up and thickens while painting." },

                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.MaxSnowDepth)), "Maximum Snow Accumulation" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.MaxSnowDepth)), "Maximum snow thickness that can be accumulated by painting (100% = full vanilla snow depth scale)." },

                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.AllowEraseVanillaSnow)), "Allow Right-Click to Hide Natural Snow" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.AllowEraseVanillaSnow)), "After the painted layer is gone, continued erasing masks natural snow. The mask is saved with the city and also affects future snowfall. Turn this off to erase only painted snow." },

                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.CoverBuildingLots)), "Cover Building Lots & Surfaces" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.CoverBuildingLots)), "Project snow onto ground surfaces, parking lots and yards. Turn this off to use terrain shading only on the ground. Edges can shift slightly in that mode." },

                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.CoverRoads)), "Also Cover Roads & Driveways" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.CoverRoads)), "Requires lot coverage. Adds snow to compatible road surfaces without changing traffic or snow removal services." },

                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.ToolbarCategory)), "Toolbar Location" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.ToolbarCategory)), "Choose which Landscaping toolbar tab contains the Snow Brush. Auto prefers the Terrain Materials / Ground Painting tab, falling back to Surfaces or Terraforming." },
                { m_Setting.GetEnumValueLocaleID(ToolbarCategoryOption.Auto), "Auto (Terrain Materials / Surfaces)" },
                { m_Setting.GetEnumValueLocaleID(ToolbarCategoryOption.TerrainMaterials), "Terrain Materials" },
                { m_Setting.GetEnumValueLocaleID(ToolbarCategoryOption.Surfaces), "Surfaces" },
                { m_Setting.GetEnumValueLocaleID(ToolbarCategoryOption.Terraforming), "Terraforming" },

                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.ClearAllSnow)), "Clear All Painted Snow" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.ClearAllSnow)), "Remove all painted snow and natural snow masks from this city. The weather simulation is unchanged." },
                { m_Setting.GetOptionWarningLocaleID(nameof(Setting.ClearAllSnow)), "Clear all painted snow and erase masks in this city? This cannot be undone." },
            };
        }

        public void Unload()
        {
        }
    }

    public class LocaleZH_HANS : IDictionarySource
    {
        private readonly Setting m_Setting;

        public LocaleZH_HANS(Setting setting)
        {
            m_Setting = setting;
        }

        public IEnumerable<KeyValuePair<string, string>> ReadEntries(IList<IDictionaryEntryError> errors, Dictionary<string, int> indexCounts)
        {
            return new Dictionary<string, string>
            {
                // Prefab name & description in toolbar
                { $"Assets.NAME[{SnowBrushPrefabSystem.PrefabName}]", "雪地笔刷" },
                { $"Assets.DESCRIPTION[{SnowBrushPrefabSystem.PrefabName}]", "按住左键堆积雪层，右键擦除。若启用自然雪擦除，继续右键会在该区域留下遮罩，重新涂雪或清空笔刷图层即可恢复。" },

                // Mod Settings
                { m_Setting.GetSettingsLocaleID(), "雪地笔刷 (Snow Brush)" },
                { m_Setting.GetOptionTabLocaleID(Setting.MainSection), "常规" },
                { m_Setting.GetOptionGroupLocaleID(Setting.BrushGroup), "笔刷设置" },
                { m_Setting.GetOptionGroupLocaleID(Setting.MaintenanceGroup), "维护" },

                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.AccumulationRate)), "积雪堆积速度" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.AccumulationRate)), "控制涂抹时雪层覆盖和堆积增厚的速度倍率。" },

                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.MaxSnowDepth)), "最大积雪厚度" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.MaxSnowDepth)), "控制笔刷能够堆积的最大雪层厚度（100% 对应游戏原版最大雪深比例）。" },

                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.AllowEraseVanillaSnow)), "允许右键隐藏自然积雪" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.AllowEraseVanillaSnow)), "手绘雪擦完后，继续右键会隐藏该处的自然积雪。遮罩随存档保存，今后下雪时仍然生效。关闭后右键只擦手绘雪。" },

                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.CoverBuildingLots)), "覆盖建筑周边地皮与停车场" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.CoverBuildingLots)), "在地面、停车场和建筑院落上投射雪层。关闭后地面改用原版地形着色，笔触边缘可能略有偏移。" },

                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.CoverRoads)), "同时覆盖道路与出入口路面" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.CoverRoads)), "需先开启地皮覆盖。让支持的道路表面也显示雪层，不改变交通或除雪服务。" },

                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.ToolbarCategory)), "工具栏位置" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.ToolbarCategory)), "选择雪地笔刷显示在景观菜单的哪个标签页中。默认优先放入地皮/地表材质绘制栏，如不存在则回退至表面或地形栏。" },
                { m_Setting.GetEnumValueLocaleID(ToolbarCategoryOption.Auto), "自动（优先地皮绘制栏）" },
                { m_Setting.GetEnumValueLocaleID(ToolbarCategoryOption.TerrainMaterials), "地皮 / 地表材质栏" },
                { m_Setting.GetEnumValueLocaleID(ToolbarCategoryOption.Surfaces), "表面地皮栏" },
                { m_Setting.GetEnumValueLocaleID(ToolbarCategoryOption.Terraforming), "地形整地栏" },

                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.ClearAllSnow)), "清除所有涂抹的雪" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.ClearAllSnow)), "清除本城的全部手绘雪和自然雪遮罩，恢复天气决定的积雪显示。" },
                { m_Setting.GetOptionWarningLocaleID(nameof(Setting.ClearAllSnow)), "确定要清除本城所有手绘雪和擦除遮罩吗？此操作无法撤销。" },
            };
        }

        public void Unload()
        {
        }
    }

    public class LocaleZH_HANT : IDictionarySource
    {
        private readonly Setting m_Setting;

        public LocaleZH_HANT(Setting setting)
        {
            m_Setting = setting;
        }

        public IEnumerable<KeyValuePair<string, string>> ReadEntries(IList<IDictionaryEntryError> errors, Dictionary<string, int> indexCounts)
        {
            return new Dictionary<string, string>
            {
                // Prefab name & description in toolbar
                { $"Assets.NAME[{SnowBrushPrefabSystem.PrefabName}]", "雪地筆刷" },
                { $"Assets.DESCRIPTION[{SnowBrushPrefabSystem.PrefabName}]", "按住左鍵堆積雪層，右鍵擦除。若啟用自然雪擦除，繼續右鍵會在該區域留下遮罩，重新塗雪或清空筆刷圖層即可恢復。" },

                // Mod Settings
                { m_Setting.GetSettingsLocaleID(), "雪地筆刷 (Snow Brush)" },
                { m_Setting.GetOptionTabLocaleID(Setting.MainSection), "一般" },
                { m_Setting.GetOptionGroupLocaleID(Setting.BrushGroup), "筆刷設定" },
                { m_Setting.GetOptionGroupLocaleID(Setting.MaintenanceGroup), "維護" },

                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.AccumulationRate)), "積雪堆積速度" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.AccumulationRate)), "控制塗抹時雪層覆蓋與堆積增厚的速度倍率。" },

                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.MaxSnowDepth)), "最大積雪厚度" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.MaxSnowDepth)), "控制筆刷能夠堆積的最大雪層厚度（100% 對應遊戲原版最大雪深比例）。" },

                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.AllowEraseVanillaSnow)), "允許右鍵隱藏自然積雪" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.AllowEraseVanillaSnow)), "手繪雪擦完後，繼續右鍵會隱藏該處的自然積雪。遮罩隨存檔儲存，往後降雪時仍然生效。關閉後右鍵只擦手繪雪。" },

                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.CoverBuildingLots)), "覆蓋建築周邊地皮與停車場" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.CoverBuildingLots)), "在地面、停車場和建築庭院上投射雪層。關閉後地面改用原版地形著色，筆觸邊緣可能略有偏移。" },

                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.CoverRoads)), "同時覆蓋道路與出入口路面" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.CoverRoads)), "需先開啟地皮覆蓋。讓支援的道路表面也顯示雪層，不改變交通或除雪服務。" },

                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.ToolbarCategory)), "工具列位置" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.ToolbarCategory)), "選擇雪地筆刷顯示在景觀選單的哪個分頁中。預設優先放入地皮/地表材質繪製列。" },
                { m_Setting.GetEnumValueLocaleID(ToolbarCategoryOption.Auto), "自動（優先地皮繪製列）" },
                { m_Setting.GetEnumValueLocaleID(ToolbarCategoryOption.TerrainMaterials), "地皮 / 地表材質列" },
                { m_Setting.GetEnumValueLocaleID(ToolbarCategoryOption.Surfaces), "表面地皮列" },
                { m_Setting.GetEnumValueLocaleID(ToolbarCategoryOption.Terraforming), "地形整地列" },

                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.ClearAllSnow)), "清除所有塗抹的雪" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.ClearAllSnow)), "清除本城的全部手繪雪和自然雪遮罩，恢復天氣決定的積雪顯示。" },
                { m_Setting.GetOptionWarningLocaleID(nameof(Setting.ClearAllSnow)), "確定要清除本城所有手繪雪和擦除遮罩嗎？此操作無法復原。" },
            };
        }

        public void Unload()
        {
        }
    }
}
