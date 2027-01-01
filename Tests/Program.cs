using System.Runtime.InteropServices;
using Colossal.AssetPipeline.Native;
using Colossal.Serialization.Entities;
using SnowBrush.Systems;
using Unity.Mathematics;
using static SnowBrush.Systems.SnowBrushMath;

string plugins = Path.Combine(Environment.GetEnvironmentVariable("CSII_INSTALLATIONPATH")!,
    "Cities2_Data", "Plugins", "x86_64");
NativeLibrary.SetDllImportResolver(typeof(NativeCompression).Assembly,
    (name, _, _) => name == "PipelinePlugin" ? NativeLibrary.Load(Path.Combine(plugins, "PipelinePlugin.dll")) : 0);
if (args.Length == 2 && args[0] == "--check-city")
{
    SavedLayer.Verify(args[1]);
    return;
}
int count = 0;
void Check(bool pass, string description)
{
    if (!pass) throw new InvalidOperationException(description);
    count++;
}
for (int flags = 0; flags < 16; ++flags)
{
    bool paint = (flags & 1) != 0, mask = (flags & 2) != 0;
    bool decal = (flags & 4) != 0, natural = (flags & 8) != 0;
    ushort depth = (ushort)(natural ? 1024 : 0);
    bool affectsPaint = paint && !decal && Composite(depth, 65535, 0) != depth;
    bool affectsMask = mask && Composite(depth, 0, 255) != depth;
    Check(NeedsTerrain(paint, mask, decal, natural) == (affectsPaint || affectsMask), "terrain visibility");
}
var patches = new SnowBrushPatches();
patches.Mark(255,256);
Check(patches.Count == 4, "cross patch boundary");
patches.Mark(0,4095);
var seen = new HashSet<int2>();
for(int i = 0; i < 256; i++)
{
    int2 p = patches.Next();
    Check(seen.Add(p) && math.all(p >= 0 & p < 4096) && math.all(p % 256 == 0), "no starvation");
    patches.Mark(0,4095);
    Check(patches.Count == 256, "bounded updates");
}
patches.Clear();
patches.Mark(4096,-1);
Check(patches.Count == 0, "reset and empty bounds");
patches.Mark(4095,4095,64);
Check(patches.Count == 1 && math.all(patches.Next() == 3840), "clamped outer corner");
patches.Mark(240,240,64);
Check(patches.Count == 4, "terrain warp margin");
int2 size = new int2(128, 128);
Check(ValidBrush(size, 16384, 1, 1, 0, 0), "valid shape");
Check(!ValidBrush(size, 16383, 1, 1, 0, 0), "short brush buffer");
Check(!ValidBrush(new int2(int.MaxValue), int.MaxValue, 1, 1, 0, 0), "shape overflow");
Check(!ValidBrush(new int2(0, -1), 10, 1, 1, 0, 0), "invalid dimensions");
Check(!ValidBrush(size, 16384, 0, 1, 0, 0), "zero strength");
Check(!ValidBrush(size, 16384, float.NaN, 1, 0, 0), "nonfinite strength");
Check(!ValidBrush(size, 16384, 1, 1, 0, float.PositiveInfinity), "position");
Check(!ValidBrush(size, 16384, 1, 1, float.NaN, 0), "angle");
ushort snow = 0;
byte erase = 0;
Check(!Stamp(ref snow, ref erase, 1, 0, 1, true), "zero stroke");
Check(!Stamp(ref snow, ref erase, 0, 1, 1, true), "brush gap");
Check(!Stamp(ref snow, ref erase, float.NaN, 1, 1, true), "invalid opacity");
Check(Stamp(ref snow, ref erase, 1, 0.5f, 1, true) && snow == 16384, "one center stamp");
Check(Stamp(ref snow, ref erase, 1, 4, 1, true) && snow == 65535, "saturation");
Check(!Stamp(ref snow, ref erase, 1, 1, 0.1f, true) && snow == 65535, "lowered limit");
Check(Stamp(ref snow, ref erase, 1, -4, 1, true) && snow == 0 && erase == 0, "paint first");
Check(!Stamp(ref snow, ref erase, 1, -4, 1, false) && erase == 0, "natural eraser disabled");
Check(Stamp(ref snow, ref erase, 1, -4, 1, true) && erase == 255, "natural snow mask");
Check(Stamp(ref snow, ref erase, 1, 1, 1, true) && snow > 0 && erase == 0, "repaint");
Check(Composite(32123, 12000, 0) == 32123 && Composite(32123, 0, 255) == 0, "weather blend");
float4 weather = new float4(.25f, .5f, 1f, .9f);
Check(math.all(ObjectWetness(weather, 0, 0) == weather), "natural weather unchanged");
Check(math.all(ObjectWetness(weather, 0, 255) == new float4(.25f, 0, 1, 0)), "erase preserves rain");
Check(math.all(ObjectWetness(weather, 1, 0) == new float4(0, 1, 0, 1)), "painted roof");
var random = new System.Random(8371);
for (int i = 0; i < 100000; ++i)
{
    ushort start = (ushort)random.Next(65536);
    byte mask = (byte)random.Next(256);
    snow = start; erase = mask;
    float strength = (random.NextSingle() - 0.5f) * 8;
    bool changed = Stamp(ref snow, ref erase, random.NextSingle(), strength, random.NextSingle(), false);
    Check(changed == (snow != start || erase != mask), "change flag");
    Check(strength > 0 ? (snow >= start && erase <= mask) : (snow <= start && erase == mask), "monotonic");
}
Console.WriteLine("Brush, mask and weather checks passed.");
using var city = new SnowBrushSystem();
city.MapChecks(Check);
Console.WriteLine("Tile, rotation, decal patch and compositing checks passed.");
SnowBrushSystem.BindingChecks(Check);
Console.WriteLine("Snow map binding checks passed.");
using var saved = new Block();
city.Serialize(saved);
Check(saved.Length == 5, "empty block");
city.EnsurePaintBuffers();
for (int i = 0; i < 4096 * 4096; i += 4093)
{
    city.m_PaintedSnow[i] = (ushort)(i * 37 + 11);
    city.m_EraseMask[i] = (byte)(i * 73 + 17);
}
city.MarkDirty();
saved.Position = 0;
city.Serialize(saved);
Check(saved.Length == 5 + 3 * 4096 * 4096, "v3 block size");
// Independent reference for the original v3 filter-then-write implementation.
unsafe
{
    byte[] scratch = new byte[2 * 4096 * 4096];
    fixed (byte* output = scratch)
    {
        NativeCompression.FilterDataBeforeWrite((IntPtr)city.m_PaintedSnow.GetUnsafeReadOnlyPtr(), (IntPtr)output, scratch.Length, 2);
        Check(saved.GetBuffer().AsSpan(5, scratch.Length).SequenceEqual(scratch), "old v3 painted bytes");
        NativeCompression.FilterDataBeforeWrite((IntPtr)city.m_EraseMask.GetUnsafeReadOnlyPtr(), (IntPtr)output, scratch.Length / 2, 1);
        Check(saved.GetBuffer().AsSpan(5 + scratch.Length, scratch.Length / 2).SequenceEqual(scratch.AsSpan(0, scratch.Length / 2)), "old v3 mask bytes");
    }
}
// The game unfilter operation may reuse the consumed stream bytes as scratch.
byte[] original = saved.ToArray();
saved.Position = 0;
city.Deserialize(saved);
Check(city.m_PaintedSnow[0] == 11 && city.m_EraseMask[0] == 17 &&
    city.m_PaintedSnow[4093] == 20380 && city.m_EraseMask[4093] == 54, "v3 key samples");
