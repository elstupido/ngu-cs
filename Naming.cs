using System.Numerics;

namespace Ngu;

/// <summary>
/// The naming system a skin reads its magnitudes in. Decimal only — a skin
/// with a <see cref="Palette.Radix"/> other than ten ignores this, the way the
/// Hex skin already reads everything in its own base.
/// </summary>
/// <remarks>
/// Each system is a ladder from <c>data/named-numbers.json</c>. The finite
/// ones (<see cref="Indian"/>, <see cref="Myriad"/>, <see cref="Si"/>) run out
/// where their tradition ran out, and each was chosen because its last rung
/// ends exactly on a tier boundary — so Conway–Wechsler takes over without a
/// seam: named beats generated, and the generator covers the gaps.
/// </remarks>
public enum Notation
{
    /// <summary>Short-scale Conway–Wechsler, the system this game has always spoken.</summary>
    Short,

    /// <summary>Long scale: milliard, billion = 10^12, billiard — continental Europe's ladder, unbounded.</summary>
    Long,

    /// <summary>Indian: lakh, crore, arab... two decades a rung, to mahashankh at 10^19.</summary>
    Indian,

    /// <summary>East Asian myriad grouping, Japanese readings: man, oku, chou... four decades a rung, to muryoutaisuu at 10^68.</summary>
    Myriad,

    /// <summary>SI prefixes as magnitudes: kilo through quetta at 10^30.</summary>
    Si,
}

/// <summary>
/// Names for the magnitudes, by the Conway–Wechsler system, without an upper
/// bound.
/// </summary>
/// <remarks>
/// <para>A tier is a power of a thousand: tier 1 is Thousand, tier 2 is Million,
/// tier 11 is Decillion. From tier 2 up, a tier is the <i>z</i>th "zillion"
/// where <c>z = tier - 1</c> — million is the first zillion, decillion the
/// tenth, centillion the hundredth.</para>
///
/// <para>Names are built rather than tabulated, which is what makes them
/// unbounded. Up to <c>z</c> = 999 a name is a ones prefix, a tens root and a
/// hundreds root run together; beyond that <c>z</c> is written in base 1000 and
/// the groups are joined with <c>illi</c>, so 1000 is <i>millinillion</i> and
/// the system keeps generating names for as long as anyone keeps counting.</para>
///
/// <para>The fiddly part is elision. A ones prefix carries letters that
/// <i>trigger</i> an insertion and each following root carries letters it
/// <i>accepts</i>; where they meet, a letter is inserted. That is why 23 is
/// <i>tresvigintillion</i> but 13 is only <i>tredecillion</i> — <c>tre</c>
/// fires on <c>viginti</c> and not on <c>deci</c>. No root accepts two of the
/// letters any one prefix carries, so the match is never ambiguous.</para>
/// </remarks>
internal static class Naming
{
    /// <summary>
    /// Ones prefixes: the root, the letters on the following root that trigger
    /// an insertion, and the letter actually inserted.
    /// </summary>
    /// <remarks>
    /// Trigger and letter are the same for every prefix but <c>tre</c>, which
    /// fires on an <c>s</c> <i>or</i> an <c>x</c> and inserts an <c>s</c> either
    /// way. That asymmetry is not decoration. Without it the 103rd zillion comes
    /// out <i>trecentillion</i>, which is already the name of the 300th — and
    /// two magnitudes sharing one name is the single thing a naming system of
    /// this kind exists to prevent. <c>se</c> is the symmetric case and does
    /// insert whichever of the two it matched, which is the difference between
    /// <i>sesvigintillion</i> and <i>sexoctogintillion</i>.
    /// </remarks>
    private static readonly (string Root, string Triggers, char Letter)[] Ones =
    [
        ("", "", '\0'),
        ("un", "", '\0'),
        ("duo", "", '\0'),
        ("tre", "sx", 's'),
        ("quattuor", "", '\0'),
        ("quin", "", '\0'),
        ("se", "sx", '\0'),
        ("septe", "mn", '\0'),
        ("octo", "", '\0'),
        ("nove", "mn", '\0'),
    ];

    private static readonly (string Root, string Accepts)[] Tens =
    [
        ("", ""),
        ("deci", "n"),
        ("viginti", "ms"),
        ("triginta", "ns"),
        ("quadraginta", "ns"),
        ("quinquaginta", "ns"),
        ("sexaginta", "n"),
        ("septuaginta", "n"),
        ("octoginta", "mx"),
        ("nonaginta", ""),
    ];

