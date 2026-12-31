using System.Globalization;
using System.Text;

namespace Porta.Models;

/// <summary>
/// One colour of a gradient. <paramref name="Wash"/> is a highlight or shadow drawn over it where it meets the panel, as
/// strong as <paramref name="WashShare"/>: what is left then still has to stand out.
/// </summary>
public sealed record ArtStop(double At, Rgb Colour, double Alpha = 1, Rgb Wash = default, double WashShare = 0)
{
    /// <summary>The colour under its highlight or shadow.</summary>
    public Rgb Seen => PanelIcons.Mix(Colour, Wash, WashShare);
}

/// <summary>Colours down the shape to (<paramref name="X"/>, <paramref name="Y"/>), or round from there out to <paramref name="Radius"/>, as shares of the shape.</summary>
public sealed record ArtFill(bool Round, double X, double Y, double Radius, params ArtStop[] Stops);

/// <summary>One shape of a picture, in the screen's own pixels. <paramref name="Outline"/> ones have to stand out from the panel. With a Stroke only its line is drawn.</summary>
public sealed record ArtPart(string Data, ArtFill Fill, double Opacity = 1, double Stroke = 0, bool Outline = false);

/// <summary>A picture from back to front, and how far it reaches sideways, its glow included, from the left edge of its box.</summary>
public sealed record WeatherPicture(IReadOnlyList<ArtPart> Parts, double Left, double Right);

/// <summary>
/// The coloured weather pictures for the row, the card's lists and the card's large picture: Porta's own drawings, made
/// anew for each size. Edges are placed on whole pixels, and a detail that would be thinner than a pixel is left out.
/// Preview: design/WeatherIcons.preview.html. High contrast mode uses <see cref="WeatherShapes"/> instead.
/// </summary>
public static class WeatherArt
{
    /// <summary>The sizes on the row, in the card's lists and at the top of the card.</summary>
    public const double RowSize = 34, ListSize = 24, LargeSize = 96;

    /// <summary>Clear room between the row's picture and its text, and where that text starts from the left of the 18 px icon slot.</summary>
    public const double TextGap = 6, TextFrom = 32;

    /// <summary>A size in the screen's own pixels.</summary>
    public static int Pixels(double size, double scale) => Math.Max(1, (int)Math.Round(size * scale));

    /// <summary>
    /// Where the row's picture starts, in pixels from the slot's left edge: centred on the slot like the icons above it, or as
    /// many whole pixels further left as it takes to stay <see cref="TextGap"/> away from the text.
    /// </summary>
    public static int RowLeft(WeatherPicture picture, int pixels, double scale)
    {
        int centred = Centred(pixels, scale);
        return centred - Math.Max(0, (int)Math.Ceiling(centred + picture.Right - (TextFrom - TextGap) * scale));
    }

    /// <summary>The same from the top, and from the left when nothing is in the way.</summary>
    public static int Centred(int pixels, double scale) => (int)Math.Floor(PanelIcons.Slot / 2 * scale - pixels / 2.0);

    /// <summary>
    /// The picture for this weather. Colours that would not stand out from <paramref name="panel"/> move towards white or
    /// black as far as they must; highlights and shadows soften where that alone isn't enough.
    /// </summary>
    public static WeatherPicture For(WeatherKind kind, bool isDay, bool light, (Rgb Darkest, Rgb Lightest) panel, int pixels)
    {
        light = PanelIcons.UsesLight(panel, light);
        foreach (double depth in new[] { 1, 0.5 })
            if (new Painter(isDay, light, panel, pixels, depth).Paint(kind) is { } picture) return picture;
        return new Painter(isDay, light, panel, pixels, 0).Paint(kind)!;
    }

    private sealed class Painter(bool day, bool light, (Rgb Darkest, Rgb Lightest) panel, int px, double depth)
    {
        private readonly List<ArtPart> _parts = [];
        private readonly bool _large = px >= 80, _medium = px >= 28;
        private double _left = double.MaxValue, _right = double.MinValue;
        private bool _standsOut = true;

