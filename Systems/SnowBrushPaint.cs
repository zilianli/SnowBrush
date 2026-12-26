using Colossal.Mathematics;
using Game.Prefabs;
using Game.Tools;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;

namespace SnowBrush.Systems
{
    public partial class SnowBrushSystem
    {
        private void ScanTiles(int2 start, int width, int count, bool all)
        {
            new ScanTilesJob
            {
                m_PaintedSnow = m_PaintedSnow, m_EraseMask = m_EraseMask,
                m_Tiles = m_ActiveTiles, m_Changes = m_Changes,
                m_Start = start, m_Width = width, m_All = all
            }.Schedule(count, 4).Complete();

            int flags = 0;
            for (int i = 0; i < kTileCount && flags != (Paint | Erase); i++)
                flags |= m_ActiveTiles[i];
            m_Layers = flags;
        }

        public void ApplyBrush(
            Brush brush,
            Entity brushPrefabEntity,
            ref ComponentLookup<BrushData> brushDataLookup,
            ref BufferLookup<BrushCell> brushCellsLookup)
        {
            if (!brushDataLookup.HasComponent(brushPrefabEntity) || !brushCellsLookup.HasBuffer(brushPrefabEntity))
                return;

            BrushData brushData = brushDataLookup[brushPrefabEntity];
            DynamicBuffer<BrushCell> brushCells = brushCellsLookup[brushPrefabEntity];
            if (!SnowBrushMath.ValidBrush(brushData.m_Resolution, brushCells.Length, brush.m_Strength,
                    brush.m_Size, brush.m_Angle, brush.m_Position.xz))
                return;

            bool allowErase = Mod.Settings?.AllowEraseVanillaSnow ?? true;
            if (brush.m_Strength < 0f && !allowErase && (m_Layers & Paint) == 0)
                return;
            float2 areaOffset = m_TerrainSystem.playableOffset;
            float2 areaSize = m_TerrainSystem.playableArea;
            if (!ValidArea(areaOffset, areaSize)) return;

            float2 cellSize = areaSize / kTexSize;
            float2 invCellSize = kTexSize / areaSize;
            Bounds2 bounds = ToolUtils.GetBounds(brush);
            if (math.any(bounds.max < areaOffset) || math.any(bounds.min >= areaOffset + areaSize))
                return;
            int2 min = (int2)math.floor((bounds.min - areaOffset) * invCellSize);
            int2 max = (int2)math.floor((bounds.max - areaOffset) * invCellSize);
            bool single = brush.m_Size < math.cmin(cellSize) * 1.5f;
            if (single)
            {
                min = max = (int2)math.floor((brush.m_Position.xz - areaOffset) * invCellSize);
                if (math.any(min < 0) || math.any(min >= kTexSize)) return;
            }
            int4 coords = math.clamp(new int4(min, max), 0, kTexSize - 1);
            int2 first = coords.xy >> kTileShift;
            int2 size = (coords.zw >> kTileShift) - first + 1;
            int count = size.x * size.y;
            if (math.any(size <= 0)) return;

            float rate = Mod.Settings?.AccumulationRate ?? 1f;
            float limit = Mod.Settings?.MaxSnowDepth ?? 1f;
            rate = math.isfinite(rate) ? math.clamp(rate, 0.25f, 4f) : 1f;
            limit = math.isfinite(limit) ? math.clamp(limit, 0.1f, 1f) : 1f;
            quaternion rot = quaternion.RotateY(brush.m_Angle);
            m_ObjectReaders.Complete();
            EnsurePaintBuffers();
            new ApplySnowBrushJob
            {
                m_Coords = coords, m_FirstTile = first, m_Width = size.x,
                m_AreaOffset = areaOffset, m_CellSize = cellSize,
                m_BrushPos = brush.m_Position.xz, m_InvSize = 1f / math.max(brush.m_Size, 0.001f),
                m_Right = math.mul(rot, new float3(1f, 0f, 0f)).xz,
                m_Forward = math.mul(rot, new float3(0f, 0f, 1f)).xz,
                m_BrushRes = brushData.m_Resolution, m_SinglePixel = single,
                m_Strength = math.clamp(brush.m_Strength, -1f, 1f) * rate,
                m_MaxSnowDepth = limit, m_AllowEraseVanilla = allowErase,
                m_BrushCells = brushCells.AsNativeArray(),
                m_PaintedSnow = m_PaintedSnow, m_EraseMask = m_EraseMask, m_Changes = m_Changes
            }.Schedule(count, 1).Complete();

            int changes = 0;
            for (int i = 0; i < count; i++) changes |= m_Changes[i];
            if (changes == 0)
            {
                // Do not allocate 48 MiB repeatedly while dragging an empty or very faint brush.
                if (!HasEdits) m_NextUploadTime = UnityEngine.Time.realtimeSinceStartup + 2f;
                return;
            }
            if (!HasEdits) m_NextUploadTime = 0f;
            ScanTiles(first, size.x, count, false);
            if (m_Layers == 0)
            {
                ClearAllPaintedSnow();
                return;
            }

            m_Dirty |= changes;
            m_DirtyMin = math.min(m_DirtyMin, coords.xy);
            m_DirtyMax = math.max(m_DirtyMax, coords.zw);
        }
    }
}
