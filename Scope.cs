using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace Ngu;

/// <summary>What the scope draws the waveform with.</summary>
/// <remarks>
/// Two ways of putting the same wave on screen, and both of them are the
/// number. A plain stroke was the first thing this drew and a row of numerals
/// reporting their own height was the second; both worked and neither said
/// anything the number could not say better, so both are gone. The scope is
/// not a general instrument — it is this game's number, listening.
/// </remarks>
internal enum Marks
{
    /// <summary>The number itself, its digits riding the wave.</summary>
    Number,

    /// <summary>
    /// The wave bent into the number: the trace follows the outline of the
    /// numerals, and the audio pushes it in and out along that outline.
    /// </summary>
    Traced,
}

/// <summary>
/// The number, listening: its digits carried on the wave, or its outline bent
/// by it.
/// </summary>
/// <remarks>
/// <para>A <see cref="FrameworkElement"/> drawing its own geometry rather than
/// a <c>Polyline</c> whose <c>Points</c> are rewritten. A points collection
/// raises a change notification per edit and re-measures the shape; this hands
/// the compositor one frozen geometry per frame and measures nothing.</para>
///
/// <para>Nothing here knows about audio. It is handed a span of numbers between
/// -1 and 1 and draws them, which is what let the numerals be added without
/// touching a line of the capture.</para>
///
/// <para>Type rather than the skins' artwork, deliberately, and for the reason
/// the expanded view is also type: per-glyph art is per-glyph visuals, and a
/// hundred of them changing every frame is the whole budget. The artwork is
/// also drawn to be read at ninety pixels, and nothing here is bigger than
/// twenty-six.</para>
/// </remarks>
internal sealed class Scope : FrameworkElement
{
    /// <summary>
    /// Samples asked for before the widget has been laid out and the real
    /// answer can be worked out. Nothing is drawn with them.
    /// </summary>
    private const int Fewest = 48;

    /// <summary>The most marks worth drawing, however long the number gets.</summary>
    private const int Most = 640;

    /// <summary>Pixels kept clear above and below the trace at full deflection.</summary>
    private const double Clearance = 6.0;

    /// <summary>
    /// Nominal width of a numeral as a fraction of its size, for fitting a row
    /// of them into a width. The same 0.6 the expanded view fits by.
    /// </summary>
    private const double Advance = 0.60;

    /// <summary>The range a numeral is allowed to be drawn at.</summary>
    /// <remarks>
    /// The floor is where a digit stops being a digit and becomes a speck; the
    /// ceiling is where a row of them stops being a waveform and becomes a
    /// word. Between them, how many fit is what sets the scope's resolution.
    /// </remarks>
    private const double Smallest = 7.0;
    private const double Largest = 26.0;

    /// <summary>
    /// Seconds for the last thing heard to sink back to the baseline once
    /// there is nothing playing.
    /// </summary>
    /// <remarks>
    /// <para>A fade of the whole picture, not a blend between frames. Easing
    /// each point toward the next frame's value was the first attempt at this
    /// and it was quietly wrong: a sine survives it, because consecutive
    /// frames of a sine are the same sine, but anything broadband is a
    /// different set of numbers every frame and averaging those is averaging
    /// noise — it cancels. Measured, a hi-hat came out a third of its real
    /// height while a test tone came out full, which is precisely backwards.
    /// The waveform is now drawn exactly as it arrives.</para>
    ///
    /// <para>What the fade is still for: the moment the music stops there is
    /// no waveform at all, only an empty span, and snapping flat reads as the
    /// widget breaking. Holding the last one and shrinking it reads as the
    /// sound stopping — the digits settle onto the baseline, and the traced
    /// number relaxes into its own exact outline.</para>
    /// </remarks>
    private const double Sink = 0.25;

    private double[] _shown = [];

    /// <summary>How much of <see cref="_shown"/> is still worth drawing.</summary>
    private double _fade;

