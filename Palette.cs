using System.Windows.Media;

namespace Ngu;

/// <summary>The four skins.</summary>
public enum Skin
{
    Dark,
    Light,
    Basic,
    Festive,
}

/// <summary>
/// Every colour and animation constant the widget draws with.
/// </summary>
/// <remarks>
/// A palette table rather than a theming system: adding a skin is adding one of
/// these. Digit colour is a hue *band* the number drifts across, which is what
/// lets the same code produce a flat single colour (a band of zero width) and
/// something that reads as fairy lights (a wide, fast one).
/// </remarks>
public sealed record Palette
{
    /// <summary>Seconds for a changed digit's pop to decay back to rest.</summary>
    public const double PopDecay = 0.34;

    public required Skin Skin { get; init; }
    public required string Name { get; init; }

    /// <summary>ABGR tint DWM lays over the blurred backdrop.</summary>
    public required uint Tint { get; init; }

    public required Color Magnitude { get; init; }
    public required Color Chrome { get; init; }

    /// <summary>Colour of the flare when the number gains a digit.</summary>
    public required Color Rollover { get; init; }

    // --- the digits ---------------------------------------------------------

    public required double HueBase { get; init; }
    /// <summary>Width of the hue band across the string. Zero is a flat colour.</summary>
    public required double HueSpread { get; init; }
    /// <summary>How fast the band travels along the digits.</summary>
    public required double HueDrift { get; init; }
    public required double Saturation { get; init; }
    public required double Lightness { get; init; }

    public double PopScale { get; init; } = 0.42;
    public double WaveAmplitude { get; init; } = 3.0;
    public double WaveSpeed { get; init; } = 2.0;
    public double WavePhase { get; init; } = 0.38;

    /// <summary>
    /// The colour of digit <paramref name="index"/> right now. A popping digit
    /// brightens as well as growing, so the change reads even at a glance.
    /// </summary>
    public Brush Ink(int index, double time, double pop)
    {
        var hue = HueBase + index * HueSpread + time * HueDrift * 60.0;
        var lightness = Math.Min(1.0, Lightness + pop * 0.28);
        return new SolidColorBrush(FromHsl(hue, Saturation, lightness));
    }

    private static Color FromHsl(double hue, double saturation, double lightness)
    {
        hue = ((hue % 360) + 360) % 360;
        var c = (1 - Math.Abs(2 * lightness - 1)) * saturation;
        var x = c * (1 - Math.Abs(hue / 60 % 2 - 1));
        var m = lightness - c / 2;

        var (r, g, b) = hue switch
        {
            < 60 => (c, x, 0.0),
            < 120 => (x, c, 0.0),
            < 180 => (0.0, c, x),
            < 240 => (0.0, x, c),
            < 300 => (x, 0.0, c),
            _ => (c, 0.0, x),
        };

        return Color.FromRgb(
            (byte)Math.Round((r + m) * 255),
            (byte)Math.Round((g + m) * 255),
            (byte)Math.Round((b + m) * 255));
    }

    public static Palette For(Skin skin) => skin switch
    {
        // Deep and cool. The default, and the one the acrylic flatters most.
        Skin.Dark => new Palette
        {
            Skin = Skin.Dark,
            Name = "Dark",
            Tint = 0x66101828,
            Magnitude = Color.FromRgb(0x9F, 0xB4, 0xE0),
            Chrome = Color.FromRgb(0xC8, 0xD4, 0xF0),
            Rollover = Color.FromRgb(0x8F, 0xC8, 0xFF),
            HueBase = 206,
            // Wide enough to actually read as a gradient across the number
            // rather than as one colour with a rounding error. At this
            // saturation it stays cool and pastel — the band is visible, not
            // rainbow.
            HueSpread = 34,
            HueDrift = 0.16,
            Saturation = 0.42,
            Lightness = 0.88,
        },

        // Frosted and bright. The ink has to go dark or it vanishes.
        Skin.Light => new Palette
        {
            Skin = Skin.Light,
            Name = "Light",
            Tint = 0x59E8EEFA,
            Magnitude = Color.FromRgb(0x44, 0x52, 0x78),
            Chrome = Color.FromRgb(0x2A, 0x33, 0x52),
            Rollover = Color.FromRgb(0x40, 0x70, 0xC0),
            HueBase = 218,
            HueSpread = 22,
            HueDrift = 0.10,
            Saturation = 0.50,
            Lightness = 0.24,
        },

        // Deliberately plain. No shimmer, no wave — a flat readout.
        Skin.Basic => new Palette
        {
            Skin = Skin.Basic,
            Name = "Basic",
            Tint = 0x77101012,
            Magnitude = Color.FromRgb(0xA0, 0xA0, 0xA8),
            Chrome = Color.FromRgb(0xC0, 0xC0, 0xC8),
            Rollover = Color.FromRgb(0xE0, 0xE0, 0xE8),
            HueBase = 0,
            HueSpread = 0,
            HueDrift = 0,
            Saturation = 0,
            Lightness = 0.94,
            WaveAmplitude = 0,
            PopScale = 0.24,
        },

        // Fairy lights: a wide, fast hue band over a deep green.
        Skin.Festive => new Palette
        {
            Skin = Skin.Festive,
            Name = "Festive",
            Tint = 0x6A0E2214,
            Magnitude = Color.FromRgb(0xE8, 0xC8, 0x7A),
            Chrome = Color.FromRgb(0xE8, 0xC8, 0x7A),
            Rollover = Color.FromRgb(0xFF, 0xD8, 0x80),
            HueBase = 0,
            // More than a full turn across a long number, which is the point:
            // every digit its own colour, like a string of lights.
            HueSpread = 64,
            HueDrift = 0.9,
            Saturation = 0.72,
            Lightness = 0.66,
            WaveAmplitude = 4.5,
            WaveSpeed = 2.6,
            PopScale = 0.5,
        },

        _ => For(Skin.Dark),
    };

    public Palette Next() => For((Skin)(((int)Skin + 1) % 4));
}
