using System.Diagnostics;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Ngu;

/// <summary>
/// The digits as pictures rather than type, one frame sequence per character.
/// </summary>
/// <remarks>
/// The clips are **transitions, not portraits**: clip <c>3</c> runs from a 3 to
/// a 4, and the last clip wraps round to a 0. So a clip is looked up by the digit
/// being *left*, not the one arriving — and the still image of any digit is the
/// first frame of its own clip, since that is where it starts.
///
/// Which clip is the last one is the skin's <see cref="Radix"/>: a decimal set
/// wraps at 9 and a hexadecimal set runs on to F, so the same 9 that ends one is
/// a middle digit in the other.
///
/// That only covers a digit incrementing by one, which is the overwhelmingly
/// common case in a counting display but not the only one: three significant
/// figures can jump 7 to 1 when the tier rolls. There is no art for those, so
/// they cut rather than animate, which at speed is invisible.
///
/// Assets live in <c>Assets/Digits</c>. A folder <c>3/</c> holding
/// <c>000.png</c>, <c>001.png</c> … is a clip; a bare <c>3.png</c> is a still,
/// and works as a one-frame clip. Above base ten the folders carry on into
/// <c>A/</c> to <c>F/</c>, which is only a naming convention — nothing here
/// cares what a digit is called.
///
/// The source art is neon on black, so the alpha channel comes from a luma key —
/// the glow fades to black, and therefore fades to transparent, keeping the halo
/// instead of stopping at a hard cutout. That conversion happens offline; by the
/// time anything gets here it already has real alpha.
/// </remarks>
/// <summary>One frame of a digit, and the distance field that belongs to it.</summary>
internal readonly record struct Cel(ImageSource? Picture, ImageSource? Field);

internal sealed class Film
{
    /// <summary>
    /// Bounds on how long a clip is allowed to take, whatever the digit's own
    /// flip rate suggests.
    /// </summary>
    /// <remarks>
    /// The units digit changes sixty times a second and the leading digit
    /// changes once in hours, so there is no single playback rate that works.
    /// Below <see cref="Fastest"/> the clip cannot be seen at all and is better
    /// truncated than smeared; above <see cref="Slowest"/> it stops reading as a
    /// change and becomes ambient drift.
    /// </remarks>
    private const double Fastest = 0.09;
    private const double Slowest = 1.10;

    /// <summary>
    /// Rate the idle loops play at, which is the rate they were authored at.
    /// </summary>
    private const double IdleFps = 24.0;

    private readonly Dictionary<char, IReadOnlyList<BitmapSource>> _clips = [];

    /// <summary>
    /// The distance fields beside <see cref="_clips"/>, frame for frame, when
    /// the art was baked with them. Absent for art not yet re-rendered, which
    /// simply gets no wavefront.
    /// </summary>
    private readonly Dictionary<char, IReadOnlyList<BitmapSource>> _clipFields = [];

    /// <summary>
    /// The digit at rest, looping, keyed by the digit itself rather than the one
    /// being left — unlike <see cref="_clips"/>, an idle clip is a portrait.
    /// </summary>
    private readonly Dictionary<char, IReadOnlyList<BitmapSource>> _idle = [];

    /// <summary>The distance fields beside <see cref="_idle"/>.</summary>
    private readonly Dictionary<char, IReadOnlyList<BitmapSource>> _idleFields = [];

    /// <summary>Did we find any art at all?</summary>
    public bool Any => _clips.Count > 0;

    /// <summary>
    /// The base this set was loaded for, which is the skin's.
    /// </summary>
    /// <remarks>
    /// Needed for one thing only, and it is not the loading — that is glob
    /// driven and would find whatever folders exist. It is <see cref="Frame"/>,
    /// which has to know what "the next digit" means: 9 to 0 is a step in
    /// decimal and a jump in hexadecimal, and F to 0 is the other way round.
    /// Get it wrong and the wrap cuts instead of animating.
    /// </remarks>
    public int Radix { get; private set; } = 10;

    /// <summary>An art set with nothing in it. Digits fall back to type.</summary>
    public static readonly Film None = new();

    /// <summary>How long the last load took. Diagnostics only.</summary>
    public TimeSpan LoadTime { get; private set; }

