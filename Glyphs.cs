using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Ngu;

/// <summary>
/// The number on screen, one <see cref="TextBlock"/> per character.
/// </summary>
/// <remarks>
/// A single text run would be cheaper and completely useless: every effect here
/// is per-character. One digit pops while its neighbours do not, the wave is
/// phase-shifted along the string, and the hue drifts across it. None of that is
/// expressible as one piece of text.
///
/// The glyphs are pooled. Entries are created and destroyed only when the
/// number changes *length* — a digit changing from 7 to 8 mutates the existing
/// block. At sixty ticks a second the low digits change constantly, and
/// rebuilding the visual tree that often would be the whole frame budget.
/// </remarks>
internal sealed class Glyphs(Panel host)
{
    /// <summary>The art set in use. Swapped when the skin changes.</summary>
    public Film Film { get; set; } = Film.None;

    private sealed class Glyph
    {
        public required Grid Cell;
        public required TextBlock Block;
        public required Image Picture;

        /// <summary>This glyph's own shader, once the beat has asked for one.</summary>
        public Surge? Shader;

        /// <summary>
        /// The field's pixels, reused. Read only on a beat, to seed the pond
        /// along this digit's outline.
        /// </summary>
        public byte[]? Outline;

        /// <summary>The field this glyph is currently showing, if any.</summary>
        public BitmapSource? Field;

        public required ScaleTransform Scale;
        public required TranslateTransform Offset;

        /// <summary>1 the instant the character changed, decaying to 0.</summary>
        public double Pop;

        /// <summary>
        /// Seconds since this character last changed. Drives which frame of the
        /// digit's clip is showing, so a change plays its animation from the
        /// start rather than joining one already in progress.
        /// </summary>
        public double Age;

        /// <summary>
        /// How long this position typically holds a digit before flipping, in
        /// seconds — smoothed, because the interval is not perfectly regular.
        /// The clip is fitted to it, so each position animates at its own speed.
        /// </summary>
        public double Interval = 0.5;

        /// <summary>
        /// The character this position held before the current one. The clips
        /// are transitions, so this is what selects which one plays.
        /// </summary>
        public char Previous = '\0';
    }

    private readonly List<Glyph> _pool = [];
    private string _shown = string.Empty;

    /// <summary>How many characters are currently on screen.</summary>
    public int Count => _shown.Length;

    // These once reported the measured width of the glyph run, so the summary's
    // figure count could be fitted to the art actually in use. That worked and
    // was wrong: it made the precision of the number depend on which skin was
    // showing. The count comes off fixed nominal proportions now — see
    // MainWindow.NominalDigit — so there is nothing here to measure.

    private double _size;

    /// <summary>
    /// Set the size of every glyph, present and future.
    /// </summary>
    /// <remarks>
    /// Needed because the expanded view refits as the number grows, and glyphs
    /// are pooled: a block created at one size would otherwise keep it forever
    /// while its newer neighbours came in at another.
    /// </remarks>
    public void Resize(double size)
    {
        if (Math.Abs(size - _size) < 0.01)
        {
            return;
        }
        _size = size;

        foreach (var glyph in _pool)
        {
            glyph.Block.FontSize = size;
            glyph.Picture.Height = size * 1.35;
        }
    }

