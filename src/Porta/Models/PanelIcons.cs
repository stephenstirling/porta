namespace Porta.Models;

/// <summary>
/// One filled shape of a coloured icon, in a 20 x 20 box, with its colour in dark and in light mode (0xRRGGBB).
/// <paramref name="On"/> is the part it is drawn on; a part without one belongs to the icon's outline and has to stand
/// out from the panel itself. <paramref name="Edge"/> is a thin darker outline in light mode, for a colour too bright to
/// stand out there; then the outline does.
/// </summary>
public sealed record PanelIconPart(string Data, int Dark, int Light, int? On = null, int? Edge = null);

/// <summary>A coloured icon: its parts from back to front.</summary>
public sealed record PanelIcon(params PanelIconPart[] Parts);

/// <summary>
/// "Colored icons": Porta's own drawings for the right panel. Filled shapes, one main colour and a second shade each, slightly
/// muted so the orange, red and green badges stay the strongest colours. The drawings are 16 to 18 px across, like the
/// plain icons, on whole pixels; the 20 px box reaches 1 px past the 18 px the icon takes up in its row, so the text stays
/// where it is. Preview: design/ColorPanelIcons.preview.html.
/// </summary>
public static class PanelIcons
{
    /// <summary>The box the shapes are drawn in, and the room an icon takes up in its row.</summary>
    public const double Box = 20, Slot = 18;

    /// <summary>Every outline part keeps this contrast with the panel (3:1, with a little to spare for rounding).</summary>
    public const double TargetContrast = 3.05;

    /// <summary>How thick a part's <see cref="PanelIconPart.Edge"/> is, in the 20 px box.</summary>
    public const double EdgeWidth = 1;

    /// <summary>A part drawn on another one needs at least this to show; otherwise it swaps between pale and dark.</summary>
    private const double DetailContrast = 1.6;

    public static readonly PanelIcon Documents = new(
        new("F1 M4.5,1 H12 V6 H17 V17.5 A1.5,1.5 0 0 1 15.5,19 H4.5 A1.5,1.5 0 0 1 3,17.5 V2.5 A1.5,1.5 0 0 1 4.5,1 Z", 0x6FA3E0, 0x3F74B8),
        new("F1 M12,1 L17,6 H12 Z", 0xB7D2F3, 0x28528A),
        new("F1 M6.7,8 H13.3 A0.7,0.7 0 0 1 14,8.7 V8.8 A0.7,0.7 0 0 1 13.3,9.5 H6.7 A0.7,0.7 0 0 1 6,8.8 V8.7 A0.7,0.7 0 0 1 6.7,8 Z M6.7,11 H13.3 A0.7,0.7 0 0 1 14,11.7 V11.8 A0.7,0.7 0 0 1 13.3,12.5 H6.7 A0.7,0.7 0 0 1 6,11.8 V11.7 A0.7,0.7 0 0 1 6.7,11 Z M6.7,14 H10.3 A0.7,0.7 0 0 1 11,14.7 V14.8 A0.7,0.7 0 0 1 10.3,15.5 H6.7 A0.7,0.7 0 0 1 6,14.8 V14.7 A0.7,0.7 0 0 1 6.7,14 Z", 0xF2F7FD, 0xEEF4FC, On: 0));

    public static readonly PanelIcon Downloads = new(
        new("F1 M8,1 H12 V7 H16 L10,13.6 L4,7 H8 Z", 0x74B892, 0x3B8059),
        new("F1 M1,12 H4 V16 H16 V12 H19 V17.4 A1.6,1.6 0 0 1 17.4,19 H2.6 A1.6,1.6 0 0 1 1,17.4 Z", 0xA9D3BB, 0x27613F));

