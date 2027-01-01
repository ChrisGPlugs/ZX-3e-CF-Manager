// SPDX-License-Identifier: GPL-3.0-or-later
using System.Security.Cryptography;
using Zx3e.Core;

if (args.Length != 1)
{
    Console.Error.WriteLine("Usage: Zx3e.ReferenceTests <folder containing all five extracted reference .hdf files>");
    return 2;
}
var fixtures = new Fixture[]
{
    new("Workbench2.3_4Gb_8Bits.hdf", StorageLayout.Packed8, 7745, 16, 63,
        1998581888, 129, 61, 8322, 8409, 8023, 299, 58,
        "123ba5eb05ed22af4da79bb98a070250e9007d87df8781ca16ef2e827e134a7b"),
    new("Workbench2.3_4Gb_8Bits_Vacio.hdf", StorageLayout.Packed8, 7745, 16, 63,
        1998581888, 129, 61, 199, 199, 198, 1, 0,
        "02d85d2413678b0a607a1f4e98da15a1e2b3e24d218fecbdbaa82498f95caaab"),
    new("Workbench2.3_2Gb_16Bits.hdf", StorageLayout.Full16, 15008, 2, 128,
        1967128832, 129, 61, 8322, 8409, 8023, 299, 58,
        "41058c1d666828235f722ceeb8ebef9bf521b879c35df807ac625c338bcd826b"),
    new("Workbench2.3_2Gb_16Bits_Vacio.hdf", StorageLayout.Full16, 15008, 2, 128,
        1967128832, 129, 61, 199, 199, 198, 1, 0,
        "166cdc2bda6b9b2684f13ac995cd8635c697528e0ee1d6e90e8b0d754fab945c"),
    new("software8.hdf", StorageLayout.Packed8, 40, 8, 32,
        2621568, 8, 1, 22, 76, 19, 3, 5,
        "361586520fb221bb47a2e531aa7c4663e798a051afc51645a0db7dd704d81c06")
};
var manifests = new List<Dictionary<(int Slot, int User, string Name), (long Length, string Sha256, int Extents, bool Header)>>();
int failed = 0;
foreach (var f in fixtures)
{
    string path = Path.Combine(args[0], f.Name);
    Console.WriteLine($"Checking {f.Name} ...");
    try
    {
        using var image = DiskImage.Open(path);
        // DiskImage rejects direct device paths; hash the same ordinary file with read-only sharing.
        string before = Hash(path);
        Require(before == f.Sha, "Fixture SHA-256 differs from the original baseline.");
        Require(image.Layout == f.Layout && image.HdfVersion == 0x10 && image.DataOffset == 128, "Storage format mismatch.");
        Require(image.ImageBytes == f.ImageBytes && image.Geometry == new Geometry(f.Cylinders,f.Heads,f.Spt), "Geometry/size mismatch.");
        Require(image.Partitions.Count == f.Slots, "Partition slots mismatch.");
        int parts = 0, headers = 0, headerless = 0, multi = 0, extents = 0;
        var manifest = new Dictionary<(int Slot, int User, string Name), (long Length, string Sha256, int Extents, bool Header)>();
        foreach (var p in image.Partitions.Where(p => p.Type == 3))
        {
            var catalog = Plus3Dos.Scan(image, p, hash: true);
            parts++;
            Require(catalog.Warnings.Count == 0, $"Directory warning in partition slot {p.Slot}.");
            foreach (var file in catalog.Files)
            {
                Require(file.Sha256 is not null, "File hash missing.");
                Require(file.HeaderWarning is null, $"Header warning in partition slot {p.Slot}.");
                manifest.Add((p.Slot,file.User,file.Name), (file.Length,file.Sha256!,file.Extents,file.HasHeader));
                if (file.HasHeader) headers++; else headerless++;
                if (file.Extents > 1) multi++;
                extents += file.Extents;
            }
        }
        // This check intentionally happens even for count mismatches, while the input remains read-only.
        string after = Hash(path);
        Require(after == before, "Source image changed during regression test.");
        Require(parts == f.Partitions && manifest.Count == f.Files && extents == f.Extents &&
            headers == f.Headers && headerless == f.Headerless && multi == f.Multi,
            $"Counts differ: partitions {parts}, files {manifest.Count}, extents {extents}, headered {headers}, headerless {headerless}, multi {multi}.");
        Console.WriteLine($"PASS: {parts} +3DOS partition(s), {manifest.Count} files, {extents} extents; source SHA-256 unchanged.");
        manifests.Add(manifest);
    }
    catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException or
        UnauthorizedAccessException or InvalidOperationException or OverflowException or NotSupportedException)
    {
        Console.Error.WriteLine($"FAIL: {e.Message}");
        manifests.Add(new());
        failed++;
    }
}
if (failed == 0)
{
    try
    {
        Compare(manifests[0], manifests[2], 8322, "Populated 8/16-bit");
        Compare(manifests[1], manifests[3], 199, "Vacio 8/16-bit");
        Console.WriteLine("PASS: all five genuine reference images and both cross-layout comparisons.");
    }
    catch (InvalidDataException e)
    {
        Console.Error.WriteLine($"FAIL: {e.Message}");
        failed++;
    }
}
return failed == 0 ? 0 : 1;

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidDataException(message);
}
static string Hash(string path)
{
    using var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1024*1024, FileOptions.SequentialScan);
    return Convert.ToHexStringLower(SHA256.HashData(s));
}
static void Compare(Dictionary<(int Slot, int User, string Name), (long Length, string Sha256, int Extents, bool Header)> a,
    Dictionary<(int Slot, int User, string Name), (long Length, string Sha256, int Extents, bool Header)> b,
    int count, string label)
{
    Require(a.Count == count && b.Count == count && a.All(kv => b.TryGetValue(kv.Key,out var other) && kv.Value == other),
        $"{label} file-content/extent hashes differ.");
    Console.WriteLine($"PASS: {label} — {count} matching files.");
}
record Fixture(string Name, StorageLayout Layout, int Cylinders, int Heads, int Spt, long ImageBytes,
    int Slots, int Partitions, int Files, int Extents, int Headers, int Headerless, int Multi, string Sha);
