namespace Ngu;

/// <summary>
/// How much the sound just changed: one number per hop, large when something
/// starts and small while it holds.
/// </summary>
/// <remarks>
/// <para>A port of <c>OnsetDetectionFunction</c> from BTrack, by Adam Stark,
/// Matthew Davies and Mark Plumbley — Copyright (C) 2008-2014 Queen Mary
/// University of London, GNU General Public License v3. This game is GPL-3.0
/// or later, so the port is a derivative work under the same terms, which is
/// exactly what that licence is for. <c>https://github.com/adamstark/BTrack</c></para>
///
/// <para>The measure is <b>complex spectral difference with half-wave
/// rectification</b>. Plain energy — the thing every three-line beat detector
/// on the internet uses — only sees things that get louder, so it hears a kick
/// drum and is deaf to a chord change or a bowed note. This compares each
/// frame's spectrum to a prediction made from the previous two, in magnitude
/// <i>and</i> phase, so an onset is anything that breaks the pattern rather
/// than only anything that gets loud. The rectification throws away bins that
/// got quieter, because a note ending is not a note starting.</para>
///
/// <para>Ported rather than bound: the C++ needs Kiss FFT and libsamplerate
/// built for every architecture and shipped in the depot, and it does not
/// compile under MSVC at all without patching out its variable-length arrays.
/// This is checked hop-by-hop against that C++ — patched, and built at double
/// precision — by the harness under <c>tools/BeatCheck</c>.</para>
/// </remarks>
internal sealed class Onset
{
    /// <summary>
    /// The value BTrack uses for pi, kept to the digit.
    /// </summary>
    /// <remarks>
    /// Not <see cref="Math.PI"/>, which differs from it in the fifteenth
    /// decimal. It makes no audible difference whatsoever and it makes the
    /// difference between a window that matches the reference implementation's
    /// bit for bit and one that does not, which is what lets a disagreement in
    /// the harness mean something.
    /// </remarks>
    private const double Pi = 3.14159265358979;

    private readonly int _hop;
    private readonly int _frame;
    private readonly Fft _fft;

    private readonly double[] _window;

    /// <summary>The sliding window of audio, oldest first.</summary>
    private readonly double[] _samples;

    private readonly double[] _real;
    private readonly double[] _imaginary;

    private readonly double[] _lastMagnitude;
    private readonly double[] _lastPhase;
    private readonly double[] _phaseBefore;

    public Onset(int hop, int frame)
    {
        _hop = hop;
        _frame = frame;
        _fft = new Fft(frame);

        _window = new double[frame];
        _samples = new double[frame];
        _real = new double[frame];
        _imaginary = new double[frame];
        _lastMagnitude = new double[frame];
        _lastPhase = new double[frame];
        _phaseBefore = new double[frame];

        // Hanning, over frame - 1 rather than frame. That is what the
        // reference does; it is the periodic-versus-symmetric argument and
        // either is defensible, so the one that matches wins.
        var n = (double)(frame - 1);
        for (var i = 0; i < frame; i++)
        {
            _window[i] = 0.5 * (1 - Math.Cos(2 * Pi * (i / n)));
        }
    }

    /// <summary>
    /// Take <paramref name="incoming"/> — exactly one hop of new audio — and
    /// return how much the sound changed.
    /// </summary>
    public double Next(ReadOnlySpan<double> incoming)
    {
        // Slide the window along by a hop and put the new audio at the end.
        Array.Copy(_samples, _hop, _samples, 0, _frame - _hop);
        for (var i = 0; i < _hop; i++)
        {
            _samples[_frame - _hop + i] = incoming[i];
        }

        // Window, and swap the halves on the way into the transform. The swap
        // puts the window's centre at sample zero, which makes the phase of a
        // steady tone constant from frame to frame instead of advancing by a
        // hop's worth every time — and this whole measure is built on phase
        // being predictable.
        var half = _frame / 2;
        for (var i = 0; i < half; i++)
        {
            _real[i] = _samples[i + half] * _window[i + half];
            _imaginary[i] = 0.0;
            _real[i + half] = _samples[i] * _window[i];
            _imaginary[i + half] = 0.0;
        }

        _fft.Forward(_real, _imaginary);

        var sum = 0.0;

        // Every bin, not just the first half. The spectrum of real input is
        // symmetric so this counts each one twice; the reference does the same
        // and every threshold downstream is scaled to it.
        for (var i = 0; i < _frame; i++)
        {
            var phase = Math.Atan2(_imaginary[i], _real[i]);
            var magnitude = Math.Sqrt((_real[i] * _real[i]) + (_imaginary[i] * _imaginary[i]));

            // Where the phase would be if this bin carried on turning at the
            // rate it has been. Deliberately not wrapped to +/-pi: the cosine
            // below is all that consumes it, and a cosine does not care.
            var deviation = phase - (2 * _lastPhase[i]) + _phaseBefore[i];

            if (magnitude - _lastMagnitude[i] > 0)
            {
                // The distance between where this bin is and where it was
                // predicted to be, on the complex plane — the cosine rule.
                sum += Math.Sqrt(
                    (magnitude * magnitude)
                    + (_lastMagnitude[i] * _lastMagnitude[i])
                    - (2 * magnitude * _lastMagnitude[i] * Math.Cos(deviation)));
            }

            _phaseBefore[i] = _lastPhase[i];
            _lastPhase[i] = phase;
            _lastMagnitude[i] = magnitude;
        }

        return sum;
    }
}
