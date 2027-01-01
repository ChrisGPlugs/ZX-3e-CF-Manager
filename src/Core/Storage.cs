// SPDX-License-Identifier: GPL-3.0-or-later
using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Zx3e.Core;

public enum StorageLayout { Full16, Packed8, Interleaved8 }

public sealed class DiskImage : IDisposable
{
    private readonly FileStream stream;
    public long DataOffset { get; }
    public long ImageBytes => stream.Length;
    public long PhysicalSectors { get; }
    public byte? HdfVersion { get; }
    public StorageLayout Layout { get; }
    public int StoredBytesPerSector => Layout == StorageLayout.Packed8 ? 256 : 512;
    public int UsableBytesPerSector => Layout == StorageLayout.Full16 ? 512 : 256;
    public Geometry Geometry { get; }
    public IReadOnlyList<Partition> Partitions { get; }
    public IReadOnlyList<string> Warnings { get; }

    private DiskImage(FileStream stream, long offset, byte? version, StorageLayout layout,
        long physicalSectors, Geometry geometry, IReadOnlyList<Partition> partitions, IReadOnlyList<string> warnings)
    {
        this.stream = stream;
        DataOffset = offset; HdfVersion = version; Layout = layout;
        PhysicalSectors = physicalSectors; Geometry = geometry;
        Partitions = partitions; Warnings = warnings;
    }