    /// <summary>
    /// Point the display at <paramref name="text"/>, popping whatever changed.
    /// </summary>
    /// <returns>True if the number gained or lost a digit — a rollover.</returns>
    public bool Show(string text, double fontSize)
    {
        Resize(fontSize);
        var lengthChanged = text.Length != _shown.Length;

        while (_pool.Count < text.Length)
        {
            Add(fontSize);
        }
        while (_pool.Count > text.Length)
        {
            host.Children.RemoveAt(_pool.Count - 1);
            _pool.RemoveAt(_pool.Count - 1);
        }

        for (var i = 0; i < text.Length; i++)
        {
            var glyph = _pool[i];
            var want = text[i].ToString();
            if (glyph.Block.Text == want)
            {
                continue;
            }

            glyph.Previous = glyph.Block.Text.Length == 1 ? glyph.Block.Text[0] : '\0';
            glyph.Block.Text = want;

            // Restart this character's clip, and learn how fast this position
            // flips. Everything about the animated digit change hangs off these
            // two lines: the first says when to start, the second how fast to
            // run. Smoothed rather than taken raw, because carry from the digit
            // below makes the interval lumpy.
            glyph.Interval = glyph.Interval * 0.6 + glyph.Age * 0.4;
            glyph.Age = 0;

            // A decimal point is not an event. Popping punctuation every time
            // the number crosses a tier reads as a stutter rather than a change.
            // Written as "not the point" rather than "is a digit", because above
            // base ten the digits include letters and char.IsDigit says no to
            // every one of them.
            if (text[i] != '.')
            {
                glyph.Pop = 1.0;
            }
        }

        _shown = text;
        return lengthChanged;
    }

    private void Add(double fontSize)
    {
        var scale = new ScaleTransform(1, 1);
        var offset = new TranslateTransform(0, 0);

        var block = new TextBlock
        {
            FontFamily = new FontFamily("Sitka Banner"),
            FontSize = fontSize,
        };

        // Tabular, lining figures. Proportional numerals change width as they
        // tick, so the number would shuffle sideways sixty times a second.
        Typography.SetNumeralAlignment(block, FontNumeralAlignment.Tabular);
        Typography.SetNumeralStyle(block, FontNumeralStyle.Lining);

        var picture = new Image
        {
            Height = fontSize * 1.35,
            Stretch = Stretch.Uniform,
            Visibility = Visibility.Collapsed,
        };
        // The art is neon with a soft halo; smoothing it further only muddies it.
        RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);

        // Both live in one cell, and whichever suits the character is shown. The
        // transform sits on the cell so it applies either way, and the origin is
        // the centre so a popping character grows about itself rather than
        // shoving its neighbours around.
        var cell = new Grid
        {
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = new TransformGroup { Children = { scale, offset } },
            Children = { block, picture },
        };

