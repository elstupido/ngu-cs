using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Ngu;

/// <summary>
/// Whatever the machine is playing, as a window of samples ready to be drawn.
/// </summary>
/// <remarks>
/// <para>WASAPI loopback: the interface a recorder uses, pointed at a render
/// endpoint instead of a capture one, so what arrives is the mix Windows is
/// sending to the speakers — every application at once, and nothing from the
/// microphone. No virtual cable, no "Stereo Mix", no driver.</para>
///
/// <para>Through NAudio rather than hand-rolled COM, unlike the rest of the
/// interop here. <see cref="Acrylic"/> is one undocumented call and forty
/// lines; a capture client is <c>IMMDeviceEnumerator</c>, <c>IAudioClient</c>,
/// <c>IAudioCaptureClient</c>, mix-format negotiation and an event-driven
/// buffer loop — several hundred lines that already exist, are MIT, and have
/// been shipped by everyone.</para>
///
/// <para>Nothing in here is allowed to take the widget down with it. No audio
/// endpoint at all, a driver that will not give up its mix format, an endpoint
/// unplugged mid-frame: each of those ends as a flat line and a retry two
/// seconds later, never as an exception the game has to survive.</para>
/// </remarks>
internal sealed class Listen : IDisposable
{
    /// <summary>How much audio the drawn window covers, in seconds.</summary>
    /// <remarks>
    /// Forty milliseconds is a couple of cycles of a bass note and a couple of
    /// hundred of a cymbal — the zoom at which music reads as a waveform. Much
    /// wider and every frame is a solid block of ink; much narrower and there
    /// is nothing on screen but a slow bend.
    /// </remarks>
    private const double WindowSeconds = 0.040;

    /// <summary>
    /// Samples kept. A power of two, so the ring wraps with a mask rather than
    /// a division. A third of a second at 48 kHz, which is far more than the
    /// window needs and cheap enough not to think about.
    /// </summary>
    private const int Capacity = 1 << 15;
    private const int Mask = Capacity - 1;

    /// <summary>
    /// Milliseconds without a buffer before the line is called flat.
    /// </summary>
    /// <remarks>
    /// A loopback client is fed nothing at all while its endpoint is idle —
    /// not silence, nothing — so the newest samples in the ring stay whatever
    /// was playing when the music stopped. Without this the line would freeze
    /// mid-wiggle and sit there looking broken. Well clear of the ten-millisecond
    /// buffers a busy endpoint delivers.
    /// </remarks>
    private const long QuietMs = 120;

    /// <summary>Seconds between endpoint checks. See <see cref="Watch"/>.</summary>
    private const double CheckEvery = 2.0;

    /// <summary>
    /// The quietest peak the display will still stretch to full height, as a
    /// fraction of full scale.
    /// </summary>
    /// <remarks>
    /// This is the whole of the automatic gain: below it the line is drawn
    /// small, above it the line is drawn full. Without a floor the gain would
    /// divide by whatever noise is left between tracks and paint it as a
    /// waveform. About -28 dBFS, which is quiet music rather than silence.
    /// </remarks>
    private const double Floor = 0.04;

    /// <summary>How much of the half-height a full-scale peak reaches.</summary>
    /// <remarks>
    /// All of it. Nine tenths was tried first, on the reasoning that a trace
    /// touching the edge looks clipped, and it read as timid instead: the gain
    /// divides by a peak held over a second or so, so a typical frame is
    /// already below the top before any margin is taken off, and taking one
    /// off as well left the loud passages sitting two thirds of the way up.
    /// The clearance the scope keeps at the edges is the margin.
    /// </remarks>
    private const double Fill = 1.0;

    /// <summary>Seconds for the gain to relax after the music gets quieter.</summary>
    /// <remarks>
    /// Attack is instant — a snare must be full height on the frame it lands —
    /// and the release is slow, or the gain would pump the whole picture back
    /// up between beats and the line would breathe rather than play.
    /// </remarks>
    private const double Release = 1.2;

    private readonly float[] _ring = new float[Capacity];
    private readonly Lock _gate = new();

    /// <summary>Samples written since the capture opened. Only ever grows.</summary>
    private long _written;

    /// <summary><see cref="Environment.TickCount64"/> at the last buffer.</summary>
    private long _arrived;

    private WasapiLoopbackCapture? _capture;
    private string? _endpoint;