        private static readonly Rgb White = new(255, 255, 255), Shadow = PanelIcons.From(0x1B2A40);

        /// <summary>Null when a colour doesn't stand out under this depth of shading.</summary>
        public WeatherPicture? Paint(WeatherKind kind)
        {
            switch (kind)
            {
                case WeatherKind.Clear when day: Sun(.5, .5, _large ? .25 : .26, .49); break;
                case WeatherKind.Clear:
                    Moon(_large ? .05 : .01, _large ? .13 : .07, _large ? .74 : .86);
                    Star(.8, _large ? .2 : .17, _large ? .075 : .1);
                    if (_medium) Star(.94, .42, .055);
                    if (_large) { Star(.66, .33, .032); Star(.88, .72, .03); }
                    break;
                case WeatherKind.MostlySunny:
                    if (day) Sun(.42, .42, _large ? .225 : .235, .42);
                    else { Moon(.03, .05, .7); Star(.84, .16, _large ? .066 : .09); if (_large) Star(.95, .38, .036); }
                    Cloud(.46, .95, .54, Tone.Front);
                    break;
                case WeatherKind.PartlyCloudy:
                    if (day) Sun(.645, .355, _large ? .19 : .195, .355);
                    else { Moon(.36, .03, .6); Star(.13, .2, _large ? .055 : .08); if (_large) Star(.28, .09, .032); }
                    Cloud(.02, .92, .7, Tone.Front);
                    break;
                case WeatherKind.Fog: Cloud(.08, .6, .84, Tone.Front); FogBars(); break;
                case WeatherKind.Drizzle: Cloud(.34, .58, .64, Tone.Back); Cloud(.03, .7, .86, Tone.Front); Drop(.34, .75, .17); Drop(.62, .75, .17); break;
                case WeatherKind.Showers: Behind(); Cloud(.02, .71, .72, Tone.Front); Drop(.2, .75, .2); Drop(.4, .79, .2); Drop(.6, .75, .2); break;
                case WeatherKind.SnowShowers: Behind(); Cloud(.02, .7, .72, Tone.Front); Flake(.16, .84, .085); Flake(.39, .9, .085); Flake(.62, .84, .085); break;
                case WeatherKind.Rain: Cloud(.34, .55, .64, Tone.Back); Cloud(.03, .68, .88, Tone.Heavy); Drop(.22, .72, .2); Drop(.42, .78, .2); Drop(.62, .72, .2); Drop(.8, .77, .18); break;
                case WeatherKind.Snow: Cloud(.34, .55, .64, Tone.Back); Cloud(.03, .67, .88, Tone.Front); Flake(.2, .83, .09); Flake(.47, .89, .095); Flake(.75, .82, .09); break;
                case WeatherKind.HeavyRain:
                    Cloud(.34, .46, .64, Tone.Back); Cloud(.03, .57, .88, Tone.Heavy);
                    foreach (var (x, y) in new[] { (.17, .61), (.38, .61), (.59, .61), (.8, .61), (.27, .8), (.48, .8), (.69, .8) }) Drop(x, y, .17);
                    break;
                case WeatherKind.HeavySnow:
                    Cloud(.34, .46, .64, Tone.Back); Cloud(.03, .56, .88, Tone.Heavy);
                    foreach (var (x, y) in _medium ? new[] { (.13, .69), (.37, .7), (.61, .69), (.85, .7), (.25, .89), (.49, .9), (.73, .89) }
                                 : [(.16, .69), (.48, .69), (.8, .69), (.32, .9), (.64, .9)]) Flake(x, y, .078);
                    break;
                case WeatherKind.Storm: Cloud(.34, .52, .64, Tone.Back); Bolt(.47, .56, .42); Drop(.2, .7, .18); Drop(.78, .7, .18); Cloud(.03, .65, .88, Tone.Heavy); break;
                default: Cloud(.33, .62, .66, Tone.Back); Cloud(.02, .88, .8, Tone.Front); break;
            }
            return _standsOut || depth == 0 ? new(_parts, _left, _right) : null;

            void Behind()
            {
                if (day) Sun(.7, .3, .16, .295);
                else { Moon(.48, .02, .5); if (_medium) Star(.18, .14, .06); }
            }
        }

