using Game.Prefabs;
using Game.Simulation;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace Game.Prefabs { public struct BrushCell { public float m_Opacity; } }
namespace Game.Simulation { public class SnowSystem { public Texture SnowDepth; public struct ushort2 { public ushort x, y; } } }
namespace UnityEngine { public readonly record struct Color32(byte r, byte g, byte b, byte a); }

namespace SnowBrush.Systems
{
    public partial class SnowBrushSystem
    {
        private const int kTileShift = 6, TileSize = 64, kVanillaTexSize = 1024;
        public void MapChecks(Action<bool, string> check)
        {
            EnsurePaintBuffers();
            using var tiles = new NativeArray<byte>(kTileCount, Allocator.Persistent);
            using var changed = new NativeArray<byte>(4, Allocator.Persistent);
            var shape = new NativeArray<BrushCell>(2, Allocator.Persistent);
            using var shapeCleanup = shape;
            shape[0] = new BrushCell { m_Opacity = 1f };
            shape[1] = new BrushCell { m_Opacity = 1f };
            var job = new ApplySnowBrushJob
            {
                m_Coords = new int4(252,252,259,259), m_FirstTile = 3, m_Width = 2,
                m_AreaOffset = 0, m_CellSize = 1, m_BrushPos = 256, m_InvSize = 1f/8f,
                m_Right = new float2(1,0), m_Forward = new float2(0,1),
                m_BrushRes = new int2(2,1), m_Strength = 1, m_MaxSnowDepth = 1,
                m_BrushCells = shape, m_PaintedSnow = m_PaintedSnow, m_EraseMask = m_EraseMask,
                m_Changes = changed
            };
            var scan = new ScanTilesJob
            {
                m_PaintedSnow = m_PaintedSnow, m_EraseMask = m_EraseMask, m_Tiles = tiles,
                m_Start = 3, m_Width = 2, m_Changes = changed
            };
            void Run()
            {
                // Deliberately run tiles in a different order than the subsequent scan.
                for (int i = 3; i >= 0; i--) job.Execute(i);
                for (int i = 0; i < 4; i++) scan.Execute(i);
            }
            Run();
            for (int y = 251; y <= 260; y++)
            for (int x = 251; x <= 260; x++)
                check(m_PaintedSnow[x + y * 4096] == (x >= 252 && x <= 259 && y >= 252 && y <= 259 ? 32768 : 0),
                    "tile boundary painted exactly once");
            check(tiles[3*64+3] == 1 && tiles[4*64+4] == 1 && tiles[2*64+2] == 0, "tile flags");
            using var patch = new NativeArray<Color32>(256*256, Allocator.Persistent);
            using var full = new NativeArray<Color32>(4096*4096, Allocator.Persistent);
            var decal = new CompositeDecalSnowMapJob
            {
                m_ActiveTiles = tiles, m_PaintedSnow = m_PaintedSnow, m_Offset = 256, m_Size = 256, m_Output = patch
            };
            var fullDecal = decal;
            fullDecal.m_Offset = 0; fullDecal.m_Size = 4096; fullDecal.m_Output = full;
            for (int y = 0; y < 256; y++)
            for (int x = 0; x < 256; x++)
            {
                int p = x + y*256, f = x + 256 + (y + 256)*4096;
                decal.Execute(p); fullDecal.Execute(f);
                check(patch[p] == full[f] && patch[p].a == (x < 4 && y < 4 ? 255 : 0), "patch vs full upload");
            }
            var weather = new NativeArray<SnowSystem.ushort2>(1024*1024, Allocator.Persistent);
            using var weatherCleanup = weather;
            using var global = new NativeArray<SnowSystem.ushort2>(1024*1024, Allocator.Persistent);
            int idx = 64 + 64*1024;
            weather[idx] = new SnowSystem.ushort2 { x=4000, y=900 };
            var globalJob = new CompositeGlobalSnowMapJob
            {
                m_ActiveTiles = tiles, m_PaintedSnow = m_PaintedSnow, m_EraseMask = m_EraseMask,
                m_VanillaSnow = weather, m_Output = global
            };
            globalJob.Execute(idx);
            check(global[idx].x == 32768 && global[idx].y == 900, "global downsampling");
            job.m_Strength = -4;
            Run(); globalJob.Execute(idx); decal.Execute(0);
            check(tiles[4*64+4] == 0 && global[idx].x == 4000 && patch[0].a == 0, "last edit removed");
            job.m_AllowEraseVanilla = true;
            Run(); globalJob.Execute(idx);
            check(tiles[4*64+4] == 2 && global[idx].x == 0 && global[idx].y == 900, "mask-only tile");
            job.m_Strength = 4; Run();
            check(tiles[4*64+4] == 1, "repaint clears mask");
            job.m_Strength = -4; Run();
            shape[1] = default;
            job.m_Strength = 1;
            job.m_Right = new float2(0, 1); job.m_Forward = new float2(-1, 0);
            Run();
            check(m_PaintedSnow[252*4096+252] == m_PaintedSnow[252*4096+259] &&
                m_PaintedSnow[252*4096+252] > m_PaintedSnow[259*4096+252], "rotated asymmetric shape");
            using var terrain = new NativeArray<SnowSystem.ushort2>(256*256, Allocator.Persistent);
            var terrainJob = new CompositeTerrainSnowMapJob
            {
                m_ActiveTiles = tiles, m_PaintedSnow = m_PaintedSnow, m_EraseMask = m_EraseMask,
                m_VanillaSnow = weather, m_Offset = 256, m_Size = 256, m_Output = terrain,
                m_UseDecalForGround = true
            };
            terrainJob.Execute(0);
            check(terrain[0].x == 4000 && terrain[0].y == 900, "terrain patch world offset");
            job.m_SinglePixel = true;
            shape[1] = new BrushCell { m_Opacity = 1f };
            job.m_Strength = .5f;
            job.m_FirstTile = 63;
            job.m_Width = 1;
            job.m_Coords = new int4(4095);
            job.Execute(0);
            check(m_PaintedSnow[4096*4096-1] == 16384, "single pixel at outer map edge");
            // Run the warped terrain path with nonzero weather, not just the empty-tile fast path.
            // Reuse the large scratch allocation after the decal checks.
            var terrainFull = terrainJob;
            terrainFull.m_Output = full.Reinterpret<SnowSystem.ushort2>(4);
            terrainFull.m_Size = 4096;
            terrainFull.m_Offset = 0;
            weather.Span.Fill(new SnowSystem.ushort2 { x = 14500, y = 417 });
            m_PaintedSnow.Span.Clear();
            m_EraseMask.Span.Clear();
            tiles.Span.Clear();
            const int tileStart = 320;
            for (int y = tileStart; y < tileStart + TileSize; ++y)
            {
                m_EraseMask.Span.Slice(y * kTexSize + tileStart, TileSize).Fill(255);
                m_PaintedSnow.Span.Slice(y * kTexSize + tileStart + TileSize, TileSize).Fill(49000);
            }
            scan.m_All = true;
            scan.m_Start = 5;
            scan.m_Width = 2;
            scan.Execute(0);
            scan.Execute(1);
            check(tiles[5*64+5] == Erase && tiles[5*64+6] == Paint, "adjacent erase and paint flags");
            foreach (bool decalMode in new[] { true, false })
            {
                terrainFull.m_UseDecalForGround = terrainJob.m_UseDecalForGround = decalMode;
                int erased = 0, deeper = 0;
                for (int y = 0; y < 256; y++)
                for (int x = 0; x < 256; x++)
                {
                    int p = x + y*256, f = x + 256 + (y + 256)*4096;
                    terrainJob.Execute(p);
                    terrainFull.Execute(f);
                    var value = terrain[p];
                    var reference = terrainFull.m_Output[f];
                    check(value.x == reference.x && value.y == reference.y && value.y == 417,
                        "warped terrain patch matches full coordinates and preserves wetness");
                    if (value.x == 0) erased++;
                    if (value.x > 14500) deeper++;
                }
                check(erased > 0 && erased < 10000, "weather masked only in local region");
                check(decalMode ? deeper == 0 : deeper > 0, "paint shown once across terrain and decal modes");
                check(terrain[0].x == 14500 && terrain[65535].x == 14500, "unaffected terrain keeps weather");
            }
            ResetBuffers();
        }
    }
}
