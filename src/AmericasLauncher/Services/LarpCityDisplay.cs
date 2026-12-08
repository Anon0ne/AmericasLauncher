// SPDX-License-Identifier: GPL-2.0-only
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Devices.Display;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dxgi;
using Windows.Win32.Graphics.Dxgi.Common;
using static Windows.Win32.Devices.Display.DISPLAYCONFIG_DEVICE_INFO_TYPE;

namespace AmericasLauncher.Services;

internal sealed record LarpCityDisplay(string Name, bool Active, bool? Supported, int? PeakNits, int? WhiteNits)
{
    // Match LarpCity hdr.rs: adapter 0, output 0. The launcher window may be on another monitor.
    public static LarpCityDisplay? Read()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 10240)) return null;
        IDXGIFactory1? factory = null;
        IDXGIAdapter1? adapter = null;
        IDXGIOutput? output = null;
        try
        {
            if (PInvoke.CreateDXGIFactory1(out factory).Failed || factory == null || factory.EnumAdapters1(0, out adapter).Failed ||
                adapter.EnumOutputs(0, out output).Failed || output is not IDXGIOutput6 hdr) return null;
            var desc = hdr.GetDesc1();
            var active = desc.ColorSpace == DXGI_COLOR_SPACE_TYPE.DXGI_COLOR_SPACE_RGB_FULL_G2084_NONE_P2020;
            var (name, supported, white) = TargetInfo(desc.DeviceName.ToString());
            var peak = desc.MaxLuminance;
            return new(name, active, supported, active && float.IsFinite(peak) && peak is > 0 and <= 10000
                ? (int)Math.Round(peak) : null, active ? white : null);
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
        finally
        {
            if (output != null) Marshal.ReleaseComObject(output);
            if (adapter != null) Marshal.ReleaseComObject(adapter);
            if (factory != null) Marshal.ReleaseComObject(factory);
        }
    }

    private static unsafe (string Name, bool? Supported, int? White) TargetInfo(string device)
    {
        const QUERY_DISPLAY_CONFIG_FLAGS flags = QUERY_DISPLAY_CONFIG_FLAGS.QDC_ONLY_ACTIVE_PATHS;
        if (PInvoke.GetDisplayConfigBufferSizes(flags, out var pathCount, out var modeCount) != 0) return (device, null, null);
        var paths = new DISPLAYCONFIG_PATH_INFO[pathCount];
        var modes = new DISPLAYCONFIG_MODE_INFO[modeCount];
        if (PInvoke.QueryDisplayConfig(flags, ref pathCount, paths, ref modeCount, modes) != 0) return (device, null, null);
        for (int i = 0; i < pathCount; i++)
        {
            var path = paths[i];
            var source = new DISPLAYCONFIG_SOURCE_DEVICE_NAME { header = Header<DISPLAYCONFIG_SOURCE_DEVICE_NAME>(
                DISPLAYCONFIG_DEVICE_INFO_GET_SOURCE_NAME, path.sourceInfo.adapterId, path.sourceInfo.id) };
            if (PInvoke.DisplayConfigGetDeviceInfo(ref source.header) != 0 ||
                !device.Equals(source.viewGdiDeviceName.ToString(), StringComparison.OrdinalIgnoreCase)) continue;
            var target = path.targetInfo;
            var name = new DISPLAYCONFIG_TARGET_DEVICE_NAME { header = Header<DISPLAYCONFIG_TARGET_DEVICE_NAME>(
                DISPLAYCONFIG_DEVICE_INFO_GET_TARGET_NAME, target.adapterId, target.id) };
            var color = new DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO_2 { header = Header<DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO_2>(
                DISPLAYCONFIG_DEVICE_INFO_GET_ADVANCED_COLOR_INFO_2, target.adapterId, target.id) };
            var white = new DISPLAYCONFIG_SDR_WHITE_LEVEL { header = Header<DISPLAYCONFIG_SDR_WHITE_LEVEL>(
                DISPLAYCONFIG_DEVICE_INFO_GET_SDR_WHITE_LEVEL, target.adapterId, target.id) };
            var label = PInvoke.DisplayConfigGetDeviceInfo(ref name.header) == 0 ? name.monitorFriendlyDeviceName.ToString() : "";
            bool? supported = PInvoke.DisplayConfigGetDeviceInfo(ref color.header) == 0 ? color.highDynamicRangeSupported : null;
            // Windows expresses reference white in thousandths of 80 nits.
            int? nits = PInvoke.DisplayConfigGetDeviceInfo(ref white.header) == 0 && white.SDRWhiteLevel > 0
                ? (int)Math.Round(white.SDRWhiteLevel * 0.08) : null;
            return (label.Length > 0 ? label : device, supported, nits);
        }
        return (device, null, null);
    }

    private static unsafe DISPLAYCONFIG_DEVICE_INFO_HEADER Header<T>(DISPLAYCONFIG_DEVICE_INFO_TYPE type, LUID adapter, uint id)
        where T : unmanaged => new() { type = type, size = (uint)sizeof(T), adapterId = adapter, id = id };
}
