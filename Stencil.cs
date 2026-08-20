using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Ngu;

/// <summary>
/// A number cut into points: the outline of its characters, resampled at even
/// spacing, with a normal at every point to push it along.
/// </summary>
/// <remarks>
/// <para>What this exists for is one line in <see cref="Scope"/> —
/// <c>point + normal * sample</c> — which bends the scope's trace into the
/// shape of the number and lets the audio ripple it. Everything here is in
/// service of that line being cheap enough to run at sixty frames a second.</para>
///
/// <para>The shapes come from the typeface rather than from artwork or a
/// folder of SVGs. WPF will hand over the exact outline of any glyph in any
/// installed font — <see cref="FormattedText.BuildGeometry"/> and then
/// <see cref="Geometry.GetFlattenedPathGeometry(double, ToleranceType)"/> —
/// which is the same vector data an SVG would carry, in the widget's own face,
/// for every character every base needs, with nothing to draw and nothing to
/// ship. Should a hand-drawn numeral ever be wanted instead, the only thing
/// that has to change is where <see cref="Cut"/> gets its geometry:
/// <c>Geometry.Parse</c> takes SVG path data directly.</para>
///
/// <para>Two caches, because the two costs are different. Cutting a character
/// out of the font is expensive and depends on nothing but the character, so
/// it is done once each and kept. Laying those characters out and resampling
/// them depends on the number, which changes several times a second, so it is
/// redone — but only from the cached outlines, which makes it a walk over a
/// few hundred points rather than a trip through the font.</para>
/// </remarks>
internal sealed class Stencil(Typeface face, double dpi, string alphabet)
{
    /// <summary>Em size the characters are cut at, before being scaled to fit.</summary>
    /// <remarks>
    /// Any size would do — the result is scaled to the widget regardless. A
    /// hundred is large enough that the flattening tolerance below is a small
    /// fraction of it and small enough to read in a debugger.
    /// </remarks>
    private const double Nominal = 100.0;

    /// <summary>
    /// How far the flattened polyline may stray from the true curve, at
    /// <see cref="Nominal"/>.
    /// </summary>
    /// <remarks>
    /// A twentieth of a unit in a hundred-unit em. The outline is scaled up
    /// from here, so this error scales with it: at a numeral filling a
    /// 240-pixel widget the scale is about two and the error a tenth of a
    /// pixel, which is under the resampling that follows it anyway.
    /// </remarks>
    private const double Fine = 0.05;

    /// <summary>Points spent on each character.</summary>
    /// <remarks>
    /// Spread over that character's contours by length, so an <c>8</c> gets the
    /// same total as a <c>1</c> but spends it on three times as much outline.
    /// A hundred and seventy-six puts a point every couple of pixels on a
    /// numeral filling the widget — fine enough that the serifs survive the
    /// respacing, which at half that they visibly did not.
    /// </remarks>
    private const int Each = 176;

    /// <summary>The fewest points a contour is worth drawing with.</summary>
    private const int Least = 12;

    private readonly Dictionary<char, Letter?> _letters = [];

    /// <summary>One character's outline, at <see cref="Nominal"/>.</summary>
    private sealed record Letter(Point[][] Contours, double Advance);

    /// <summary>
    /// The box every number is fitted into, whatever digits it happens to be
    /// made of: one cell wide per numeral, and tall enough for the tallest and
    /// deepest numeral the base has.
    /// </summary>
    /// <remarks>
    /// <para>This is the whole answer to a number that jumps. Sitka's figures
    /// are <b>old-style</b> — 6 and 8 rise above the others, 3, 4, 5, 7 and 9
    /// drop below them — and they are <b>proportional</b>, a 1 being visibly
    /// narrower than a 7. Fitting the shape to the ink of whatever is on
    /// screen therefore rescaled and recentred the entire number every time
    /// any digit ticked, which at sixty a second is a number having a
    /// seizure.</para>
    ///
    /// <para>Measured once across the base's whole alphabet instead, so the
    /// frame is a property of the typeface rather than of the moment. The
    /// digits still differ in height, because that is what the face is and the
    /// face is not being changed — but they differ inside a frame that never
    /// moves, which is the difference between old-style figures and a
    /// glitch.</para>
    ///
    /// <para>The cell is this file doing by hand what
    /// <c>Typography.NumeralAlignment="Tabular"</c> does for the digit rows
    /// elsewhere in the widget. <see cref="FormattedText"/> has no way to ask
    /// a font for its tabular figures, so every numeral is given the widest
    /// numeral's advance and centred in it.</para>
    /// </remarks>
    private sealed record Frame(double Cell, double Top, double Height);

