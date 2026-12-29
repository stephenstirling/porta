namespace Porta.Models;

/// <summary>
/// One filled shape of a coloured icon, in a 20 x 20 box, with its colour in dark and in light mode (0xRRGGBB).
/// <paramref name="On"/> is the part it is drawn on; a part without one belongs to the icon's outline and has to stand
/// out from the panel itself. <paramref name="Edge"/> is a thin darker outline in light mode, for a colour too bright to
/// stand out there; then the outline does. <paramref name="DarkTo"/> and <paramref name="LightTo"/> are the colours a softly
/// shaded part ends in at its lower side. <paramref name="Cut"/> is the shape for drawing in one colour (high contrast mode):
/// with a gap around the part in front of it, which would otherwise melt into it.
/// </summary>
public sealed record PanelIconPart(string Data, int Dark, int Light, int? On = null, int? Edge = null,
    int? DarkTo = null, int? LightTo = null, string? Cut = null);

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
        new("F1 M16.4,9.05 L19,9.24 L19,10.76 L16.4,10.95 Z M15.2,13.85 L16.9,15.83 L15.83,16.9 L13.85,15.2 Z M10.95,16.4 L10.76,19 L9.24,19 L9.05,16.4 Z M6.15,15.2 L4.17,16.9 L3.1,15.83 L4.8,13.85 Z M3.6,10.95 L1,10.76 L1,9.24 L3.6,9.05 Z M4.8,6.15 L3.1,4.17 L4.17,3.1 L6.15,4.8 Z M9.05,3.6 L9.24,1 L10.76,1 L10.95,3.6 Z M13.85,4.8 L15.83,3.1 L16.9,4.17 L15.2,6.15 Z", 0xE3BC58, 0xA8660A, DarkTo: 0xE3BC58, LightTo: 0xA8660A),
        new("F1 M5.4,10 A4.6,4.6 0 1 1 14.6,10 A4.6,4.6 0 1 1 5.4,10 Z", 0xF3D277, 0xECB944, DarkTo: 0xDDB04E, LightTo: 0xDB9F2C, Edge: 0xA8660A));

    public static readonly PanelIcon Moon = new(
        new PanelIconPart("F1 M8.35,0.9 A9,9 0 1 0 18.85,12.9 A7.69,7.69 0 0 1 8.35,0.9 Z", 0xECE3BC, 0xE9C25A, DarkTo: 0xC9BC88, LightTo: 0xD6A83C, Edge: 0x98690F));

    public static readonly PanelIcon SunBehindCloud = new(
        new("F1 M18,5.85 L19.6,6 L19.6,7.2 L18,7.35 Z M17.15,9.39 L18.18,10.63 L17.33,11.48 L16.09,10.45 Z M14.05,11.3 L13.9,12.9 L12.7,12.9 L12.55,11.3 Z M10.51,10.45 L9.27,11.48 L8.42,10.63 L9.45,9.39 Z M8.6,7.35 L7,7.2 L7,6 L8.6,5.85 Z M9.45,3.81 L8.42,2.57 L9.27,1.72 L10.51,2.75 Z M12.55,1.9 L12.7,0.3 L13.9,0.3 L14.05,1.9 Z M16.09,2.75 L17.33,1.72 L18.18,2.57 L17.15,3.81 Z", 0xE3BC58, 0xA8660A, DarkTo: 0xE3BC58, LightTo: 0xA8660A,
            Cut: "F1 M18,5.85 L19.6,6 L19.6,7.2 L18,7.35 Z M17.15,9.39 L18.18,10.63 L17.33,11.48 L16.09,10.45 Z M8.6,7.35 L7,7.2 L7,6 L8.6,5.85 Z M9.45,3.81 L8.42,2.57 L9.27,1.72 L10.51,2.75 Z M12.55,1.9 L12.7,0.3 L13.9,0.3 L14.05,1.9 Z M16.09,2.75 L17.33,1.72 L18.18,2.57 L17.15,3.81 Z"),
        new("F1 M9.8,6.6 A3.5,3.5 0 1 1 16.8,6.6 A3.5,3.5 0 1 1 9.8,6.6 Z", 0xF3D277, 0xECB944, DarkTo: 0xDDB04E, LightTo: 0xDB9F2C, Edge: 0xA8660A,
            Cut: "F1 M10.24,8.29 L9.98,7.7 L9.84,7.16 L9.8,6.52 L9.86,5.96 L10.01,5.42 L10.28,4.84 L10.6,4.38 L11.05,3.92 L11.5,3.6 L12.08,3.32 L12.62,3.17 L13.26,3.1 L13.82,3.14 L14.44,3.29 L15.03,3.56 L15.49,3.87 L15.95,4.32 L16.28,4.77 L16.54,5.27 L16.71,5.8 L16.8,6.44 L16.78,7 L16.67,7.55 L16.44,8.15 L16.1,8.7 L15.73,9.12 L15.3,9.47 L14.74,9.79 L14.13,10 L13.58,10.09 L13.02,10.09 L12.39,9.98 L12.3,9.94 L11.85,9.42 L11.34,8.97 L10.86,8.63 L10.25,8.31 Z"),
        new("F1 M3.87,18 H12.64 A2.96,2.96 0 0 0 12.29,12.13 A4.48,4.48 0 0 0 3.6,12.26 A2.87,2.87 0 0 0 3.87,18 Z", 0xD6E0EC, 0x6B7F97, DarkTo: 0x9FB1C8, LightTo: 0x4F6379));

    public static readonly PanelIcon MoonBehindCloud = new(
        new("F1 M12.56,0.9 A5.28,5.28 0 1 0 18.72,7.94 A4.51,4.51 0 0 1 12.56,0.9 Z", 0xECE3BC, 0xE9C25A, DarkTo: 0xC9BC88, LightTo: 0xD6A83C, Edge: 0x98690F,
            Cut: "F1 M13.26,11.29 L14.14,11.3 L15.01,11.17 L15.77,10.93 L16.55,10.54 L17.26,10.02 L17.88,9.38 L18.38,8.66 L18.72,7.94 L18,8.46 L17.13,8.85 L16.19,9.06 L15.31,9.09 L14.36,8.92 L13.54,8.6 L12.73,8.08 L12.09,7.47 L11.54,6.68 L11.19,5.87 L11,5.01 L10.97,4.13 L11.11,3.26 L11.44,2.36 L11.91,1.6 L12.56,0.9 L11.51,1.28 L10.56,1.86 L9.75,2.64 L9.13,3.57 L8.74,4.53 L8.53,5.63 L8.56,6.75 L8.83,7.83 L8.94,7.89 L9.52,8.03 L10.16,8.27 L10.77,8.58 L11.34,8.97 L11.85,9.42 L12.24,9.86 L12.69,10.51 L13.03,11.21 L13.18,11.27 Z"),
        new("F1 M3.87,18 H12.64 A2.96,2.96 0 0 0 12.29,12.13 A4.48,4.48 0 0 0 3.6,12.26 A2.87,2.87 0 0 0 3.87,18 Z", 0xD6E0EC, 0x6B7F97, DarkTo: 0x9FB1C8, LightTo: 0x4F6379));

    public static readonly PanelIcon Cloud = new(
        new("F1 M9.52,11 H16.61 A2.39,2.39 0 0 0 16.32,6.26 A3.62,3.62 0 0 0 9.3,6.36 A2.32,2.32 0 0 0 9.52,11 Z", 0x8FA2BA, 0x46586E, DarkTo: 0x74879F, LightTo: 0x344255,
            Cut: "F1 M14.92,11 L16.61,11 L17.07,10.87 L17.5,10.65 L17.98,10.23 L18.3,9.77 L18.5,9.25 L18.58,8.62 L18.55,8.22 L18.44,7.84 L18.23,7.4 L18,7.08 L17.65,6.75 L17.24,6.5 L16.79,6.33 L16.32,6.26 L16.1,5.66 L15.73,5.03 L15.3,4.55 L14.79,4.16 L14.07,3.8 L13.21,3.6 L12.41,3.6 L11.55,3.81 L10.77,4.21 L10.11,4.8 L9.61,5.53 L9.3,6.36 L8.83,6.43 L8.3,6.64 L8.25,6.68 L8.94,6.74 L9.7,6.92 L10.43,7.21 L11.11,7.59 L11.73,8.07 L12.34,8.71 L12.84,9.43 L13.19,10.14 L14.12,10.49 L14.83,10.97 Z"),
        new("F1 M3.91,17 H12.8 A3,3 0 0 0 12.44,11.05 A4.54,4.54 0 0 0 3.63,11.18 A2.91,2.91 0 0 0 3.91,17 Z", 0xD6E0EC, 0x6B7F97, DarkTo: 0x9FB1C8, LightTo: 0x4F6379));

    public static readonly PanelIcon Fog = new(
        new("F1 M5.51,11 H14.4 A3,3 0 0 0 14.04,5.05 A4.54,4.54 0 0 0 5.23,5.18 A2.91,2.91 0 0 0 5.51,11 Z", 0xD6E0EC, 0x6B7F97, DarkTo: 0x9FB1C8, LightTo: 0x4F6379),
        new("F1 M3,13 H14 A1,1 0 0 1 14,15 H3 A1,1 0 0 1 3,13 Z M6,16 H17 A1,1 0 0 1 17,18 H6 A1,1 0 0 1 6,16 Z", 0xC3D0E0, 0x6B7F97, DarkTo: 0xA3B4CA, LightTo: 0x566A82));

    public static readonly PanelIcon Drizzle = new(
        new("F1 M5.14,12 H14.76 A3.24,3.24 0 0 0 14.37,5.57 A4.91,4.91 0 0 0 4.85,5.71 A3.14,3.14 0 0 0 5.14,12 Z", 0xD6E0EC, 0x6B7F97, DarkTo: 0x9FB1C8, LightTo: 0x4F6379),
        new("F1 M10,13.4 C10.56,14.95 11.55,15.86 11.55,17.05 A1.55,1.55 0 0 1 8.45,17.05 C8.45,15.86 9.44,14.95 10,13.4 Z", 0x9CC8F2, 0x3670B2, DarkTo: 0x6BA3DF, LightTo: 0x2A5F9C));

    public static readonly PanelIcon Rain = new(
        new("F1 M5.14,12 H14.76 A3.24,3.24 0 0 0 14.37,5.57 A4.91,4.91 0 0 0 4.85,5.71 A3.14,3.14 0 0 0 5.14,12 Z", 0xD6E0EC, 0x6B7F97, DarkTo: 0x9FB1C8, LightTo: 0x4F6379),
        new("F1 M5.6,13.2 C6.1,14.57 6.97,15.38 6.97,16.43 A1.37,1.37 0 0 1 4.23,16.43 C4.23,15.38 5.1,14.57 5.6,13.2 Z M10,14.6 C10.5,15.97 11.37,16.78 11.37,17.83 A1.37,1.37 0 0 1 8.63,17.83 C8.63,16.78 9.5,15.97 10,14.6 Z M14.4,13.2 C14.9,14.57 15.77,15.38 15.77,16.43 A1.37,1.37 0 0 1 13.03,16.43 C13.03,15.38 13.9,14.57 14.4,13.2 Z", 0x9CC8F2, 0x3670B2, DarkTo: 0x6BA3DF, LightTo: 0x2A5F9C));

    public static readonly PanelIcon Snow = new(
        new("F1 M5.14,12 H14.76 A3.24,3.24 0 0 0 14.37,5.57 A4.91,4.91 0 0 0 4.85,5.71 A3.14,3.14 0 0 0 5.14,12 Z", 0xD6E0EC, 0x6B7F97, DarkTo: 0x9FB1C8, LightTo: 0x4F6379),
        new("F1 M6.78,16.02 L9.14,17.52 L8.7,18.28 L6.22,16.98 Z M7.05,16.5 L6.94,19.3 L6.06,19.3 L5.95,16.5 Z M6.78,16.98 L4.3,18.28 L3.86,17.52 L6.22,16.02 Z M6.23,16.98 L3.86,15.48 L4.3,14.72 L6.77,16.02 Z M5.95,16.5 L6.06,13.7 L6.94,13.7 L7.05,16.5 Z M6.23,16.02 L8.7,14.72 L9.14,15.48 L6.77,16.98 Z M13.78,16.02 L16.14,17.52 L15.7,18.28 L13.22,16.98 Z M14.05,16.5 L13.94,19.3 L13.06,19.3 L12.95,16.5 Z M13.78,16.98 L11.3,18.28 L10.86,17.52 L13.22,16.02 Z M13.22,16.98 L10.86,15.48 L11.3,14.72 L13.78,16.02 Z M12.95,16.5 L13.06,13.7 L13.94,13.7 L14.05,16.5 Z M13.22,16.02 L15.7,14.72 L16.14,15.48 L13.78,16.98 Z", 0xF2F7FD, 0x4B7598, DarkTo: 0xD5E3F2, LightTo: 0x44698B));

    public static readonly PanelIcon Storm = new(
        new("F1 M5.14,12 H14.76 A3.24,3.24 0 0 0 14.37,5.57 A4.91,4.91 0 0 0 4.85,5.71 A3.14,3.14 0 0 0 5.14,12 Z", 0xD6E0EC, 0x6B7F97, DarkTo: 0x9FB1C8, LightTo: 0x4F6379),
        new("F1 M10.8,10.5 L6.2,15.6 H9.3 L7.9,19.8 L13.8,14.2 H10.6 L12.6,10.5 Z", 0xF3D277, 0xA5690A, DarkTo: 0xDDB04E, LightTo: 0x8C5A08,
            Cut: "F1 M8.55,13 L6.2,15.6 H9.3 L7.9,19.8 L13.8,14.2 H10.6 L11.25,13 Z"));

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

    /// <summary>The colours the shaded parts end in, one per part, null for a flat one; they keep the same contrast.</summary>
    public static Rgb?[] Shades(PanelIcon icon, (Rgb Darkest, Rgb Lightest) panel, bool light)
    {
        light = UsesLight(panel, light);
        return icon.Parts.Select(p => (light ? p.LightTo : p.DarkTo) is not int to ? (Rgb?)null
            : light && p.Edge is not null ? From(to) : Fit(From(to), panel, light, TargetContrast)).ToArray();
    }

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