    private static readonly (string Root, string Accepts)[] Hundreds =
    [
        ("", ""),
        ("centi", "nx"),
        ("ducenti", "n"),
        ("trecenti", "ns"),
        ("quadringenti", "ns"),
        ("quingenti", "ns"),
        ("sescenti", "n"),
        ("septingenti", "n"),
        ("octingenti", "mx"),
        ("nongenti", ""),
    ];

    /// <summary>
    /// The first nine zillions, which are irregular — <c>tri</c> for three, not
    /// the <c>tre</c> the compound rule would give. Index 0 is the placeholder
    /// used for an empty group in a composed name.
    /// </summary>
    private static readonly string[] Small =
    [
        "ni", "mi", "bi", "tri", "quadri", "quinti", "sexti", "septi", "octi", "noni",
    ];

    /// <summary>
    /// Named points: magnitudes humanity actually named, at exponents the tier
    /// ladder cannot express. Named beats generated — while the number sits in
    /// a named point's three decades the name replaces the generated tier, and
    /// Conway–Wechsler goes back to covering the gaps, which is what a
    /// generator is for. Decimal only: a googol is a creature of base ten.
    /// </summary>
    /// <remarks>
    /// Each point owns <c>[10^e, 10^(e+3))</c> — the same three-decade span a
    /// tier owns, so the mantissa still runs 1 to 999 and the display grammar
    /// does not change. The full registry lives in <c>data/named-numbers.json</c>;
    /// this table is the curated handful whose absence from the display was a
    /// wound, kept sorted by exponent.
    /// </remarks>
    private static readonly (int Exponent, string Name)[] Named =
    [
        (100, "Googol"),
    ];

    /// <summary>
    /// The finite ladders, straight from the registry. <c>First</c> is the
    /// decade the first rung starts on, <c>Width</c> how many decades each rung
    /// owns. Below the first rung the digits show raw; past the last, the
    /// decade <c>First + Width * Rungs.Length</c> is a multiple of three by
    /// construction, and Conway–Wechsler takes over mid-stride.
    /// </summary>
    private static readonly string[] IndianRungs =
    [
        "Thousand", "Lakh", "Crore", "Arab", "Kharab", "Neel", "Padma",
        "Shankh", "Mahashankh",
    ];

    private static readonly string[] MyriadRungs =
    [
        "Man", "Oku", "Chou", "Kei", "Gai", "Jo", "Jou", "Kou", "Kan", "Sei",
        "Sai", "Goku", "Gougasha", "Asougi", "Nayuta", "Fukashigi",
        "Muryoutaisuu",
    ];

    private static readonly string[] SiRungs =
    [
        "Kilo", "Mega", "Giga", "Tera", "Peta", "Exa", "Zetta", "Yotta",
        "Ronna", "Quetta",
    ];

    private static (int First, int Width, string[] Rungs) Ladder(Notation notation) => notation switch
    {
        Notation.Indian => (3, 2, IndianRungs),
        Notation.Myriad => (4, 4, MyriadRungs),
        Notation.Si => (3, 3, SiRungs),
        _ => (0, 0, []),
    };

    // Names change once every three decades — tens of minutes of play — while
    // this is asked sixty times a second. One slot is all the cache it needs.
    private static int _lastTier = -1;
    private static Notation _lastNotation = Notation.Short;
    private static string _lastName = string.Empty;

    /// <summary>
    /// The number as the summary view shows it: three significant figures, and
    /// the magnitude spelled out in full — "Thousand", not "k".
    /// </summary>
    /// <remarks>
    /// <para>Never calls <c>ToString()</c> to find the number's size. Decimal
    /// conversion of a big integer is the operation that becomes ruinous as the
    /// number grows — at a million digits it is three orders of magnitude dearer
    /// than a tick, and doing it per frame is what makes an idle game seize up
    /// years in. The size comes off the logarithm instead.</para>
    ///
    /// <para>The mantissa comes off that same logarithm rather than from casting
    /// the number. <c>(double)value</c> is infinity above 10^308 and
    /// <c>Math.Pow(1000, tier)</c> is infinity a tier after that, so dividing one
    /// by the other yielded a <b>NaN</b> mantissa for everything past a
    /// Centillion. That was survivable only because nothing could previously
    /// reach it; on the current curve it arrives on the second day.</para>
    /// </remarks>
    /// <summary>
    /// Fewest significant figures the summary will show, for a window shrunk
    /// right down.
    /// </summary>
    /// <remarks>
    /// One, though what actually appears is one to three digits depending on
    /// where in the decade the number sits. The magnitude names go up in
    /// thousands, so the mantissa spans 1 to 999 — and 409 Quintillion cannot be
    /// shown to one significant figure without lying about it, because there is
    /// no name for a hundred quintillion to hang the other two digits on. So the
    /// floor is the integer part, and asking for fewer figures than that simply
    /// drops the decimals.
    /// </remarks>
    public const int FewestFigures = 1;

