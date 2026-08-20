namespace Ngu;

/// <summary>
/// Where the beat is, and how fast it is going.
/// </summary>
/// <remarks>
/// <para>A port of <c>BTrack</c>, by Adam Stark, Matthew Davies and Mark
/// Plumbley — Copyright (C) 2008-2014 Queen Mary University of London, GNU
/// General Public License v3. This game is GPL-3.0 or later, so the port is a
/// derivative work under the same terms, which is exactly what that licence is
/// for. <c>https://github.com/adamstark/BTrack</c></para>
///
/// <para><b>What it does.</b> <see cref="Onset"/> says how much the sound
/// changed at each hop; this decides which of those changes are beats. It
/// keeps a running score of how well every recent instant explains a steady
/// pulse, picks a tempo from a comb filterbank run over the score's
/// autocorrelation, then projects the score forward to predict where the next
/// beat falls and counts down to it. Because the tempo comes from a hidden
/// Markov step over forty-one candidates rather than from the last two onsets,
/// it does not lose the beat to a fill, a rest, or a singer coming in late.</para>
///
/// <para><b>Causal</b> — it only ever looks backwards, which is what makes it
/// usable on a live stream. Offline trackers get to see the whole song and are
/// better for it; they are also useless here.</para>
///
/// <para>Checked hop-by-hop against the original C++ by the harness under
/// <c>tools/BeatCheck</c>. Not ported: <c>setTempo</c> and <c>fixTempo</c>, which pin the
/// tracker to a tempo you already know. Nothing here knows the tempo in
/// advance, so they would be untested code.</para>
/// </remarks>
internal sealed class Beat
{
    /// <summary>
    /// The rate every constant below was tuned at.
    /// </summary>
    /// <remarks>
    /// The reference implementation hard-codes 44100 throughout, including in
    /// places the actual hop size never reaches, so a device running at 48000
    /// is tracked with tempi scaled by 48000/44100. Rather than "fix" that and
    /// diverge from the reference, the caller resamples to this rate — see
    /// <c>Pulse</c>. Named so it is obvious the number is a contract and not a
    /// guess.
    /// </remarks>
    public const double ReferenceRate = 44100.0;

    /// <summary>Candidate tempi the Markov step chooses between.</summary>
    private const int Tempi = 41;

    /// <summary>The longest beat period the comb filterbank considers, in hops.</summary>
    private const int Lags = 128;

    /// <summary>Length the onset history is resampled to before tempo analysis.</summary>
    private const int Resampled = 512;

    /// <summary>Transform length for the autocorrelation. Twice the above, to zero pad.</summary>
    private const int AcfLength = 1024;

    /// <summary>How sharply the tracker insists the beat stay where it expects.</summary>
    private const double Tightness = 5;

    /// <summary>How much of the score is momentum and how much is new evidence.</summary>
    private const double Alpha = 0.9;

    /// <summary>Spread of the Rayleigh prior over beat periods.</summary>
    private const double Rayleigh = 43;

    /// <summary>
    /// Spread of the tempo transition matrix — <b>five</b>, not 5.125.
    /// </summary>
    /// <remarks>
    /// The reference writes <c>m_sig = 41 / 8</c> into a double, and in C++
    /// that is integer division, so it is 5. Almost certainly not what was
    /// meant. It is reproduced exactly, because the whole value of a port is
    /// that it behaves like the thing it was ported from — and a tracker
    /// tested at 5 is not a tracker tested at 5.125.
    /// </remarks>
    private const double TransitionSpread = 5.0;

    /// <summary>
    /// A fixed-length history that can be added to at the end forever.
    /// </summary>
    /// <remarks>
    /// Index zero is the <i>oldest</i> sample, not the newest, which is what
    /// lets the windows below be written as plain forward ranges.
    /// </remarks>
    private sealed class Ring(int size)
    {
        private readonly double[] _values = new double[size];
        private int _write;

