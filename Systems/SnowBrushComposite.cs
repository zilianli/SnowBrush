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

        private readonly SnowBrushPatches m_TerrainQueue = new SnowBrushPatches();
        private bool m_TerrainMaskOnly;
        private int m_TerrainUninitialized;
        private bool m_NaturalSnow;

        private static Texture CreateMap(GraphicsFormat format, string name)
        {
            // The GPU owns the destination. Upload just the small staging texture.
            var support = SystemInfo.copyTextureSupport;
            if ((support & CopyTextureSupport.TextureToRT) != 0 &&
                SystemInfo.IsFormatSupported(format, FormatUsage.Render) &&
                SystemInfo.IsFormatSupported(format, FormatUsage.Sample))
            {
                var rt = new RenderTexture(kTexSize, kTexSize, 0, format)
                {
                    name = name, hideFlags = HideFlags.DontSave,
                    wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear,
                    useMipMap = false, autoGenerateMips = false
                };
                if (rt.Create() && rt.graphicsFormat == format)
                {
                    // Blank decal regions need no CPU fill or upload.
                    var previous = RenderTexture.active;
                    try
                    {
                        RenderTexture.active = rt;
                        GL.Clear(false, true, Color.clear);
                    }
                    finally { RenderTexture.active = previous; }
                    return rt;
                }
                UnityEngine.Object.Destroy(rt);
            }
            // Matching CPU texture and full upload on devices without region copies.
            return CreateTexture(kTexSize, format, name);
        }

        private void ReleaseTerrain()
        {
            m_TerrainQueue.Clear();
            m_TerrainUninitialized = 0;
            DestroyTexture(ref m_TerrainPatch);
            DestroyTexture(ref m_TerrainTexture);
        }

        private void CompositeSnowMaps(bool useDecal)
        {
            bool painted = (m_Layers & Paint) != 0;
            bool maskOnly = useDecal || !painted;
            bool needTerrain = SnowBrushMath.NeedsTerrain(painted, (m_Layers & Erase) != 0, useDecal, m_NaturalSnow);
            if (!needTerrain)
            {
                if (m_TerrainTexture != null) ReleaseTerrain();
            }
            else
            {
                bool full = m_TerrainTexture == null || m_TerrainMaskOnly != maskOnly ||
                    (m_Dirty & (Weather | SettingsChanged)) != 0;
                bool changed = full || (m_Dirty & Erase) != 0 || (!maskOnly && (m_Dirty & Paint) != 0);
                m_TerrainMaskOnly = maskOnly;
                if (m_TerrainTexture == null)
                {
                    m_TerrainTexture = CreateMap(GraphicsFormat.R16G16_UNorm, "SnowBrush_TerrainSnowMap_4K");
                    if (m_TerrainTexture is RenderTexture)
                        m_TerrainUninitialized = (kTexSize / PatchSize) * (kTexSize / PatchSize);
                }
                if (changed && m_TerrainTexture is Texture2D cpu)
                {
                    TerrainJob(cpu, int2.zero, maskOnly).Complete();
                    cpu.Apply(false, false);
                }
                else if (changed)
                {
                    if (full) m_TerrainQueue.Mark(0, kTexSize - 1);
                    else m_TerrainQueue.Mark(m_DirtyMin, m_DirtyMax, TileSize);
                }
            }

            if (!painted && !m_NaturalSnow)
            {
                // Keep the mask in the save. Re-activate it as soon as snow returns.
                RestoreGlobalSnowMap();
                DestroyTexture(ref m_GlobalTexture);
                return;
            }
            if (m_GlobalTexture != null && (m_Dirty & (Weather | Paint | Erase)) == 0) return;
            if (m_GlobalTexture == null)
                m_GlobalTexture = CreateTexture(kVanillaTexSize, GraphicsFormat.R16G16_UNorm, "SnowBrush_GlobalSnowMap_1K");
            new CompositeGlobalSnowMapJob
            {
                m_PaintedSnow = m_PaintedSnow, m_EraseMask = m_EraseMask, m_ActiveTiles = m_ActiveTiles,
                m_VanillaSnow = m_VanillaSnowCache, m_Output = m_GlobalTexture.GetRawTextureData<SnowSystem.ushort2>()
            }.Schedule(kVanillaPixelCount, 2048).Complete();
            m_GlobalTexture.Apply(false, false);
        }

        private void DrainPatches()
        {
            if (m_DecalQueue.Count + m_TerrainQueue.Count == 0) return;
            // Yield after a small CPU budget. Both maps progress even on slow frames.
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            long budget = System.Diagnostics.Stopwatch.Frequency / (UnityEngine.Time.unscaledDeltaTime > .016f ? 1500 : 600);
            for (int i = 0; i < 12; i++)
            {
                if (m_DecalQueue.Count > 0) UploadDecalPatch();
                if (m_TerrainQueue.Count > 0)
                {
                    if (m_TerrainPatch == null)
                        m_TerrainPatch = CreateTexture(PatchSize, GraphicsFormat.R16G16_UNorm, "SnowBrush_TerrainPatch");
                    int2 p = m_TerrainQueue.Next();
                    TerrainJob(m_TerrainPatch, p, m_TerrainMaskOnly).Complete();
                    m_TerrainPatch.Apply(false, false);
                    Graphics.CopyTexture(m_TerrainPatch, 0, 0, 0, 0, PatchSize, PatchSize, m_TerrainTexture, 0, 0, p.x, p.y);
                    if (m_TerrainUninitialized > 0) m_TerrainUninitialized--;
                }
                if (m_DecalQueue.Count + m_TerrainQueue.Count == 0 ||
                    System.Diagnostics.Stopwatch.GetTimestamp() - start >= budget) break;
            }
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