        host.Children.Add(cell);
        _pool.Add(new Glyph
        {
            Cell = cell,
            Block = block,
            Picture = picture,
            Scale = scale,
            Offset = offset,
        });
    }

    /// <summary>
    /// The beat, as the digits should wear it. Null when nothing is listening,
    /// which is when the effect comes off entirely.
    /// </summary>
    /// <remarks>
    /// Set from outside every frame rather than worked out here: this class
    /// knows about pictures and has no business knowing what a beat is.
    /// </remarks>
    public Surging? Beat { get; set; }



    /// <summary>Point this glyph's shader at the beat, or take it off.</summary>
    private void Dress(Glyph glyph, ImageSource? field)
    {
        glyph.Field = field as BitmapSource;

        if (Beat is not { } beat)
        {
            // An Effect makes WPF render the glyph to an offscreen surface every
            // frame whether the shader changes anything or not, so it comes off
            // rather than being left running at zero.
            if (glyph.Picture.Effect is not null)
            {
                glyph.Picture.Effect = null;
                glyph.Shader = null;
            }
            return;
        }

        if (glyph.Shader is null)
        {
            glyph.Shader = new Surge();
            glyph.Picture.Effect = glyph.Shader;
        }

        glyph.Shader.Lift = beat.Lift;
        glyph.Shader.Core = beat.Core;
        glyph.Shader.Tint = beat.Tint;

        // In texture coordinates over the picture's own rectangle, so the rim is
        // the same width on screen however the Viewbox has scaled it.
        var w = Math.Max(1, glyph.Picture.ActualWidth);
        var h = Math.Max(1, glyph.Picture.ActualHeight);
        glyph.Shader.Reach = new Point(beat.Reach / w, beat.Reach / h);
    }

    /// <summary>
    /// Drop each digit's outline into the pond, wherever that digit currently
    /// is on the widget.
    /// </summary>
    /// <remarks>
    /// The positions are asked for fresh rather than remembered. The digits sit
    /// in a Viewbox, so they move whenever the window is resized, whenever the
    /// number gains a figure, and whenever a skin with different proportions is
    /// worn -- and a stone dropped where a digit used to be is a ripple coming
    /// out of nowhere.
    /// </remarks>
    /// <param name="pond">The water.</param>
    /// <param name="surface">The element the pond's coordinates belong to.</param>
    /// <param name="strength">How hard the beat hit.</param>
    public void Stones(Pond pond, Visual surface, double strength)
    {
        if (!pond.Ready || strength <= 0)
        {
            return;
        }

        foreach (var glyph in _pool)
        {
            if (glyph.Field is not { } field
                || glyph.Picture.Visibility != Visibility.Visible
                || glyph.Picture.ActualWidth < 1)
            {
                continue;
            }

            Rect where;
            try
            {
                where = glyph.Picture
                    .TransformToAncestor(surface)
                    .TransformBounds(new Rect(glyph.Picture.RenderSize));
            }
            catch (InvalidOperationException)
            {
                // Not laid out under that ancestor yet -- first frame after a
                // skin change or a resize. It will be next frame.
                continue;
            }

            var stride = field.PixelWidth;
            var rows = field.PixelHeight;
            var wanted = stride * rows;

            if (glyph.Outline is null || glyph.Outline.Length < wanted)
            {
                glyph.Outline = new byte[wanted];
            }

            field.CopyPixels(glyph.Outline, stride, 0);
            pond.Drop(where, glyph.Outline, stride, rows, strength);
        }
    }

    /// <summary>
    /// Advance every effect by <paramref name="dt"/> seconds.
    /// </summary>
    public void Animate(double dt, double time, Palette palette)
    {
        for (var i = 0; i < _pool.Count; i++)
        {
            var glyph = _pool[i];
            glyph.Age += dt;

            // Pop: a spike the instant a digit changes, easing back out. This is
            // what makes the number feel alive rather than merely redrawn.
            glyph.Pop = Math.Max(0, glyph.Pop - dt / Palette.PopDecay);
            var eased = glyph.Pop * glyph.Pop;

            // While the widget is listening, the digits breathe with the music
            // instead: the same scale, driven by the beat rather than by each
            // digit's own changes. They swell together, because a beat is one
            // event and staggering it would read as the number wobbling rather
            // than the room moving.
            //
            // The pop is not merely overridden but replaced -- keeping both
            // meant the fastest digits, which change many times a second, were
            // permanently at full size while the leading ones pulsed, so the
            // number appeared to lean.
            var s = Beat is { } pulse
                ? 1 + (pulse.Lift * pulse.Swell)
                : 1 + (eased * palette.PopScale);

            glyph.Scale.ScaleX = s;
            glyph.Scale.ScaleY = s;

            // Wave: gentle sine along the string, each glyph behind the last.
            var phase = time * palette.WaveSpeed + i * palette.WavePhase;
            glyph.Offset.Y = Math.Sin(phase) * palette.WaveAmplitude;

            // A picture if there is one for this character, type otherwise —
            // the decimal point has no art and stays as type, which is why both
            // live in the cell rather than one replacing the other.
            var character = glyph.Block.Text.Length == 1 ? glyph.Block.Text[0] : ' ';
            var cel = Film.Cell(glyph.Previous, character, glyph.Age, glyph.Interval);
            if (cel.Picture is not null)
            {
                glyph.Picture.Source = cel.Picture;
                glyph.Picture.Visibility = Visibility.Visible;
                glyph.Block.Visibility = Visibility.Hidden;
                Dress(glyph, cel.Field);
                continue;
            }

            glyph.Picture.Visibility = Visibility.Collapsed;
            glyph.Block.Visibility = Visibility.Visible;

            // Hue drift: colour travelling along the digits. A band of zero
            // width gives a flat colour, which is what the plain skin wants.
            glyph.Block.Foreground = palette.Ink(i, time, eased);
        }
    }
}