        public double this[int i]
        {
            get => _values[(i + _write) % _values.Length];
            set => _values[(i + _write) % _values.Length] = value;
        }

        public void Add(double value)
        {
            _values[_write] = value;
            _write = (_write + 1) % _values.Length;
        }
    }

    private readonly int _hop;
    private readonly int _history;
    private readonly Onset _onset;
    private readonly Fft _acfFft;

    private readonly Ring _onsetHistory;
    private readonly Ring _score;

    private readonly double[] _resampled = new double[Resampled];
    private readonly double[] _acf = new double[Resampled];
    private readonly double[] _rayleighWeighting = new double[Lags];
    private readonly double[] _comb = new double[Lags];
    private readonly double[] _observation = new double[Tempi];
    private readonly double[] _delta = new double[Tempi];
    private readonly double[] _lastDelta = new double[Tempi];
    private readonly double[,] _transition = new double[Tempi, Tempi];

    private readonly double[] _acfReal = new double[AcfLength];
    private readonly double[] _acfImaginary = new double[AcfLength];

    // Scratch, sized once at the worst case. These are rebuilt every hop and
    // allocating them there would be a few hundred throwaway arrays a second.
    private readonly double[] _weighting;
    private readonly double[] _future;
    private readonly double[] _expectation;

    private double _beatPeriod;
    private int _untilPrediction = 10;
    private int _untilBeat = -1;

    /// <summary>Whether a beat falls in the hop just fed.</summary>
    public bool Due { get; private set; }

    /// <summary>The current tempo estimate, in beats per minute.</summary>
    public double Tempo { get; private set; } = 120.0;

    /// <summary>How much the sound changed at the last hop.</summary>
    public double Change { get; private set; }

    /// <summary>Hops until the next beat is expected, or negative if overdue.</summary>
    public int Until => _untilBeat;

    /// <summary>
    /// How well the sound is currently keeping the pulse it is believed to have.
    /// </summary>
    /// <remarks>
    /// The cumulative score at the newest hop. It rises through a strong,
    /// regular passage and sags through a vague one, which makes it the honest
    /// answer to "how sure are we" — worth more to a visualiser than a
    /// confidence figure invented after the fact.
    /// </remarks>
    public double Score => _score[_history - 1];

    /// <summary>The beat period in hops, as currently believed.</summary>
    public double Period => _beatPeriod;

    public Beat(int hop = 512, int frame = 1024)
    {
        _hop = hop;
        _onset = new Onset(hop, frame);
        _acfFft = new Fft(AcfLength);

        for (var n = 0; n < Lags; n++)
        {
            _rayleighWeighting[n] =
                (n / (Rayleigh * Rayleigh)) * Math.Exp(-(double)n * n / (2 * Rayleigh * Rayleigh));
        }

        Array.Fill(_lastDelta, 1.0);

        for (var i = 0; i < Tempi; i++)
        {
            for (var j = 0; j < Tempi; j++)
            {
                double x = j + 1;
                double mu = i + 1;
                _transition[i, j] =
                    1 / (TransitionSpread * Math.Sqrt(2 * Math.PI))
                    * Math.Exp(-((x - mu) * (x - mu)) / (2 * TransitionSpread * TransitionSpread));
            }
        }

        _history = Resampled * Resampled / hop;
        _beatPeriod = Round(60 / (hop / ReferenceRate * 120.0));

        _onsetHistory = new Ring(_history);
        _score = new Ring(_history);

        // Seed the history with a pulse at the starting tempo, so the tracker
        // begins with an opinion rather than with silence to autocorrelate.
        var period = (int)Round(_beatPeriod);
        for (var i = 0; i < _history; i++)
        {
            if (i % period == 0)
            {
                _onsetHistory[i] = 1;
            }
        }

        // The widest the past window can be, at the slowest tempo the
        // filterbank will report, plus room for the forward projection.
        _weighting = new double[(2 * Lags) + 2];
        _expectation = new double[(2 * Lags) + 2];
        _future = new double[_history + (2 * Lags) + 2];
    }

