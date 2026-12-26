using Colossal.Serialization.Entities;
using Game;
using Game.Serialization;
using Game.Simulation;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.Scripting;

namespace SnowBrush.Systems
{
    public partial class SnowBrushSystem : GameSystemBase, IDefaultSerializable, ISerializable, IPostDeserialize
    {
        public const int kTexSize = 4096;
        private const int kPixelCount = kTexSize * kTexSize;
        private const int kVanillaTexSize = 1024;
        private const int kVanillaPixelCount = kVanillaTexSize * kVanillaTexSize;
        private const int kTileShift = 6; // 64x64 texels per tile -> 64x64 tiles
        private const int kTileGridSize = kTexSize >> kTileShift; // 64
        private const int kTileCount = kTileGridSize * kTileGridSize;
        private const int TileSize = 1 << kTileShift;
        private const int Paint = 1;
        private const int Erase = 2;
        private const int Weather = 4;
        private const int SettingsChanged = 8;
        private const int AllDirty = Paint | Erase | Weather | SettingsChanged;

        private SnowSystem m_SnowSystem;
        private TerrainSystem m_TerrainSystem;
        private NativeArray<ushort> m_PaintedSnow;
        private NativeArray<byte> m_EraseMask;
        private NativeArray<byte> m_ActiveTiles;
        private NativeArray<byte> m_Changes;
        private JobHandle m_ObjectReaders;
        private int m_Layers;
        private int m_Dirty;
        private float m_NextUploadTime;

        internal bool HasEdits => m_Layers != 0;
        internal NativeArray<ushort> PaintedSnow => m_PaintedSnow;
        internal NativeArray<byte> EraseMask => m_EraseMask;
        internal NativeArray<byte> ActiveTiles => m_ActiveTiles;
        internal void AddObjectReader(JobHandle handle) => m_ObjectReaders = handle;

        internal static bool ValidArea(float2 offset, float2 size) =>
            math.all(math.isfinite(offset)) && math.all(math.isfinite(size)) && math.all(size > 0f);

        [Preserve]
        protected override void OnCreate()
        {
            base.OnCreate();
            m_SnowSystem = World.GetOrCreateSystemManaged<SnowSystem>();
            m_TerrainSystem = World.GetOrCreateSystemManaged<TerrainSystem>();
            RenderPipelineManager.beginContextRendering += RenderSnowDecal;
        }

        private void EnsurePaintBuffers()
        {
            if (!m_PaintedSnow.IsCreated) m_PaintedSnow = new NativeArray<ushort>(kPixelCount, Allocator.Persistent);
            if (!m_EraseMask.IsCreated) m_EraseMask = new NativeArray<byte>(kPixelCount, Allocator.Persistent);
            if (!m_ActiveTiles.IsCreated) m_ActiveTiles = new NativeArray<byte>(kTileCount, Allocator.Persistent);
            if (!m_Changes.IsCreated) m_Changes = new NativeArray<byte>(kTileCount, Allocator.Persistent);
        }

        [Preserve]
        protected override void OnDestroy()
        {
            RenderPipelineManager.beginContextRendering -= RenderSnowDecal;
            ResetBuffers();
            base.OnDestroy();
        }

        protected override void OnGameLoadingComplete(Purpose purpose, GameMode mode)
        {
            base.OnGameLoadingComplete(purpose, mode);
            if (!mode.IsGameOrEditor() && m_PaintedSnow.IsCreated) ResetBuffers();
        }

        public void ClearAllPaintedSnow()
        {
            if (!m_PaintedSnow.IsCreated) return;
            ResetBuffers();
            Mod.Log.Info("Cleared the brush layer and erase mask.");
        }

        private void ResetBuffers()
        {
            m_ObjectReaders.Complete();
            m_ObjectReaders = default;
            m_Layers = m_Dirty = 0;
            m_NextUploadTime = 0;
            RestoreGlobalSnowMap();
            ReleaseDecal();
            m_DirtyMin = kTexSize;
            m_DirtyMax = -1;
            DestroyTexture(ref m_TerrainPatch);
            DestroyTexture(ref m_TerrainTexture);
            DestroyTexture(ref m_GlobalTexture);
            // Request() owns its data. An old request cannot write into the next city's cache.
            m_ReadbackPending = m_HasWeather = m_WarnedReadback = false;
            m_ReadbackRequest = default;
            m_NextReadbackTime = 0;
            m_LastSnowVersion = 0;
            if (m_VanillaSnowCache.IsCreated) m_VanillaSnowCache.Dispose();
            if (m_PaintedSnow.IsCreated) m_PaintedSnow.Dispose();
            if (m_EraseMask.IsCreated) m_EraseMask.Dispose();
            if (m_ActiveTiles.IsCreated) m_ActiveTiles.Dispose();
            if (m_Changes.IsCreated) m_Changes.Dispose();
        }

        public void RequestRecomposite()
        {
            if (HasEdits) m_Dirty |= SettingsChanged;
        }

