using Colossal.IO.AssetDatabase;
using Game.Modding;
using Game.Settings;
using Game.UI;
using SnowBrush.Systems;
using Unity.Entities;

namespace SnowBrush
{
    public enum ToolbarCategoryOption
    {
        Auto = 0,
        TerrainMaterials = 1,
        Surfaces = 2,
        Terraforming = 3,
    }

    [FileLocation(nameof(SnowBrush))]
    [SettingsUIGroupOrder(BrushGroup, MaintenanceGroup)]
    [SettingsUIShowGroupName(BrushGroup, MaintenanceGroup)]
    public class Setting : ModSetting
    {
        public const string MainSection = "Main";
        public const string BrushGroup = "Brush";
        public const string MaintenanceGroup = "Maintenance";

        public Setting(IMod mod) : base(mod)
        {
        }

        [SettingsUISection(MainSection, BrushGroup)]
        [SettingsUISlider(min = 0.25f, max = 4.0f, step = 0.25f, scalarMultiplier = 1, unit = Unit.kFloatTwoFractions)]
        public float AccumulationRate { get; set; } = 1.0f;

        [SettingsUISection(MainSection, BrushGroup)]
        [SettingsUISlider(min = 0.1f, max = 1.0f, step = 0.05f, scalarMultiplier = 100, unit = Unit.kPercentage)]
        public float MaxSnowDepth { get; set; } = 1.0f;

        [SettingsUISection(MainSection, BrushGroup)]
        public bool AllowEraseVanillaSnow { get; set; } = true;

        private bool m_CoverBuildingLots = true;

        [SettingsUISection(MainSection, BrushGroup)]
        public bool CoverBuildingLots
        {
            get => m_CoverBuildingLots;
            set
            {
                if (m_CoverBuildingLots != value)
                {
                    m_CoverBuildingLots = value;
                    var world = World.DefaultGameObjectInjectionWorld;
                    if (world != null && world.IsCreated) world.GetExistingSystemManaged<SnowBrushSystem>()?.RequestRecomposite();
                }
            }
        }

        [SettingsUISection(MainSection, BrushGroup)]
        [SettingsUIDisableByCondition(typeof(Setting), nameof(LotsDisabled))]
        public bool CoverRoads { get; set; } = false;

        public bool LotsDisabled() => !CoverBuildingLots;

        private ToolbarCategoryOption m_ToolbarCategory = ToolbarCategoryOption.Auto;

        [SettingsUISection(MainSection, BrushGroup)]
        public ToolbarCategoryOption ToolbarCategory
        {
            get => m_ToolbarCategory;
            set
            {
                if (m_ToolbarCategory != value)
                {
                    m_ToolbarCategory = value;
                    var world = World.DefaultGameObjectInjectionWorld;
                    if (world != null && world.IsCreated) world.GetExistingSystemManaged<SnowBrushPrefabSystem>()?.RequestCategoryRefresh();
                }
            }
        }

        [SettingsUISection(MainSection, MaintenanceGroup)]
        [SettingsUIButton]
        [SettingsUIConfirmation]
        [SettingsUIDisableByCondition(typeof(Setting), nameof(NoSnowToClear))]
        public bool ClearAllSnow
        {
            set
            {
                var world = World.DefaultGameObjectInjectionWorld;
                if (world != null && world.IsCreated) world.GetExistingSystemManaged<SnowBrushSystem>()?.ClearAllPaintedSnow();
            }
        }

        public bool NoSnowToClear()
        {
            var world = World.DefaultGameObjectInjectionWorld;
            return world == null || !world.IsCreated ||
                world.GetExistingSystemManaged<SnowBrushSystem>()?.HasEdits != true;
        }

        public override void SetDefaults()
        {
            AccumulationRate = 1.0f;
            MaxSnowDepth = 1.0f;
            AllowEraseVanillaSnow = true;
            CoverBuildingLots = true;
            CoverRoads = false;
            ToolbarCategory = ToolbarCategoryOption.Auto;
        }
    }
}