    public static readonly PanelIcon Music = new(
        new("F1 M2,16 A3.5,3 0 1 1 9,16 A3.5,3 0 1 1 2,16 Z M11,14 A3.5,3 0 1 1 18,14 A3.5,3 0 1 1 11,14 Z M7,4.5 H9 V16 H7 Z M16,3 H18 V14 H16 Z", 0xDD8AA6, 0xB2506F),
        new("F1 M7,3.8 L18,1 V5.4 L7,8.2 Z", 0xEFB9CA, 0x8A3551));

    public static readonly PanelIcon Pictures = new(
        new("F1 M3,2 H17 A2,2 0 0 1 19,4 V16 A2,2 0 0 1 17,18 H3 A2,2 0 0 1 1,16 V4 A2,2 0 0 1 3,2 Z", 0x62B0B0, 0x2F8080),
        new("F1 M3.6,4 H16.4 A0.6,0.6 0 0 1 17,4.6 V15.4 A0.6,0.6 0 0 1 16.4,16 H3.6 A0.6,0.6 0 0 1 3,15.4 V4.6 A0.6,0.6 0 0 1 3.6,4 Z", 0x1B4447, 0x174648, On: 0),
        new("F1 M5,8 A2,2 0 1 1 9,8 A2,2 0 1 1 5,8 Z", 0xEDCB6A, 0xEDCB6A, On: 1),
        new("F1 M3,16 V13.8 L6.6,11 L9,13 L12.8,8.6 L17,13 V16 Z", 0x8FCCCB, 0x76B8B7, On: 1));

    public static readonly PanelIcon UserFolder = new(
        new("F1 M1,3.5 A1.5,1.5 0 0 1 2.5,2 H7.5 L9.5,4 H17.5 A1.5,1.5 0 0 1 19,5.5 V10 H1 Z", 0xC9A24E, 0x775812),
        new("F1 M2.6,6 H17.4 A1.6,1.6 0 0 1 19,7.6 V16.4 A1.6,1.6 0 0 1 17.4,18 H2.6 A1.6,1.6 0 0 1 1,16.4 V7.6 A1.6,1.6 0 0 1 2.6,6 Z", 0xE2C06C, 0x94701C),
        new("F1 M8.1,9.6 A1.9,1.9 0 1 1 11.9,9.6 A1.9,1.9 0 1 1 8.1,9.6 Z M6.5,16 A3.5,3.5 0 0 1 13.5,16 Z", 0x5B4315, 0xFDF3D8, On: 1));

    public static readonly PanelIcon Pc = new(
        new("F1 M2.6,2 H17.4 A1.6,1.6 0 0 1 19,3.6 V12.4 A1.6,1.6 0 0 1 17.4,14 H2.6 A1.6,1.6 0 0 1 1,12.4 V3.6 A1.6,1.6 0 0 1 2.6,2 Z", 0x93A6BD, 0x5B6F88),
        new("F1 M3.5,4 H16.5 A0.5,0.5 0 0 1 17,4.5 V11.5 A0.5,0.5 0 0 1 16.5,12 H3.5 A0.5,0.5 0 0 1 3,11.5 V4.5 A0.5,0.5 0 0 1 3.5,4 Z", 0xC4E4F8, 0xC4E4F8, On: 0),
        new("F1 M8,14 H12 V16.4 H8 Z M6,16 H14 A1,1 0 0 1 15,17 V17 A1,1 0 0 1 14,18 H6 A1,1 0 0 1 5,17 V17 A1,1 0 0 1 6,16 Z", 0xB4C2D2, 0x42546A));