    private Frame? _frame;

    private Frame Measure()
    {
        if (_frame is not null)
        {
            return _frame;
        }

        var cell = 0.0;
        var top = double.MaxValue;
        var foot = double.MinValue;

        foreach (var c in alphabet)
        {
            if (Carve(c) is not { } letter)
            {
                continue;
            }

            cell = Math.Max(cell, letter.Advance);

            foreach (var contour in letter.Contours)
            {
                foreach (var point in contour)
                {
                    top = Math.Min(top, point.Y);
                    foot = Math.Max(foot, point.Y);
                }
            }
        }

        // A face with no outlines at all for its own numerals. Nothing will be
        // drawn either way; this only keeps the arithmetic below off zero.
        return _frame = cell > 0 && foot > top
            ? new Frame(cell, top, foot - top)
            : new Frame(Nominal, 0, Nominal);
    }

    private string _text = string.Empty;
    private double _width;
    private double _height;

    /// <summary>The resampled outline, all contours end to end.</summary>
    public Point[] Points { get; private set; } = [];

    /// <summary>The unit normal at each point — the direction the ripple pushes.</summary>
    public Vector[] Normals { get; private set; } = [];

    /// <summary>Where each contour begins in <see cref="Points"/>.</summary>
    public int[] Starts { get; private set; } = [];

    /// <summary>
    /// Bring the shape up to date for <paramref name="text"/> in a box of
    /// <paramref name="width"/> by <paramref name="height"/>.
    /// </summary>
    /// <returns>False when there is nothing to draw.</returns>
    public bool Cut(string text, double width, double height)
    {
        if (text == _text
            && Math.Abs(width - _width) < 0.5
            && Math.Abs(height - _height) < 0.5)
        {
            return Points.Length > 0;
        }

        _text = text;
        _width = width;
        _height = height;
        Points = [];
        Normals = [];
        Starts = [];

        if (text.Length == 0 || width <= 1 || height <= 1)
        {
            return false;
        }

        // Laid out here rather than handed to the text engine as a string.
        // Kerning between numerals is nothing, and doing it by hand is what
        // lets each character be cut from the font once and reused wherever it
        // turns up in whatever the number currently is — and what allows the
        // fixed cell below.
        var frame = Measure();
        var placed = new List<(Letter Letter, double At)>(text.Length);
        var pen = 0.0;

        foreach (var c in text)
        {
            var letter = Carve(c);
            if (letter is null)
            {
                continue;
            }

            // A numeral gets the frame's cell and sits in the middle of it. The
            // point keeps its own advance, which is narrower and should be — and
            // which costs nothing in stability, because the mantissa always
            // carries exactly one of them however the number grows.
            var cell = alphabet.Contains(c) ? frame.Cell : letter.Advance;

            placed.Add((letter, pen + (cell - letter.Advance) / 2));
            pen += cell;
        }

        if (placed.Count == 0 || pen <= 0)
        {
            return false;
        }

        // Against the frame, never against this number's own ink. See Frame.
        var scale = Math.Min(width / pen, height / frame.Height);
        var left = (width - pen * scale) / 2;
        var top = (height - frame.Height * scale) / 2;

        var points = new List<Point>(Each * placed.Count);
        var starts = new List<int>();

        foreach (var (letter, at) in placed)
        {
            // Each character's points shared out by how much outline each of
            // its contours carries, so the ring of an 8 and its two counters
            // all end up sampled at about the same spacing.
            var lengths = new double[letter.Contours.Length];
            var total = 0.0;

            for (var i = 0; i < letter.Contours.Length; i++)
            {
                lengths[i] = Around(letter.Contours[i]) * scale;
                total += lengths[i];
            }

            if (total <= 0)
            {
                continue;
            }

            for (var i = 0; i < letter.Contours.Length; i++)
            {
                var count = Math.Max(Least, (int)Math.Round(Each * lengths[i] / total));
                starts.Add(points.Count);
                Resample(
                    letter.Contours[i],
                    count,
                    p => new Point(
                        left + (p.X + at) * scale,
                        top + (p.Y - frame.Top) * scale),
                    points);
            }
        }

        if (points.Count < 3)
        {
            return false;
        }

        Points = [.. points];
        Starts = [.. starts];
        Normals = Sides(Points, Starts);
        return true;
    }

