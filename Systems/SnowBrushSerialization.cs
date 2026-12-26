using Colossal.Serialization.Entities;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;

namespace SnowBrush.Systems
{
    public partial class SnowBrushSystem
    {
        // Keep the original v3 wire format. Each filtered block has a fixed length.
        private const int kSerializationVersion = 3;

        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
        {
            writer.Write(kSerializationVersion);
            writer.Write(HasEdits);

            if (!HasEdits)
            {
                return;
            }

            // Colossal's stride overload applies the same native byte filter directly to the
            // serializer's own buffer. No 32 MiB / 16 MiB intermediate copies are needed.
            writer.Write(m_PaintedSnow.Reinterpret<byte>(sizeof(ushort)), sizeof(ushort));
            writer.Write(m_EraseMask, sizeof(byte));
        }

        public void Deserialize<TReader>(TReader reader) where TReader : IReader
        {
            ResetBuffers();
            reader.Read(out int version);
            if (version < 1 || version > kSerializationVersion)
            {
                Mod.Log.Warn($"Unsupported SnowBrush block v{version}. No brush layer loaded.");
                return;
            }
            reader.Read(out bool hasEdits);
            if (!hasEdits) return;

            // Publish the layer only after BOTH blocks have been read successfully.
            try
            {
                EnsurePaintBuffers();
                if (version == kSerializationVersion)
                {
                    reader.Read(m_PaintedSnow.Reinterpret<byte>(sizeof(ushort)), sizeof(ushort));
                    reader.Read(m_EraseMask, sizeof(byte));
                }
                else
                {
                    int shift = kSerializationVersion - version;
                    int length = kPixelCount >> (shift * 2);
                    using (var oldSnow = new NativeArray<ushort>(length, Allocator.Persistent))
                    using (var oldErase = new NativeArray<byte>(length, Allocator.Persistent))
                    {
                        reader.Read(oldSnow.Reinterpret<byte>(sizeof(ushort)), sizeof(ushort));
                        reader.Read(oldErase, sizeof(byte));
                        new UpgradeJob
                        {
                            Shift = shift, OldSnow = oldSnow, OldErase = oldErase,
                            Snow = m_PaintedSnow, EraseMask = m_EraseMask
                        }.Schedule(kPixelCount, 8192).Complete();
                    }
                }
                ScanTiles(default, kTileGridSize, kTileCount, true);
                if (!HasEdits) ResetBuffers();
                else m_Dirty = AllDirty;
                Mod.Log.Info($"Read SnowBrush v{version} (paint={((m_Layers & Paint) != 0)}, mask={((m_Layers & Erase) != 0)}).");
            }
            catch
            {
                ResetBuffers();
                // Let the game serializer handle stream errors rather than guessing the next block.
                throw;
            }
        }

        [BurstCompile]
        private struct UpgradeJob : IJobParallelFor
        {
            public int Shift;
            [ReadOnly] public NativeArray<ushort> OldSnow;
            [ReadOnly] public NativeArray<byte> OldErase;
            [WriteOnly] public NativeArray<ushort> Snow;
            [WriteOnly] public NativeArray<byte> EraseMask;

            public void Execute(int i)
            {
                int source = SnowBrushMath.LegacyIndex(i % kTexSize, i / kTexSize, Shift);
                Snow[i] = OldSnow[source];
                EraseMask[i] = OldErase[source];
            }
        }

        public void SetDefaults(Context context) => ResetBuffers();

        public void PostDeserialize(Context context)
        {
            // Let PreCulling bind maps after the vanilla weather and terrain are ready.
            if (HasEdits) m_Dirty = AllDirty;
        }
    }
}
