namespace Ngu;

/// <summary>
/// The beat, as something a visual can use: a count that ticks over, and an
/// envelope that swells on the beat and settles between them.
/// </summary>
/// <remarks>
/// <para>Everything to do with tracking is in <see cref="Beat"/>, which is a
/// faithful port and is left alone. This is the layer between it and the
/// screen: it pulls audio at the rate the tracker was tuned for, cuts it into
/// hops, and turns "a beat happened" — a single instant — into something that
/// has a shape over time, because an instant cannot be drawn.</para>
///
/// <para>Kept apart from <see cref="Scope"/> for the same reason the scope is
/// kept apart from <see cref="Listen"/>: the thing that decides what a beat
/// looks like should not be the thing that decides where a beat is.</para>
/// </remarks>
internal sealed class Pulse
{
    /// <summary>Samples per hop. What <see cref="Beat"/> was measured at.</summary>
    private const int Hop = 512;

    private const int Frame = 1024;

    /// <summary>
    /// Fraction of a beat period the swell takes to fall away.
    /// </summary>
    /// <remarks>
    /// A fraction rather than a fixed time, so the pulse breathes with the
    /// music instead of against it: at 90 bpm it has room to bloom, at 170 it
    /// gets out of the way before the next one lands. A third means it is
    /// mostly gone by the time the next beat arrives, which is what keeps a
    /// pulse from becoming a flicker.
    /// </remarks>
    private const double Fall = 0.34;

    /// <summary>Seconds the swell takes to reach full, rather than snapping.</summary>
    /// <remarks>
    /// This is the "gentle" in a gentle pulse. Zero would be a strobe; anything
    /// past about a tenth of a second and the swell arrives visibly after the
    /// sound and reads as lag rather than as rhythm.
    /// </remarks>
    private const double Rise = 0.055;

    private readonly Beat _beat = new(Hop, Frame);
    private readonly double[] _hop = new double[Hop];
    private readonly double[] _harvested = new double[8192];

    private int _filled;
    private double _target;

    /// <summary>Beats counted since the scope was switched on.</summary>
    public int Count { get; private set; }

    /// <summary>The swell, 0 between beats and 1 on one.</summary>
    public double Level { get; private set; }

    /// <summary>The tempo the tracker currently believes, in beats per minute.</summary>
    public double Tempo => _beat.Tempo;

    /// <summary>True on the frame a beat lands, for anything that wants the edge.</summary>
    public bool Struck { get; private set; }

    /// <summary>Take whatever has played since the last frame and find the beats in it.</summary>
    public void Advance(Listen ears, double dt)
    {
        Struck = false;

        var got = ears.Harvest(Beat.ReferenceRate, _harvested);

        for (var i = 0; i < got; i++)
        {
            _hop[_filled++] = _harvested[i];
            if (_filled < Hop)
            {
                continue;
            }

            _filled = 0;
            if (_beat.Feed(_hop))
            {
                Count++;
                Struck = true;
                _target = 1.0;
            }
        }

        // The swell is chased rather than set, which is what stops a beat from
        // arriving as a hard edge. The decay is what it chases when nothing has
        // happened, so a missed beat fades rather than freezing.
        var beatSeconds = Math.Max(0.2, 60.0 / Math.Max(1.0, _beat.Tempo));
        _target *= Math.Exp(-dt / (beatSeconds * Fall));

        Level += (_target - Level) * (1 - Math.Exp(-dt / Rise));

        if (Level < 0.001)
        {
            Level = 0;
        }
    }
}
