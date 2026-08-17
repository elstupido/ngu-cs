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
/// <para>The fiddly part is elision. A ones prefix carries letters it <i>may</i>
/// add and each following root carries letters it <i>accepts</i>; where they
/// meet, the letter is inserted. That is why 23 is <i>tresvigintillion</i> but
/// 13 is only <i>tredecillion</i> — <c>tre</c> offers an <c>s</c>, <c>viginti</c>
/// takes it and <c>deci</c> does not. No root accepts two of the letters any
/// prefix offers, so the match is never ambiguous.</para>
/// </remarks>
internal static class Naming
{
    /// <summary>Ones prefixes, and the letter each may add before the next root.</summary>
    private static readonly (string Root, string Offers)[] Ones =
    [
        ("", ""),
        ("un", ""),
        ("duo", ""),
        ("tre", "s"),
        ("quattuor", ""),
        ("quin", ""),
        ("se", "sx"),
        ("septe", "mn"),
        ("octo", ""),
        ("nove", "mn"),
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
    /// Most significant figures the summary will show, however wide the window.
    /// </summary>
    /// <remarks>
    /// Bounded by arithmetic, not by taste. The mantissa comes from
    /// <c>Math.Pow(10, log10(value) - tier*3)</c>, and that round trip through a
    /// double loses precision as the exponent grows. Measured against the exact
    /// decimal digits from 10^6 to 10^5000, the worst case is <b>11 trustworthy
    /// figures</b>, at 10^3003. Nine leaves two figures of margin. Going past
    /// this would not show more of the number — it would show rounding noise with
    /// a confident number of digits after it.
    /// </remarks>
    public const int MostFigures = 9;

    public static (string Mantissa, string Magnitude) Summarise(BigInteger value, int figures)
    {
        if (value < 1000)
        {
            return (value.ToString(), string.Empty);
        }

        figures = Math.Clamp(figures, FewestFigures, MostFigures);

        var log = BigInteger.Log10(value);
        var digits = (int)Math.Floor(log) + 1;
        var tier = (digits - 1) / 3;
        var scaled = Math.Pow(10, log - tier * 3);

        // Rounding can push the mantissa over a tier boundary; promote rather
        // than print "1000.0 Thousand". The threshold has to track the precision
        // actually being shown — four figures needs 999.95, six needs 999.9995 —
        // because promoting any earlier turns "999.9 Thousand" into
        // "0.9999 Million", which is a worse answer to the same question.
        if (scaled >= 1000.0 - 0.5 * Math.Pow(10, -(figures - 3)))
        {
            scaled /= 1000;
            tier++;
        }

        // The integer part takes what it needs and the decimals get the rest, so
        // what stays constant is the count of significant figures rather than the
        // width of the string.
        var integerDigits = scaled >= 100 ? 3 : scaled >= 10 ? 2 : 1;
        var mantissa = scaled.ToString("F" + Math.Max(0, figures - integerDigits));

        return (mantissa, Tier(tier).ToUpperInvariant());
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
        var (one, offers) = Ones[g % 10];
        var tens = Tens[g / 10 % 10];
        var hundreds = Hundreds[g / 100];

        // The elision looks at the root that actually comes next, which is the
        // hundreds root whenever the tens digit is missing.
        var next = tens.Root.Length > 0 ? tens.Accepts : hundreds.Accepts;

        var link = string.Empty;
        foreach (var c in offers)
        {
            if (next.Contains(c))
            {
                link = c.ToString();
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
