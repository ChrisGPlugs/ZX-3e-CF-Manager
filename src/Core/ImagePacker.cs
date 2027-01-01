// SPDX-License-Identifier: GPL-3.0-or-later
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Zx3e.Core;

public sealed record PackResult(int Partitions, int Files, int Added, int Changed, int Removed,
    int PaddedHeaderless, StorageLayout Layout, long Bytes, string Sha256);

/// <summary>Normalized HDF creation from a version-1 folder, never an in-place or device writer.</summary>
public static class ImagePacker
{
    private const long MaxImageBytes = 32L * 1024 * 1024 * 1024;
    private const int MaxFileBytes = 32 * 1024 * 1024;
    private const int HeaderSize = 128;
    private sealed record FilePlan(string Path, string RawName, Plus3File Metadata, string HostHash, int HostLength, int[] Blocks);
    private sealed record PartPlan(Partition Partition, long Area, int Block, byte[] Directory, List<FilePlan> Files);
    private sealed record LayoutInfo(int Block, int Blocks, int Entries, int Pointers, int ExtentBytes, long Area, HashSet<int> Reserved);
    private sealed class Changes { public int Added, Changed, Removed, Padded; }

    public static PackResult Pack(string folder, string destination, bool allowChanges = false)
    {
        string root = ExistingRoot(folder);
        string output = HostOutput.ValidateNewPath(destination);
        if (!string.Equals(Path.GetExtension(output), ".hdf", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Choose a new .hdf output file.");
        if (output.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Put the new HDF outside the input folder.");
        string manifestPath = Path.Combine(root, ImageUnpacker.ManifestName);
        byte[] manifestBytes = ReadOrdinary(manifestPath, 64 * 1024 * 1024);
        ImageFolderManifest manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<ImageFolderManifest>(manifestBytes, new JsonSerializerOptions
            {
                Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
            }) ?? throw new InvalidDataException("Missing folder manifest.");
        }
        catch (JsonException e) { throw new InvalidDataException("Invalid folder manifest JSON.", e); }
        if (manifest.FormatVersion != 1 || manifest.Mode is not ("unpacked" or "template") ||
            manifest.Partitions is null || manifest.Geometry is null || manifest.FileCount < 0)
            throw new InvalidDataException("Unsupported or incomplete folder manifest.");
        if (manifest.Mode == "template" && manifest.FileCount != 0)
            throw new InvalidDataException("Template must not contain original file mappings.");
        bool edited = allowChanges || manifest.Mode == "template";
        var geometry = manifest.Geometry;
        if (geometry.Cylinders is < 1 or > 65535 || geometry.Heads is < 1 or > 255 ||
            geometry.SectorsPerTrack is < 1 or > 255 || geometry.Sectors != manifest.PhysicalSectors)
            throw new InvalidDataException("Unsupported geometry or sectors outside the declared medium.");
        var layout = manifest.SourceLayout;
        if (layout is not (StorageLayout.Full16 or StorageLayout.Packed8 or StorageLayout.Interleaved8))
            throw new InvalidDataException("Unsupported storage layout.");
        int useful = layout == StorageLayout.Full16 ? 512 : 256;
        int stored = layout == StorageLayout.Packed8 ? 256 : 512;
        long length = checked(HeaderSize + geometry.Sectors * stored);
        if (length > MaxImageBytes) throw new InvalidDataException("Packer development limit is 32 GiB.");
        var partitions = DecodeTable(manifest, useful);
        var expectedRoot = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ImageUnpacker.ManifestName };
        var changes = new Changes();
        var plans = new List<PartPlan>();
        int originalCount = 0;
        foreach (var p in partitions)
        {
            var fp = manifest.Partitions[p.Slot];
            if (fp.Files is null) throw new InvalidDataException("Missing file list.");
            originalCount = checked(originalCount + fp.Files.Count);
            if (p.Type != 3)
            {
                if (fp.Folder is not null || fp.Files.Count != 0)
                    throw new InvalidDataException("Non +3DOS partition contains folder mappings.");
                continue;
            }
            string partFolder = Component(fp.Folder);
            if (!partFolder.StartsWith(p.Slot.ToString("D3", System.Globalization.CultureInfo.InvariantCulture) + "_", StringComparison.Ordinal) ||
                !expectedRoot.Add(partFolder))
                throw new InvalidDataException("Invalid or duplicate partition folder.");
            string partPath = Path.Combine(root, partFolder);
            RequireDirectory(partPath);
            plans.Add(PlanPartition(p, fp, partPath, edited, changes));
        }
        if (originalCount != manifest.FileCount) throw new InvalidDataException("Manifest file count mismatch.");
        if (plans.Count == 0) throw new InvalidDataException("No supported +3DOS partitions.");
        CheckRoot(root, expectedRoot);

        // All manifest, path, capacity, header and allocation checks completed before any output is created.
        string stage = Path.Combine(Path.GetDirectoryName(output)!, $".zx3e-pack-{Guid.NewGuid():N}.tmp");
        bool created = false;
        try
        {
            HostOutput.ValidateNewPath(stage);
            using (var stream = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                // New file only. Explicit zero initialization on Windows: FileStream.SetLength
                // does not provide a portable guarantee for extended byte contents.
                // POSIX new-file extension reads as zeros, allowing sparse output on Linux.
                if (OperatingSystem.IsWindows())
                {
                    byte[] zeros = new byte[1024 * 1024];
                    for (long remaining = length; remaining > 0;)
                    {
                        int count = (int)Math.Min(zeros.Length, remaining);
                        stream.Write(zeros, 0, count);
                        remaining -= count;
                    }
                    stream.Position = 0;
                }
                else stream.SetLength(length);
                stream.Write(MakeHeader(layout, geometry));
                byte[] table = partitions.SelectMany(p => p.RawRecord).ToArray();
                WriteUseful(stream, layout, geometry, 0, table);
                foreach (var plan in plans)
                {
                    long baseOffset = checked(plan.Partition.StartSector * useful + plan.Area);
                    WriteUseful(stream, layout, geometry, baseOffset, plan.Directory);
                    foreach (var f in plan.Files)
                    {
                        byte[] data = ReadOrdinary(f.Path, MaxFileBytes);
                        if (data.Length != f.HostLength || Hash(data) != f.HostHash)
                            throw new IOException("An input file changed during packing.");
                        // Initialization created a zero-filled logical image. Only live file bytes are written;
                        // unused block bytes, file slack, reserved areas and free space remain zero.
                        int done = 0;
                        foreach (int block in f.Blocks)
                        {
                            int count = Math.Min(data.Length - done, plan.Block);
                            if (count == 0) break;
                            WriteUseful(stream, layout, geometry, checked(baseOffset + (long)block * plan.Block),
                                data.AsSpan(done, count));
                            done += count;
                        }
                        if (done != data.Length) throw new InvalidDataException("Incomplete output allocation.");
                    }
                }
                stream.Flush(flushToDisk: true);
            }
            // Re-enumerate and re-hash input plans before publication. Detect ordinary concurrent edits,
            // including added/removed files and a changed manifest. Not a hostile-local-process guarantee.
            if (!manifestBytes.AsSpan().SequenceEqual(ReadOrdinary(manifestPath, 64 * 1024 * 1024)))
                throw new IOException("Manifest changed during packing.");
            CheckRoot(root, expectedRoot);
            foreach (var plan in plans)
            {
                var fp = manifest.Partitions[plan.Partition.Slot];
                var check = PlanPartition(plan.Partition, fp, Path.Combine(root, fp.Folder!), edited, new Changes());
                if (!plan.Files.Select(f => (f.Path, f.HostHash, f.HostLength)).SequenceEqual(
                        check.Files.Select(f => (f.Path, f.HostHash, f.HostLength))) ||
                    !plan.Directory.AsSpan().SequenceEqual(check.Directory))
                    throw new IOException("Input folder changed during packing.");
            }
            string digest;
            using (var rebuilt = DiskImage.Open(stage))
            {
                CheckTable(rebuilt, geometry, layout, partitions);
                foreach (var plan in plans)
                    CheckFiles(rebuilt, rebuilt.Partitions[plan.Partition.Slot],
                        plan.Files.ToDictionary(f => (f.Metadata.User, f.RawName), f => f.Metadata));
                digest = rebuilt.ComputeSourceSha256();
            }
            HostOutput.ValidateNewPath(output);
            File.Move(stage, output, overwrite: false);
            created = false;
            return new PackResult(plans.Count, plans.Sum(p => p.Files.Count), changes.Added, changes.Changed,
                changes.Removed, changes.Padded, layout, length, digest);
        }
        finally { if (created) File.Delete(stage); }
    }

    private static List<Partition> DecodeTable(ImageFolderManifest manifest, int useful)
    {
        var records = manifest.Partitions;
        if (records.Count is < 1 or > 65536) throw new InvalidDataException("Invalid partition count.");
        var result = new List<Partition>(records.Count);
        for (int i = 0; i < records.Count; i++)
        {
            var fp = records[i] ?? throw new InvalidDataException("Missing partition record.");
            if (fp.Slot != i || fp.RawRecordHex is null || fp.RawRecordHex.Length != 128)
                throw new InvalidDataException("Partition slots or record lengths are invalid.");
            byte[] raw = Convert.FromHexString(fp.RawRecordHex);
            Partition p = Partition.Decode(raw, i, manifest.Geometry, useful);
            if (p.Name != fp.Name || p.Type != fp.Type || p.StartSector != fp.StartSector ||
                p.EndSectorExclusive != fp.EndSectorExclusive || p.LogicalBytes != fp.LogicalBytes ||
                p.TrackSpanBytes != fp.TrackSpanBytes)
                throw new InvalidDataException("Partition record disagrees with manifest.");
            if (p.Type is not (0 or 1 or 3 or 0xff))
                throw new InvalidDataException($"Unsupported partition type 0x{p.Type:X2}; its contents were not exported.");
            result.Add(p);
        }
        var system = result[0];
        byte[] s = system.RawRecord;
        if (system.Type != 1 || system.StartSector != 0 || !s.AsSpan(0, 16).SequenceEqual("PLUSIDEDOS      "u8) ||
            result.Count(p => p.Type == 1) != 1 || DiskImage.U16(s, 32) != manifest.Geometry.Cylinders ||
            s[34] != manifest.Geometry.Heads || s[35] != manifest.Geometry.SectorsPerTrack ||
            DiskImage.U16(s, 36) != manifest.Geometry.Heads * manifest.Geometry.SectorsPerTrack ||
            DiskImage.U16(s, 38) + 1 != result.Count || checked(result.Count * 64L) > system.LogicalBytes)
            throw new InvalidDataException("Invalid system table, or shared-disk prefix not supported for pack.");
        long end = 0;
        foreach (var p in result.Where(p => p.Type != 0).OrderBy(p => p.StartSector))
        {
            if (p.StartSector != end) throw new InvalidDataException("Overlapping or unaccounted-for partition range.");
            end = p.EndSectorExclusive;
        }
        if (end != manifest.Geometry.Sectors) throw new InvalidDataException("Unaccounted-for sectors at end of medium.");
        return result;
    }

    private static LayoutInfo LayoutFor(Partition p)
    {
        byte[] x = p.RawRecord[32..59];
        int shift = x[2], mask = x[3];
        if (shift is < 3 or > 7 || mask != (1 << shift) - 1)
            throw new InvalidDataException("Invalid XDPB block size.");
        int block = 128 << shift, blocks = DiskImage.U16(x, 5) + 1, entries = DiskImage.U16(x, 7) + 1;
        int pointers = blocks <= 256 ? 16 : 8, extentBytes = checked(block * pointers);
        if (extentBytes < 16384 || x[4] != extentBytes / 16384 - 1)
            throw new InvalidDataException("Unsupported XDPB extent mask.");
        long area = checked((long)DiskImage.U16(x, 0) * DiskImage.U16(x, 13) * 128);
        long allocation = checked((long)blocks * block), directoryBytes = entries * 32L;
        if (area > p.LogicalBytes || allocation > p.LogicalBytes - area || directoryBytes > allocation)
            throw new InvalidDataException("XDPB allocation exceeds partition.");
        var reserved = new HashSet<int>();
        int bitmap = (x[9] << 8) | x[10];
        for (int i = 0; i < 16; i++)
            if ((bitmap & (0x8000 >> i)) != 0)
            {
                if (i >= blocks) throw new InvalidDataException("Directory reservation outside allocation space.");
                reserved.Add(i);
            }
        for (int i = 0; i < (directoryBytes + block - 1) / block; i++)
            if (!reserved.Contains(i)) throw new InvalidDataException("Directory blocks not reserved.");
        return new LayoutInfo(block, blocks, entries, pointers, extentBytes, area, reserved);
    }

    private static PartPlan PlanPartition(Partition partition, FolderPartition fp, string partPath,
        bool edited, Changes changes)
    {
        RequireDirectory(partPath);
        var layout = LayoutFor(partition);
        var original = new Dictionary<string, FolderFile>(StringComparer.OrdinalIgnoreCase);
        var keys = new HashSet<(int, string)>();
        foreach (var item in fp.Files)
        {
            if (item is null || item.File is null || item.RawNameHex is null || item.RawNameHex.Length != 22 ||
                item.RelativePath is null || item.File.User is < 0 or > 15)
                throw new InvalidDataException("Invalid file mapping.");
            string[] path = item.RelativePath.Split('/');
            if (path.Length != 3 || path[0] != fp.Folder || path[1] != UserFolder(item.File.User))
                throw new InvalidDataException("File path does not match partition/user mapping.");
            Component(path[2]);
            string key = path[1] + "/" + path[2];
            string raw = RawName(item.RawNameHex);
            var old = item.File;
            if (!keys.Add((old.User, raw)) || !original.TryAdd(key, item) ||
                old.Name != DisplayName(raw) || old.Length < 0 || old.Length > MaxFileBytes ||
                old.RecordedBytes < old.Length || old.RecordedBytes > MaxFileBytes || old.RecordedBytes % 128 != 0 ||
                old.Extents != Math.Max(1, (old.RecordedBytes + layout.ExtentBytes - 1) / layout.ExtentBytes) ||
                (!old.HasHeader && old.RecordedBytes != old.Length) || old.HeaderWarning is not null ||
                old.Sha256 is null || old.Sha256.Length != 64 || !old.Sha256.All(Uri.IsHexDigit))
                throw new InvalidDataException("Invalid or duplicate original file metadata.");
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var userDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var inputs = new List<(string Path, string RawName, int User, FolderFile? Old)>();
        // Preserve exact original CP/M case and escaped names for mapped files; use uppercase 8.3 for additions.
        var foldedKeys = new HashSet<(int, string)>(keys.Select(k => (k.Item1, k.Item2.ToUpperInvariant())));
        foreach (string userPath in Directory.EnumerateFileSystemEntries(partPath).OrderBy(p => p, StringComparer.Ordinal))
        {
            string userName = Component(Path.GetFileName(userPath));
            if (!userDirs.Add(userName) || userName.Length != 6 ||
                !userName.StartsWith("USER", StringComparison.Ordinal) ||
                !int.TryParse(userName[4..], out int user) || user is < 0 or > 15 || userName != UserFolder(user))
                throw new InvalidDataException("Expected USER00 through USER15 folders only.");
            RequireDirectory(userPath);
            foreach (string path in Directory.EnumerateFileSystemEntries(userPath).OrderBy(p => p, StringComparer.Ordinal))
            {
                string name = Component(Path.GetFileName(path)), key = userName + "/" + name;
                RequireFile(path);
                if (!seen.Add(key)) throw new InvalidDataException("Ambiguous case-insensitive host filename.");
                if (original.TryGetValue(key, out FolderFile? old))
                    inputs.Add((path, RawName(old.RawNameHex), user, old));
                else
                {
                    if (!edited) throw new InvalidDataException("New file found; use a template or --allow-changes.");
                    string raw = NewRawName(name);
                    if (!foldedKeys.Add((user, raw.ToUpperInvariant())))
                        throw new InvalidDataException("New file collides with an existing CP/M filename.");
                    inputs.Add((path, raw, user, null));
                    changes.Added++;
                }
            }
        }
        int removed = original.Keys.Count(k => !seen.Contains(k));
        if (removed != 0 && !edited) throw new InvalidDataException("Original files are missing; use --allow-changes to remove intentionally.");
        changes.Removed += removed;
        if (!userDirs.Contains("USER00")) throw new InvalidDataException("Missing required USER00 folder.");

        var directory = new byte[checked(layout.Entries * 32)];
        Array.Fill(directory, (byte)0xe5);
        var files = new List<FilePlan>();
        int nextBlock = 1, entryIndex = 0;
        foreach (var input in inputs.OrderBy(f => f.User).ThenBy(f => f.RawName, StringComparer.Ordinal))
        {
            byte[] data = ReadOrdinary(input.Path, MaxFileBytes);
            string hostHash = Hash(data);
            bool hasHeader = ValidateHeader(data);
            var old = input.Old?.File;
            bool unchanged = old is not null && old.Sha256 == hostHash && old.Length == data.Length && old.HasHeader == hasHeader;
            if (old is not null && !unchanged)
            {
                if (!edited) throw new InvalidDataException("Original file changed; use --allow-changes to import edits.");
                changes.Changed++;
            }
            int recorded = unchanged ? checked((int)old!.RecordedBytes) : checked((data.Length + 127) / 128 * 128);
            int logical = hasHeader ? data.Length : recorded;
            string logicalHash = hostHash;
            if (logical > data.Length)
            {
                byte[] padded = new byte[logical];
                data.CopyTo(padded, 0);
                logicalHash = Hash(padded);
                changes.Padded++;
            }
            int extents = Math.Max(1, (recorded + layout.ExtentBytes - 1) / layout.ExtentBytes);
            if (extents > layout.Entries - entryIndex) throw new InvalidDataException($"Directory full in slot {partition.Slot}.");
            bool ro = old?.ReadOnly ?? false, sys = old?.System ?? false, arc = old?.Archive ?? false;
            var allocated = new List<int>();
            int remaining = recorded;
            for (int i = 0; i < extents; i++)
            {
                int bytes = Math.Min(remaining, layout.ExtentBytes);
                int records = bytes / 128;
                int lastExtent = checked(i * (layout.ExtentBytes / 16384) + Math.Max(0, (records - 1) / 128));
                if (lastExtent > 2047) throw new InvalidDataException("File extent number exceeds directory format.");
                int rc = records == 0 ? 0 : (records - 1) % 128 + 1;
                var d = directory.AsSpan(entryIndex++ * 32, 32);
                d.Clear(); d[0] = (byte)input.User;
                Encoding.ASCII.GetBytes(input.RawName).CopyTo(d[1..12]);
                if (ro) d[9] |= 128;
                if (sys) d[10] |= 128;
                if (arc) d[11] |= 128;
                d[12] = (byte)(lastExtent & 31); d[14] = (byte)(lastExtent >> 5); d[15] = (byte)rc;
                int blocksNeeded = (bytes + layout.Block - 1) / layout.Block;
                for (int j = 0; j < blocksNeeded; j++)
                {
                    while (nextBlock < layout.Blocks && layout.Reserved.Contains(nextBlock)) nextBlock++;
                    if (nextBlock >= layout.Blocks) throw new InvalidDataException($"Data area full in slot {partition.Slot}.");
                    int block = nextBlock++;
                    allocated.Add(block);
                    if (layout.Pointers == 16) d[16 + j] = checked((byte)block);
                    else BinaryPrimitives.WriteUInt16LittleEndian(d[(16 + 2*j)..], checked((ushort)block));
                }
                remaining -= bytes;
            }
            if (remaining != 0) throw new InvalidDataException("Incomplete extent plan.");
            var metadata = new Plus3File(input.User, DisplayName(input.RawName), extents, recorded, logical, hasHeader,
                null, logicalHash, ro, sys, arc);
            if (unchanged && metadata != old) throw new InvalidDataException("Rebuilt file metadata differs from manifest.");
            files.Add(new FilePlan(input.Path, input.RawName, metadata, hostHash, data.Length, allocated.ToArray()));
        }
        return new PartPlan(partition, layout.Area, layout.Block, directory, files);
    }

    private static bool ValidateHeader(byte[] data)
    {
        if (data.Length < 9 || !data.AsSpan(0, 9).SequenceEqual("PLUS3DOS\x1a"u8)) return false;
        if (data.Length < 128 || DiskImage.U32(data, 11) != data.Length ||
            (data.Take(127).Sum(b => (int)b) & 255) != data[127])
            throw new InvalidDataException("Invalid +3DOS header checksum or declared length; do not silently repair.");
        return true;
    }

    private static string RawName(string hex)
    {
        byte[] name = Convert.FromHexString(hex);
        if (name.Length != 11 || name.Any(b => b > 127))
            throw new InvalidDataException("Invalid normalized CP/M name.");
        return Encoding.ASCII.GetString(name);
    }

    private static string NewRawName(string name)
    {
        string[] p = name.Split('.');
        if (p.Length is < 1 or > 2 || p[0].Length is < 1 or > 8 || (p.Length == 2 && p[1].Length is < 1 or > 3) ||
            p.Any(s => s.Any(c => !("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789!#$&'()-@^_~".Contains(c)))))
            throw new InvalidDataException($"New filename '{name}' is not a supported CP/M 8.3 name.");
        return p[0].ToUpperInvariant().PadRight(8) + (p.Length == 2 ? p[1].ToUpperInvariant() : "").PadRight(3);
    }

    private static string DisplayName(string raw)
    {
        string stem = raw[..8].TrimEnd(' '), ext = raw[8..].TrimEnd(' ');
        return ext.Length == 0 ? stem : stem + "." + ext;
    }
    private static string UserFolder(int user) => "USER" + user.ToString("D2", System.Globalization.CultureInfo.InvariantCulture);
    private static string Hash(byte[] data) => Convert.ToHexStringLower(SHA256.HashData(data));
    private static string ExistingRoot(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder) || folder.StartsWith(@"\\.\", StringComparison.OrdinalIgnoreCase) ||
            folder.StartsWith(@"\\?\", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Use an ordinary local input folder.");
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        // Validate the root and every parent with the same local path policy as new output.
        HostOutput.ValidateNewPath(Path.Combine(root, $".zx3e-pathcheck-{Guid.NewGuid():N}"));
        RequireDirectory(root);
        return root;
    }
    private static string Component(string? name)
    {
        if (string.IsNullOrEmpty(name) || name is "." or ".." ||
            name.EndsWith('.') || name.EndsWith(' ') ||
            name.Any(c => c < 32 || "<>:\"/\\|?*".Contains(c)) || HostOutput.IsDosDeviceName(name))
            throw new InvalidDataException("Unsafe folder or filename component.");
        return name;
    }
    private static void RequireDirectory(string path)
    {
        FileAttributes a = File.GetAttributes(path);
        if ((a & FileAttributes.Directory) == 0 || (a & (FileAttributes.Device | FileAttributes.ReparsePoint)) != 0)
            throw new IOException("Input directory must be ordinary and must not be a symlink or junction.");
    }
    private static void RequireFile(string path)
    {
        FileAttributes a = File.GetAttributes(path);
        if ((a & (FileAttributes.Directory | FileAttributes.Device | FileAttributes.ReparsePoint)) != 0)
            throw new IOException("Input file must be ordinary and must not be a symlink or junction.");
    }
    private static byte[] ReadOrdinary(string path, int max)
    {
        HostOutput.ValidateParent(Path.GetDirectoryName(path)!);
        RequireFile(path);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length > max) throw new InvalidDataException("Input file exceeds development size limit.");
        byte[] bytes = new byte[checked((int)stream.Length)];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1) throw new IOException("Input file grew during read.");
        return bytes;
    }
    private static void CheckRoot(string root, HashSet<string> expected)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string path in Directory.EnumerateFileSystemEntries(root))
        {
            string name = Component(Path.GetFileName(path));
            if (!seen.Add(name) || !expected.Contains(name))
                throw new InvalidDataException("Unexpected or ambiguous item at folder root.");
            if (name == ImageUnpacker.ManifestName) RequireFile(path);
            else RequireDirectory(path);
        }
        if (!seen.SetEquals(expected)) throw new InvalidDataException("Missing expected root item.");
    }
    private static byte[] MakeHeader(StorageLayout layout, Geometry geometry)
    {
        // Canonical HDF v1.0, synthesized ATA CHS hint; original header is not in the folder manifest.
        byte[] h = new byte[HeaderSize];
        "RS-IDE\x1a"u8.CopyTo(h);
        h[7] = 0x10; h[8] = layout == StorageLayout.Packed8 ? (byte)1 : (byte)0;
        BinaryPrimitives.WriteUInt16LittleEndian(h.AsSpan(9), HeaderSize);
        BinaryPrimitives.WriteUInt16LittleEndian(h.AsSpan(24), checked((ushort)geometry.Cylinders));
        BinaryPrimitives.WriteUInt16LittleEndian(h.AsSpan(28), checked((ushort)geometry.Heads));
        BinaryPrimitives.WriteUInt16LittleEndian(h.AsSpan(34), checked((ushort)geometry.SectorsPerTrack));
        return h;
    }
    private static void WriteUseful(FileStream stream, StorageLayout layout, Geometry geometry, long offset, ReadOnlySpan<byte> bytes)
    {
        long capacity = checked(geometry.Sectors * (layout == StorageLayout.Full16 ? 512 : 256));
        if (offset < 0 || offset > capacity || bytes.Length > capacity - offset)
            throw new InvalidDataException("Planned write outside geometry.");
        if (layout != StorageLayout.Interleaved8)
        {
            stream.Position = checked(HeaderSize + offset);
            stream.Write(bytes);
        }
        else
        {
            stream.Position = checked(HeaderSize + offset * 2);
            byte[] buffer = new byte[65536];
            while (!bytes.IsEmpty)
            {
                int n = Math.Min(bytes.Length, buffer.Length / 2);
                for (int i = 0; i < n; i++) buffer[2*i] = bytes[i];
                stream.Write(buffer, 0, n*2);
                bytes = bytes[n..];
            }
        }
    }

    internal static void CheckTable(DiskImage image, Geometry geometry, StorageLayout layout, IReadOnlyList<Partition> partitions)
    {
        if (image.Geometry != geometry || image.Layout != layout || image.PhysicalSectors != geometry.Sectors ||
            image.Partitions.Count != partitions.Count)
            throw new InvalidDataException("Rebuilt image geometry/layout/table count differs.");
        for (int i = 0; i < partitions.Count; i++)
            if (!image.Partitions[i].RawRecord.AsSpan().SequenceEqual(partitions[i].RawRecord))
                throw new InvalidDataException($"Rebuilt partition record differs in slot {i}.");
    }
    internal static int CheckFiles(DiskImage image, Partition partition, Dictionary<(int User, string RawName), Plus3File> expected)
    {
        int count = 0;
        foreach (var f in Plus3Dos.ExtractAll(image, partition))
        {
            string raw = RawName(f.RawNameHex);
            if (!expected.TryGetValue((f.File.User, raw), out var value) || f.File != value)
                throw new InvalidDataException($"File content or metadata mismatch in slot {partition.Slot}, user {f.File.User}: {f.File.Name}.");
            count++;
        }
        if (count != expected.Count) throw new InvalidDataException($"Missing file in slot {partition.Slot}.");
        return count;
    }
}

