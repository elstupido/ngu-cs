using System.Globalization;
using System.IO;

namespace Ngu;

/// <summary>
/// The feel of the beat surge, as numbers that can be changed while it runs.
/// </summary>
/// <remarks>
/// <para>How hard a beat hits, how fast the wavefront travels, how thick it is:
/// none of that can be decided by reasoning about it. It has to be watched
/// against real music, changed, and watched again — and a constant in a source
/// file makes that loop a rebuild, a relaunch, and finding the track again.</para>
///
/// <para>So the numbers live in a text file the widget re-reads while it is
/// running. Save the file, and the next frame is drawn with the new values.
/// Nothing here is settled until somebody says it is, at which point the
/// chosen numbers become the defaults below and the file goes back to being
/// optional.</para>
///
/// <para>The file is written out with its defaults the first time the surge
/// runs, so there is always something to edit and nobody has to know the key
/// names in advance. A missing file, a bad number, a line of nonsense: all of
/// them fall back to the default rather than failing, because a tuning file is
/// a scratchpad and a scratchpad that can crash the widget is useless.</para>
/// </remarks>
internal sealed class Tuning
{
    /// <summary>How hard a beat hits, scaling the whole swell.</summary>
    public double Hit { get; private set; } = 1.0;

    /// <summary>Seconds for the swell to reach full. The gentleness.</summary>
    public double Rise { get; private set; } = 0.055;

    /// <summary>Fraction of a beat period the swell takes to fall away.</summary>
    public double Fall { get; private set; } = 0.34;

    /// <summary>
    /// <summary>How much of a wave survives each simulation step.</summary>
    /// <remarks>
    /// The single most important number in the water. Near one the pond is
    /// almost lossless and every front outlives the next beat, so the surface
    /// becomes interference with no waves visible in it at all.
    /// </remarks>
    public double Damping { get; private set; } = 0.955;

    /// <summary>How much of a wave the boundary gives back.</summary>
    /// <remarks>
    /// Zero is an open edge that swallows what reaches it; one is a hard wall
    /// that sends it back to cross everything behind it. Open, because a
    /// reflected front is the other half of why the water turns to mush.
    /// </remarks>
    public double Edge { get; private set; }

    /// <summary>How hard the ripple's crest reads as a line.</summary>
    /// <remarks>
    /// The pond replaced a threshold swept through the distance field, and this
    /// replaced the width of that threshold. A swept level had one ring, always
    /// the same shape and always the same speed; a wave has as many as the music
    /// puts in the water, and they cross.
    /// </remarks>
    public double Crest { get; private set; } = 1.0;

    /// <summary>How hard the trail behind the ripple shows.</summary>
    /// <remarks>
    /// MilkDrop's feedback pass, which is where the depth in every visualiser
    /// descended from it actually comes from. Zero is a bare ripple with no
    /// memory; high is smeared soup.
    /// </remarks>
    public double Trail { get; private set; } = 0.5;

    /// <summary>How far the trail drifts outward each frame, as a fraction.</summary>
    /// <remarks>
    /// MilkDrop's warp. Small: a hundredth is a slow crawl outward that reads as
    /// the glow breathing, a tenth throws it off the glyph in a few frames.
    /// </remarks>
    public double Warp { get; private set; } = 0.010;

    /// <summary>How much bigger the digits get on the beat.</summary>
    /// <remarks>
    /// <para>Not a percentage: it multiplies the swell envelope, and that
    /// envelope does not reach one. It is chased rather than set, and it is
    /// already scaled by <see cref="Hit"/>, so at a hit of 0.4 it peaks near a
    /// quarter. Half of this number is roughly the size change actually seen.</para>
    ///
    /// <para>That caught me out once and is worth the paragraph: the first
    /// value here was 0.06, reasoning that every digit swells at once so it
    /// should be far smaller than the 0.42 a single digit pops by when it
    /// changes. But 0.42 multiplies an envelope that really does reach one, and
    /// 0.06 multiplied one that peaks near a quarter -- about a percent and a
    /// half of size, which is nothing at all.</para>
    /// </remarks>
    public double Swell { get; private set; } = 0.45;

    /// <summary>How much the digit's own colour lifts on the beat.</summary>
    /// <remarks>
    /// High, and it is what carries the beat. Watched against music, a hard
    /// flash of the neon itself with a thin ring leaving it beats a soft glow
    /// in every direction — the digit is the thing the eye is already on.
    /// </remarks>
    public double Core { get; private set; } = 0.85;

    /// <summary>How far the tight rim reaches past the art's edge, in pixels.</summary>
    public double Reach { get; private set; } = 4.0;

    /// <summary>
    /// Seconds between self-triggered stones, for looking at the water without
    /// playing anything. Zero is off, which is how it ships.
    /// </summary>
    public double Test { get; private set; }

    /// <summary>Degrees round the colour wheel per beat.</summary>
    public double Turn { get; private set; } = 10.0;

