using System.Diagnostics;
// UseWPF swaps in the Windows Desktop set of implicit usings, which does not
// carry System.IO the way the plain console one does.
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Ngu.BuildArt;

/// <summary>
/// Rebuilds every digit art set from the clips in <c>art/sources</c>.
/// </summary>
/// <remarks>
/// <para><c>Assets/Digits</c> holds several hundred megabytes of PNG frames and
/// every one of them is derived, so none of it is in version control.
/// <c>art/sources</c> holds the clips they come from at about an eighth the
/// size. Run this after a fresh clone, or whenever a source set changes.</para>
///
/// <para>This was a PowerShell script first. It kept failing on the parser
/// rather than on the work — an automatic variable that cannot be assigned to,
/// string interpolation swallowing a bracket — and the project is C# anyway. The
/// task is only "run ffmpeg once per digit"; there is no reason for it to live
/// in a second language.</para>
/// </remarks>
internal static class Program
{
    private static int Main(string[] args)
    {
        var only = Arg(args, "--set");

        // 140, not 200. The widget draws a digit at about 110 pixels, or 165 on
        // a 150% display, so 200 was storing detail that was only ever thrown
        // away on the way to the screen. Compared side by side at both of those
        // sizes there is no visible difference, and it takes the whole art
        // library from 900MB to about 490MB — which is most of what makes a
        // portable build sendable.
        var height = int.TryParse(Arg(args, "--height"), out var h) ? h : 140;

        var repo = FindRepoRoot();
        if (repo is null)
        {
            Console.Error.WriteLine("could not find the repo root (looking for art/sets.json)");
            return 1;
        }

        var manifest = Path.Combine(repo, "art", "sets.json");
        var sets = JsonSerializer.Deserialize<ArtSet[]>(File.ReadAllText(manifest), Json)
                   ?? [];

        if (only is not null)
        {
            sets = sets.Where(s => s.Name.Equals(only, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (sets.Length == 0)
            {
                Console.Error.WriteLine($"no such set: {only}");
                return 1;
            }
        }

        var started = Stopwatch.StartNew();
        var built = 0;

        foreach (var set in sets)
        {
            var source = Path.Combine(repo, "art", "sources", set.Source);
            if (!Directory.Exists(source))
            {
                Console.WriteLine($"!! {set.Name}: no sources at art/sources/{set.Source} — skipped");
                continue;
            }

            // The pack is named in the header when there is one. Which tree a
            // set lands in is the one thing about this build that cannot be
            // seen by looking at the output, and it is the one worth getting
            // wrong the least.
            Console.WriteLine(
                $"== {set.Name}  ({set.Key} key, from art/sources/{set.Source})"
                + (string.IsNullOrEmpty(set.Pack) ? "" : $"  -> pack '{set.Pack}'"));

            // Sweep out the per-digit PNG folders of the unpacked era. They
            // would not confuse the game -- the mp4 wins where both exist --
            // but they would keep a gigabyte of disk shadowed forever.
            var oldRoot = SetRoot(repo, set);
            if (Directory.Exists(oldRoot))
            {
                foreach (var dir in Directory.EnumerateDirectories(oldRoot))
                {
                    if (Path.GetFileName(dir) != "idle")
                    {
                        Directory.Delete(dir, recursive: true);
                    }
                }
                var idleRoot = Path.Combine(oldRoot, "idle");
                if (Directory.Exists(idleRoot))
                {
                    foreach (var dir in Directory.EnumerateDirectories(idleRoot))
                    {
                        Directory.Delete(dir, recursive: true);
                    }
                }
            }

            for (var d = 0; d < set.Radix; d++)
            {
                // A char from here down, not an int. Everything below formats it
                // into a glob or a folder name and neither cares which it is,
                // which is the whole reason base sixteen needed no other change
                // in this file.
                var digit = Alphabet[d];

                // Clips are transitions and say so in their names:
                // `fire_3_to_4.mp4` runs from a 3 to a 4, so it is digit 3's
                // clip — a clip is named for the digit it *leaves*. Any prefix
                // is fine, which is why this matches on the middle rather than
                // the whole name.
                var clip = Directory
                    .EnumerateFiles(source, $"*_{digit}_to_*.mp4")
                    .OrderBy(f => f)
                    .FirstOrDefault();

                if (clip is null)
                {
                    Console.WriteLine($"   {digit}: no clip — falls back to type");
                    continue;
                }

                // Keying still produces PNG frames, because the islands pass
                // needs pixels it can edit in place -- but they are staging
                // now, not the product. The product is one packed mp4 per
                // clip: colour in the top half, alpha as greyscale in the
                // bottom, which is how alpha survives a codec that has none.
                var setRoot = SetRoot(repo, set);
                Directory.CreateDirectory(setRoot);

                var target = Path.Combine(setRoot, $"{digit}.mp4");
                var staging = Stage();

                var frames = Convert(clip, staging, set, height);
                if (frames == 0)
                {
                    Console.Error.WriteLine($"   {digit}: ffmpeg produced nothing");
                    return 1;
                }

                var pruned = set.Islands ? KeepIslands(staging, set) : 0;

                if (!Pack(staging, target))
                {
                    Console.Error.WriteLine($"   {digit}: packing failed");
                    return 1;
                }
                Directory.Delete(staging, recursive: true);

                // An idle clip is the digit at rest rather than changing, and it
                // loops for as long as the digit holds. Optional: a set without
                // them simply holds a still, which is what every set did before
                // they existed.
                // Two spellings, because the generator's naming changed and
                // renaming three hundred clips on the way in would be a worse
                // answer than reading both. `fire_3_idle.mp4` was the earlier
                // form; `marine_idle_3.mp4` is the current one. Neither can
                // collide with the transition glob above, which insists on
                // `_to_`.
                var idleClip = Directory
                    .EnumerateFiles(source, $"*_{digit}_idle.mp4")
                    .Concat(Directory.EnumerateFiles(source, $"*_idle_{digit}.mp4"))
                    .OrderBy(f => f)
                    .FirstOrDefault();

                var idleFrames = 0;
                if (idleClip is not null)
                {
                    Directory.CreateDirectory(Path.Combine(setRoot, "idle"));
                    var idleTarget = Path.Combine(setRoot, "idle", $"{digit}.mp4");
                    var idleStaging = Stage();

                    idleFrames = Convert(idleClip, idleStaging, set, height);
                    if (idleFrames == 0)
                    {
                        Console.Error.WriteLine($"   {digit}: ffmpeg produced no idle frames");
                        return 1;
                    }
                    if (set.Islands)
                    {
                        KeepIslands(idleStaging, set);
                    }

                    if (!Pack(idleStaging, idleTarget))
                    {
                        Console.Error.WriteLine($"   {digit}: packing idle failed");
                        return 1;
                    }
                    Directory.Delete(idleStaging, recursive: true);
                }

                Console.WriteLine(
                    $"   {digit}: {frames} frames  <- {Path.GetFileName(clip)}" +
                    (idleClip is not null ? $"  + {idleFrames} idle" : "") +
                    (set.Islands ? $"   ({pruned} stray islands dropped)" : ""));
                built++;
            }
        }

        var all = Clips(Path.Combine(repo, "Assets", "Digits"));
        var mb = all.Sum(f => new FileInfo(f).Length) / 1024.0 / 1024.0;

        Console.WriteLine();
        Console.WriteLine($"{built} digits, {all.Length} clips, {mb:N0} MB, in {started.Elapsed.TotalSeconds:N0}s");

        // Packs counted apart from the game, because they are shipped apart
        // from it -- this line is the same number ship.ps1 will print when it
        // lifts the pack into its own depot, and seeing it here is the earliest
        // chance to notice art that has gone into the wrong tree.
        var packRoot = Path.Combine(repo, "Assets", "Packs");
        if (Directory.Exists(packRoot))
        {
            foreach (var dir in Directory.EnumerateDirectories(packRoot).Order())
            {
                var clips = Clips(dir);
                var size = clips.Sum(f => new FileInfo(f).Length) / 1024.0 / 1024.0;
                Console.WriteLine(
                    $"  pack '{Path.GetFileName(dir)}': {clips.Length} clips, {size:N0} MB");
            }
        }

        return 0;
    }

    /// <summary>Every packed clip under a tree, or none if it is not there.</summary>
    private static string[] Clips(string root) =>
        Directory.Exists(root)
            ? Directory.EnumerateFiles(root, "*.mp4", SearchOption.AllDirectories).ToArray()
            : [];

    /// <summary>
    /// Where a set's built clips belong: beside the game, or inside the pack
    /// that sells them.
    /// </summary>
    /// <remarks>
    /// The mirror of <c>Film.Root</c> in the game, and it has to stay one:
    /// this writes the folder the game then goes looking in, so the two
    /// answering differently means art that builds fine and never appears.
    /// </remarks>
    private static string SetRoot(string repo, ArtSet set) =>
        string.IsNullOrEmpty(set.Pack)
            ? Path.Combine(repo, "Assets", "Digits", set.Name)
            : Path.Combine(repo, "Assets", "Packs", set.Pack, "Digits", set.Name);

    /// <summary>A fresh staging folder for one clip's keyed frames.</summary>
    private static string Stage()
    {
        var path = Path.Combine(Path.GetTempPath(), "ngu-art-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    /// <summary>
    /// Encode a staging folder of RGBA frames into one packed mp4: colour
    /// stacked over alpha, H.264, 4:2:0.
    /// </summary>
    /// <remarks>
    /// <para>The measurements behind every number here, so nobody retunes them
    /// by feel: against the shipped PNG frames this packs 24 to 35 times
    /// smaller. Quality was swept at crf 18, 15, 12 and 9 through the actual
    /// Windows decoder — the colour error barely moves (10.29 to 9.84 on the
    /// worst set, for triple the bytes), because the floor is 4:2:0 chroma
    /// subsampling and not quantisation. So crf 18 is the operating point, and
    /// paying more buys nothing. Encoding the chroma at full resolution
    /// (yuv444p) would remove that floor, and Windows' decoder refuses the
    /// profile outright.</para>
    ///
    /// <para>At the widget's render size the 4:2:0 loss is invisible —
    /// compared side by side against the PNG originals over grey and over both
    /// slabs. Alpha is untouched by subsampling, since it rides in the luma
    /// plane: mean error under 1/255.</para>
    ///
    /// <para>No colour-range or matrix tags, deliberately. The Windows
    /// converter compensates on its own; tagging full-range and asking for it
    /// back measured strictly worse.</para>
    /// </remarks>
    private static bool Pack(string staging, string target)
    {
        var info = new ProcessStartInfo("ffmpeg")
        {
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var a in new[]
        {
            "-y", "-loglevel", "error",
            "-framerate", "24",
            "-i", Path.Combine(staging, "%03d.png"),
            "-filter_complex",
            "[0:v]format=rgba,split=2[c][a];[c]format=gbrp[cc];" +
            "[a]alphaextract,format=gbrp[aa];[cc][aa]vstack=inputs=2",
            "-c:v", "libx264", "-preset", "veryslow", "-crf", "18",
            "-pix_fmt", "yuv420p", "-g", "48",
            target,
        })
        {
            info.ArgumentList.Add(a);
        }

        using var ffmpeg = Process.Start(info)
            ?? throw new InvalidOperationException("could not start ffmpeg — is it on PATH?");
        var errors = ffmpeg.StandardError.ReadToEnd();
        ffmpeg.WaitForExit();

        if (ffmpeg.ExitCode != 0)
        {
            Console.Error.WriteLine(errors.Trim());
            return false;
        }
        return File.Exists(target);
    }

    /// <summary>
    /// Run one clip through ffmpeg into a numbered PNG sequence, removing its
    /// background on the way.
    /// </summary>
    private static int Convert(string clip, string target, ArtSet set, int height)
    {
        string filter;
        if (set.Key == "alpha")
        {
            filter = $"scale=-2:{height}";
        }
        else if (set.Key == "chroma")
        {
            // colorkey works in RGB, which matters: chromakey ignores luma and
            // would take grey-purple smoke along with a magenta screen.
            //
            // Then despill. Magenta is high red and blue over low green, so a
            // surviving pixel where both tower over green is background bleed on
            // a semi-transparent edge — pull them toward green or every edge
            // keeps a pink rim.
            //
            // The trouble is that the test describes the screen colour, and some
            // art is that colour on purpose. Hex is a server hall lit by violet
            // and magenta lamps, and every one of them was being flattened to
            // grey alongside the bleed. Nothing about the colour separates them,
            // because there is nothing to separate.
            //
            // What does separate them is alpha. A pixel that is genuinely a
            // blend of art and screen cannot be fully opaque; a solid pixel is
            // just art, whatever colour it happens to be. That is what "edges"
            // adds, and it is the setting to reach for on art that carries its
            // own magenta. "full" is the original and stays the default, because
            // twenty-odd sets were keyed against it.
            var bleeding = set.Despill switch
            {
                "edges" => "gt(min(r(X,Y),b(X,Y)),g(X,Y))*lt(alpha(X,Y),250)",
                _ => "gt(min(r(X,Y),b(X,Y)),g(X,Y))",
            };

            string Pull(string ch) =>
                $"if({bleeding},g(X,Y)+({ch}(X,Y)-g(X,Y))*0.35,{ch}(X,Y))";

            filter = $"format=rgba,colorkey={set.Chroma}:{set.Similarity}:{set.Blend}";
            if (set.Despill != "off")
            {
                filter += $",geq=r='{Pull("r")}':g='g(X,Y)':b='{Pull("b")}':a='alpha(X,Y)'";
            }
            filter += $",scale=-2:{height}";
        }
        else
        {
            // Luma key. The brightest channel becomes alpha rather than
            // luminance, so coloured glow keeps its colour instead of being
            // flattened toward grey — and because the glow fades to black, it
            // fades to transparent, keeping the halo instead of stopping at a
            // hard cutout.
            var alpha = $"clip((max(max(r(X,Y),g(X,Y)),b(X,Y))-{set.Floor})*{set.Gain},0,255)";

            // Gamma on the colour, separately from the key. Alpha decides how
            // solid a pixel is; it cannot make a dark pixel light. Art that is
            // dark in its own right — unlit metal rather than neon — stays
            // invisible against the widget however opaque it is made, and only
            // lifting the midtones makes it read at widget size.
            string C(string ch) => set.Lift == 1.0
                ? $"{ch}(X,Y)"
                : $"pow({ch}(X,Y)/255,1/{set.Lift})*255";

            filter = $"format=rgba,geq=r='{C("r")}':g='{C("g")}':b='{C("b")}':a='{alpha}'," +
                     $"scale=-2:{height}";
        }

        var info = new ProcessStartInfo("ffmpeg")
        {
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        // Added one at a time: ffmpeg filter graphs are full of characters a
        // shell would mangle, and ArgumentList never goes near a shell.
        foreach (var a in new[] { "-y", "-loglevel", "error", "-i", clip, "-vf", filter, Path.Combine(target, "%03d.png") })
        {
            info.ArgumentList.Add(a);
        }

        using var ffmpeg = Process.Start(info)
            ?? throw new InvalidOperationException("could not start ffmpeg — is it on PATH?");
        var errors = ffmpeg.StandardError.ReadToEnd();
        ffmpeg.WaitForExit();

        if (ffmpeg.ExitCode != 0)
        {
            Console.Error.WriteLine(errors.Trim());
            return 0;
        }

        return Directory.EnumerateFiles(target, "*.png").Count();
    }

    /// <summary>
    /// Erase everything that is not part of the digit, by keeping only the
    /// large connected islands of opacity. Returns the number of islands
    /// dropped across the whole folder.
    /// </summary>
    /// <remarks>
    /// <para>Some sets are not a digit on a background — they are a digit in a
    /// <i>scene</i>. Disco's clips have stage lights and bokeh behind the
    /// number, at full brightness, so no luma floor can tell them from the neon:
    /// measured, the background reaches 252 where the digit reaches 255. Dropping
    /// the floor to where the lights die takes half the digit with it.</para>
    ///
    /// <para>What does separate them is <i>shape</i>. The digit is one large
    /// connected run of pixels; every light is its own small island. So label the
    /// islands and keep the big ones.</para>
    ///
    /// <para>Morphological opening was tried first, since ffmpeg has erosion and
    /// dilation built in and it would have cost no code at all. It fails on
    /// exactly this art: opening removes things by thickness, and the bokeh dots
    /// are <i>thicker</i> than the neon tube, so it chewed the digit up and left
    /// the lights untouched.</para>
    ///
    /// <para>Off by default, and it must stay that way. On Refinery it is
    /// catastrophic — that digit is separate lamps strung along dark pipework, so
    /// its bright islands are the individual lights and keeping the largest one
    /// leaves a single arc of the number.</para>
    /// </remarks>
    private static int KeepIslands(string target, ArtSet set)
    {
        var dropped = 0;

        foreach (var file in Directory.EnumerateFiles(target, "*.png").Order())
        {
            BitmapSource frame;
            using (var input = File.OpenRead(file))
            {
                frame = new PngBitmapDecoder(input, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
            }

            // Bgra32 rather than Pbgra32: ffmpeg writes straight alpha, and
            // premultiplying here would darken every soft edge.
            var bgra = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
            int w = bgra.PixelWidth, h = bgra.PixelHeight, stride = w * 4;
            var pixels = new byte[h * stride];
            bgra.CopyPixels(pixels, stride, 0);

            var keep = Islands(pixels, w, h, set.IslandSeed, set.IslandKeep, ref dropped);
            if (keep is null)
            {
                continue;   // nothing solid in this frame; leave it as it is
            }

            // Grow the mask so the digit keeps its soft halo, which sits below
            // the seed threshold and so was never labelled.
            Grow(keep, w, h, set.IslandGrow);

            for (var i = 0; i < w * h; i++)
            {
                if (!keep[i])
                {
                    pixels[i * 4 + 3] = 0;
                }
            }

            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(
                w, h, 96, 96, PixelFormats.Bgra32, null, pixels, stride)));
            using var output = File.Create(file);
            encoder.Save(output);
        }

        return dropped;
    }

    /// <summary>
    /// Flood-fill every run of pixels at or above <paramref name="seed"/> alpha,
    /// then mark the ones worth keeping. Null if the frame holds nothing solid.
    /// </summary>
    private static bool[]? Islands(byte[] pixels, int w, int h, int seed, double share, ref int dropped)
    {
        var label = new int[w * h];   // 0 means unvisited
        var sizes = new List<int> { 0 };
        var queue = new int[w * h];

        for (var start = 0; start < w * h; start++)
        {
            if (label[start] != 0 || pixels[start * 4 + 3] < seed)
            {
                continue;
            }

            var id = sizes.Count;
            var head = 0;
            var tail = 0;
            queue[tail++] = start;
            label[start] = id;

            while (head < tail)
            {
                var at = queue[head++];
                int x = at % w, y = at / w;

                // Four-connected. Eight would bridge a light to the digit
                // through a single diagonal touch.
                if (x > 0) Push(at - 1);
                if (x < w - 1) Push(at + 1);
                if (y > 0) Push(at - w);
                if (y < h - 1) Push(at + w);

                void Push(int next)
                {
                    if (label[next] == 0 && pixels[next * 4 + 3] >= seed)
                    {
                        label[next] = id;
                        queue[tail++] = next;
                    }
                }
            }

            sizes.Add(tail);
        }

        if (sizes.Count == 1)
        {
            return null;
        }

        // Keep anything within a fraction of the biggest, not the biggest alone.
        // Mid-animation a digit can genuinely break into two pieces, and taking
        // only the largest would make half of it blink out for a few frames.
        var largest = sizes.Max();
        var floor = largest * share;
        var keep = new bool[w * h];
        var kept = 0;

        for (var i = 0; i < w * h; i++)
        {
            if (label[i] != 0 && sizes[label[i]] >= floor)
            {
                keep[i] = true;
            }
        }

        for (var id = 1; id < sizes.Count; id++)
        {
            if (sizes[id] >= floor) kept++;
        }
        dropped += sizes.Count - 1 - kept;

        return keep;
    }

    /// <summary>Dilate the mask by <paramref name="steps"/> pixels.</summary>
    private static void Grow(bool[] mask, int w, int h, int steps)
    {
        for (var step = 0; step < steps; step++)
        {
            var next = (bool[])mask.Clone();
            for (var i = 0; i < w * h; i++)
            {
                if (!mask[i]) continue;
                int x = i % w, y = i / w;
                if (x > 0) next[i - 1] = true;
                if (x < w - 1) next[i + 1] = true;
                if (y > 0) next[i - w] = true;
                if (y < h - 1) next[i + w] = true;
            }
            Array.Copy(next, mask, mask.Length);
        }
    }

    /// <summary>Walk up until the manifest turns up, so it runs from anywhere.</summary>
    private static string? FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "art", "sets.json")))
            {
                return dir.FullName;
            }
            dir = dir.Parent;
        }
        return null;
    }

    private static string? Arg(string[] args, string name)
    {
        var i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    /// <summary>
    /// Digit characters, in value order. The same string as
    /// <c>Naming.Alphabet</c> in the game, kept separately rather than shared:
    /// this tool builds headless and pulling in a game source file to save one
    /// line would be the wrong trade.
    /// </summary>
    private const string Alphabet = "0123456789ABCDEF";

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
    };
}