    public static readonly PanelIcon ControlPanel = new(
        new("F1 M3.6,2 H16.4 A2.6,2.6 0 0 1 19,4.6 V15.4 A2.6,2.6 0 0 1 16.4,18 H3.6 A2.6,2.6 0 0 1 1,15.4 V4.6 A2.6,2.6 0 0 1 3.6,2 Z", 0xA892D6, 0x7A5FAE),
        new("F1 M5,6 H15 A1,1 0 0 1 16,7 V7 A1,1 0 0 1 15,8 H5 A1,1 0 0 1 4,7 V7 A1,1 0 0 1 5,6 Z M5,12 H15 A1,1 0 0 1 16,13 V13 A1,1 0 0 1 15,14 H5 A1,1 0 0 1 4,13 V13 A1,1 0 0 1 5,12 Z", 0x7A63AD, 0xB9A7DC, On: 0),
        new("F1 M10.2,7 A2.3,2.3 0 1 1 14.8,7 A2.3,2.3 0 1 1 10.2,7 Z M5.2,13 A2.3,2.3 0 1 1 9.8,13 A2.3,2.3 0 1 1 5.2,13 Z", 0xEBE4FA, 0xF3EEFC, On: 0));

    public static readonly PanelIcon Settings = new(
        new("F1 M16.66,8.21 L18.86,8.44 L18.86,11.56 L16.66,11.79 L15.98,13.45 L17.37,15.16 L15.16,17.37 L13.45,15.98 L11.79,16.66 L11.56,18.86 L8.44,18.86 L8.21,16.66 L6.55,15.98 L4.84,17.37 L2.63,15.16 L4.02,13.45 L3.34,11.79 L1.14,11.56 L1.14,8.44 L3.34,8.21 L4.02,6.55 L2.63,4.84 L4.84,2.63 L6.55,4.02 L8.21,3.34 L8.44,1.14 L11.56,1.14 L11.79,3.34 L13.45,4.02 L15.16,2.63 L17.37,4.84 L15.98,6.55 Z", 0xA3AFBD, 0x616D7C),
        new("F1 M5.3,10 A4.7,4.7 0 1 1 14.7,10 A4.7,4.7 0 1 1 5.3,10 Z", 0x6F7C8C, 0x8B98A8, On: 0),
        new("F1 M7,10 A3,3 0 1 1 13,10 A3,3 0 1 1 7,10 Z", 0xC4E4F8, 0xCBE8FA, On: 1));

    public static readonly PanelIcon Run = new(
        new("F1 M3,2 H17 A2,2 0 0 1 19,4 V16 A2,2 0 0 1 17,18 H3 A2,2 0 0 1 1,16 V4 A2,2 0 0 1 3,2 Z", 0x94A1B2, 0x4B5666),
        new("F1 M3.7,6 H16.3 A0.7,0.7 0 0 1 17,6.7 V15.3 A0.7,0.7 0 0 1 16.3,16 H3.7 A0.7,0.7 0 0 1 3,15.3 V6.7 A0.7,0.7 0 0 1 3.7,6 Z", 0x1A212B, 0x1F2732, On: 0),
        new("F1 M5,9 L6.2,7.8 L9.6,11.2 L6.2,14.6 L5,13.4 L7.2,11.2 Z M10.6,13 H14.4 A0.6,0.6 0 0 1 15,13.6 V14 A0.6,0.6 0 0 1 14.4,14.6 H10.6 A0.6,0.6 0 0 1 10,14 V13.6 A0.6,0.6 0 0 1 10.6,13 Z", 0x7CC79A, 0x7CC79A, On: 1));

    public static readonly PanelIcon WindowsUpdate = new(
        new("F1 M1.98,7.85 A8.3,8.3 0 0 1 16.54,4.89 L18.04,3.72 L16.9,9.76 L12.76,7.85 L14.26,6.68 A5.4,5.4 0 0 0 4.78,8.6 Z", 0x6FB0DE, 0x2F73AD),
        new("F1 M18.02,12.15 A8.3,8.3 0 0 1 3.46,15.11 L1.96,16.28 L3.1,10.24 L7.24,12.15 L5.74,13.32 A5.4,5.4 0 0 0 15.22,11.4 Z", 0xA6D0EE, 0x1F5585));

