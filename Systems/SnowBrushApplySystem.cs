using Game;
using Game.Prefabs;
using Game.Tools;
using Unity.Collections;
using Unity.Entities;
using UnityEngine.Scripting;

namespace SnowBrush.Systems
{
    /// <summary>
    /// Runs right before vanilla ApplyBrushesSystem during SystemUpdatePhase.ApplyTool.
    /// Intercepts temporary Brush entities belonging to our SnowBrush prefab and forwards
    /// them to SnowBrushSystem, while letting ApplyBrushesSystem handle standard Temp cleanup.
    /// </summary>
    public partial class SnowBrushApplySystem : GameSystemBase
    {
        private SnowBrushPrefabSystem m_PrefabSystem;
        private SnowBrushSystem m_SnowBrushSystem;
        private EntityQuery m_TempBrushQuery;

        [Preserve]
        protected override void OnCreate()
        {
            base.OnCreate();
            m_PrefabSystem = World.GetOrCreateSystemManaged<SnowBrushPrefabSystem>();
            m_SnowBrushSystem = World.GetOrCreateSystemManaged<SnowBrushSystem>();

            m_TempBrushQuery = GetEntityQuery(
                ComponentType.ReadOnly<Temp>(),
                ComponentType.ReadOnly<Brush>(),
                ComponentType.ReadOnly<PrefabRef>(),
                ComponentType.Exclude<Game.Common.Deleted>());

            RequireForUpdate(m_TempBrushQuery);
        }

        [Preserve]
        protected override void OnUpdate()
        {
            Entity snowBrushEntity = m_PrefabSystem.SnowBrushEntity;
            if (snowBrushEntity == Entity.Null)
            {
                return;
            }

            Dependency.Complete();
            ComponentTypeHandle<Brush> brushHandle = GetComponentTypeHandle<Brush>(isReadOnly: true);
            ComponentTypeHandle<PrefabRef> prefabRefHandle = GetComponentTypeHandle<PrefabRef>(isReadOnly: true);
            ComponentLookup<BrushData> brushDataLookup = GetComponentLookup<BrushData>(isReadOnly: true);
            BufferLookup<BrushCell> brushCellsLookup = GetBufferLookup<BrushCell>(isReadOnly: true);

            using (NativeArray<ArchetypeChunk> chunks = m_TempBrushQuery.ToArchetypeChunkArray(Allocator.Temp))
            {
                for (int i = 0; i < chunks.Length; i++)
                {
                    ArchetypeChunk chunk = chunks[i];
                    NativeArray<Brush> brushes = chunk.GetNativeArray(ref brushHandle);
                    NativeArray<PrefabRef> prefabRefs = chunk.GetNativeArray(ref prefabRefHandle);

                    for (int j = 0; j < brushes.Length; j++)
                    {
                        Brush brush = brushes[j];
                        if (brush.m_Tool == snowBrushEntity)
                        {
                            m_SnowBrushSystem.ApplyBrush(
                                brush,
                                prefabRefs[j].m_Prefab,
                                ref brushDataLookup,
                                ref brushCellsLookup);
                        }
                    }
                }
            }
        }
    }
}