    /// <summary>Feed exactly one hop of audio, at <see cref="ReferenceRate"/>.</summary>
    /// <returns>True if a beat falls in this hop.</returns>
    public bool Feed(ReadOnlySpan<double> audio)
    {
        Change = _onset.Next(audio);
        return Feed(Change);
    }

    /// <summary>Feed one onset value directly. For the test harness.</summary>
    public bool Feed(double change)
    {
        // Never zero, never negative: the score is multiplicative and a zero
        // would put a hole in it that nothing later could climb out of.
        var sample = Math.Abs(change) + 0.0001;

        _untilPrediction--;
        _untilBeat--;
        Due = false;

        _onsetHistory.Add(sample);
        UpdateScore(sample);

        // Halfway between beats is the moment with the most evidence and the
        // least commitment, so that is where the next beat gets predicted.
        if (_untilPrediction == 0)
        {
            PredictBeat();
        }

        if (_untilBeat == 0)
        {
            Due = true;
            Resample();
            CalculateTempo();
        }

        return Due;
    }

    /// <summary>
    /// Extend the score with how well this hop continues the pulse.
    /// </summary>
    private void UpdateScore(double sample)
    {
        var windowStart = _history - (int)Round(2 * _beatPeriod);
        var windowEnd = _history - (int)Round(_beatPeriod / 2);
        var windowSize = windowEnd - windowStart + 1;

        LogGaussian(_weighting, windowSize, _beatPeriod);

        _score.Add(BestScore(_score, _weighting, windowStart, windowEnd, sample, Alpha));
    }

    /// <summary>
    /// Run the score forward into the future to find where the next beat lands.
    /// </summary>
    private void PredictBeat()
    {
        var windowSize = (int)_beatPeriod;

        for (var i = 0; i < _history; i++)
        {
            _future[i] = _score[i];
        }

        // A bump centred half a beat ahead: the prediction is being made at
        // the midpoint, so that is where the next beat most likely is.
        var v = 1.0;
        for (var i = 0; i < windowSize; i++)
        {
            var offset = v - (_beatPeriod / 2);
            _expectation[i] = Math.Exp(-(offset * offset) / (2 * (_beatPeriod / 2) * (_beatPeriod / 2)));
            v++;
        }

        var startIndex = _history - (int)Round(2 * _beatPeriod);
        var endIndex = _history - (int)Round(_beatPeriod / 2);
        var pastWindowSize = endIndex - startIndex + 1;

        LogGaussian(_weighting, pastWindowSize, _beatPeriod);

        // Continue the score past the present with no new evidence at all —
        // pure momentum — which is what makes this a prediction rather than a
        // reading.
        for (var i = _history; i < _history + windowSize; i++)
        {
            _future[i] = BestScore(_future, _weighting, startIndex, endIndex, 0.0, 1.0);
            startIndex++;
            endIndex++;
        }

        var best = 0.0;
        var n = 0;
        for (var i = _history; i < _history + windowSize; i++)
        {
            var weighted = _future[i] * _expectation[n];
            if (weighted > best)
            {
                best = weighted;
                _untilBeat = n;
            }
            n++;
        }

        _untilPrediction = _untilBeat + (int)Round(_beatPeriod / 2);
    }

