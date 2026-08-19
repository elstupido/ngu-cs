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

    /// <summary>The base the number is written in. Ten unless a skin says otherwise.</summary>
    /// <remarks>
    /// <para>A display decision and nothing else. The number itself is a
    /// <see cref="System.Numerics.BigInteger"/> and has no base; the save stores
    /// it in decimal whatever is on screen, so a skin can be switched at any
    /// moment without touching the value; and the pace it grows at is left
    /// alone, because a skin must never move the game along faster or slower
    /// than another — that is what the difficulty setting is for.</para>
    ///
    /// <para>What does change is the digits, how many significant figures the
    /// mantissa can honestly carry (see <c>Naming.MostFigures</c>), and what the
    /// magnitude names mean. A tier stays three digits in whatever base, so
    /// under a hexadecimal skin Thousand is 1000 hex — four thousand and ninety
    /// six — and Million is the sixth digit, exactly as it is in decimal. Read
    /// the whole display in its own base and it composes.</para>
    ///
    /// <para>The artwork has to agree: anything above ten needs clips for the
    /// letters as well, and <c>art/sets.json</c> carries the same number so the
    /// builder knows how many to go looking for.</para>
    /// </remarks>
    public int Radix { get; init; } = 10;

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

        // Gold medallions, castles and crusader ships. Struck metal rather
        // than anything alive, so it barely moves.
        new Palette
        {
            Name = "Crusade",
            Art = "Crusade",
            Tint = 0x70120E08,
            Magnitude = Color.FromRgb(0xD8, 0xB0, 0x5C),
            Chrome = Color.FromRgb(0xD8, 0xB8, 0x70),
            Rollover = Color.FromRgb(0xFF, 0xC8, 0x60),
            HueBase = 42,
            HueSpread = 14,
            HueDrift = 0.08,
            Saturation = 0.62,
            Lightness = 0.62,
            WaveAmplitude = 1.4,
            PopScale = 0.22,
        },

        // Woven roots and leaves. Keyed off black at a much lower floor than
        // Cactus, because this art does not glow — see art/sets.json.
        new Palette
        {
            Name = "Root",
            Art = "Root",
            Tint = 0x6A101408,
            Magnitude = Color.FromRgb(0xA8, 0xB8, 0x78),
            Chrome = Color.FromRgb(0xC0, 0xC8, 0x98),
            Rollover = Color.FromRgb(0x9C, 0xD8, 0x70),
            HueBase = 84,
            HueSpread = 22,
            HueDrift = 0.10,
            Saturation = 0.40,
            Lightness = 0.66,
            // Growing things sway.
            WaveAmplitude = 3.2,
            WaveSpeed = 1.5,
            PopScale = 0.26,
        },

        // Cats.
        new Palette
        {
            Name = "Kitten",
            Art = "Kitten",
            Tint = 0x60181410,
            Magnitude = Color.FromRgb(0xE8, 0xC0, 0xA0),
            Chrome = Color.FromRgb(0xF0, 0xD8, 0xC0),
            Rollover = Color.FromRgb(0xFF, 0xC8, 0x90),
            HueBase = 28,
            HueSpread = 16,
            HueDrift = 0.12,
            Saturation = 0.45,
            Lightness = 0.78,
            WaveAmplitude = 2.6,
            PopScale = 0.34,
        },

        // Flags of the world as embroidered patches. The art is the whole point
        // here, so the chrome around it stays neutral and out of the way.
        new Palette
        {
            Name = "Flags",
            Art = "Flags",
            Tint = 0x66121620,
            Magnitude = Color.FromRgb(0xC8, 0xC4, 0xB0),
            Chrome = Color.FromRgb(0xDC, 0xD8, 0xC4),
            Rollover = Color.FromRgb(0xFF, 0xE0, 0x90),
            HueBase = 46,
            HueSpread = 16,
            HueDrift = 0.10,
            Saturation = 0.55,
            Lightness = 0.68,
            // Stitched cloth, so it moves — but a patch is stiff, not silk.
            WaveAmplitude = 2.2,
            PopScale = 0.30,
        },

        // A refinery at night: dark pipework picked out by small amber lamps.
        // Keyed off black at a floor of 12, lower than anything else here,
        // because the plant itself is barely brighter than the sky behind it.
        new Palette
        {
            Name = "Refinery",
            Art = "Refinery",
            Tint = 0x74100E0A,
            Magnitude = Color.FromRgb(0xD0, 0xA8, 0x60),
            Chrome = Color.FromRgb(0xC8, 0xB0, 0x88),
            Rollover = Color.FromRgb(0xFF, 0xB0, 0x40),
            HueBase = 34,
            HueSpread = 12,
            HueDrift = 0.06,
            Saturation = 0.50,
            Lightness = 0.58,
            // Heavy industry does not sway.
            WaveAmplitude = 0.8,
            PopScale = 0.20,
        },

        // Chrome and neon on a dancefloor. The one skin whose background had to
        // be cut out by shape rather than brightness — see art/sets.json.
        new Palette
        {
            Name = "Disco",
            Art = "Disco",
            Tint = 0x6C1A0E24,
            Magnitude = Color.FromRgb(0xD8, 0x90, 0xE8),
            Chrome = Color.FromRgb(0xE0, 0xB8, 0xF0),
            Rollover = Color.FromRgb(0xFF, 0x70, 0xE0),
            HueBase = 286,
            HueSpread = 40,
            HueDrift = 0.7,
            Saturation = 0.70,
            Lightness = 0.72,
            // The only skin that should look like it is dancing.
            WaveAmplitude = 4.0,
            WaveSpeed = 3.0,
            PopScale = 0.44,
        },

        // A city at night. Dark structure carried by lit windows, so the slab
        // stays deep and cool and lets the lights do the work.
        new Palette
        {
            Name = "City",
            Art = "City",
            Tint = 0x6C20120E,
            Magnitude = Color.FromRgb(0x94, 0xB0, 0xD8),
            Chrome = Color.FromRgb(0xB8, 0xC8, 0xE0),
            Rollover = Color.FromRgb(0x70, 0xC0, 0xFF),
            HueBase = 210,
            HueSpread = 24,
            HueDrift = 0.14,
            Saturation = 0.45,
            Lightness = 0.74,
            // Buildings do not sway.
            WaveAmplitude = 0.8,
            PopScale = 0.24,
        },

        // Candles, potions and grimoires, gilded.
        new Palette
        {
            Name = "Arcane",
            Art = "Arcane",
            Tint = 0x6E121810,
            Magnitude = Color.FromRgb(0xC8, 0xB0, 0x70),
            Chrome = Color.FromRgb(0xD8, 0xC8, 0x98),
            Rollover = Color.FromRgb(0xFF, 0xD8, 0x80),
            HueBase = 46,
            HueSpread = 20,
            HueDrift = 0.10,
            Saturation = 0.50,
            Lightness = 0.68,
            WaveAmplitude = 1.8,
            PopScale = 0.28,
        },

        // Stars and moons in gold on midnight blue.
        new Palette
        {
            Name = "Cosmos",
            Art = "Cosmos",
            Tint = 0x7024100C,
            Magnitude = Color.FromRgb(0xD0, 0xC0, 0x80),
            Chrome = Color.FromRgb(0xC8, 0xD0, 0xE8),
            Rollover = Color.FromRgb(0xFF, 0xE0, 0xA0),
            HueBase = 48,
            HueSpread = 26,
            HueDrift = 0.16,
            Saturation = 0.48,
            Lightness = 0.76,
            // Slow, like something very far away.
            WaveAmplitude = 2.0,
            WaveSpeed = 1.2,
            PopScale = 0.30,
        },

        // Sea creatures in gold-framed medallions.
        new Palette
        {
            Name = "Marine",
            Art = "Marine",
            Tint = 0x6E241A0C,
            Magnitude = Color.FromRgb(0x88, 0xB8, 0xD0),
            Chrome = Color.FromRgb(0xB0, 0xD0, 0xE0),
            Rollover = Color.FromRgb(0x70, 0xD0, 0xFF),
            HueBase = 198,
            HueSpread = 22,
            HueDrift = 0.14,
            Saturation = 0.48,
            Lightness = 0.74,
            // Things that swim.
            WaveAmplitude = 2.8,
            WaveSpeed = 1.4,
            PopScale = 0.30,
        },

        // Crocodiles, snakes and lizards.
        new Palette
        {
            Name = "Reptile",
            Art = "Reptile",
            Tint = 0x6C101C12,
            Magnitude = Color.FromRgb(0xA8, 0xC0, 0x78),
            Chrome = Color.FromRgb(0xC0, 0xD0, 0x98),
            Rollover = Color.FromRgb(0xA0, 0xE0, 0x60),
            HueBase = 86,
            HueSpread = 20,
            HueDrift = 0.08,
            Saturation = 0.46,
            Lightness = 0.68,
            // Cold-blooded. Barely bothers.
            WaveAmplitude = 1.4,
            WaveSpeed = 1.1,
            PopScale = 0.24,
        },

        // Clusters of eyes.
        new Palette
        {
            Name = "Eyes",
            Art = "Eyes",
            Tint = 0x720E1810,
            Magnitude = Color.FromRgb(0xB0, 0xD0, 0x70),
            Chrome = Color.FromRgb(0xC8, 0xD8, 0x90),
            Rollover = Color.FromRgb(0xC0, 0xFF, 0x60),
            HueBase = 78,
            HueSpread = 18,
            HueDrift = 0.06,
            Saturation = 0.55,
            Lightness = 0.66,
            // Slow, and not quite still. Anything brisker reads as cheerful.
            WaveAmplitude = 2.2,
            WaveSpeed = 0.8,
            PopScale = 0.26,
        },

        // Waterfalls, canyons, forest.
        new Palette
        {
            Name = "Land",
            Art = "Land",
            Tint = 0x6A141814,
            Magnitude = Color.FromRgb(0xC0, 0xC0, 0x98),
            Chrome = Color.FromRgb(0xD8, 0xD4, 0xB8),
            Rollover = Color.FromRgb(0xE0, 0xD0, 0x90),
            HueBase = 62,
            HueSpread = 24,
            HueDrift = 0.10,
            Saturation = 0.40,
            Lightness = 0.70,
            // Rock does not sway.
            WaveAmplitude = 0.8,
            PopScale = 0.22,
        },

        // Flat-earth discs, oceans pouring off the edge.
        new Palette
        {
            Name = "Flat",
            Art = "Flat",
            Tint = 0x6C2A1C0E,
            Magnitude = Color.FromRgb(0x90, 0xC0, 0xD8),
            Chrome = Color.FromRgb(0xB8, 0xD4, 0xE4),
            Rollover = Color.FromRgb(0x80, 0xD8, 0xFF),
            HueBase = 202,
            HueSpread = 24,
            HueDrift = 0.12,
            Saturation = 0.46,
            Lightness = 0.74,
            // Oceans pour off the rim, so it drifts rather than sits.
            WaveAmplitude = 2.6,
            WaveSpeed = 1.2,
            PopScale = 0.28,
        },

        // Floating island worlds.
        new Palette
        {
            Name = "Surreal",
            Art = "Surreal",
            Tint = 0x6A281C10,
            Magnitude = Color.FromRgb(0x9C, 0xC4, 0xD4),
            Chrome = Color.FromRgb(0xC0, 0xD8, 0xE4),
            Rollover = Color.FromRgb(0x90, 0xD0, 0xFF),
            HueBase = 208,
            HueSpread = 28,
            HueDrift = 0.16,
            Saturation = 0.44,
            Lightness = 0.76,
            WaveAmplitude = 3.0,
            WaveSpeed = 1.0,
            PopScale = 0.30,
        },

        // White wake trails strung with gems. No idle clips.
        new Palette
        {
            Name = "Wake",
            Art = "Wake",
            Tint = 0x6E241810,
            Magnitude = Color.FromRgb(0xC8, 0xD8, 0xE8),
            Chrome = Color.FromRgb(0xE0, 0xE8, 0xF0),
            Rollover = Color.FromRgb(0xA0, 0xE0, 0xFF),
            HueBase = 196,
            HueSpread = 34,
            HueDrift = 0.30,
            Saturation = 0.40,
            Lightness = 0.84,
            // Drawn by something moving through water.
            WaveAmplitude = 3.4,
            WaveSpeed = 1.6,
            PopScale = 0.34,
        },

        // Enamelled teal numerals with hats, moons and hanging lanterns. The
        // slab goes teal to match rather than to contrast: the art is one strong
        // colour and a neutral backdrop made it look like a sticker.
        new Palette
        {
            Name = "Wizard",
            Art = "Wizard",
            Tint = 0x681E1A08,
            Magnitude = Color.FromRgb(0x7C, 0xD8, 0xD0),
            Chrome = Color.FromRgb(0xA0, 0xE0, 0xD8),
            Rollover = Color.FromRgb(0x60, 0xF0, 0xE0),
            HueBase = 174,
            HueSpread = 22,
            HueDrift = 0.14,
            Saturation = 0.52,
            Lightness = 0.72,
            WaveAmplitude = 2.8,
            WaveSpeed = 1.3,
            PopScale = 0.32,
        },

        // Snakes coiled into numerals.
        new Palette
        {
            Name = "Snake",
            Art = "Snake",
            Tint = 0x6A0A1610,
            Magnitude = Color.FromRgb(0xB8, 0xC0, 0x70),
            Chrome = Color.FromRgb(0xC8, 0xCC, 0x90),
            Rollover = Color.FromRgb(0x9C, 0xE0, 0x50),
            HueBase = 76,
            HueSpread = 20,
            HueDrift = 0.12,
            Saturation = 0.50,
            Lightness = 0.62,
            // The widest wave and the longest phase of any skin. Everything
            // else here uses the wave as a drift; this one is the only art
            // where a travelling ripple along the row is what the subject
            // actually does.
            WaveAmplitude = 4.0,
            WaveSpeed = 1.8,
            WavePhase = 0.55,
            PopScale = 0.26,
        },

        // Stone keeps with lit windows, banners and knights on the battlements.
        new Palette
        {
            Name = "Castle",
            Art = "Castle",
            Tint = 0x6C1C1614,
            Magnitude = Color.FromRgb(0xC8, 0xB4, 0x8C),
            Chrome = Color.FromRgb(0xD4, 0xC4, 0xA4),
            Rollover = Color.FromRgb(0xFF, 0xC0, 0x70),
            HueBase = 38,
            HueSpread = 12,
            HueDrift = 0.06,
            Saturation = 0.34,
            Lightness = 0.70,
            // Masonry does not sway. Nearly all of the motion here is the pop.
            WaveAmplitude = 1.0,
            WaveSpeed = 1.2,
            PopScale = 0.24,
        },

        // Wrestlers under wooden arches, purple curtains and cherry blossom.
        new Palette
        {
            Name = "Sumo",
            Art = "Sumo",
            Tint = 0x6A18121E,
            Magnitude = Color.FromRgb(0xE8, 0xA8, 0xB8),
            Chrome = Color.FromRgb(0xF0, 0xC8, 0xD0),
            Rollover = Color.FromRgb(0xFF, 0xB0, 0x60),
            HueBase = 340,
            HueSpread = 18,
            HueDrift = 0.10,
            Saturation = 0.42,
            Lightness = 0.74,
            // The biggest pop in the set, against the smallest drift. Weight
            // that moves suddenly reads as weight; weight that sways does not.
            WaveAmplitude = 2.2,
            WaveSpeed = 1.1,
            PopScale = 0.38,
        },

        // Server halls, counted the way a machine would count them. The only
        // skin that changes what the number *says* rather than how it looks:
        // sixteen digits, so the clips run 0 to F and wrap F to 0, and the
        // magnitude names step every three hex digits instead of every three
        // decimal ones. The art is dark — racks and cable trays — so it takes
        // Ferro's light slab rather than the dark one every other skin uses.
        new Palette
        {
            Name = "Hex",
            Art = "Hex",
            Radix = 16,
            Tint = 0x5CEDE6DA,
            Magnitude = Color.FromRgb(0x2E, 0x3A, 0x44),
            Chrome = Color.FromRgb(0x1E, 0x28, 0x30),
            Rollover = Color.FromRgb(0x1E, 0x9A, 0xD6),
            HueBase = 200,
            HueSpread = 10,
            HueDrift = 0.10,
            Saturation = 0.45,
            Lightness = 0.28,
            // Machinery does not sway. The pop stays, because a rack of servers
            // lighting up is exactly the kind of thing that should.
            WaveAmplitude = 1.2,
            WaveSpeed = 1.4,
            PopScale = 0.30,
        },

        // Spiked black ferrofluid — and the only art here that is darker than
        // the widget, so the slab is inverted to suit it. Black digits on a dark
        // backdrop are invisible however cleanly they key, and no amount of
        // lifting fixes art whose whole subject is being black.
        new Palette
        {
            Name = "Ferro",
            Art = "Ferro",
            Tint = 0x5CF2DEE4,
            Magnitude = Color.FromRgb(0x3A, 0x34, 0x48),
            Chrome = Color.FromRgb(0x26, 0x22, 0x32),
            Rollover = Color.FromRgb(0x6A, 0x48, 0xB0),
            HueBase = 268,
            HueSpread = 18,
            HueDrift = 0.12,
            Saturation = 0.35,
            Lightness = 0.22,
            // It is a liquid, whatever it looks like.
            WaveAmplitude = 3.0,
            PopScale = 0.34,
        },

        // Racetracks from above, with cars going round them.
        new Palette
        {
            Name = "Track",
            Art = "Track",
            Tint = 0x6E1C1816,
            Magnitude = Color.FromRgb(0xDC, 0xD4, 0xAC),
            Chrome = Color.FromRgb(0xD4, 0xD4, 0xD8),
            Rollover = Color.FromRgb(0xFF, 0xE0, 0x60),
            HueBase = 52,
            HueSpread = 14,
            HueDrift = 0.10,
            Saturation = 0.45,
            Lightness = 0.74,
            // Laid tarmac. It does not move; the cars on it do.
            WaveAmplitude = 1.2,
            PopScale = 0.26,
        },

        // Sandcastles.
        new Palette
        {
            Name = "Sand",
            Art = "Sand",
            Tint = 0x6612202A,
            Magnitude = Color.FromRgb(0xD4, 0xB4, 0x84),
            Chrome = Color.FromRgb(0xE0, 0xC8, 0xA0),
            Rollover = Color.FromRgb(0xFF, 0xD0, 0x90),
            HueBase = 36,
            HueSpread = 16,
            HueDrift = 0.08,
            Saturation = 0.42,
            Lightness = 0.68,
            WaveAmplitude = 1.6,
            PopScale = 0.28,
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