    /// <summary>
    /// Significant <i>decimal</i> figures the mantissa is good for, with the
    /// margin already taken off.
    /// </summary>
    /// <remarks>
    /// Bounded by arithmetic, not by taste. The mantissa comes from
    /// <c>Math.Pow(radix, log(value) - tier*3)</c>, and that round trip through
    /// a double loses precision as the exponent grows. Measured against the
    /// exact digits from 10^6 to 10^5000, the worst case is <b>11 trustworthy
    /// figures</b>, at 10^3003. Nine leaves two figures of margin. Going past
    /// this would not show more of the number — it would show rounding noise with
    /// a confident number of digits after it.
    /// </remarks>
    private const double Trustworthy = 9.0;

    /// <summary>
    /// Most significant figures the summary will show in base
    /// <paramref name="radix"/>, however wide the window.
    /// </summary>
    /// <remarks>
    /// What the double actually bounds is a <i>relative</i> error, and that is a
    /// property of the double rather than of the base it gets printed in — so
    /// the count converts between bases by the log of the radix, and a base that
    /// packs more into each digit is allowed fewer of them. Nine in decimal,
    /// which is what this has always shown, and seven in hexadecimal, which
    /// between them carry almost exactly the same amount of the number.
    /// </remarks>
    public static int MostFigures(int radix) =>
        Math.Max(FewestFigures, (int)(Trustworthy / Math.Log10(radix)));

    public static (string Mantissa, string Magnitude) Summarise(
        BigInteger value, int figures, int radix = 10,
        Notation notation = Notation.Short)
    {
        // The naming systems are creatures of base ten; any other radix reads
        // its own digits through the borrowed short-scale ladder, as the Hex
        // skin always has.
        if (radix != 10)
        {
            notation = Notation.Short;
        }

        // A tier is three digits, whatever a digit happens to be worth: a
        // thousand in base ten, and 1000 hex — four thousand and ninety six — in
        // base sixteen. Keeping the grouping and borrowing the names is what
        // lets one ladder serve every base, and it stays honest as long as the
        // whole display is read in its own base: the sixth digit is where
        // Million starts either way.
        var group = BigInteger.Pow(radix, 3);
        if (value < group)
        {
            return (Digits(value, radix), string.Empty);
        }

        figures = Math.Clamp(figures, FewestFigures, MostFigures(radix));

        // log10 and then a divide, rather than a logarithm in the target base
        // directly. BigInteger offers no such thing, and this costs one double
        // division on a value that is already an approximation.
        var log = BigInteger.Log10(value) / Math.Log10(radix);

        // Named beats generated: while the number sits inside a named point's
        // three decades, the name replaces the tier the ladder would have
        // offered. On the way out — including the rounding hair before the
        // boundary, which would otherwise read "1000 Googol" — the point hands
        // back to the ladder at its own upper edge.
        if (radix == 10)
        {
            foreach (var (exponent, name) in Named)
            {
                // The log of an exact power lands a float-hair either side of
                // the integer, so the doorstep gets the same forgiveness the
                // ladder's promotion rule gives its own boundaries. A billionth
                // of a decade is far below anything the display can show.
                if (log < exponent - 1e-9 || log >= exponent + 3)
                {
                    continue;
                }
                log = Math.Max(log, exponent);
                var inside = Math.Pow(10, log - exponent);
                if (inside < (double)group - 0.5 * Math.Pow(10, 3 - figures))
                {
                    return (Compose(inside, figures, 10), name.ToUpperInvariant());
                }
                log = exponent + 3;
                break;
            }
        }

        // A finite ladder owns the decades its tradition named. Below its first
        // rung the digits show raw — the myriad system genuinely has no word
        // before 10^4 — and past its last the generic tier machinery below
        // takes over, landing exactly on a tier start.
        var (first, width, rungs) = Ladder(notation);
        if (rungs.Length > 0)
        {
            // The same doorstep forgiveness the named points get: the log of an
            // exact power lands a float-hair below the integer, and without it
            // a fresh thousand reads as raw digits instead of a kilo.
            var decade = (int)Math.Floor(log + 1e-9);
            if (decade < first)
            {
                return (Digits(value, 10), string.Empty);
            }
            var rung = (decade - first) / width;
            if (rung < rungs.Length)
            {
                var inside = Math.Pow(10, log - (first + rung * width));
                var top = Math.Pow(10, width);
                if (inside >= top - 0.5 * Math.Pow(10, width - figures))
                {
                    inside /= top;
                    rung++;
                }
                if (rung < rungs.Length)
                {
                    return (Compose(inside, figures, 10), rungs[rung].ToUpperInvariant());
                }
                // Promoted off the top of the ladder: hand over at its edge.
                log = first + rungs.Length * width;
            }
        }

        var digits = (int)Math.Floor(log) + 1;
        var tier = (digits - 1) / 3;
        var scaled = Math.Pow(radix, log - tier * 3);

        // Rounding can push the mantissa over a tier boundary; promote rather
        // than print "1000.0 Thousand". The threshold has to track the precision
        // actually being shown — four figures needs 999.95, six needs 999.9995 —
        // because promoting any earlier turns "999.9 Thousand" into
        // "0.9999 Million", which is a worse answer to the same question. It is
        // half a unit of the last figure shown, which in base ten is those same
        // constants and in every other base is the same rule.
        if (scaled >= (double)group - 0.5 * Math.Pow(radix, 3 - figures))
        {
            scaled /= (double)group;
            tier++;
        }

        return (Compose(scaled, figures, radix), TierName(tier, notation).ToUpperInvariant());
    }

