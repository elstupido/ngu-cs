namespace Ngu;

/// <summary>
/// How fast the number climbs, as a function of how big it already is.
/// </summary>
/// <remarks>
/// <para><b>The one fact this is all built on:</b> the summary view's <i>third</i>
/// significant figure turns over <b>900 times per decade of the number</b> — at
/// every magnitude, forever. Below a thousand the whole value is shown instead,
/// which gives 9 ticks in the first decade and 90 in the second.</para>
///
/// <para>The third figure, not the last. The display shows five, so the fourth
/// moves ten times faster and the fifth a hundred times faster than the number
/// below. Those two are deliberately a blur: they exist so something is always
/// moving, and they are not what the curve is tuned against. <b>Do not "correct"
/// 900 to 90,000 to match the digit count</b> — that reads as a tidy-up and is
/// actually a hundredfold slowdown of the entire game.</para>
///
/// <para>Two things follow. Pace on screen depends only on how long a decade
/// takes and never on how large the number is, so one dial controls the entire
/// feel of the game. And the opening speeds up a hundredfold by itself over the
/// first two decades, because the display is showing fewer significant figures
/// there — counting 1 to 100 takes about three watchable minutes without any
/// special case for it.</para>
///
/// <para>What is tuned here is therefore <i>pace</i>, in ticks per second, at a
/// series of landmarks. The curve between them is geometric, so the regimes are
/// nameable but the number never changes speed abruptly. Move one row to retune
/// one stretch of the game without disturbing the rest.</para>
/// </remarks>
internal static class Pacing
{
    /// <summary>
    /// Ticks per second of the last shown digit, at a given size of number
    /// measured in decades — <c>log10</c> of the value.
    /// </summary>
    /// <remarks>
    /// Slow enough at the start to watch a whole digit animation, quickest
    /// around the tiers with the best names, then a long decay so the silliest
    /// names stay ahead of the player rather than being walked past.
    /// </remarks>
    private static readonly (double Decades, double Pace)[] Anchors =
    [
        (0,    0.50),   // the number is one
        (2,    0.70),   // 100 — every digit still shown
        (6,    1.20),   // Million
        (33,   2.00),   // Decillion
        (63,   2.50),   // Vigintillion — quickest the game ever gets
        (303,  2.00),   // Centillion
        (1000, 1.20),
        (2000, 0.70),
        (3003, 0.45),   // Millillion, where the names start composing
    ];

    /// <summary>
    /// Never quite stops. Past the last anchor the decay continues, so the tail
    /// keeps stretching instead of settling into a constant crawl.
    /// </summary>
    private const double Slowest = 0.01;

    private static readonly double LogTen = Math.Log(10);

    /// <summary>Ticks per second at a number of this size.</summary>
    public static double At(double decades)
    {
        if (decades <= Anchors[0].Decades)
        {
            return Anchors[0].Pace;
        }

        for (var i = 1; i < Anchors.Length; i++)
        {
            var (d1, p1) = Anchors[i];
            if (decades > d1)
            {
                continue;
            }

            var (d0, p0) = Anchors[i - 1];
            return Interpolate(d0, p0, d1, p1, decades);
        }

        // Off the end of the table: carry on along the last segment's slope.
        var (dz, pz) = Anchors[^1];
        var (dy, py) = Anchors[^2];
        return Math.Max(Slowest, Interpolate(dy, py, dz, pz, decades));
    }

    /// <summary>
    /// Geometric between the anchors — a straight line in log pace. Interpolating
    /// pace directly would put a visible kink at every landmark.
    /// </summary>
    private static double Interpolate(double d0, double p0, double d1, double p1, double at)
    {
        var t = (at - d0) / (d1 - d0);
        return p0 * Math.Pow(p1 / p0, t);
    }

    /// <summary>
    /// How many visible digit changes a decade of growth is worth, at a number
    /// of this size.
    /// </summary>
    /// <remarks>
    /// 900 a decade, which is the <i>third</i> significant figure — see the note
    /// on the class about why this is not 90,000 now the display shows five. That
    /// is the answer for the whole game above a hundred. Below it the display is
    /// showing the entire value instead, so a decade is only 90 changes at two
    /// digits and 9 at one.
    ///
    /// Without this the opening is dead. Pace is quoted in changes a second, and
    /// dividing by a flat 900 while the number is small makes the real rate a
    /// hundredfold slower than asked — measured, three minutes between digits at
    /// a value of five, and three quarters of an hour to reach a hundred.
    /// </remarks>
    public static double TicksPerDecade(System.Numerics.BigInteger value) =>
        value < 10 ? 9.0 : value < 100 ? 90.0 : 900.0;

    /// <summary>
    /// What to divide the number by to grow it over <paramref name="dt"/>
    /// seconds at this pace.
    /// </summary>
    /// <remarks>
    /// Growth is <c>value += value / n</c>, so <c>1/n</c> is the fraction gained.
    /// Wanting <paramref name="pace"/> changes a second, when a decade is worth
    /// <paramref name="ticksPerDecade"/> of them, means <c>ln(10) * pace /
    /// ticksPerDecade</c> per second — hence this.
    ///
    /// Driven by real elapsed time rather than by the nominal tick rate. The
    /// curve is tuned in wall-clock over a month, and dropped frames would
    /// otherwise stretch the whole game silently.
    /// </remarks>
    public static double Divisor(double pace, double ticksPerDecade, double dt) =>
        ticksPerDecade / (LogTen * pace * dt);

    /// <summary>Seconds to climb by a factor of ten. Diagnostics.</summary>
    public static double SecondsPerDecade(double pace, double ticksPerDecade) =>
        ticksPerDecade / pace;
}
