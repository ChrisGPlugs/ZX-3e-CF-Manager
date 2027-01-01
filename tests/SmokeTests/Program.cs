// SPDX-License-Identifier: GPL-3.0-or-later
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Zx3e.Core;

static void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}
static void Reject(Action action, string message)
{
    try { action(); }
    catch (InvalidDataException) { return; }
    throw new Exception(message);
}
static void RejectOutput(Action action, string message)
{
    try { action(); }
    catch (Exception ex) when (ex is IOException or ArgumentException) { return; }
    throw new Exception(message);
}
static void W16(Span<byte> b, int offset, ushort value) => BinaryPrimitives.WriteUInt16LittleEndian(b[offset..], value);
static void W32(Span<byte> b, int offset, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(b[offset..], value);
static void Named(Span<byte> b, string name, int length)
{
    b[..length].Fill(32);
    Encoding.ASCII.GetBytes(name).CopyTo(b);
}
static void Part(Span<byte> b, string name, byte type, int sc, byte sh, int ec, byte eh, uint last)
{
    Named(b, name, 16); b[16] = type; W16(b, 17, (ushort)sc);
    b[19] = sh; W16(b, 20, (ushort)ec); b[22] = eh; W32(b, 23, last);
}
static void Header(Span<byte> bytes, uint length)
{
    "PLUS3DOS\x1a"u8.CopyTo(bytes);
    bytes[9] = 1;
    W32(bytes, 11, length);
    bytes[15] = 3;
    W16(bytes, 16, unchecked((ushort)(length - 128)));
    int sum = 0;
    for (int i = 0; i < 127; i++) sum += bytes[i];
    bytes[127] = (byte)(sum & 255);
}
static byte[] MakeSmall(bool eight, bool shared = false)
{
    var data = new byte[65536]; // same useful byte stream in both disk modes
    byte track = eight ? (byte)32 : (byte)16;
    int systemBase = shared ? 8192 : 0;
    int dataBase = systemBase + 8192;
    byte systemHead = shared ? (byte)1 : (byte)0;
    var sys = data.AsSpan(systemBase, 64);
    Part(sys, "PLUSIDEDOS", 1, 0, systemHead, 0, systemHead, 15);
    W16(sys, 32, 4); sys[34] = 2; sys[35] = track; W16(sys, 36, (ushort)(2 * track)); W16(sys, 38, 3);
    var p = data.AsSpan(systemBase+64, 64);
    Part(p, "TEST", 3, shared ? 1 : 0, shared ? (byte)0 : (byte)1, 3, 1, shared ? 95u : 111u);
    var x = p[32..];
    W16(x, 0, 128); x[2] = 3; x[3] = 7; x[4] = 0;
    W16(x, 5, shared ? (ushort)47 : (ushort)55); W16(x, 7, 31); x[9] = 128; x[15] = 2; x[16] = 3;
    data.AsSpan(dataBase, 1024).Fill(0xe5);
    var d = data.AsSpan(dataBase, 32);
    d.Clear(); d[0] = 0; Named(d[1..], "EXAMPLE BIN", 11); d[9] |= 128; d[15] = 4; d[16] = 1;
    var content = data.AsSpan(dataBase + 1024, 512);
    for (int i = 128; i < 428; i++) content[i] = (byte)(i & 255);
    Header(content, 428);
    d = data.AsSpan(dataBase+32, 32); d.Clear(); d[0] = 1; Named(d[1..], "EXAMPLE BIN", 11); d[15] = 1; d[16] = 2;
    data.AsSpan(dataBase + 2048, 128).Fill(0xab);
    return data;
}
static byte[] Encode(byte[] data, StorageLayout layout, int header = 0, byte version = 0x10, int tail = 0)
{
    int scale = layout == StorageLayout.Interleaved8 ? 2 : 1;
    byte[] bytes = new byte[header + data.Length * scale + tail];
    if (header > 0)
    {
        "RS-IDE\x1a"u8.CopyTo(bytes);
        bytes[7] = version;
        bytes[8] = layout == StorageLayout.Packed8 ? (byte)1 : (byte)0;
        W16(bytes, 9, (ushort)header);
    }
    if (scale == 1) data.CopyTo(bytes, header);
    else for (int i = 0; i < data.Length; i++)
    {
        bytes[header + 2*i] = data[i];
        bytes[header + 2*i + 1] = 0x7b; // high bytes need not be zero
    }
    return bytes;
}
static byte[] MakeLarge()
{
    // >256 allocation blocks, 16-bit pointers, 8 KiB block, EXM=3.
    byte[] data = new byte[4 * 1024 * 1024];
    Span<byte> sys = data.AsSpan(0, 64);
    Part(sys, "PLUSIDEDOS", 1, 0, 0, 0, 0, 31); W16(sys, 32, 128);
    sys[34] = 2; sys[35] = 32; W16(sys, 36, 64); W16(sys, 38, 3);
    Span<byte> p = data.AsSpan(64, 64);
    Part(p, "LARGE", 3, 0, 1, 127, 1, 8159);
    Span<byte> x = p[32..];
    W16(x, 0, 128); x[2] = 6; x[3] = 63; x[4] = 3; W16(x, 5, 509); W16(x, 7, 255);
    x[9] = 128; x[15] = 2; x[16] = 3;
    int baseOffset = 16384;
    data.AsSpan(baseOffset, 8192).Fill(0xe5);
    Span<byte> entry = data.AsSpan(baseOffset, 32); entry.Clear();
    Named(entry[1..], "LARGE   BIN", 11); entry[12] = 3; entry[15] = 128;
    for (int i = 0; i < 8; i++) W16(entry, 16 + 2*i, (ushort)(i+257));
    entry = data.AsSpan(baseOffset+32, 32); entry.Clear();
    Named(entry[1..], "LARGE   BIN", 11); entry[12] = 4; entry[15] = 1; W16(entry, 16, 265);
    data.AsSpan(baseOffset+257*8192, 65536+128).Fill(0x6b);
    data.AsSpan(baseOffset+257*8192, 128).Clear();
    Header(data.AsSpan(baseOffset+257*8192, 128), 65536+128);
    return data;
}

string dir = Path.Combine(Path.GetTempPath(), $"zx3e-test-{Guid.NewGuid():N}");
Directory.CreateDirectory(dir);
try
{
    string? firstHash = null;
    var cases = new (StorageLayout Layout, int Header, byte Version, int Tail, bool Shared)[]
    {
        (StorageLayout.Full16, 0, 0, 0, false),
        (StorageLayout.Full16, 128, 0x10, 128, false),
        (StorageLayout.Full16, 534, 0x11, 0, false),
        (StorageLayout.Packed8, 128, 0x10, 0, false),
        (StorageLayout.Packed8, 534, 0x11, 0, false),
        (StorageLayout.Interleaved8, 128, 0x10, 0, false),
        (StorageLayout.Interleaved8, 0, 0, 0, false),
        (StorageLayout.Full16, 0, 0, 0, true),
        (StorageLayout.Interleaved8, 128, 0x10, 0, true)
    };
    for (int i = 0; i < cases.Length; i++)
    {
        var c = cases[i];
        byte[] data = Encode(MakeSmall(c.Layout != StorageLayout.Full16, c.Shared), c.Layout, c.Header, c.Version, c.Tail);
        string path = Path.Combine(dir, $"case{i}.hdf");
        File.WriteAllBytes(path, data);
        using (var image = DiskImage.Open(path))
        {
            Check(image.Layout == c.Layout && image.DataOffset == c.Header, "Layout/offset mismatch.");
            Check(image.Partitions.Count == 4 && image.Partitions[1].Type == 3, "Partition table mismatch.");
            var catalog = Plus3Dos.Scan(image, image.Partitions[1], hash:true);
            Check(catalog.Files.Count == 2 && catalog.BlockSize == 1024, "Directory mismatch.");
            var f = catalog.Files[0]; Check(f.Length == 428 && f.HasHeader && f.ReadOnly, "Header/attribute mismatch.");
            Check(catalog.Files[1].Length == 128 && !catalog.Files[1].HasHeader && catalog.Files[1].User == 1, "Headerless user area mismatch.");
            firstHash ??= f.Sha256;
            Check(f.Sha256 == firstHash, "Cross-layout file hash mismatch.");
            byte[] extracted = Plus3Dos.Extract(image, image.Partitions[1], 0, "EXAMPLE.BIN");
            Check(Convert.ToHexStringLower(SHA256.HashData(extracted)) == firstHash, "Export hash mismatch.");
            string unpacked = Path.Combine(dir, $"unpacked{i}");
            ImageFolderManifest manifest = ImageUnpacker.Export(image, unpacked);
            Check(manifest.Mode == "unpacked" && manifest.FileCount == 2 && manifest.Partitions.Count == 4, "Folder manifest counts.");
            var fp = manifest.Partitions[1];
            Check(fp.Folder == "001_TEST" && fp.Files.Count == 2, "Partition folder layout.");
            foreach (var item in fp.Files)
            {
                byte[] actual = File.ReadAllBytes(Path.Combine(unpacked, item.RelativePath));
                Check(actual.Length == item.File.Length && Convert.ToHexStringLower(SHA256.HashData(actual)) == item.File.Sha256,
                    "Unpacked file does not match manifest hash/length.");
                Check(item.RawNameHex.Length == 22, "Missing normalized CP/M name.");
            }
            Check(File.ReadAllBytes(Path.Combine(unpacked, "001_TEST", "USER00", "EXAMPLE.BIN")).SequenceEqual(extracted),
                "Headered raw extraction mismatch.");
            Check(File.ReadAllBytes(Path.Combine(unpacked, "001_TEST", "USER01", "EXAMPLE.BIN")).All(v => v == 0xab),
                "Headerless user-area extraction mismatch.");
            using (var doc = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(unpacked, "manifest.json"))))
                Check(doc.RootElement.GetProperty("FormatVersion").GetInt32() == 1, "Serialized manifest version.");
            RejectOutput(() => ImageUnpacker.Export(image, unpacked), "Existing unpack destination accepted.");
            var template = ImageUnpacker.Export(image, Path.Combine(dir, $"template{i}"), template:true);
            Check(template.Mode == "template" && template.FileCount == 0 &&
                Directory.Exists(Path.Combine(dir, $"template{i}", "001_TEST", "USER00")), "Empty template layout.");
            Reject(() => image.ReadPartition(image.Partitions[1], image.Partitions[1].LogicalBytes, 1), "Out-of-bounds read accepted.");
        }
        Check(File.ReadAllBytes(path).SequenceEqual(data), "Read-only source mutated.");
    }

    string large = Path.Combine(dir, "large.raw"); byte[] big = MakeLarge(); File.WriteAllBytes(large, big);
    using (var image = DiskImage.Open(large))
    {
        var f = Plus3Dos.Scan(image, image.Partitions[1], true).Files.Single();
        Check(f.HasHeader && f.Length == 65664 && f.Extents == 2, "EXM/multi-extent/65536 payload mismatch.");
        Check(Plus3Dos.Extract(image, image.Partitions[1], 0, f.Name).Length == 65664, "Large export wrong length.");
    }
    Check(File.ReadAllBytes(large).SequenceEqual(big), "Large read-only source mutated.");

    // Untrusted CP/M name handling and export safety tests. No real devices accessed.
    string weird = Path.Combine(dir, "names.raw"); byte[] namesImage = MakeSmall(false);
    string[] names = ["..\\EVIL BIN", "CON     BIN", "mixed   BIN", "MIXED   BIN"];
    for (int i = 0; i < names.Length; i++)
    {
        Span<byte> record = namesImage.AsSpan(8192 + (i+2)*32, 32);
        record.Clear(); Named(record[1..], names[i], 11); record[15] = 1; record[16] = (byte)(i+3);
        namesImage.AsSpan(8192 + (i+3)*1024, 128).Fill((byte)i);
    }
    File.WriteAllBytes(weird, namesImage);
    using (var image = DiskImage.Open(weird))
    {
        string output = Path.Combine(dir, "names-unpacked");
        var result = ImageUnpacker.Export(image, output);
        var paths = result.Partitions[1].Files.Select(f => f.RelativePath).ToArray();
        Check(paths.Length == 6 && paths.Distinct(StringComparer.OrdinalIgnoreCase).Count() == 6, "Host name collision.");
        Check(paths.Any(p => p.Contains("%5C")) && paths.Any(p => p.Contains("%43ON.BIN")) &&
              paths.Any(p => p.Contains("~2.BIN")), "Dangerous name or case collision not escaped.");
        foreach (string relative in paths)
            Check(File.Exists(Path.Combine(output, relative)), "Exported sanitized path missing.");
        RejectOutput(() => HostOutput.WriteNewFile(Path.Combine(output, "manifest.json"), [1, 2]), "Existing file overwritten.");
        RejectOutput(() => ImageUnpacker.Export(image, @"\\.\PhysicalDrive0"), "Device namespace accepted.");
        RejectOutput(() => ImageUnpacker.Export(image, @"\\?\GLOBALROOT\Device\Harddisk0"), "Extended device namespace accepted.");
        if (!OperatingSystem.IsWindows())
        {
            RejectOutput(() => ImageUnpacker.Export(image, "/dev/zx3e-not-a-device"), "Device directory accepted.");
            string link = Path.Combine(dir, "link");
            Directory.CreateSymbolicLink(link, output);
            RejectOutput(() => ImageUnpacker.Export(image, Path.Combine(link, "new-folder")), "Symlink parent accepted.");
            Directory.Delete(link);
        }
    }
    string fresh = Path.Combine(dir, "host-export.bin");
    HostOutput.WriteNewFile(fresh, [7, 8, 9]);
    RejectOutput(() => HostOutput.WriteNewFile(fresh, [0]), "Existing host file overwritten.");
    Check(File.ReadAllBytes(fresh).SequenceEqual(new byte[]{7,8,9}), "Host file changed after refused overwrite.");

    string bad = Path.Combine(dir, "bad.raw");
    byte[] malformed = MakeSmall(false);
    malformed[8192 + 32 + 16] = 1; // duplicate allocation
    File.WriteAllBytes(bad, malformed);
    using (var image = DiskImage.Open(bad))
    {
        Reject(() => Plus3Dos.Scan(image, image.Partitions[1]), "Duplicate allocation accepted.");
        string incomplete = Path.Combine(dir, "must-not-exist");
        Reject(() => ImageUnpacker.Export(image, incomplete), "Malformed unpack accepted.");
        Check(!Directory.Exists(incomplete) && !Directory.EnumerateDirectories(dir, ".zx3e-unpack-*.tmp").Any(),
            "Partial output directory or stage retained.");
    }
    malformed = MakeSmall(false);
    W32(malformed, 64 + 23, uint.MaxValue);
    File.WriteAllBytes(bad, malformed);
    Reject(() => { using var image = DiskImage.Open(bad); }, "Out-of-range partition logical length accepted.");
    var badHeader = Encode(MakeSmall(false), StorageLayout.Full16, 128);
    W16(badHeader, 9, 1);
    File.WriteAllBytes(bad, badHeader);
    Reject(() => { using var image = DiskImage.Open(bad); }, "Bad HDF offset accepted.");

    // Phase 2: normalized round trips for packed, full and interleaved images, including RAW
    // sources and non-128 original headers. Refuse shared prefixes rather than losing their data.
    for (int i = 0; i < cases.Length; i++)
    {
        string original = Path.Combine(dir, $"case{i}.hdf");
        string input = Path.Combine(dir, $"unpacked{i}");
        string output = Path.Combine(dir, $"repacked{i}.hdf");
        if (cases[i].Shared)
        {
            Reject(() => ImagePacker.Pack(input, output), "Shared disk packed without prefix.");
            Check(!File.Exists(output), "Failed pack published a file.");
            continue;
        }
        var result = ImagePacker.Pack(input, output);
        Check(result.Files == 2 && result.Layout == cases[i].Layout && result.Added == 0,
            "Round-trip pack counts/layout.");
        using var a = DiskImage.Open(original);
        using var b = DiskImage.Open(output);
        Check(ImageComparer.Compare(a, b).Files == 2, "Independent original/rebuilt comparison.");
        RejectOutput(() => ImagePacker.Pack(input, output), "Existing HDF overwrite accepted.");
        RejectOutput(() => ImagePacker.Pack(input, original), "Original HDF overwrite accepted.");
        Check(File.ReadAllBytes(original).SequenceEqual(Encode(MakeSmall(cases[i].Layout != StorageLayout.Full16,
            cases[i].Shared), cases[i].Layout, cases[i].Header, cases[i].Version, cases[i].Tail)), "Original modified.");
    }

    string largeFolder = Path.Combine(dir, "large-unpacked"), largeOut = Path.Combine(dir, "large-packed.hdf");
    using (var a = DiskImage.Open(large))
    {
        ImageUnpacker.Export(a, largeFolder);
        ImagePacker.Pack(largeFolder, largeOut);
        using var b = DiskImage.Open(largeOut);
        Check(ImageComparer.Compare(a, b).Files == 1, "EXM / 16-bit pointer round-trip.");
    }

    // A valid header can declare fewer logical bytes than the directory records contain.
    // Preserve recorded length, even beyond the usual 128-byte rounding, without leaking old slack.
    string slackSource = Path.Combine(dir, "slack-source.hdf"), slackFolder = Path.Combine(dir, "slack-folder"),
        slackOut = Path.Combine(dir, "slack-packed.hdf");
    byte[] slack = MakeSmall(false);
    slack[8192 + 15] = 6; // 768 recorded bytes, but header declares 428.
    slack.AsSpan(8192 + 1024 + 428, 768 - 428).Fill(0x7a);
    File.WriteAllBytes(slackSource, Encode(slack, StorageLayout.Full16, 128));
    using (var a = DiskImage.Open(slackSource))
    {
        ImageUnpacker.Export(a, slackFolder);
        ImagePacker.Pack(slackFolder, slackOut);
        using var b = DiskImage.Open(slackOut);
        Check(ImageComparer.Compare(a, b).Files == 2, "Non-minimal recorded length round trip.");
        Check(Plus3Dos.Scan(b, b.Partitions[1]).Files[0].RecordedBytes == 768, "Recorded length lost.");
        Check(b.ReadPartition(b.Partitions[1], 1024 + 428, 768 - 428).All(v => v == 0),
            "Original slack was not zero-filled.");
    }

    // Exact original raw-name mapping even for escaped filenames / case collisions.
    string namesOut = Path.Combine(dir, "names-packed.hdf");
    ImagePacker.Pack(Path.Combine(dir, "names-unpacked"), namesOut);
    using (var a = DiskImage.Open(weird))
    using (var b = DiskImage.Open(namesOut))
        Check(ImageComparer.Compare(a, b).Files == 6, "Raw-name round-trip.");

    // User-created template, headerless padding, zero-length file, and separate user areas.
    string tpl = Path.Combine(dir, "template3");
    string users = Path.Combine(tpl, "001_TEST", "USER00");
    File.WriteAllBytes(Path.Combine(users, "NEW.BIN"), [5, 6, 7]);
    File.WriteAllBytes(Path.Combine(users, "ZERO.BIN"), []);
    string other = Path.Combine(tpl, "001_TEST", "USER15"); Directory.CreateDirectory(other);
    File.WriteAllBytes(Path.Combine(other, "NEW.BIN"), [9]);
    string tplOut = Path.Combine(dir, "template-packed.hdf");
    PackResult created = ImagePacker.Pack(tpl, tplOut);
    Check(created.Added == 3 && created.Files == 3 && created.PaddedHeaderless == 2, "Template import counts.");
    using (var b = DiskImage.Open(tplOut))
    {
        var cat = Plus3Dos.Scan(b, b.Partitions[1], true);
        var extracted = Plus3Dos.Extract(b, b.Partitions[1], 0, "NEW.BIN");
        Check(extracted.Length == 128 && extracted.Take(3).SequenceEqual(new byte[] {5,6,7}) &&
            extracted.Skip(3).All(x => x == 0), "Headerless zero padding.");
        Check(cat.Files.Any(f => f.Length == 0) && cat.Files.Any(f => f.User == 15), "Zero length/user 15.");
    }
    // strict refusal vs intentional edited import
    string modFolder = Path.Combine(dir, "unpacked3"), modUser = Path.Combine(modFolder, "001_TEST", "USER01");
    string modFile = Path.Combine(modUser, "EXAMPLE.BIN"), editedOut = Path.Combine(dir, "edited.hdf");
    File.WriteAllBytes(modFile, new byte[129]);
    Reject(() => ImagePacker.Pack(modFolder, editedOut), "Unapproved change accepted.");
    var edited = ImagePacker.Pack(modFolder, editedOut, allowChanges: true);
    Check(edited.Changed == 1 && edited.PaddedHeaderless == 1, "Explicit changed-file import.");
    using (var a = DiskImage.Open(Path.Combine(dir, "case3.hdf")))
    using (var b = DiskImage.Open(editedOut))
        Reject(() => ImageComparer.Compare(a, b), "Changed image incorrectly matched original.");

    string deletedOut = Path.Combine(dir, "deleted.hdf");
    File.Delete(modFile);
    Reject(() => ImagePacker.Pack(modFolder, deletedOut), "Missing original accepted without explicit changes.");
    Check(ImagePacker.Pack(modFolder, deletedOut, allowChanges: true).Removed == 1, "Removal not accounted for.");
    // Restore a file for the symlink negative test; the input folder is intentionally edited here.
    File.WriteAllBytes(modFile, new byte[129]);
    string badOut = Path.Combine(dir, "pack-failed.hdf");
    File.WriteAllBytes(Path.Combine(users, "TOOLONGNAME.BIN"), [1]);
    Reject(() => ImagePacker.Pack(tpl, badOut), "Invalid 8.3 name accepted.");
    File.Delete(Path.Combine(users, "TOOLONGNAME.BIN"));
    File.WriteAllBytes(Path.Combine(users, "BAD.BAS"), "PLUS3DOS\x1a"u8.ToArray());
    Reject(() => ImagePacker.Pack(tpl, badOut), "Invalid +3DOS header accepted.");
    File.Delete(Path.Combine(users, "BAD.BAS"));
    // Directory/data exhaustion, malformed paths and rejection of device names.
    File.WriteAllBytes(Path.Combine(users, "HUGE.BIN"), new byte[64 * 1024]);
    Reject(() => ImagePacker.Pack(tpl, badOut), "Full data area accepted.");
    File.Delete(Path.Combine(users, "HUGE.BIN"));
    for (int k = 0; k < 32; k++) File.WriteAllBytes(Path.Combine(users, $"T{k:D2}.BIN"), []);
    Reject(() => ImagePacker.Pack(tpl, badOut), "Full directory accepted.");
    for (int k = 0; k < 32; k++) File.Delete(Path.Combine(users, $"T{k:D2}.BIN"));
    RejectOutput(() => ImagePacker.Pack(tpl, @"\\.\PhysicalDrive0"), "Device destination accepted.");
    RejectOutput(() => ImagePacker.Pack(tpl, Path.Combine(tpl, "inside.hdf")), "Output inside input accepted.");
    if (!OperatingSystem.IsWindows())
    {
        string symlink = Path.Combine(users, "LINK.BIN");
        File.CreateSymbolicLink(symlink, modFile);
        RejectOutput(() => ImagePacker.Pack(tpl, badOut), "Symlink input accepted.");
        File.Delete(symlink);
    }
    string manifestFile = Path.Combine(modFolder, "manifest.json");
    string originalManifest = File.ReadAllText(manifestFile);
    File.WriteAllText(manifestFile, originalManifest.Replace("001_TEST/USER00/EXAMPLE.BIN", "../USER00/EXAMPLE.BIN"));
    Reject(() => ImagePacker.Pack(modFolder, badOut), "Manifest traversal accepted.");
    File.WriteAllText(manifestFile, originalManifest);
    Check(!File.Exists(badOut) && !Directory.EnumerateFiles(dir, ".zx3e-pack-*.tmp").Any(),
        "Failed pack published image or left stage.");
    Console.WriteLine("Synthetic reader, folder export and pack/compare smoke tests passed.");
}
finally { Directory.Delete(dir, recursive: true); }
