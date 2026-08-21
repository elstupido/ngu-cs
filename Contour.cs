using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Ngu;

/// <summary>
/// How far every pixel of a frame is from the nearest ink, as a greyscale
/// image: bright against the digit, dark far from it.
/// </summary>
/// <remarks>
/// <para>This is what the beat's wavefront travels through. A level in the
/// field is a contour of the glyph, so sweeping that level outward is a front
/// that keeps the digit's shape — the thing an eight-tap ring in the shader
/// cannot do at any radius, because widening it makes it straddle thin strokes
/// and break up.</para>
///
/// <para><b>Computed here rather than shipped.</b> It was baked at key time
/// first, as a third band stacked under the colour and the alpha, and that
/// worked — at the cost of nine percent more on disk, half again the decode
/// per frame, a marker file so the game knew how to divide a frame, and a
/// re-render of every skin before any of it did anything. All to carry
/// something that is a pure function of the alpha already in the file. The
/// alpha arrives; the field falls out of it in under a millisecond a frame,
/// once, when a skin loads.</para>
///
/// <para>Exact, by Felzenszwalb and Huttenlocher: a lower envelope of parabolas
/// along each row, then each column, linear in the pixel count. Not an
/// approximation of a distance transform — the distance transform.</para>
/// </remarks>
internal static class Contour
{
    /// <summary>How far from the ink the field still says anything, in pixels.</summary>
    /// <remarks>
    /// Forty. Eight bits over that range is a step of about a sixth of a pixel,
    /// far finer than the wavefront ever asks for, and forty pixels on a glyph
    /// around a hundred and forty tall is as far as a glow can travel and still
    /// belong to the digit.
    /// </remarks>
    private const double Reach = 40.0;

    /// <summary>Alpha at which a pixel counts as ink.</summary>
    /// <remarks>
    /// Low, because the neon halo the luma key preserved is genuinely part of
    /// the digit. Measuring from the hard core instead would put the field's
    /// zero somewhere inside the visible glow.
    /// </remarks>
    private const int Ink = 8;

    /// <summary>
    /// The field for one frame, from its alpha channel.
    /// </summary>
    /// <param name="bgra">The frame, four bytes per pixel, alpha last.</param>
    public static BitmapSource Of(byte[] bgra, int width, int height)
    {
        var squared = Distances(bgra, width, height);
        var map = new byte[width * height];

        for (var i = 0; i < map.Length; i++)
        {
            var away = Math.Sqrt(squared[i]);
            map[i] = (byte)Math.Round((1.0 - Math.Min(1.0, away / Reach)) * 255);
        }

        // Gray8: one channel, and holding it as four would quadruple what a
        // skin costs in memory for nothing.
        var field = BitmapSource.Create(
            width, height, 96, 96, PixelFormats.Gray8, null, map, width);
        field.Freeze();
        return field;
    }

    /// <summary>Squared distance from every pixel to the nearest ink, exactly.</summary>
    private static double[] Distances(byte[] bgra, int width, int height)
    {
        const double Far = 1e12;

        var field = new double[width * height];
        for (var i = 0; i < field.Length; i++)
        {
            field[i] = bgra[(i * 4) + 3] >= Ink ? 0 : Far;
        }

        var longest = Math.Max(width, height);
        var line = new double[longest];
        var best = new double[longest];
        var vertex = new int[longest];
        var edge = new double[longest + 1];

        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                line[x] = field[(y * width) + x];
            }

            Envelope(line, best, vertex, edge, width);

            for (var x = 0; x < width; x++)
            {
                field[(y * width) + x] = best[x];
            }
        }

        for (var x = 0; x < width; x++)
        {
            for (var y = 0; y < height; y++)
            {
                line[y] = field[(y * width) + x];
            }

            Envelope(line, best, vertex, edge, height);

            for (var y = 0; y < height; y++)
            {
                field[(y * width) + x] = best[y];
            }
        }

        return field;
    }

    /// <summary>
    /// The lower envelope of the parabolas rooted at each sample — one
    /// dimension of an exact euclidean distance transform.
    /// </summary>
    private static void Envelope(double[] f, double[] d, int[] v, double[] z, int n)
    {
        var k = 0;
        v[0] = 0;
        z[0] = double.NegativeInfinity;
        z[1] = double.PositiveInfinity;

        for (var q = 1; q < n; q++)
        {
            double crossing;
            while (true)
            {
                var p = v[k];
                crossing = ((f[q] + (q * q)) - (f[p] + (p * p))) / (2.0 * (q - p));
                if (crossing > z[k])
                {
                    break;
                }
                k--;
            }

            k++;
            v[k] = q;
            z[k] = crossing;
            z[k + 1] = double.PositiveInfinity;
        }

        k = 0;
        for (var q = 0; q < n; q++)
        {
            while (z[k + 1] < q)
            {
                k++;
            }

            var p = v[k];
            d[q] = ((q - p) * (q - p)) + f[p];
        }
    }
}