    /// <summary>
    /// Put the onset history into the fixed length the tempo analysis expects.
    /// </summary>
    /// <remarks>
    /// <para>At the hop size this game uses the history is already 512 long and
    /// this is a copy.</para>
    ///
    /// <para>The reference runs a best-quality sinc resampler here <i>even when
    /// the ratio is one</i>, which is not a copy — measured, it moves an
    /// impulse by up to 0.07 of full scale. That looks like an oversight rather
    /// than intent, and reproducing it would mean carrying a resampling library
    /// to slightly blur a curve. The harness confirms beat positions are
    /// unchanged by the difference.</para>
    /// </remarks>
    private void Resample()
    {
        if (_history == Resampled)
        {
            for (var i = 0; i < Resampled; i++)
            {
                _resampled[i] = _onsetHistory[i];
            }
            return;
        }

        // Other hop sizes: linear interpolation, which the game never asks for.
        var ratio = (double)(_history - 1) / (Resampled - 1);
        for (var i = 0; i < Resampled; i++)
        {
            var at = i * ratio;
            var left = (int)at;
            var right = Math.Min(left + 1, _history - 1);
            var t = at - left;
            _resampled[i] = (_onsetHistory[left] * (1 - t)) + (_onsetHistory[right] * t);
        }
    }

    /// <summary>
    /// Choose a tempo: autocorrelate the onset history, comb filter it, and
    /// take one Markov step over the forty-one candidates.
    /// </summary>
    private void CalculateTempo()
    {
        const double LagFactor = 60.0 * ReferenceRate / Resampled;

        AdaptiveThreshold(_resampled, Resampled);
        BalancedAcf(_resampled);
        CombFilterBank();
        AdaptiveThreshold(_comb, Lags);

        // Each candidate tempo gets the filterbank's answer at its own period
        // plus the answer at half that period, so a tempo is supported by its
        // own beat and by the one at double time.
        for (var i = 0; i < Tempi; i++)
        {
            var first = (int)Round(LagFactor / ((2 * i) + 80));
            var second = (int)Round(LagFactor / ((4 * i) + 160));
            _observation[i] = _comb[first - 1] + _comb[second - 1];
        }

        // Viterbi, one step: the best way to arrive at each tempo from any
        // tempo, times the evidence for it. This is the part that keeps the
        // tracker from jumping an octave every time a bar goes quiet.
        for (var j = 0; j < Tempi; j++)
        {
            var best = -1.0;
            for (var i = 0; i < Tempi; i++)
            {
                var value = _lastDelta[i] * _transition[i, j];
                if (value > best)
                {
                    best = value;
                }
            }
            _delta[j] = best * _observation[j];
        }

        Normalise(_delta);

        var bestIndex = -1.0;
        var bestValue = -1.0;
        for (var j = 0; j < Tempi; j++)
        {
            if (_delta[j] > bestValue)
            {
                bestValue = _delta[j];
                bestIndex = j;
            }
            _lastDelta[j] = _delta[j];
        }

        _beatPeriod = Round(60.0 * ReferenceRate / (((2 * bestIndex) + 80) * _hop));

        if (_beatPeriod > 0)
        {
            Tempo = 60.0 / (_hop / ReferenceRate * _beatPeriod);
        }
    }

    /// <summary>
    /// Subtract a moving average from a curve and clip it at zero, so what is
    /// left is peaks rather than level.
    /// </summary>
    private static void AdaptiveThreshold(double[] x, int n)
    {
        const int Post = 7;
        const int Pre = 8;

        var threshold = new double[n];
        var t = Math.Min(n, Post);

        for (var i = 0; i <= t; i++)
        {
            threshold[i] = Mean(x, 1, Math.Min(i + Pre, n));
        }

        for (var i = t + 1; i < n - Post; i++)
        {
            threshold[i] = Mean(x, i - Pre, i + Post);
        }

        for (var i = n - Post; i < n; i++)
        {
            threshold[i] = Mean(x, Math.Max(i - Post, 1), n);
        }

        for (var i = 0; i < n; i++)
        {
            x[i] = Math.Max(0, x[i] - threshold[i]);
        }
    }