    public static readonly PanelIcon Sun = new(
        new("F1 M16.3,9.04 L19,9.04 L19,10.96 L16.3,10.96 Z M15.13,13.78 L17.04,15.69 L15.69,17.04 L13.78,15.13 Z M10.96,16.3 L10.96,19 L9.04,19 L9.04,16.3 Z M6.22,15.13 L4.31,17.04 L2.96,15.69 L4.87,13.78 Z M3.7,10.96 L1,10.96 L1,9.04 L3.7,9.04 Z M4.87,6.22 L2.96,4.31 L4.31,2.96 L6.22,4.87 Z M9.04,3.7 L9.04,1 L10.96,1 L10.96,3.7 Z M13.78,4.87 L15.69,2.96 L17.04,4.31 L15.13,6.22 Z", 0xDCB452, 0xA8660A),
        new("F1 M5.27,10 A4.73,4.73 0 1 1 14.73,10 A4.73,4.73 0 1 1 5.27,10 Z", 0xECCA6B, 0xE5AE36, Edge: 0xA8660A));

    public static readonly PanelIcon Moon = new(
        new PanelIconPart("F1 M7.75,1 A9,9 0 1 0 18.55,12.92 A7.76,7.76 0 0 1 7.75,1 Z", 0xDDD3A6, 0xE2B94C, Edge: 0x98690F));

    public static readonly PanelIcon SunBehindCloud = new(
        new("F1 M17.88,5.75 L19.72,5.75 L19.72,7.05 L17.88,7.05 Z M17.09,8.97 L18.39,10.27 L17.47,11.19 L16.17,9.89 Z M14.25,10.68 L14.25,12.52 L12.95,12.52 L12.95,10.68 Z M11.03,9.89 L9.73,11.19 L8.81,10.27 L10.11,8.97 Z M9.32,7.05 L7.48,7.05 L7.48,5.75 L9.32,5.75 Z M10.11,3.83 L8.81,2.53 L9.73,1.61 L11.03,2.91 Z M12.95,2.12 L12.95,0.28 L14.25,0.28 L14.25,2.12 Z M16.17,2.91 L17.47,1.61 L18.39,2.53 L17.09,3.83 Z", 0xDCB452, 0xA8660A),
        new("F1 M10.39,6.4 A3.21,3.21 0 1 1 16.81,6.4 A3.21,3.21 0 1 1 10.39,6.4 Z", 0xECCA6B, 0xE5AE36, Edge: 0xA8660A),
        new("F1 M3.55,18.93 H13.69 A3.42,3.42 0 0 0 13.28,12.15 A5.18,5.18 0 0 0 3.24,12.31 A3.31,3.31 0 0 0 3.55,18.93 Z", 0xC3D0E0, 0x6B7F97),
        new("F1 M3.55,18.93 H13.69 A3.42,3.42 0 0 0 17,15 C13.69,16.97 5.41,17.17 0.34,15 A3.31,3.31 0 0 0 3.55,18.93 Z", 0x9DB0C8, 0x506379));

    public static readonly PanelIcon MoonBehindCloud = new(
        new("F1 M13.24,0.33 A5.22,5.22 0 1 0 19.5,7.24 A4.5,4.5 0 0 1 13.24,0.33 Z", 0xDDD3A6, 0xE2B94C, Edge: 0x98690F),
        new("F1 M3.55,18.93 H13.69 A3.42,3.42 0 0 0 13.28,12.15 A5.18,5.18 0 0 0 3.24,12.31 A3.31,3.31 0 0 0 3.55,18.93 Z", 0xC3D0E0, 0x6B7F97),
        new("F1 M3.55,18.93 H13.69 A3.42,3.42 0 0 0 17,15 C13.69,16.97 5.41,17.17 0.34,15 A3.31,3.31 0 0 0 3.55,18.93 Z", 0x9DB0C8, 0x506379));