    /// <summary>Cut one character out of the font, or null if it has no shape.</summary>
    private Letter? Carve(char c)
    {
        if (_letters.TryGetValue(c, out var known))
        {
            return known;
        }

        Letter? letter = null;

        try
        {
            var text = new FormattedText(
                c.ToString(),
                CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                face,
                Nominal,
                Brushes.White,
                dpi);

            var contours = Contours(text.BuildGeometry(new Point(0, 0)));
            if (contours.Length > 0)
            {
                letter = new Letter(contours, text.WidthIncludingTrailingWhitespace);
            }
        }
        catch
        {
            // A face without this character, or without an outline for it.
            // Cached as null so it is not asked for again every frame.
        }

        _letters[c] = letter;
        return letter;
    }

    /// <summary>The flattened geometry as closed rings of points.</summary>
    private static Point[][] Contours(Geometry geometry)
    {
        var flat = geometry.GetFlattenedPathGeometry(Fine, ToleranceType.Absolute);
        var rings = new List<Point[]>();

        foreach (var figure in flat.Figures)
        {
            var ring = new List<Point> { figure.StartPoint };

            foreach (var segment in figure.Segments)
            {
                switch (segment)
                {
                    case PolyLineSegment poly:
                        ring.AddRange(poly.Points);
                        break;
                    case LineSegment line:
                        ring.Add(line.Point);
                        break;
                }
            }

            // Flattening sometimes writes the closing point out and sometimes
            // leaves it implied. Every ring here is treated as closed, so a
            // written one would be a zero-length edge in the arc length.
            if (ring.Count > 1 && (ring[^1] - ring[0]).LengthSquared < 1e-9)
            {
                ring.RemoveAt(ring.Count - 1);
            }

            if (ring.Count >= 3)
            {
                rings.Add([.. ring]);
            }
        }

        return [.. rings];
    }

    /// <summary>The length once round a closed ring.</summary>
    private static double Around(Point[] ring)
    {
        var total = 0.0;
        for (var i = 0; i < ring.Length; i++)
        {
            total += (ring[(i + 1) % ring.Length] - ring[i]).Length;
        }
        return total;
    }

    /// <summary>
    /// Walk a ring at even spacing, dropping <paramref name="count"/> points
    /// along it.
    /// </summary>
    /// <remarks>
    /// By arc length rather than by vertex. The flattener spends vertices where
    /// the curve is tight, so following its own points would bunch the ripple
    /// up on every corner and stretch it thin down every straight — the shape
    /// would still be right and the wave along it would be nonsense.
    /// </remarks>
    private static void Resample(
        Point[] ring, int count, Func<Point, Point> place, List<Point> into)
    {
        var edges = ring.Length;
        var run = new double[edges + 1];

        for (var i = 0; i < edges; i++)
        {
            run[i + 1] = run[i] + (ring[(i + 1) % edges] - ring[i]).Length;
        }

        var total = run[edges];
        if (total <= 0)
        {
            return;
        }

        // The targets only ever increase, so the edge they land on only ever
        // moves forward: one pass over the ring, not a search per point.
        var edge = 0;
        for (var k = 0; k < count; k++)
        {
            var want = total * k / count;
            while (edge < edges - 1 && run[edge + 1] < want)
            {
                edge++;
            }

            var span = run[edge + 1] - run[edge];
            var t = span > 0 ? (want - run[edge]) / span : 0;
            var a = ring[edge];
            var b = ring[(edge + 1) % edges];

            into.Add(place(new Point(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t)));
        }
    }

    /// <summary>The unit normal at every point, from its neighbours round the ring.</summary>
    /// <remarks>
    /// A font's counters wind the opposite way from its outer contours — that is
    /// how the fill knows they are holes — so this comes out pointing away from
    /// the ink on both, and the ripple swells the whole numeral in and out
    /// together rather than pulling the middle of an 8 inside out.
    /// </remarks>
    private static Vector[] Sides(Point[] points, int[] starts)
    {
        var normals = new Vector[points.Length];

        for (var s = 0; s < starts.Length; s++)
        {
            var from = starts[s];
            var to = s + 1 < starts.Length ? starts[s + 1] : points.Length;
            var count = to - from;

            for (var i = 0; i < count; i++)
            {
                var back = points[from + (i - 1 + count) % count];
                var on = points[from + (i + 1) % count];
                var along = on - back;
                var length = along.Length;

                normals[from + i] = length > 0
                    ? new Vector(along.Y / length, -along.X / length)
                    : new Vector(0, -1);
            }
        }

        return normals;
    }
}
