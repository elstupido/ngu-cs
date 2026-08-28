using System.Windows.Media;

namespace Ngu;

/// <summary>
/// Everything one skin decides: how the slab is tinted, how the digits move, and
/// which artwork they are drawn with.
/// </summary>
/// <remarks>
/// <para><b>To add a skin, add one entry to <see cref="All"/>.</b> Nothing else
/// needs touching — the menu, the tinting and the art loading all read from
/// that array. A new skin arrives <i>locked</i>, priced at one prestige; if it
/// should be free from the start, add its name to the starter list in
/// <see cref="Progression"/> as well.</para>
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

    /// <summary>
    /// Drawn by the ear rather than by digits: the scope draws the number in
    /// this style, and null means the ordinary digits do.
    /// </summary>
    /// <remarks>
    /// <para>These were a mode of their own once, cycled from the title bar
    /// alongside the clock, and being a mode meant fighting one: turning the
    /// scope on turned the clock off, and neither had anything to do with the
    /// other. They are not modes. They are ways of drawing the number, which
    /// is the one thing a skin already decides -- so they are skins, they are
    /// unlocked like skins, and the display has one fewer state to reason
    /// about.</para>
    ///
    /// <para>A skin that sets this asks for the ear to be open while it is
    /// worn; see <c>Listening</c>. Nothing else about it is special, and
    /// <see cref="Art"/> and the hue settings are inert here for the same
    /// reason they are inert for each other -- something else is doing the
    /// drawing.</para>
    /// </remarks>
    internal Marks? Wave { get; init; }

    /// <summary>
    /// The id of the achievement that grants this skin, or null when a credit
    /// buys it like any other.
    /// </summary>
    /// <remarks>
    /// <para>A skin named here is <b>not for sale at any price</b>. No number of
    /// banked credits will open it and the gallery will not pretend otherwise;
    /// it arrives the moment its achievement is earned and not before.</para>
    ///
    /// <para>One skin uses this, and it is the right one: Hex is the only skin
    /// that changes what the number <i>says</i> rather than how it looks, so it
    /// reads as a reward for having gone a very long way rather than as one
    /// more thing in the shop.</para>
    /// </remarks>
    public string? Award { get; init; }

    /// <summary>
    /// The id of the <see cref="Ngu.Pack"/> this skin came in, or null for a skin
    /// that ships with the game.
    /// </summary>
    /// <remarks>
    /// <para>A skin named to a pack is <b>not for sale at any price the game
    /// charges</b>, the same way an <see cref="Award"/> skin is not: no number of
    /// banked credits opens it, because the money it wants is not credits.
    /// Selling somebody a skin and then asking them to prestige for it as well
    /// would be charging twice for one thing.</para>
    ///
    /// <para>Its art lives under <c>Assets/Packs/&lt;pack&gt;/Digits</c> rather
    /// than beside the base game's, which is what lets the pack be a depot of
    /// its own that only its owners download. <see cref="Art"/> still names the
    /// folder; the pack decides which tree it is in.</para>
    /// </remarks>
    public string? Pack { get; init; }

    /// <summary>
    /// Which shelf of the gallery this skin lives on.
    /// </summary>
    /// <remarks>
    /// <para>Grouping, and nothing else — it has no bearing on what a skin
    /// costs, how it is unlocked or how it is drawn. The gallery's rail is
    /// built from the distinct values found here, in the order they first
    /// appear in <see cref="All"/>, so a new shelf is one new constant and one
    /// new skin and the rail grows itself.</para>
    ///
    /// <para>Defaulted rather than required, because the promise at the top of
    /// this file is that adding a skin means adding one entry. A skin that
    /// says nothing lands in <see cref="Shelves.Oddments"/>, which is a real
    /// shelf a player can find — the failure mode of forgetting is a skin in
    /// slightly the wrong company, not a skin nobody can see.</para>
    ///
    /// <para><b>Ignored entirely when <see cref="Pack"/> is set.</b> A pack's
    /// skins get a rail row of their own, named after the pack, because that
    /// row doubles as the pack's shop window.</para>
    /// </remarks>
    public string Shelf { get; init; } = Shelves.Oddments;

    /// <summary>The shelves the gallery groups skins onto.</summary>
    /// <remarks>
    /// Constants rather than an enum because the value <i>is</i> the rail's
    /// label. An enum would need a switch somewhere to spell "Odds &amp; Ends",
    /// and that switch would have to live in the gallery — which would mean a
    /// new shelf could not be added from this file alone.
    /// </remarks>
    public static class Shelves
    {
        public const string Creatures = "Creatures";
        public const string Places = "Places";
        public const string Oddments = "Odds & Ends";
        public const string Holidays = "Holidays";
        public const string Plain = "Plain";
    }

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

    /// <summary>
    /// The same colour with its hue turned by <paramref name="degrees"/> and
    /// its lightness lifted by <paramref name="lift"/>.
    /// </summary>
    /// <remarks>
    /// For the scope, which walks the hue on every beat. Turning the skin's own
    /// accent rather than picking from a list is what keeps a Cactus looking
    /// like a Cactus while it does it: the colour moves around the wheel from
    /// wherever the skin put it, and a skin whose accent is nearly grey stays
    /// nearly grey, because turning the hue of something unsaturated barely
    /// changes it. That is the correct answer rather than a limitation.
    /// </remarks>
    public static Color Turn(Color colour, double degrees, double lift)
    {
        var r = colour.R / 255.0;
        var g = colour.G / 255.0;
        var b = colour.B / 255.0;

        var high = Math.Max(r, Math.Max(g, b));
        var low = Math.Min(r, Math.Min(g, b));
        var span = high - low;

        var lightness = (high + low) / 2;

        var saturation = span == 0
            ? 0
            : span / (1 - Math.Abs((2 * lightness) - 1));

        double hue;
        if (span == 0)
        {
            hue = 0;
        }
        else if (high == r)
        {
            hue = 60 * (((g - b) / span) % 6);
        }
        else if (high == g)
        {
            hue = 60 * (((b - r) / span) + 2);
        }
        else
        {
            hue = 60 * (((r - g) / span) + 4);
        }

        return FromHsl(hue + degrees, saturation, Math.Clamp(lightness + lift, 0, 1));
    }

    // ========================================================================
    //  The skins. Add yours to this array and it appears in the menu.
    // ========================================================================

    public static readonly IReadOnlyList<Palette> All =
    [
        // Neon cactus. Brings its own digits, so the hue settings below are
        // inert — they are kept only so it still works if the art goes missing.
        new Palette
        {
            Name = "Cactus",
            Shelf = Shelves.Oddments,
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
            Shelf = Shelves.Oddments,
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
            Shelf = Shelves.Oddments,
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
            Shelf = Shelves.Oddments,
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
            Shelf = Shelves.Oddments,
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
            Shelf = Shelves.Creatures,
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
            Shelf = Shelves.Oddments,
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
            Shelf = Shelves.Places,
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
            Shelf = Shelves.Places,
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
            Shelf = Shelves.Places,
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
            Shelf = Shelves.Oddments,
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
            Shelf = Shelves.Oddments,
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
            Shelf = Shelves.Creatures,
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
            Shelf = Shelves.Creatures,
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
            Shelf = Shelves.Creatures,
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
            Shelf = Shelves.Places,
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
            Shelf = Shelves.Places,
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
            Shelf = Shelves.Places,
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
            Shelf = Shelves.Oddments,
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
            Shelf = Shelves.Oddments,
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
            Shelf = Shelves.Creatures,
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
            Shelf = Shelves.Places,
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
            Shelf = Shelves.Places,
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
            Shelf = Shelves.Places,
            Art = "Hex",
            Radix = 16,

            // Earned at the summit, never bought. See Award.
            Award = "ACH_MILLINILLION",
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

        // Donuts. Pink frosting, chocolate glaze, sprinkles.
        new Palette
        {
            Name = "Donut",
            Shelf = Shelves.Oddments,
            Art = "Donut",
            Tint = 0x66141C2A,
            Magnitude = Color.FromRgb(0xF0, 0xC0, 0xC8),
            Chrome = Color.FromRgb(0xF0, 0xD0, 0xC0),
            Rollover = Color.FromRgb(0xFF, 0xA8, 0xC0),
            HueBase = 340,
            HueSpread = 24,
            HueDrift = 0.14,
            Saturation = 0.48,
            Lightness = 0.76,
            // Squashy. A donut is the most poppable object in the project.
            WaveAmplitude = 2.4,
            WaveSpeed = 1.4,
            PopScale = 0.44,
        },

        // Sheet ghosts, one per digit, eye holes and all.
        new Palette
        {
            Name = "Ghost",
            Shelf = Shelves.Creatures,
            Art = "Ghost",
            Tint = 0x70201612,
            Magnitude = Color.FromRgb(0xC8, 0xD0, 0xDC),
            Chrome = Color.FromRgb(0xD8, 0xDC, 0xE4),
            Rollover = Color.FromRgb(0xB0, 0xE8, 0xFF),
            HueBase = 210,
            HueSpread = 12,
            HueDrift = 0.08,
            Saturation = 0.20,
            Lightness = 0.82,
            // The one skin where the wave is the whole point: a ghost hovers.
            // Wide, slow, and long in phase, so the row undulates.
            WaveAmplitude = 4.4,
            WaveSpeed = 1.0,
            WavePhase = 0.6,
            PopScale = 0.26,
        },

        // Translucent gummy candy in rainbow stripes.
        new Palette
        {
            Name = "Gummy",
            Shelf = Shelves.Oddments,
            Art = "Gummy",
            Tint = 0x68120E1C,
            Magnitude = Color.FromRgb(0xE8, 0xC8, 0x88),
            Chrome = Color.FromRgb(0xE8, 0xD8, 0xA8),
            Rollover = Color.FromRgb(0xFF, 0xD8, 0x60),
            HueBase = 20,
            HueSpread = 40,
            HueDrift = 0.20,
            Saturation = 0.55,
            Lightness = 0.72,
            // Candy bounces nearly as hard as donuts squash.
            WaveAmplitude = 3.0,
            WaveSpeed = 1.7,
            PopScale = 0.40,
        },

        // Impasto paint, a dozen colours a stroke.
        new Palette
        {
            Name = "Paint",
            Shelf = Shelves.Oddments,
            Art = "Paint",
            Tint = 0x681A1A1E,
            Magnitude = Color.FromRgb(0xD8, 0xC8, 0xB8),
            Chrome = Color.FromRgb(0xE0, 0xD4, 0xC8),
            Rollover = Color.FromRgb(0xFF, 0xB8, 0x70),
            HueBase = 30,
            HueSpread = 30,
            HueDrift = 0.16,
            Saturation = 0.50,
            Lightness = 0.70,
            WaveAmplitude = 2.2,
            WaveSpeed = 1.3,
            PopScale = 0.30,
        },

        // Skyscrapers bent into numerals, blue glass and steel.
        new Palette
        {
            Name = "Towers",
            Shelf = Shelves.Places,
            Art = "Towers",
            Tint = 0x6C1E1610,
            Magnitude = Color.FromRgb(0x9C, 0xC0, 0xD8),
            Chrome = Color.FromRgb(0xB8, 0xD0, 0xE0),
            Rollover = Color.FromRgb(0x70, 0xC8, 0xFF),
            HueBase = 205,
            HueSpread = 14,
            HueDrift = 0.08,
            Saturation = 0.42,
            Lightness = 0.68,
            // Castle's rule, only more so: buildings do not sway, and a
            // skyscraper that visibly did would be a structural emergency.
            WaveAmplitude = 0.8,
            WaveSpeed = 1.1,
            PopScale = 0.22,
        },

        // A sauropod curled into each numeral. Its beats: the breath, the rear.
        new Palette
        {
            Name = "Sauropod",
            Shelf = Shelves.Creatures,
            Art = "Sauropod",
            Tint = 0x680E1A10,
            Magnitude = Color.FromRgb(0xB0, 0xC0, 0x94),
            Chrome = Color.FromRgb(0xC4, 0xCC, 0xA8),
            Rollover = Color.FromRgb(0xA8, 0xE0, 0x88),
            HueBase = 90,
            HueSpread = 14,
            HueDrift = 0.08,
            Saturation = 0.34,
            Lightness = 0.66,
            // The idle is the breath, so the wave breathes: wide and the
            // slowest in the project.
            WaveAmplitude = 3.6,
            WaveSpeed = 0.8,
            WavePhase = 0.5,
            PopScale = 0.26,
        },

        // Stegosaurs. The plates flush orange; the rollover borrows the colour.
        new Palette
        {
            Name = "Stego",
            Shelf = Shelves.Creatures,
            Art = "Stego",
            Tint = 0x660C1C24,
            Magnitude = Color.FromRgb(0xC8, 0xC0, 0x84),
            Chrome = Color.FromRgb(0xD0, 0xC8, 0x9C),
            Rollover = Color.FromRgb(0xFF, 0x9C, 0x48),
            HueBase = 70,
            HueSpread = 20,
            HueDrift = 0.10,
            Saturation = 0.40,
            Lightness = 0.64,
            WaveAmplitude = 2.4,
            WaveSpeed = 1.2,
            PopScale = 0.32,
        },

        // Ankylosaurs. Armour hunkers rather than sways; the roll is the event.
        new Palette
        {
            Name = "Anky",
            Shelf = Shelves.Creatures,
            Art = "Anky",
            Tint = 0x6A121A1E,
            Magnitude = Color.FromRgb(0xC0, 0xB0, 0x90),
            Chrome = Color.FromRgb(0xCC, 0xC0, 0xA4),
            Rollover = Color.FromRgb(0xE8, 0xB8, 0x60),
            HueBase = 40,
            HueSpread = 10,
            HueDrift = 0.06,
            Saturation = 0.30,
            Lightness = 0.62,
            // A tank keeps Castle's rule while it holds, then rolls: the
            // smallest wave in the batch against one of the biggest pops.
            WaveAmplitude = 1.0,
            WaveSpeed = 1.0,
            PopScale = 0.40,
        },

        // Spinosaurs. The undulation is Snake's slot in this batch: the row
        // ripples, because that is what the animal itself does.
        new Palette
        {
            Name = "Spino",
            Shelf = Shelves.Creatures,
            Art = "Spino",
            Tint = 0x6A221E0C,
            Magnitude = Color.FromRgb(0x94, 0xC4, 0xC0),
            Chrome = Color.FromRgb(0xAC, 0xD0, 0xCC),
            Rollover = Color.FromRgb(0x78, 0xD8, 0xD0),
            HueBase = 175,
            HueSpread = 18,
            HueDrift = 0.10,
            Saturation = 0.38,
            Lightness = 0.64,
            WaveAmplitude = 4.2,
            WaveSpeed = 1.6,
            WavePhase = 0.55,
            PopScale = 0.28,
        },

        // Triceratops on their nests. The scrape, then the charge.
        new Palette
        {
            Name = "Ceratops",
            Shelf = Shelves.Creatures,
            Art = "Ceratops",
            Tint = 0x66141C26,
            Magnitude = Color.FromRgb(0xCC, 0xB4, 0x94),
            Chrome = Color.FromRgb(0xD4, 0xC4, 0xA8),
            Rollover = Color.FromRgb(0xFF, 0xB4, 0x70),
            HueBase = 30,
            HueSpread = 12,
            HueDrift = 0.08,
            Saturation = 0.36,
            Lightness = 0.66,
            // The charge lands hard.
            WaveAmplitude = 1.6,
            WaveSpeed = 1.2,
            PopScale = 0.38,
        },

        // Raptors over a nest of bones. The mantle, then the pounce.
        new Palette
        {
            Name = "Raptor",
            Shelf = Shelves.Creatures,
            Art = "Raptor",
            Tint = 0x6C12180E,
            Magnitude = Color.FromRgb(0xA8, 0xC0, 0xA0),
            Chrome = Color.FromRgb(0xBC, 0xCC, 0xB0),
            Rollover = Color.FromRgb(0x90, 0xE8, 0x70),
            HueBase = 110,
            HueSpread = 16,
            HueDrift = 0.12,
            Saturation = 0.38,
            Lightness = 0.64,
            // The quickest mover in the batch: the fastest wave, and a pop
            // that snaps rather than swells.
            WaveAmplitude = 2.0,
            WaveSpeed = 2.2,
            WavePhase = 0.45,
            PopScale = 0.36,
        },

        // Tyrannosaurs, volcano on the horizon. The roar, then the thrash.
        new Palette
        {
            Name = "Rex",
            Shelf = Shelves.Creatures,
            Art = "Rex",
            Tint = 0x700E101E,
            Magnitude = Color.FromRgb(0xD0, 0xA8, 0x90),
            Chrome = Color.FromRgb(0xD8, 0xBC, 0xA8),
            Rollover = Color.FromRgb(0xFF, 0x78, 0x48),
            HueBase = 15,
            HueSpread = 14,
            HueDrift = 0.08,
            Saturation = 0.42,
            Lightness = 0.60,
            // The apex gets the batch's biggest pop, and the rollover is the
            // volcano's ember orange.
            WaveAmplitude = 1.8,
            WaveSpeed = 1.0,
            PopScale = 0.46,
        },

        // The sampler plate: every digit a different species, parasaurolophus
        // to mosasaur, redrawn one into the next.
        new Palette
        {
            Name = "Plate",
            Shelf = Shelves.Creatures,
            Art = "Plate",
            Tint = 0x68161C1E,
            Magnitude = Color.FromRgb(0xC8, 0xBC, 0xA0),
            Chrome = Color.FromRgb(0xD0, 0xC8, 0xB0),
            Rollover = Color.FromRgb(0xE8, 0xC8, 0x78),
            HueBase = 45,
            HueSpread = 24,
            HueDrift = 0.10,
            Saturation = 0.34,
            Lightness = 0.68,
            WaveAmplitude = 2.2,
            WaveSpeed = 1.2,
            PopScale = 0.30,
        },

        // Spiked black ferrofluid — and the only art here that is darker than
        // the widget, so the slab is inverted to suit it. Black digits on a dark
        // backdrop are invisible however cleanly they key, and no amount of
        // lifting fixes art whose whole subject is being black.
        new Palette
        {
            Name = "Ferro",
            Shelf = Shelves.Oddments,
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
            Shelf = Shelves.Places,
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
            Shelf = Shelves.Places,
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

        // The holidays, one set each. Ten numerals built out of garland, glass
        // baubles and string lights, with children decorating them in the snow.
        // The slab goes deep blue because the art is warm all through and every
        // light in it is amber; a warm backdrop left it with nothing to glow
        // against. Distinct from the type-only Festive, which is the same
        // holiday drawn as fairy lights rather than as places.
        new Palette
        {
            Name = "Christmas",
            Shelf = Shelves.Holidays,
            Art = "Christmas",
            Tint = 0x6A24160E,
            Magnitude = Color.FromRgb(0xE0, 0xC8, 0x90),
            Chrome = Color.FromRgb(0xE8, 0xD8, 0xB0),
            // The flare is red, where nearly every other skin's is amber. The
            // art already owns amber -- every window in it is lit that colour --
            // so an amber rollover landed on top of the art rather than over it.
            Rollover = Color.FromRgb(0xFF, 0x64, 0x50),
            HueBase = 8,
            HueSpread = 26,
            HueDrift = 0.10,
            Saturation = 0.55,
            Lightness = 0.68,
            // Garland sways; the structure under it does not. Between Castle's
            // masonry and the sets that drift.
            WaveAmplitude = 1.8,
            WaveSpeed = 1.1,
            PopScale = 0.34,
        },

        // Crooked cottages of purple stone, lit from inside, pumpkins on every
        // step. The one skin whose art is mostly a colour the widget does not
        // otherwise use, so the slab follows it rather than contrasting.
        new Palette
        {
            Name = "Halloween",
            Shelf = Shelves.Holidays,
            Art = "Halloween",
            Tint = 0x6C240E1C,
            Magnitude = Color.FromRgb(0xE8, 0x9C, 0x50),
            Chrome = Color.FromRgb(0xF0, 0xBC, 0x80),
            Rollover = Color.FromRgb(0xFF, 0x8C, 0x30),
            HueBase = 26,
            HueSpread = 16,
            HueDrift = 0.10,
            Saturation = 0.60,
            Lightness = 0.66,
            // Stone, so the wave is nearly nothing. What moves in this art moves
            // inside the frame -- a door opening, a ghost drifting -- and the
            // widget adding its own sway on top read as the house wobbling.
            WaveAmplitude = 1.2,
            WaveSpeed = 1.0,
            PopScale = 0.30,
        },

        // Numerals quilted in blue and white, a menorah lit inside most of
        // them. The slab stays a near-neutral dark rather than going blue: this
        // is the one set whose art is already blue, and matching it took the
        // numerals down into the backdrop.
        new Palette
        {
            Name = "Hanukkah",
            Shelf = Shelves.Holidays,
            Art = "Hanukkah",
            Tint = 0x6A20161A,
            Magnitude = Color.FromRgb(0xE4, 0xC8, 0x84),
            Chrome = Color.FromRgb(0xF0, 0xDC, 0xAC),
            Rollover = Color.FromRgb(0xFF, 0xD8, 0x78),
            HueBase = 44,
            HueSpread = 14,
            HueDrift = 0.08,
            Saturation = 0.50,
            Lightness = 0.70,
            // Quilted panels on a plinth: the numeral is a standing object, so
            // the sway is small. The transition already spins it end over end,
            // which is as much rotation as this skin needs.
            WaveAmplitude = 1.6,
            WaveSpeed = 1.2,
            PopScale = 0.32,
        },

        // A night seen through a numeral-shaped window: crescent moon, hanging
        // lanterns, a mosque low on the horizon. The slab is indigo, a shade
        // off Halloween's purple, so the aperture reads as an opening in
        // something rather than as a shape laid on top of it.
        new Palette
        {
            Name = "Ramadan",
            Shelf = Shelves.Holidays,
            Art = "Ramadan",
            Tint = 0x6A2C0E16,
            Magnitude = Color.FromRgb(0xE0, 0xB8, 0x60),
            Chrome = Color.FromRgb(0xEC, 0xD4, 0x9C),
            // Star silver, and the only flare in the set that is not a flame.
            // Every light inside this art is lantern amber; an amber flare
            // landed in the middle of it and was never seen.
            Rollover = Color.FromRgb(0xBC, 0xD4, 0xFF),
            HueBase = 40,
            HueSpread = 16,
            HueDrift = 0.10,
            Saturation = 0.52,
            Lightness = 0.68,
            // The smallest wave of any skin, and the art is the argument: the
            // numeral here is an opening, and what moves is what happens behind
            // it. A hole that sways is a hole in nothing.
            WaveAmplitude = 0.8,
            WaveSpeed = 1.0,
            PopScale = 0.26,
        },

        // Wooden frames run with bulbs, marigolds, a rangoli on the plinth and
        // fireworks going off overhead. The warmest art in the project by a
        // distance, and the only slab here that is warm as well: a cool backdrop
        // under it read as a cut-out laid on glass rather than as a lit thing.
        new Palette
        {
            Name = "Diwali",
            Shelf = Shelves.Holidays,
            Art = "Diwali",
            Tint = 0x6A101420,
            Magnitude = Color.FromRgb(0xE8, 0xA0, 0x48),
            Chrome = Color.FromRgb(0xF2, 0xC8, 0x80),
            // The firework, not the diya. Everything at plinth level in this art
            // is already amber; what arrives from above is pink, and that is the
            // half of the set a flare should be borrowing from.
            Rollover = Color.FromRgb(0xFF, 0x8C, 0xC8),
            HueBase = 30,
            HueSpread = 18,
            HueDrift = 0.12,
            Saturation = 0.58,
            Lightness = 0.66,
            // Nearly everything hanging in this art is on a cord, and the law of
            // the set swings all of it at once. The widest wave of the holidays.
            WaveAmplitude = 2.6,
            WaveSpeed = 1.4,
            PopScale = 0.36,
        },

        // Lacquer slabs edged in gold, paper lanterns, a dragon on two of them
        // and a lion dance that arrives and leaves. The reddest art here, and
        // the slab is red with it -- the same argument as Diwali, one step
        // further along, because a neutral backdrop under this much lacquer
        // made the gold edging read as the only thing lit.
        new Palette
        {
            Name = "Lunar New Year",
            Shelf = Shelves.Holidays,
            Art = "Lunar New Year",
            Tint = 0x6A100C2A,
            Magnitude = Color.FromRgb(0xE8, 0xC0, 0x60),
            Chrome = Color.FromRgb(0xF2, 0xD8, 0x90),
            // Cream, off the lion's own head. Red and gold are the whole set;
            // a flare in either of them had nothing to be seen against.
            Rollover = Color.FromRgb(0xFF, 0xF0, 0xD0),
            HueBase = 14,
            HueSpread = 20,
            HueDrift = 0.10,
            Saturation = 0.62,
            Lightness = 0.62,
            // Solid slabs rather than frames, so they barely sway -- but the law
            // of this set is something big arriving, and the pop is where that
            // lands. The biggest pop of the holidays.
            WaveAmplitude = 1.4,
            WaveSpeed = 1.2,
            PopScale = 0.38,
        },

        // Limestone at dawn, ivy and lilies, and a shaft of low sun that crosses
        // the scene lighting things in turn. The only green slab in the
        // holidays, and it is the ivy rather than a contrast trick -- warm stone
        // over green reads as morning; over anything warm it read as dusk, which
        // is the one thing this set is not.
        new Palette
        {
            Name = "Easter",
            Shelf = Shelves.Holidays,
            Art = "Easter",
            Tint = 0x6A141E0E,
            Magnitude = Color.FromRgb(0xD8, 0xC0, 0x88),
            Chrome = Color.FromRgb(0xE8, 0xDC, 0xB4),
            // Violet, off the rose windows. Coloured light thrown down through
            // glass is the one effect this art has that none of the other five
            // do, and no other skin in the project flares violet.
            Rollover = Color.FromRgb(0xB0, 0x90, 0xFF),
            HueBase = 42,
            HueSpread = 14,
            HueDrift = 0.08,
            Saturation = 0.42,
            Lightness = 0.72,
            // Stone, but stone with ivy and cut flowers all over it. A little
            // more sway than Castle and a smaller pop than any of the holidays:
            // what happens in this set is light moving, not a thing landing.
            WaveAmplitude = 1.6,
            WaveSpeed = 1.0,
            PopScale = 0.28,
        },

        // Temple: Bodhi leaves, gold roofs, saffron robes, lanterns on strings,
        // and a seated Buddha in six of the ten. The slab takes the Bodhi green
        // because it is the one cool thing in the art -- against a warm backdrop
        // all that gold had nothing to be gold against. A darker, browner green
        // than Easter's, which is the other one.
        new Palette
        {
            Name = "Vesak",
            Shelf = Shelves.Holidays,
            Art = "Vesak",
            Tint = 0x6A121A14,
            Magnitude = Color.FromRgb(0xE0, 0xBC, 0x70),
            Chrome = Color.FromRgb(0xF0, 0xD8, 0xA0),
            // Saffron, off the robes. The set's one saturated colour that is not
            // gold, and the only thing in it that reads at a glance as this
            // festival rather than as any warm lit interior.
            Rollover = Color.FromRgb(0xFF, 0xA8, 0x38),
            HueBase = 36,
            HueSpread = 14,
            HueDrift = 0.08,
            Saturation = 0.52,
            Lightness = 0.68,
            // Stone plinths, and six cast statues that the art goes out of its
            // way never to move. A skin built on stillness gets Castle's wave
            // and nothing more; what changes here is the light, and the widget
            // has no business adding a sway the art refuses.
            WaveAmplitude = 1.0,
            WaveSpeed = 1.0,
            PopScale = 0.28,
        },

        // Cream marble and gilded temple, in daylight -- the only one of the nine
        // holidays not set at night. A pale slab was tried for that reason and
        // measured worse: the marble loses its edges against it, and the art
        // separates 106 to 92 in favour of a dark ground. So it keeps a dark
        // slab, but the warmest and lightest one here, which is as far toward
        // daylight as this widget goes without going frosted like Light.
        new Palette
        {
            Name = "Mahavir Jayanti",
            Shelf = Shelves.Holidays,
            Art = "Mahavir Jayanti",
            Tint = 0x6018222A,
            Magnitude = Color.FromRgb(0xEA, 0xD0, 0x9C),
            Chrome = Color.FromRgb(0xF4, 0xE4, 0xC0),
            // Peacock, off the one on the 4. Everything else in this art is
            // cream, gold or warm stone, and a warm flare over it did not read
            // as an event -- it read as more of the same light.
            Rollover = Color.FromRgb(0x2C, 0xB8, 0xC8),
            HueBase = 38,
            HueSpread = 12,
            HueDrift = 0.06,
            Saturation = 0.38,
            Lightness = 0.74,
            // Marble, and statues the art is careful never to move. The pop is
            // the smallest of the holidays because the event here is a lamp
            // being turned in a slow circle -- nothing lands, nothing arrives.
            WaveAmplitude = 1.2,
            WaveSpeed = 1.0,
            PopScale = 0.26,
        },

        // The number itself strung along what is coming out of the speakers:
        // the digits ride the wave. Was a mode; is a skin.
        new Palette
        {
            Name = "Number Line",
            Shelf = Shelves.Plain,
            Wave = Marks.Number,
            Tint = 0x66101828,
            Magnitude = Color.FromRgb(0x9F, 0xB4, 0xE0),
            Chrome = Color.FromRgb(0xC8, 0xD4, 0xF0),
            Rollover = Color.FromRgb(0x8F, 0xC8, 0xFF),
            HueBase = 200,
            HueSpread = 30,
            HueDrift = 0.20,
            Saturation = 0.55,
            Lightness = 0.80,
        },

        // The same ear, the other way round: a single trace bent round the
        // outline of the numerals, pushed in and out along it by the audio.
        new Palette
        {
            Name = "Scope",
            Shelf = Shelves.Plain,
            Wave = Marks.Traced,
            Tint = 0x66121C20,
            Magnitude = Color.FromRgb(0x9C, 0xD8, 0xC8),
            Chrome = Color.FromRgb(0xC0, 0xE4, 0xD8),
            Rollover = Color.FromRgb(0x70, 0xF0, 0xD0),
            HueBase = 168,
            HueSpread = 26,
            HueDrift = 0.18,
            Saturation = 0.52,
            Lightness = 0.78,
        },

        // Deep and cool. Type, and the one the acrylic flatters most.
        new Palette
        {
            Name = "Dark",
            Shelf = Shelves.Plain,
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
            Shelf = Shelves.Plain,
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
            Shelf = Shelves.Plain,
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
            Shelf = Shelves.Plain,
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

        // Packed bubble cells, each with a black dendritic core. The first pack
        // skin, and the first keyed with CorridorKey rather than a colour-
        // distance key — its film-thinning idles march the art through green,
        // on a green plate, which a threshold key punches holes in.
        //
        // Hues measured off the sheet run 249-340 degrees, rose through to
        // indigo, so the type fallback sits mid-band at orchid and spreads
        // wide enough to reach both ends.
        new Palette
        {
            Name = "Roe",
            Art = "Roe",
            Pack = "flexi",
            Tint = 0x6A1A0E22,
            Magnitude = Color.FromRgb(0xD8, 0x8C, 0xC8),
            Chrome = Color.FromRgb(0xE0, 0x9C, 0xD4),
            Rollover = Color.FromRgb(0xFF, 0x8C, 0xD0),
            HueBase = 295,
            HueSpread = 46,
            HueDrift = 0.5,
            Saturation = 0.85,
            Lightness = 0.62,
            // Liquid film that is already moving on its own, so the wave stays
            // small — the same reasoning as Ember's, one step less extreme
            // because a bubble wall drifts where flame writhes.
            WaveAmplitude = 1.6,
            PopScale = 0.26,
        },

        // Ten famous fractals, one per numeral: Apollonian gasket, Cantor set,
        // Koch curve, Sierpinski triangle, Heighway dragon, Barnsley fern,
        // Fibonacci spiral, Julia set, Mandelbrot set, Newton basins. Measured
        // median hue 41 degrees, gold through amber, no green on the sheet.
        new Palette
        {
            Name = "Fractal",
            Art = "Fractal",
            Pack = "flexi",
            Tint = 0x6A1A1206,
            Magnitude = Color.FromRgb(0xE8, 0xB4, 0x60),
            Chrome = Color.FromRgb(0xE8, 0xC0, 0x78),
            Rollover = Color.FromRgb(0xFF, 0xC0, 0x50),
            HueBase = 41,
            HueSpread = 30,
            HueDrift = 0.4,
            Saturation = 0.85,
            Lightness = 0.62,
            // The recursion is already moving; a wave on top reads as the whole
            // number wobbling, the same note as Ember's.
            WaveAmplitude = 0,
            PopScale = 0.24,
        },

        // Ten cutaway shops staffed by cats - cafe, grocery, home, arcade,
        // laundromat, airport, diner, beach, nightclub, bookshop. The first
        // SCENE sheet in the game rather than a material one, and the only set
        // cut square: its glyphs measured aspect 1.01, so the clips are 384x384
        // where every other set is 384x448. The game scales art by height, so a
        // cat digit simply sits wider in a number than the others do.
        //
        // Measured median hue 33 degrees - wood, enamel and ginger fur - with
        // enough blue and violet in the arcade and the nightclub that the type
        // fallback spreads wide rather than committing to the warm end.
        new Palette
        {
            Name = "Cat Shops",
            Art = "Cats",
            Pack = "flexi",
            Tint = 0x6A160E08,
            Magnitude = Color.FromRgb(0xE8, 0xB0, 0x70),
            Chrome = Color.FromRgb(0xE8, 0xBC, 0x88),
            Rollover = Color.FromRgb(0xFF, 0xB4, 0x5C),
            HueBase = 33,
            HueSpread = 52,
            HueDrift = 0.35,
            Saturation = 0.70,
            Lightness = 0.62,
            // Rooms full of props that are already busy on their own; a wave on
            // top would read as the building swaying.
            WaveAmplitude = 0,
            PopScale = 0.22,
        },

        // Polished chrome numerals with a chibi barbarian working on each one.
        // Cut at 512x384 - wider than any other set, because each subject is a
        // numeral PLUS a figure beside it and the content measured aspect 1.34.
        // The game scales art by height, so these sit wider in a number than the
        // rest do.
        //
        // The art is mostly desaturated steel, so the type fallback takes its
        // colour from the leather and skin rather than the chrome: a narrow warm
        // band, low saturation, so a missing set does not fall back to something
        // brighter than the art it stands in for.
        new Palette
        {
            Name = "Barbarian",
            Art = "Barbarian",
            Pack = "flexi",
            Tint = 0x6A121418,
            Magnitude = Color.FromRgb(0xC8, 0xB0, 0x90),
            Chrome = Color.FromRgb(0xD4, 0xC4, 0xAC),
            Rollover = Color.FromRgb(0xE8, 0xC4, 0x88),
            HueBase = 28,
            HueSpread = 16,
            HueDrift = 0.12,
            Saturation = 0.34,
            Lightness = 0.68,
            // Heavy steel that already rings and shifts under him; a wave on top
            // would read as the whole plate wobbling, which is the opposite of
            // what the law is doing.
            WaveAmplitude = 0,
            PopScale = 0.24,
        },

        // ------------------------------------------------------------------
        //  The cutaway series and its companions. Twelve sheets cut, prompted,
        //  generated and keyed in one run; all of them ship inside flexi.
        // ------------------------------------------------------------------

        // Amber lamplight through a navy hull, red below the waterline. Measured hue
        // 25.5, tight at R=0.91.
        new Palette
        {
            Name = "Ocean Liner",
            Art = "Liner",
            Pack = "flexi",
            Tint = 0x6A121622,
            Magnitude = Color.FromRgb(0xDB, 0x94, 0x5F),
            Chrome = Color.FromRgb(0xE6, 0xAB, 0x80),
            Rollover = Color.FromRgb(0xFF, 0xAD, 0x53),
            HueBase = 26,
            HueSpread = 18,
            HueDrift = 0.5,
            Saturation = 0.71,
            Lightness = 0.53,
            WaveAmplitude = 1.8,
            PopScale = 0.28,
        },

        // Cream and red airframe over orange and steel-blue tankage. Measured 41
        // degrees, R=0.53, so a wider band earns its keep.
        new Palette
        {
            Name = "Rocket",
            Art = "Rocket",
            Pack = "flexi",
            Tint = 0x6A1A140E,
            Magnitude = Color.FromRgb(0xDB, 0xBA, 0x72),
            Chrome = Color.FromRgb(0xE6, 0xCA, 0x90),
            Rollover = Color.FromRgb(0xFF, 0xE0, 0x6E),
            HueBase = 41,
            HueSpread = 26,
            HueDrift = 0.5,
            Saturation = 0.60,
            Lightness = 0.62,
            WaveAmplitude = 1.6,
            PopScale = 0.30,
        },

        // Candlelit stone with violet enchantment in the crystals. Base sits on the
        // amber the rooms actually are; the spread reaches for the violet.
        new Palette
        {
            Name = "Wizard Spire",
            Art = "Spire",
            Pack = "flexi",
            Tint = 0x6A141220,
            Magnitude = Color.FromRgb(0xDB, 0xAD, 0x7B),
            Chrome = Color.FromRgb(0xE6, 0xC0, 0x97),
            Rollover = Color.FromRgb(0xFF, 0xCC, 0x7A),
            HueBase = 31,
            HueSpread = 26,
            HueDrift = 0.5,
            Saturation = 0.55,
            Lightness = 0.48,
            WaveAmplitude = 1.4,
            PopScale = 0.26,
        },

        // Warm bulb light inside riveted steel, red anti-fouling along the bottom.
        // Measured 32.5.
        new Palette
        {
            Name = "Submarine",
            Art = "Submarine",
            Pack = "flexi",
            Tint = 0x6A101418,
            Magnitude = Color.FromRgb(0xDB, 0xAA, 0x70),
            Chrome = Color.FromRgb(0xE6, 0xBE, 0x8F),
            Rollover = Color.FromRgb(0xFF, 0xCA, 0x6B),
            HueBase = 32,
            HueSpread = 22,
            HueDrift = 0.5,
            Saturation = 0.61,
            Lightness = 0.46,
            WaveAmplitude = 1.6,
            PopScale = 0.26,
        },

        // DELIBERATE hue: measured R=0.09, meaningless - grey hull, orange nacelle
        // caps and blue plasma sit right round the wheel. The hot cap is what the
        // eye takes, so the base is its orange and the spread carries the rest.
        new Palette
        {
            Name = "Starship",
            Art = "Starship",
            Pack = "flexi",
            Tint = 0x6A10161E,
            Magnitude = Color.FromRgb(0xDB, 0xA2, 0x70),
            Chrome = Color.FromRgb(0xE6, 0xB7, 0x8F),
            Rollover = Color.FromRgb(0xFF, 0xBF, 0x6B),
            HueBase = 28,
            HueSpread = 30,
            HueDrift = 0.5,
            Saturation = 0.61,
            Lightness = 0.47,
            WaveAmplitude = 1.8,
            PopScale = 0.30,
        },

        // Deep red muscle and cream bone. The tightest sheet in the batch at R=0.93,
        // so the band stays narrow.
        new Palette
        {
            Name = "Anatomy",
            Art = "Anatomy",
            Pack = "flexi",
            Tint = 0x6A1A0E0E,
            Magnitude = Color.FromRgb(0xDB, 0x90, 0x6F),
            Chrome = Color.FromRgb(0xE6, 0xA9, 0x8D),
            Rollover = Color.FromRgb(0xFF, 0xA6, 0x69),
            HueBase = 19,
            HueSpread = 12,
            HueDrift = 0.5,
            Saturation = 0.62,
            Lightness = 0.64,
            WaveAmplitude = 1.2,
            PopScale = 0.24,
        },

        // Scarlet bodywork over near-black carbon. Measured 21 degrees at R=0.81.
        new Palette
        {
            Name = "Formula",
            Art = "Formula",
            Pack = "flexi",
            Tint = 0x6A140E10,
            Magnitude = Color.FromRgb(0xDB, 0x88, 0x5B),
            Chrome = Color.FromRgb(0xE6, 0xA2, 0x7E),
            Rollover = Color.FromRgb(0xFF, 0x9E, 0x4E),
            HueBase = 21,
            HueSpread = 16,
            HueDrift = 0.5,
            Saturation = 0.73,
            Lightness = 0.51,
            WaveAmplitude = 2.0,
            PopScale = 0.32,
        },

        // Moss and olive water under glass. R=0.93, tight. Ships on a MAGENTA plate,
        // unlike the rest.
        new Palette
        {
            Name = "Terrarium",
            Art = "Terrarium",
            Pack = "flexi",
            Tint = 0x6A121812,
            Magnitude = Color.FromRgb(0xDB, 0xA7, 0x56),
            Chrome = Color.FromRgb(0xE6, 0xBB, 0x79),
            Rollover = Color.FromRgb(0xFF, 0xCA, 0x47),
            HueBase = 37,
            HueSpread = 20,
            HueDrift = 0.5,
            Saturation = 0.76,
            Lightness = 0.51,
            WaveAmplitude = 1.2,
            PopScale = 0.24,
        },

        // Red match heads on pale wood. The tightest hue on the sheet at R=0.95.
        new Palette
        {
            Name = "Matches",
            Art = "Matches",
            Pack = "flexi",
            Tint = 0x6A1A100C,
            Magnitude = Color.FromRgb(0xDB, 0x80, 0x54),
            Chrome = Color.FromRgb(0xE6, 0x9C, 0x78),
            Rollover = Color.FromRgb(0xFF, 0x94, 0x44),
            HueBase = 20,
            HueSpread = 14,
            HueDrift = 0.5,
            Saturation = 0.77,
            Lightness = 0.71,
            WaveAmplitude = 1.0,
            PopScale = 0.26,
        },

        // DELIBERATE hue: measured R=0.20 across every flavour colour. Cola red is
        // the one the set is read by - it is the 0 and the 9 - so the base is cola
        // and the wide band is honest about the rest.
        new Palette
        {
            Name = "Soda Cans",
            Art = "Cans",
            Pack = "flexi",
            Tint = 0x6A161014,
            Magnitude = Color.FromRgb(0xDB, 0x33, 0x41),
            Chrome = Color.FromRgb(0xE6, 0x5D, 0x68),
            Rollover = Color.FromRgb(0xFF, 0x1A, 0x16),
            HueBase = 355,
            HueSpread = 40,
            HueDrift = 0.5,
            Saturation = 0.96,
            Lightness = 0.66,
            WaveAmplitude = 1.4,
            PopScale = 0.34,
        },

        // DELIBERATE hue: measured R=0.42 because dispersion IS the material.
        // Starting at 0 and travelling 36 degrees a digit walks the spectrum across
        // a number, which is what a prism does.
        new Palette
        {
            Name = "Cut Crystal",
            Art = "Crystal",
            Pack = "flexi",
            Tint = 0x6A12121A,
            Magnitude = Color.FromRgb(0xDB, 0x72, 0x72),
            Chrome = Color.FromRgb(0xE6, 0x90, 0x90),
            Rollover = Color.FromRgb(0xFF, 0x7C, 0x6E),
            HueBase = 0,
            HueSpread = 36,
            HueDrift = 0.5,
            Saturation = 0.60,
            Lightness = 0.72,
            WaveAmplitude = 1.6,
            PopScale = 0.30,
        },

        // Yellow-green foliage at 53 degrees, but the sheet runs a whole year -
        // autumn scarlet, pink cherry, snow - so the band is wide.
        new Palette
        {
            Name = "Forest",
            Art = "Forest",
            Pack = "flexi",
            Tint = 0x6A121610,
            Magnitude = Color.FromRgb(0xDB, 0xCE, 0x69),
            Chrome = Color.FromRgb(0xE6, 0xDB, 0x89),
            Rollover = Color.FromRgb(0xFF, 0xFD, 0x62),
            HueBase = 53,
            HueSpread = 30,
            HueDrift = 0.5,
            Saturation = 0.65,
            Lightness = 0.46,
            WaveAmplitude = 2.2,
            PopScale = 0.28,
        },
    ];

    /// <summary>What a fresh install opens on, and the stand-in for a name
    /// that is no longer in the list.</summary>
    /// <remarks>
    /// The typographic Dark rather than whatever happens to be first. A new
    /// player meets the widget before a single set of art has been unlocked,
    /// and Dark is the one the acrylic flatters most. Looked up by name so the
    /// picker stays free to reorder, and falling back to the first entry if
    /// that name ever goes: this must not throw, and it must not call ByName,
    /// which falls back to here.
    /// </remarks>
    public static Palette Default => All.FirstOrDefault(p => p.Name == "Dark") ?? All[0];

    public static Palette ByName(string name) =>
        All.FirstOrDefault(p => p.Name == name) ?? Default;
}
