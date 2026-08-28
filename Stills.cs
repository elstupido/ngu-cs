using System.Collections.Concurrent;
using System.Diagnostics;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Ngu;

/// <summary>
/// One thumbnail per skin, decoded once and kept for the run.
/// </summary>
/// <remarks>
/// <para>Separate from <see cref="Film"/> on purpose. A <see cref="Film"/> is
/// the one set the widget is showing and holds no cache by design — the
/// previous set becomes garbage the moment it is replaced, which is what keeps
/// memory at one set however many skins exist. That doctrine is about whole
/// films of five hundred frames. A gallery thumbnail is a single frame, there
/// are fifty-odd of them, and they are asked for over and over; they want the
/// opposite rule.</para>
///
/// <para><b>Why this exists at all.</b> Decoding one still costs about 190ms,
/// measured, and almost none of that is the picture: it is Media Foundation
/// building a source reader, an H.264 decoder and a video processor from
/// scratch for the file — see <see cref="Decode"/>. Nothing about that is
/// one-time, so opening the gallery twice used to pay it twice. Fifty-nine
/// decodes at once is 240ms on a thirty-two core machine and about three
/// seconds on a four core one, which is the case this is really for.</para>
///
/// <para><b>Where the path knowledge lives.</b> Not here. <c>Film.Root</c>
/// stays the single owner of where a skin's art is, and this calls
/// <see cref="Film.StillAsync"/> as its decode primitive, so the probe order
/// is written down once.</para>
///
/// <para><b>Memory.</b> A packed clip's picture is at most 140x140, so a still
/// is at most 76 KiB and its drained twin another 76. All fifty-nine of both
/// is under 9 MiB, and it never evicts because the roster is bounded by
/// <see cref="Palette.All"/>. For scale, the old uncached picker allocated
/// about 10 MiB of upscaled thumbnails on every single open and threw them
/// away on close.</para>
/// </remarks>
internal static class Stills
{
    /// <summary>A skin's thumbnail, in colour and drained of it.</summary>
    /// <remarks>
    /// Both are computed on the decode thread. Draining is a per-pixel loop,
    /// and doing it as each tile's await resumes would put fifty-nine of them
    /// on the dispatcher — on a warm open, where the whole point is that
    /// nothing happens on the dispatcher at all.
    /// </remarks>
    public sealed record Still(BitmapSource Colour, BitmapSource Drained);

    /// <summary>
    /// One entry per art folder, holding the <i>task</i> rather than the
    /// result.
    /// </summary>
    /// <remarks>
    /// Storing the task is what makes the prewarm and a picker asking for the
    /// same skin share one decode instead of racing to do it twice. A caller
    /// that gives up simply stops awaiting; the decode finishes and fills the
    /// cache regardless, which is what a background prewarm wants.
    /// </remarks>
    private static readonly ConcurrentDictionary<string, Task<Still?>> Cache = new();

    /// <summary>
    /// How many stills the prewarm decodes at once.
    /// </summary>
    /// <remarks>
    /// <para>Deliberately gentle, and deliberately <i>only</i> on the prewarm.
    /// This is background work whose whole job is to be finished before anybody
    /// asks, so it can afford to take its time and leave the machine to the
    /// game.</para>
    ///
    /// <para>The foreground path — a gallery open that misses — is not
    /// throttled, because measurement says it must not be. The decodes
    /// parallelise cleanly, so on a thirty-two core machine all fifty-nine run
    /// at once and land in 240ms; capping that at four would turn it into three
    /// seconds. A throttle there would be fixing a small machine's problem by
    /// giving it to every machine.</para>
    /// </remarks>
    private static readonly SemaphoreSlim Gate =
        new(Math.Clamp(Environment.ProcessorCount / 4, 2, 6));

    /// <summary>Callers who want the machine to themselves for a moment.</summary>
    private static int _held;

    // Instrumentation, in the shape Film.LoadTime already set: written
    // always, read by whoever has attached a debugger to ask why the
    // gallery is slow on a machine that is not this one.
    public static int Decodes;
    public static int Hits;
    public static int Misses;
    private static long _decodeTicks;

