using System.Numerics;

namespace Ngu.Tune;

/// <summary>
/// Checks the magnitude names, and plays the whole game headless to find out
/// how long the curve in <see cref="Pacing"/> actually takes.
/// </summary>
/// <remarks>
/// The curve is tuned in wall-clock and runs for about a month, so it cannot be
/// verified by watching it. This runs the same growth loop the widget runs, at a
/// fixed step, and reports when each landmark falls — which turns "does this feel
/// right" into a table anyone can argue with before waiting a month to find out.
/// </remarks>
internal static class Program
{
    private const int Shift = 32;
    private const double LogTwo = 0.30102999566398;

    private static int Main()
    {
        var failures = Names() + Collisions() + Summaries() + Notations() + Bases() + Precision();
        Hex();
        Widths();
        Simulate(Difficulty.Default);
        Difficulties();
        Console.WriteLine();
        Console.WriteLine(failures == 0 ? "names: all ok" : $"names: {failures} FAILED");
        return failures == 0 ? 0 : 1;
    }

    /// <summary>
    /// How long the whole game runs at each setting, so the blurb in the menu
    /// can be checked rather than guessed at.
    /// </summary>
    private static void Difficulties()
    {
        Console.WriteLine();
        Console.WriteLine("difficulty");
        foreach (var d in Difficulty.All)
        {
            var days = RunTo(3003, d) / 86400;
            Console.WriteLine($"  {d.Name,-10} x{d.Speed,-5:F2} {days,6:F1} days to Millillion");
        }
    }

    /// <summary>Seconds of play to reach a given size, at a given setting.</summary>
    private static double RunTo(double target, Difficulty difficulty)
    {
        var scaled = BigInteger.One << Shift;
        var elapsed = 0.0;

        while (elapsed < 3000 * 86400)
        {
            var decades = (scaled.GetBitLength() - Shift) * LogTwo;
            if (decades >= target)
            {
                return elapsed;
            }

            var ticks = decades < 2.5 ? Pacing.TicksPerDecade(scaled >> Shift) : 900.0;
            var pace = Pacing.At(decades) * difficulty.Speed;
            var step = decades < 3 ? 1.0 / 60.0 : 1.0;

            scaled += scaled / new BigInteger(Math.Max(1.0, Pacing.Divisor(pace, ticks, step)));
            elapsed += step;
        }

        return double.NaN;
    }

    /// <summary>
    /// The cases worth pinning: each one is a rule that is easy to get wrong.
    /// </summary>
    private static int Names()
    {
        (int Tier, string Expect)[] cases =
        [
            (0,    ""),
            (1,    "Thousand"),
            (2,    "Million"),
            (11,   "Decillion"),          // z=10, the first compound
            (14,   "Tredecillion"),       // tre offers s, deci will not take it
            (18,   "Septendecillion"),    // septe offers n, deci takes it
            (24,   "Tresvigintillion"),   // viginti takes the s
            (27,   "Sesvigintillion"),    // se offers s or x, viginti takes s
            (28,   "Septemvigintillion"), // ...and takes m from septe, not n
            (87,   "Sexoctogintillion"),  // octoginta takes x instead
            (84,   "Tresoctogintillion"),  // tre fires on octoginta's x, inserts s
            (104,  "Trescentillion"),      // ...and on centi's, which is the one
            (301,  "Trecentillion"),       // that would otherwise collide with this
            (804,  "Tresoctingentillion"),
            (101,  "Centillion"),
            (1000, "Novenonagintanongentillion"),
            (1001, "Millinillion"),       // composition begins
        ];

        var failed = 0;
        Console.WriteLine("magnitude names");
        foreach (var (tier, expect) in cases)
        {
            var got = Naming.Tier(tier);
            var ok = got == expect;
            if (!ok)
            {
                failed++;
            }
            Console.WriteLine(
                $"  {(ok ? " " : "!")} 10^{tier * 3,-5} {(got.Length == 0 ? "(none)" : got)}" +
                (ok ? "" : $"   EXPECTED {expect}"));
        }
        return failed;
    }

