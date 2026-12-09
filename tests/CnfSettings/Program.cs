// SPDX-License-Identifier: GPL-2.0-only
using System.Text;
using AmericasLauncher.Models;
using AmericasLauncher.Services;

static void Check(bool ok, string description)
{
    if (!ok) throw new InvalidOperationException(description);
}

const string fixture = """
    [picture]
    ; Future setting. A version the launcher has never shipped.
    ; Values: default, -1.5, +0.25, ultra quality, 6x. Takes effect at once.
    future = +0.25 ; my choice
    [untested]
    ; Detail level. A consecutive range.
    ; Values: default, -2 to 4. Takes effect at once.
    future = 1
    future = 2 # last wins
    [layer]
    ; Residency. Keep pipelines.
    ; Values: default (off), off, on. Takes effect at the next start.
    residency = default
    """;

var rows = CnfIni.Rows(fixture).ToList();
Check(rows.Count == 4, "Only assignments become rows");
var setting = rows[0].Setting!;
Check(setting.Label == "Future setting" && setting.Values.Select(c => c.Value).SequenceEqual(["default", "-1.5", "+0.25", "ultra quality", "6x"]), "Preserve tokens from a future release");
Check(rows[1].Setting!.Values.Select(c => c.Value).SequenceEqual(["default", "-2", "-1", "0", "1", "2", "3", "4"]), "Expand numeric ranges");
Check(rows[3].Setting!.Values[0] == ("default", "default (off)"), "Store the underlying default token");

var path = Path.GetTempFileName();
try
{
    var before = fixture.ReplaceLineEndings("\r\n");
    File.WriteAllText(path, before, Encoding.Unicode);
    CnfIni.Save(path, "untested", "future", "4", "2");
    Check(File.ReadAllText(path) == before.Replace("2 # last wins", "4 # last wins"), "Preserve unrelated text and update the effective duplicate");
    Check(File.ReadAllBytes(path).Take(2).SequenceEqual(Encoding.Unicode.GetPreamble()), "Preserve UTF-16 BOM");
    try { CnfIni.Save(path, "untested", "future", "3", "2"); throw new Exception("Accepted a stale edit"); } catch (IOException) { }
    CnfIni.Save(path, "picture", "added", "1", null);
    Check(CnfIni.Rows(File.ReadAllText(path)).Single(r => r.Key == "added").Section == "picture", "Insert into the intended section");
    File.Delete(path);
    CnfIni.Save(path, "", "style", "new", null);
    Check(File.ReadAllText(path) == "style = new\n", "Menu preferences use a headerless INI");
    try { CnfIni.Save(path, "", "style", "new\nx=y", "new"); throw new Exception("Accepted a multiline value"); } catch (ArgumentException) { }
    File.Delete(path);
    CnfIni.Save(path, "", "frame_rate", "40", null, StringComparison.OrdinalIgnoreCase);
    File.AppendAllText(path, "STREAM_BUDGET = 3000 ; manual override\n");
    try { CnfIni.Save(path, "", "stream_budget", "4000", null, StringComparison.OrdinalIgnoreCase); throw new Exception("Overwrote a newly added package option"); } catch (IOException) { }
    CnfIni.Save(path, "", "stream_budget", "4000", "3000", StringComparison.OrdinalIgnoreCase);
    Check(File.ReadAllText(path) == "frame_rate = 40\nSTREAM_BUDGET = 4000 ; manual override\n", "Create a missing package INI and preserve existing key spelling and comments");
}
finally { File.Delete(path); }

Check(new LarpCityHdr().Environment().Count == 0, "Defaults inherit the package environment");
var env = new LarpCityHdr(true, 1000, 180).Environment();
Check(env.Count == 3 && env["DARNER_HDR"] == "1" && env["DARNER_HDR_MAX_NITS"] == "1000" && env["DARNER_HDR_PAPER_WHITE"] == "180",
    "Pass all three HDR settings through the package's LARP_* cleanup");