        // ---------- Pieces ----------

        private void Sun(double ux, double uy, double ur, double reach)
        {
            double x = Half(ux * px), y = Half(uy * px), r = ur * px, end = reach * px;
            Glow(x, y, end * 1.06, light ? 0xFFB52E : 0xFFC23A, light ? .34 : .36);
            int count = _large ? 16 : 8;
            double w = Math.Max(.72, r * (_large ? .075 : .135)), from = r + Math.Max(_large ? 0 : 1.1, r * .17);
            var rays = new StringBuilder();
            for (int i = 0; i < count; i++)
            {
                double a = i * 2 * Math.PI / count, to = i % 2 == 0 ? end : from + (end - from) * (_large ? .55 : .78);
                rays.Append($"M{At(x, y, a, from, -w)} L{At(x, y, a, to, -w * .45)} L{At(x, y, a, to, w * .45)} L{At(x, y, a, from, w)} Z ");
            }
            Grow(x - end, x + end);
            Outline(rays.ToString(), light ? Down(Edge(0, 0xC87300), Edge(1, 0xB86500)) : Down(Edge(0, 0xFFE07A), Edge(1, 0xFFB52E)));
            if (light) Outline(Oval(x, y, r + Math.Max(.5, r * .03)), Flat(Edge(0, 0xBF6B00))); // a thin darker rim: the disc itself is too bright to stand out
            const int Side = 0xD9690A;
            double disc = light ? r - Math.Max(.45, r * .03) : r, shade = (light ? .2 : .24) * depth;
            Add(Oval(x, y, disc), light
                ? Round(.34, .3, .78, Plain(0, 0xFFF3B8), Plain(.4, 0xFFD95C), Plain(.78, 0xFFC64C), Plain(1, 0xF0A02E))
                : Round(.34, .3, .78, Edge(0, 0xFFFAD6), Edge(.38, 0xFFE06A), Edge(.76, 0xFFC036, Side, .24), Edge(1, 0xF3931B, Side, .24)), outline: !light);
            // The shaded side, a crescent at the lower right.
            double q = r * (light ? .94 : 1);
            if (shade > 0) Add($"M{At(x, y, -.5, q, 0)} A{N(q)},{N(q)} 0 0 1 {At(x, y, 2.07, q, 0)} A{N(q * 1.5)},{N(q * 1.5)} 0 0 0 {At(x, y, -.5, q, 0)} Z", Flat(Plain(0, Side)), shade);
            if (r >= 6) Add(Oval(x - r * .34, y - r * .42, r * .3, r * .17, -38), Round(.5, .5, .5, new(0, White, .95), new(1, White, 0)));
            if (!_large) return;
            Add(Oval(x + r * .18, y + r * .2, r * .16, r * .1), Flat(Plain(0, 0xEBA32E)), .35);
            Add(Oval(x - r * .12, y + r * .46, r * .12, r * .07), Flat(Plain(0, 0xEBA32E)), .3);
            Add(Oval(x + r * .44, y - r * .12, r * .09, r * .06), Flat(Plain(0, 0xEBA32E)), .3);
        }