    /// <summary>
    /// What the summary view actually reads at various sizes. The large ones
    /// matter most: this used to produce "NaN" for anything past 10^308.
    /// </summary>
    private static int Summaries()
    {
        (BigInteger Value, string Expect)[] cases =
        [
            (0, "0"),
            (42, "42"),
            (999, "999"),
            // Four figures: what the default 570-wide window asks for. Passed as
            // a literal rather than as FewestFigures, which is the floor for a
            // window shrunk right down and is a different number.
            (1000, "1.000 THOUSAND"),
            (BigInteger.Parse("4090000"), "4.090 MILLION"),
            (BigInteger.Parse("409120000"), "409.1 MILLION"),
            (BigInteger.Parse("40912000000"), "40.91 BILLION"),
            (BigInteger.Pow(10, 33), "1.000 DECILLION"),
            // The named point and its seams: duotrigintillion right up to the
            // googol's doorstep, three decades of googol, and the ladder taking
            // back over at 10^103 mid-tier, mantissa 10.
            (BigInteger.Pow(10, 99), "1.000 DUOTRIGINTILLION"),
            (BigInteger.Pow(10, 100), "1.000 GOOGOL"),
            (BigInteger.Pow(10, 99) * 25, "2.500 GOOGOL"),
            (BigInteger.Pow(10, 102) * 3, "300.0 GOOGOL"),
            (BigInteger.Pow(10, 103), "10.00 TRESTRIGINTILLION"),
            (BigInteger.Pow(10, 303), "1.000 CENTILLION"),
            (BigInteger.Pow(10, 308), "100.0 UNCENTILLION"),    // last value a double holds
            (BigInteger.Pow(10, 309), "1.000 DUOCENTILLION"),   // first that used to be NaN
            (BigInteger.Pow(10, 3003), "1.000 MILLINILLION"),
        ];

        var failed = 0;
        Console.WriteLine();
        Console.WriteLine("summary view (at four figures, the default window)");

        // The figure count is a display decision, so check the whole range the
        // window can ask for, not just one end.
        //
        // Asking for fewer figures than the mantissa's integer part cannot be
        // honoured: the magnitude names step in thousands, so the mantissa spans
        // 1 to 999, and 409 Quintillion has no shorter honest form -- there is no
        // name for a hundred quintillion to hang the other two digits on. Below
        // that floor the decimals just run out, which is the intended behaviour
        // and is what lets the window shrink to a single digit when the mantissa
        // happens to be a single digit.
        var wide = BigInteger.Parse("409123456789012345678");   // mantissa 409, floor of 3
        var narrow = BigInteger.Parse("4091234567890123456");   // mantissa 4.09, floor of 1
        foreach (var value in new[] { wide, narrow })
        {
            for (var f = Naming.FewestFigures; f <= Naming.MostFigures(10); f++)
            {
                var (m, _) = Naming.Summarise(value, f);
                var significant = m.Replace(".", "").TrimStart('0').Length;
                var floor = m.Split('.')[0].Length;
                var want = Math.Max(f, floor);
                if (significant != want)
                {
                    failed++;
                    Console.WriteLine($"  ! asked {f}, floor {floor}, got {significant}: {m}");
                }
            }
        }

        foreach (var (value, expect) in cases)
        {
            // Four figures explicitly: the running game picks this from the
            // window width, but a test wants a fixed answer.
            var (mantissa, magnitude) = Naming.Summarise(value, 4);
            var got = (mantissa + " " + magnitude).Trim();
            var ok = got == expect;
            if (!ok)
            {
                failed++;
            }
            Console.WriteLine($"  {(ok ? " " : "!")} {got,-22}" + (ok ? "" : $"   EXPECTED {expect}"));
        }
        return failed;
    }

