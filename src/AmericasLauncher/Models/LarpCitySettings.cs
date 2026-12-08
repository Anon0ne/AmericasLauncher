// SPDX-License-Identifier: GPL-2.0-only
namespace AmericasLauncher.Models;

// F10 stores these in menu_style.ini. Unlike the title's settings.ini, that file has no choice annotations.
internal static class LarpCitySettings
{
    internal static CnfSetting Choice(string key, string label, string hint, params string[] values) =>
        new(key, label, hint, values.Select(v => (v, DisplayValue(key, v))).ToArray());

    private static string DisplayValue(string key, string value) => (key, value) switch
    {
        ("perf_overlay", "mini") => "Small",
        ("perf_overlay", "1") => "Full",
        ("controls", "mnk") => "Mouse and keyboard",
        ("controls", "pad") => "Controller",
        ("fg_backend", "ngx") => "LarpCity (NGX)",
        ("fg_backend", "streamline") => "NVIDIA Streamline",
        ("stretch" or "ds_haptics" or "mfg_unlocker" or "advisor" or "panel_small_detail" or "perf_overlay", "0") => "Off",
        ("stretch" or "ds_haptics" or "mfg_unlocker" or "advisor" or "panel_small_detail", "1") => "On",
        (_, "auto") => "Auto",
        _ => value
    };

    internal static bool IsControlSwitch(string key) => key is "invert_y" or "wheel_invert" or "keyboard_driving"
        or "vehicle_auto_center" or "flight_mouse" or "lmb_melee" or "enabled";

    // Do not infer a switch or a key binding from an unknown setting whose example happens to be 0 or 1.
    internal static bool HasBindingExample(string value) => value.Split(',', StringSplitOptions.TrimEntries).All(token =>
        token.Length == 1 && char.IsAsciiLetter(token[0]) || token.ToUpperInvariant() is
        "UP" or "DOWN" or "LEFT" or "RIGHT" or "NONE" or "SPACE" or "SHIFT" or "CTRL" or "ALT" or "TAB"
        or "CAPSLOCK" or "BACKSPACE" or "ENTER" or "ESC" or "MOUSE1" or "MOUSE2" or "MOUSE3" or "MOUSE4" or "MOUSE5");

    internal static string ControlSwitchValue(string key, string? stored) => stored?.ToLowerInvariant() switch
    {
        null or "" => "",
        "on" or "true" or "1" => "1",
        "off" or "false" or "0" => "0",
        "pc" or "delay" or "auto" when key == "vehicle_auto_center" => "auto",
        "yes" when key == "vehicle_auto_center" => "1",
        "no" when key == "vehicle_auto_center" => "0",
        _ => stored!
    };

    internal static (float Min, float Max, string[] Presets)? ControlNumbers(string key) => key switch
    {
        "sensitivity" or "mouse_sensitivity" => (0.01f, float.MaxValue, ["0.25", "0.5", "0.75", "1", "1.25", "1.5", "2", "3"]),
        "ads_sensitivity" => (0.1f, 2f, ["0.1", "0.5", "1", "1.5", "2"]),
        "walk_scale" => (0.1f, 0.95f, ["0.1", "0.25", "0.4", "0.5", "0.75", "0.95"]),
        "stick_drag_range" => (50, 5000, ["50", "200", "400", "800", "1600", "5000"]),
        _ => null
    };

    internal static readonly CnfSetting[] Menu =
    [
        Choice("style", "Menu style", "Appearance of the F10 menu.", "classic", "new"),
        Choice("see", "Menu background transparency (%)", "Amount of the game visible behind the new menu.", "20", "0", "10", "30", "40", "50", "60", "70", "80"),
        Choice("text", "Menu text size", "Text and button size in the new menu.", "small", "medium", "large", "xlarge"),
        Choice("display_mode", "Display mode", "Window mode at startup.", "windowed", "borderless"),
        Choice("stretch", "Stretch to fill", "Stretch the picture to fill the window.", "0", "1"),
        Choice("controls", "Input mode", "Automatic, mouse and keyboard, or gamepad.", "auto", "mnk", "pad"),
        Choice("ds_trigger_strength", "Adaptive trigger strength", "Force applied by DualSense adaptive triggers.", "strong", "medium", "weak", "off"),
        Choice("ds_lightbar", "Controller lightbar", "Follow the game or use a fixed lightbar color.", "dynamic", "off", "blue", "red", "amber", "magenta", "white"),
        Choice("ds_haptics", "DualSense USB haptics", "Send haptic audio to the USB controller.", "auto", "1", "0"),
        Choice("haptics_gain", "Haptics gain (dB)", "Gain applied to the controller haptics.", "8", "0", "4", "6", "10", "12", "14"),
        Choice("fg_backend", "Frame generation backend", "Backend for NVIDIA frame generation.", "ngx", "streamline"),
        Choice("mfg_unlocker", "MFG Unlocker", "Enable the installed multi-frame generation unlocker.", "0", "1"),
        Choice("advisor", "Startup advisor", "Check memory speed and shader heap at startup.", "1", "0"),
        Choice("perf_overlay", "Performance overlay at startup", "Start with no panel, a small panel, or the full panel.", "0", "mini", "1"),
        Choice("panel_scale", "Panel scale (%)", "Size of the performance panel.", "100", "50", "60", "70", "80", "90", "110", "120", "130", "140", "150"),
        Choice("panel_corner", "Panel corner", "Position of the performance panel.", "top-left", "top-right", "bottom-left", "bottom-right"),
        Choice("panel_opacity", "Panel opacity (%)", "Opacity of the panel background.", "50", "0", "25", "75", "100"),
        Choice("panel_color", "Panel color", "Color of the panel background.", "black", "plum", "graphite", "navy", "petrol", "forest", "wine", "violet", "brown", "midnight"),
        Choice("panel_small_detail", "Small panel details", "Show the detail line in the small panel.", "1", "0")
    ];
}