        /// <summary>The crescent is 48 units tall and about 47 wide.</summary>
        private void Moon(double ux, double uy, double size)
        {
            double k = size * px / 48, x = ux * px + 2.2 * k, y = uy * px;
            string P(double a, double b) => $"{N(x + a * k)},{N(y + b * k)}";
            const int Side = 0x6F6236;
            Glow(x + 19.8 * k, y + 24 * k, 26 * k, light ? 0xE3B23C : 0xFFF1B0, light ? .24 : .2);
            var crescent = $"M{P(18, 0)} A{N(24 * k)},{N(24 * k)} 0 1 0 {P(46, 32)} A{N(20.5 * k)},{N(20.5 * k)} 0 0 1 {P(18, 0)} Z";
            Grow(x - 1.4 * k, x + 46 * k);
            Add(crescent, light
                ? Round(.2, .36, .85, Plain(0, 0xFFF2BE), Plain(.45, 0xEFCB66), Plain(1, 0xC38F22))
                : Round(.2, .36, .85, Edge(0, 0xFFFDF0), Edge(.45, 0xF3E8BC, Side, .38), Edge(1, 0xBBA967, Side, .38)), outline: !light);
            // Towards the dark side.
            if (depth > 0) Add($"M{P(18, 0)} A{N(20.5 * k)},{N(20.5 * k)} 0 0 0 {P(46, 32)} C{P(21.4, 53.5)} {P(-6.6, 21.5)} {P(18, 0)} Z", Flat(Plain(0, light ? 0x8A5E0C : Side)), (light ? .3 : .38) * depth);
            foreach (var (cx, cy, cr) in new[] { (9.5, 21, 3.6), (17.5, 37, 4.6), (7.6, 32, 2), (30.5, 41, 2.7), (13.5, 12.5, 2), (24.5, 43.6, 1.5), (13.6, 28, 1.3) })
            {
                double r = cr * k, X = x + cx * k, Y = y + cy * k;
                if (r < .95) continue; // too small to be a crater
                Add(Oval(X, Y, r), Flat(Plain(0, light ? 0x9A6F16 : 0xA08F54)), _large ? light ? .6 : .72 : light ? .8 : .92);
                if (r >= 1.7) Add(Oval(X + r * .2, Y + r * .22, r * .74), Flat(Plain(0, light ? 0xDDB04A : 0xD9CB95)), .75);
            }
            if (!light) return;
            double line = Math.Max(1, 1.6 * k);
            Grow(x - 1.4 * k - line / 2, x + 46 * k + line / 2);
            Add(crescent, Flat(Edge(0, 0x98690F)), stroke: line, outline: true);
        }

        private void Star(double ux, double uy, double ur)
        {
            double x = Middle(ux * px), y = Middle(uy * px), r = Math.Max(1.9, ur * px), q = r * .14;
            if (r >= 3.4) Glow(x, y, r * 1.15, light ? 0xC99A2A : 0xFFF6CF, .4);
            Grow(x - r, x + r);
            Outline($"M{N(x)},{N(y - r)} Q{N(x + q)},{N(y - q)} {N(x + r)},{N(y)} Q{N(x + q)},{N(y + q)} {N(x)},{N(y + r)} Q{N(x - q)},{N(y + q)} {N(x - r)},{N(y)} Q{N(x - q)},{N(y - q)} {N(x)},{N(y - r)} Z",
                Flat(Edge(0, light ? 0x8F6A12 : 0xFFF8D8)));
        }

        private enum Tone { Front, Heavy, Back }

