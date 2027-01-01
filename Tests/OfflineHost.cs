// Run the production serializer offline, with a minimal in-memory stream and synchronous jobs.
// These substitutes are excluded from the mod. No game assets or save files are written.
using System.Runtime.InteropServices;
using Colossal.Serialization.Entities;
using Colossal.AssetPipeline.Native;
using Unity.Collections;

namespace Unity.Collections
{
    public enum Allocator { Persistent }
    public class ReadOnlyAttribute : Attribute { }
    public class WriteOnlyAttribute : Attribute { }
    public unsafe struct NativeArray<T> : IDisposable where T : unmanaged
    {
        private T* data;
        public int Length { get; }
        public NativeArray(int size, Allocator allocator)
        {
            Length = size;
            data = (T*)NativeMemory.AllocZeroed((nuint)size, (nuint)sizeof(T));
        }
        private NativeArray(T* data, int count) { this.data = data; Length = count; }
        public NativeArray<U> Reinterpret<U>(int oldSize) where U : unmanaged
        {
            if (oldSize != sizeof(T)) throw new InvalidOperationException();
            return new NativeArray<U>((U*)data, Length * oldSize / sizeof(U));
        }
        public Span<T> Span => new Span<T>(data, Length);
        public T this[int i] { get => Span[i]; set => Span[i] = value; }
        public void* GetUnsafePtr() => data;
        public void* GetUnsafeReadOnlyPtr() => data;
        public void Dispose() { NativeMemory.Free(data); data = null; }
    }
}
namespace Unity.Collections.LowLevel.Unsafe
{
    public class NativeDisableParallelForRestrictionAttribute : Attribute { }
}
namespace Unity.Burst { public class BurstCompileAttribute : Attribute { } }
namespace Unity.Jobs
{
    public interface IJobParallelFor { void Execute(int i); }
    public static class Jobs
    {
        public static Action Schedule<T>(this T job, int n, int batch) where T : struct, IJobParallelFor =>
            () => { for (int i = 0; i < n; ++i) job.Execute(i); };
        public static void Complete(this Action task) => task();
    }
}
namespace Colossal.Serialization.Entities
{
    public class Context { }
    public interface IWriter { void Write(int v); void Write(bool v); void Write(NativeArray<byte> v, int stride); }
    public interface IReader { void Read(out int v); void Read(out bool v); void Read(NativeArray<byte> v, int stride); }
    public class Block : MemoryStream, IWriter, IReader
    {
        public void Write(int v) => Write(BitConverter.GetBytes(v));
        public void Write(bool v) => WriteByte((byte)(v ? 1 : 0));
        public unsafe void Write(NativeArray<byte> v, int stride)
        {
            long offset = Position;
            SetLength(offset + v.Length);
            fixed (byte* target = GetBuffer())
                NativeCompression.FilterDataBeforeWrite((IntPtr)v.GetUnsafeReadOnlyPtr(), (IntPtr)(target + offset), v.Length, stride);
            Position += v.Length;
        }
        public void Read(out int v) { Span<byte> b = stackalloc byte[4]; ReadExactly(b); v = BitConverter.ToInt32(b); }
        public void Read(out bool v) { int b = ReadByte(); if (b < 0) throw new EndOfStreamException(); v = b != 0; }
        public unsafe void Read(NativeArray<byte> v, int stride)
        {
            if (Length - Position < v.Length) throw new EndOfStreamException();
            fixed (byte* source = GetBuffer())
                NativeCompression.UnfilterDataAfterRead((IntPtr)(source + Position), (IntPtr)v.GetUnsafePtr(), v.Length, stride);
            Position += v.Length;
        }
    }
}
namespace SnowBrush.Systems
{
    static class Mod
    {
        public static class Log
        {
            public static void Warn(string msg) => Console.WriteLine(msg);
            public static void Info(string msg) => Console.WriteLine(msg);
        }
    }

    public partial class SnowBrushSystem : IDisposable
    {
        public const int kTexSize = 4096;
        private const int kPixelCount = 4096 * 4096, Paint = 1, Erase = 2,
            AllDirty = 15, kTileCount = 4096, kTileGridSize = 64;
        private int m_Layers, m_Dirty;
        public bool Dirty => m_Dirty != 0;
        public bool HasEdits => m_Layers != 0;
        public NativeArray<ushort> m_PaintedSnow;
        public NativeArray<byte> m_EraseMask;
        public void EnsurePaintBuffers()
        {
            m_PaintedSnow = new NativeArray<ushort>(kPixelCount, Allocator.Persistent);
            m_EraseMask = new NativeArray<byte>(kPixelCount, Allocator.Persistent);
        }
        private void ResetBuffers()
        {
            m_Layers = m_Dirty = 0;
            m_PaintedSnow.Dispose();
            m_EraseMask.Dispose();
        }
        public void Dispose() => ResetBuffers();
        private void ScanTiles(int start, int width, int count, bool all)
        {
            using var tiles = new NativeArray<byte>(kTileCount, Allocator.Persistent);
            var scan = new ScanTilesJob
            {
                m_PaintedSnow = m_PaintedSnow, m_EraseMask = m_EraseMask,
                m_Tiles = tiles, m_All = true, m_Width = width
            };
            m_Layers = 0;
            for (int i = 0; i < count; i++) { scan.Execute(i); m_Layers |= tiles[i]; }
        }
        public void MarkDirty() => ScanTiles(0, 64, 4096, true);
    }
}
