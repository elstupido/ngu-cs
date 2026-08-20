using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Ngu;

/// <summary>
/// One body of water behind the whole number. Every digit drops a stone into
/// it; the ripples cross the gaps between them and interfere.
/// </summary>
/// <remarks>
/// <para><b>Where this comes from.</b> The ripples are the classic ripple-tank
/// algorithm — a finite difference solve of the damped wave equation, four
/// neighbours minus the previous frame, times a damping factor. Four lines, and
/// interference, reflection and resonance come free because it is solving the
/// wave equation rather than imitating one. The trail is MilkDrop's core loop,
/// the same one in Winamp's AVS and everything descended from either: keep the
/// last frame, fade it, warp it slightly, draw over it. MilkDrop 1.04 is BSD and
/// 2.25c was source-released; projectM is LGPL. All readable, none of it a
/// dependency worth taking for this.</para>
///
/// <para><b>Why the CPU.</b> A WPF <c>ShaderEffect</c> is a single-pass filter:
/// no render targets, no ping-pong, no feedback. The loop those visualisers are
/// built on is exactly what cannot run on the GPU here. So the water is
/// simulated in managed code on a coarse grid and the shader only colours it.</para>
///
/// <para><b>One pond, not one per digit.</b> Ponds behind each glyph were the
/// first shape this took and it was wrong twice over: a ripple died at the edge
/// of its own digit instead of travelling, and five independent simulations
/// firing together read as five effects rather than one. A number is one object
/// on one surface.</para>
/// </remarks>
internal sealed class Pond
{
    /// <summary>
    /// Roughly how many cells the pond is allowed, whatever size the window is.
    /// </summary>
    /// <remarks>
    /// A budget rather than a resolution, because the widget is resizable and
    /// the simulation must not get slower as it is dragged bigger. The grid is
    /// fitted to the window's shape inside this count, so a wide window gets a
    /// wide shallow grid and the cost stays flat. Twenty thousand at four steps
    /// a frame is a few million operations a second, which is nothing.
    /// </remarks>
    private const int Cells = 20000;

    /// <summary>Simulation steps per displayed frame, and so the wave's speed.</summary>
    /// <remarks>
    /// The scheme moves exactly one cell per step. Four is what makes a ripple
    /// cross a widget in about the time between beats, rather than lagging a
    /// second behind the music.
    /// </remarks>
    private const int Steps = 4;

    /// <summary>How much of a wave survives each step.</summary>
    /// <remarks>
    /// Tunable, because it is the difference between a ripple and a mess. Near
    /// one the water is almost lossless: fronts cross the widget, come back,
    /// and cross what the next beat put in, until the surface is interference
    /// with no recognisable waves in it. The default is well short of that.
    /// </remarks>
    public double Damping { get; set; } = 0.955;

    /// <summary>
    /// How much of a wave the boundary gives back: 1 is a hard wall, 0 an open
    /// edge that swallows whatever reaches it.
    /// </summary>
    /// <remarks>
    /// <para>Walls were deliberate at first, on the theory that reflection is
    /// what gives a pond a shape. Watched against music that turned out to be
    /// exactly wrong: every front comes back and re-crosses the ones behind it,
    /// and within a couple of beats there is no travelling wave left to see,
    /// only standing interference.</para>
    ///
    /// <para>Open by default. A ripple that leaves and does not return reads as
    /// a ripple; one that bounces reads as noise.</para>
    /// </remarks>
    public double Edge { get; set; }

    /// <summary>How wide the absorbing margin is, in cells.</summary>
    /// <remarks>
    /// A front has to be swallowed over some distance or the boundary is just a
    /// different hard edge. Eight cells is a few percent of the pond and enough
    /// to take a wave down without it visibly stopping.
    /// </remarks>
    private const int Margin = 8;

    /// <summary>How much of the trail survives each displayed frame.</summary>
    private const double Fade = 0.90;

    private int _width;
    private int _height;
    private double _scaleX;
    private double _scaleY;

    private double[] _now = [];
    private double[] _was = [];
    private double[] _heat = [];
    private double[] _swap = [];

    /// <summary>
    /// How much of the boundary's absorption reaches each cell: 1 well inside,
    /// falling to 0 at the very edge.
    /// </summary>
    private double[] _open = [];
    private byte[] _pixels = [];

    private WriteableBitmap? _surface;