/// <summary>One entry in <c>art/sets.json</c>.</summary>
internal sealed record ArtSet
{
    /// <summary>Folder under Assets/Digits, and what a skin's <c>Art</c> names.</summary>
    public required string Name { get; init; }

    /// <summary>Folder under art/sources holding this set's clips.</summary>
    public required string Source { get; init; }

    /// <summary>
    /// The id of the paid pack this set belongs to, or null for art that ships
    /// with the game.
    /// </summary>
    /// <remarks>
    /// <para>Decides where the built clips land: <c>Assets/Digits/&lt;name&gt;</c>
    /// for the game's own art, <c>Assets/Packs/&lt;pack&gt;/Digits/&lt;name&gt;</c>
    /// for a pack's. It must match the <c>Pack</c> on the matching entry in
    /// <c>Palette.All</c>, the same way <see cref="Radix"/> must match its
    /// <c>Radix</c> — the game looks in exactly one of those two trees and will
    /// not find art built into the other.</para>
    ///
    /// <para>Getting this wrong in the omitting direction is the expensive
    /// mistake: a pack's art built without it lands in the base tree, ships in
    /// the base depot, and is given away to everybody who owns the game. See
    /// DLC.md.</para>
    /// </remarks>
    public string? Pack { get; init; }

    /// <summary>
    /// How many digits the set has. Ten unless it says otherwise; sixteen means
    /// clips named for A to F as well, and a skin that reads the number in that
    /// base. Must match the <c>Radix</c> on the matching entry in
    /// <c>Palette.All</c>, or the game will ask for art that was never built.
    /// </summary>
    public int Radix { get; init; } = 10;