public sealed record ImageComparison(int Partitions, int Files, string OriginalSha256, string RebuiltSha256, bool ByteIdentical);
public static class ImageComparer
{
    /// <summary>Same-layout logical comparison; full stored byte identity is reported separately.</summary>
    public static ImageComparison Compare(DiskImage original, DiskImage rebuilt)
    {
        string a = original.ComputeSourceSha256(), b = rebuilt.ComputeSourceSha256();
        ImagePacker.CheckTable(rebuilt, original.Geometry, original.Layout, original.Partitions);
        if (original.PhysicalSectors != original.Geometry.Sectors ||
            original.Partitions.Any(p => p.Type is not (0 or 1 or 3 or 0xff)))
            throw new InvalidDataException("Comparison limited to supported ordinary +3DOS images.");
        int files = 0, partitions = 0;
        foreach (var p in original.Partitions.Where(p => p.Type == 3))
        {
            var expected = Plus3Dos.ExtractAll(original, p).ToDictionary(
                f => (f.File.User, Encoding.ASCII.GetString(Convert.FromHexString(f.RawNameHex))), f => f.File);
            files = checked(files + ImagePacker.CheckFiles(rebuilt, rebuilt.Partitions[p.Slot], expected));
            partitions++;
        }
        if (original.ComputeSourceSha256() != a || rebuilt.ComputeSourceSha256() != b)
            throw new IOException("An input image changed during comparison.");
        return new ImageComparison(partitions, files, a, b, a == b);
    }
}
