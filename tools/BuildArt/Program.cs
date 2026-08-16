using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;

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
        var height = int.TryParse(Arg(args, "--height"), out var h) ? h : 200;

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

            Console.WriteLine($"== {set.Name}  ({set.Key} key, from art/sources/{set.Source})");

            for (var digit = 0; digit <= 9; digit++)
            {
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

                var target = Path.Combine(repo, "Assets", "Digits", set.Name, digit.ToString());
                if (Directory.Exists(target))
                {
                    foreach (var stale in Directory.EnumerateFiles(target, "*.png"))
                    {
                        File.Delete(stale);
                    }
                }
                Directory.CreateDirectory(target);

                var frames = Convert(clip, target, set, height);
                if (frames == 0)
                {
                    Console.Error.WriteLine($"   {digit}: ffmpeg produced nothing");
                    return 1;
                }

                Console.WriteLine($"   {digit}: {frames} frames  <- {Path.GetFileName(clip)}");
                built++;
            }
        }

        var all = Directory.Exists(Path.Combine(repo, "Assets", "Digits"))
            ? Directory.EnumerateFiles(Path.Combine(repo, "Assets", "Digits"), "*.png", SearchOption.AllDirectories).ToArray()
            : [];
        var mb = all.Sum(f => new FileInfo(f).Length) / 1024.0 / 1024.0;

        Console.WriteLine();
        Console.WriteLine($"{built} digits, {all.Length} frames, {mb:N0} MB, in {started.Elapsed.TotalSeconds:N0}s");
        return 0;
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
            filter = $"scale=-1:{height}";
        }
        else if (set.Key == "chroma")
        {
            // colorkey works in RGB, which matters: chromakey ignores luma and
            // would take grey-purple smoke along with a magenta screen.
            //
            // Then despill. Magenta is high red and blue over low green, so any
            // surviving pixel where both tower over green is background bleed on
            // a semi-transparent edge — pull them toward green or every edge
            // keeps a pink rim.
            const string Despill =
                "r='if(gt(min(r(X,Y),b(X,Y)),g(X,Y)),g(X,Y)+(r(X,Y)-g(X,Y))*0.35,r(X,Y))'" +
                ":g='g(X,Y)'" +
                ":b='if(gt(min(r(X,Y),b(X,Y)),g(X,Y)),g(X,Y)+(b(X,Y)-g(X,Y))*0.35,b(X,Y))'" +
                ":a='alpha(X,Y)'";

            filter = $"format=rgba,colorkey={set.Chroma}:{set.Similarity}:{set.Blend}," +
                     $"geq={Despill},scale=-1:{height}";
        }
        else
        {
            // Luma key. The brightest channel becomes alpha rather than
            // luminance, so coloured glow keeps its colour instead of being
            // flattened toward grey — and because the glow fades to black, it
            // fades to transparent, keeping the halo instead of stopping at a
            // hard cutout.
            var alpha = $"clip((max(max(r(X,Y),g(X,Y)),b(X,Y))-{set.Floor})*{set.Gain},0,255)";
            filter = $"format=rgba,geq=r='r(X,Y)':g='g(X,Y)':b='b(X,Y)':a='{alpha}',scale=-1:{height}";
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

    /// <summary><c>luma</c>, <c>chroma</c> or <c>alpha</c>.</summary>
    public required string Key { get; init; }

    /// <summary>
    /// Background colour for a chroma key, e.g. <c>0xF505F6</c>. Per-set on
    /// purpose: two magenta screens are not the same magenta.
    /// </summary>
    public string Chroma { get; init; } = "0xFF00FF";

    public double Similarity { get; init; } = 0.30;
    public double Blend { get; init; } = 0.10;

    /// <summary>Luma key: brightness below which a pixel is fully transparent.</summary>
    public int Floor { get; init; } = 44;
    public double Gain { get; init; } = 2.4;

    [JsonPropertyName("note")]
    public string? Note { get; init; }
}
