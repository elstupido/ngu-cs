using System.IO;

namespace Ngu;

/// <summary>
/// Steam's achievement surface, faked — because the twelve do not exist in
/// Steamworks App Admin yet.
/// </summary>
/// <remarks>
/// <para><b>This is a mock and it is meant to be deleted.</b> Every method here
/// has the same name, signature and semantics as its twin on
/// <see cref="Steam"/>, so going live is two moves: delete this file, and
/// rename <c>SteamMock</c> to <c>Steam</c> at the call sites. Nothing else
/// about the award path changes, which is the whole reason it is shaped this
/// way rather than as a logger bolted onto the side.</para>
///
/// <para>It exists because an achievement is <i>internal</i> until its App
/// Admin entry is written, published and its icons are drawn (ACHIEVEMENTS.md,
/// §Steam vs internal). Calling the real <c>SetAchievement</c> with an API name
/// the backend has never heard of is not an error you can see — it simply does
/// nothing — so a mock that says out loud what it was asked to do is strictly
/// more informative than the real call would be today.</para>
///
/// <para><b>The semantics are copied, not approximated</b>, because they are
/// what the award path is designed around:</para>
/// <list type="bullet">
/// <item><see cref="Award"/> is in memory and idempotent, so re-awarding
/// something already earned is free — that is what makes a reconcile pass over
/// the whole list on load the right design.</item>
/// <item><see cref="Flush"/> is the expensive, rate-limited one. Valve's
/// guidance is minutes rather than seconds, and excess calls fail rather than
/// queue. Only this persists anything.</item>
/// <item>Everything no-ops quietly when Steam is not running, because the
/// DRM-free build ships without <c>steam_api64.dll</c> at all.</item>
/// </list>
///
/// <para>The log sits beside the save, so <c>NGU_SAVE</c> redirects it too and
/// a test run cannot scribble on the real one.</para>
/// </remarks>
internal static class SteamMock
{
    /// <summary>
    /// Whether the mock is pretending Steam is up. True by default, because a
    /// mock that reported "not running" would exercise nothing.
    /// </summary>
    /// <remarks>
    /// The real one is set by whether <c>SteamAPI_Init</c> succeeded. Set this
    /// to false to rehearse the DRM-free build, where every call below is a
    /// no-op and the game must still hand out its own credits.
    /// </remarks>
    public static bool Running { get; set; } = true;

    /// <summary>Why Steam is or is not running. Diagnostics only.</summary>
    public static string Status => Running
        ? "mock — no steam_api64.dll involved"
        : "mock — pretending Steam is absent";

    /// <summary>Achievements unlocked this session, and when.</summary>
    private static readonly Dictionary<string, DateTime> Unlocked = [];

    /// <summary>Stats set since the last flush.</summary>
    private static readonly Dictionary<string, int> Stats = [];

    /// <summary>What has been set but not yet pushed.</summary>
    private static readonly List<string> Pending = [];

    private static readonly Lock Gate = new();

    /// <summary>
    /// Unlock an achievement. In memory only, and idempotent, so re-awarding
    /// something already earned is free.
    /// </summary>
    public static void Award(string apiName)
    {
        if (!Running)
        {
            return;
        }

        lock (Gate)
        {
            if (!Unlocked.TryAdd(apiName, DateTime.UtcNow))
            {
                // Already unlocked. The real call is equally happy to be told
                // twice and equally uninterested.
                return;
            }
            Pending.Add($"SetAchievement({apiName})");
        }
    }

    public static bool Awarded(string apiName)
    {
        if (!Running)
        {
            return false;
        }

        lock (Gate)
        {
            return Unlocked.ContainsKey(apiName);
        }
    }

    /// <summary>Set a stat. In memory only; <see cref="Flush"/> persists it.</summary>
    public static void SetStat(string name, int value)
    {
        if (!Running)
        {
            return;
        }

        lock (Gate)
        {
            if (Stats.TryGetValue(name, out var had) && had == value)
            {
                return;
            }
            Stats[name] = value;
            Pending.Add($"SetStat({name}, {value})");
        }
    }

    /// <summary>
    /// Show a progress toast without unlocking anything. Cosmetic, stores no
    /// state.
    /// </summary>
    public static void ShowProgress(string apiName, uint current, uint target)
    {
        if (!Running)
        {
            return;
        }

        lock (Gate)
        {
            Pending.Add($"IndicateAchievementProgress({apiName}, {current}/{target})");
        }
    }

    /// <summary>
    /// Push everything set since the last call. <b>The expensive one</b>, and
    /// the only one that writes anything down.
    /// </summary>
    public static void Flush()
    {
        if (!Running)
        {
            return;
        }

        string[] batch;
        lock (Gate)
        {
            if (Pending.Count == 0)
            {
                // StoreStats with nothing to store is a wasted call against a
                // rate limit, so it is worth not making.
                return;
            }
            batch = [.. Pending];
            Pending.Clear();
        }

        try
        {
            var stamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            var lines = batch
                .Select(call => $"{stamp}  {call}")
                .Append($"{stamp}  StoreStats() -> {batch.Length} change(s) pushed");
            File.AppendAllLines(LogPath, lines);
        }
        catch
        {
            // A diagnostic that throws is worse than one that is missing. The
            // real StoreStats is equally free to fail and equally ignored.
        }
    }

    /// <summary>Beside the save, so <c>NGU_SAVE</c> moves it too.</summary>
    public static string LogPath { get; } =
        Path.Combine(
            Path.GetDirectoryName(Saves.Path) ?? AppContext.BaseDirectory,
            "steam-mock.log");
}
