// SPDX-License-Identifier: GPL-3.0-or-later
using System.Security.Cryptography;
using System.Text;

namespace Zx3e.Core;

public sealed record Plus3File(int User, string Name, int Extents, long RecordedBytes,
    long Length, bool HasHeader, string? HeaderWarning, string? Sha256, bool ReadOnly, bool System, bool Archive);

public sealed record Plus3ExportedFile(Plus3File File, string RawNameHex, byte[] Data);

public sealed record Plus3Catalog(int BlockSize, int Blocks, int DirectoryEntries, IReadOnlyList<Plus3File> Files,
    IReadOnlyList<string> Warnings);

public static class Plus3Dos
{
    private sealed record Extent(int Group, int Count, int[] Pointers, bool ReadOnly, bool System, bool Archive);
    private sealed record Parsed(int Block, int Blocks, int Entries, long Area, List<string> Warnings,
        Dictionary<(int User, string Name), List<Extent>> Files);

    public static Plus3Catalog Scan(DiskImage image, Partition partition, bool hash = false)
    {
        var parsed = Parse(image, partition);
        var results = new List<Plus3File>();
        foreach (var (key, extents) in parsed.Files.OrderBy(kv => kv.Key.User).ThenBy(kv => kv.Key.Name, StringComparer.Ordinal))
        {
            var ordered = extents.OrderBy(e => e.Group).ToArray();
            int total = ValidateExtentSequence(ordered);
            // Read only the initial recorded bytes to identify file length, unless hashing requested.
            byte[] data = ReadRecorded(image, partition, parsed, ordered, hash ? total : Math.Min(total, 128));
            var (length, hasHeader, warning) = Header(data, total);
            string? digest = hash ? Convert.ToHexStringLower(SHA256.HashData(data.AsSpan(0, length))) : null;
            results.Add(new Plus3File(key.User, DisplayName(key.Name), ordered.Length, total, length, hasHeader,
                warning, digest, ordered[0].ReadOnly, ordered[0].System, ordered[0].Archive));
        }
        return new Plus3Catalog(parsed.Block, parsed.Blocks, parsed.Entries, results.AsReadOnly(), parsed.Warnings.AsReadOnly());
    }

