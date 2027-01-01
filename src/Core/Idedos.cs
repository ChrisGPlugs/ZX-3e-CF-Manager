// SPDX-License-Identifier: GPL-3.0-or-later
using System.Text;

namespace Zx3e.Core;

public sealed record Geometry(int Cylinders, int Heads, int SectorsPerTrack)
{
    public long Sectors => checked((long)Cylinders * Heads * SectorsPerTrack);
    public long Address(int cylinder, int head)
    {
        if (cylinder < 0 || cylinder >= Cylinders || head < 0 || head >= Heads || SectorsPerTrack <= 0)
            throw new InvalidDataException("Cylinder or head outside geometry.");
        return checked(((long)cylinder * Heads + head) * SectorsPerTrack);
    }
}

public sealed class Partition
{
    private readonly byte[] raw;
    public int Slot { get; }
    public string Name { get; }
    public byte Type { get; }
    public long StartSector { get; }
    public long EndSectorExclusive { get; }
    public uint LargestLogicalSector { get; }
    public long LogicalBytes { get; }
    public long TrackSpanBytes { get; }
    public byte? AssignedDrive => Type == 3 && raw[60] is >= 65 and <= 90 ? raw[60] : null;
    public byte[] RawRecord => (byte[])raw.Clone();

    private Partition(byte[] raw, int slot, string name, byte type, long start, long end, uint largest,
        long logical, long span)
    {
        this.raw = raw; Slot = slot; Name = name; Type = type; StartSector = start; EndSectorExclusive = end;
        LargestLogicalSector = largest; LogicalBytes = logical; TrackSpanBytes = span;
    }

    internal static Partition Decode(byte[] raw, int slot, Geometry geometry, int useful)
    {
        string name = Encoding.ASCII.GetString(raw, 0, 16).TrimEnd(' ', '\0');
        byte type = raw[16];
        uint largest = DiskImage.U32(raw, 23);
        if (type == 0) return new Partition(raw, slot, name, type, 0, 0, largest, 0, 0);
        long start = geometry.Address(DiskImage.U16(raw, 17), raw[19]);
        long end = checked(geometry.Address(DiskImage.U16(raw, 20), raw[22]) + geometry.SectorsPerTrack);
        long size = checked(((long)largest + 1) * 512);
        long span = checked((end - start) * useful);
        if (end <= start || size > span || end > geometry.Sectors)
            throw new InvalidDataException($"Invalid partition range/logical size in slot {slot}.");
        return new Partition(raw, slot, name, type, start, end, largest, size, span);
    }
}
