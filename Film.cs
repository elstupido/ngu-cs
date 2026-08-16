using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Ngu;

/// <summary>
/// The digits as pictures rather than type, one frame sequence per character.
/// </summary>
/// <remarks>
/// The clips are **transitions, not portraits**: clip <c>3</c> runs from a 3 to
/// a 4, and clip <c>9</c> wraps round to a 0. So a clip is looked up by the digit
/// being *left*, not the one arriving — and the still image of any digit is the
/// first frame of its own clip, since that is where it starts.
///
/// That only covers a digit incrementing by one, which is the overwhelmingly
/// common case in a counting display but not the only one: three significant
/// figures can jump 7 to 1 when the tier rolls. There is no art for those, so
/// they cut rather than animate, which at speed is invisible.
///
/// Assets live in <c>Assets/Digits</c>. A folder <c>3/</c> holding
/// <c>000.png</c>, <c>001.png</c> … is a clip; a bare <c>3.png</c> is a still,
/// and works as a one-frame clip.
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

    private readonly Dictionary<char, IReadOnlyList<BitmapSource>> _clips = [];

    /// <summary>Did we find any art at all?</summary>
    public bool Any => _clips.Count > 0;

    /// <summary>An art set with nothing in it. Digits fall back to type.</summary>
    public static readonly Film None = new();

    private static string? _residentName;
    private static Film _resident = None;

    /// <summary>
    /// The art set named by a skin. Exactly one is ever held in memory.
    /// </summary>
    /// <remarks>
    /// A set is 560 decoded frames, which is on the order of 80MB — so caching
    /// every set that has been looked at means memory grows with the number of
    /// skins that exist, forever, whether or not they are being used. With more
    /// sets on the way that is the wrong shape entirely.
    ///
    /// So the cache holds one. Asking for a different set drops the last one,
    /// and the cost is paid at the moment of switching rather than carried for
    /// the life of the process. Total footprint is one set regardless of how
    /// many skins ship.
    ///
    /// The other lever, if a single set is still too much, is the resolution the
    /// frames were stored at — <c>tools\import-digit.ps1 -Height</c>. Memory is
    /// the square of it.
    /// </remarks>
    public static Film For(string? art)
    {
        if (string.IsNullOrEmpty(art))
        {
            // Dropped here too. A skin drawn as type has no reason to keep the
            // previous skin's pictures alive.
            _residentName = null;
            _resident = None;
            return None;
        }

        if (_residentName == art)
        {
            return _resident;
        }

        // Released before the next is read, so the two are never both resident.
        _residentName = null;
        _resident = None;

        var film = Load(Path.Combine(AppContext.BaseDirectory, "Assets", "Digits", art));
        _residentName = art;
        _resident = film;
        return film;
    }

    public static Film Load(string root)
    {
        var film = new Film();
        if (!Directory.Exists(root))
        {
            return film;
        }

        for (var c = '0'; c <= '9'; c++)
        {
            // A folder of numbered frames is a clip; a lone png is a still.
            var folder = Path.Combine(root, c.ToString());
            var frames = Directory.Exists(folder)
                ? Directory.GetFiles(folder, "*.png").OrderBy(f => f).ToArray()
                : File.Exists(Path.Combine(root, $"{c}.png"))
                    ? [Path.Combine(root, $"{c}.png")]
                    : [];

            if (frames.Length == 0)
            {
                continue;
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

            film._clips[c] = loaded;
        }

        return film;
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

        // The clips only cover +1. Anything else has no art, so it cuts — and
        // the still for a digit is the first frame of its own clip.
        var stepped = char.IsDigit(from) && (from - '0' + 1) % 10 == to - '0';
        if (!stepped || !_clips.TryGetValue(from, out var clip) || clip.Count == 1)
        {
            return arriving[0];
        }

        var duration = Math.Clamp(interval, Fastest, Slowest);
        var progress = Math.Clamp(age / duration, 0, 1);

        // Plays once and holds on the last frame rather than looping: a digit
        // sitting unchanged for an hour should be still, not twitching. The last
        // frame already shows `to`, which is why it can be held.
        var index = (int)Math.Floor(progress * clip.Count);
        return clip[Math.Min(index, clip.Count - 1)];
    }
}
