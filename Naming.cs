using System.Numerics;

namespace Ngu;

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

    // Names change once every three decades — tens of minutes of play — while
    // this is asked sixty times a second. One slot is all the cache it needs.
    private static int _lastTier = -1;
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
        BigInteger value, int figures, int radix = 10)
    {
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

        // The integer part takes what it needs and the fraction gets the rest,
        // so what stays constant is the count of significant figures rather than
        // the width of the string.
        var integerDigits = scaled >= radix * radix ? 3 : scaled >= radix ? 2 : 1;
        var mantissa = Fixed(scaled, Math.Max(0, figures - integerDigits), radix);

        return (mantissa, Tier(tier).ToUpperInvariant());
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

    /// <summary>The name of a power of a thousand. Tier 0 is unnamed.</summary>
    public static string Tier(int tier)
    {
        if (tier == _lastTier)
        {
            return _lastName;
        }

        _lastTier = tier;
        _lastName = tier switch
        {
            <= 0 => string.Empty,
            1 => "Thousand",
            _ => Capitalise(Zillion(tier - 1)),
        };
        return _lastName;
    }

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
