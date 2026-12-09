// SPDX-License-Identifier: GPL-2.0-only
using System.IO;

namespace AmericasLauncher.Services;

public sealed record LocalBuild(string ScriptPath, string Name, bool RequiresAdministrator)
{
    public string FileName => Path.GetFileName(ScriptPath);
}

public static class LocalBuildCatalog
{
    private const string RegularScript = "series-s-v1.3.0-rc.1.cmd";
    private const string PreviousRegularScript = "series-s-v1.2.6-rc.2.cmd";
    private static readonly Dictionary<string, string> Labels = new(StringComparer.OrdinalIgnoreCase)
    {
        [RegularScript] = "Regular play · LARP v1.3.0-rc.1 · Series S",
        ["series-x-v1.3.0-rc.1.cmd"] = "LARP v1.3.0-rc.1 · Series X",
        [PreviousRegularScript] = "Previous release · LARP v1.2.6-rc.2 · Series S",
        ["series-s-v1.2.4.cmd"] = "Stable reference · LARP v1.2.4 · Series S",
        ["series-s.cmd"] = "Base install · Series S",
        ["series-x.cmd"] = "Base install · Series X",
        ["series-s-audio-gain.cmd"] = "Audio · Loudness equalization",
        ["series-s-fixed-audio-gain.cmd"] = "Audio · Fixed gain",
        ["series-s-bind-fast-sampling.cmd"] = "Performance · Descriptor binding",
        ["series-s-guards-owner-sampling.cmd"] = "Diagnostics · Memory-guards lock owner",
        ["series-s-heap-dedup-sampling.cmd"] = "Performance · Descriptor heap pass",
        ["series-s-hitch-sampling.cmd"] = "Diagnostics · Drive capture baseline",
        ["series-s-hitch-sampling-stick.cmd"] = "Diagnostics · Drive capture with stick camera",
        ["series-s-hitch-tracy.cmd"] = "Diagnostics · Texture submission waits",
        ["series-s-mip-trim-once-tracy.cmd"] = "Performance · Mip-store trim once per frame",
        ["series-s-custom.cmd"] = "Local fixes · Gameplay build",
    };

    public static IReadOnlyList<LocalBuild> Discover(string folder)
    {
        if (!Directory.Exists(folder))
            return [];

        return Directory.EnumerateFiles(folder)
            .Where(IsRunnerScript)
            .Select(path =>
            {
                var fileName = Path.GetFileName(path);
                var name = Labels.GetValueOrDefault(fileName) ?? Path.GetFileNameWithoutExtension(path);
                return new LocalBuild(path, name, RequiresAdministrator(path));
            })
            .OrderBy(build => Rank(build.FileName))
            .ThenBy(build => build.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static bool IsRunnerScript(string path)
    {
        var stem = Path.GetFileNameWithoutExtension(path);
        return Path.GetExtension(path).Equals(".cmd", StringComparison.OrdinalIgnoreCase)
            && new[] { "series-s", "series-x" }.Any(prefix =>
                stem.Equals(prefix, StringComparison.OrdinalIgnoreCase)
                || stem.StartsWith(prefix + "-", StringComparison.OrdinalIgnoreCase));
    }

    private static int Rank(string fileName)
    {
        if (fileName.Equals(RegularScript, StringComparison.OrdinalIgnoreCase))
            return 0;
        if (fileName.Equals(PreviousRegularScript, StringComparison.OrdinalIgnoreCase))
            return 1;
        if (fileName.Equals("series-s.cmd", StringComparison.OrdinalIgnoreCase))
            return 2;
        return 3;
    }

    private static bool RequiresAdministrator(string path) =>
        File.ReadLines(path).Any(line =>
            line.Contains("WindowsBuiltInRole]::Administrator", StringComparison.OrdinalIgnoreCase)
            || line.Contains("#requires -RunAsAdministrator", StringComparison.OrdinalIgnoreCase));
}
