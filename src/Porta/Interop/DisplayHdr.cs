using System.Runtime.InteropServices;

namespace Porta.Interop;

/// <summary>A screen that can show HDR, and whether HDR is on for it now.</summary>
/// <param name="NewApi">Windows 11 24H2's HDR calls answered; otherwise the older "advanced colour" ones are used.</param>
public sealed record HdrDisplay(string Name, uint AdapterLow, int AdapterHigh, uint TargetId, bool IsOn, bool NewApi);

/// <summary>
/// Turns HDR on or off per screen through Windows' documented display configuration API (DisplayConfigGetDeviceInfo
/// and DisplayConfigSetDeviceInfo), the same switch as Settings > System > Display > HDR. Porta itself never draws in HDR.
/// </summary>
public static class DisplayHdr
{
    // DISPLAYCONFIG_DEVICE_INFO_TYPE
    private const uint GetTargetName = 2, GetAdvancedColorInfo = 9, SetAdvancedColorState = 10,
                       GetAdvancedColorInfo2 = 15, SetHdrState = 16;
    private const uint QdcOnlyActivePaths = 2;
    private const int PathInfoSize = 72, ModeInfoSize = 64;

    [StructLayout(LayoutKind.Sequential)]
    private struct Header { public uint Type, Size, AdapterLow; public int AdapterHigh; public uint Id; }

    [StructLayout(LayoutKind.Sequential)]
    private struct ColorInfo { public Header Header; public uint Value, ColorEncoding, BitsPerColorChannel; }

    [StructLayout(LayoutKind.Sequential)]
    private struct ColorInfo2 { public Header Header; public uint Value, ColorEncoding, BitsPerColorChannel, ActiveColorMode; }

    [StructLayout(LayoutKind.Sequential)]
    private struct SetState { public Header Header; public uint Value; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct TargetName
    {
        public Header Header;
        public uint Flags, OutputTechnology;
        public ushort EdidManufactureId, EdidProductCodeId;
        public uint ConnectorInstance;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string FriendlyName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DevicePath;
    }

    [DllImport("user32.dll")] private static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
    [DllImport("user32.dll")] private static extern int QueryDisplayConfig(uint flags, ref uint paths, byte[] pathInfo, ref uint modes, byte[] modeInfo, IntPtr topology);
    [DllImport("user32.dll")] private static extern int DisplayConfigGetDeviceInfo(ref ColorInfo info);
    [DllImport("user32.dll")] private static extern int DisplayConfigGetDeviceInfo(ref ColorInfo2 info);
    [DllImport("user32.dll")] private static extern int DisplayConfigGetDeviceInfo(ref TargetName info);
    [DllImport("user32.dll")] private static extern int DisplayConfigSetDeviceInfo(ref SetState info);

    /// <summary>Reads the 24H2 answer: bit 4 "HDR supported", bit 5 "HDR turned on by the user".</summary>
    public static (bool Supported, bool On) FromColorInfo2(uint value) => ((value & 0x10) != 0, (value & 0x20) != 0);

    /// <summary>Reads the older answer: bit 0 "advanced colour supported", bit 1 "enabled", bit 2 "wide colour forced" (not HDR).</summary>
    public static (bool Supported, bool On) FromColorInfo(uint value) => ((value & 0x1) != 0 && (value & 0x4) == 0, (value & 0x2) != 0);

    /// <summary>The active screens that can show HDR. Empty on any failure; never changes anything.</summary>
    public static List<HdrDisplay> List()
    {
        var found = new List<HdrDisplay>();
        try
        {
            if (GetDisplayConfigBufferSizes(QdcOnlyActivePaths, out var pathCount, out var modeCount) != 0) return found;
            var paths = new byte[pathCount * PathInfoSize];
            var modes = new byte[modeCount * ModeInfoSize];
            if (QueryDisplayConfig(QdcOnlyActivePaths, ref pathCount, paths, ref modeCount, modes, IntPtr.Zero) != 0) return found;

            for (int i = 0; i < pathCount; i++)
            {
                int at = i * PathInfoSize + 20; // targetInfo: adapter LUID, then target id
                var low = BitConverter.ToUInt32(paths, at);
                var high = BitConverter.ToInt32(paths, at + 4);
                var id = BitConverter.ToUInt32(paths, at + 8);
                if (found.Any(d => d.AdapterLow == low && d.AdapterHigh == high && d.TargetId == id)) continue; // a cloned screen

                bool newApi, supported, on;
                var info2 = new ColorInfo2 { Header = Head(GetAdvancedColorInfo2, Marshal.SizeOf<ColorInfo2>(), low, high, id) };
                if (DisplayConfigGetDeviceInfo(ref info2) == 0)
                {
                    newApi = true;
                    (supported, on) = FromColorInfo2(info2.Value);
                }
                else
                {
                    var info = new ColorInfo { Header = Head(GetAdvancedColorInfo, Marshal.SizeOf<ColorInfo>(), low, high, id) };
                    if (DisplayConfigGetDeviceInfo(ref info) != 0) continue;
                    newApi = false;
                    (supported, on) = FromColorInfo(info.Value);
                }
                if (!supported) continue;

                var name = new TargetName { Header = Head(GetTargetName, Marshal.SizeOf<TargetName>(), low, high, id) };
                var label = DisplayConfigGetDeviceInfo(ref name) == 0 && !string.IsNullOrWhiteSpace(name.FriendlyName)
                    ? name.FriendlyName : $"Display {found.Count + 1}";
                found.Add(new HdrDisplay(label, low, high, id, on, newApi));
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or MarshalDirectiveException)
        {
            Porta.Services.Log.Write("HDR: couldn't read the screens: " + ex.Message);
        }
        return found;
    }

    /// <summary>Turns HDR on or off for one screen. Returns Windows' error code (0 = done).</summary>
    public static int Set(HdrDisplay display, bool on)
    {
        var state = new SetState
        {
            Header = Head(display.NewApi ? SetHdrState : SetAdvancedColorState, Marshal.SizeOf<SetState>(),
                          display.AdapterLow, display.AdapterHigh, display.TargetId),
            Value = on ? 1u : 0u,
        };
        return DisplayConfigSetDeviceInfo(ref state);
    }

    private static Header Head(uint type, int size, uint low, int high, uint id) =>
        new() { Type = type, Size = (uint)size, AdapterLow = low, AdapterHigh = high, Id = id };
}
