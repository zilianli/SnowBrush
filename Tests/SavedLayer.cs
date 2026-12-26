using System.IO.Compression;
using Colossal.AssetPipeline.Native;
using Colossal.Serialization.Entities;
using SnowBrush.Systems;

// Optional smoke test for a trusted, locally created CS2 1.7 QA city with a painted v3 layer.
// Only read the archive. Match the exact standalone frame size, header and layer signature.
internal static class SavedLayer
{
    internal static void Verify(string file)
    {
        const int body = 5 + 3 * 4096 * 4096;
        const int frame = 4 + body;
        using var zip = ZipFile.OpenRead(file);
        var entry = zip.Entries.Single(e => e.Name.EndsWith(".SaveGameData", StringComparison.Ordinal));
        using var reader = new BinaryReader(entry.Open());
        int header = reader.ReadInt32();
        if (header < 0 || header > 1024 * 1024) throw new InvalidDataException("Unrecognized game header.");
        reader.BaseStream.ReadExactly(new byte[header]);
        long available = entry.Length - 4 - header;
        byte[] discard = new byte[65536];
        while (available >= 8)
        {
            int size = reader.ReadInt32(), packed = reader.ReadInt32();
            available -= 8;
            if (size == 0 && packed == 0) continue;
            if (packed <= 0 || packed > available) throw new InvalidDataException("Bad game buffer length.");
            available -= packed;
            if (size != frame || packed > frame * 2)
            {
                while (packed > 0)
                {
                    int part = Math.Min(discard.Length, packed);
                    reader.BaseStream.ReadExactly(discard.AsSpan(0, part));
                    packed -= part;
                }
                continue;
            }
            byte[] source = new byte[packed], raw = new byte[frame];
            reader.BaseStream.ReadExactly(source);
            if (packed < 4 || BitConverter.ToUInt32(source) != 0xfd2fb528) continue;
            unsafe
            {
                fixed (byte* src = source, dst = raw)
                    if (NativeCompression.DecompressData((IntPtr)src, packed, (IntPtr)dst, frame, CompressionFormat.ZSTD) != frame)
                        throw new InvalidDataException("Failed to decompress QA frame.");
            }
            if (BitConverter.ToInt32(raw) != body || BitConverter.ToInt32(raw, 4) != 3 || raw[8] != 1) continue;
            using var input = new Block();
            input.Write(raw.AsSpan(4));
            input.Position = 0;
            using var city = new SnowBrushSystem();
            city.Deserialize(input);
            if (!city.HasEdits || input.Position != body) throw new InvalidDataException("Incomplete QA layer.");
            using var output = new Block();
            city.Serialize(output);
            if (output.Length != body || !output.GetBuffer().AsSpan(0, body).SequenceEqual(raw.AsSpan(4)))
                throw new InvalidDataException("Snow Brush layer changed on round trip.");
            int paint = 0, mask = 0;
            foreach (var pixel in city.m_PaintedSnow.Span) if (pixel != 0) paint++;
            foreach (var pixel in city.m_EraseMask.Span) if (pixel != 0) mask++;
            Console.WriteLine($"PASS real save v3, {paint} painted, {mask} masked, {frame} bytes ({packed} compressed), byte-identical body.");
            return;
        }
        throw new InvalidDataException("No standalone edited v3 frame in this test city.");
    }
}