    /// <summary>
    /// The other naming systems: each ladder's rungs, both seams — where raw
    /// digits become the first rung, and where the last rung hands over to the
    /// generated ladder — and the googol, which outranks every system.
    /// </summary>
    private static int Notations()
    {
        (Notation Notation, BigInteger Value, string Expect)[] cases =
        [
            // Long scale: the -illiards interleave, so billion is 10^12 and
            // the long-scale centillion sits at 10^600.
            (Notation.Long, BigInteger.Pow(10, 9), "1.000 MILLIARD"),
            (Notation.Long, BigInteger.Pow(10, 12), "1.000 BILLION"),
            (Notation.Long, BigInteger.Pow(10, 15), "1.000 BILLIARD"),
            (Notation.Long, BigInteger.Pow(10, 100), "1.000 GOOGOL"),
            (Notation.Long, BigInteger.Pow(10, 303), "1.000 QUINQUAGINTILLIARD"),
            (Notation.Long, BigInteger.Pow(10, 600), "1.000 CENTILLION"),

            // Indian: two decades a rung, mahashankh the last word at 10^19,
            // and the generator waiting at 10^21 with a sextillion.
            (Notation.Indian, 12345, "12.35 THOUSAND"),
            (Notation.Indian, BigInteger.Pow(10, 5), "1.000 LAKH"),
            (Notation.Indian, BigInteger.Pow(10, 7) * 25, "25.00 CRORE"),
            (Notation.Indian, BigInteger.Pow(10, 19), "1.000 MAHASHANKH"),
            (Notation.Indian, BigInteger.Pow(10, 21), "1.000 SEXTILLION"),
            (Notation.Indian, BigInteger.Pow(10, 100), "1.000 GOOGOL"),

            // Myriad: no word below 10^4, four decades a rung — 1.2 chou is
            // Japan's 1.2 trillion — and the ladder ends at 10^72.
            (Notation.Myriad, 5000, "5000"),
            (Notation.Myriad, BigInteger.Pow(10, 4), "1.000 MAN"),
            (Notation.Myriad, BigInteger.Pow(10, 11) * 5, "5000 OKU"),
            (Notation.Myriad, BigInteger.Pow(10, 12) * 12 / 10, "1.200 CHOU"),
            (Notation.Myriad, BigInteger.Pow(10, 68), "1.000 MURYOUTAISUU"),
            (Notation.Myriad, BigInteger.Pow(10, 72), "1.000 TRESVIGINTILLION"),

            // SI: kilo to quetta, then a decillion the moment it runs out.
            (Notation.Si, BigInteger.Pow(10, 3), "1.000 KILO"),
            (Notation.Si, BigInteger.Pow(10, 30), "1.000 QUETTA"),
            (Notation.Si, BigInteger.Pow(10, 32) * 9, "900.0 QUETTA"),
            (Notation.Si, BigInteger.Pow(10, 33), "1.000 DECILLION"),
        ];

        var failed = 0;
        Console.WriteLine();
        Console.WriteLine("notations (at four figures)");
        foreach (var (notation, value, expect) in cases)
        {
            var (m, magnitude) = Naming.Summarise(value, 4, 10, notation);
            var got = (m + " " + magnitude).Trim();
            var ok = got == expect;
            if (!ok)
            {
                failed++;
            }
            Console.WriteLine($"  {(ok ? " " : "!")} {notation,-7} {got,-26}" + (ok ? "" : $"EXPECTED {expect}"));
        }

        // Long scale must be as collision-free within itself as short is: the
        // -illiard interleave may never repeat a name the long ladder already
        // used. (Sharing names with the SHORT ladder at different powers —
        // billion above all — is the two systems' famous quarrel, recorded in
        // the registry, and the whole reason the notation is a choice.)
        var seen = new Dictionary<string, int>();
        var clashes = 0;
        for (var tier = 1; tier <= 6000; tier++)
        {
            var name = Naming.TierName(tier, Notation.Long);
            if (seen.TryGetValue(name, out var first))
            {
                clashes++;
                if (clashes <= 5)
                {
                    Console.WriteLine($"  ! long tiers {first} and {tier} are both {name}");
                }
                continue;
            }
            seen[name] = tier;
        }
        Console.WriteLine(clashes == 0
            ? "    long-scale names, all distinct"
            : $"    {clashes} long-scale collisions");

        return failed + clashes;
    }

