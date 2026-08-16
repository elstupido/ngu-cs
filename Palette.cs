using System.Windows.Media;

namespace Ngu;

/// <summary>
/// Everything one skin decides: how the slab is tinted, how the digits move, and
/// which artwork they are drawn with.
/// </summary>
/// <remarks>
/// <para><b>To add a skin, add one entry to <see cref="All"/>.</b> Nothing else
/// needs touching — the right-click cycle, the tinting and the art loading all
/// read from that array.</para>
///
/// <para>Digit colour is a hue <i>band</i> the number drifts across, which is
/// what lets one piece of code produce a flat single colour (a band of zero
/// width) and something that reads as fairy lights (a wide, fast one). It only
/// applies to skins drawn as type — see <see cref="Art"/>.</para>
/// </remarks>
public sealed record Palette
{
    /// <summary>Seconds for a changed digit's pop to decay back to rest.</summary>
    public const double PopDecay = 0.34;

    /// <summary>Shown in the title bar, and what a save file will store.</summary>
    public required string Name { get; init; }

    /// <summary>ABGR tint DWM lays over the blurred backdrop.</summary>
    public required uint Tint { get; init; }

    public required Color Magnitude { get; init; }
    public required Color Chrome { get; init; }

    /// <summary>Colour of the flare when the number gains a digit.</summary>
    public required Color Rollover { get; init; }

    /// <summary>
    /// Folder under <c>Assets/Digits</c> holding this skin's digit artwork, or
    /// null to draw the digits as type.
    /// </summary>
    /// <remarks>
    /// A set is ten folders, <c>0</c> to <c>9</c>, each a numbered frame
    /// sequence — and each clip is a <i>transition</i>, running from its own
    /// digit to the next. Install one with <c>tools\import-digit.ps1</c>.
    ///
    /// When a skin has art, the hue and lightness settings below stop applying:
    /// the pictures carry their own colour. The pop and the wave still do, since
    /// those are transforms rather than paint.
    ///
    /// A missing or half-finished set degrades to type, digit by digit, rather
    /// than to nothing — so a set can be dropped in one digit at a time.
    /// </remarks>
    public string? Art { get; init; }

    // --- the digits, when drawn as type -------------------------------------

    public required double HueBase { get; init; }
    /// <summary>Width of the hue band across the string. Zero is a flat colour.</summary>
    public required double HueSpread { get; init; }
    /// <summary>How fast the band travels along the digits.</summary>
    public required double HueDrift { get; init; }
    public required double Saturation { get; init; }
    public required double Lightness { get; init; }

    // --- motion, which applies however the digits are drawn -----------------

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

    // ========================================================================
    //  The skins. Add yours to this array and it appears in the cycle.
    // ========================================================================

    public static readonly IReadOnlyList<Palette> All =
    [
        // Neon cactus. Brings its own digits, so the hue settings below are
        // inert — they are kept only so it still works if the art goes missing.
        new Palette
        {
            Name = "Cactus",
            Art = "Cactus",
            Tint = 0x66101C14,
            Magnitude = Color.FromRgb(0x9C, 0xE8, 0xA8),
            Chrome = Color.FromRgb(0xBC, 0xE8, 0xC0),
            Rollover = Color.FromRgb(0x7C, 0xFF, 0x9A),
            HueBase = 120,
            HueSpread = 20,
            HueDrift = 0.2,
            Saturation = 0.55,
            Lightness = 0.72,
            WaveAmplitude = 2.0,
            PopScale = 0.28,
        },

        // Burning stone. Chroma-keyed off magenta rather than luma-keyed, so
        // the smoke survives — see tools\import-digit.ps1.
        new Palette
        {
            Name = "Ember",
            Art = "Ember",
            Tint = 0x6E1A0C08,
            Magnitude = Color.FromRgb(0xF0, 0x9A, 0x54),
            Chrome = Color.FromRgb(0xF0, 0xB0, 0x78),
            Rollover = Color.FromRgb(0xFF, 0x8C, 0x30),
            HueBase = 24,
            HueSpread = 18,
            HueDrift = 0.3,
            Saturation = 0.80,
            Lightness = 0.60,
            // The art already writhes. Adding a wave on top reads as the whole
            // number wobbling rather than as flame.
            WaveAmplitude = 0,
            PopScale = 0.22,
        },

        // Enamel and gold, southwestern. Chroma-keyed off a different magenta
        // to Ember's — the key colour is per-set, not a constant.
        new Palette
        {
            Name = "Fiesta",
            Art = "Fiesta",
            Tint = 0x6C141C22,
            Magnitude = Color.FromRgb(0xE6, 0xC0, 0x74),
            Chrome = Color.FromRgb(0xE6, 0xC8, 0x8C),
            Rollover = Color.FromRgb(0xFF, 0xD2, 0x7A),
            HueBase = 40,
            HueSpread = 26,
            HueDrift = 0.14,
            Saturation = 0.60,
            Lightness = 0.70,
            // Solid enamel plaques rather than anything living, so they get a
            // little more movement than the fire does.
            WaveAmplitude = 2.4,
            PopScale = 0.30,
        },

        // Deep and cool. Type, and the one the acrylic flatters most.
        new Palette
        {
            Name = "Dark",
            Tint = 0x66101828,
            Magnitude = Color.FromRgb(0x9F, 0xB4, 0xE0),
            Chrome = Color.FromRgb(0xC8, 0xD4, 0xF0),
            Rollover = Color.FromRgb(0x8F, 0xC8, 0xFF),
            HueBase = 206,
            HueSpread = 34,
            HueDrift = 0.16,
            Saturation = 0.42,
            Lightness = 0.88,
        },

        // Frosted and bright. The ink has to go dark or it vanishes.
        new Palette
        {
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
        new Palette
        {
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
        new Palette
        {
            Name = "Festive",
            Tint = 0x6A0E2214,
            Magnitude = Color.FromRgb(0xE8, 0xC8, 0x7A),
            Chrome = Color.FromRgb(0xE8, 0xC8, 0x7A),
            Rollover = Color.FromRgb(0xFF, 0xD8, 0x80),
            HueBase = 0,
            HueSpread = 64,
            HueDrift = 0.9,
            Saturation = 0.72,
            Lightness = 0.66,
            WaveAmplitude = 4.5,
            WaveSpeed = 2.6,
            PopScale = 0.5,
        },
    ];

    public static Palette Default => All[0];

    /// <summary>The next skin in the cycle, wrapping.</summary>
    /// <remarks>
    /// Counted from <see cref="All"/> rather than a hardcoded number, which is
    /// what stops a new skin being added and silently never reached.
    /// </remarks>
    public Palette Next()
    {
        var i = 0;
        for (var n = 0; n < All.Count; n++)
        {
            if (ReferenceEquals(All[n], this))
            {
                i = n;
                break;
            }
        }
        return All[(i + 1) % All.Count];
    }

    public static Palette ByName(string name) =>
        All.FirstOrDefault(p => p.Name == name) ?? Default;
}