    /// <summary>
    /// The mantissa string. The integer part takes what it needs and the
    /// fraction gets the rest, so what stays constant is the count of
    /// significant figures rather than the width of the string.
    /// </summary>
    private static string Compose(double scaled, int figures, int radix)
    {
        // Up to four: the myriad ladder's rungs are four decades wide, so its
        // mantissa runs 1 to 9999 where every other system stops at 999.
        var integerDigits =
            scaled >= (double)radix * radix * radix ? 4 :
            scaled >= radix * radix ? 3 :
            scaled >= radix ? 2 : 1;
        return Fixed(scaled, Math.Max(0, figures - integerDigits), radix);
    }

    /// <summary>Digit characters, least significant value first. Up to base sixteen.</summary>
    /// <remarks>
    /// Uppercase, because that is how the artwork is drawn and how a folder
    /// under <c>Assets/Digits</c> gets named. Windows would not care either way;
    /// a reader of the code might.
    /// </remarks>
    public const string Alphabet = "0123456789ABCDEF";

    /// <summary>The largest base <see cref="Alphabet"/> can spell.</summary>
    public const int LargestRadix = 16;

    /// <summary>
    /// What a digit character is worth, or <c>-1</c> if it is not one — the
    /// point, for instance.
    /// </summary>
    public static int Digit(char c) => Alphabet.IndexOf(char.ToUpperInvariant(c));