Check(city.HasEdits && city.Dirty && saved.Position == saved.Length, "v3 consumed");
using (var second = new Block())
{
    city.Serialize(second);
    Check(second.GetBuffer().AsSpan(0, (int)second.Length).SequenceEqual(original),
        "v3 byte-identical round trip");
}
for (int version = 1; version <= 2; version++)
{
    int scale = 1 << (3 - version);
    int side = 4096 / scale;
    int pixels = side * side;
    using var legacy = new Block();
    legacy.Write(version);
    legacy.Write(true);
    foreach (int stride in new[] { 2, 1 })
    {
        byte[] input = new byte[pixels * stride], output = new byte[input.Length];
        input[0] = 23; input[stride] = 45; input[^stride] = 79;
        unsafe
        {
            fixed (byte* src = input, dst = output)
                NativeCompression.FilterDataBeforeWrite((IntPtr)src, (IntPtr)dst, input.Length, stride);
        }
        legacy.Write(output);
    }
    legacy.Position = 0;
    city.Deserialize(legacy);
    Check(city.HasEdits && legacy.Position == legacy.Length, "legacy consumed");
    foreach (int i in new[] { 0, scale - 1, (scale - 1) * 4096 + scale - 1, scale, 4096 * 4096 - 1 })
    {
        int expected = i == scale ? 45 : i == 4096 * 4096 - 1 ? 79 : 23;
        Check(city.m_PaintedSnow[i] == expected && city.m_EraseMask[i] == expected, "legacy upscale");
    }
}
using (var unknown = new Block())
{
    unknown.Write(999); unknown.Position = 0;
    city.Deserialize(unknown);
    Check(!city.HasEdits, "unknown schema cannot reuse previous city");
}
saved.Position = 0;
saved.Write(original);
saved.SetLength(saved.Length - 1);
saved.Position = 0;
try { city.Deserialize(saved); throw new Exception("short block accepted"); }
catch (EndOfStreamException) { Check(!city.HasEdits, "no partial layers after a failed read"); }
Console.WriteLine($"PASS {count} assertions");
