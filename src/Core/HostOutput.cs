// SPDX-License-Identifier: GPL-3.0-or-later

namespace Zx3e.Core;

/// <summary>Only creates new ordinary local host files/directories. No device operations.</summary>
public static class HostOutput
{
    public static string ValidateNewPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.StartsWith(@"\\.\", StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith(@"\\?\", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Use an ordinary local path, not a device namespace.");
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (OperatingSystem.IsWindows())
        {
            // No UNC shares, alternate data streams, ambiguous DOS device names or normalized trailing spaces/dots.
            string root = Path.GetPathRoot(full) ?? "";
            if (root.StartsWith(@"\\", StringComparison.Ordinal) || root.Length != 3 || root[1] != ':')
                throw new ArgumentException("Use an ordinary local Windows drive path.");
            foreach (string component in full[root.Length..].Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
                if (component.Length == 0 || component.EndsWith('.') || component.EndsWith(' ') ||
                    component.Contains(':') || IsDosDeviceName(component) ||
                    component.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                    throw new ArgumentException("Unsupported destination path component.");
        }
        else if (new[] { "/dev", "/sys", "/proc" }.Any(p =>
            full == p || full.StartsWith(p + "/", StringComparison.Ordinal)))
            throw new ArgumentException("Device and system paths are not supported.");

        string? parent = Path.GetDirectoryName(full);
        if (parent is null || full == Path.GetPathRoot(full))
            throw new ArgumentException("Choose a new destination inside an existing directory.");
        ValidateParent(parent);
        if (ExistsIncludingLinks(full)) throw new IOException("Destination already exists; nothing overwritten.");
        return full;
    }

    internal static void ValidateParent(string path)
    {
        // Reject symlinks and junctions anywhere in the existing parent chain. This is not a
        // protection against a malicious local process concurrently replacing directories.
        for (DirectoryInfo? d = new(path); d is not null; d = d.Parent)
        {
            FileAttributes a = File.GetAttributes(d.FullName);
            if ((a & FileAttributes.Directory) == 0 ||
                (a & (FileAttributes.Device | FileAttributes.ReparsePoint)) != 0)
                throw new IOException("Destination parent must be an existing ordinary directory (no links or junctions).");
        }
    }

    internal static bool ExistsIncludingLinks(string path)
    {
        try { _ = File.GetAttributes(path); return true; }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
    }

    internal static bool IsDosDeviceName(string name)
    {
        string stem = name.Split('.')[0].TrimEnd(' ', '.');
        if (new[] { "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$" }.Contains(stem, StringComparer.OrdinalIgnoreCase))
            return true;
        return stem.Length == 4 &&
            (stem.StartsWith("COM", StringComparison.OrdinalIgnoreCase) || stem.StartsWith("LPT", StringComparison.OrdinalIgnoreCase)) &&
            "0123456789¹²³".Contains(stem[3]);
    }

    public static void WriteNewFile(string destination, byte[] bytes)
    {
        string full = ValidateNewPath(destination);
        string parent = Path.GetDirectoryName(full)!;
        string temp = Path.Combine(parent, $".zx3e-export-{Guid.NewGuid():N}.tmp");
        bool created = false;
        try
        {
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                output.Write(bytes);
                output.Flush(flushToDisk: true);
            }
            ValidateNewPath(full);
            File.Move(temp, full, overwrite: false);
            created = false;
        }
        finally { if (created) File.Delete(temp); }
    }
}