    /// <summary>Set when the capture stops on its own. See <see cref="Watch"/>.</summary>
    private bool _stopped;

    private int _channels;
    private int _stride;
    private bool _float;

    /// <summary>Samples in the drawn window, off the endpoint's sample rate.</summary>
    private int _window;

    private float[] _scratch = [];
    private double _peak;
    private double _sinceCheck = CheckEvery;

    /// <summary>The endpoint's sample rate, or zero when nothing is open.</summary>
    private double _rate;

    /// <summary>
    /// Where <see cref="Harvest"/> has read up to, as a fractional position in
    /// the same absolute count <see cref="_written"/> uses.
    /// </summary>
    /// <remarks>
    /// Fractional because the beat tracker wants a rate the endpoint probably
    /// is not running at, so this advances by a non-integer step. Keeping the
    /// position rather than a leftover buffer is what makes the conversion
    /// seamless across calls — no click at the join, no drift.
    /// </remarks>
    private double _readAt;

    /// <summary>The smoothed peak the gain is derived from, 0 to 1.</summary>
    public double Level => _peak;

    /// <summary>Whether audio is actually arriving.</summary>
    public bool Hearing => _capture is not null && !Quiet;

    private bool Quiet => Environment.TickCount64 - Volatile.Read(ref _arrived) > QuietMs;

    /// <summary>
    /// Fill <paramref name="into"/> with the newest samples, exactly as they
    /// came off the endpoint.
    /// </summary>
    /// <remarks>
    /// <para>A third reader on the same ring, and the plainest of them. Trace
    /// hunts a zero crossing and applies a gain envelope, because it is drawing
    /// an oscilloscope and both of those are what stop the picture sliding
    /// about. Harvest keeps a cursor and resamples, because the beat tracker is
    /// integrating over time and cannot miss any. This one wants neither: it
    /// hands the newest window to a visualiser that does its own windowing,
    /// its own FFT and its own gain, and every kindness done to the samples
    /// here would be something it has to undo.</para>
    ///
    /// <para>Untouched also means unscaled. Quiet music should look quiet.</para>
    /// </remarks>
    /// <returns>How many samples were written, 0 if there is nothing playing.</returns>
    public int Newest(Span<float> into)
    {
        if (into.Length == 0 || _capture is null || Quiet)
        {
            return 0;
        }

        lock (_gate)
        {
            var want = (int)Math.Min(into.Length, Math.Min(_written, Capacity));
            if (want <= 0)
            {
                return 0;
            }

            var from = _written - want;
            for (var i = 0; i < want; i++)
            {
                into[i] = _ring[(int)((from + i) & Mask)];
            }

            return want;
        }
    }

    /// <summary>
    /// Fill <paramref name="into"/> with the newest window of audio, scaled to
    /// -1..1 and aligned so the picture holds still.
    /// </summary>
    /// <param name="dt">Seconds since the last call, for the gain envelope.</param>
    /// <returns>False when there is nothing playing, and the span is flat.</returns>
    public bool Trace(Span<float> into, double dt)
    {
        if (into.Length == 0)
        {
            return false;
        }

        // The gain relaxes whether or not a buffer arrived, so a track ending
        // does not leave the next quiet one blown up to full height.
        _peak = Math.Max(0, _peak - _peak * Math.Min(1, dt / Release));

        var window = _window;
        if (_capture is null || window <= 0 || Quiet)
        {
            into.Clear();
            return false;
        }

        // Twice the window: one to draw, and one before it to hunt the trigger
        // in. See below.
        var need = window * 2;
        if (_scratch.Length < need)
        {
            _scratch = new float[need];
        }

        lock (_gate)
        {
            if (_written < need)
            {
                into.Clear();
                return false;
            }

            var from = _written - need;
            for (var i = 0; i < need; i++)
            {
                _scratch[i] = _ring[(int)((from + i) & Mask)];
            }
        }

        // The trigger, and the difference between an oscilloscope and a
        // seizure. Consecutive frames overlap almost entirely, so drawing "the
        // last 40 ms" every time slides the whole waveform sideways by whatever
        // the frame interval did not divide evenly into its period. Starting at
        // a rising zero crossing instead gives every frame the same reference
        // point, and anything periodic — which is most of music — stands still.
        var offset = 0;
        for (var i = 1; i < window; i++)
        {
            if (_scratch[i - 1] <= 0 && _scratch[i] > 0)
            {
                offset = i;
                break;
            }
        }

        var peak = 0.0;
        for (var i = offset; i < offset + window; i++)
        {
            peak = Math.Max(peak, Math.Abs(_scratch[i]));
        }
        _peak = Math.Max(_peak, peak);

        var gain = (float)(Fill / Math.Max(_peak, Floor));

        // More samples than points, always — 1920 into a few hundred. Taking
        // every nth would alias the highs into whatever pattern the ratio
        // happens to make, and averaging would cancel them out entirely and
        // draw a cymbal as a dead worm. The largest sample in each bucket keeps
        // its sign and its size, which is what a scope with more signal than
        // phosphor has always shown.
        var points = into.Length;
        for (var p = 0; p < points; p++)
        {
            var from = offset + (int)((long)p * window / points);
            var to = offset + (int)((long)(p + 1) * window / points);
            if (to <= from)
            {
                to = from + 1;
            }

            var best = 0f;
            for (var i = from; i < to; i++)
            {
                if (Math.Abs(_scratch[i]) > Math.Abs(best))
                {
                    best = _scratch[i];
                }
            }

            into[p] = Math.Clamp(best * gain, -1f, 1f);
        }

        return peak > 0;
    }