    /// <summary>
    /// How often the mantissa shows more figures than it was asked for.
    /// </summary>
    /// <remarks>
    /// <para>It happens when the mantissa lands a hair under a power of the
    /// radix: <c>Math.Pow</c> returns 255.99999 where the value is exactly 256,
    /// so the integer part is measured as two digits, two decimals are allotted
    /// to make four figures, and then the rounding carries back up to three
    /// integer digits — <c>100.00</c>, which is five. The count of figures is
    /// decided before the rounding that can change it.</para>
    ///
    /// <para>This is not new and is not about the radix; it is measured here for
    /// both, so the size of it is known rather than assumed. It only ever adds a
    /// digit, never drops one, and only within a hair of an exact power.</para>
    /// </remarks>
    private static void Widths()
    {
        Console.WriteLine();
        // Spread() deliberately includes an all-nines value, which is the case
        // that provokes this every time, so the rate below is a worst case and
        // not a frequency anyone would meet by playing.
        Console.WriteLine("mantissas wider than asked for (adversarial sample)");

        foreach (var radix in new[] { 10, 16 })
        {
            var asked = 0;
            var over = 0;

            for (var e = 4; e <= 2000; e++)
            {
                foreach (var value in Spread(e))
                {
                    for (var f = 3; f <= Naming.MostFigures(radix); f++)
                    {
                        var (m, _) = Naming.Summarise(value, f, radix);
                        var whole = m.Split('.')[0].Length;
                        var significant = m.Replace(".", "").Length;
                        asked++;
                        if (significant > Math.Max(f, whole))
                        {
                            over++;
                        }
                    }
                }
            }

            Console.WriteLine($"    base {radix,-3} {over} of {asked}  ({100.0 * over / asked:F2}%)");
        }
    }

    /// <summary>
    /// No two magnitudes may share a name.
    /// </summary>
    /// <remarks>
    /// The whole elision apparatus exists for this and nothing else, so it is
    /// worth checking directly rather than inferring from a handful of spellings.
    /// It found one: <c>tre</c> was matching only on <c>s</c>, which made the
    /// 103rd zillion <i>trecentillion</i> and gave it the 300th's name. Six
    /// thousand tiers covers base two out past 10^5000, which is further than
    /// any of the bases can reach.
    /// </remarks>
    private static int Collisions()
    {
        var seen = new Dictionary<string, int>();
        var clashes = 0;

        Console.WriteLine();
        Console.WriteLine("magnitude names, all distinct");
        for (var tier = 1; tier <= 6000; tier++)
        {
            var name = Naming.Tier(tier);
            if (seen.TryGetValue(name, out var first))
            {
                clashes++;
                if (clashes <= 5)
                {
                    Console.WriteLine($"  ! tier {first} and tier {tier} are both {name}");
                }
                continue;
            }
            seen[name] = tier;
        }

        Console.WriteLine(clashes == 0 ? "    6000 tiers, 6000 names" : $"  ! {clashes} collisions");
        return clashes;
    }

    /// <summary>
    /// Every base has to survive a round trip: digits out, digits back in, the
    /// same number.
    /// </summary>
    /// <remarks>
    /// Ten and sixteen hand off to the framework and are here only so a change
    /// to the chunked path cannot quietly disagree with them. The rest exercise
    /// the long division, which is the part that is easy to get subtly wrong
    /// — drop the leading zeros of an interior chunk and the number comes out
    /// shorter by however many were dropped, still looking every bit like a
    /// number.
    /// </remarks>
    private static int Bases()
    {
        BigInteger[] values =
        [
            0, 1, 15, 16, 255, 256, 4095, 4096,
            BigInteger.Pow(10, 30) + 1,
            BigInteger.Pow(2, 400) - 1,
            BigInteger.Parse("409123456789012345678901234567890"),
        ];

        var failed = 0;
        Console.WriteLine();
        Console.WriteLine("digits, and back again");
        for (var radix = 2; radix <= Naming.LargestRadix; radix++)
        {
            var bad = 0;
            foreach (var value in values)
            {
                var text = Naming.Digits(value, radix);
                var back = BigInteger.Zero;
                foreach (var c in text)
                {
                    back = back * radix + Naming.Digit(c);
                }

                var padded = text.Length > 1 && text[0] == '0';
                if (back != value || padded)
                {
                    bad++;
                }
            }

            failed += bad;
            Console.WriteLine(
                $"  {(bad == 0 ? " " : "!")} base {radix,-3} {values.Length - bad}/{values.Length}");
        }
        return failed;
    }

