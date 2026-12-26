using Colossal.Rendering;
using Colossal.Serialization.Entities;
using Game;
using Game.Common;
using Game.Rendering;
using Game.Settings;
using Game.Simulation;
using Game.Vehicles;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine.Scripting;
using Surface = Game.Objects.Surface;
using Transform = Game.Objects.Transform;

namespace SnowBrush.Systems
{
    /// <summary>
    /// Overlay the render property after BatchDataSystem. Game.Objects.Surface is serialized
    /// by the game and drives simulation events, so it must always stay read-only here.
    /// </summary>
    public partial class SnowBrushObjectSystem : GameSystemBase
    {
        private SnowBrushSystem m_Brush;
        private PreCullingSystem m_PreCulling;
        private BatchManagerSystem m_Batches;
        private TerrainSystem m_Terrain;
        private NativeHashSet<Entity> m_Previous;
        private NativeHashSet<Entity> m_Current;
        private bool m_WasActive;

        [Preserve]
        protected override void OnCreate()
        {
            base.OnCreate();
            m_Brush = World.GetOrCreateSystemManaged<SnowBrushSystem>();
            m_PreCulling = World.GetOrCreateSystemManaged<PreCullingSystem>();
            m_Batches = World.GetOrCreateSystemManaged<BatchManagerSystem>();
            m_Terrain = World.GetOrCreateSystemManaged<TerrainSystem>();
        }

        protected override void OnGamePreload(Purpose purpose, GameMode mode)
        {
            base.OnGamePreload(purpose, mode);
            // Entity indices are scoped to a city. Never restore a batch from the previous one.
            Dependency.Complete();
            if (m_Previous.IsCreated) m_Previous.Clear();
            if (m_Current.IsCreated) m_Current.Clear();
            m_WasActive = false;
        }

        [Preserve]
        protected override void OnDestroy()
        {
            Dependency.Complete();
            if (m_Previous.IsCreated) m_Previous.Dispose();
            if (m_Current.IsCreated) m_Current.Dispose();
            base.OnDestroy();
        }

        private struct SurfaceWriter
        {
            [ReadOnly] public ComponentLookup<Surface> Surfaces;
            [ReadOnly] public ComponentLookup<Owner> Owners;
            [ReadOnly] public ComponentLookup<Deleted> Deleted;
            [ReadOnly] public BufferLookup<MeshBatch> Meshes;
            [ReadOnly] public NativeBatchGroups<CullingData, GroupData, BatchData, InstanceData> Groups;
            public NativeBatchInstances<CullingData, GroupData, BatchData, InstanceData>.ParallelInstanceWriter Instances;
            public bool SnowVisual;

            public bool Weather(Entity e, out Entity source, out float4 value)
            {
                source = e;
                for (int depth = 0; depth <= 4; depth++)
                {
                    if (Surfaces.TryGetComponent(source, out var surface))
                    {
                        value = BatchDataHelpers.GetWetness(surface, SnowVisual);
                        return true;
                    }
                    if (!Owners.TryGetComponent(source, out var owner)) break;
                    source = owner.m_Owner;
                }
                value = default;
                return false;
            }

            public void Restore(Entity e)
            {
                if (!Deleted.HasComponent(e) && Weather(e, out _, out float4 weather))
                    Write(e, weather);
            }

            public bool Write(Entity e, float4 value)
            {
                if (!Meshes.TryGetBuffer(e, out var meshes)) return false;
                bool found = false;
                for (int i = 0; i < meshes.Length; i++)
                {
                    var batch = meshes[i];
                    if (batch.m_GroupIndex < 0 || batch.m_InstanceIndex < 0) continue;
                    var group = Groups.GetGroupData(batch.m_GroupIndex);
                    if (!group.GetPropertyIndex((int)ObjectProperty.SurfaceWetness, out int property)) continue;
                    if (!Instances.GetPropertyValue<float4>(out var old, batch.m_GroupIndex, property, batch.m_InstanceIndex)
                        || math.any(old != value))
                        Instances.SetPropertyValue(value, batch.m_GroupIndex, property, batch.m_InstanceIndex);
                    found = true;
                }
                return found;
            }
        }

        [BurstCompile]
        private struct RestoreJob : IJob
        {
            public SurfaceWriter Writer;
            public NativeHashSet<Entity> Previous;

            public void Execute()
            {
                foreach (Entity e in Previous) Writer.Restore(e);
                Previous.Clear();
            }
        }

        [BurstCompile]
        private struct OverlayJob : IJob
        {
            private const int kTexSize = SnowBrushSystem.kTexSize;
            public SurfaceWriter Writer;
            [ReadOnly] public NativeList<PreCullingData> Visible;
            [ReadOnly] public ComponentLookup<Transform> Transforms;
            [ReadOnly] public ComponentLookup<Vehicle> Vehicles;
            [ReadOnly] public NativeArray<ushort> m_PaintedSnow;
            [ReadOnly] public NativeArray<byte> m_EraseMask;
            [ReadOnly] public NativeArray<byte> Tiles;
            [ReadOnly] public NativeHashSet<Entity> Previous;
            public NativeHashSet<Entity> Current;
            public float2 Offset;
            public float2 InverseSize;

