// SPDX-License-Identifier: GPL-2.0-only
using System.IO;

namespace AmericasLauncher.Services;

public sealed record LocalBuild(string ScriptPath, string Name, bool RequiresAdministrator)
{
    public string FileName => Path.GetFileName(ScriptPath);
}

public static class LocalBuildCatalog
{
    public static IReadOnlyList<LocalBuild> Discover(string folder)
    {
        if (!Directory.Exists(folder))
            return [];

        return Directory.EnumerateFiles(folder)
            .Where(IsRunnerScript)
            .Select(path => new LocalBuild(path, Path.GetFileNameWithoutExtension(path), RequiresAdministrator(path)))
            .OrderBy(build => build.Name, StringComparer.OrdinalIgnoreCase)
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

    private static bool RequiresAdministrator(string path) =>
        File.ReadLines(path).Any(line =>
            line.Contains("WindowsBuiltInRole]::Administrator", StringComparison.OrdinalIgnoreCase)
            || line.Contains("#requires -RunAsAdministrator", StringComparison.OrdinalIgnoreCase));
}
