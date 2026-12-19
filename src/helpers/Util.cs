using System.Security.Cryptography;
using System.Text;
using Force.Crc32;

namespace Pannella.Helpers;

public static class Util
{
    private const string PLATFORMS_DIRECTORY = "Platforms";

    private static readonly string[] BAD_DIRS = { "__MACOSX" };

    public enum HashTypes
    {
        // ReSharper disable once InconsistentNaming
        CRC32,
        // ReSharper disable once InconsistentNaming
        MD5
    }

    public static int CopyDirectory(string sourceDir, string destinationDir, bool recursive, bool overwrite,
        int currentFileCount = 0, int? totalFiles = null)
    {
        bool console = false;

        try
        {
            _ = Console.WindowWidth;
            console = true;
        }
        catch
        {
            // Ignore
        }

        // Get information about the source directory
        var dir = new DirectoryInfo(sourceDir);

        // Check if the source directory exists
        if (!dir.Exists)
        {
            throw new DirectoryNotFoundException($"Source directory not found: {dir.FullName}");
        }

        // Cache directories before we start copying
        DirectoryInfo[] dirs = dir.GetDirectories();

        // Create the destination directory
        Directory.CreateDirectory(destinationDir);

        List<string> allFiles = Directory.GetFiles(sourceDir, "*",SearchOption.AllDirectories).ToList();

        int total = totalFiles ?? allFiles.Count;
        int count = currentFileCount;

        // Get the files in the source directory and copy to the destination directory
        foreach (FileInfo file in dir.GetFiles())
        {
            string targetFilePath = Path.Combine(destinationDir, file.Name);

            file.CopyTo(targetFilePath, overwrite);

            count++;

            if (console)
                ConsoleHelper.ShowProgressBar(count, total);
        }

        // If recursive and copying subdirectories, recursively call this method
        if (recursive)
        {
            foreach (DirectoryInfo subDir in dirs)
            {
                string newDestinationDir = Path.Combine(destinationDir, subDir.Name);

                count = CopyDirectory(subDir.FullName, newDestinationDir, true, overwrite, count, total);
            }
        }

        return count;
    }

    public static void CleanDir(string source, string path = "", bool preservePlatformsFolder = false, string platform = "")
    {
        CleanDir(source, path, preservePlatformsFolder, platform, isRoot: true, inAssets: false);
    }

    // .mra files are kept under the zip's top-level Assets folder.
    private static void CleanDir(string source, string path, bool preservePlatformsFolder, string platform,
        bool isRoot, bool inAssets)
    {
        // Clean up any bad directories (like Mac OS directories).
        foreach (var dir in BAD_DIRS)
        {
            try
            {
                Directory.Delete(Path.Combine(source, dir), true);
            }
            catch
            {
                // Ignore
            }
        }

        if (preservePlatformsFolder)
        {
            string existing = Path.Combine(path, PLATFORMS_DIRECTORY, platform + ".json");

            if (File.Exists(existing))
            {
                try
                {
                    string dir = Path.Combine(source, PLATFORMS_DIRECTORY);

                    Directory.Delete(dir, true);
                }
                catch
                {
                    // Ignore
                }
            }
        }

        // Clean files.
        var files = Directory.EnumerateFiles(source).Where(file => IsBadFile(Path.GetFileName(file), inAssets));

        foreach (var file in files)
        {
            try
            {
                File.Delete(file);
            }
            catch
            {
                // Ignore
            }
        }

        // Recurse through subdirectories.
        var dirs = Directory.GetDirectories(source);

        foreach (var dir in dirs)
        {
            string name = Path.GetFileName(dir);
            bool assets = inAssets || (isRoot && name.Equals("Assets", StringComparison.OrdinalIgnoreCase));

            CleanDir(Path.Combine(source, name), "", false, "", isRoot: false, inAssets: assets);
        }
    }

    private static bool IsBadFile(string name, bool inAssets)
    {
        return name.StartsWith('.') || (!inAssets && name.EndsWith(".mra")) || name.EndsWith(".txt");
    }

    public static bool CompareChecksum(string filepath, string checksum, HashTypes type = HashTypes.CRC32)
    {
        if (!File.Exists(filepath))
        {
            throw new Exception("File doesn't exist. Cannot compute checksum.");
        }

        string hash;

        switch (type)
        {
            case HashTypes.MD5:
            {
                using var md5 = MD5.Create();
                var buffer = new byte[64 * 1024];

                using var fs = File.OpenRead(filepath);
                int read;

                while ((read = fs.Read(buffer, 0, buffer.Length)) > 0)
                {
                    md5.TransformBlock(buffer, 0, read, null, 0);
                }

                md5.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
                hash = Convert.ToHexString(md5.Hash);
                break;
            }

            case HashTypes.CRC32:
            default:
            {
                var crc = new Crc32Algorithm();
                var buffer = new byte[64 * 1024];

                using var fs = File.OpenRead(filepath);
                int read;

                while ((read = fs.Read(buffer, 0, buffer.Length)) > 0)
                {
                    crc.TransformBlock(buffer, 0, read, null, 0);
                }

                crc.TransformFinalBlock(Array.Empty<byte>(), 0, 0);

                // Force.Crc32 already returns big-endian CRC32
                hash = Convert.ToHexString(crc.Hash);
                break;
            }
        }

        return hash.Equals(checksum, StringComparison.CurrentCultureIgnoreCase);
    }

    public static string WordWrap(string line, int width, string padding = "")
    {
        string[] parts = line.Split(' ');
        StringBuilder message = new();
        int length = 0;

        message.Append(padding);

        foreach (var part in parts)
        {
            if (length + part.Length + 1 > width)
            {
                message.AppendLine();
                message.Append(padding);
                length = 0;
            }
            else
            {
                length += part.Length + 1;
            }

            message.Append($"{part} ");
        }

        return message.ToString();
    }

    public static string GetExceptionMessage(Exception ex)
    {
        StringBuilder sb = new();
        Exception current = ex;

        while (current != null)
        {
            sb.AppendLine(current.Message);
            current = current.InnerException;
        }

        return sb.ToString();
    }

    public static string NormalizeVersionTag(string version)
    {
        if (string.IsNullOrEmpty(version))
            return version ?? string.Empty;

        return version.TrimStart().StartsWith("v", StringComparison.OrdinalIgnoreCase)
            ? version.TrimStart().Substring(1).TrimStart()
            : version.TrimStart();
    }

    public static bool VersionsMatch(string a, string b)
    {
        if (a == b)
            return true;

        if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b))
            return false;

        return string.Equals(NormalizeVersionTag(a), NormalizeVersionTag(b), StringComparison.Ordinal);
    }

    // Equivalent of `chmod +x` that does not depend on a shell being present.
    // Shelling out to /bin/bash fails on systems where it does not exist (Alpine
    // and other busybox distros, NixOS, minimal containers), which left extracted
    // helper binaries without the execute bit. No-op on Windows.
    public static void MakeExecutable(string path)
    {
        if (OperatingSystem.IsWindows() || !File.Exists(path))
        {
            return;
        }

        UnixFileMode mode = File.GetUnixFileMode(path);

        File.SetUnixFileMode(path,
            mode | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute);
    }
}
