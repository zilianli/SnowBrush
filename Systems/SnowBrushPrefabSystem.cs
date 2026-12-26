using Colossal.Entities;
using Colossal.Serialization.Entities;
using Game;
using Game.Prefabs;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;
using UnityEngine.Scripting;

namespace SnowBrush.Systems
{
    /// <summary>
    /// Creates and registers the custom Snow Brush TerraformingPrefab directly into
    /// CS2's Landscaping -> Terrain Materials / Surfaces toolbar using vanilla brush resources.
    /// No entities are ever persisted into save files (brush entities are temporary).
    /// </summary>
    public partial class SnowBrushPrefabSystem : GameSystemBase
    {
        public const string PrefabName = "SnowBrush";

        private PrefabSystem m_PrefabSystem;
        private EntityQuery m_TerraformingQuery;
        private EntityQuery m_SurfaceQuery;

        private TerraformingPrefab m_SnowBrushPrefab;
        private Entity m_SnowBrushEntity = Entity.Null;

        private UIAssetCategoryPrefab m_TerrainMaterialsCategory;
        private UIAssetCategoryPrefab m_SurfacesCategory;
        private UIAssetCategoryPrefab m_TerraformingCategory;

        private bool m_Initialized;
        private bool m_CategoryRefreshRequested;
        private int m_RetryFrame;
        private int m_RefreshFrames;
        private string m_DefaultIcon;

        public Entity SnowBrushEntity => m_SnowBrushEntity;
        public TerraformingPrefab SnowBrushPrefab => m_SnowBrushPrefab;

        [Preserve]
        protected override void OnCreate()
        {
            base.OnCreate();
            m_PrefabSystem = World.GetOrCreateSystemManaged<PrefabSystem>();

            m_TerraformingQuery = GetEntityQuery(
                ComponentType.ReadOnly<TerraformingData>(),
                ComponentType.ReadOnly<PrefabData>());

            m_SurfaceQuery = GetEntityQuery(
                ComponentType.ReadOnly<SurfaceData>(),
                ComponentType.ReadOnly<PrefabData>());
        }

        [Preserve]
        protected override void OnDestroy()
        {
            if (m_SnowBrushPrefab != null)
            {
                Object.Destroy(m_SnowBrushPrefab);
                m_SnowBrushPrefab = null;
            }
            m_SnowBrushEntity = Entity.Null;
            base.OnDestroy();
        }

        public void RequestCategoryRefresh()
        {
            m_CategoryRefreshRequested = true;
        }

        protected override void OnGameLoadingComplete(Purpose purpose, GameMode mode)
        {
            base.OnGameLoadingComplete(purpose, mode);

            if (!mode.IsGameOrEditor())
            {
                return;
            }

            try
            {
                if (!m_Initialized || m_SnowBrushPrefab == null || m_SnowBrushEntity == Entity.Null || !EntityManager.Exists(m_SnowBrushEntity))
                {
                    m_Initialized = false;
                    TryInitializePrefab();
                }

                EnsureRegisteredInToolbarCategory();
            }
            catch (System.Exception ex)
            {
                Mod.Log.Error(ex, "Error in OnGameLoadingComplete");
            }
        }

        [Preserve]
        protected override void OnUpdate()
        {
            if (!m_Initialized)
            {
                if (UnityEngine.Time.frameCount < m_RetryFrame || m_TerraformingQuery.IsEmptyIgnoreFilter)
                {
                    return;
                }

                m_RetryFrame = UnityEngine.Time.frameCount + 60;
                TryInitializePrefab();
                return;
            }

            if (m_CategoryRefreshRequested)
            {
                m_CategoryRefreshRequested = false;
                ApplySelectedCategory();
                m_RefreshFrames = 2;
            }
            else if (m_RefreshFrames > 0 && --m_RefreshFrames == 0)
            {
                if (m_PrefabSystem.TryGetEntity(m_SnowBrushPrefab, out Entity current))
                {
                    m_SnowBrushEntity = current;
                    EnsureRegisteredInToolbarCategory();
                }
                else m_Initialized = false;
            }
        }