        /// <summary>A flat base and three puffs, 73.5 units wide, standing on <paramref name="ubase"/>.</summary>
        private void Cloud(double ux, double ubase, double uw, Tone tone)
        {
            double w = Math.Round(uw * px), x = Math.Round(ux * px), floor = Math.Round(ubase * px), k = w / 73.5;
            string X(double v) => N(x + (v - 5) * k);
            string Y(double v) => N(floor + (v - 50) * k);
            string A(double v) => $"{N(v * k)},{N(v * k)}";
            var (top, bottom) = (tone, day, light) switch
            {
                (Tone.Front, true, false) => (0xFBFDFF, 0xA9BAD1), (Tone.Front, true, true) => (0x788CA5, 0x4C6078),
                (Tone.Front, false, false) => (0xC3CEDF, 0x74869F), (Tone.Front, false, true) => (0x74869F, 0x435670),
                (Tone.Heavy, true, false) => (0xC6D2E1, 0x74879F), (Tone.Heavy, true, true) => (0x64778F, 0x38495F),
                (Tone.Heavy, false, false) => (0xA3B1C6, 0x5B6D86), (Tone.Heavy, false, true) => (0x5A6C84, 0x324258),
                (_, true, false) => (0xA9B8CC, 0x677A93), (_, true, true) => (0x62758C, 0x3C4E65),
                (_, false, false) => (0x8493AB, 0x4F6079), _ => (0x566880, 0x334359),
            };
            double shine = (light ? .36 : day ? .9 : .42) * (tone == Tone.Back ? .6 : 1) * depth, under = (light ? .34 : .3) * depth;
            Grow(x, x + w);
            // In light mode the shine works against the edge at the top; in dark mode the shadow does at the bottom.
            Outline($"M{X(18.5)},{Y(50)} H{X(64.5)} A{A(14)} 0 0 0 {X(65)},{Y(22.1)} A{A(20)} 0 0 0 {X(27)},{Y(17.5)} A{A(16.6)} 0 0 0 {X(18.5)},{Y(50)} Z",
                new(false, .12, 1, 0, light ? Edge(0, top, White, .3 * shine) : Edge(0, top), light ? Edge(1, bottom) : Edge(1, bottom, Shadow, under)));

            void Puff(double cx, double cy, double r, double a)
            {
                if (a > 0) Add(Oval(x + (cx - 5) * k, floor + (cy - 50) * k, r * k), Round(light ? .4 : .36, light ? .36 : .28, light ? .5 : .62, new(0, White, a), new(.5, White, a * .42), new(1, White, 0)));
            }
            // The soft shadow a puff throws on the one behind it, along its edge from one angle to another.
            void Crease(double cx, double cy, double r, double from, double to, double deep, double a)
            {
                if (a <= 0) return;
                (double X, double Y) On(double angle, double d) => (cx + d * Math.Cos(angle * Math.PI / 180), cy + d * Math.Sin(angle * Math.PI / 180));
                var (p, q, m) = (On(from, r), On(to, r), On((from + to) / 2, r + deep));
                Add($"M{X(p.X)},{Y(p.Y)} A{A(r)} 0 0 1 {X(q.X)},{Y(q.Y)} Q{X(2 * m.X - (p.X + q.X) / 2)},{Y(2 * m.Y - (p.Y + q.Y) / 2)} {X(p.X)},{Y(p.Y)} Z", Flat(Plain(0, 0x1D2B40)), a);
            }
            double dim = (light ? .26 : .17) * depth;
            Puff(64.3, 36, 13.4, shine * .6);
            if (w >= 20) Crease(45.2, 25.4, 19.8, -2, 58, 3.2, dim);
            Puff(45.2, 25.4, 19.4, shine);
            if (w >= 26) Crease(22.4, 33.6, 16.4, -72, 28, 2.6, dim);
            if (w >= 17) Puff(22.2, 33.7, 16, shine * .85);
            if (w >= 44) { Crease(43, 40, 11, -158, -22, 1.8, dim * .8); Puff(43, 40, 10.8, shine * .55); }
            if (under > 0) // the shaded underside
                Add($"M{X(5.6)},{Y(38)} C{X(20)},{Y(45)} {X(54)},{Y(45)} {X(78)},{Y(38)} A{A(14)} 0 0 1 {X(64.5)},{Y(50)} H{X(18.5)} A{A(16.6)} 0 0 1 {X(5.6)},{Y(38)} Z",
                    new(false, 0, 1, 0, new(0, Shadow, .04 * depth), new(1, Shadow, under)));
            if (_large && depth > 0)
                Add($"M{X(28.2)},{Y(17)} A{A(19)} 0 0 1 {X(50)},{Y(7)} A{A(21)} 0 0 0 {X(28.2)},{Y(17)} Z", Flat(new ArtStop(0, White)), (light ? .4 : day ? .9 : .4) * depth);
        }

