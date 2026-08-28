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
/// Assets live in <c>Assets/Digits</c>, or in <c>Assets/Packs/&lt;pack&gt;/Digits</c>
/// for a skin that arrived in a pack — see <see cref="Root"/>. A folder <c>3/</c> holding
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
    /// The digit at rest, looping, keyed by the digit itself rather than the one
    /// being left — unlike <see cref="_clips"/>, an idle clip is a portrait.
    /// </summary>
    private readonly Dictionary<char, IReadOnlyList<BitmapSource>> _idle = [];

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
    /// Where a skin's art sits: beside the game, or inside the pack it came in.
    /// </summary>
    /// <remarks>
    /// <para>The one place either answer is worked out, so the loader and the
    /// gallery's thumbnails cannot disagree about where a skin's pictures are —
    /// they used to hold the same <c>Path.Combine</c> twice, which is exactly
    /// the sort of duplication that survives until the day a second art tree
    /// exists.</para>
    ///
    /// <para>A pack has its own tree because it has its own depot: only the
    /// people who bought it download <c>Assets/Packs/&lt;pack&gt;</c>, and one
    /// folder that is either wholly present or wholly absent is a far simpler
    /// thing for the depot to describe than a list of set names mixed in among
    /// the base game's. For anyone without the pack this path simply does not
    /// exist, and a set that is not there degrades to type digit by digit —
    /// the same graceful failure a half-finished set already gets.</para>
    /// </remarks>
    private static string Root(string art, string? pack) =>
        string.IsNullOrEmpty(pack)
            ? Path.Combine(AppContext.BaseDirectory, "Assets", "Digits", art)
            : Path.Combine(AppContext.BaseDirectory, "Assets", "Packs", pack, "Digits", art);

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
    public static Task<Film> LoadAsync(Palette skin)
    {
        var art = skin.Art;
        var pack = skin.Pack;
        var radix = skin.Radix;

        if (string.IsNullOrEmpty(art))
        {
            return Task.FromResult(None);
        }

        return Task.Run(() =>
        {
            var started = Stopwatch.StartNew();
            var root = Root(art, pack);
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
    /// <para>Separate from <see cref="LoadAsync"/> on purpose: a set is 560
    /// frames and the unlock picker wants one frame each from a dozen and a
    /// half sets, so loading whole films to throw 559/560ths away would cost
    /// seconds and tens of megabytes for a wall of thumbnails. Null when the
    /// skin has no art for that digit — the caller falls back to type, exactly
    /// as the widget itself does.</para>
    ///
    /// <para><paramref name="decodeWidth"/> is a ceiling and zero means "as
    /// authored". It does not make the decode cheaper for packed art, whatever
    /// it may once have been meant to do: a clip decodes at the size it was
    /// built at, and those are already thumbnail-sized. It only still bites on
    /// the loose-PNG fallback, where it is a real decode-time downscale.</para>
    ///
    /// <para>Callers who want the same still twice want
    /// <see cref="Stills"/> rather than this — one decode here costs about
    /// 190ms and none of it is the picture.</para>
    /// </remarks>
    public static Task<BitmapSource?> StillAsync(Palette skin, char digit, int decodeWidth)
    {
        var art = skin.Art;
        var pack = skin.Pack;

        if (string.IsNullOrEmpty(art))
        {
            return Task.FromResult<BitmapSource?>(null);
        }

        return Task.Run(() =>
        {
            try
            {
                var root = Root(art, pack);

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
        var clips = new IReadOnlyList<BitmapSource>?[radix];
        var idles = new IReadOnlyList<BitmapSource>?[radix];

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
            if (clips[d] is { } clip)
            {
                film._clips[c] = clip;
            }
            if (idles[d] is { } idle)
            {
                film._idle[c] = idle;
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
    private static IReadOnlyList<BitmapSource>? Sequence(string folder, string? still)
    {
        if (File.Exists(folder + ".mp4") && Decode.Clip(folder + ".mp4") is { } packed)
        {
            return packed;
        }

        var frames = Directory.Exists(folder)
            ? Directory.GetFiles(folder, "*.png").OrderBy(f => f).ToArray()
            : still is not null && File.Exists(still)
                ? [still]
                : [];

        if (frames.Length == 0)
        {
            return null;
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

        return loaded;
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
    public ImageSource? Frame(char from, char to, double age, double interval)
    {
        if (!_clips.TryGetValue(to, out var arriving))
        {
            return null;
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
            return At(clip, index);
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
            return At(idle, (int)(elapsed % idle.Count));
        }

        // No idle art. Hold the still, which is where the digit starts.
        return clip is null
            ? At(arriving, 0)
            : At(clip, clip.Count - 1);
    }

    /// <summary>One frame of a clip, clamped rather than trusted.</summary>
    private static ImageSource At(IReadOnlyList<BitmapSource> pictures, int index) =>
        pictures[Math.Clamp(index, 0, pictures.Count - 1)];
}