    public static TimeSpan DecodeTime => TimeSpan.FromTicks(Interlocked.Read(ref _decodeTicks));

    /// <summary>
    /// Which digit this skin's thumbnail shows — its own position in
    /// <see cref="Palette.All"/>, counted in its own base.
    /// </summary>
    /// <remarks>
    /// <para>A property of the skin, not of where it happens to sit in whatever
    /// the gallery is showing. That distinction is the whole reason the cache
    /// works: a skin reached through <c>All</c> and the same skin reached
    /// through its shelf are one cache entry, so changing rail row repaints
    /// from memory instead of decoding again.</para>
    ///
    /// <para>The cost is that a shelf shows a scatter of digits where the old
    /// single wall showed a run. The run survives where it ever read as one,
    /// which is the full roster.</para>
    /// </remarks>
    public static char Digit(Palette skin) => Numbering.Value.TryGetValue(skin.Name, out var d)
        ? d
        : Naming.Alphabet[0];

    private static readonly Lazy<Dictionary<string, char>> Numbering = new(() =>
    {
        var map = new Dictionary<string, char>(Palette.All.Count);
        for (var i = 0; i < Palette.All.Count; i++)
        {
            var skin = Palette.All[i];
            map[skin.Name] = Naming.Alphabet[i % skin.Radix];
        }
        return map;
    });

    /// <summary>
    /// The still if it is already decoded — no await, no lock, no allocation.
    /// </summary>
    /// <remarks>
    /// The reason a warm gallery has no flicker. A tile peeks here as it is
    /// built and paints immediately on a hit; only a miss starts an async fill,
    /// and only a miss shows the type fallback in the meantime.
    /// </remarks>
    public static Still? Cached(Palette skin)
    {
        if (string.IsNullOrEmpty(skin.Art))
        {
            return null;
        }

        if (Cache.TryGetValue(Key(skin), out var task) && task.IsCompletedSuccessfully)
        {
            Interlocked.Increment(ref Hits);
            return task.Result;
        }

        Interlocked.Increment(ref Misses);
        return null;
    }