    /// <summary>
    /// Load the art set named by a skin, off the UI thread.
    /// </summary>
    /// <remarks>
    /// A set is 560 PNGs to decode, and doing that on the dispatcher freezes the
    /// widget mid-switch — the number stops ticking, which for this game is the
    /// most conspicuous possible way to stall.
    ///
    /// Decoding off-thread is only legal because every frame is frozen as it is
    /// created: a frozen <see cref="BitmapSource"/> is immutable and may be used
    /// from any thread, while an unfrozen one belongs to the thread that made it
    /// and would throw the moment the UI tried to draw it.
    ///
    /// There is no cache. The caller holds the one film it is showing, so the
    /// previous set becomes garbage the moment it is replaced — which is what
    /// keeps memory at one set no matter how many skins exist. Two are briefly
    /// resident while a switch is in flight, and that is the trade for not
    /// stalling.
    /// </remarks>
    public static Task<Film> LoadAsync(string? art, int radix)
    {
        if (string.IsNullOrEmpty(art))
        {
            return Task.FromResult(None);
        }

        return Task.Run(() =>
        {
            var started = Stopwatch.StartNew();
            var root = Path.Combine(AppContext.BaseDirectory, "Assets", "Digits", art);
            var film = Load(root, radix);
            film.LoadTime = started.Elapsed;
            return film;
        });
    }

    /// <summary>
    /// One small still of one digit — the first frame of its clip, which is
    /// where the digit sits at rest — decoded off the UI thread for previews.
    /// </summary>
    /// <remarks>
    /// Separate from <see cref="LoadAsync"/> on purpose: a set is 560 frames and
    /// the unlock picker wants one frame each from a dozen and a half sets, so
    /// loading whole films to throw 559/560ths away would cost seconds and tens
    /// of megabytes for a wall of thumbnails. <paramref name="decodeWidth"/>
    /// keeps the decode at thumbnail size rather than the art's full resolution.
    /// Null when the skin has no art for that digit — the caller falls back to
    /// type, exactly as the widget itself does.
    /// </remarks>
    public static Task<BitmapSource?> StillAsync(string? art, char digit, int decodeWidth)
    {
        if (string.IsNullOrEmpty(art))
        {
            return Task.FromResult<BitmapSource?>(null);
        }

        return Task.Run(() =>
        {
            try
            {
                var root = Path.Combine(AppContext.BaseDirectory, "Assets", "Digits", art);

                // Packed art first, same order as Sequence. One frame, not the
                // clip -- a preview should not pay for the other hundred and
                // fifty frames it is never going to show.
                var clip = Path.Combine(root, $"{digit}.mp4");
                if (File.Exists(clip) && Decode.FirstFrame(clip, decodeWidth) is { } still)
                {
                    return still;
                }

                var folder = Path.Combine(root, digit.ToString());
                var path = Directory.Exists(folder)
                    ? Directory.GetFiles(folder, "*.png").OrderBy(f => f).FirstOrDefault()
                    : null;
                path ??= File.Exists(Path.Combine(root, $"{digit}.png"))
                    ? Path.Combine(root, $"{digit}.png")
                    : null;

                if (path is null)
                {
                    return null;
                }

                var image = new BitmapImage();
                image.BeginInit();
                image.UriSource = new Uri(path);
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.DecodePixelWidth = decodeWidth;
                image.EndInit();
                image.Freeze();
                return (BitmapSource?)image;
            }
            catch
            {
                // A preview is not worth an exception. Type stands in.
                return null;
            }
        });
    }