    public static readonly PanelIcon Cloud = new(
        new("F1 M4.6,15.18 H15.62 A3.71,3.71 0 0 0 15.17,7.81 A5.62,5.62 0 0 0 4.26,7.97 A3.6,3.6 0 0 0 4.6,15.18 Z", 0xC3D0E0, 0x6B7F97),
        new("F1 M4.6,15.18 H15.62 A3.71,3.71 0 0 0 19.22,10.9 C15.62,13.04 6.62,13.26 1.11,10.9 A3.6,3.6 0 0 0 4.6,15.18 Z", 0x9DB0C8, 0x506379));

    public static readonly PanelIcon Fog = new(
        new("F1 M3.2,4 H13.8 A1.2,1.2 0 0 1 15,5.2 V5.2 A1.2,1.2 0 0 1 13.8,6.4 H3.2 A1.2,1.2 0 0 1 2,5.2 V5.2 A1.2,1.2 0 0 1 3.2,4 Z M6.2,14 H16.8 A1.2,1.2 0 0 1 18,15.2 V15.2 A1.2,1.2 0 0 1 16.8,16.4 H6.2 A1.2,1.2 0 0 1 5,15.2 V15.2 A1.2,1.2 0 0 1 6.2,14 Z", 0xC3D0E0, 0x6B7F97),
        new("F1 M2.2,9 H17.8 A1.2,1.2 0 0 1 19,10.2 V10.2 A1.2,1.2 0 0 1 17.8,11.4 H2.2 A1.2,1.2 0 0 1 1,10.2 V10.2 A1.2,1.2 0 0 1 2.2,9 Z", 0x9DB0C8, 0x506379));

    public static readonly PanelIcon Drizzle = new(
        new("F1 M5.18,10.53 H14.66 A3.19,3.19 0 0 0 14.27,4.19 A4.84,4.84 0 0 0 4.89,4.34 A3.1,3.1 0 0 0 5.18,10.53 Z", 0xC3D0E0, 0x6B7F97),
        new("F1 M5.18,10.53 H14.66 A3.19,3.19 0 0 0 17.75,6.85 C14.66,8.69 6.92,8.88 2.18,6.85 A3.1,3.1 0 0 0 5.18,10.53 Z", 0x9DB0C8, 0x506379),
        new("F1 M9.89,13.83 C10.45,15.29 11.46,16.07 11.46,17.2 A1.58,1.58 0 0 1 8.31,17.2 C8.31,16.07 9.33,15.29 9.89,13.83 Z", 0x79AEE6, 0x336FB0));

    public static readonly PanelIcon Rain = new(
        new("F1 M5.18,10.53 H14.66 A3.19,3.19 0 0 0 14.27,4.19 A4.84,4.84 0 0 0 4.89,4.34 A3.1,3.1 0 0 0 5.18,10.53 Z", 0xC3D0E0, 0x6B7F97),
        new("F1 M5.18,10.53 H14.66 A3.19,3.19 0 0 0 17.75,6.85 C14.66,8.69 6.92,8.88 2.18,6.85 A3.1,3.1 0 0 0 5.18,10.53 Z", 0x9DB0C8, 0x506379),
        new("F1 M6.17,13.83 C6.74,15.29 7.75,16.07 7.75,17.2 A1.58,1.58 0 0 1 4.6,17.2 C4.6,16.07 5.61,15.29 6.17,13.83 Z M13.15,13.83 C13.71,15.29 14.73,16.07 14.73,17.2 A1.58,1.58 0 0 1 11.58,17.2 C11.58,16.07 12.59,15.29 13.15,13.83 Z", 0x79AEE6, 0x336FB0));