    /// <summary>
    /// How many figures the mantissa is actually good for — measured, rather
    /// than argued about.
    /// </summary>
    /// <remarks>
    /// <para><see cref="Naming.MostFigures"/> converts one number, the
    /// significant decimal figures a double survives the round trip with, into
    /// whatever base is on screen. This checks that conversion by doing the
    /// arithmetic exactly: read the display back as a rational, cross-multiply
    /// it against the true value, and see how many figures of that base the
    /// difference leaves standing.</para>
    ///
    /// <para>The failure being guarded against is a silent one. Ask for more
    /// figures than the double carries and nothing throws — the display simply
    /// prints noise in the last places, with all the confidence of a real
    /// digit.</para>
    ///
    /// <para>A correctly rounded display lands about <c>log(2)</c> of a figure
    /// short of the figures it shows, since the last one is rounded rather than
    /// exact. A full figure short means the last one is noise, which is where
    /// this fails.</para>
    /// </remarks>
    private static int Precision()
    {
        // Base two reaches tier 5536 at 10^5000, so the ladder has to be built
        // out that far before anything can be looked up in it.
        // Keyed to the exponent of the magnitude's base unit in its own radix's
        // digits — 3*tier for the ladder, and the named points at their own
        // off-ladder exponents (decimal only, which is the only radix they
        // appear in).
        var tiers = new Dictionary<string, int>();
        for (var t = 1; t <= 6000; t++)
        {
            tiers[Naming.Tier(t).ToUpperInvariant()] = 3 * t;
        }
        tiers["GOOGOL"] = 100;

        var failed = 0;
        Console.WriteLine();
        Console.WriteLine("mantissa precision, against exact digits");
        Console.WriteLine($"  {"base",5} {"shows",6} {"good for",9}   worst case");

        foreach (var radix in new[] { 2, 6, 8, 10, 12, 16 })
        {
            var figures = Naming.MostFigures(radix);
            var worst = double.MaxValue;
            var worstAt = 0;

            for (var e = 4; e <= 5000; e += e < 60 ? 1 : 37)
            {
                foreach (var value in Spread(e))
                {
                    var good = Trusted(value, figures, radix, tiers);
                    if (good < worst)
                    {
                        worst = good;
                        worstAt = e;
                    }
                }
            }

            // One whole figure of slack, which is the width of the gap between
            // "the last digit is rounded" and "the last digit is invented".
            var ok = worst >= figures - 1.0;
            if (!ok)
            {
                failed++;
            }
            Console.WriteLine(
                $"  {(ok ? " " : "!")}{radix,4} {figures,6} {worst,9:F1}   at 10^{worstAt}");
        }
        return failed;
    }

    /// <summary>A few different mantissas at each size, not just the round one.</summary>
    private static IEnumerable<BigInteger> Spread(int exponent)
    {
        var ten = BigInteger.Pow(10, exponent);
        yield return ten;
        yield return ten * 7 / 3;
        yield return ten * 61 / 7;
        yield return ten - 1;
    }

    /// <summary>
    /// Figures of base <paramref name="radix"/> the summary gets right for this
    /// value.
    /// </summary>
    private static double Trusted(
        BigInteger value, int figures, int radix, Dictionary<string, int> tiers)
    {
        var (mantissa, magnitude) = Naming.Summarise(value, figures, radix);
        if (!tiers.TryGetValue(magnitude, out var exponent))
        {
            // Below the first magnitude name the digits are exact, so there is
            // nothing here to be wrong about.
            return double.MaxValue;
        }

        var point = mantissa.IndexOf('.');
        var places = point < 0 ? 0 : mantissa.Length - point - 1;

        var shown = BigInteger.Zero;
        foreach (var c in mantissa)
        {
            if (c != '.')
            {
                shown = shown * radix + Naming.Digit(c);
            }
        }

        // The display claims shown x radix^(3*tier - places). Cross-multiplied
        // rather than divided, so the comparison stays exact integer arithmetic
        // — a double gave up at 10^308, long before any of the interesting
        // cases.
        var scale = exponent - places;
        var up = BigInteger.Pow(radix, Math.Max(0, scale));
        var down = BigInteger.Pow(radix, Math.Max(0, -scale));

        var difference = BigInteger.Abs(shown * up - value * down);
        if (difference.IsZero)
        {
            return double.MaxValue;
        }

        // The relative error, expressed in figures of this base. Logarithms
        // rather than a division, because both sides of it are far past what a
        // double holds.
        return (BigInteger.Log10(value * down) - BigInteger.Log10(difference)) / Math.Log10(radix);
    }

