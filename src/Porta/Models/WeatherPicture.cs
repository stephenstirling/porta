using System.Globalization;

namespace Porta.Models;

/// <summary>A fill: colours (0xRRGGBB) from the light side to the shaded side. Round ones are lit from the upper left; one colour is flat.</summary>
public sealed record PictureFill(bool Round, params int[] Colours);

/// <summary>One filled shape of a large weather picture, turned, then scaled, then moved to its place in a 96 x 96 box.</summary>
public sealed record PicturePart(string Data, PictureFill Fill, double X = 0, double Y = 0, double Scale = 1, double Turn = 0, double Opacity = 1);

/// <summary>
/// The weather card's large pictures, Porta's own drawings: the small icons' shapes with more detail and shading, by day
/// and by night, for dark and light mode. Preview: design/WeatherCard.preview.html.
/// </summary>
public static class WeatherPicture
{
    public const double Box = 96;

    private const string CloudShape = "F1 M17,50 H64 A14,14 0 0 0 65,22.1 A20,20 0 0 0 27,17.5 A16.4,16.4 0 0 0 17,50 Z";
    private const string CloudShine = "F1 M29.5,20.5 A16.5,16.5 0 0 1 50,10.8 A19,19 0 0 0 33.5,23 A12,12 0 0 0 29.5,20.5 Z M7,31 A12.5,12.5 0 0 1 18,21.5 A14,14 0 0 0 10.5,32.5 Z";
    private const string CloudShade = "F1 M6.8,41 C22,47 54,46.5 77.2,38.5 A14,14 0 0 1 64,50 H17 A17,17 0 0 1 6.8,41 Z";
    private const string MoonShape = "F1 M18,0 A24,24 0 1 0 46,32 A20.5,20.5 0 0 1 18,0 Z";
    private const string DropShape = "F1 M0,0 C1.6,4.4 4.4,7 4.4,10.4 A4.4,4.4 0 0 1 -4.4,10.4 C-4.4,7 -1.6,4.4 0,0 Z";
    private const string BoltShape = "F1 M50,54 L33,75 H45 L38,94 L62,69 H49.5 L58,54 Z";

    public static IReadOnlyList<PicturePart> For(WeatherKind kind, bool isDay, bool light)
    {
        var parts = new List<PicturePart>();
        bool heavy = kind is WeatherKind.Rain or WeatherKind.Storm;
        var front = (isDay, light) switch
        {
            (true, false) => heavy ? Down(0xD3DCE8, 0x8494AB) : Down(0xF4F8FD, 0xA9BAD0),
            (true, true) => heavy ? Down(0x8C9DB3, 0x4C5E76) : Down(0xA5B5C9, 0x647892),
            (false, false) => Down(0xA9B7CC, 0x5F7089),
            (false, true) => Down(0x74869F, 0x3C4B62),
        };
        var back = (isDay, light) switch
        {
            (true, false) => Down(0xB3C1D4, 0x74859D),
            (true, true) => Down(0x7C8DA4, 0x4D5F77),
            (false, false) => Down(0x7C8BA3, 0x495870),
            (false, true) => Down(0x5B6B82, 0x334155),
        };
        double shine = light ? 0.35 : isDay ? 0.75 : 0.32;

        void Cloud(double x, double y, double scale, PictureFill fill)
        {
            parts.Add(new(CloudShape, fill, x, y, scale));
            parts.Add(new(CloudShine, new(false, 0xFFFFFF), x, y, scale, Opacity: shine));
            parts.Add(new(CloudShade, new(false, 0x1D2B40), x, y, scale, Opacity: 0.17));
        }
        void Drop(double x, double y, double scale = 1) => parts.Add(new(DropShape, light ? Down(0x4F93D8, 0x22609F) : Down(0xB5DBFF, 0x5B9FE6), x, y, scale, 14));
        void Flake(double x, double y, double r) => parts.Add(new(FlakeShape(r), new(false, light ? 0x4F7A9F : 0xF2F8FF), x, y));
        void Star(double x, double y, double r) => parts.Add(new(StarShape(r), new(false, light ? 0x8A7424 : 0xFDF3C6), x, y));
        void Sun(double x, double y, double r)
        {
            parts.Add(new(Rays(r), new(false, light ? 0xB87A12 : 0xF0C04E), x, y));
            parts.Add(new(Oval(r, r), light ? new(true, 0xF6D36B, 0xDD9F25, 0xA86D0C) : new(true, 0xFFF0B8, 0xF3C95A, 0xD99A2B), x, y));
            parts.Add(new(Oval(r * 0.34, r * 0.2), new(false, 0xFFFFFF), x - r * 0.32, y - r * 0.4, 1, -35, light ? 0.35 : 0.45));
        }
        void Moon(double x, double y, double scale)
        {
            parts.Add(new(MoonShape, light ? new(true, 0xC9B56A, 0xA18A3C, 0x75621F) : new(true, 0xFDF6D8, 0xE6D9A2, 0xB8A868), x, y, scale));
            foreach (var (cx, cy, r) in new[] { (10.0, 22.0, 3.4), (19, 36, 4.4), (8.5, 33, 1.8), (31, 40, 2.4) })
                parts.Add(new(Oval(r, r), new(false, light ? 0x6A581A : 0xA89759), x + cx * scale, y + cy * scale, scale, Opacity: 0.5));
        }

        switch (kind)
        {
            case WeatherKind.Clear when isDay:
                Sun(48, 48, 25);
                break;
            case WeatherKind.Clear:
                Moon(20, 20, 1.12); Star(72, 20, 7); Star(82, 44, 4); Star(58, 34, 3.4);
                break;
            case WeatherKind.PartlyCloudy:
                if (isDay) Sun(62, 32, 18);
                else { Moon(46, 8, 0.86); Star(20, 18, 5); Star(34, 8, 3); }
                Cloud(4, 36, 0.95, front);
                break;
            case WeatherKind.Fog:
                Cloud(9, 8, 0.95, front);
                int[] mist = light ? [0x647892, 0x7C8DA4, 0x8C9DB3] : [0xC9D5E4, 0xAEBDD1, 0x94A5BC];
                foreach (var (x, y, width, i) in new[] { (14.0, 64.0, 58.0, 0), (24, 74, 60, 1), (10, 84, 50, 2) })
                    parts.Add(new(Bar(width, 5), new(false, mist[i]), x, y));
                break;
            case WeatherKind.Drizzle:
                if (isDay) Sun(66, 27, 13); else Moon(52, 6, 0.62);
                Cloud(6, 18, 0.98, front);
                Drop(34, 72, 0.8); Drop(56, 74, 0.8);
                break;
            case WeatherKind.Rain:
                if (isDay) Cloud(28, 6, 0.78, back); else Moon(51, 2, 0.68);
                Cloud(5, 16, 1, front);
                Drop(24, 70); Drop(41, 75); Drop(58, 70); Drop(74, 74, 0.8);
                break;
            case WeatherKind.Snow:
                if (isDay) Cloud(28, 6, 0.78, back); else Moon(51, 2, 0.68);
                Cloud(5, 16, 1, front);
                Flake(25, 77, 7); Flake(47, 83, 8); Flake(69, 76, 7);
                break;
            case WeatherKind.Storm:
                if (isDay) Cloud(28, 4, 0.78, back); else Moon(51, 0, 0.68);
                Drop(22, 68); Drop(72, 68);
                parts.Add(new(BoltShape, light ? Down(0xD9A01E, 0x96640A) : Down(0xFFF0A6, 0xF0B429)));
                Cloud(5, 14, 1, front);
                break;
            default:
                Cloud(27, 14, 0.8, back);
                Cloud(4, 32, 1, front);
                break;
        }
        return parts;
    }

