// Replays the game's frame order against the production binding code, with a dictionary for Shader globals.
using UnityEngine;
using UnityEngine.Rendering;

namespace UnityEngine
{
    public class Texture { }
    public class Texture2D : Texture { }
    public class Camera { }
    public static class Shader
    {
        private static readonly Dictionary<int, Texture> globals = new();
        public static int PropertyToID(string name) => name.GetHashCode();
        public static void SetGlobalTexture(int id, Texture value) => globals[id] = value;
        public static Texture GetGlobalTexture(int id) => globals.GetValueOrDefault(id);
    }
}
namespace UnityEngine.Rendering { public struct ScriptableRenderContext { } }

namespace SnowBrush.Systems
{
    public partial class SnowBrushSystem
    {
        private Texture2D m_GlobalTexture;
        private Game.Simulation.SnowSystem m_SnowSystem;

        public static void BindingChecks(Action<bool, string> check)
        {
            var vanilla = new Texture();
            var painted = new Texture2D();
            var brush = new SnowBrushSystem
            {
                m_GlobalTexture = painted, m_SnowSystem = new Game.Simulation.SnowSystem { SnowDepth = vanilla }
            };
            var cameras = new List<Camera>();
            // MainLoop: PreCulling. LateUpdate: SnowSystem on every fourth step. Then rendering.
            int LostFrames(int stepsPerFrame, bool rebind)
            {
                int lost = 0, step = 0;
                for (int frame = 0; frame < 40; frame++)
                {
                    brush.BindGlobalSnowMap();
                    for (int i = 0; i < stepsPerFrame; i++)
                        if (step++ % 4 == 0) Shader.SetGlobalTexture(s_SnowMapId, vanilla);
                    if (rebind) brush.RebindBeforeRendering(default, cameras);
                    if (Shader.GetGlobalTexture(s_SnowMapId) != painted) lost++;
                }
                return lost;
            }
            check(LostFrames(1, false) == 10, "control reproduces the 1.1.0 tree flicker");
            check(LostFrames(0, false) == 0, "control does not flicker while paused");
            for (int steps = 0; steps <= 8; steps++)
                check(LostFrames(steps, true) == 0, "painted snow bound in every rendered frame");

            brush.RestoreGlobalSnowMap();
            check(Shader.GetGlobalTexture(s_SnowMapId) == vanilla, "release returns the game map");
            brush.m_GlobalTexture = null;
            brush.RebindBeforeRendering(default, cameras);
            check(Shader.GetGlobalTexture(s_SnowMapId) == vanilla, "nothing is bound without a brush layer");
        }
    }
}