        private void FogBars()
        {
            double h = Math.Max(2, Math.Round(.055 * px));
            var colours = light ? new[] { 0x6E8199, 0x70839A, 0x72859C } : [0xD3DDEA, 0xB4C2D5, 0x96A6BD];
            var bars = new[] { (.12, .66), (.24, .64), (.06, .54) };
            for (int i = 0; i < bars.Length; i++)
            {
                double x = Math.Round(bars[i].Item1 * px), w = Math.Round(bars[i].Item2 * px), y = Math.Round(.68 * px) + i * (h + Math.Max(1, Math.Round(.045 * px)));
                Grow(x, x + w);
                Outline($"M{N(x + h / 2)},{N(y)} H{N(x + w - h / 2)} A{N(h / 2)},{N(h / 2)} 0 0 1 {N(x + w - h / 2)},{N(y + h)} H{N(x + h / 2)} A{N(h / 2)},{N(h / 2)} 0 0 1 {N(x + h / 2)},{N(y)} Z", Flat(Edge(0, colours[i])));
            }
        }

        private void Drop(double ux, double uy, double uh)
        {
            double h = Math.Max(4.6, uh * px), k = h / 14.8, x = ux * px, y = uy * px, turn = 13 * Math.PI / 180;
            (double X, double Y) T(double a, double b) => (x + (a * Math.Cos(turn) - b * Math.Sin(turn)) * k, y + (a * Math.Sin(turn) + b * Math.Cos(turn)) * k);
            string P(double a, double b) => $"{N(T(a, b).X)},{N(T(a, b).Y)}";
            var middle = T(0, 10.2);
            Grow(middle.X - 4.6 * k, Math.Max(x, middle.X + 4.6 * k));
            Outline($"M{P(0, 0)} C{P(1.6, 4.4)} {P(4.6, 7)} {P(4.6, 10.2)} A{N(4.6 * k)},{N(4.6 * k)} 0 0 1 {P(-4.6, 10.2)} C{P(-4.6, 7)} {P(-1.6, 4.4)} {P(0, 0)} Z",
                light ? Down(Edge(0, 0x3E85CE), Edge(1, 0x1C5A9C)) : Down(Edge(0, 0xD3EAFF), Edge(.5, 0x82BCF5), Edge(1, 0x4A90DE)));
            var shine = T(-1.7, 9.6);
            if (h >= 9) Add(Oval(shine.X, shine.Y, 1.1 * k, 2.3 * k, 13), Flat(new ArtStop(0, White)), light ? .55 : .75);
        }

        private void Flake(double ux, double uy, double ur)
        {
            double r = Math.Max(2.5, ur * px), x = Middle(ux * px), y = Middle(uy * px), w = Math.Max(.52, r * .095);
            var data = new StringBuilder();
            for (int i = 0; i < 6; i++)
            {
                double a = i * Math.PI / 3 + Math.PI / 6;
                data.Append($"M{At(x, y, a, 0, -w)} L{At(x, y, a, r, -w)} L{At(x, y, a, r, w)} L{At(x, y, a, 0, w)} Z ");
                if (r < 5) continue;
                foreach (int s in new[] { 1, -1 })
                    data.Append($"M{At(x, y, a, r * .48, -w * s)} L{At(x, y, a, r * .83, -r * .36 * s)} L{At(x, y, a, r * .94, -r * .25 * s)} L{At(x, y, a, r * .68, w * .4 * s)} Z ");
            }
            if (r >= 5) data.Append(Oval(x, y, r * .2));
            Grow(x - r, x + r);
            Outline(data.ToString(), Flat(Edge(0, light ? 0x3F6C93 : 0xF4F9FF)));
        }