    public static Film Load(string root, int radix = 10)
    {
        var film = new Film { Radix = radix };
        if (!Directory.Exists(root))
        {
            return film;
        }

        // Every clip decodes independently, so they decode at once. Measured
        // on the packed art this is the difference between a Hex switch of
        // ~800ms and ~190ms: one reader serialises the whole skin, a reader
        // per clip uses the machine. (A single concatenated file per skin was
        // measured too, and lost — ~2x slower than this, 0.7% smaller,
        // plus an index format nothing else needs.) The results land in
        // per-slot arrays and the dictionaries fill afterwards, on this
        // thread, because Dictionary is not writable from many.
        var clips = new (IReadOnlyList<BitmapSource>? Frames, IReadOnlyList<BitmapSource>? Fields)[radix];
        var idles = new (IReadOnlyList<BitmapSource>? Frames, IReadOnlyList<BitmapSource>? Fields)[radix];

        Parallel.For(0, radix, d =>
        {
            var c = Naming.Alphabet[d];
            clips[d] = Sequence(Path.Combine(root, c.ToString()), Path.Combine(root, $"{c}.png"));

            // Optional, and per digit: a set with only some idle clips loops
            // those and holds a still for the rest.
            idles[d] = Sequence(Path.Combine(root, "idle", c.ToString()), null);
        });

        for (var d = 0; d < radix; d++)
        {
            var c = Naming.Alphabet[d];
            if (clips[d].Frames is { } clip)
            {
                film._clips[c] = clip;
            }
            if (clips[d].Fields is { } clipField)
            {
                film._clipFields[c] = clipField;
            }
            if (idles[d].Frames is { } idle)
            {
                film._idle[c] = idle;
            }
            if (idles[d].Fields is { } idleField)
            {
                film._idleFields[c] = idleField;
            }
        }

        return film;
    }

    /// <summary>
    /// Decode a clip: a packed mp4, a folder of numbered frames, or a lone png
    /// as a one-frame clip. Null when there is none of the three.
    /// </summary>
    /// <remarks>
    /// The mp4 sits <i>beside</i> where the folder would be — <c>0.mp4</c>
    /// against <c>0/</c> — so one probe serves transitions and idles alike.
    /// It wins when both exist, because when both exist the folder is a
    /// leftover from before the art was packed. The PNG paths stay for
    /// graceful degradation, and because a hand-dropped folder of frames is
    /// still the easiest way to try art out.
    /// </remarks>
    private static (IReadOnlyList<BitmapSource>? Frames, IReadOnlyList<BitmapSource>? Fields)
        Sequence(string folder, string? still)
    {
        if (File.Exists(folder + ".mp4") && Decode.Clip(folder + ".mp4") is { } packed)
        {
            return (packed, Fields(packed));
        }

        var frames = Directory.Exists(folder)
            ? Directory.GetFiles(folder, "*.png").OrderBy(f => f).ToArray()
            : still is not null && File.Exists(still)
                ? [still]
                : [];

        if (frames.Length == 0)
        {
            return (null, null);
        }

        var loaded = new List<BitmapSource>(frames.Length);
        foreach (var path in frames)
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.UriSource = new Uri(path);
            // Decoded once, up front, and detached from the file. Without
            // this the frames are re-read from disk while the number ticks.
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.EndInit();
            image.Freeze();
            loaded.Add(image);
        }

