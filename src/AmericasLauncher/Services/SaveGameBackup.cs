// SPDX-License-Identifier: GPL-2.0-only
using System.IO;
using System.IO.Compression;

namespace AmericasLauncher.Services;

internal static class SaveGameBackup
{
    private static readonly string[] SaveFolders = ["saves", "storage"];

    internal static int Create(IReadOnlyDictionary<string, string> dataRoots, string destination)
    {
        destination = Path.GetFullPath(destination);
        var sources = new List<(string Folder, string Entry)>();
        foreach (var (label, root) in dataRoots)
        {
            if (!Directory.Exists(root))
                continue;
            RejectDestinationInside(destination, root);
            foreach (var title in Directory.EnumerateDirectories(root))
            foreach (var name in SaveFolders)
            {
                var source = new DirectoryInfo(Path.Combine(title, name));
                if (!source.Exists)
                    continue;
                string folder = source.ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? source.FullName;
                RejectDestinationInside(destination, folder);
                sources.Add((folder, $"{label}/{Path.GetFileName(title)}/{name}"));
            }
        }

        var temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            int files = 0;
            using (var archive = ZipFile.Open(temporary, ZipArchiveMode.Create))
            {
                foreach (var source in sources)
                    files += AddFolder(archive, source.Folder, source.Entry);
            }
            if (files == 0)
                throw new InvalidDataException("No saved-game files were found.");
            File.Move(temporary, destination);
            return files;
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    private static void RejectDestinationInside(string destination, string root)
    {
        var relative = Path.GetRelativePath(root, destination);
        if (!Path.IsPathRooted(relative) && relative != ".." &&
            !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new IOException("Choose a backup location outside the runner's game data directories.");
    }

    private static int AddFolder(ZipArchive archive, string folder, string entry)
    {
        int files = 0;
        foreach (var element in new DirectoryInfo(folder).EnumerateFileSystemInfos())
        {
            if (element.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new IOException($"A nested linked save path needs a separate backup: {element.FullName}");
            var path = $"{entry}/{element.Name}";
            if (element is DirectoryInfo)
            {
                files += AddFolder(archive, element.FullName, path);
                continue;
            }
            using var input = new FileStream(element.FullName, FileMode.Open, FileAccess.Read, FileShare.Read);
            var zipEntry = archive.CreateEntry(path, CompressionLevel.Optimal);
            var modified = new DateTimeOffset(element.LastWriteTime);
            if (modified.Year is >= 1980 and <= 2107)
                zipEntry.LastWriteTime = modified;
            using var output = zipEntry.Open();
            input.CopyTo(output);
            files++;
        }
        return files;
    }
}
