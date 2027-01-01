using Unity.Mathematics;

namespace SnowBrush.Systems
{
    // One deduplicated entry per 256x256 region. The FIFO also bounds latency
    // when the next weather snapshot arrives before the last redraw finishes.
    internal sealed class SnowBrushPatches
    {
        internal const int Size = 256;
        private const int Side = SnowBrushSystem.kTexSize / Size;
        private readonly bool[] m_Queued = new bool[Side * Side];
        private readonly int[] m_Order = new int[Side * Side];
        private int m_First;
        public int Count { get; private set; }

        public void Clear()
        {
            System.Array.Clear(m_Queued, 0, m_Queued.Length);
            Count = m_First = 0;
        }

        public void Mark(int2 min, int2 max, int margin = 0)
        {
            if (math.any(min > max)) return;
            int2 first = math.max(min - margin, 0) / Size;
            int2 last = math.min(max + margin, SnowBrushSystem.kTexSize - 1) / Size;
            for (int y = first.y; y <= last.y; y++)
            for (int x = first.x; x <= last.x; x++)
            {
                int index = y * Side + x;
                if (m_Queued[index]) continue;
                m_Queued[index] = true;
                m_Order[(m_First + Count++) % m_Order.Length] = index;
            }
        }

        public int2 Next()
        {
            int index = m_Order[m_First];
            m_First = (m_First + 1) % m_Order.Length;
            m_Queued[index] = false;
            Count--;
            return new int2(index % Side, index / Side) * Size;
        }
    }
}