    /// <summary>What the wave is drawn with.</summary>
    public Marks Mode { get; set; } = Marks.Number;

    /// <summary>
    /// The characters the current style draws — every digit of the number for
    /// <see cref="Marks.Number"/>, and the summary's few for
    /// <see cref="Marks.Traced"/>, which cuts them into shapes.
    /// </summary>
    /// <remarks>
    /// Set by the caller rather than read from anywhere: writing a big integer
    /// out is the one operation that becomes ruinous with size, and how often
    /// it is worth paying for is a question about the game rather than about
    /// drawing. See <c>MainWindow.WriteFigures</c>.
    /// </remarks>
    public string Figures
    {
        get => _figures;
        set
        {
            if (value == _figures)
            {
                return;
            }

            _figures = value;

            // The traced style is the one thing here that can change with
            // nothing playing — a silent widget still counts — and its own
            // repaint does not come from the audio.
            InvalidateVisual();
        }
    }

    private string _figures = string.Empty;

    /// <summary>The number cut into points, for <see cref="Marks.Traced"/>.</summary>
    private Stencil? _stencil;

    private int _radix = 10;

    private Pen _line = Frozen(Colors.White, 2.0);
    private Pen _rest = Frozen(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF), 1.0);

    /// <summary>The line under the numerals: the same trace, well out of the way.</summary>
    private Pen _ghost = Frozen(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF), 1.0);

    private Brush _ink = Brushes.White;
    private Typeface _face = new("Sitka Banner");

    private static Pen Frozen(Color colour, double thickness)
    {
        var pen = new Pen(new SolidColorBrush(colour), thickness)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round,
        };
        pen.Freeze();
        return pen;
    }

    /// <summary>
    /// How many samples the caller should hand over, which is how many marks
    /// there is room to draw.
    /// </summary>
    /// <remarks>
    /// <para>Neither style takes its count from the width alone. The digits
    /// take it from the number's own length, so a young number is a handful of
    /// large digits bouncing and an old one is a hundred small ones tracing a
    /// waveform — the scope gains resolution as the game is played, which is a
    /// nicer thing for a game about a number going up to do than padding the
    /// row out with repeats. The traced style takes it from how much outline
    /// the numerals came to, because the wave is being wrapped around a shape
    /// rather than laid across a width.</para>
    ///
    /// <para>Set <see cref="Figures"/> before reading this.</para>
    /// </remarks>
    public int Points
    {
        get
        {
            var width = ActualWidth;
            if (width <= 1)
            {
                return Fewest;
            }

            return Mode == Marks.Traced
                ? Shape() ? _stencil!.Points.Length : Fewest
                : Math.Clamp(
                    Math.Min(Figures.Length, (int)(width / (Smallest * Advance))), 1, Most);
        }
    }

    /// <summary>The size the digits are actually drawn at, for the count in hand.</summary>
    private double Size =>
        Math.Clamp(ActualWidth / Math.Max(1, _shown.Length) / Advance, Smallest, Largest);

    /// <summary>Take the skin's colours, and its base.</summary>
    /// <remarks>
    /// The rollover colour for the trace: it is the one each skin defines as
    /// its accent — the flare when the number gains a digit — so the scope is
    /// lit in the same colour as the thing it replaced. The magnitude colour,
    /// well down, for the baseline, which is a rule rather than a mark.
    /// </remarks>
    public void Dress(Palette palette)
    {
        if (_radix != palette.Radix)
        {
            // The traced number is fitted to a frame measured across the base's
            // own alphabet, so a skin that counts in a different base needs the
            // frame taken again. See Stencil.Frame.
            _radix = palette.Radix;
            _stencil = null;
        }

        _accent = palette.Rollover;

        var rest = palette.Magnitude;
        _rest = Frozen(Color.FromArgb(0x38, rest.R, rest.G, rest.B), 1.0);

        _glow = new DropShadowEffect
        {
            Color = _accent,
            BlurRadius = 16,
            ShadowDepth = 0,
            Opacity = GlowAtRest,
        };
        Effect = _glow;

        // Force the beat-coloured pens to be rebuilt against the new accent.
        _dressedFor = -1;
        _cast = [];
        InvalidateVisual();
    }

    // ========================================================================
    //  The beat
    // ========================================================================

    /// <summary>Degrees round the colour wheel per beat.</summary>
    /// <remarks>
    /// Enough that consecutive beats are visibly different and slow enough that
    /// it takes about sixteen of them — four bars — to come back round, so the
    /// colour drifts through a phrase rather than strobing through a rainbow.
    /// </remarks>
    private const double TurnPerBeat = 23.0;

    /// <summary>How much larger the trace is drawn at the peak of a beat.</summary>
    /// <remarks>
    /// Five per cent. It reads clearly as a pulse and it does not move the
    /// number enough to make it hard to read, which rules out anything much
    /// past this — the point is a widget that breathes, not one that lunges.
    /// </remarks>
    private const double Bloom = 0.05;

    private const double GlowAtRest = 0.5;

    /// <summary>Beats counted so far. Drives the colour.</summary>
    public int Beats { get; set; }

    /// <summary>The beat swell, 0 between beats and 1 on one.</summary>
    public double Lift { get; set; }

    private Color _accent = Colors.White;
    private DropShadowEffect? _glow;
    private readonly ScaleTransform _bloom = new();

    /// <summary>
    /// What <see cref="_line"/> and <see cref="_ghost"/> were last built for,
    /// as a beat count and a quantised lift.
    /// </summary>
    /// <remarks>
    /// A pen and its brush cannot be changed once frozen and should not be
    /// rebuilt sixty times a second for a colour that has not moved. Quantising
    /// the lift means the pens are rebuilt a few dozen times across a beat and
    /// not at all between them.
    /// </remarks>
    private int _dressedFor = -1;

    private void Colour()
    {
        var step = (int)(Lift * 64);
        var want = (Beats * 128) + step;

        if (want == _dressedFor)
        {
            return;
        }
        _dressedFor = want;

        var lit = Palette.Turn(_accent, Beats * TurnPerBeat, Lift * 0.16);

        _line = Frozen(lit, 2.0 + (Lift * 0.8));
        _ghost = Frozen(Color.FromArgb(0x30, lit.R, lit.G, lit.B), 1.0);

        var brush = new SolidColorBrush(lit);
        brush.Freeze();
        _ink = brush;

        // The numerals are laid out with the brush baked in, so a colour change
        // means casting them again.
        _cast = [];

        if (_glow is not null)
        {
            _glow.Color = lit;
            _glow.Opacity = GlowAtRest + (Lift * 0.3);
        }
    }

    /// <summary>
    /// Show <paramref name="wave"/>, or sink the last one if
    /// <paramref name="live"/> is false and there is nothing to show.
    /// </summary>
    public void Push(ReadOnlySpan<float> wave, double dt, bool live)
    {
        if (!live && _fade <= 0 && Lift <= 0)
        {
            // Nothing playing, nothing left of the last thing that was, and no
            // beat still fading:
            // the picture is a flat trace on the baseline and would be exactly
            // that again next frame. Invalidating anyway repaints it sixty
            // times a second for as long as the machine stays quiet, which for
            // a widget left open on a desktop is most of its life.
            return;
        }

        if (live)
        {
            if (_shown.Length != wave.Length)
            {
                _shown = new double[wave.Length];
            }

            for (var i = 0; i < _shown.Length; i++)
            {
                _shown[i] = wave[i];
            }

            _fade = 1;
        }
        else
        {
            // Frame-rate independent, so a hitch does not leave the picture
            // hanging around for exactly as long as the hitch lasted.
            _fade *= dt > 0 ? Math.Exp(-dt / Sink) : 0;
            if (_fade < 0.002)
            {
                _fade = 0;
            }
        }

        InvalidateVisual();
    }

    // ========================================================================
    //  Numerals
    // ========================================================================

    /// <summary>
    /// Every character the alphabet has, laid out once at the current size.
    /// </summary>
    /// <remarks>
    /// <see cref="FormattedText"/> does the shaping, measuring and line
    /// breaking in its constructor, which is far too much to do a hundred
    /// times a frame. There are only sixteen possible characters and they all
    /// share a size, so the whole set is built when the size or the colour
    /// changes and drawn from there — the per-frame cost is a glyph run per
    /// mark and nothing else.
    /// </remarks>
    private FormattedText[] _cast = [];
    private double _castAt;

    private void Cast(double size)
    {
        if (_cast.Length == Naming.Alphabet.Length && Math.Abs(size - _castAt) < 0.01)
        {
            return;
        }

        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var cast = new FormattedText[Naming.Alphabet.Length];

        for (var i = 0; i < cast.Length; i++)
        {
            cast[i] = new FormattedText(
                Naming.Alphabet[i].ToString(),
                CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                _face,
                size,
                _ink,
                dpi);
        }

        _cast = cast;
        _castAt = size;
    }

    protected override void OnRender(DrawingContext dc)
    {
        var width = ActualWidth;
        var height = ActualHeight;

        if (width <= 1 || height <= 1)
        {
            return;
        }

        Colour();

        // The pulse, as one transform over everything rather than a swell
        // worked into each style separately. About the centre, so the trace
        // breathes in place. At full lift the wave still clears the edge — the
        // clearance the styles keep is sized for exactly this.
        var scale = 1 + (Lift * Bloom);
        _bloom.ScaleX = scale;
        _bloom.ScaleY = scale;
        _bloom.CenterX = width / 2;
        _bloom.CenterY = height / 2;

        dc.PushTransform(_bloom);
        try
        {
            Paint(dc, width, height);
        }
        finally
        {
            dc.Pop();
        }
    }

    private void Paint(DrawingContext dc, double width, double height)
    {
        var count = _shown.Length;

        // The one style with something to show before a note has been played:
        // the number is a shape whether or not anything is rippling it, and it
        // has no baseline to sit on.
        if (Mode == Marks.Traced)
        {
            if (Shape())
            {
                dc.DrawGeometry(null, _line, Bent());
            }
            return;
        }

        if (count < 1)
        {
            return;
        }

        var middle = height / 2;

        // The baseline, under everything and barely there. Silence is a flat
        // trace sitting exactly on it, which reads as a scope with nothing to
        // show rather than as a widget that has stopped working.
        dc.DrawLine(_rest, new Point(0, middle), new Point(width, middle));

        var size = Size;
        Cast(size);

        // Room for the numeral itself, on top of the clearance the line gets:
        // a digit is drawn from its middle, so half of it hangs past the point
        // it marks.
        //
        // No fade in here. It belongs to the sample, and it was applied both
        // here and to the sample for a while, which made the picture sink on
        // the square of it — quicker than the constant says and quicker than
        // the traced style, which only ever applied it once.
        var swing = Math.Max(1, middle - Clearance - size * 0.5);

        // The trace, well down, under the numerals. Without it a row of digits
        // is a scatter plot; with it they are unmistakably one wave, and it
        // carries the shape through the gaps between them.
        if (count >= 2)
        {
            dc.DrawGeometry(null, _ghost, Path(width, middle, swing));
        }

        for (var i = 0; i < count; i++)
        {
            var value = _shown[i] * _fade;
            var figure = i < Figures.Length ? Naming.Digit(Figures[i]) : -1;

            if (figure < 0 || figure >= _cast.Length)
            {
                continue;
            }

            var glyph = _cast[figure];
            var x = (i + 0.5) * width / count;
            var y = middle - value * swing;

            dc.DrawText(glyph, new Point(x - glyph.Width / 2, y - glyph.Height / 2));
        }
    }

    // ========================================================================
    //  Tracing the number
    // ========================================================================

    /// <summary>
    /// How far the loudest sample pushes the outline, as a fraction of the
    /// smaller side of the widget.
    /// </summary>
    /// <remarks>
    /// Small on purpose. The number has to stay a number: past about a tenth
    /// the strokes start crossing each other on the tight corners of a 3 or an
    /// 8 and the numeral turns to soup. A twentieth is a numeral breathing,
    /// which is the effect.
    /// </remarks>
    private const double Swell = 0.07;

    private double Bulge => Math.Min(ActualWidth, ActualHeight) * Swell;

    /// <summary>
    /// Bring the cut number up to date for the room and the figures in hand.
    /// </summary>
    /// <remarks>
    /// A no-op whenever neither has changed, which is most frames — the
    /// summary's last figure turns over a few times a second at the fastest,
    /// and everything above it far less often than that.
    /// </remarks>
    private bool Shape()
    {
        if (Figures.Length == 0 || ActualWidth <= 1 || ActualHeight <= 1)
        {
            return false;
        }

        _stencil ??= new Stencil(
            _face,
            VisualTreeHelper.GetDpi(this).PixelsPerDip,
            Naming.Alphabet[..Math.Clamp(_radix, 2, Naming.Alphabet.Length)]);

        // The ripple swells outward as well as in, so the room the shape is
        // fitted to is the widget less the clearance and less what the loudest
        // sample will add back on.
        var room = Clearance + Bulge;
        return _stencil.Cut(Figures, ActualWidth - room * 2, ActualHeight - room * 2);
    }

    /// <summary>The cut number with the wave pushed through it.</summary>
    /// <remarks>
    /// The whole of the effect is <c>point + normal * sample</c>. Everything
    /// expensive — the font, the flattening, the even respacing, the normals —
    /// was done by <see cref="Stencil"/> when the number last changed, so a
    /// frame is one multiply and one add per point.
    /// </remarks>
    private Geometry Bent()
    {
        var stencil = _stencil!;
        var points = stencil.Points;
        var normals = stencil.Normals;
        var starts = stencil.Starts;
        var push = Bulge * _fade;

        var geometry = new StreamGeometry();

        using (var ink = geometry.Open())
        {
            for (var s = 0; s < starts.Length; s++)
            {
                var from = starts[s];
                var to = s + 1 < starts.Length ? starts[s + 1] : points.Length;
                if (to - from < 3)
                {
                    continue;
                }

                ink.BeginFigure(At(from), false, true);
                for (var i = from + 1; i < to; i++)
                {
                    ink.LineTo(At(i), true, false);
                }
            }
        }

        geometry.Freeze();
        return geometry;

        Point At(int i)
        {
            var sample = i < _shown.Length ? _shown[i] : 0;
            return points[i] + normals[i] * (sample * push);
        }
    }

    /// <summary>The wave under the digits, as one frozen polyline.</summary>
    /// <remarks>
    /// Each point sits in the middle of its digit's share of the width rather
    /// than at the edges of it, so the line passes through the digits it
    /// carries instead of starting half a digit outside the widget.
    /// </remarks>
    private Geometry Path(double width, double middle, double swing)
    {
        var count = _shown.Length;
        var geometry = new StreamGeometry();

        using (var ink = geometry.Open())
        {
            ink.BeginFigure(Rides(0, width, middle, swing), false, false);
            for (var i = 1; i < count; i++)
            {
                ink.LineTo(Rides(i, width, middle, swing), true, false);
            }
        }

        geometry.Freeze();
        return geometry;
    }

    private Point Rides(int i, double width, double middle, double swing) => new(
        (i + 0.5) * width / _shown.Length,
        middle - _shown[i] * _fade * swing);
}
