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
        var failures = Names() + Summaries();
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
            for (var f = Naming.FewestFigures; f <= Naming.MostFigures; f++)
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