            public void Execute()
            {
                Current.Clear();
                const PreCullingFlags required = PreCullingFlags.Object | PreCullingFlags.NearCamera | PreCullingFlags.SurfaceState;
                const PreCullingFlags excluded = PreCullingFlags.Deleted | PreCullingFlags.Temp | PreCullingFlags.InterpolatedTransform;
                for (int i = 0; i < Visible.Length; i++)
                {
                    var item = Visible[i];
                    if ((item.m_Flags & (required | excluded)) != required) continue;
                    Entity e = item.m_Entity;
                    if (!Transforms.TryGetComponent(e, out var transform) || Writer.Deleted.HasComponent(e)) continue;
                    float2 pos = transform.m_Position.xz;
                    if (!math.all(math.isfinite(pos))) continue;
                    float snow = SamplePaintedSnow01(pos, Offset, InverseSize, out byte mask);
                    if (snow <= 0.012f && mask == 0) continue;
                    if (!Writer.Weather(e, out Entity source, out float4 weather) || Vehicles.HasComponent(source)) continue;
                    float4 result = SnowBrushMath.ObjectWetness(weather, snow, mask);
                    if (math.any(result != weather) && Writer.Write(e, result)) Current.Add(e);
                }
                // Restore only previously overridden render instances, using current weather.
                foreach (Entity e in Previous)
                    if (!Current.Contains(e)) Writer.Restore(e);
            }

            private float SamplePaintedSnow01(float2 worldXZ, float2 areaOffset, float2 invAreaSize, out byte eraseMask)
            {
                float2 uv = (worldXZ - areaOffset) * invAreaSize;
                if (uv.x < 0f || uv.x >= 1f || uv.y < 0f || uv.y >= 1f)
                {
                    eraseMask = 0;
                    return 0f;
                }

                int2 cell = (int2)(uv * kTexSize);
                int tile = (cell.x >> 6) + (cell.y >> 6) * 64;
                if (Tiles[tile] == 0 && (cell.x & 63) != 0 && (cell.x & 63) != 63 &&
                    (cell.y & 63) != 0 && (cell.y & 63) != 63)
                {
                    eraseMask = 0;
                    return 0f;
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
                float snow = math.lerp(math.lerp(s00, s10, tx), math.lerp(s01, s11, tx), ty) * (1f / 65535f);

                int px = math.clamp((int)math.floor(uv.x * kTexSize), 0, kTexSize - 1);
                int py = math.clamp((int)math.floor(uv.y * kTexSize), 0, kTexSize - 1);
                eraseMask = m_EraseMask[px + py * kTexSize];
                return snow;
            }
        }

        [Preserve]
        protected override void OnUpdate()
        {
            bool active = m_Brush.HasEdits;
            if (!active && !m_WasActive) return;
            if (active && !SnowBrushSystem.ValidArea(m_Terrain.playableOffset, m_Terrain.playableArea)) return;
            if (!m_Previous.IsCreated)
            {
                m_Previous = new NativeHashSet<Entity>(128, Allocator.Persistent);
                m_Current = new NativeHashSet<Entity>(128, Allocator.Persistent);
            }

            var groups = m_Batches.GetNativeBatchGroups(true, out var groupsReady);
            var instances = m_Batches.GetNativeBatchInstances(false, out var instancesReady);
            var writer = new SurfaceWriter
            {
                Surfaces = GetComponentLookup<Surface>(true), Owners = GetComponentLookup<Owner>(true),
                Deleted = GetComponentLookup<Deleted>(true), Meshes = GetBufferLookup<MeshBatch>(true),
                Groups = groups, Instances = instances.AsParallelInstanceWriter(),
                SnowVisual = SharedSettings.instance?.gameplay?.snowVisual ?? true
            };
            JobHandle input = JobHandle.CombineDependencies(Dependency, groupsReady, instancesReady);
            if (active)
            {
                var visible = m_PreCulling.GetCullingData(true, out var cullingReady);
                Dependency = new OverlayJob
                {
                    Writer = writer, Visible = visible, Transforms = GetComponentLookup<Transform>(true),
                    Vehicles = GetComponentLookup<Vehicle>(true), m_PaintedSnow = m_Brush.PaintedSnow,
                    m_EraseMask = m_Brush.EraseMask, Tiles = m_Brush.ActiveTiles,
                    Offset = m_Terrain.playableOffset, InverseSize = 1f / m_Terrain.playableArea,
                    Previous = m_Previous, Current = m_Current
                }.Schedule(JobHandle.CombineDependencies(input, cullingReady));
                m_PreCulling.AddCullingDataReader(Dependency);
                m_Brush.AddObjectReader(Dependency);
                (m_Previous, m_Current) = (m_Current, m_Previous);
            }
            else
            {
                Dependency = new RestoreJob { Writer = writer, Previous = m_Previous }.Schedule(input);
            }
            m_WasActive = active;
            m_Batches.AddNativeBatchGroupsReader(Dependency);
            m_Batches.AddNativeBatchInstancesWriter(Dependency);
        }
    }
}