    /// <summary>What a hexadecimal skin actually reads, so it can be looked at.</summary>
    private static void Hex()
    {
        (BigInteger Value, string Note)[] cases =
        [
            (255, "one byte"),
            (4095, "last value before a magnitude name"),
            (4096, "1000 hex, where the names start"),
            (65535, "two bytes"),
            (BigInteger.Pow(2, 32), "a 32-bit counter rolling over"),
            (BigInteger.Pow(10, 33), "a decimal Decillion"),
            (BigInteger.Pow(10, 3003), "a decimal Millillion"),
        ];

        Console.WriteLine();
        Console.WriteLine("hexadecimal skin, at four figures");
        foreach (var (value, note) in cases)
        {
            var (m, magnitude) = Naming.Summarise(value, 4, 16);
            var decimalForm = Naming.Summarise(value, 4);
            Console.WriteLine(
                $"  {(m + " " + magnitude).Trim(),-26}" +
                $" {(decimalForm.Mantissa + " " + decimalForm.Magnitude).Trim(),-24} {note}");
        }
    }

    /// <summary>Run the curve and report when each landmark is reached.</summary>
    private static void Simulate(Difficulty difficulty)
    {
        (double Decades, string Name)[] landmarks =
        [
            (2, "100"),
            (3, "Thousand"),
            (6, "Million"),
            (33, "Decillion"),
            (63, "Vigintillion"),
            (303, "Centillion"),
            (1000, "10^1000"),
            (2000, "10^2000"),
            (3003, "Millillion"),
        ];

        var scaled = BigInteger.One << Shift;
        var elapsed = 0.0;
        var next = 0;

        Console.WriteLine();
        Console.WriteLine($"pace curve ({difficulty.Name})");
        Console.WriteLine($"  {"reaches",-14} {"after",-12} {"pace",8} {"per decade",12}");

        while (next < landmarks.Length && elapsed < 400 * 86400)
        {
            var decades = (scaled.GetBitLength() - Shift) * LogTwo;

            var ticks = decades < 2.5 ? Pacing.TicksPerDecade(scaled >> Shift) : 900.0;

            // The opening runs at the widget's real rate. A decade is only nine
            // digit changes wide down there, so each step is a large fraction of
            // the number and a coarse step would measure the discretisation
            // rather than the curve. It costs nothing — the whole opening is
            // minutes. Everything after is stepped a second at a time, which
            // covers a month in a few seconds of real work and stays inside a
            // percent.
            var step = decades < 3 ? 1.0 / 60.0 : 1.0;

            if (decades >= landmarks[next].Decades)
            {
                var reached = Pacing.At(decades) * difficulty.Speed;
                Console.WriteLine(
                    $"  {landmarks[next].Name,-14} {Human(elapsed),-12}" +
                    $" {reached,6:F2}/s {Human(Pacing.SecondsPerDecade(reached, ticks)),12}");
                next++;
                continue;
            }

            var pace = Pacing.At(decades) * difficulty.Speed;
            scaled += scaled / new BigInteger(Math.Max(1.0, Pacing.Divisor(pace, ticks, step)));
            elapsed += step;
        }

        if (next < landmarks.Length)
        {
            Console.WriteLine($"  (gave up before {landmarks[next].Name})");
        }
    }

    private static string Human(double seconds) => seconds switch
    {
        < 90 => $"{seconds:F0}s",
        < 5400 => $"{seconds / 60:F0}m",
        < 172800 => $"{seconds / 3600:F1}h",
        _ => $"{seconds / 86400:F1}d",
    };
}