    /// <summary>
    /// The whole number written out in base <paramref name="radix"/>.
    /// </summary>
    /// <remarks>
    /// <para>This is the expanded view's one expensive call, and it is expensive
    /// by nature: turning a big integer into digits is the operation that grows
    /// worse than linearly with size, which is why the summary view is careful
    /// never to reach it.</para>
    ///
    /// <para>Ten and sixteen hand straight to the framework, which has a tuned
    /// path for both — and keeping ten on <c>ToString()</c> means every skin that
    /// existed before any of this renders through exactly the code it always
    /// did. Sixteen needs its leading zero trimmed: <c>ToString("X")</c> is
    /// two's-complement, so it pads anything whose top digit is 8 to F rather
    /// than let it read back as negative.</para>
    ///
    /// <para>Everything else is long division, in chunks rather than a digit at
    /// a time. Each division is a pass over the whole number, so pulling one
    /// digit per pass would make a thousand-digit number a million-step job;
    /// dividing by the largest power of the radix that still fits a
    /// <c>ulong</c> gets twenty-odd digits per pass instead.</para>
    /// </remarks>
    /// <summary>
    /// A written-out number, grouped with separators the way the chosen
    /// notation groups them.
    /// </summary>
    /// <remarks>
    /// <para>Grouping is not universal, and picking one would quietly contradict
    /// the notation the player chose. The short and long scales and the SI
    /// prefixes all step every three digits, so they group in threes. Indian
    /// numbering steps every two after the first thousand -- a lakh is written
    /// 1,00,000 and a crore 1,00,00,000 -- so it groups three then twos.
    /// Myriad systems step every four, so they group in fours.</para>
    ///
    /// <para>Above base ten the notation has nothing to say and the convention
    /// is not decimal anyway: hexadecimal is read in fours, so a non-decimal
    /// radix takes fours whatever the notation says. That matches the Hex
    /// skin, which is the only way to reach this today.</para>
    /// </remarks>
    public static string Group(string digits, Notation notation, int radix = 10)
    {
        if (string.IsNullOrEmpty(digits) || digits.Length <= 3)
        {
            return digits;
        }

        // Indian is the only ladder here whose groups are not all one size.
        var indian = radix == 10 && notation == Notation.Indian;
        var size = radix != 10 ? 4
            : notation == Notation.Myriad ? 4
            : 3;

        var parts = new List<string>();
        var end = digits.Length;
        var first = true;
        while (end > 0)
        {
            var take = first || !indian ? size : 2;
            var start = Math.Max(0, end - take);
            parts.Add(digits[start..end]);
            end = start;
            first = false;
        }

        parts.Reverse();
        return string.Join(",", parts);
    }

    public static string Digits(BigInteger value, int radix)
    {
        if (radix == 10)
        {
            return value.ToString();
        }

        if (radix == 16)
        {
            var hex = value.ToString("X").TrimStart('0');
            return hex.Length == 0 ? "0" : hex;
        }

        if (value.IsZero)
        {
            return "0";
        }

        var chunk = (BigInteger)radix;
        var per = 1;
        while (chunk * radix <= ulong.MaxValue)
        {
            chunk *= radix;
            per++;
        }

        var chunks = new List<ulong>();
        for (var rest = value; !rest.IsZero;)
        {
            rest = BigInteger.DivRem(rest, chunk, out var part);
            chunks.Add((ulong)part);
        }

        var text = new System.Text.StringBuilder(chunks.Count * per);
        for (var i = chunks.Count - 1; i >= 0; i--)
        {
            var piece = Chunked(chunks[i], radix);
            if (i < chunks.Count - 1)
            {
                // Interior chunks keep their leading zeros. Only the first one is
                // a number in its own right; the rest are fixed-width slices of a
                // longer one, and trimming them would silently shorten it.
                text.Append('0', per - piece.Length);
            }
            text.Append(piece);
        }
        return text.ToString();
    }

    private static string Chunked(ulong value, int radix)
    {
        var text = new System.Text.StringBuilder(24);
        do
        {
            text.Insert(0, Alphabet[(int)(value % (ulong)radix)]);
            value /= (ulong)radix;
        }
        while (value > 0);
        return text.ToString();
    }

    /// <summary>
    /// <paramref name="value"/> in base <paramref name="radix"/>, with exactly
    /// <paramref name="places"/> digits after the point.
    /// </summary>
    /// <remarks>
    /// Base ten hands straight off to the framework's fixed-point formatter, so
    /// every decimal skin prints through the code it always has and none of this
    /// can have moved a digit. Other bases go the long way round: the mantissa
    /// is under <c>radix^3</c> and the places under nine, so the scaled integer
    /// sits comfortably inside a <c>long</c> at any base this supports.
    /// </remarks>
    private static string Fixed(double value, int places, int radix)
    {
        if (radix == 10)
        {
            return value.ToString("F" + places);
        }

        var whole = (long)Math.Round(value * Math.Pow(radix, places), MidpointRounding.AwayFromZero);
        var text = new System.Text.StringBuilder(16);

        for (var i = 0; i < places; i++)
        {
            text.Insert(0, Alphabet[(int)(whole % radix)]);
            whole /= radix;
        }
        if (places > 0)
        {
            text.Insert(0, '.');
        }
        do
        {
            text.Insert(0, Alphabet[(int)(whole % radix)]);
            whole /= radix;
        }
        while (whole > 0);

        return text.ToString();
    }

