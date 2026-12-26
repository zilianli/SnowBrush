using Game.Prefabs;
using Game.Simulation;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace SnowBrush.Systems
{
    public partial class SnowBrushSystem
    {
        // Each iteration owns one non-overlapping tile, including its result flag.
        [BurstCompile]
        private struct ApplySnowBrushJob : IJobParallelFor
        {
            public int4 m_Coords;
            public int2 m_FirstTile;
            public int m_Width;
            public float2 m_AreaOffset;
            public float2 m_CellSize;
            public float2 m_BrushPos;
            public float m_InvSize;
            public float2 m_Right;
            public float2 m_Forward;
            public int2 m_BrushRes;
            public float m_Strength;
            public float m_MaxSnowDepth;
            public bool m_SinglePixel;
            public bool m_AllowEraseVanilla;
            [ReadOnly] public NativeArray<BrushCell> m_BrushCells;
            [NativeDisableParallelForRestriction] public NativeArray<ushort> m_PaintedSnow;
            [NativeDisableParallelForRestriction] public NativeArray<byte> m_EraseMask;
            [WriteOnly] public NativeArray<byte> m_Changes;

            public void Execute(int index)
            {
                int2 tile = m_FirstTile + new int2(index % m_Width, index / m_Width);
                int2 start = math.max(m_Coords.xy, tile << kTileShift);
                int2 end = math.min(m_Coords.zw, ((tile + 1) << kTileShift) - 1);
                int changed = 0;
                for (int y = start.y; y <= end.y; y++)
                for (int x = start.x; x <= end.x; x++)
                {
                    float2 rel = m_AreaOffset + (new float2(x, y) + 0.5f) * m_CellSize - m_BrushPos;
                    float u = m_SinglePixel ? 0.5f : math.dot(rel, m_Right) * m_InvSize + 0.5f;
                    float v = m_SinglePixel ? 0.5f : math.dot(rel, m_Forward) * m_InvSize + 0.5f;
                    if (u < 0f || u > 1f || v < 0f || v > 1f)
                        continue;

                    // Bilinear sample from BrushCell buffer for exact brush shape & rotation match
                    float fx = u * (m_BrushRes.x - 1);
                    float fy = v * (m_BrushRes.y - 1);
                    int x0 = (int)math.floor(fx);
                    int y0 = (int)math.floor(fy);
                    int x1 = math.min(x0 + 1, m_BrushRes.x - 1);
                    int y1 = math.min(y0 + 1, m_BrushRes.y - 1);
                    float tx = fx - x0;
                    float ty = fy - y0;

                    float c00 = m_BrushCells[x0 + y0 * m_BrushRes.x].m_Opacity;
                    float c10 = m_BrushCells[x1 + y0 * m_BrushRes.x].m_Opacity;
                    float c01 = m_BrushCells[x0 + y1 * m_BrushRes.x].m_Opacity;
                    float c11 = m_BrushCells[x1 + y1 * m_BrushRes.x].m_Opacity;

                    float opacity = math.lerp(math.lerp(c00, c10, tx), math.lerp(c01, c11, tx), ty);
                    int i = x + y * kTexSize;
                    ushort snow = m_PaintedSnow[i];
                    byte mask = m_EraseMask[i];
                    if (SnowBrushMath.Stamp(ref snow, ref mask, opacity, m_Strength, m_MaxSnowDepth, m_AllowEraseVanilla))
                    {
                        if (snow != m_PaintedSnow[i]) changed |= Paint;
                        if (mask != m_EraseMask[i]) changed |= Erase;
                        m_PaintedSnow[i] = snow;
                        m_EraseMask[i] = mask;
                    }
                }
                m_Changes[index] = (byte)changed;
            }
        }

        [BurstCompile]
        private struct ScanTilesJob : IJobParallelFor
        {
            [ReadOnly] public NativeArray<ushort> m_PaintedSnow;
            [ReadOnly] public NativeArray<byte> m_EraseMask;
            [ReadOnly] public NativeArray<byte> m_Changes;
            [NativeDisableParallelForRestriction] public NativeArray<byte> m_Tiles;
            public int2 m_Start;
            public int m_Width;
            public bool m_All;

            public void Execute(int index)
            {
                if (!m_All && m_Changes[index] == 0) return;
                int2 tile = m_Start + new int2(index % m_Width, index / m_Width);
                int2 first = tile << kTileShift;
                int flags = 0;
                for (int y = 0; y < TileSize && flags != (Paint | Erase); y++)
                {
                    int row = (first.y + y) * kTexSize + first.x;
                    for (int x = 0; x < TileSize; x++)
                    {
                        if (m_PaintedSnow[row + x] != 0) flags |= Paint;
                        if (m_EraseMask[row + x] != 0) flags |= Erase;
                    }
                }
                m_Tiles[tile.x + tile.y * kTileGridSize] = (byte)flags;
            }
        }

        // The terrain shader warps snow UVs. Approximate its inverse only near edited tiles.
        [BurstCompile]
        private struct CompositeTerrainSnowMapJob : IJobParallelFor
        {
            [ReadOnly]
            public NativeArray<ushort> m_PaintedSnow;

            [ReadOnly]
            public NativeArray<byte> m_EraseMask;

            [ReadOnly]
            public NativeArray<byte> m_ActiveTiles;

            [ReadOnly]
            public NativeArray<SnowSystem.ushort2> m_VanillaSnow;

            public bool m_UseDecalForGround;
            public int2 m_Offset;
            public int m_Size;

            [WriteOnly]
            public NativeArray<SnowSystem.ushort2> m_Output;

            private static float Frac(float x) => x - math.floor(x);

            private static float Hash2D(float2 p)
            {
                return Frac(math.sin(p.x * 12.9898f + p.y * 78.233002f) * 43758.546875f);
            }

            private static float SimpleNoise(float2 uv, float scale)
            {
                float2 p = uv * scale;
                float2 i = math.floor(p);
                float2 f = p - i;
                f = f * f * (3f - 2f * f);
                float a = Hash2D(i);
                float b = Hash2D(i + new float2(1f, 0f));
                float c = Hash2D(i + new float2(0f, 1f));
                float d = Hash2D(i + new float2(1f, 1f));
                return math.lerp(math.lerp(a, b, f.x), math.lerp(c, d, f.x), f.y);
            }

            private static float2 TerrainSnowWarp(float2 v4)
            {
                float n1000 = SimpleNoise(v4, 1000f);
                float n500 = SimpleNoise(v4, 500f);
                float n250 = SimpleNoise(v4, 250f);
                float n125 = SimpleNoise(v4, 125f);
                float wx = math.saturate(n1000 * 0.125f + n500 * 0.25f + n250 * 0.5f - 0.5f);
                float wy = n500 * 0.125f + n250 * 0.25f + n125 * 0.5f;
                return new float2(wx, wy) * 0.01f;
            }

            private ushort SamplePaintedBilinear(float2 uv, out byte erase)
            {
                if (uv.x < 0f || uv.x >= 1f || uv.y < 0f || uv.y >= 1f)
                {
                    erase = 0;
                    return 0;
                }

                float fx = uv.x * kTexSize - 0.5f;
                float fy = uv.y * kTexSize - 0.5f;
                int x0 = math.clamp((int)math.floor(fx), 0, kTexSize - 1);
                int y0 = math.clamp((int)math.floor(fy), 0, kTexSize - 1);
                int x1 = math.min(x0 + 1, kTexSize - 1);
                int y1 = math.min(y0 + 1, kTexSize - 1);
                float tx = math.saturate(fx - x0);
                float ty = math.saturate(fy - y0);

                float s00 = m_PaintedSnow[x0 + y0 * kTexSize];
                float s10 = m_PaintedSnow[x1 + y0 * kTexSize];
                float s01 = m_PaintedSnow[x0 + y1 * kTexSize];
                float s11 = m_PaintedSnow[x1 + y1 * kTexSize];
                float val = math.lerp(math.lerp(s00, s10, tx), math.lerp(s01, s11, tx), ty);

                int px = math.clamp((int)math.floor(uv.x * kTexSize), 0, kTexSize - 1);
                int py = math.clamp((int)math.floor(uv.y * kTexSize), 0, kTexSize - 1);
                erase = m_EraseMask[px + py * kTexSize];
                return (ushort)math.clamp((int)math.round(val), 0, 65535);
            }

            public void Execute(int i)
            {
                int x = m_Offset.x + i % m_Size;
                int y = m_Offset.y + i / m_Size;
                int vIdx = (x >> 2) + ((y >> 2) * kVanillaTexSize);
                SnowSystem.ushort2 vanilla = m_VanillaSnow[vIdx];

                int relevant = m_UseDecalForGround ? Erase : Paint | Erase;
                int tx = x >> kTileShift;
                int ty = y >> kTileShift;
                int txPrev = math.max(0, tx - 1);
                int tyPrev = math.max(0, ty - 1);
                bool tileActive =
                    (m_ActiveTiles[tx + ty * kTileGridSize] & relevant) != 0 ||
                    (m_ActiveTiles[txPrev + ty * kTileGridSize] & relevant) != 0 ||
                    (m_ActiveTiles[tx + tyPrev * kTileGridSize] & relevant) != 0 ||
                    (m_ActiveTiles[txPrev + tyPrev * kTileGridSize] & relevant) != 0;

                if (!tileActive || (m_UseDecalForGround && vanilla.x == 0))
                {
                    m_Output[i] = vanilla;
                    return;
                }

                float2 targetUV = new float2((x + 0.5f) * (1f / kTexSize), (y + 0.5f) * (1f / kTexSize));
                float2 v4 = targetUV - new float2(0.0003f, 0.004375f);
                for (int iter = 0; iter < 6; iter++)
                {
                    float2 err = targetUV - (v4 + TerrainSnowWarp(v4));
                    v4 += err * 0.55f;
                }

                ushort painted = SamplePaintedBilinear(v4, out byte erase);
                vanilla.x = SnowBrushMath.Composite(vanilla.x, m_UseDecalForGround ? (ushort)0 : painted, erase);
                m_Output[i] = vanilla;
            }
        }

        /// <summary>
        /// Builds the 1024x1024 unwarped global _SnowMap texture for trees/vegetation/decals.
        /// </summary>
        [BurstCompile]
        private struct CompositeGlobalSnowMapJob : IJobParallelFor
        {
            [ReadOnly]
            public NativeArray<ushort> m_PaintedSnow;

            [ReadOnly]
            public NativeArray<byte> m_EraseMask;

            [ReadOnly]
            public NativeArray<SnowSystem.ushort2> m_VanillaSnow;

            [ReadOnly] public NativeArray<byte> m_ActiveTiles;

            [WriteOnly]
            public NativeArray<SnowSystem.ushort2> m_Output;

            public void Execute(int i)
            {
                int vx = i & (kVanillaTexSize - 1);
                int vy = i >> 10;
                SnowSystem.ushort2 vanilla = m_VanillaSnow[i];
                if (m_ActiveTiles[(vx >> 4) + (vy >> 4) * kTileGridSize] == 0)
                {
                    m_Output[i] = vanilla;
                    return;
                }

                // Average 4x4 high-res painted texels for clean global _SnowMap
                int baseX = vx << 2;
                int baseY = vy << 2;
                int sumSnow = 0;
                int maxErase = 0;
                for (int dy = 0; dy < 4; dy++)
                {
                    int row = (baseY + dy) * kTexSize + baseX;
                    for (int dx = 0; dx < 4; dx++)
                    {
                        int idx = row + dx;
                        sumSnow += m_PaintedSnow[idx];
                        byte e = m_EraseMask[idx];
                        if (e > maxErase) maxErase = e;
                    }
                }

                ushort painted = (ushort)(sumSnow >> 4);
                vanilla.x = SnowBrushMath.Composite(vanilla.x, painted, maxErase);
                m_Output[i] = vanilla;
            }
        }

        [BurstCompile]
        private struct CompositeDecalSnowMapJob : IJobParallelFor
        {
            [ReadOnly]
            public NativeArray<ushort> m_PaintedSnow;

            [ReadOnly]
            public NativeArray<byte> m_ActiveTiles;

            [WriteOnly]
            public NativeArray<Color32> m_Output;

            public int2 m_Offset;
            public int m_Size;

            public void Execute(int i)
            {
                int x = m_Offset.x + i % m_Size;
                int y = m_Offset.y + i / m_Size;
                int tileIdx = (x >> kTileShift) + (y >> kTileShift) * kTileGridSize;
                if ((m_ActiveTiles[tileIdx] & Paint) == 0)
                {
                    m_Output[i] = default;
                    return;
                }

                ushort raw = m_PaintedSnow[x + y * kTexSize];
                if (raw == 0)
                {
                    m_Output[i] = default;
                    return;
                }

                float snow01 = raw * (1f / 65535f);
                // Smooth accumulation ramp: light strokes create translucent frost/dusting;
                // repeated strokes build up to full opaque bright snowdrift with soft feathered edges.
                float t = math.saturate((snow01 - 0.003f) / 0.22f);
                float alpha01 = t * t * (3f - 2f * t);
                if (alpha01 <= 0.002f)
                {
                    m_Output[i] = default;
                    return;
                }

                // Subtle powdery grain variation so snow on grass/concrete/asphalt has realistic micro-texture
                uint h = (uint)(x * 374761393 + y * 668265263);
                h = (h ^ (h >> 13)) * 1274126177u;
                uint grain = (h ^ (h >> 16)) & 15u;
                byte shade = (byte)(238 + grain);
                byte blue = (byte)math.min(255, shade + 2);
                byte alpha = (byte)math.clamp((int)math.round(alpha01 * 255f), 0, 255);
                m_Output[i] = new Color32(shade, shade, blue, alpha);
            }
        }
    }
}