    public static readonly PanelIcon Snow = new(
        new("F1 M5.18,10.53 H14.66 A3.19,3.19 0 0 0 14.27,4.19 A4.84,4.84 0 0 0 4.89,4.34 A3.1,3.1 0 0 0 5.18,10.53 Z", 0xC3D0E0, 0x6B7F97),
        new("F1 M5.18,10.53 H14.66 A3.19,3.19 0 0 0 17.75,6.85 C14.66,8.69 6.92,8.88 2.18,6.85 A3.1,3.1 0 0 0 5.18,10.53 Z", 0x9DB0C8, 0x506379),
        new("F1 M3.25,15.7 L8.65,15.7 L8.65,16.9 L3.25,16.9 Z M5.12,13.66 L7.82,18.34 L6.78,18.94 L4.08,14.26 Z M7.82,14.26 L5.12,18.94 L4.08,18.34 L6.78,13.66 Z M10.9,15.7 L16.3,15.7 L16.3,16.9 L10.9,16.9 Z M12.77,13.66 L15.47,18.34 L14.43,18.94 L11.73,14.26 Z M15.47,14.26 L12.77,18.94 L11.73,18.34 L14.43,13.66 Z", 0xEEF4FB, 0x5B7F9F));

    public static readonly PanelIcon Storm = new(
        new("F1 M5.18,10.53 H14.66 A3.19,3.19 0 0 0 14.27,4.19 A4.84,4.84 0 0 0 4.89,4.34 A3.1,3.1 0 0 0 5.18,10.53 Z", 0xC3D0E0, 0x6B7F97),
        new("F1 M5.18,10.53 H14.66 A3.19,3.19 0 0 0 17.75,6.85 C14.66,8.69 6.92,8.88 2.18,6.85 A3.1,3.1 0 0 0 5.18,10.53 Z", 0x9DB0C8, 0x506379),
        new("F1 M10.9,11.8 L6.4,16.3 L9.33,16.3 L8.2,19.9 L13.6,14.95 L10.56,14.95 L12.25,11.8 Z", 0xECCA6B, 0x94701C));

    /// <summary>The weather drawing for a condition; at night, clear and partly cloudy use the moon.</summary>
    public static PanelIcon Weather(WeatherKind kind, bool isDay) => kind switch
    {
        WeatherKind.Clear => isDay ? Sun : Moon,
        WeatherKind.PartlyCloudy => isDay ? SunBehindCloud : MoonBehindCloud,
        WeatherKind.Fog => Fog,
        WeatherKind.Drizzle => Drizzle,
        WeatherKind.Rain => Rain,
        WeatherKind.Snow => Snow,
        WeatherKind.Storm => Storm,
        _ => Cloud,
    };

    /// <summary>Plain icons with the setting off, and always in Windows' high contrast mode.</summary>
    public static bool Show(bool setting, bool highContrast) => setting && !highContrast;

    // ---------- Colours ----------

    /// <summary>
    /// The darkest and lightest colour of the right panel: the glass (<paramref name="tint"/> at <paramref name="cover"/>
    /// over what is behind the menu, mixed as in <see cref="Readability"/>) under the panel's thin white layer. The most
    /// extreme 5% at either end are left out, as for the text.
    /// </summary>
    public static (Rgb Darkest, Rgb Lightest) Panel(IReadOnlyList<Rgb> behind, Rgb tint, bool light, float cover)
    {
        double white = light ? 0.22 : 0.05; // PortaRailBrush
        var panels = behind.Select(b => Mix(Mix(b, tint, cover), White, white)).OrderBy(Luminance).ToArray();
        int skip = (int)(panels.Length * (1 - Readability.Share));
        return (panels[skip], panels[panels.Length - 1 - skip]);
    }

    /// <summary>
    /// What to take as the background when it hasn't been read. When reading failed the glass is at its thickest and
    /// the hardest background counts; with "Keep text readable" off the screen is never read, so an everyday wallpaper.
    /// </summary>
    public static Rgb UnreadBackground(bool light, bool readingFailed) => (readingFailed, light) switch
    {
        (true, true) => Black,
        (true, false) => White,
        (false, true) => From(0xA9C3DC),
        (false, false) => From(0x26364A),
    };