    /// <summary>
    /// Keep the capture alive. Must be called once a frame while listening.
    /// </summary>
    /// <remarks>
    /// Split out of <see cref="Trace"/>, which used to run the watchdog on its
    /// way past. That was fine while drawing a waveform was the only reason to
    /// listen; the skin pulse listens without drawing one, and a capture whose
    /// watchdog only runs when somebody asks for a picture never opens at all.
    /// </remarks>
    public void Poll(double dt) => Watch(dt);

    /// <summary>
    /// Take everything that has arrived since the last call, resampled to
    /// <paramref name="rate"/>, and return how many samples that came to.
    /// </summary>
    /// <remarks>
    /// <para>A second, independent reader on the same ring. <see cref="Trace"/>
    /// wants the newest window and does not care what it skipped; the beat
    /// tracker wants <b>every</b> sample in order, because it is integrating a
    /// score over time and a gap is a lie about the music. Hence a cursor
    /// rather than a look at the end of the buffer.</para>
    ///
    /// <para>Linear interpolation for the rate change, which is well below
    /// what an audiophile would accept and far above what this needs: the
    /// consumer reduces 512 samples to a single number describing how much the
    /// spectrum moved. The alternative was carrying a resampling library to
    /// feed an onset detector.</para>
    /// </remarks>
    public int Harvest(double rate, Span<double> into)
    {
        if (_capture is null || _rate <= 0 || rate <= 0 || into.Length == 0)
        {
            return 0;
        }

        var step = _rate / rate;
        var taken = 0;

        lock (_gate)
        {
            // Fallen behind further than the ring holds — a hitch, or the
            // scope was off for a while. Skip to the recent past rather than
            // reading samples that have already been overwritten.
            if (_written - _readAt > Capacity - 2)
            {
                _readAt = _written - (Capacity / 2);
            }

            while (taken < into.Length)
            {
                var index = (long)Math.Floor(_readAt);
                if (index + 1 >= _written)
                {
                    break;
                }

                var fraction = _readAt - index;
                var a = _ring[(int)(index & Mask)];
                var b = _ring[(int)((index + 1) & Mask)];

                into[taken++] = (a * (1 - fraction)) + (b * fraction);
                _readAt += step;
            }
        }

        return taken;
    }

    /// <summary>
    /// Keep a capture open on whatever the default endpoint currently is.
    /// </summary>
    /// <remarks>
    /// Polled rather than subscribed. <c>IMMNotificationClient</c> would say the
    /// same thing sooner, at the cost of a COM callback object and its
    /// threading rules; two seconds late to notice that headphones were plugged
    /// in is not a defect anyone will report, and this also covers a capture
    /// that died for a reason nobody sent a notification about.
    /// </remarks>
    private void Watch(double dt)
    {
        _sinceCheck += dt;
        if (_sinceCheck < CheckEvery)
        {
            return;
        }
        _sinceCheck = 0;

        if (_capture is null || _stopped)
        {
            Close();
            Open();
            return;
        }

        try
        {
            using var endpoints = new MMDeviceEnumerator();
            using var device = endpoints.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            if (device.ID != _endpoint)
            {
                Close();
                Open();
            }
        }
        catch
        {
            // The endpoint went away between frames. Drop what we have; the
            // next check opens whatever has taken its place, if anything has.
            Close();
        }
    }

