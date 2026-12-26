using System.IO;
using System.Reflection;
using Colossal.IO.AssetDatabase;
using Colossal.Logging;
using Colossal.UI;
using Game;
using Game.Modding;
using Game.Rendering;
using Game.SceneFlow;
using Game.Serialization;
using Game.Tools;
using SnowBrush.Systems;

namespace SnowBrush
{
    public class Mod : IMod
    {
        public const string ModId = "SnowBrush";
        public const string UiHostName = "snowbrush";

        public static ILog Log { get; } = LogManager.GetLogger($"{nameof(SnowBrush)}.{nameof(Mod)}").SetShowsErrorsInUI(false);

        public static Setting Settings { get; private set; }

        private string m_IconsPath;
        internal static bool IconRegistered { get; private set; }

        public void OnLoad(UpdateSystem updateSystem)
        {
            Log.Info("OnLoad 1.1.0");

            if (GameManager.instance.modManager.TryGetExecutableAsset(this, out var asset))
            {
                Log.Info($"Current mod asset at {asset.path}");
                string modDir = Path.GetDirectoryName(asset.path);
                if (!string.IsNullOrEmpty(modDir))
                {
                    m_IconsPath = Path.Combine(modDir, "Icons");
                }
            }
            else
            {
                string assemblyDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
                if (!string.IsNullOrEmpty(assemblyDir))
                {
                    m_IconsPath = Path.Combine(assemblyDir, "Icons");
                }
            }

            if (!string.IsNullOrEmpty(m_IconsPath) && Directory.Exists(m_IconsPath))
            {
                UIManager.defaultUISystem.AddHostLocation(UiHostName, m_IconsPath, false, 0);
                IconRegistered = true;
                Log.Info($"Registered UI icon host coui://{UiHostName} -> {m_IconsPath}");
            }
            else
            {
                Log.Warn($"Icons directory not found at '{m_IconsPath}'. Will use fallback vanilla icon.");
            }

            Settings = new Setting(this);
            Settings.RegisterInOptionsUI();

            GameManager.instance.localizationManager.AddSource("en-US", new LocaleEN(Settings));
            GameManager.instance.localizationManager.AddSource("zh-HANS", new LocaleZH_HANS(Settings));
            GameManager.instance.localizationManager.AddSource("zh-HANT", new LocaleZH_HANT(Settings));

            AssetDatabase.global.LoadSettings(ModId, Settings, new Setting(this));

            // 1. Register the Snow Brush TerraformingPrefab into the Surfaces / Terrain Materials toolbar
            updateSystem.UpdateAt<SnowBrushPrefabSystem>(SystemUpdatePhase.MainLoop);

            // 2. Intercept Temp Brush entities for our Snow Brush before ApplyBrushesSystem marks them Deleted
            updateSystem.UpdateBefore<SnowBrushApplySystem, ApplyBrushesSystem>(SystemUpdatePhase.ApplyTool);

            // Render-only overrides run after the game has prepared each map / batch.
            updateSystem.UpdateAfter<SnowBrushSystem, TerrainRenderSystem>(SystemUpdatePhase.PreCulling);
            updateSystem.UpdateAfter<SnowBrushObjectSystem, BatchDataSystem>(SystemUpdatePhase.Rendering);
            updateSystem.UpdateAfter<PostDeserialize<SnowBrushSystem>>(SystemUpdatePhase.Deserialize);
        }

        public void OnDispose()
        {
            Log.Info(nameof(OnDispose));

            if (Settings != null)
            {
                Settings.UnregisterInOptionsUI();
                Settings = null;
            }

            if (IconRegistered)
            {
                IconRegistered = false;
                UIManager.defaultUISystem.RemoveHostLocation(UiHostName);
                m_IconsPath = null;
            }
        }
    }
}