Check(new LarpCityHdr(false, -1, 501).Environment().Count == 0, "Ignore invalid stored luminance values");
var autoHdr = new LarpCityHdr(Enable: true);
Check(autoHdr.Environment(false, 200).Count == 0, "SDR suppresses saved HDR overrides");
Check(autoHdr.Environment(true, 203)["DARNER_HDR_PAPER_WHITE"] == "203", "Follow Windows paper white");
Check(autoHdr.Environment(true, 550)["DARNER_HDR_PAPER_WHITE"] == "500", "Respect the runner's paper-white limit");
Check(autoHdr.Environment(true, null).Count == 1, "Missing luminance leaves the runner default");
Check(new LarpCityHdr(true, null, 180).Environment(true, 203)["DARNER_HDR_PAPER_WHITE"] == "180", "Explicit white overrides Windows");
Check(autoHdr.Environment(true, 240, 600)["DARNER_HDR_MAX_NITS"] == "600", "Pass the selected monitor peak to the runner");
var legacyMonitor = System.Text.Json.JsonSerializer.Deserialize<LarpCityHdr>("""{"Enable":true,"MonitorId":"display-2"}""")!;
Check(legacyMonitor is { Enable: true, MonitorId: "display-2", MonitorName: null }, "Read a saved monitor from older launcher configs");
var namedMonitor = legacyMonitor with { MonitorName = "Dell" };
Check(System.Text.Json.JsonSerializer.Deserialize<LarpCityHdr>(System.Text.Json.JsonSerializer.Serialize(namedMonitor)) == namedMonitor,
    "Preserve the saved display name for a disconnected monitor");
Check(LarpCitySettings.ControlSwitchValue("invert_y", "true") == "1", "Read legacy switch aliases");
Check(LarpCitySettings.ControlSwitchValue("vehicle_auto_center", "delay") == "auto", "Keep the third camera mode");
Check(LarpCitySettings.IsControlSwitch("wheel_invert") && !LarpCitySettings.IsControlSwitch("sensitivity"), "Distinguish switches from numbers");
Check(!LarpCitySettings.HasBindingExample("1") && LarpCitySettings.HasBindingExample("Q, MOUSE3"), "Identify binding suggestions without guessing numeric settings");
var shared = LarpCityShaderHeap.Parse("larp.exe: profile \"My games\", shader heap 1536 MiB (0x60000000)");
Check(shared is { Profile: "My games", SizeMiB: 1536 } && shared.ApplyScope.Contains("My games") && shared.ApplyScope.Contains("Larp (shader heap)"),
    "Disclose both affected profiles and preserve a custom size");
var unassigned = LarpCityShaderHeap.Parse("larp.exe: in no profile, shader heap not set (the driver's 512 MiB)");
Check(unassigned is { Profile: null, SizeMiB: null } && unassigned.ApplyScope.Contains("assigns larp.exe"), "Show the target profile before the first assignment");
var dedicated = LarpCityShaderHeap.Parse("larp.exe: profile \"Larp (shader heap)\", shader heap not set (the driver's 512 MiB)");
Check(dedicated is { Profile: "Larp (shader heap)", SizeMiB: null } && dedicated.ApplyScope.Contains("every application"), "Existing profile can inherit the driver default");
Check(LarpCityShaderHeap.Parse("larp.exe: unknown target, shader heap 1024 MiB (0x40000000)") == null, "Require a recognized profile target before enabling Apply");
Check(LarpCityBindings.Actions.Length == 45, "Include 40 F10 actions and five additional INI bindings");
var throttle = LarpCityBindings.Actions.Single(a => a.Key == "flight_throttle_up");
var jump = LarpCityBindings.Actions.Single(a => a.Key == "sprint");
var dpadUp = LarpCityBindings.Actions.Single(a => a.Key == "dpad_up");
Check(LarpCityBindings.SupportsAlternatives(dpadUp.Key) && !LarpCityBindings.SupportsAlternatives("handbrake"), "Offer alternatives for actions that read a list");
Check(LarpCityBindings.AddAlternative("UP", "T") == "UP, T" && LarpCityBindings.AddAlternative("UP, T", "MOUSE5") == "UP, T, MOUSE5", "Append independent keyboard and mouse bindings");
Check(LarpCityBindings.AddAlternative("ARROW_UP, T", "UP") == "ARROW_UP, T" && LarpCityBindings.AddAlternative("0x54", "T") == "0x54", "Recognize aliases for an already-bound key");
Check(LarpCityBindings.AddAlternative("unbound", "UP") == "UP" && LarpCityBindings.AddAlternative("", "T") == "T", "Add the first key to an unbound action");
Check(LarpCityBindings.Equivalent(" arrow_up, 0x54 ", "UP, T") && !LarpCityBindings.Equivalent("UP, F2", "UP, T"),
    "Enable binding saves for changed keys and ignore equivalent spellings");
