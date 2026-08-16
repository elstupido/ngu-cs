using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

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
internal sealed class Glyphs(StackPanel host)
{
    private sealed class Glyph
    {
        public required TextBlock Block;
        public required ScaleTransform Scale;
        public required TranslateTransform Offset;

        /// <summary>1 the instant the character changed, decaying to 0.</summary>
        public double Pop;
    }

    private readonly List<Glyph> _pool = [];
    private string _shown = string.Empty;

    /// <summary>How many characters are currently on screen.</summary>
    public int Count => _shown.Length;

    /// <summary>
    /// Point the display at <paramref name="text"/>, popping whatever changed.
    /// </summary>
    /// <returns>True if the number gained or lost a digit — a rollover.</returns>
    public bool Show(string text, double fontSize)
    {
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

            glyph.Block.Text = want;

            // A decimal point is not an event. Popping punctuation every time
            // the number crosses a tier reads as a stutter rather than a change.
            if (char.IsDigit(text[i]))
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
            // The transform origin is the centre so a popping digit grows about
            // itself rather than shoving its neighbours around.
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = new TransformGroup { Children = { scale, offset } },
        };

        // Tabular, lining figures. Proportional numerals change width as they
        // tick, so the number would shuffle sideways sixty times a second.
        Typography.SetNumeralAlignment(block, FontNumeralAlignment.Tabular);
        Typography.SetNumeralStyle(block, FontNumeralStyle.Lining);

        host.Children.Add(block);
        _pool.Add(new Glyph { Block = block, Scale = scale, Offset = offset });
    }

    /// <summary>
    /// Advance every effect by <paramref name="dt"/> seconds.
    /// </summary>
    public void Animate(double dt, double time, Palette palette)
    {
        for (var i = 0; i < _pool.Count; i++)
        {
            var glyph = _pool[i];

            // Pop: a spike the instant a digit changes, easing back out. This is
            // what makes the number feel alive rather than merely redrawn.
            glyph.Pop = Math.Max(0, glyph.Pop - dt / Palette.PopDecay);
            var eased = glyph.Pop * glyph.Pop;
            var s = 1 + eased * palette.PopScale;
            glyph.Scale.ScaleX = s;
            glyph.Scale.ScaleY = s;

            // Wave: gentle sine along the string, each glyph behind the last.
            var phase = time * palette.WaveSpeed + i * palette.WavePhase;
            glyph.Offset.Y = Math.Sin(phase) * palette.WaveAmplitude;

            // Hue drift: colour travelling along the digits. A band of zero
            // width gives a flat colour, which is what the plain skin wants.
            glyph.Block.Foreground = palette.Ink(i, time, eased);
        }
    }
}
