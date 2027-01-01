using System;
using System.Collections.Generic;
using Game.Rendering;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace SnowBrush.Systems
{
    public partial class SnowBrushSystem
    {
        private static readonly int s_DecalLayerMaskId = Shader.PropertyToID("colossal_DecalLayerMask");
        private Texture m_DecalTexture;
        private readonly SnowBrushPatches m_DecalQueue = new SnowBrushPatches();
        private Texture2D m_FlatNormalTex;
        private Texture2D m_SnowMaskTex;
        private Material m_DecalMaterial;
        private Mesh m_DecalBoxMesh;
        private bool m_DecalInitAttempted;
        private int m_LastDecalLayerMaskInt = -1;
        private const int PatchSize = SnowBrushPatches.Size;
        private Texture2D m_DecalPatch;

        private void ReleaseDecal()
        {
            m_DecalQueue.Clear();
            DestroyTexture(ref m_DecalTexture);
            DestroyTexture(ref m_DecalPatch);
            DestroyTexture(ref m_FlatNormalTex);
            DestroyTexture(ref m_SnowMaskTex);
            if (m_DecalMaterial != null) UnityEngine.Object.Destroy(m_DecalMaterial);
            if (m_DecalBoxMesh != null) UnityEngine.Object.Destroy(m_DecalBoxMesh);
            m_DecalMaterial = null;
            m_DecalBoxMesh = null;
            m_DecalInitAttempted = false;
        }

        private void UploadDecal()
        {
            bool first = m_DecalTexture == null;
            if (first)
            {
                m_DecalTexture = CreateMap(GraphicsFormat.R8G8B8A8_SRGB, "SnowBrush_LotDecalSnowMap_4K");
                m_DecalMaterial.SetTexture("_BaseColorMap", m_DecalTexture);
            }
            if (m_DecalTexture is Texture2D cpu)
            {
                FillDecal(cpu, int2.zero);
                return;
            }
            if (first)
            {
                // The rest of the target is transparent, including empty saves.
                for (int i = 0; i < kTileCount; i++)
                {
                    if ((m_ActiveTiles[i] & Paint) == 0) continue;
                    int2 p = new int2(i % kTileGridSize, i / kTileGridSize) * TileSize;
                    m_DecalQueue.Mark(p, p);
                }
            }
            else m_DecalQueue.Mark(m_DirtyMin, m_DirtyMax);
        }

        private void UploadDecalPatch()
        {
            if (m_DecalPatch == null)
                m_DecalPatch = CreateTexture(PatchSize, GraphicsFormat.R8G8B8A8_SRGB, "SnowBrush_DecalPatch");
            int2 p = m_DecalQueue.Next();
            FillDecal(m_DecalPatch, p);
            Graphics.CopyTexture(m_DecalPatch, 0, 0, 0, 0, PatchSize, PatchSize, m_DecalTexture, 0, 0, p.x, p.y);
        }

        private void FillDecal(Texture2D texture, int2 offset)
        {
            int size = texture.width;
            new CompositeDecalSnowMapJob
            {
                m_PaintedSnow = m_PaintedSnow, m_ActiveTiles = m_ActiveTiles,
                m_Offset = offset, m_Size = size, m_Output = texture.GetRawTextureData<Color32>()
            }.Schedule(size * size, 4096).Complete();
            texture.Apply(false, false);
        }

        private void EnsureDecalResources()
        {
            if (m_DecalMaterial != null && m_DecalBoxMesh != null)
            {
                return;
            }
            if (m_DecalInitAttempted)
            {
                return;
            }
            m_DecalInitAttempted = true;

            try
            {
                // Always create a fresh Material directly from BH/Decals/DefaultDecalShader rather than
                // cloning a vanilla material (vanilla materials have ENABLE_VT enabled, which ignores
                // _BaseColorMap and would project a virtual-textured decal over the entire map!).
                Shader decalShader = Shader.Find("BH/Decals/DefaultDecalShader");
                if (decalShader == null)
                {
                    // Fallback: grab the Shader reference from a loaded decal material
                    Material[] loadedMats = Resources.FindObjectsOfTypeAll<Material>();
                    for (int i = 0; i < loadedMats.Length; i++)
                    {
                        if (loadedMats[i] != null && loadedMats[i].shader != null &&
                            loadedMats[i].shader.name == "BH/Decals/DefaultDecalShader")
                        {
                            decalShader = loadedMats[i].shader;
                            break;
                        }
                    }
                }

                if (decalShader == null || !decalShader.isSupported)
                {
                    Mod.Log.Warn("BH/Decals/DefaultDecalShader not found; building lot snow decal disabled.");
                    return;
                }

                m_DecalMaterial = new Material(decalShader)
                {
                    name = "SnowBrush_LotSnowDecalMaterial",
                    hideFlags = HideFlags.DontSave,
                };

                // Force non-VT, non-DOTS DBufferMesh variant (samples _BaseColorMap directly via Graphics.RenderMesh)
                m_DecalMaterial.shaderKeywords = Array.Empty<string>();
                m_DecalMaterial.DisableKeyword("ENABLE_VT");
                m_DecalMaterial.DisableKeyword("DOTS_INSTANCING_ON");
                m_DecalMaterial.DisableKeyword("INSTANCING_ON");
                m_DecalMaterial.DisableKeyword("PROCEDURAL_INSTANCING_ON");
                m_DecalMaterial.DisableKeyword("_TANGENTSPACE_OCTO");
                m_DecalMaterial.enableInstancing = false;
                m_DecalMaterial.EnableKeyword("_MATERIAL_AFFECTS_ALBEDO");
                m_DecalMaterial.EnableKeyword("_MATERIAL_AFFECTS_NORMAL");
                m_DecalMaterial.EnableKeyword("_MATERIAL_AFFECTS_MASKMAP");

                // 1x1 flat normal for UnpackNormalAG: nx = (R * A) * 2 - 1, ny = G * 2 - 1 -> (255, 128, 255, 128) = (0, 0, 1)
                m_FlatNormalTex = new Texture2D(1, 1, GraphicsFormat.R8G8B8A8_UNorm, TextureCreationFlags.None)
                {
                    name = "SnowBrush_FlatNormal",
                    hideFlags = HideFlags.DontSave,
                };
                m_FlatNormalTex.SetPixelData(new Color32[] { new Color32(255, 128, 255, 128) }, 0);
                m_FlatNormalTex.Apply(false, true);

                // 1x1 matte snow mask: R=0 (metallic), G=255 (AO), B=0, A=56 (~0.22 smoothness)
                m_SnowMaskTex = new Texture2D(1, 1, GraphicsFormat.R8G8B8A8_UNorm, TextureCreationFlags.None)
                {
                    name = "SnowBrush_SnowMask",
                    hideFlags = HideFlags.DontSave,
                };
                m_SnowMaskTex.SetPixelData(new Color32[] { new Color32(0, 255, 0, 56) }, 0);
                m_SnowMaskTex.Apply(false, true);

                m_DecalMaterial.SetTexture("_NormalMap", m_FlatNormalTex);
                m_DecalMaterial.SetTexture("_MaskMap", m_SnowMaskTex);
                m_DecalMaterial.SetColor("_BaseColor", new UnityEngine.Color(0.93f, 0.95f, 0.98f, 1.0f));
                m_DecalMaterial.SetFloat("_Metallic", 0.0f);
                m_DecalMaterial.SetFloat("_Smoothness", 0.22f);
                m_DecalMaterial.SetFloat("_NormalOpacity", 0.85f);
                m_DecalMaterial.SetFloat("_MetallicOpacity", 1.0f);
                m_DecalMaterial.SetFloat("_NormalAlphaSource", 0.0f);
                m_DecalMaterial.SetFloat("_MetallicAlphaSource", 0.0f);
                m_DecalMaterial.SetFloat("_AffectAlbedo", 1.0f);
                m_DecalMaterial.SetFloat("_AffectNormal", 1.0f);
                m_DecalMaterial.SetFloat("_AffectMetal", 1.0f);
                m_DecalMaterial.SetFloat("_AffectSmoothness", 1.0f);
                m_DecalMaterial.SetFloat("_EnableDecalLayers", 1.0f);
                m_DecalMaterial.SetFloat("_DecalColorMask0", 15.0f);
                m_DecalMaterial.SetFloat("_DecalColorMask1", 15.0f);
                m_DecalMaterial.SetFloat("_DecalColorMask2", 15.0f);
                m_DecalMaterial.SetFloat("_DecalColorMask3", 15.0f);
                m_DecalMaterial.SetFloat("_DrawOrder", 200.0f);
                m_DecalMaterial.SetVector("colossal_TextureArea", new Vector4(0f, 0f, 1f, 1f));
                m_DecalMaterial.SetVector("colossal_MeshSize", new Vector4(1f, 1f, 1f, 0f));
                m_DecalMaterial.SetFloat("colossal_LodDistanceFactor", 100000f);

                // Match AreaBatchSystem's shader.renderQueue so RenderParams.rendererPriority=200 sorts cleanly on top
                m_DecalMaterial.renderQueue = decalShader.renderQueue;

                m_DecalBoxMesh = CreateUnitDecalCubeMesh();
                m_LastDecalLayerMaskInt = -1;
                Mod.Log.Info($"Initialized lit HDRP snow decal overlay (shader={decalShader.name}, queue={m_DecalMaterial.renderQueue}, keywords=[{string.Join(",", m_DecalMaterial.shaderKeywords)}]).");
            }
            catch (Exception ex)
            {
                Mod.Log.Warn($"Failed to initialize snow decal overlay: {ex}");
            }
        }

        private static Mesh CreateUnitDecalCubeMesh()
        {
            Mesh mesh = new Mesh
            {
                name = "SnowBrush_DecalUnitCube",
                hideFlags = HideFlags.DontSave,
            };
            mesh.vertices = new Vector3[8]
            {
                new Vector3(-0.5f, -0.5f, -0.5f),
                new Vector3(-0.5f, -0.5f,  0.5f),
                new Vector3( 0.5f, -0.5f,  0.5f),
                new Vector3( 0.5f, -0.5f, -0.5f),
                new Vector3(-0.5f,  0.5f, -0.5f),
                new Vector3(-0.5f,  0.5f,  0.5f),
                new Vector3( 0.5f,  0.5f,  0.5f),
                new Vector3( 0.5f,  0.5f, -0.5f),
            };
            mesh.normals = new Vector3[8]
            {
                Vector3.up, Vector3.up, Vector3.up, Vector3.up,
                Vector3.up, Vector3.up, Vector3.up, Vector3.up,
            };
            mesh.tangents = new Vector4[8]
            {
                new Vector4(1f, 0f, 0f, 1f), new Vector4(1f, 0f, 0f, 1f),
                new Vector4(1f, 0f, 0f, 1f), new Vector4(1f, 0f, 0f, 1f),
                new Vector4(1f, 0f, 0f, 1f), new Vector4(1f, 0f, 0f, 1f),
                new Vector4(1f, 0f, 0f, 1f), new Vector4(1f, 0f, 0f, 1f),
            };
            mesh.uv = new Vector2[8];
            mesh.triangles = new int[36]
            {
                0, 1, 5, 5, 4, 0,
                3, 7, 6, 6, 2, 3,
                0, 3, 2, 2, 1, 0,
                4, 5, 6, 6, 7, 4,
                0, 4, 7, 7, 3, 0,
                1, 2, 6, 6, 5, 1,
            };
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one);
            return mesh;
        }

        private void RenderSnowDecal(ScriptableRenderContext context, List<Camera> cameras)
        {
            if ((m_Layers & Paint) == 0 || m_TerrainSystem == null || !(Mod.Settings?.CoverBuildingLots ?? true))
            {
                return;
            }

            if (m_DecalMaterial == null || m_DecalBoxMesh == null || m_DecalTexture == null)
            {
                return;
            }

            float2 areaOffset = m_TerrainSystem.playableOffset;
            float2 areaSize = m_TerrainSystem.playableArea;
            if (areaSize.x <= 0f || areaSize.y <= 0f)
            {
                return;
            }

            DecalLayers mask = DecalLayers.Terrain;
            if (Mod.Settings != null && Mod.Settings.CoverRoads)
            {
                mask |= DecalLayers.Roads;
            }
            int maskInt = (int)mask;
            if (maskInt != m_LastDecalLayerMaskInt)
            {
                m_LastDecalLayerMaskInt = maskInt;
                m_DecalMaterial.SetFloat(s_DecalLayerMaskId, math.asfloat(maskInt));
            }

            float heightScale = math.max(m_TerrainSystem.heightScaleOffset.x, 1024f);
            float heightOffset = m_TerrainSystem.heightScaleOffset.y;
            Vector3 center = new Vector3(
                areaOffset.x + areaSize.x * 0.5f,
                heightOffset + heightScale * 0.5f,
                areaOffset.y + areaSize.y * 0.5f);
            // Generous vertical box height so |p.y| stays well inside the flat yFade==1 region across all elevations
            Vector3 size = new Vector3(areaSize.x, heightScale * 4f + 4000f, areaSize.y);
            Matrix4x4 matrix = Matrix4x4.TRS(center, Quaternion.identity, size);
            Bounds worldBounds = new Bounds(center, size);

            for (int i = 0; i < cameras.Count; i++)
            {
                Camera camera = cameras[i];
                if (camera == null || (camera.cameraType != CameraType.Game && camera.cameraType != CameraType.SceneView))
                {
                    continue;
                }

                RenderParams rparams = new RenderParams(m_DecalMaterial)
                {
                    worldBounds = worldBounds,
                    camera = camera,
                    rendererPriority = 200,
                    shadowCastingMode = ShadowCastingMode.Off,
                    receiveShadows = false,
                };
                Graphics.RenderMesh(in rparams, m_DecalBoxMesh, 0, matrix);
            }
        }
    }
}
