// SPDX-License-Identifier: GPL-3.0-or-later
using System.Text.Json;
using System.Text.Json.Serialization;
using Zx3e.Core;

try
{
    if (args.Length < 2)
    {
        Console.Error.WriteLine("Usage: inspect <image> | scan <image> [--hash] | extract <image> <slot> <user> <name> <new-output>");
        return 2;
    }
    string command = args[0];
    if ((command == "inspect" && args.Length != 2) ||
        (command == "scan" && (args.Length > 3 || (args.Length == 3 && args[2] != "--hash"))) ||
        (command == "extract" && args.Length != 6) ||
        command is not ("inspect" or "scan" or "extract"))
        throw new ArgumentException("Invalid command or arguments.");
    using var image = DiskImage.Open(args[1]);
    var options = new JsonSerializerOptions { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };
    if (command == "extract")
    {
        int slot = int.Parse(args[2]), user = int.Parse(args[3]);
        if (user is < 0 or > 15) throw new ArgumentException("CP/M user must be 0..15.");
        var partition = image.Partitions.Single(p => p.Slot == slot);
        // Explicit host file path only, never derive a host path from a directory name.
        // CreateNew refuses existing targets including the input. Disallow device namespaces.
        string target = args[5];
        if (target.StartsWith(@"\\.\", StringComparison.OrdinalIgnoreCase) ||
            target.StartsWith(@"\\?\", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Device paths are not supported.");
        string full = Path.GetFullPath(target);
        if (!OperatingSystem.IsWindows() &&
            (full.StartsWith("/dev/", StringComparison.Ordinal) ||
             full.StartsWith("/proc/", StringComparison.Ordinal) ||
             full.StartsWith("/sys/", StringComparison.Ordinal)))
            throw new ArgumentException("Device paths are not supported.");
        byte[] bytes = Plus3Dos.Extract(image, partition, user, args[4]);
        string temporary = Path.Combine(Path.GetDirectoryName(full)!, $".zx3e-export-{Guid.NewGuid():N}.tmp");
        bool created = false;
        try
        {
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                output.Write(bytes);
                output.Flush(flushToDisk: true);
            }
            File.Move(temporary, full, overwrite: false);
            created = false;
        }
        finally { if (created) File.Delete(temporary); }
        Console.WriteLine($"Exported {bytes.Length} bytes to a new host file.");
        return 0;
    }
    var parts = image.Partitions.Where(p => p.Type != 0).Select(p => new
    {
        p.Slot, p.Name, p.Type, p.StartSector, p.EndSectorExclusive, p.LargestLogicalSector, p.LogicalBytes,
        p.TrackSpanBytes, AssignedDrive = p.AssignedDrive is byte d ? ((char)d).ToString() : null,
        Catalog = command == "scan" && p.Type == 3 ? Plus3Dos.Scan(image, p, args.Length == 3) : null
    }).ToArray();
    Console.WriteLine(JsonSerializer.Serialize(new
    {
        image.Layout, image.HdfVersion, image.DataOffset, image.ImageBytes, image.PhysicalSectors,
        image.StoredBytesPerSector, image.UsableBytesPerSector, image.Geometry, Slots = image.Partitions.Count,
        image.Warnings, Partitions = parts
    }, options));
    return 0;
}
catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or InvalidOperationException or
    UnauthorizedAccessException or NotSupportedException or OverflowException or FormatException)
{
    Console.Error.WriteLine($"Error: {ex.Message}");
    return 1;
}