    /// <summary><c>luma</c>, <c>chroma</c> or <c>alpha</c>.</summary>
    public required string Key { get; init; }

    /// <summary>
    /// Background colour for a chroma key, e.g. <c>0xF505F6</c>. Per-set on
    /// purpose: two magenta screens are not the same magenta.
    /// </summary>
    public string Chroma { get; init; } = "0xFF00FF";

    public double Similarity { get; init; } = 0.30;
    public double Blend { get; init; } = 0.10;

    /// <summary>
    /// How much of the surviving magenta to pull back toward green:
    /// <c>full</c>, <c>edges</c>, or <c>off</c>.
    /// </summary>
    /// <remarks>
    /// <c>full</c> is the default and what every set before Hex was keyed
    /// against. <c>edges</c> restricts it to part-transparent pixels, which is
    /// where screen bleed actually lives, and is what art with magenta of its
    /// own needs. <c>off</c> leaves the colour completely alone and accepts
    /// whatever rim the key leaves behind.
    /// </remarks>
    public string Despill { get; init; } = "full";

    /// <summary>Luma key: brightness below which a pixel is fully transparent.</summary>
    public int Floor { get; init; } = 44;
    public double Gain { get; init; } = 2.4;

    /// <summary>
    /// Gamma applied to colour, not to alpha. 1.0 leaves the art alone; higher
    /// lifts the midtones, for art that is dark in itself rather than glowing.
    /// </summary>
    public double Lift { get; init; } = 1.0;

    /// <summary>
    /// Erase anything not connected to the digit, for art with a lit scene
    /// behind it. Off by default — it ruins any digit built from separate
    /// bright pieces. See <c>Program.KeepIslands</c>.
    /// </summary>
    public bool Islands { get; init; }

    /// <summary>Alpha at which a pixel counts as solidly part of an island.</summary>
    public int IslandSeed { get; init; } = 120;

    /// <summary>Fraction of the largest island an island must reach to survive.</summary>
    public double IslandKeep { get; init; } = 0.15;

    /// <summary>Pixels to dilate the surviving mask, to recover the soft halo.</summary>
    public int IslandGrow { get; init; } = 10;

    [JsonPropertyName("note")]
    public string? Note { get; init; }
}
