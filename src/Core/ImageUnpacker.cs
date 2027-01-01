// SPDX-License-Identifier: GPL-3.0-or-later
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Zx3e.Core;

public sealed record FolderFile(string RelativePath, string RawNameHex, Plus3File File);

public sealed record FolderPartition(int Slot, string Name, byte Type, string Disposition, string? Folder,
    long StartSector, long EndSectorExclusive, long LogicalBytes, long TrackSpanBytes, string RawRecordHex,
    IReadOnlyList<FolderFile> Files);

public sealed record ImageFolderManifest(int FormatVersion, string Mode, StorageLayout SourceLayout, byte? HdfVersion,
    long SourceDataOffset, long SourceImageBytes, long PhysicalSectors, Geometry Geometry, string SourceSha256,
    IReadOnlyList<string> Warnings, IReadOnlyList<FolderPartition> Partitions, int FileCount);

public static class ImageUnpacker
{
    public const string ManifestName = "manifest.json";

    /// <summary>Export live type-03 files or just their partition folder layout, to a new directory.</summary>
    public static ImageFolderManifest Export(DiskImage image, string destination, bool template = false)
    {
        string full = HostOutput.ValidateNewPath(destination);
        string parent = Path.GetDirectoryName(full)!;
        string stage = Path.Combine(parent, $".zx3e-unpack-{Guid.NewGuid():N}.tmp");
        var partitions = new List<FolderPartition>();
        var warnings = new List<string>(image.Warnings);
        int fileCount = 0;
        string sourceHash = image.ComputeSourceSha256();
        bool created = false;
        try
        {
            // Randomly named staging root; publish only after every file and the manifest are written.
            HostOutput.ValidateNewPath(stage);
            Directory.CreateDirectory(stage);
            created = true;
            foreach (var partition in image.Partitions)
            {
                string? folder = null;
                var files = new List<FolderFile>();
                string disposition = partition.Type switch
                {
                    0 => "UnusedSlot",
                    1 => "SystemMetadataOnly",
                    3 => template ? "Template" : "FilesExported",
                    0xff => "FreeSpaceMetadataOnly",
                    0xfe => "BadSpaceMetadataOnly",
                    _ => "UnsupportedPartitionMetadataOnly"
                };
                if (partition.Type == 3)
                {
                    folder = partition.Slot.ToString("D3", CultureInfo.InvariantCulture) + "_" + SafeComponent(partition.Name);
                    string partitionPath = Path.Combine(stage, folder);
                    Directory.CreateDirectory(Path.Combine(partitionPath, "USER00"));
                    if (!template)
                    {
                        var used = new Dictionary<int, HashSet<string>>();
                        foreach (var exported in Plus3Dos.ExtractAll(image, partition))
                        {
                            int user = exported.File.User;
                            string userFolder = "USER" + user.ToString("D2", CultureInfo.InvariantCulture);
                            string userPath = Path.Combine(partitionPath, userFolder);
                            Directory.CreateDirectory(userPath);
                            if (!used.TryGetValue(user, out var names))
                                used[user] = names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                            string name = UniqueName(SafeComponent(exported.File.Name), names);
                            string relative = folder + "/" + userFolder + "/" + name;
                            using (var output = new FileStream(Path.Combine(userPath, name), FileMode.CreateNew, FileAccess.Write, FileShare.None))
                                output.Write(exported.Data);
                            files.Add(new FolderFile(relative, exported.RawNameHex, exported.File));
                            fileCount = checked(fileCount + 1);
                        }
                    }
                }
                else if (disposition == "UnsupportedPartitionMetadataOnly")
                    warnings.Add($"Partition slot {partition.Slot}, type 0x{partition.Type:X2}: metadata only, no contents exported.");
                partitions.Add(new FolderPartition(partition.Slot, partition.Name, partition.Type, disposition, folder,
                    partition.StartSector, partition.EndSectorExclusive, partition.LogicalBytes, partition.TrackSpanBytes,
                    Convert.ToHexStringLower(partition.RawRecord), files.AsReadOnly()));
            }
            // If the source changed despite read-only access, refuse to publish a misleading folder.
            if (image.ComputeSourceSha256() != sourceHash)
                throw new IOException("Source image SHA-256 changed during export.");
            var manifest = new ImageFolderManifest(1, template ? "template" : "unpacked", image.Layout, image.HdfVersion,
                image.DataOffset, image.ImageBytes, image.PhysicalSectors, image.Geometry, sourceHash, warnings.AsReadOnly(),
                partitions.AsReadOnly(), fileCount);
            var options = new JsonSerializerOptions { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };
            using (var output = new FileStream(Path.Combine(stage, ManifestName), FileMode.CreateNew, FileAccess.Write, FileShare.None))
                JsonSerializer.Serialize(output, manifest, options);
            HostOutput.ValidateNewPath(full);
            Directory.Move(stage, full);
            created = false;
            return manifest;
        }
        finally
        {
            if (created) Directory.Delete(stage, recursive: true);
        }
    }

    // Portable, Windows-safe names. Preserve normal names/extensions, escape unsafe ASCII (including %).
    // Manifest retains exact 11-byte normalized CP/M name and original display name.
    private static string SafeComponent(string value)
    {
        if (value.Length == 0) return "%00";
        var result = new StringBuilder();
        int lastSafe = value.Length;
        while (lastSafe > 0 && value[lastSafe-1] is '.' or ' ') lastSafe--;
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            if ((c is >= '!' and <= '~' && !"<>:\"/\\|?*%.".Contains(c)) ||
                ((c is '.' or ' ') && i != 0 && i < lastSafe))
                result.Append(c);
            else
                foreach (byte b in Encoding.UTF8.GetBytes(c.ToString()))
                    result.Append('%').Append(b.ToString("X2", CultureInfo.InvariantCulture));
        }
        string encoded = result.ToString();
        if (HostOutput.IsDosDeviceName(encoded))
            encoded = "%" + ((byte)encoded[0]).ToString("X2", CultureInfo.InvariantCulture) + encoded[1..];
        return encoded;
    }

    private static string UniqueName(string name, HashSet<string> used)
    {
        if (used.Add(name)) return name;
        int dot = name.LastIndexOf('.');
        string stem = dot > 0 ? name[..dot] : name, extension = dot > 0 ? name[dot..] : "";
        for (int suffix = 2; ; suffix++)
        {
            string candidate = stem + "~" + suffix.ToString(CultureInfo.InvariantCulture) + extension;
            if (used.Add(candidate)) return candidate;
        }
    }
}
