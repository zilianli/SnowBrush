using Unity.Mathematics;

namespace SnowBrush.Systems
{
    // Pure calculations shared by the Burst jobs and the offline regression tests.
    internal static class SnowBrushMath
    {
        // A mask cannot change a dry snow map. A non-decal brush still needs
        // the terrain path to display its paint, even in summer.
        public static bool NeedsTerrain(bool paint, bool mask, bool useDecal, bool naturalSnow) =>
            (paint && !useDecal) || (mask && naturalSnow);

        public static bool ValidBrush(int2 size, int length, float strength, float diameter, float angle, float2 position)
        {
            return size.x > 0 && size.y > 0 && size.x <= length / size.y &&
                math.isfinite(strength) && strength != 0f && math.isfinite(diameter) && diameter > 0f &&
                math.isfinite(angle) && math.all(math.isfinite(position));
        }

        public static bool Stamp(ref ushort snow, ref byte erase, float opacity, float strength,
            float limit, bool allowErase)
        {
            if (!(opacity >= 0.005f) || !math.isfinite(opacity) || strength == 0f)
                return false;

            float t = math.saturate(opacity);
            float smooth = t * t * (3f - 2f * t);
            int before = snow;
            int mask = erase;
            if (strength > 0f)
            {
                float amount = strength * 0.50f;
                float weight = smooth * smooth;
                int cap = (int)math.round(limit * weight * 65535f);
                int add = math.max(1, (int)math.round(math.max(weight, smooth * 0.18f) * amount * 65535f));
                snow = (ushort)math.max(before, math.min(cap, before + add));
                erase = (byte)math.max(0, mask - (int)math.ceil(smooth * amount * 510f));
            }
            else if (before > 0)
            {
                int sub = math.max(1, (int)math.round(smooth * -strength * 0.85f * 65535f));
                snow = (ushort)math.max(0, before - sub);
            }
            else if (allowErase)
            {
                erase = (byte)math.min(255, mask + (int)math.ceil(smooth * -strength * 0.85f * 510f));
            }
            return before != snow || mask != erase;
        }

        public static ushort Composite(ushort natural, ushort painted, int erase)
        {
            return (ushort)math.max(painted, natural * (255 - erase) / 255);
        }

        public static float4 ObjectWetness(float4 weather, float snow, byte erase)
        {
            weather.yw *= (255 - erase) * (1f / 255f);
            float paint = math.saturate((snow - 0.012f) / 0.16f);
            if (paint > 0f)
            {
                weather.xz = 0f;
                weather.yw = math.max(weather.yw, paint);
            }
            return weather;
        }

        public static int LegacyIndex(int x, int y, int shift)
        {
            return (x >> shift) + (y >> shift) * (4096 >> shift);
        }
    }
}
