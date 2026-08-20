namespace Ngu;

/// <summary>
/// A complex fast Fourier transform, radix two, in place.
/// </summary>
/// <remarks>
/// <para>Written out rather than taken from a library, which is the opposite of
/// what <see cref="Listen"/> does about WASAPI and for the opposite reason: a
/// power-of-two Cooley-Tukey is fifty lines of the most thoroughly settled code
/// in signal processing, and the alternative was a megabyte of general-purpose
/// numerics to call one function. It is checked against a direct transform in
/// the test harness, which is the only reason writing it out is defensible.</para>
///
/// <para><b>The inverse is not scaled.</b> A mathematically complete inverse
/// divides by the length; this does not, because the reference implementation
/// being matched — Kiss FFT, as built into BTrack — does not either, and the
/// autocorrelation in <see cref="Beat"/> is calibrated against that. Dividing
/// here would quietly shrink the tempo estimate's input by a factor of a
/// thousand.</para>
/// </remarks>
internal sealed class Fft
{
    private readonly int _size;

    /// <summary>Where each input index moves to, bit-reversed.</summary>
    private readonly int[] _scrambled;

    /// <summary>
    /// Twiddle factors for the whole transform, one table for every stage.
    /// </summary>
    /// <remarks>
    /// Indexed with a stride rather than accumulated stage by stage. Repeatedly
    /// multiplying a running factor is the shorter way to write it and it drifts:
    /// the error compounds across a thousand points, and the last bins come out
    /// visibly wrong. A table is exact everywhere and costs a few kilobytes.
    /// </remarks>
    private readonly double[] _cos;
    private readonly double[] _sin;

    public Fft(int size)
    {
        if (size < 2 || (size & (size - 1)) != 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(size), size, "A radix-two transform needs a power-of-two length.");
        }

        _size = size;

        var bits = 0;
        while (1 << bits < size)
        {
            bits++;
        }

        _scrambled = new int[size];
        for (var i = 0; i < size; i++)
        {
            var reversed = 0;
            for (var b = 0; b < bits; b++)
            {
                if ((i & (1 << b)) != 0)
                {
                    reversed |= 1 << (bits - 1 - b);
                }
            }
            _scrambled[i] = reversed;
        }

        _cos = new double[size / 2];
        _sin = new double[size / 2];
        for (var k = 0; k < size / 2; k++)
        {
            var angle = -2.0 * Math.PI * k / size;
            _cos[k] = Math.Cos(angle);
            _sin[k] = Math.Sin(angle);
        }
    }

    /// <summary>Transform in place, using <c>exp(-2πi kn/N)</c>.</summary>
    public void Forward(double[] real, double[] imaginary) => Run(real, imaginary, false);

    /// <summary>
    /// The reverse transform in place, <b>unscaled</b> — see the note on the class.
    /// </summary>
    public void Inverse(double[] real, double[] imaginary) => Run(real, imaginary, true);

    private void Run(double[] real, double[] imaginary, bool inverse)
    {
        for (var i = 0; i < _size; i++)
        {
            var j = _scrambled[i];
            if (j > i)
            {
                (real[i], real[j]) = (real[j], real[i]);
                (imaginary[i], imaginary[j]) = (imaginary[j], imaginary[i]);
            }
        }

        for (var span = 2; span <= _size; span <<= 1)
        {
            var half = span >> 1;
            var stride = _size / span;

            for (var start = 0; start < _size; start += span)
            {
                for (var j = 0; j < half; j++)
                {
                    var twiddle = j * stride;
                    var wr = _cos[twiddle];
                    var wi = inverse ? -_sin[twiddle] : _sin[twiddle];

                    var low = start + j;
                    var high = low + half;

                    var xr = (real[high] * wr) - (imaginary[high] * wi);
                    var xi = (real[high] * wi) + (imaginary[high] * wr);

                    real[high] = real[low] - xr;
                    imaginary[high] = imaginary[low] - xi;
                    real[low] += xr;
                    imaginary[low] += xi;
                }
            }
        }
    }
}
