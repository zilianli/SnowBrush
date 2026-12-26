using Game.Simulation;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace SnowBrush.Systems
{
    public partial class SnowBrushSystem
    {
        private Texture2D m_TerrainPatch;
        private int2 m_DirtyMin = new int2(kTexSize);
        private int2 m_DirtyMax = new int2(-1);

        private void CompositeSnowMaps(bool useDecal, bool needTerrain)
        {
            bool terrainDirty = needTerrain && (m_TerrainTexture == null || !useDecal ||
                (m_Dirty & (Weather | Erase | SettingsChanged)) != 0);
            bool globalDirty = m_GlobalTexture == null || (m_Dirty & (Weather | Paint | Erase)) != 0;
            JobHandle terrain = default;
            JobHandle global = default;
            bool patchTerrain = terrainDirty && m_TerrainTexture != null &&
                (m_Dirty & (Weather | SettingsChanged)) == 0 && math.all(m_DirtyMin <= m_DirtyMax) &&
                (SystemInfo.copyTextureSupport & CopyTextureSupport.Basic) != 0;
            if (terrainDirty && !patchTerrain)
            {
                if (m_TerrainTexture == null)
                    m_TerrainTexture = CreateTexture(kTexSize, GraphicsFormat.R16G16_UNorm, "SnowBrush_TerrainSnowMap_4K");
                terrain = TerrainJob(m_TerrainTexture, int2.zero, useDecal);
            }
            if (globalDirty)
            {
                if (m_GlobalTexture == null)
                    m_GlobalTexture = CreateTexture(kVanillaTexSize, GraphicsFormat.R16G16_UNorm, "SnowBrush_GlobalSnowMap_1K");
                global = new CompositeGlobalSnowMapJob
                {
                    m_PaintedSnow = m_PaintedSnow, m_EraseMask = m_EraseMask, m_ActiveTiles = m_ActiveTiles,
                    m_VanillaSnow = m_VanillaSnowCache, m_Output = m_GlobalTexture.GetRawTextureData<SnowSystem.ushort2>()
                }.Schedule(kVanillaPixelCount, 2048);
            }
            JobHandle.CombineDependencies(terrain, global).Complete();
            if (patchTerrain)
            {
                if (m_TerrainPatch == null)
                    m_TerrainPatch = CreateTexture(PatchSize, GraphicsFormat.R16G16_UNorm, "SnowBrush_TerrainPatch");
                // A one-tile margin includes the maximum noise warp and the sampling footprint.
                int2 first = math.max(m_DirtyMin - TileSize, 0) / PatchSize * PatchSize;
                int2 last = math.min(m_DirtyMax + TileSize, kTexSize - 1);
                for (int y = first.y; y <= last.y; y += PatchSize)
                for (int x = first.x; x <= last.x; x += PatchSize)
                {
                    TerrainJob(m_TerrainPatch, new int2(x, y), useDecal).Complete();
                    m_TerrainPatch.Apply(false, false);
                    Graphics.CopyTexture(m_TerrainPatch, 0, 0, 0, 0, PatchSize, PatchSize, m_TerrainTexture, 0, 0, x, y);
                }
            }
            else if (terrainDirty) m_TerrainTexture.Apply(false, false);
            if (globalDirty) m_GlobalTexture.Apply(false, false);
        }

        private JobHandle TerrainJob(Texture2D texture, int2 offset, bool useDecal)
        {
            int size = texture.width;
            return new CompositeTerrainSnowMapJob
            {
                m_PaintedSnow = m_PaintedSnow, m_EraseMask = m_EraseMask, m_ActiveTiles = m_ActiveTiles,
                m_VanillaSnow = m_VanillaSnowCache, m_UseDecalForGround = useDecal,
                m_Offset = offset, m_Size = size, m_Output = texture.GetRawTextureData<SnowSystem.ushort2>()
            }.Schedule(size * size, 4096);
        }
    }
}