Check(jump.Label == "Jump / Confirm (A)", "Display the action for the Xbox button");
foreach (var keys in new[] { "0", "F12, RCTRL", "NUM+, Mouse4", "0xE2", "LBRACKET", "none" }) LarpCityBindings.Validate(keys);
try { LarpCityBindings.Validate("W, NOTAKEY"); throw new Exception("Accepted an unknown key"); } catch (ArgumentException) { }
for (int vk = 1; vk <= 255; vk++) LarpCityBindings.Validate(LarpCityBindings.Token(vk));
var runner = Directory.CreateTempSubdirectory();
try
{
    var manifest = Path.Combine(runner.FullName, "BUILD.txt");
    Check(!LarpCityBindings.HasUpdatedFlightBindings(runner.FullName), "A missing build header keeps legacy flight controls");
    foreach (var (header, updatedFlight) in new[] {
        ("LARP v1.2.3 (FULL - Windows NVIDIA (main))", false),
        ("LarpCity v1.2.6-rc.2 - Windows NVIDIA (UPDATE)", false),
        ("LarpCity v1.3.0-rc.1 - Windows NVIDIA (FULL)", true),
        ("LarpCity v1.3.0-amd - Windows AMD (UPDATE)", true),
        ("LarpCity v1.3.0-linux - Linux/Proton (FULL)", true),
        ("LarpCity v1.10.0 - Windows NVIDIA (FULL)", true),
        ("unversioned build\nLarpCity v1.3.0 - Windows NVIDIA", false) })
    {
        File.WriteAllText(manifest, header + "\nPrevious release: v9.0.0");
        Check(LarpCityBindings.HasUpdatedFlightBindings(runner.FullName) == updatedFlight, $"Read flight preset version from {header}");
    }
}
finally { runner.Delete(recursive: true); }