        return (loaded, Fields(loaded));
    }

    /// <summary>
    /// The distance field for every frame of a clip.
    /// </summary>
    /// <remarks>
    /// <para>Computed rather than shipped. It was a third band in the packed
    /// mp4 first, baked at key time beside the colour and the alpha, and that
    /// cost nine percent on disk, half again the decode per frame, a marker
    /// file so the game knew how to divide a frame, and a re-render of every
    /// skin before any of it did anything — all to carry a pure function of the
    /// alpha that is already in the file.</para>
    ///
    /// <para>Measured at 0.465 ms a frame on the real art, so a skin's eleven
    /// hundred frames come to about half a second of work — and this runs
    /// inside the same per-clip parallel load as the decode, which puts it
    /// around fifty milliseconds of wall against a skin switch that already
    /// costs a hundred and ninety. Cheap enough that the format it replaces was
    /// never worth having.</para>
    /// </remarks>
    private static IReadOnlyList<BitmapSource> Fields(IReadOnlyList<BitmapSource> frames)
    {
        var fields = new List<BitmapSource>(frames.Count);
        byte[]? pixels = null;

        foreach (var frame in frames)
        {
            int w = frame.PixelWidth, h = frame.PixelHeight;
            var stride = w * 4;

            // One buffer for the whole clip: every frame of a clip is the same
            // size, and a fresh array per frame would be eleven hundred
            // allocations a skin for nothing.
            pixels ??= new byte[stride * h];
            if (pixels.Length < stride * h)
            {
                pixels = new byte[stride * h];
            }

            frame.CopyPixels(pixels, stride, 0);
            fields.Add(Contour.Of(pixels, w, h));
        }

        return fields;
    }

    /// <summary>
    /// The frame for a character that changed from <paramref name="from"/> to
    /// <paramref name="to"/> <paramref name="age"/> seconds ago, with the clip
    /// fitted to <paramref name="interval"/> — how long this position usually
    /// holds a digit before flipping again.
    /// </summary>
    /// <remarks>
    /// Fitting the clip to the interval is what keeps the animation legible
    /// across a number whose digits move at wildly different rates. It samples
    /// the *whole* clip rather than truncating it, so a digit flipping ten times
    /// a second still shows the entire arc, just coarsely — showing the first
    /// two frames over and over would read as a twitch rather than a change.
    ///
    /// Returns null when there is no art for the character — the decimal point,
    /// for one, which stays as type.
    /// </remarks>
    public ImageSource? Frame(char from, char to, double age, double interval) =>
        Cell(from, to, age, interval).Picture;

    /// <summary>
    /// The same choice as <see cref="Frame"/>, with the distance field that
    /// belongs to it.
    /// </summary>
    /// <remarks>
    /// One method picking both rather than two picking separately. The choice
    /// has four branches — mid-transition, idle loop, the still at the start,
    /// the last frame of a finished transition — and a second copy of that
    /// would only have to agree with this one forever. A field one frame out of
    /// step with its picture is a glow that does not fit its digit.
    /// </remarks>
    public Cel Cell(char from, char to, double age, double interval)
    {
        if (!_clips.TryGetValue(to, out var arriving))
        {
            return default;
        }

        // The clips only cover +1, and what counts as +1 is the base: 9 to 0
        // wraps in decimal and does not in hexadecimal, where 9 to A is the step
        // and F to 0 is the wrap. Anything else has no art, so it cuts.
        var left = Naming.Digit(from);
        var arrived = Naming.Digit(to);
        var stepped = left >= 0 && arrived >= 0 && (left + 1) % Radix == arrived;
        IReadOnlyList<BitmapSource>? clip = null;
        if (stepped && _clips.TryGetValue(from, out var found) && found.Count > 1)
        {
            clip = found;
        }

        var duration = clip is null ? 0 : Math.Clamp(interval, Fastest, Slowest);

        if (clip is not null && age < duration)
        {
            var index = (int)Math.Floor(age / duration * clip.Count);
            return Pick(clip, _clipFields, from, index);
        }

        // The change is over, so the digit is at rest. Loop its idle clip if it
        // has one — and most digits in a long number are at rest almost always,
        // since only the last few positions turn over at any speed.
        //
        // The loop is played straight rather than ping-ponged. The seam measures
        // about twice a normal frame-to-frame step, which is a hitch rather than
        // a cut, and reversing is worse for this art in particular: flame and
        // smoke running backwards read as broken in a way that a small hitch
        // does not.
        //
        // Nothing needs to stagger the digits. Each one's age is the time since
        // it last changed, so they fall out of phase by themselves.
        if (_idle.TryGetValue(to, out var idle) && idle.Count > 1)
        {
            // long, not int: age is seconds since this digit last changed, and a
            // leading digit on a widget left running holds for a very long time.
            var elapsed = (long)((age - duration) * IdleFps);
            return Pick(idle, _idleFields, to, (int)(elapsed % idle.Count));
        }

        // No idle art. Hold the still, which is where the digit starts.
        return clip is null
            ? Pick(arriving, _clipFields, to, 0)
            : Pick(clip, _clipFields, from, clip.Count - 1);
    }

    /// <summary>One frame and the field beside it, if there is one.</summary>
    private static Cel Pick(
        IReadOnlyList<BitmapSource> pictures,
        Dictionary<char, IReadOnlyList<BitmapSource>> fields,
        char key,
        int index)
    {
        var i = Math.Clamp(index, 0, pictures.Count - 1);

        // The field list is the same length as the picture list when it exists
        // at all, but it is indexed defensively: art half re-rendered would
        // otherwise be a crash rather than a missing glow.
        ImageSource? field = fields.TryGetValue(key, out var maps) && i < maps.Count
            ? maps[i]
            : null;

        return new Cel(pictures[i], field);
    }
}
