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
Check(LarpCitySettings.ControlSwitchValue("invert_y", "true") == "1", "Read legacy switch aliases");
Check(LarpCitySettings.ControlSwitchValue("vehicle_auto_center", "delay") == "auto", "Keep the third camera mode");
Check(LarpCitySettings.IsControlSwitch("wheel_invert") && !LarpCitySettings.IsControlSwitch("sensitivity"), "Distinguish switches from numbers");
Check(!LarpCitySettings.HasBindingExample("1") && LarpCitySettings.HasBindingExample("Q, MOUSE3"), "Identify binding suggestions without guessing numeric settings");
Console.WriteLine("CNF settings checks passed.");