var controls = Path.GetTempFileName();
try
{
    LarpCityBindings ReadBindings(bool updatedFlight = false) => new(CnfIni.Rows(File.ReadAllText(controls)), updatedFlight);
    foreach (var (layout, expected) in new[] { ("", "classic"), ("sprint = SHIFT", "modern"), ("sprint = F9", "custom") })
    {
        File.WriteAllText(controls, $"profile = old-name\n{layout}\n");
        Check(ReadBindings().Profile == expected, $"Infer {expected} for an unrecognized profile name");
    }
    File.WriteAllText(controls, "; keep comments\r\nprofile = old-name\r\nsensitivity = 1.75\r\n");
    var initial = ReadBindings();
    var original = File.ReadAllBytes(controls);
    static void GameRunning() => throw new IOException("Runner is active");
    try { initial.Save(controls, "custom", jump, "Mouse5", GameRunning); throw new Exception("Saved a binding while blocked"); }
    catch (IOException ex) when (ex.Message == "Runner is active") { }
    try { CnfIni.Save(controls, "", "sensitivity", "2", "1.75", beforeReplace: GameRunning); throw new Exception("Saved a control while blocked"); }
    catch (IOException ex) when (ex.Message == "Runner is active") { }
    Check(File.ReadAllBytes(controls).SequenceEqual(original), "A blocked edit preserves the complete controls file");
    initial.Save(controls, "custom", dpadUp, "ARROW_UP, T");
    Check(ReadBindings().Profile == "classic", "An unchanged binding preserves the preset");
    Check(initial.Profile == "classic" && initial.Value(throttle) == "NUMADD", "Fill inherited Classic aircraft bindings");
    initial.Save(controls, "custom", jump, "Mouse5");
    var custom = ReadBindings();
    Check(custom.Profile == "custom" && custom.Value(jump) == "Mouse5" && custom.Value(throttle) == "NUMADD", "A rebind keeps the rest of the Classic layout");
    Check(initial.KeyboardDriving == null && custom.KeyboardDriving == "1", "Keep the inherited driving preference on the first rebind");
    try { initial.Save(controls, "modern"); throw new Exception("Overwrote concurrent edits"); } catch (IOException) { }
    File.AppendAllText(controls, "A = F2 ; an alias\r\n");
    Check(ReadBindings().Value(jump) == "F2", "Pad aliases take precedence like the runner");
    ReadBindings().Save(controls, "modern");
    var modern = ReadBindings();
    Check(modern.Profile == "modern" && modern.Value(jump) == "Shift" && modern.Value(throttle) == "none", "Modern resets overrides and aliases");
    var alternative = LarpCityBindings.AddAlternative(modern.Value(dpadUp).ToUpperInvariant(), "T");
    modern.Save(controls, "custom", dpadUp, alternative);
    var multi = ReadBindings();
    Check(multi.Profile == "custom" && multi.Value(dpadUp) == "UP, T" && multi.Value(jump) == modern.Value(jump), "Saving alternatives switches profile and keeps the other bindings");
    multi.Save(controls, "classic");
    Check(ReadBindings().Profile == "classic" && ReadBindings().Value(jump) == "SPACE", "Classic restores the mapped keys");
    var preserved = File.ReadAllText(controls);
    Check(preserved.Contains("sensitivity = 1.75") && preserved.Contains("; keep comments") && preserved.Contains("; an alias"), "Profiles preserve unrelated options and comments");
    var menu = LarpCityBindings.Actions.Single(a => a.Key == "menu");
    var view = LarpCityBindings.Actions.Single(a => a.Key == "view");
    File.WriteAllText(controls, "profile = custom\nmenu = ESC\nstart = F1\nview = V\nback = F2\nselect = F3\n");
    var conflicts = ReadBindings();
    Check(conflicts.Value(menu) == "ESC" && conflicts.Value(view) == "V", "Menu and View prefer canonical keys");
    conflicts.Save(controls, "custom", menu, "F1");
    ReadBindings().Save(controls, "custom", view, "F2");
    Check(ReadBindings().Value(menu) == "F1" && ReadBindings().Value(view) == "F2"
        && CnfIni.Rows(File.ReadAllText(controls)).All(r => r.Key is not ("start" or "back" or "select")), "Rebind to a shadowed alias and remove competing aliases");
    File.WriteAllText(controls, "profile = custom\nstart = F1\nselect = F3\nback = F2\n");
    Check(ReadBindings().Value(menu) == "F1" && ReadBindings().Value(view) == "F2", "Read alias-only bindings in runner order");

    File.WriteAllText(controls, "profile = classic\n");
    ReadBindings().Save(controls, "classic");
    var legacyPreset = File.ReadAllText(controls);
    var upgraded = ReadBindings(true);
    Check(upgraded.Profile == "classic" && upgraded.Value(throttle) == "W, NUMADD", "1.3 recognizes and upgrades a complete older Classic preset");
    upgraded.Save(controls, "custom", dpadUp, "F2");
    var rebound = ReadBindings(true);
    var expectedFlight = new[] { "W, NUMADD", "S, NUMSUBTRACT", "A, NUM7", "D, NUM9", "NUM8, I", "NUM5, K", "NUM4, J", "NUM6, L", "SPACE, NUM0", "G" };
    var flight = LarpCityBindings.Actions.Where(a => a.Key.StartsWith("flight_")).ToArray();
    Check(rebound.Profile == "custom" && flight.Select(rebound.Value).SequenceEqual(expectedFlight), "Rebinding the D-pad preserves all 1.3 Classic flight keys");
    rebound.Save(controls, "classic");
    Check(ReadBindings(true).Profile == "classic" && ReadBindings().Profile == "custom", "Only the 1.3 runner recognizes the new stock layout");
    File.WriteAllText(controls, legacyPreset.Replace("flight_throttle_up = NUMADD", "flightthrottleup = F7"));
    var edited = ReadBindings(true);
    Check(edited.Profile == "custom" && edited.Value(throttle) == "F7", "An edited flight alias survives the runner upgrade");
    File.WriteAllText(controls, legacyPreset.Replace("profile = classic", "profile = custom"));
    Check(ReadBindings(true).Profile == "custom" && ReadBindings(true).Value(throttle) == "NUMADD", "An explicitly custom legacy layout keeps its flight keys");
    File.WriteAllText(controls, "console = series-s\nstream_budget = 2000\nstream_budget = 3000\n");
    LarpCitySettings.SelectLaunchConsole(controls, false);
    Check(File.ReadAllText(controls).StartsWith("console = series-x"), "Series X overrides a saved Series S preference");
    LarpCitySettings.SelectLaunchConsole(controls, true);
    CnfIni.Update(controls, text => CnfIni.ReplaceFlatValues(text, new(StringComparer.Ordinal) { ["stream_budget"] = null }));
    Check(File.ReadAllText(controls) == "console = series-s\n", "Clear all F10 budget entries without touching the saved console");
}
finally { File.Delete(controls); }
var launcherDir = Directory.CreateTempSubdirectory("americas-local-builds-");
var launcherFixtures = new Dictionary<string, string>
{
    ["series-s.cmd"] = "@echo off",
    ["series-s-v1.2.6-rc.2.cmd"] = "@echo off",
    ["series-s-v1.3.0-rc.1.cmd"] = "@echo off",
    ["series-s-guards-owner-sampling.cmd"] = "WindowsBuiltInRole]::Administrator",
    ["series-x-a-new-test.CMD"] = "@echo off",
    ["series-something.cmd"] = "@echo off",
    ["series-x-helper.ps1"] = "exit",
    ["configure.cmd"] = "@echo off",
};
try
{
    foreach (var entry in launcherFixtures)
        File.WriteAllText(Path.Combine(launcherDir.FullName, entry.Key), entry.Value);
    var builds = LocalBuildCatalog.Discover(launcherDir.FullName);
    Check(builds.Count == 5 && builds[0].FileName == "series-s-v1.3.0-rc.1.cmd", "Stock 1.3.0 is the default above older builds");
    File.Delete(Path.Combine(launcherDir.FullName, "series-s-v1.3.0-rc.1.cmd"));
    Check(LocalBuildCatalog.Discover(launcherDir.FullName)[0].FileName == "series-s-v1.2.6-rc.2.cmd",
        "The previous release is the default where 1.3.0 is absent");
    Check(builds.Single(build => build.RequiresAdministrator).FileName == "series-s-guards-owner-sampling.cmd",
        "Treat only the wrapper with an administrator guard as elevated");
    Check(builds.Any(build => build.FileName == "series-x-a-new-test.CMD"), "Discover future tests without changes to the catalog");
    Check(LocalBuildCatalog.Discover(Path.Combine(launcherDir.FullName, "missing")).Count == 0, "Missing install folders yield an empty list");
}
finally
{
    foreach (var fileName in launcherFixtures.Keys)
        File.Delete(Path.Combine(launcherDir.FullName, fileName));
    launcherDir.Delete();
}
var saveFixture = Directory.CreateTempSubdirectory("americas-save-backup-");
try
{
    var source = Path.Combine(saveFixture.FullName, "runner", "data");
    var save = Path.Combine(source, "title", "saves", "slot");
    var storage = Path.Combine(source, "title", "storage");
    Directory.CreateDirectory(save);
    Directory.CreateDirectory(storage);
    File.WriteAllText(Path.Combine(save, "save.dat"), "save");
    File.WriteAllText(Path.Combine(storage, "progress.dat"), "progress");
    var roots = new Dictionary<string, string> { ["LarpCity"] = source };
    var output = Path.Combine(saveFixture.FullName, "backup.zip");
    Check(SaveGameBackup.Create(roots, output) == 2, "Back up save slots and companion storage");
    using (var archive = System.IO.Compression.ZipFile.OpenRead(output))
    {
        var entry = archive.GetEntry("LarpCity/title/saves/slot/save.dat");
        Check(entry != null && archive.GetEntry("LarpCity/title/storage/progress.dat") != null, "Preserve ports, titles and subdirectories");
        using var reader = new StreamReader(entry!.Open());
        Check(reader.ReadToEnd() == "save", "Preserve save contents");
    }
    try
    {
        SaveGameBackup.Create(roots, Path.Combine(save, "unsafe.zip"));
        throw new Exception("Backup accepted its own source as a destination");
    }
    catch (IOException) { }
    try
    {
        SaveGameBackup.Create(new Dictionary<string, string>(), Path.Combine(saveFixture.FullName, "empty.zip"));
        throw new Exception("An empty backup should not succeed");
    }
    catch (InvalidDataException) { }
    Check(Directory.GetFiles(saveFixture.FullName).SequenceEqual(new[] { output }), "Only publish complete backup ZIPs");
}
finally
{
    saveFixture.Delete(recursive: true);
}
Console.WriteLine("CNF settings, local build and saved-game backup checks passed.");