    private static PictureFill Down(int top, int bottom) => new(false, top, bottom);

    // ---------- Shapes around 0,0 ----------

    private static string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    private static string Point(double angle, double along, double aside) =>
        $"{N(along * Math.Cos(angle) - aside * Math.Sin(angle))},{N(along * Math.Sin(angle) + aside * Math.Cos(angle))}";

    private static string Oval(double rx, double ry) => $"F1 M{N(-rx)},0 A{N(rx)},{N(ry)} 0 1 1 {N(rx)},0 A{N(rx)},{N(ry)} 0 1 1 {N(-rx)},0 Z";

    private static string Bar(double width, double height)
    {
        var r = N(height / 2);
        return $"F1 M{r},0 H{N(width - height / 2)} A{r},{r} 0 0 1 {N(width - height / 2)},{N(height)} H{r} A{r},{r} 0 0 1 {r},0 Z";
    }

    private static string StarShape(double r) => $"F1 M0,{N(-r)} Q0,0 {N(r)},0 Q0,0 0,{N(r)} Q0,0 {N(-r)},0 Q0,0 0,{N(-r)} Z";

    private static string Rays(double r)
    {
        var data = "F1";
        for (int i = 0; i < 12; i++)
        {
            double a = i * Math.PI / 6, end = r * (i % 2 == 1 ? 1.42 : 1.6), w = 0.075 * r;
            data += $" M{Point(a, r * 1.2, -w)} L{Point(a, end, -w * 0.6)} L{Point(a, end, w * 0.6)} L{Point(a, r * 1.2, w)} Z";
        }
        return data;
    }

    private static string FlakeShape(double r)
    {
        var data = "F1";
        double w = r * 0.1;
        for (int i = 0; i < 6; i++)
        {
            double a = i * Math.PI / 3;
            data += $" M{Point(a, 0, -w)} L{Point(a, r, -w)} L{Point(a, r, w)} L{Point(a, 0, w)} Z";
            data += $" M{Point(a, r * 0.5, -w)} L{Point(a, r * 0.85, -r * 0.36)} L{Point(a, r * 0.95, -r * 0.24)} L{Point(a, r * 0.68, w * 0.4)} Z";
            data += $" M{Point(a, r * 0.5, w)} L{Point(a, r * 0.85, r * 0.36)} L{Point(a, r * 0.95, r * 0.24)} L{Point(a, r * 0.68, -w * 0.4)} Z";
        }
        return data;
    }
}