    public static DiskImage Open(string path)
    {
        // Phase 1 accepts ordinary existing image files only; no device namespace or API.
        if (path.StartsWith(@"\\.\", StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith(@"\\?\", StringComparison.OrdinalIgnoreCase))
            throw new NotSupportedException("Device and extended namespace paths are not supported.");
        string fullPath = Path.GetFullPath(path);
        if (!OperatingSystem.IsWindows() &&
            (fullPath.StartsWith("/dev/", StringComparison.Ordinal) ||
             fullPath.StartsWith("/sys/", StringComparison.Ordinal) ||
             fullPath.StartsWith("/proc/", StringComparison.Ordinal)))
            throw new NotSupportedException("Device paths are not supported.");
        FileInfo file = new(fullPath);
        if (!file.Exists || (file.Attributes & (FileAttributes.Device | FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0 ||
            file.Length < 256)
            throw new IOException("Input must be an existing ordinary disk image file.");
        var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.RandomAccess);
        try
        {
            byte[] prefix = ReadAt(stream, 0, 22);
            byte? version = null;
            long offset = 0;
            StorageLayout[] layouts = [StorageLayout.Full16, StorageLayout.Interleaved8];
            if (prefix.AsSpan(0, 7).SequenceEqual("RS-IDE\x1a"u8))
            {
                version = prefix[7];
                if (version is not (0x10 or 0x11))
                    throw new InvalidDataException($"Unsupported HDF version 0x{version:X2}.");
                offset = BinaryPrimitives.ReadUInt16LittleEndian(prefix.AsSpan(9));
                if (offset < 22 || offset >= stream.Length)
                    throw new InvalidDataException("HDF data offset is outside the file.");
                if ((prefix[8] & 1) != 0) layouts = [StorageLayout.Packed8];
            }

            var candidates = new List<(StorageLayout Layout, long Sectors, Geometry Geometry, long Start, int Slots, List<string> Warnings)>();
            foreach (var layout in layouts)
            {
                int stored = layout == StorageLayout.Packed8 ? 256 : 512;
                int usable = layout == StorageLayout.Full16 ? 512 : 256;
                long available = stream.Length - offset;
                long sectors = available / stored;
                long tail = available % stored;
                var warnings = new List<string>();
                if (tail != 0)
                {
                    if (version is null || layout != StorageLayout.Full16 || tail != 128 || ReadAt(stream, checked(offset + sectors * stored), (int)tail).Any(x => x != 0))
                        continue;
                    warnings.Add("Ignored 128 trailing zero bytes outside complete stored sectors (read-only).");
                }
                // A shared disk may have its system table on cylinder 0 head 1.
                // We don't know the SPT yet; a byte-sized SPT bounds this search to 255 addresses.
                for (long lba = 0; lba < Math.Min(sectors, 256); lba++)
                {
                    byte[] e = ReadUseful(stream, offset, layout, sectors, checked(lba * usable), 64);
                    if (!e.AsSpan(0, 16).SequenceEqual("PLUSIDEDOS      "u8) || e[16] != 1) continue;
                    try
                    {
                        var geometry = new Geometry(U16(e, 32), e[34], e[35]);
                        if (geometry.Cylinders == 0 || geometry.Heads == 0 || geometry.SectorsPerTrack == 0 ||
                            U16(e, 36) != geometry.Heads * geometry.SectorsPerTrack || geometry.Sectors > sectors ||
                            U16(e, 17) != 0 || e[19] > 1 || geometry.Address(0, e[19]) != lba)
                            continue;
                        var sp = Partition.Decode(e, 0, geometry, usable);
                        int slots = U16(e, 38) + 1;
                        if (checked((long)slots * 64) > sp.LogicalBytes) continue;
                        var candidateWarnings = new List<string>(warnings);
                        if (geometry.Sectors < sectors) candidateWarnings.Add("Image contains complete sectors outside declared IDEDOS geometry.");
                        if (lba != 0) candidateWarnings.Add("IDEDOS starts after a shared-disk prefix.");
                        candidates.Add((layout, sectors, geometry, lba, slots, candidateWarnings));
                    }
                    catch (InvalidDataException) { /* invalid signature candidate */ }
                    catch (OverflowException) { /* invalid signature candidate */ }
                }
            }
            if (candidates.Count != 1)
                throw new InvalidDataException(candidates.Count == 0 ?
                    "No validated IDEDOS system signature/geometry found." :
                    "Ambiguous IDEDOS layout or system table.");
            var c = candidates[0];
            int bps = c.Layout == StorageLayout.Full16 ? 512 : 256;
            byte[] table = ReadUseful(stream, offset, c.Layout, c.Sectors, checked(c.Start * bps), checked(c.Slots * 64));
            var partitions = new List<Partition>(c.Slots);
            for (int i = 0; i < c.Slots; i++)
                partitions.Add(Partition.Decode(table.AsSpan(i * 64, 64).ToArray(), i, c.Geometry, bps));
            if (partitions.Count(p => p.Type == 1) != 1 || partitions[0].StartSector != c.Start)
                throw new InvalidDataException("System table must contain exactly one system entry in slot zero.");
            Partition? previous = null;
            foreach (var p in partitions.Where(p => p.Type != 0).OrderBy(p => p.StartSector))
            {
                if (previous is not null && p.StartSector < previous.EndSectorExclusive)
                    throw new InvalidDataException($"Partition overlap: slots {previous.Slot} and {p.Slot}.");
                previous = p;
            }
            return new DiskImage(stream, offset, version, c.Layout, c.Sectors, c.Geometry,
                partitions.AsReadOnly(), c.Warnings.AsReadOnly());
        }
        catch { stream.Dispose(); throw; }
    }

    public byte[] ReadPartition(Partition partition, long offset, int count)
    {
        if (!Partitions.Contains(partition) || partition.Type == 0 ||
            offset < 0 || count < 0 || offset > partition.LogicalBytes || count > partition.LogicalBytes - offset)
            throw new InvalidDataException("Read exceeds declared logical partition boundary.");
        return ReadUseful(stream, DataOffset, Layout, PhysicalSectors,
            checked(partition.StartSector * UsableBytesPerSector + offset), count);
    }

    private static byte[] ReadUseful(FileStream stream, long dataOffset, StorageLayout mode, long sectors, long offset, int count)
    {
        long length = checked(sectors * (mode == StorageLayout.Full16 ? 512 : 256));
        if (offset < 0 || count < 0 || offset > length || count > length - offset)
            throw new InvalidDataException("Read outside useful image range.");
        if (mode != StorageLayout.Interleaved8) return ReadAt(stream, checked(dataOffset + offset), count);
        byte[] result = new byte[count];
        for (int done = 0; done < count;)
        {
            int n = Math.Min(count - done, 32768);
            byte[] raw = ReadAt(stream, checked(dataOffset + (offset + done) * 2), n * 2);
            for (int i = 0; i < n; i++) result[done+i] = raw[i * 2];
            done += n;
        }
        return result;
    }

    private static byte[] ReadAt(FileStream stream, long offset, int count)
    {
        if (offset < 0 || count < 0 || offset > stream.Length || count > stream.Length - offset)
            throw new InvalidDataException("Read outside file.");
        byte[] result = new byte[count];
        lock (stream)
        {
            stream.Position = offset;
            stream.ReadExactly(result);
        }
        return result;
    }

    internal static ushort U16(ReadOnlySpan<byte> bytes, int offset) =>
        BinaryPrimitives.ReadUInt16LittleEndian(bytes[offset..]);
    internal static uint U32(ReadOnlySpan<byte> bytes, int offset) =>
        BinaryPrimitives.ReadUInt32LittleEndian(bytes[offset..]);
    // Hash the original stored image (header, payload, and any trailing bytes), not the useful stream.
    public string ComputeSourceSha256()
    {
        lock (stream)
        {
            long position = stream.Position;
            try
            {
                stream.Position = 0;
                return Convert.ToHexStringLower(SHA256.HashData(stream));
            }
            finally { stream.Position = position; }
        }
    }

    public void Dispose() => stream.Dispose();
}