    /// <summary>
    /// The autocorrelation, by way of the transform, biased back towards long
    /// lags — short lags always correlate better and would win every time.
    /// </summary>
    private void BalancedAcf(double[] onsets)
    {
        for (var i = 0; i < AcfLength; i++)
        {
            _acfReal[i] = i < Resampled ? onsets[i] : 0.0;
            _acfImaginary[i] = 0.0;
        }

        _acfFft.Forward(_acfReal, _acfImaginary);

        // Power spectrum: a signal times its own conjugate. Back through the
        // transform, that is the autocorrelation.
        for (var i = 0; i < AcfLength; i++)
        {
            _acfReal[i] = (_acfReal[i] * _acfReal[i]) + (_acfImaginary[i] * _acfImaginary[i]);
            _acfImaginary[i] = 0.0;
        }

        _acfFft.Inverse(_acfReal, _acfImaginary);

        var lag = (double)Resampled;
        for (var i = 0; i < Resampled; i++)
        {
            var size = Math.Sqrt((_acfReal[i] * _acfReal[i]) + (_acfImaginary[i] * _acfImaginary[i]));

            // The division by the transform length is not needed for anything
            // and is kept because the reference keeps it: every threshold
            // downstream was tuned against a curve this small.
            _acf[i] = size / lag / AcfLength;
            lag -= 1.0;
        }
    }

    /// <summary>
    /// Score every beat period by how well a train of clicks at that spacing
    /// lines up with the autocorrelation.
    /// </summary>
    private void CombFilterBank()
    {
        Array.Clear(_comb);
        const int Elements = 4;

        for (var i = 2; i <= Lags - 1; i++)
        {
            for (var a = 1; a <= Elements; a++)
            {
                for (var b = 1 - a; b <= a - 1; b++)
                {
                    _comb[i - 1] += _acf[(a * i) + b - 1] * _rayleighWeighting[i - 1] / ((2 * a) - 1);
                }
            }
        }
    }

    /// <summary>
    /// A weighting over the recent past that peaks exactly one beat period ago.
    /// </summary>
    private static void LogGaussian(double[] into, int count, double beatPeriod)
    {
        var v = -2.0 * beatPeriod;
        for (var i = 0; i < count; i++)
        {
            var a = Tightness * Math.Log(-v / beatPeriod);
            into[i] = Math.Exp(-a * a / 2.0);
            v++;
        }
    }

    private static double BestScore(
        Ring source, double[] weighting, int start, int end, double sample, double alpha)
    {
        var best = 0.0;
        var n = 0;
        for (var i = start; i <= end; i++)
        {
            var weighted = source[i] * weighting[n];
            if (weighted > best)
            {
                best = weighted;
            }
            n++;
        }

        return ((1.0 - alpha) * sample) + (alpha * best);
    }

    private static double BestScore(
        double[] source, double[] weighting, int start, int end, double sample, double alpha)
    {
        var best = 0.0;
        var n = 0;
        for (var i = start; i <= end; i++)
        {
            var weighted = source[i] * weighting[n];
            if (weighted > best)
            {
                best = weighted;
            }
            n++;
        }

        return ((1.0 - alpha) * sample) + (alpha * best);
    }

    private static double Mean(double[] values, int start, int end)
    {
        var length = end - start;
        if (length <= 0)
        {
            return 0;
        }

        var sum = 0.0;
        for (var i = start; i < end; i++)
        {
            sum += values[i];
        }

        return sum / length;
    }

    private static void Normalise(double[] values)
    {
        var sum = 0.0;
        foreach (var value in values)
        {
            sum += value;
        }

        if (sum > 0)
        {
            for (var i = 0; i < values.Length; i++)
            {
                values[i] /= sum;
            }
        }
    }

    /// <summary>
    /// Round half away from zero, which is what C's <c>round</c> does.
    /// </summary>
    /// <remarks>
    /// <see cref="Math.Round(double)"/> on its own rounds halves to even, so
    /// 42.5 would become 42 here and 43 in the reference. Beat periods land on
    /// halves often enough for that to matter.
    /// </remarks>
    private static double Round(double value) => Math.Round(value, MidpointRounding.AwayFromZero);
}
