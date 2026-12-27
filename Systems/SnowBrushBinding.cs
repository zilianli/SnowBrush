using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnowBrush.Systems
{
    // Trees and other vegetation sample the global _SnowMap, which the game also writes.
    public partial class SnowBrushSystem
    {
        private static readonly int s_SnowMapId = Shader.PropertyToID("_SnowMap");

        private void BindGlobalSnowMap()
        {
            if (m_GlobalTexture != null) Shader.SetGlobalTexture(s_SnowMapId, m_GlobalTexture);
        }

        // SnowSystem rebinds its own map every fourth simulation step, in LateUpdate and therefore
        // after our PreCulling update. Bind again right before rendering, or the painted snow on
        // trees disappears for that frame.
        private void RebindBeforeRendering(ScriptableRenderContext context, List<Camera> cameras) => BindGlobalSnowMap();

        // TerrainRenderSystem binds its own map on every PreCulling pass before this system.
        // Stop overriding the terrain when the layer is released. Its shader treats _SnowMap
        // as a runtime uniform, so reading it back as a material property logs a Unity error.
        // Only the global binding needs an explicit restore while simulation is paused.
        private void RestoreGlobalSnowMap()
        {
            if (m_GlobalTexture != null && Shader.GetGlobalTexture(s_SnowMapId) == m_GlobalTexture)
                Shader.SetGlobalTexture(s_SnowMapId, m_SnowSystem?.SnowDepth);
        }
    }
}
