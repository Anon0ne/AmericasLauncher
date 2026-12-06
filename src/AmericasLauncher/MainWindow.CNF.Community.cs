// SPDX-License-Identifier: GPL-2.0-only
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using AmericasLauncher.Services;

namespace AmericasLauncher;

/// <summary>
/// The Community CNF-Larp runner (gamingwithhomie/larp releases). Only the FULL builds are used:
/// a zip named ...nvidia-FULL.zip or ...amd-FULL.zip. Update zips are never downloaded.
/// </summary>
public partial class MainWindow
{
    private const string CommunityApi = "https://api.github.com/repos/gamingwithhomie/larp";
    private const string CommunityPage = "https://github.com/gamingwithhomie/larp";

    private static async Task<JsonElement> GetCommunityApiAsync(string path)
    {
        using var resp = await NvidiaHttp.GetAsync($"{CommunityApi}/{path}");
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        return doc.RootElement.Clone();
    }

    /// <summary>The download of a release's FULL build: nvidia-FULL first, else amd-FULL; "" when there is none.</summary>
    private static string CommunityFullUrl(JsonElement release)
    {
        if (!release.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) return "";
        var found = new Dictionary<string, string>();
        foreach (var asset in assets.EnumerateArray())
        {
            var name = JsonText(asset, "name");
            var url = JsonText(asset, "browser_download_url");
            foreach (var kind in new[] { "nvidia", "amd" })
                if (name.EndsWith(kind + "-FULL.zip", StringComparison.OrdinalIgnoreCase) && !found.ContainsKey(kind))
                    found[kind] = url;
        }
        if (found.TryGetValue("nvidia", out var nvidia)) return nvidia;
        return found.TryGetValue("amd", out var amd) ? amd : "";
    }

    /// <summary>Finds the newest release that has a FULL build and keeps its tag and download.</summary>
    private async Task<bool> CommunityFetchLatestAsync()
    {
        try
        {
            var releases = await GetCommunityApiAsync("releases?per_page=30");
            if (releases.ValueKind == JsonValueKind.Array)
                foreach (var release in releases.EnumerateArray())
                {
                    var url = CommunityFullUrl(release);
                    if (url.Length == 0) continue;
                    _cnfLatestTag = JsonText(release, "tag_name");
                    _cnfLatestUrl = url;
                    return true;
                }
            throw new InvalidOperationException("no release has a nvidia-FULL or amd-FULL zip.");
        }
        catch (Exception ex)
        {
            _cnfLatestTag = null;
            _cnfLatestUrl = null;
            _cnfNote = CnfReadError("Could not read the community releases", ex);
            return false;
        }
    }

    /// <summary>The name of the file behind a download link, kept as it is for the downloaded copy.</summary>
    private static string CommunityFileName(string url) =>
        Uri.UnescapeDataString(Path.GetFileName(new Uri(url).LocalPath));

    private static string CnfEntryName(ZipArchiveEntry entry) => entry.FullName.Replace('\\', '/').TrimStart('/');

    /// <summary>
    /// The folder that holds bin\larp.exe inside an update zip, as a prefix such as "Larp/" (or "" when bin is at the root).
    /// The zip may keep bin in a folder and have other files beside it; only the folder that holds bin is used.
    /// </summary>
    private static string CnfZipBase(ZipArchive zip)
    {
        string? best = null;
        var bestDepth = int.MaxValue;
        var ambiguous = false;
        foreach (var entry in zip.Entries)
        {
            var name = CnfEntryName(entry);
            if (!name.EndsWith("bin/larp.exe", StringComparison.OrdinalIgnoreCase)) continue;
            var baseDir = name[..^"bin/larp.exe".Length];
            if (baseDir.Length > 0 && !baseDir.EndsWith('/')) continue;
            var depth = baseDir.Count(c => c == '/');
            if (depth < bestDepth) { best = baseDir; bestDepth = depth; ambiguous = false; }
            else if (depth == bestDepth && !string.Equals(best, baseDir, StringComparison.OrdinalIgnoreCase)) ambiguous = true;
        }
        if (best == null) throw new InvalidDataException("the update zip has no bin\\larp.exe.");
        if (ambiguous) throw new InvalidDataException("the update zip has more than one bin\\larp.exe.");
        return best;
    }

    /// <summary>
    /// Extracts an update zip into the CNF folder. A wrapper folder is removed, so Larp\bin\larp.exe lands in bin\larp.exe.
    /// The zip must contain bin\larp.exe; it is checked before anything is written and compared again after extraction.
    /// </summary>
    private static int CnfExtractUpdate(string zipPath, string folder)
    {
        using var zip = ZipFile.OpenRead(zipPath);
        var prefix = CnfZipBase(zip);
        var larp = zip.Entries.First(e => string.Equals(CnfEntryName(e), prefix + "bin/larp.exe", StringComparison.OrdinalIgnoreCase));

        Directory.CreateDirectory(folder);
        var root = Path.GetFullPath(folder) + Path.DirectorySeparatorChar;
        var count = 0;
        foreach (var entry in zip.Entries)
        {
            var name = CnfEntryName(entry);
            if (prefix.Length > 0)
            {
                if (!name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                name = name[prefix.Length..];
            }
            if (name.Length == 0) continue;
            var target = Path.GetFullPath(Path.Combine(folder, name.Replace('/', Path.DirectorySeparatorChar)));
            if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("unsafe path in the zip: " + entry.FullName);
            if (name.EndsWith('/'))
            {
                Directory.CreateDirectory(target);
                continue;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            entry.ExtractToFile(target, overwrite: true);
            count++;
        }

        var placed = Path.Combine(folder, "bin", "larp.exe");
        using (var es = larp.Open())
        using (var ms = new MemoryStream())
        {
            es.CopyTo(ms);
            if (!ms.ToArray().AsSpan().SequenceEqual(File.ReadAllBytes(placed)))
                throw new IOException("bin\\larp.exe was not replaced.");
        }
        return count;
    }
}