        private void Bolt(double ux, double uy, double uh)
        {
            double k = uh * px / 40, x = ux * px, y = uy * px;
            string P(double a, double b) => $"{N(x + a * k)},{N(y + b * k)}";
            if (px >= 36) Glow(x - k, y + 20 * k, 24 * k, light ? 0xE59A10 : 0xFFD65A, light ? .22 : .34);
            double shine = (light ? .15 : .6) * depth;
            Grow(x - 14 * k, x + 15 * k);
            Outline($"M{P(3, 0)} L{P(-14, 21)} L{P(-2, 21)} L{P(-9, 40)} L{P(15, 15)} L{P(2.5, 15)} L{P(11, 0)} Z", light
                ? Down(Edge(0, 0xB87408, White, shine), Edge(1, 0x9A5F06))
                : Down(Edge(0, 0xFFF3B0), Edge(.5, 0xFFD552), Edge(1, 0xF5A21E)));
            if (k >= .33 && shine > 0) Add($"M{P(3, 0)} L{P(-14, 21)} L{P(-8, 21)} L{P(7, 0)} Z", Flat(new ArtStop(0, White)), shine);
        }

        private void Glow(double x, double y, double r, int colour, double alpha)
        {
            var c = PanelIcons.From(colour);
            Grow(x - r, x + r);
            Add(Oval(x, y, r), Round(.5, .5, .5, new(0, c, alpha), new(.45, c, alpha * .55), new(1, c, 0)));
        }

        // ---------- Colours ----------

        private static ArtStop Plain(double at, int colour) => new(at, PanelIcons.From(colour));

        private ArtStop Edge(double at, int colour) => Edge(at, colour, default(Rgb), 0);

        private ArtStop Edge(double at, int colour, int wash, double share) => Edge(at, colour, PanelIcons.From(wash), share * depth);

        /// <summary>A colour that has to stand out from the panel, also under what is drawn over it.</summary>
        private ArtStop Edge(double at, int colour, Rgb wash, double share)
        {
            var stop = new ArtStop(at, PanelIcons.Fit(PanelIcons.From(colour), panel, light, PanelIcons.TargetContrast, wash, share), 1, wash, share);
            if (PanelIcons.Least(stop.Seen, panel) < PanelIcons.TargetContrast) _standsOut = false;
            return stop;
        }

        private static ArtFill Flat(ArtStop stop) => new(false, 0, 1, 0, stop);
        private static ArtFill Down(params ArtStop[] stops) => new(false, .2, 1, 0, stops);
        private static ArtFill Round(double x, double y, double radius, params ArtStop[] stops) => new(true, x, y, radius, stops);

        // ---------- Shapes ----------

        private void Add(string data, ArtFill fill, double opacity = 1, double stroke = 0, bool outline = false) =>
            _parts.Add(new("F1 " + data.TrimEnd(), fill, opacity, stroke, outline)); // F1: overlapping shapes add up instead of cutting holes

        private void Outline(string data, ArtFill fill) => Add(data, fill, outline: true);

        private void Grow(double left, double right) => (_left, _right) = (Math.Min(_left, left), Math.Max(_right, right));

        private static double Half(double v) => Math.Round(v * 2) / 2;

        private static double Middle(double v) => Math.Round(v - .5) + .5;

        private static string N(double v) => Math.Round(v, 2).ToString(CultureInfo.InvariantCulture);

        private static string Oval(double x, double y, double r) => Oval(x, y, r, r, 0);

        private static string Oval(double x, double y, double rx, double ry, double turn = 0)
        {
            double a = turn * Math.PI / 180, dx = rx * Math.Cos(a), dy = rx * Math.Sin(a);
            string arc = $"A{N(rx)},{N(ry)} {N(turn)} 1 1";
            return $"M{N(x - dx)},{N(y - dy)} {arc} {N(x + dx)},{N(y + dy)} {arc} {N(x - dx)},{N(y - dy)} Z";
        }

        /// <summary>A point <paramref name="along"/> a line from the middle at an angle, and <paramref name="beside"/> it.</summary>
        private static string At(double x, double y, double angle, double along, double beside) =>
            $"{N(x + along * Math.Cos(angle) - beside * Math.Sin(angle))},{N(y + along * Math.Sin(angle) + beside * Math.Cos(angle))}";
    }
}