        [Preserve]
        protected override void OnUpdate()
        {
            if (!HasEdits)
            {
                if (m_PaintedSnow.IsCreated && UnityEngine.Time.realtimeSinceStartup >= m_NextUploadTime)
                    ResetBuffers();
                return;
            }
            if (!ValidArea(m_TerrainSystem.playableOffset, m_TerrainSystem.playableArea)) return;

            float now = UnityEngine.Time.realtimeSinceStartup;
            UpdateWeather(now);
            if (m_Dirty != 0 && now >= m_NextUploadTime)
            {
                m_NextUploadTime = now + 1f / 30f;
                bool useDecal = (m_Layers & Paint) != 0 && (Mod.Settings?.CoverBuildingLots ?? true);
                if (useDecal)
                {
                    EnsureDecalResources();
                    useDecal = m_DecalMaterial != null && m_DecalBoxMesh != null;
                    if (useDecal && ((m_Dirty & Paint) != 0 || m_DecalTexture == null))
                        UploadDecal();
                }
                else if (m_DecalInitAttempted)
                {
                    ReleaseDecal();
                }

                // Preserve the game's original high quality terrain sampling when decals alone suffice.
                bool needTerrain = (m_Layers & Erase) != 0 || (!useDecal && (m_Layers & Paint) != 0);
                if (!needTerrain && m_TerrainTexture != null)
                {
                    DestroyTexture(ref m_TerrainTexture);
                    DestroyTexture(ref m_TerrainPatch);
                }
                if (m_HasWeather)
                    CompositeSnowMaps(useDecal, needTerrain);
                m_DirtyMin = kTexSize;
                m_DirtyMax = -1;
                m_Dirty = 0;
            }

            if (m_GlobalTexture != null) Shader.SetGlobalTexture(s_SnowMapId, m_GlobalTexture);
            if (m_TerrainTexture != null)
            {
                var surface = TerrainSurface.GetValidSurface();
                if (surface != null && surface.material != null)
                    surface.material.SetTexture(s_SnowMapId, m_TerrainTexture);
            }
        }

        private static Texture2D CreateTexture(int size, GraphicsFormat format, string name)
        {
            return new Texture2D(size, size, format, TextureCreationFlags.None)
            {
                name = name, hideFlags = HideFlags.DontSave,
                wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
            };
        }

        private static void DestroyTexture(ref Texture2D texture)
        {
            if (texture != null) UnityEngine.Object.Destroy(texture);
            texture = null;
        }

        // TerrainRenderSystem binds its own map on every PreCulling pass before this system.
        // Stop overriding the terrain when the layer is released. Its shader treats _SnowMap
        // as a runtime uniform, so reading it back as a material property logs a Unity error.
        // Only the global binding needs an explicit restore while simulation is paused.
        private void RestoreGlobalSnowMap()
        {
            if (m_GlobalTexture != null && Shader.GetGlobalTexture(s_SnowMapId) == m_GlobalTexture)
                Shader.SetGlobalTexture(s_SnowMapId, m_SnowSystem?.SnowDepth);
        }

        private static readonly int s_SnowMapId = Shader.PropertyToID("_SnowMap");
        private NativeArray<SnowSystem.ushort2> m_VanillaSnowCache;
        private Texture2D m_TerrainTexture;
        private Texture2D m_GlobalTexture;
        private AsyncGPUReadbackRequest m_ReadbackRequest;
        private bool m_ReadbackPending;
        private bool m_HasWeather;
        private bool m_WarnedReadback;
        private uint m_LastSnowVersion;
        private float m_NextReadbackTime;

        private unsafe void UpdateWeather(float now)
        {
            if (m_ReadbackPending)
            {
                if (!m_ReadbackRequest.done) return;
                m_ReadbackPending = false;
                if (!m_ReadbackRequest.hasError)
                {
                    var data = m_ReadbackRequest.GetData<SnowSystem.ushort2>();
                    if (data.Length == kVanillaPixelCount)
                    {
                        if (!m_VanillaSnowCache.IsCreated)
                            m_VanillaSnowCache = new NativeArray<SnowSystem.ushort2>(kVanillaPixelCount, Allocator.Persistent);
                        if (!m_HasWeather || UnsafeUtility.MemCmp(data.GetUnsafeReadOnlyPtr(),
                                m_VanillaSnowCache.GetUnsafeReadOnlyPtr(), data.Length * UnsafeUtility.SizeOf<SnowSystem.ushort2>()) != 0)
                        {
                            data.CopyTo(m_VanillaSnowCache);
                            if (!m_HasWeather) Mod.Log.Info("Vanilla snow map ready (1024x1024).");
                            m_HasWeather = true;
                            m_Dirty |= Weather;
                        }
                    }
                }
                else
                {
                    // Retry even if the simulation is paused and the source version stays fixed.
                    m_LastSnowVersion = unchecked(m_SnowSystem.LastSystemVersion - 1);
                    WarnReadback();
                }
            }

            if (now < m_NextReadbackTime || (m_HasWeather && m_LastSnowVersion == m_SnowSystem.LastSystemVersion))
                return;
            m_NextReadbackTime = now + 0.75f;
            var source = m_SnowSystem.SnowDepth;
            if (source == null || !source.IsCreated()) return;
            if (!SystemInfo.supportsAsyncGPUReadback || source.width != kVanillaTexSize || source.height != kVanillaTexSize ||
                source.graphicsFormat != GraphicsFormat.R16G16_UNorm)
            {
                WarnReadback();
                return;
            }
            m_LastSnowVersion = m_SnowSystem.LastSystemVersion;
            m_ReadbackRequest = AsyncGPUReadback.Request(source, 0);
            m_ReadbackPending = true;
        }

        private void WarnReadback()
        {
            if (m_WarnedReadback) return;
            m_WarnedReadback = true;
            Mod.Log.Warn("Cannot read the vanilla snow map. Keeping the last valid map and retrying.");
        }
    }
}
