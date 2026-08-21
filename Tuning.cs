using System.Globalization;
using System.IO;

namespace Ngu;

/// <summary>
/// The feel of the beat surge, as numbers that can be changed while it runs.
/// </summary>
/// <remarks>
/// <para>How hard a beat hits, how fast the swell arrives, how tight the line
/// round a digit reads: none of that can be decided by reasoning about it. It
/// has to be watched against real music, changed, and watched again — and a
/// constant in a source file makes that loop a rebuild, a relaunch, and finding
/// the track again.</para>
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
///
/// <para><b>What is not here any more.</b> Ten knobs used to sit in this file
/// steering a pond simulated on the CPU — its damping, its wave speed, the
/// width of the pen that drew its contours. The visualiser is MilkDrop now and
/// brings its own hundred presets, so the water and every number that shaped it
/// are gone. What is left is the one thing the widget still does on the beat by
/// itself: flare its own digits.</para>
/// </remarks>
internal sealed class Tuning
{
    /// <summary>
    /// Bumped whenever a key here changes meaning or disappears, so a file
    /// written against an older set is replaced rather than half-read.
    /// </summary>
    /// <remarks>
    /// Renaming a key is enough to make a stale value harmless — the old name
    /// simply falls through the switch — but it is not enough to make the file
    /// <i>useful</i>, because the new keys are still missing from it and there
    /// is nothing on screen to say so. This rewrites it instead, keeping every
    /// value the old file still had a say over.
    /// </remarks>
    private const int Format = 3;

    /// <summary>How hard a beat hits, scaling the whole swell.</summary>
    public double Hit { get; private set; } = 1.0;

    /// <summary>Seconds for the swell to reach full. The gentleness.</summary>
    public double Rise { get; private set; } = 0.055;

    /// <summary>Fraction of a beat period the swell takes to fall away.</summary>
    public double Fall { get; private set; } = 0.34;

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
    /// 0.06 multiplied one that peaks near a quarter — about a percent and a
    /// half of size, which is nothing at all.</para>
    /// </remarks>
    public double Swell { get; private set; } = 0.45;

    /// <summary>How much the digit's own colour lifts on the beat.</summary>
    /// <remarks>
    /// High, and it is what carries the beat. Watched against music, a hard
    /// flash of the neon itself with a thin line round it beats a soft glow in
    /// every direction — the digit is the thing the eye is already on.
    /// </remarks>
    public double Core { get; private set; } = 0.85;

    /// <summary>Half the digit outline's width, in pixels.</summary>
    public double Stroke { get; private set; } = 1.2;

    /// <summary>How far apart the digit's edge is measured, in pixels.</summary>
    /// <remarks>
    /// The ruler, not the pen. The outline round a digit is found by asking how
    /// fast the art's alpha is changing, and this is the distance over which
    /// that is measured: short reads the edge exactly and picks up whatever
    /// noise the key left behind, long steadies the line and rounds its corners.
    /// <see cref="Stroke"/> is the width.
    /// </remarks>
    public double Reach { get; private set; } = 1.5;

    /// <summary>
    /// Where in the art's fade from ink to nothing the digit's edge is taken to
    /// be.
    /// </summary>
    /// <remarks>
    /// Half way, so the line straddles the edge the way a pen would. Lower walks
    /// it out into the keyed halo, higher tucks it inside the ink.
    /// </remarks>
    public double Level { get; private set; } = 0.5;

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

            if (!Read())
            {
                Write();
            }
        }
        catch
        {
            // Being edited as we read it, locked, gone. Keep the last good
            // values and look again in half a second.
        }
    }

    /// <summary>Take the file's values, and say whether it knew this key set.</summary>
    private bool Read()
    {
        var current = false;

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
                case "format": current = (int)value == Format; break;
                case "hit": Hit = value; break;
                case "rise": Rise = Math.Max(0.001, value); break;
                case "fall": Fall = Math.Max(0.01, value); break;
                case "swell": Swell = value; break;
                case "core": Core = value; break;
                case "stroke": Stroke = Math.Max(0, value); break;
                case "reach": Reach = Math.Max(0.1, value); break;
                case "level": Level = Math.Clamp(value, 0.02, 0.98); break;
                case "turn": Turn = value; break;
            }
        }

        return current;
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
            #
            # This is the DIGITS on the beat. What is behind them is MilkDrop,
            # which brings its own presets -- right-click the number to choose
            # one -- and takes nothing from here.

            # Which key set this file was written for. Change it and the file is
            # replaced with a current one.
            format = {Format}

            # How hard a beat hits. 0 is off, 1 is as written, higher overdrives.
            hit = {Hit.ToString(CultureInfo.InvariantCulture)}

            # Seconds for the swell to arrive. Small is a strobe, large is a lag.
            rise = {Rise.ToString(CultureInfo.InvariantCulture)}

            # Fraction of a beat for the swell to fall away.
            fall = {Fall.ToString(CultureInfo.InvariantCulture)}

            # How much bigger the digits get on the beat. It multiplies the
            # swell envelope, which peaks well under 1 and is already scaled by
            # hit -- so roughly half this number is the size change you see.
            swell = {Swell.ToString(CultureInfo.InvariantCulture)}

            # How much the digit's own colour lifts on the beat.
            core = {Core.ToString(CultureInfo.InvariantCulture)}

            # Half the width of the line drawn round each digit, in pixels.
            stroke = {Stroke.ToString(CultureInfo.InvariantCulture)}

            # How far apart that digit's edge is measured, in pixels. The ruler,
            # not the pen: short is exact and picks up key noise, long steadies
            # the line and rounds its corners.
            reach = {Reach.ToString(CultureInfo.InvariantCulture)}

            # Where in the art's fade from ink to nothing the digit's edge is
            # taken to be. 0.5 straddles it; lower walks the line out into the
            # halo, higher tucks it inside the ink.
            level = {Level.ToString(CultureInfo.InvariantCulture)}

            # Degrees round the colour wheel per beat. 0 holds the skin's accent.
            turn = {Turn.ToString(CultureInfo.InvariantCulture)}

            """);

        _stamp = File.GetLastWriteTimeUtc(Path);
    }
}
