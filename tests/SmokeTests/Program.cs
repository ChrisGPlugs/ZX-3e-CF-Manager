// SPDX-License-Identifier: GPL-3.0-or-later
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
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

    string bad = Path.Combine(dir, "bad.raw");
    byte[] malformed = MakeSmall(false);
    malformed[8192 + 32 + 16] = 1; // duplicate allocation
    File.WriteAllBytes(bad, malformed);
    using (var image = DiskImage.Open(bad))
        Reject(() => Plus3Dos.Scan(image, image.Partitions[1]), "Duplicate allocation accepted.");
    malformed = MakeSmall(false);
    W32(malformed, 64 + 23, uint.MaxValue);
    File.WriteAllBytes(bad, malformed);
    Reject(() => { using var image = DiskImage.Open(bad); }, "Out-of-range partition logical length accepted.");
    var badHeader = Encode(MakeSmall(false), StorageLayout.Full16, 128);
    W16(badHeader, 9, 1);
    File.WriteAllBytes(bad, badHeader);
    Reject(() => { using var image = DiskImage.Open(bad); }, "Bad HDF offset accepted.");

    Console.WriteLine("Synthetic read-only smoke tests passed.");
}
finally { Directory.Delete(dir, recursive: true); }