    public static byte[] Extract(DiskImage image, Partition partition, int user, string displayName)
    {
        var parsed = Parse(image, partition);
        var candidates = parsed.Files.Where(kv => kv.Key.User == user &&
            string.Equals(DisplayName(kv.Key.Name), displayName, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (candidates.Length != 1) throw new InvalidDataException("File name/user not found or ambiguous.");
        var extents = candidates[0].Value.OrderBy(e => e.Group).ToArray();
        int total = ValidateExtentSequence(extents);
        byte[] bytes = ReadRecorded(image, partition, parsed, extents, total);
        var (length, _, warning) = Header(bytes, total);
        if (warning is not null) throw new InvalidDataException(warning);
        return bytes.AsSpan(0, length).ToArray();
    }

    // Parse once per partition and return one file at a time. Preserve exact logical file bytes.
    // Refuse unsupported directory entries or malformed +3DOS headers rather than publish a partial export.
    public static IEnumerable<Plus3ExportedFile> ExtractAll(DiskImage image, Partition partition)
    {
        var parsed = Parse(image, partition);
        if (parsed.Warnings.Count != 0)
            throw new InvalidDataException($"Partition slot {partition.Slot}: {string.Join("; ", parsed.Warnings)}");
        foreach (var (key, extents) in parsed.Files.OrderBy(kv => kv.Key.User).ThenBy(kv => kv.Key.Name, StringComparer.Ordinal))
        {
            var ordered = extents.OrderBy(e => e.Group).ToArray();
            int total = ValidateExtentSequence(ordered);
            byte[] bytes = ReadRecorded(image, partition, parsed, ordered, total);
            var (length, hasHeader, warning) = Header(bytes, total);
            if (warning is not null)
                throw new InvalidDataException($"Partition slot {partition.Slot}, user {key.User}: {warning}");
            if (length != bytes.Length) Array.Resize(ref bytes, length);
            var metadata = new Plus3File(key.User, DisplayName(key.Name), ordered.Length, total, length, hasHeader,
                null, Convert.ToHexStringLower(SHA256.HashData(bytes)), ordered[0].ReadOnly,
                ordered[0].System, ordered[0].Archive);
            yield return new Plus3ExportedFile(metadata, Convert.ToHexStringLower(Encoding.ASCII.GetBytes(key.Name)), bytes);
        }
    }

    private static Parsed Parse(DiskImage image, Partition partition)
    {
        if (partition.Type != 3) throw new InvalidDataException("Only type 03 +3DOS is supported.");
        byte[] x = partition.RawRecord[32..59];
        int shift = x[2], mask = x[3], extentMask = x[4];
        if (shift is < 3 or > 7 || mask != (1 << shift) - 1)
            throw new InvalidDataException("Invalid or unsupported XDPB block size.");
        int block = 128 << shift, blocks = DiskImage.U16(x, 5) + 1, entries = DiskImage.U16(x, 7) + 1;
        int pointerCount = blocks <= 256 ? 16 : 8;
        int physicalExtentBytes = checked(block * pointerCount);
        if (physicalExtentBytes < 16384 || extentMask != physicalExtentBytes / 16384 - 1)
            throw new InvalidDataException("Unsupported XDPB extent mask.");
        long area = checked((long)DiskImage.U16(x, 0) * DiskImage.U16(x, 13) * 128);
        int directorySize = checked(entries * 32);
        long allocationSize = checked((long)blocks * block);
        if (area > partition.LogicalBytes || allocationSize > partition.LogicalBytes - area ||
            directorySize > allocationSize)
            throw new InvalidDataException("XDPB allocation area/directory exceeds partition.");
        var used = new HashSet<int>();
        int bitmap = (x[9] << 8) | x[10];
        for (int i = 0; i < 16; i++)
            if ((bitmap & (0x8000 >> i)) != 0)
            {
                if (i >= blocks) throw new InvalidDataException("Directory bitmap outside allocation space.");
                used.Add(i);
            }
        int dirBlocks = (directorySize + block - 1) / block;
        for (int i = 0; i < dirBlocks; i++)
            if (!used.Contains(i)) throw new InvalidDataException("Directory block not reserved in XDPB.");
        byte[] directory = image.ReadPartition(partition, area, directorySize);
        var warnings = new List<string>();
        var files = new Dictionary<(int User, string Name), List<Extent>>();
        for (int i = 0; i < entries; i++)
        {
            var d = directory.AsSpan(i * 32, 32);
            int user = d[0];
            if (user == 0xe5) continue;
            if (user > 15)
            {
                warnings.Add($"Unsupported directory status 0x{user:X2} at entry {i}.");
                continue;
            }
            byte[] name = d[1..12].ToArray();
            for (int n = 0; n < name.Length; n++) name[n] &= 127;
            var key = (user, Encoding.ASCII.GetString(name));
            if (!files.TryGetValue(key, out var list)) files[key] = list = [];
            int e = (d[12] & 31) | ((d[14] & 63) << 5);
            int records = d[15];
            if (records > 128) throw new InvalidDataException($"Record count exceeds 128 at directory entry {i}.");
            int group = e & ~extentMask;
            int count = checked(((e & extentMask) * 128 + records) * 128);
            var pointers = new int[pointerCount];
            for (int j = 0; j < pointerCount; j++)
            {
                int b = pointerCount == 16 ? d[16+j] : DiskImage.U16(d, 16+2*j);
                pointers[j] = b;
                if (b == 0) continue;
                if (b >= blocks || !used.Add(b))
                    throw new InvalidDataException($"Invalid, reserved or duplicate allocation pointer {b} at entry {i}.");
            }
            int needed = (count + block - 1) / block;
            if (needed > pointers.Length || pointers.Take(needed).Any(b => b == 0))
                throw new InvalidDataException($"Missing allocation pointer at directory entry {i}.");
            if (list.Any(old => old.Group == group))
                throw new InvalidDataException($"Duplicate physical extent group at directory entry {i}.");
            list.Add(new Extent(group, count, pointers, (d[9]&128)!=0, (d[10]&128)!=0, (d[11]&128)!=0));
        }
        return new Parsed(block, blocks, entries, area, warnings, files);
    }

    private static int ValidateExtentSequence(Extent[] extents)
    {
        int total = 0;
        foreach (var e in extents)
        {
            if (checked(e.Group * 16384) != total)
                throw new InvalidDataException("Sparse, overlapping or missing physical extent is not supported.");
            total = checked(total + e.Count);
        }
        return total;
    }

    private static byte[] ReadRecorded(DiskImage image, Partition partition, Parsed parsed, Extent[] extents, int limit)
    {
        byte[] result = new byte[limit];
        int total = 0;
        foreach (var e in extents)
        {
            int left = Math.Min(e.Count, limit - total);
            foreach (int pointer in e.Pointers)
            {
                if (left == 0) break;
                int count = Math.Min(left, parsed.Block);
                byte[] bytes = image.ReadPartition(partition, checked(parsed.Area + (long)pointer * parsed.Block), count);
                bytes.CopyTo(result, total);
                total += count;
                left -= count;
            }
            if (total == limit) break;
        }
        if (total != limit) throw new InvalidDataException("File extraction incomplete.");
        return result;
    }

    private static (int Length, bool HasHeader, string? Warning) Header(byte[] initial, int recorded)
    {
        if (initial.Length < 9 || !initial.AsSpan(0, 9).SequenceEqual("PLUS3DOS\x1a"u8))
            return (recorded, false, null);
        if (initial.Length < 128) return (recorded, false, "Truncated +3DOS header.");
        int checksum = 0;
        for (int i = 0; i < 127; i++) checksum = (checksum + initial[i]) & 255;
        uint length = DiskImage.U32(initial, 11);
        if (checksum != initial[127] || length < 128 || length > recorded)
            return (recorded, false, "Invalid +3DOS header checksum or length; treated as record-rounded bytes.");
        return ((int)length, true, null);
    }

    private static string DisplayName(string raw)
    {
        string stem = raw[..8].TrimEnd(' '), extension = raw[8..].TrimEnd(' ');
        return extension.Length == 0 ? stem : stem + "." + extension;
    }
}
