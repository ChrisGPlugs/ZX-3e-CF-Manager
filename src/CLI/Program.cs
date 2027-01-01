// SPDX-License-Identifier: GPL-3.0-or-later
using System.Text.Json;
using System.Text.Json.Serialization;
using Zx3e.Core;

try
{
    if (args.Length < 2)
    {
        Console.Error.WriteLine("Usage: inspect <image> | scan <image> [--hash] | extract <image> <slot> <user> <name> <new-output> | unpack <image> <new-folder> | template <image> <new-folder> | pack <folder> <new.hdf> [--allow-changes] | compare <original.hdf> <rebuilt.hdf>");
        return 2;
    }
    string command = args[0];
    if (command == "pack")
    {
        if (args.Length is < 3 or > 4 || (args.Length == 4 && args[3] != "--allow-changes"))
            throw new ArgumentException("Usage: pack <folder> <new.hdf> [--allow-changes]");
        var result = ImagePacker.Pack(args[1], args[2], allowChanges: args.Length == 4);
        Console.WriteLine($"Packed and read-back verified {result.Partitions} +3DOS partition(s), {result.Files} file(s).");
        Console.WriteLine($"Layout: {result.Layout}; {result.Bytes} bytes; SHA-256: {result.Sha256}");
        Console.WriteLine($"Added: {result.Added}; changed: {result.Changed}; removed: {result.Removed}; headerless padded: {result.PaddedHeaderless}.");
        Console.WriteLine("Normalized new HDF: original allocation, free/slack bytes and original header are not preserved.");
        return 0;
    }
    if (command == "compare")
    {
        if (args.Length != 3) throw new ArgumentException("Usage: compare <original.hdf> <rebuilt.hdf>");
        using var original = DiskImage.Open(args[1]);
        using var rebuilt = DiskImage.Open(args[2]);
        var result = ImageComparer.Compare(original, rebuilt);
        Console.WriteLine($"PASS: {result.Partitions} +3DOS partition(s), {result.Files} files match (records, headers, attributes and SHA-256).");
        Console.WriteLine($"Original SHA-256: {result.OriginalSha256}");
        Console.WriteLine($"Rebuilt  SHA-256: {result.RebuiltSha256}");
        Console.WriteLine($"Whole-image byte identical: {result.ByteIdentical}. Both input hashes unchanged.");
        return 0;
    }
    if ((command == "inspect" && args.Length != 2) ||
        (command == "scan" && (args.Length > 3 || (args.Length == 3 && args[2] != "--hash"))) ||
        (command == "extract" && args.Length != 6) ||
        ((command is "unpack" or "template") && args.Length != 3) ||
        command is not ("inspect" or "scan" or "extract" or "unpack" or "template"))
        throw new ArgumentException("Invalid command or arguments.");
    using var image = DiskImage.Open(args[1]);
    var options = new JsonSerializerOptions { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };
    if (command == "extract")
    {
        int slot = int.Parse(args[2]), user = int.Parse(args[3]);
        if (user is < 0 or > 15) throw new ArgumentException("CP/M user must be 0..15.");
        var partition = image.Partitions.Single(p => p.Slot == slot);
        string target = HostOutput.ValidateNewPath(args[5]);
        byte[] bytes = Plus3Dos.Extract(image, partition, user, args[4]);
        HostOutput.WriteNewFile(target, bytes);
        Console.WriteLine($"Exported {bytes.Length} bytes to a new host file.");
        return 0;
    }
    if (command is "unpack" or "template")
    {
        var manifest = ImageUnpacker.Export(image, args[2], template: command == "template");
        int supported = manifest.Partitions.Count(p => p.Type == 3);
        Console.WriteLine($"{(command == "template" ? "Created template for" : "Unpacked")} {supported} +3DOS partition(s), {manifest.FileCount} file(s).");
        foreach (string warning in manifest.Warnings) Console.WriteLine($"Warning: {warning}");
        Console.WriteLine("Source SHA-256 unchanged. See manifest.json for original names, metadata and file hashes.");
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