    /// <summary>Where the file lives.</summary>
    /// <remarks>
    /// <c>NGU_TUNE</c> points it elsewhere, the same escape hatch
    /// <see cref="Saves"/> has and for the same reason: a tuning session should
    /// not have to write into the player's profile.
    /// </remarks>
    public static string Path { get; } =
        Environment.GetEnvironmentVariable("NGU_TUNE") is { Length: > 0 } elsewhere
            ? elsewhere
            : System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "ngu",
                "surge.tune");

    /// <summary>Seconds between checks for an edit.</summary>
    /// <remarks>
    /// Twice a second. Fast enough that saving the file feels immediate, slow
    /// enough that the widget is not stat-ing a file sixty times a second for
    /// the whole time the surge is on.
    /// </remarks>
    private const double CheckEvery = 0.5;

    private double _sinceCheck = CheckEvery;
    private DateTime _stamp;

    /// <summary>Re-read the file if it has been touched since the last look.</summary>
    public void Watch(double dt)
    {
        _sinceCheck += dt;
        if (_sinceCheck < CheckEvery)
        {
            return;
        }
        _sinceCheck = 0;

        try
        {
            if (!File.Exists(Path))
            {
                Write();
                return;
            }

            var stamp = File.GetLastWriteTimeUtc(Path);
            if (stamp == _stamp)
            {
                return;
            }
            _stamp = stamp;

            Read();
        }
        catch
        {
            // Being edited as we read it, locked, gone. Keep the last good
            // values and look again in half a second.
        }
    }

    private void Read()
    {
        foreach (var line in File.ReadAllLines(Path))
        {
            var text = line.Trim();
            if (text.Length == 0 || text[0] == '#')
            {
                continue;
            }

            var split = text.IndexOf('=');
            if (split <= 0)
            {
                continue;
            }

            var key = text[..split].Trim();
            if (!double.TryParse(
                    text[(split + 1)..].Trim(),
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out var value))
            {
                continue;
            }

            switch (key.ToLowerInvariant())
            {
                case "hit": Hit = value; break;
                case "rise": Rise = Math.Max(0.001, value); break;
                case "fall": Fall = Math.Max(0.01, value); break;
                case "damping": Damping = Math.Clamp(value, 0.5, 0.9999); break;
                case "edge": Edge = Math.Clamp(value, 0, 1); break;
                case "crest": Crest = value; break;
                case "trail": Trail = value; break;
                case "warp": Warp = Math.Clamp(value, 0, 0.5); break;
                case "core": Core = value; break;
                case "swell": Swell = value; break;
                case "reach": Reach = Math.Max(0, value); break;
                case "turn": Turn = value; break;
                case "test": Test = Math.Max(0, value); break;
            }
        }
    }

    private void Write()
    {
        var folder = System.IO.Path.GetDirectoryName(Path);
        if (!string.IsNullOrEmpty(folder))
        {
            Directory.CreateDirectory(folder);
        }

        File.WriteAllText(Path, $"""
            # ngu -- how the beat surge feels.
            #
            # Edit and save while the widget is running; it re-reads this twice
            # a second and the next frame uses the new numbers. Delete the file
            # to get these defaults back.

            # How hard a beat hits. 0 is off, 1 is as written, higher overdrives.
            hit = {Hit.ToString(CultureInfo.InvariantCulture)}

            # Seconds for the swell to arrive. Small is a strobe, large is a lag.
            rise = {Rise.ToString(CultureInfo.InvariantCulture)}

            # Fraction of a beat for the swell to fall away.
            fall = {Fall.ToString(CultureInfo.InvariantCulture)}

            # How much of a wave survives each step. The most important
            # number here: 0.99 and up is nearly lossless, so fronts outlive the
            # next beat and the water turns to interference. 0.92 is a short
            # ripple that dies near the digit.
            damping = {Damping.ToString(CultureInfo.InvariantCulture)}

            # How much a wave bounces off the edge of the widget. 0 swallows it,
            # 1 is a hard wall that sends it back through everything behind it.
            edge = {Edge.ToString(CultureInfo.InvariantCulture)}

            # How hard the ripple's crest reads as a line.
            crest = {Crest.ToString(CultureInfo.InvariantCulture)}

            # How hard the trail behind it shows. This is the feedback pass:
            # 0 is a bare ripple with no memory, high is smeared soup.
            trail = {Trail.ToString(CultureInfo.InvariantCulture)}

            # How far the trail drifts outward per frame, as a fraction of the
            # pond. 0.01 crawls; 0.1 throws it off the glyph in a few frames.
            warp = {Warp.ToString(CultureInfo.InvariantCulture)}

            # How much bigger the digits get on the beat. It multiplies the
            # swell envelope, which peaks well under 1 and is already scaled by
            # hit -- so roughly half this number is the size change you see.
            swell = {Swell.ToString(CultureInfo.InvariantCulture)}

            # How much the digit's own colour lifts on the beat.
            core = {Core.ToString(CultureInfo.InvariantCulture)}

            # How far the tight rim reaches past the art's edge, in pixels.
            # This one is capped by the shader's eight taps -- past about 6 it
            # straddles thin strokes and breaks up.
            reach = {Reach.ToString(CultureInfo.InvariantCulture)}

            # Seconds between self-triggered stones, for looking at the water
            # with nothing playing. 0 is off.
            test = {Test.ToString(CultureInfo.InvariantCulture)}

            # Degrees round the colour wheel per beat. 0 holds the skin's accent.
            turn = {Turn.ToString(CultureInfo.InvariantCulture)}

            """);

        _stamp = File.GetLastWriteTimeUtc(Path);
    }
}