    /// <summary>The still, decoding it if this is the first ask.</summary>
    /// <remarks>
    /// <paramref name="token"/> cancels <i>this caller's interest</i> and never
    /// the decode, which is shared. Cancelling returns null rather than
    /// throwing, because every caller is a fire-and-forget fill and an
    /// exception escaping one would take the process with it.
    /// </remarks>
    public static async Task<Still?> GetAsync(Palette skin, CancellationToken token)
    {
        if (string.IsNullOrEmpty(skin.Art))
        {
            return null;
        }

        try
        {
            return await Cache
                .GetOrAdd(Key(skin), _ => DecodeAsync(skin))
                .WaitAsync(token)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }

    /// <summary>
    /// Fill the cache quietly, so the first gallery open is not the first
    /// decode.
    /// </summary>
    /// <remarks>
    /// Walks <see cref="Palette.All"/> in order, which is menu order, which is
    /// the order the gallery's rows are in — so the rows a player is likely to
    /// land on are warm first. Idempotent: a skin already decoded or already
    /// being decoded is one dictionary lookup.
    /// </remarks>
    public static async Task PrewarmAsync(IReadOnlyList<Palette> skins, CancellationToken token)
    {
        foreach (var skin in skins)
        {
            if (token.IsCancellationRequested)
            {
                return;
            }

            if (string.IsNullOrEmpty(skin.Art) || Cache.ContainsKey(Key(skin)))
            {
                continue;
            }

            // Somebody wants the machine — a skin switch, or a gallery filling
            // in front of the player. Neither takes long, and being late with
            // work nobody has asked for yet costs nothing.
            while (Volatile.Read(ref _held) > 0)
            {
                try
                {
                    await Task.Delay(120, token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }

            try
            {
                await Gate.WaitAsync(token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            try
            {
                await GetAsync(skin, token).ConfigureAwait(false);
            }
            finally
            {
                Gate.Release();
            }
        }
    }

    /// <summary>
    /// Ask the prewarm to stand aside until this is disposed.
    /// </summary>
    /// <remarks>
    /// Taken around the two things a player is actually waiting on: loading the
    /// film of a skin they just put on, and filling a gallery that opened
    /// before the prewarm got to it.
    /// </remarks>
    public static IDisposable Hold() => new Holder();

    private sealed class Holder : IDisposable
    {
        private int _done;

        public Holder() => Interlocked.Increment(ref _held);

        public void Dispose()
        {
            // Disposed twice by a stray using is not a reason to let the
            // prewarm think it is still being held off forever.
            if (Interlocked.Exchange(ref _done, 1) == 0)
            {
                Interlocked.Decrement(ref _held);
            }
        }
    }

    /// <summary>
    /// The same picture with the colour taken out of it, alpha untouched.
    /// </summary>
    /// <remarks>
    /// <para>Done by hand rather than with a format conversion.
    /// <see cref="FormatConvertedBitmap"/> to a grey pixel format throws the
    /// alpha channel away, and these are cut-out digits — losing alpha would put
    /// a grey box round every locked skin, which is worse than not draining them
    /// at all.</para>
    ///
    /// <para>Runs once per skin, on the decode thread, on a picture about a
    /// hundred and forty pixels square. It is nowhere near any path the number
    /// takes.</para>
    /// </remarks>
    public static BitmapSource Drain(BitmapSource source)
    {
        // Straight alpha, not premultiplied: the arithmetic below is the same
        // either way, but writing the result back as Bgra32 when it arrived
        // premultiplied would apply the alpha a second time.
        var straight = source.Format == PixelFormats.Bgra32
            ? source
            : new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);

        var width = straight.PixelWidth;
        var height = straight.PixelHeight;
        var stride = width * 4;
        var pixels = new byte[stride * height];
        straight.CopyPixels(pixels, stride, 0);

        for (var i = 0; i < pixels.Length; i += 4)
        {
            // Rec. 601 luma, in integers. A flat average of the channels would
            // leave the greens too dark and the blues too light, and half this
            // library is green.
            var grey = (byte)((pixels[i + 2] * 77 + pixels[i + 1] * 150 + pixels[i] * 29) >> 8);
            pixels[i] = grey;
            pixels[i + 1] = grey;
            pixels[i + 2] = grey;
        }

        var drained = BitmapSource.Create(
            width, height, straight.DpiX, straight.DpiY,
            PixelFormats.Bgra32, null, pixels, stride);
        drained.Freeze();
        return drained;
    }

    // ------------------------------------------------------------------------

    /// <summary>
    /// What identifies a skin's art: the tree it is in and the folder it is.
    /// </summary>
    /// <remarks>
    /// Exactly what <c>Film.Root</c> consumes, and unique — every
    /// <see cref="Palette.Art"/> in the game is its own folder name. Skins with
    /// no art never reach here; they have nothing to cache and are answered
    /// null at the door.
    /// </remarks>
    private static string Key(Palette skin) => $"{skin.Pack}|{skin.Art}";

    private static Task<Still?> DecodeAsync(Palette skin)
    {
        var digit = Digit(skin);

        return Task.Run(async () =>
        {
            var started = Stopwatch.StartNew();

            // Native size. The packed clips are already thumbnail-sized -- a
            // hundred to a hundred and forty across -- so asking for anything
            // larger was upscaling them, which cost time and gave a softer
            // picture than the tile's own Stretch would.
            var colour = await Film.StillAsync(skin, digit, 0).ConfigureAwait(false);

            Interlocked.Increment(ref Decodes);
            Interlocked.Add(ref _decodeTicks, started.Elapsed.Ticks);

            // A missing set is cached as a miss and never retried. That is the
            // right answer for art that is not installed, which is most of why
            // it happens; the cost of being wrong is type instead of a picture
            // until the next launch.
            return colour is null ? null : new Still(colour, Drain(colour));
        });
    }
}