        private void TryInitializePrefab()
        {
            Material templateBrushMaterial = null;

            // 1. Scan vanilla TerraformingPrefabs to discover Terrain Materials & Terraforming categories
            //    and reuse the vanilla brush decal Material.
            using (NativeArray<Entity> entities = m_TerraformingQuery.ToEntityArray(Allocator.Temp))
            {
                for (int i = 0; i < entities.Length; i++)
                {
                    if (!m_PrefabSystem.TryGetPrefab<TerraformingPrefab>(entities[i], out var prefab) || prefab == null)
                    {
                        continue;
                    }

                    if (prefab.name == PrefabName)
                    {
                        m_SnowBrushPrefab = prefab;
                        m_SnowBrushEntity = entities[i];
                        m_Initialized = true;
                        EnsureRegisteredInToolbarCategory();
                        return;
                    }

                    if (templateBrushMaterial == null && prefab.m_BrushMaterial != null)
                    {
                        templateBrushMaterial = prefab.m_BrushMaterial;
                    }

                    if (prefab.TryGet<UIObject>(out var uiObj) && uiObj.m_Group is UIAssetCategoryPrefab category)
                    {
                        if (string.IsNullOrEmpty(m_DefaultIcon)) m_DefaultIcon = uiObj.m_Icon;
                        if (prefab.m_Target == TerraformingTarget.Material)
                        {
                            if (m_TerrainMaterialsCategory == null)
                            {
                                m_TerrainMaterialsCategory = category;
                                if (prefab.m_BrushMaterial != null)
                                {
                                    templateBrushMaterial = prefab.m_BrushMaterial;
                                }
                            }
                        }
                        else if (prefab.m_Target == TerraformingTarget.Height)
                        {
                            if (m_TerraformingCategory == null)
                            {
                                m_TerraformingCategory = category;
                            }
                        }
                    }
                }
            }

            // 2. Scan vanilla SurfacePrefabs to discover the Surfaces ("地皮/表面") category
            if (!m_SurfaceQuery.IsEmptyIgnoreFilter)
            {
                using (NativeArray<Entity> surfaceEntities = m_SurfaceQuery.ToEntityArray(Allocator.Temp))
                {
                    for (int i = 0; i < surfaceEntities.Length; i++)
                    {
                        if (!m_PrefabSystem.TryGetPrefab<SurfacePrefab>(surfaceEntities[i], out var surfacePrefab) || surfacePrefab == null)
                        {
                            continue;
                        }

                        if (surfacePrefab.TryGet<UIObject>(out var uiObj) && uiObj.m_Group is UIAssetCategoryPrefab category)
                        {
                            if (!uiObj.m_IsDebugObject)
                            {
                                m_SurfacesCategory = category;
                                break;
                            }
                            if (m_SurfacesCategory == null)
                            {
                                m_SurfacesCategory = category;
                            }
                        }
                    }
                }
            }

            UIAssetCategoryPrefab targetCategory = ResolveTargetCategory();
            if (targetCategory == null)
            {
                return;
            }

            // 3. Create the Snow Brush TerraformingPrefab with HideFlags.DontSave so scene loads never strip it
            m_SnowBrushPrefab = PrefabBase.Create<TerraformingPrefab>(PrefabName);
            m_SnowBrushPrefab.hideFlags = HideFlags.DontSave;
            m_SnowBrushPrefab.m_Type = TerraformingType.Shift;
            m_SnowBrushPrefab.m_Target = TerraformingTarget.None;
            m_SnowBrushPrefab.m_BrushMaterial = templateBrushMaterial;

            TerraformingBrush brushComponent = m_SnowBrushPrefab.AddComponent<TerraformingBrush>();
            brushComponent.hideFlags = HideFlags.DontSave;
            brushComponent.m_ToolStrength = 1f;
            brushComponent.m_DefaultBrushSize = 100f;
            brushComponent.m_DefaultBrushStrength = 0.5f;
            brushComponent.m_DefaultBrushTargetHeight = 0f;

            UIObject uiObject = m_SnowBrushPrefab.AddComponent<UIObject>();
            uiObject.hideFlags = HideFlags.DontSave;
            uiObject.m_Group = targetCategory;
            uiObject.m_Priority = 95;
            uiObject.m_IsDebugObject = false;
            uiObject.m_Icon = Mod.IconRegistered ? $"coui://{Mod.UiHostName}/SnowBrush.svg" : m_DefaultIcon;

            if (!m_PrefabSystem.AddPrefab(m_SnowBrushPrefab))
            {
                Object.Destroy(m_SnowBrushPrefab);
                m_SnowBrushPrefab = null;
                Mod.Log.Warn("Failed to register SnowBrush prefab with PrefabSystem.");
                return;
            }

            if (m_PrefabSystem.TryGetEntity(m_SnowBrushPrefab, out Entity entity))
            {
                m_SnowBrushEntity = entity;
                m_Initialized = true;

                // Do NOT manually invoke UpdateSystem.Update(PrefabUpdate) here:
                // PrefabSystem.OnUpdate() runs PrefabUpdate automatically on the next frame.
                Mod.Log.Info($"Registered SnowBrush prefab (Entity={entity}) in category '{targetCategory.name}' " +
                             $"(TerrainMaterials='{m_TerrainMaterialsCategory?.name}', Surfaces='{m_SurfacesCategory?.name}', Terraforming='{m_TerraformingCategory?.name}').");
            }
            else
            {
                Mod.Log.Warn("SnowBrush prefab added, but entity lookup failed.");
            }
        }

