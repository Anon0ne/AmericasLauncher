// SPDX-License-Identifier: GPL-2.0-only
using System.IO;
using System.Text.Json;
using AmericasLauncher.Models;

namespace AmericasLauncher.Services;

public static class Paths
{
    public static readonly string Root = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AmericasLauncher-LocalBuilds");

    public static string ConfigFile => Path.Combine(Root, "config.json");
}

public sealed class ConfigService
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public AppConfig Load()
    {
        try
        {
            if (File.Exists(Paths.ConfigFile))
                return JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(Paths.ConfigFile)) ?? new AppConfig();
        }
        catch (JsonException) { /* corrupt file: fall back to defaults */ }
        return new AppConfig();
    }

    /// <summary>Raised when config.json cannot be written. The settings stay in memory for this session.</summary>
    public event Action<Exception>? SaveFailed;

    public void Save(AppConfig config)
    {
        try
        {
            Directory.CreateDirectory(Paths.Root);
            File.WriteAllText(Paths.ConfigFile, JsonSerializer.Serialize(config, Options));
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            SaveFailed?.Invoke(ex);
        }
    }

    /// <summary>
    /// The runner list. It is read from Data\runners.json next to the exe; if that file is missing, unreadable or
    /// broken, the copy built into the exe is used and written back, so the launcher still starts (and repairs itself).
    /// </summary>
    public static List<RunnerProfile> LoadProfiles()
    {
        var dataDir = Path.Combine(AppContext.BaseDirectory, "Data");
        var path = Path.Combine(dataDir, "runners.json");
        try
        {
            var list = JsonSerializer.Deserialize<List<RunnerProfile>>(File.ReadAllText(path));
            if (list is { Count: > 0 }) return list;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }

        var embedded = ReadEmbeddedRunners();
        try
        {
            Directory.CreateDirectory(dataDir);
            File.WriteAllText(path, embedded);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        try
        {
            return JsonSerializer.Deserialize<List<RunnerProfile>>(embedded) ?? new();
        }
        catch (JsonException) { return new(); }
    }

    private static string ReadEmbeddedRunners()
    {
        using var stream = typeof(ConfigService).Assembly.GetManifestResourceStream("Data/runners.json");
        if (stream == null) return "[]";
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