    /// <summary>The right panel's share of patches read behind the menu, a grid of rows from left to right.</summary>
    public static IReadOnlyList<Rgb> BehindPanel(IReadOnlyList<Rgb> patches, int columns, double panelShare)
    {
        int first = Math.Clamp((int)(columns * (1 - panelShare)), 0, columns - 1);
        return patches.Where((_, i) => i % columns >= first).ToArray();
    }

    /// <summary>
    /// The icon's colours on this panel, one per part. Outline parts keep their own colour where it stands out enough, and
    /// otherwise move towards white (dark mode) or black (light mode) just as far as they must. On a tint that is too
    /// close to that end (a dark tint in light mode, Frost in dark mode) the other mode's colours are used.
    /// </summary>
    public static Rgb[] Colours(PanelIcon icon, (Rgb Darkest, Rgb Lightest) panel, bool light)
    {
        light = UsesLight(panel, light);
        var colours = new Rgb[icon.Parts.Length];
        var main = From(light ? icon.Parts[0].Light : icon.Parts[0].Dark);
        for (int i = 0; i < colours.Length; i++)
        {
            var part = icon.Parts[i];
            var start = From(light ? part.Light : part.Dark);
            var colour = start;
            if (part.On is int under)
            {
                if (Contrast(colour, colours[under]) < DetailContrast)
                    colour = Luminance(colours[under]) > 0.35 ? Mix(main, Black, 0.62) : Mix(main, White, 0.8);
            }
            else if (!light || part.Edge is null) colour = Fit(start, panel, light, TargetContrast);
            colours[i] = colour;
        }
        return colours;
    }

    /// <summary>The outlines to draw around the parts, one per part, null for none: only in the light colours.</summary>
    public static Rgb?[] Edges(PanelIcon icon, (Rgb Darkest, Rgb Lightest) panel, bool light) =>
        icon.Parts.Select(p => p.Edge is int edge && UsesLight(panel, light) ? Fit(From(edge), panel, true, TargetContrast) : (Rgb?)null).ToArray();

    /// <summary>A small text's colour on this panel: its own where it is readable (4.5:1), otherwise paler or darker.</summary>
    public static Rgb TextColour(int darkMode, int lightMode, (Rgb Darkest, Rgb Lightest) panel, bool light)
    {
        light = UsesLight(panel, light, 4.5);
        return Fit(From(light ? lightMode : darkMode), panel, light, 4.5);
    }

    private static double Least(Rgb c, (Rgb Darkest, Rgb Lightest) panel) => Math.Min(Contrast(c, panel.Darkest), Contrast(c, panel.Lightest));

    /// <summary>Whether the light mode colours fit this panel: the other mode's are used when it is too close to the end these move towards.</summary>
    private static bool UsesLight((Rgb Darkest, Rgb Lightest) panel, bool light, double target = TargetContrast)
    {
        double own = Least(light ? Black : White, panel), other = Least(light ? White : Black, panel);
        return own < target && other > own ? !light : light;
    }

    private static Rgb Fit(Rgb start, (Rgb Darkest, Rgb Lightest) panel, bool light, double target)
    {
        var colour = start;
        for (int step = 1; step <= 50 && Least(colour, panel) < target; step++) colour = Mix(start, light ? Black : White, step / 50.0);
        return colour;
    }

    /// <summary>WCAG contrast ratio (1 to 21).</summary>
    public static double Contrast(Rgb a, Rgb b)
    {
        double la = Luminance(a), lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    private static readonly Rgb White = new(255, 255, 255), Black = new(0, 0, 0);

    private static double Luminance(Rgb c) => Readability.Luminance([c.R / 255.0, c.G / 255.0, c.B / 255.0]);

    private static Rgb From(int hex) => new((byte)(hex >> 16), (byte)(hex >> 8), (byte)hex);

    private static Rgb Mix(Rgb a, Rgb b, double share)
    {
        byte mix(byte x, byte y) => (byte)Math.Round(x + (y - x) * share);
        return new(mix(a.R, b.R), mix(a.G, b.G), mix(a.B, b.B));
    }
}