        private void EnsureRegisteredInToolbarCategory()
        {
            if (m_SnowBrushPrefab == null || m_SnowBrushEntity == Entity.Null || !EntityManager.Exists(m_SnowBrushEntity))
            {
                return;
            }

            UIAssetCategoryPrefab targetCategory = ResolveTargetCategory();
            if (targetCategory == null)
            {
                return;
            }

            UIGroupPrefab resolvedGroup = UIAssetCategoryMerge.Resolve(targetCategory);
            if (!m_PrefabSystem.TryGetEntity(resolvedGroup, out Entity groupEntity) || groupEntity == Entity.Null)
            {
                Mod.Log.Warn($"Could not resolve entity for UI category '{targetCategory.name}'.");
                return;
            }

            // Ensure UIObjectData is present and points to groupEntity
            if (!EntityManager.HasComponent<UIObjectData>(m_SnowBrushEntity))
            {
                EntityManager.AddComponentData(m_SnowBrushEntity, new UIObjectData
                {
                    m_Group = groupEntity,
                    m_Priority = 95
                });
            }
            else
            {
                UIObjectData data = EntityManager.GetComponentData<UIObjectData>(m_SnowBrushEntity);
                if (data.m_Group != groupEntity)
                {
                    RemoveFromGroup(data.m_Group);
                    data.m_Group = groupEntity;
                    data.m_Priority = 95;
                    EntityManager.SetComponentData(m_SnowBrushEntity, data);
                }
            }

            // Ensure SnowBrushEntity is inside the category's UIGroupElement buffer
            if (EntityManager.HasBuffer<UIGroupElement>(groupEntity))
            {
                DynamicBuffer<UIGroupElement> buffer = EntityManager.GetBuffer<UIGroupElement>(groupEntity);
                bool found = false;
                for (int i = 0; i < buffer.Length; i++)
                {
                    if (buffer[i].m_Prefab == m_SnowBrushEntity)
                    {
                        found = true;
                        break;
                    }
                }

                if (!found)
                {
                    buffer.Add(new UIGroupElement(m_SnowBrushEntity));
                    Mod.Log.Info($"Re-added SnowBrushEntity ({m_SnowBrushEntity}) to UIGroupElement buffer of '{resolvedGroup.name}'.");
                }

                Mod.Log.Info($"Category '{resolvedGroup.name}' now has {buffer.Length} toolbar items (SnowBrush wasAlreadyInBuffer={found}, Locked={EntityManager.HasEnabledComponent<Locked>(m_SnowBrushEntity)}).");
            }
        }

        private UIAssetCategoryPrefab ResolveTargetCategory()
        {
            ToolbarCategoryOption option = Mod.Settings?.ToolbarCategory ?? ToolbarCategoryOption.Auto;

            switch (option)
            {
                case ToolbarCategoryOption.TerrainMaterials:
                    return m_TerrainMaterialsCategory ?? m_SurfacesCategory ?? m_TerraformingCategory;
                case ToolbarCategoryOption.Surfaces:
                    return m_SurfacesCategory ?? m_TerrainMaterialsCategory ?? m_TerraformingCategory;
                case ToolbarCategoryOption.Terraforming:
                    return m_TerraformingCategory ?? m_TerrainMaterialsCategory ?? m_SurfacesCategory;
                case ToolbarCategoryOption.Auto:
                default:
                    return m_TerrainMaterialsCategory ?? m_SurfacesCategory ?? m_TerraformingCategory;
            }
        }

        private void RemoveFromGroup(Entity group)
        {
            if (!EntityManager.HasBuffer<UIGroupElement>(group)) return;
            var buffer = EntityManager.GetBuffer<UIGroupElement>(group);
            for (int i = buffer.Length - 1; i >= 0; --i)
                if (buffer[i].m_Prefab == m_SnowBrushEntity) buffer.RemoveAt(i);
        }

        private void ApplySelectedCategory()
        {
            if (m_SnowBrushPrefab == null)
            {
                return;
            }

            UIAssetCategoryPrefab targetCategory = ResolveTargetCategory();
            if (targetCategory == null)
            {
                return;
            }

            if (m_SnowBrushPrefab.TryGet<UIObject>(out var uiObject) && uiObject.m_Group != targetCategory)
            {
                if (EntityManager.HasComponent<UIObjectData>(m_SnowBrushEntity))
                    RemoveFromGroup(EntityManager.GetComponentData<UIObjectData>(m_SnowBrushEntity).m_Group);
                uiObject.m_Group = targetCategory;
                m_PrefabSystem.UpdatePrefab(m_SnowBrushPrefab);
                Mod.Log.Info($"Moved SnowBrush to toolbar category '{targetCategory.name}'.");
            }
        }
    }
}