    private void Open()
    {
        try
        {
            using var endpoints = new MMDeviceEnumerator();
            var device = endpoints.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);

            var capture = new WasapiLoopbackCapture(device);
            var format = capture.WaveFormat;

            // Shared mode hands over the endpoint's mix format and will not
            // convert, so this is a read of what the driver decided rather than
            // a request. In practice that is always 32-bit float; 16-bit turns
            // up on the odd virtual device, and anything else is rare enough to
            // be worth declining rather than guessing at.
            var bits = format.BitsPerSample;
            var isFloat = format.Encoding == WaveFormatEncoding.IeeeFloat
                || (format.Encoding == WaveFormatEncoding.Extensible && bits == 32);

            if (format.Channels < 1 || (!isFloat && bits != 16))
            {
                capture.Dispose();
                return;
            }

            _float = isFloat;
            _channels = format.Channels;
            _stride = bits / 8 * format.Channels;
            _window = Math.Clamp((int)(format.SampleRate * WindowSeconds), 64, Capacity / 4);

            lock (_gate)
            {
                _written = 0;
                _readAt = 0;
            }

            _rate = format.SampleRate;

            _stopped = false;
            _arrived = Environment.TickCount64;
            _endpoint = device.ID;
            _capture = capture;

            capture.DataAvailable += OnData;

            // Compared against the live field rather than trusted on its own:
            // a stop raised by a capture that has already been replaced must
            // not send the watchdog after the one that replaced it. Raised on
            // the dispatcher, which is also where the field is written, so the
            // comparison needs nothing more than being on the same thread.
            capture.RecordingStopped += (sender, _) =>
            {
                if (ReferenceEquals(sender, _capture))
                {
                    _stopped = true;
                }
            };

            capture.StartRecording();
        }
        catch
        {
            // No endpoint, no permission, a driver that refused: all the same
            // answer. The line stays flat and the watchdog tries again.
            Close();
        }
    }

    private void Close()
    {
        var capture = _capture;
        _capture = null;
        _endpoint = null;
        _stopped = false;
        _window = 0;
        _rate = 0;

        if (capture is null)
        {
            return;
        }

        try
        {
            // Disposing stops the capture and joins its thread, so nothing is
            // still writing into the ring by the time this returns.
            capture.Dispose();
        }
        catch
        {
            // Shutting down a device that is already gone. Nothing to do about
            // it and nothing that depends on it.
        }
    }

    /// <summary>
    /// A buffer, on the capture thread. Mixed to mono and written to the ring.
    /// </summary>
    /// <remarks>
    /// Mono because the widget draws one line. Averaging the channels rather
    /// than taking the left one keeps a hard-panned instrument from vanishing,
    /// and costs an add per channel.
    /// </remarks>
    private void OnData(object? sender, WaveInEventArgs e)
    {
        var stride = _stride;
        if (stride <= 0)
        {
            return;
        }

        var frames = e.BytesRecorded / stride;
        if (frames <= 0)
        {
            return;
        }

        var channels = _channels;
        var bytes = e.Buffer.AsSpan(0, frames * stride);
        var scale = 1.0f / channels;

        lock (_gate)
        {
            if (_float)
            {
                var samples = MemoryMarshal.Cast<byte, float>(bytes);
                for (var f = 0; f < frames; f++)
                {
                    var sum = 0f;
                    for (var c = 0; c < channels; c++)
                    {
                        sum += samples[f * channels + c];
                    }
                    _ring[(int)(_written++ & Mask)] = sum * scale;
                }
            }
            else
            {
                var samples = MemoryMarshal.Cast<byte, short>(bytes);
                for (var f = 0; f < frames; f++)
                {
                    var sum = 0f;
                    for (var c = 0; c < channels; c++)
                    {
                        sum += samples[f * channels + c] / 32768f;
                    }
                    _ring[(int)(_written++ & Mask)] = sum * scale;
                }
            }
        }

        Volatile.Write(ref _arrived, Environment.TickCount64);
    }

    public void Dispose() => Close();
}