    /// <summary>The water, for something to draw: red the wave, green the trail.</summary>
    public WriteableBitmap? Surface => _surface;

    /// <summary>Is there a pond at all yet?</summary>
    public bool Ready => _width > 0;

    /// <summary>
    /// Fit the pond to a window of this size, if it does not already.
    /// </summary>
    /// <remarks>
    /// <para>The grid keeps the window's aspect inside the cell budget, so the
    /// water is square-ish per cell however the widget is shaped — ripples stay
    /// round instead of turning into ellipses when the window is dragged
    /// wide.</para>
    ///
    /// <para>A resize starts the pond again rather than resampling it. Carrying
    /// a wave field across a change of grid means interpolating a simulation
    /// mid-flight, and the artefacts of getting that slightly wrong last until
    /// the water settles. A resize is already a large visual event; the water
    /// going still for a beat inside it is not noticeable.</para>
    /// </remarks>
    public void Fit(double width, double height)
    {
        if (width < 8 || height < 8)
        {
            return;
        }

        var aspect = width / height;
        var h = (int)Math.Round(Math.Sqrt(Cells / aspect));
        var w = (int)Math.Round(h * aspect);

        h = Math.Clamp(h, 8, 512);
        w = Math.Clamp(w, 8, 512);

        // The mapping from window to grid is wanted whether or not the grid
        // itself changed: the window can be resized by a pixel without the
        // rounded cell count moving at all.
        _scaleX = w / width;
        _scaleY = h / height;

        if (w == _width && h == _height)
        {
            return;
        }

        _width = w;
        _height = h;

        _now = new double[w * h];
        _was = new double[w * h];
        _heat = new double[w * h];
        _swap = new double[w * h];
        _pixels = new byte[w * h * 4];

        _open = new double[w * h];
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                var near = Math.Min(Math.Min(x, w - 1 - x), Math.Min(y, h - 1 - y));
                _open[(y * w) + x] = Math.Clamp(near / (double)Margin, 0, 1);
            }
        }

        _surface = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgra32, null);
    }

    /// <summary>
    /// Drop a stone shaped like one digit, where that digit is.
    /// </summary>
    /// <remarks>
    /// The point of the whole exercise. Seeding a circle would say nothing
    /// about what made it; seeding the band just outside the ink starts the
    /// front <i>as that digit's own outline</i>, and the wave equation carries
    /// it away from there, spreading and softening as a real front does.
    /// </remarks>
    /// <param name="where">The digit's rectangle, in window coordinates.</param>
    /// <param name="field">Its distance field, one byte per pixel.</param>
    /// <param name="stride">Row length of <paramref name="field"/>.</param>
    /// <param name="rows">Row count of <paramref name="field"/>.</param>
    /// <param name="strength">How hard the beat hit.</param>
    public void Drop(Rect where, byte[] field, int stride, int rows, double strength)
    {
        if (_width == 0 || strength <= 0 || where.Width <= 0 || where.Height <= 0)
        {
            return;
        }

        // The band just outside the ink. Inside it the digit is lit already;
        // far outside there is nothing to push on.
        const byte Near = 244;
        const byte Far = 210;

        var left = where.X * _scaleX;
        var top = where.Y * _scaleY;
        var wide = where.Width * _scaleX;
        var tall = where.Height * _scaleY;

        var x0 = Math.Max(0, (int)Math.Floor(left));
        var y0 = Math.Max(0, (int)Math.Floor(top));
        var x1 = Math.Min(_width - 1, (int)Math.Ceiling(left + wide));
        var y1 = Math.Min(_height - 1, (int)Math.Ceiling(top + tall));

        for (var y = y0; y <= y1; y++)
        {
            // Back from the pond into the digit's own pixels.
            var v = (y + 0.5 - top) / tall;
            if (v < 0 || v >= 1)
            {
                continue;
            }

            var row = (int)(v * rows) * stride;

            for (var x = x0; x <= x1; x++)
            {
                var u = (x + 0.5 - left) / wide;
                if (u < 0 || u >= 1)
                {
                    continue;
                }

                var sample = field[row + (int)(u * stride)];
                if (sample <= Far || sample > Near)
                {
                    continue;
                }

                _now[(y * _width) + x] -= strength;
            }
        }
    }

    /// <summary>Advance the water one displayed frame.</summary>
    /// <param name="warp">
    /// How far the trail drifts outward per frame, as a fraction of the pond.
    /// MilkDrop's warp, and why the trail moves rather than only fading.
    /// </param>
    public void Step(double warp)
    {
        if (_width == 0)
        {
            return;
        }

        for (var s = 0; s < Steps; s++)
        {
            Wave();
        }

        Trail(warp);
        Paint();
    }

    /// <summary>One step of the damped wave equation.</summary>
    private void Wave()
    {
        var w = _width;

        var loss = Damping;
        var give = Edge;

        for (var y = 1; y < _height - 1; y++)
        {
            var row = y * w;
            for (var x = 1; x < w - 1; x++)
            {
                var i = row + x;
                var next = ((_now[i - 1] + _now[i + 1] + _now[i - w] + _now[i + w]) * 0.5) - _was[i];

                // Ordinary damping everywhere, plus the boundary eating whatever
                // gets close to it. At Edge = 1 the second term is 1 and the
                // border is a hard wall again.
                _was[i] = next * loss * (give + ((1 - give) * _open[i]));
            }
        }

        (_now, _was) = (_was, _now);
    }

    /// <summary>Fade the trail, drift it, and add what the wave is doing now.</summary>
    private void Trail(double warp)
    {
        var w = _width;
        var h = _height;
        var midX = (w - 1) * 0.5;
        var midY = (h - 1) * 0.5;
        var from = 1.0 - warp;

        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                // Where this cell was a moment ago: a little nearer the middle,
                // so the trail crawls outward. Bilinear, because at this drift
                // a nearest sample stair-steps visibly.
                _swap[(y * w) + x] =
                    Sample(midX + ((x - midX) * from), midY + ((y - midY) * from)) * Fade;
            }
        }

        (_heat, _swap) = (_swap, _heat);

        // The crest is what leaves a mark, and a trough is as much of an event
        // as a peak.
        for (var i = 0; i < _heat.Length; i++)
        {
            var crest = Math.Abs(_now[i]);
            if (crest > _heat[i])
            {
                _heat[i] = crest;
            }
        }
    }

    private double Sample(double x, double y)
    {
        var x0 = (int)Math.Floor(x);
        var y0 = (int)Math.Floor(y);
        var fx = x - x0;
        var fy = y - y0;

        var x1 = Math.Clamp(x0 + 1, 0, _width - 1);
        var y1 = Math.Clamp(y0 + 1, 0, _height - 1);
        x0 = Math.Clamp(x0, 0, _width - 1);
        y0 = Math.Clamp(y0, 0, _height - 1);

        var top = (_heat[(y0 * _width) + x0] * (1 - fx)) + (_heat[(y0 * _width) + x1] * fx);
        var bottom = (_heat[(y1 * _width) + x0] * (1 - fx)) + (_heat[(y1 * _width) + x1] * fx);
        return (top * (1 - fy)) + (bottom * fy);
    }

    /// <summary>Write the water out for the shader.</summary>
    /// <remarks>
    /// <para>Red carries the wave's <i>size</i>, not its sign. The sign was
    /// kept at first, encoded about a mid grey so a trough survived an unsigned
    /// byte -- and it was never used, because a wave has two sides and the
    /// shader only ever wanted the magnitude of them.</para>
    ///
    /// <para>Keeping it was actively harmful. Mid grey means still, so zero
    /// meant a full-strength wave; and where a bilinear sample at the edge of
    /// the layer blended the last texel with the nothing beyond it, red fell
    /// toward zero and the shader painted a bright hairline right around the
    /// widget. Zero now means still, which is what the absence of water should
    /// read as.</para>
    ///
    /// <para>It is also twice the precision: a whole byte for the magnitude
    /// rather than half of one either side of the middle.</para>
    /// </remarks>
    private void Paint()
    {
        for (var i = 0; i < _now.Length; i++)
        {
            var wave = Math.Clamp(Math.Abs(_now[i]), 0, 1);
            var heat = Math.Clamp(_heat[i], 0, 1);

            var o = i * 4;
            _pixels[o + 2] = (byte)(wave * 255);
            _pixels[o + 1] = (byte)(heat * 255);
            _pixels[o + 0] = 0;
            _pixels[o + 3] = 255;
        }

        _surface!.WritePixels(new Int32Rect(0, 0, _width, _height), _pixels, _width * 4, 0);
    }
}