    /// <summary>The name of a power of a thousand, short scale. Tier 0 is unnamed.</summary>
    public static string Tier(int tier) => TierName(tier, Notation.Short);

    /// <summary>
    /// The name of a power of a thousand in the given notation's generated
    /// ladder — short-scale Conway–Wechsler, or its long-scale reading, which
    /// interleaves the same names with their <i>-illiard</i> forms: tier 3 is
    /// milliard, tier 4 is billion, so the long-scale billion is 10^12 exactly
    /// as the continent insists.
    /// </summary>
    internal static string TierName(int tier, Notation notation)
    {
        // The ladder notations fall back to short-scale names past their last
        // rung; only Long actually names tiers differently.
        var lane = notation == Notation.Long ? Notation.Long : Notation.Short;
        if (tier == _lastTier && lane == _lastNotation)
        {
            return _lastName;
        }

        _lastTier = tier;
        _lastNotation = lane;
        _lastName = tier switch
        {
            <= 0 => string.Empty,
            1 => "Thousand",
            _ when lane == Notation.Long && tier % 2 == 1 =>
                Capitalise(Zilliard(tier / 2)),
            _ when lane == Notation.Long =>
                Capitalise(Zillion(tier / 2)),
            _ => Capitalise(Zillion(tier - 1)),
        };
        return _lastName;
    }

    /// <summary>
    /// The <paramref name="z"/>th zilliard: the zillion with its tail bent —
    /// milliard, billiard, trestrigintilliard. Every zillion ends in
    /// <c>on</c>, so the swap is mechanical.
    /// </summary>
    private static string Zilliard(int z) => Zillion(z)[..^2] + "ard";

    /// <summary>The name of the <paramref name="z"/>th zillion.</summary>
    private static string Zillion(int z)
    {
        if (z < 10)
        {
            return Stem(Small[z]) + "illion";
        }

        if (z < 1000)
        {
            return Stem(Prefix(z)) + "illion";
        }

        // Past 999 the index itself is spelled in base 1000, most significant
        // group first, and the groups are strung together with `illi`. This is
        // the part that has no ceiling: 1000 is millinillion, 1000000 is
        // millinillinillion, and so on for as long as the number keeps growing.
        var groups = new List<int>();
        for (var rest = z; rest > 0; rest /= 1000)
        {
            groups.Add(rest % 1000);
        }
        groups.Reverse();

        var name = new System.Text.StringBuilder();
        for (var i = 0; i < groups.Count; i++)
        {
            var g = groups[i];
            name.Append(Stem(g < 10 ? Small[g] : Prefix(g)));
            name.Append(i == groups.Count - 1 ? "illion" : "illi");
        }
        return name.ToString();
    }

    /// <summary>
    /// The compound prefix for 10 to 999: ones, then tens, then hundreds, with
    /// the elided letter between the ones prefix and whatever follows it.
    /// </summary>
    private static string Prefix(int g)
    {
        var (one, triggers, letter) = Ones[g % 10];
        var tens = Tens[g / 10 % 10];
        var hundreds = Hundreds[g / 100];

        // The elision looks at the root that actually comes next, which is the
        // hundreds root whenever the tens digit is missing.
        var next = tens.Root.Length > 0 ? tens.Accepts : hundreds.Accepts;

        var link = string.Empty;
        foreach (var c in triggers)
        {
            if (next.Contains(c))
            {
                // Whatever the prefix always inserts, or the letter that matched
                // when it has no preference of its own.
                link = (letter == '\0' ? c : letter).ToString();
                break;
            }
        }

        return one + link + tens.Root + hundreds.Root;
    }

    /// <summary>
    /// Drop the final vowel, which is what <c>illion</c> is attached to —
    /// <c>deci</c> becomes <c>dec</c>, so <c>decillion</c> rather than
    /// <c>deciillion</c>, and <c>nonaginta</c> becomes <c>nonagint</c>.
    /// </summary>
    private static string Stem(string root) =>
        root.Length > 0 && "aeiou".Contains(root[^1]) ? root[..^1] : root;

    private static string Capitalise(string s) =>
        s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
}
