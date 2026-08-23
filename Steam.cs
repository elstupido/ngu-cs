using System.IO;
using System.Runtime.InteropServices;

namespace Ngu;

/// <summary>
/// The Steamworks API, or nothing at all.
/// </summary>
/// <remarks>
/// <para>Hand-rolled against the flat C API rather than taking a wrapper
/// package. We need eight functions, the project has no NuGet dependencies, and
/// <see cref="Acrylic"/> already establishes that interop lives here in the
/// open.</para>
///
/// <para><b>Everything here is optional at runtime.</b> The same build has to run
/// under Steam and as a folder handed to somebody with no Steam installed, so the
/// gate is whether <c>steam_api64.dll</c> is sitting next to the executable. No
/// DLL, no Steam, no complaints: every call becomes a no-op and the game neither
/// knows nor cares. The portable build simply omits the file.</para>
///
/// <para>The interface accessor is version-stamped,
/// <c>SteamAPI_SteamUserStats_v013</c>, and Valve bumps that number when the
/// interface changes. Since we ship the DLL ourselves the version is pinned by
/// us, but it does mean dropping in a much newer SDK can break the lookup, which
/// is why <see cref="Status"/> exists to say so out loud rather than failing
/// silently.</para>
///
/// <para>Runtime strings here stay plain ASCII on purpose. They end up in a log
/// file that gets read by whatever is to hand, and a stray em dash coming back as
/// mojibake makes a diagnostic look like a bug.</para>
/// </remarks>
internal static class Steam
{
    private const string Dll = "steam_api64.dll";

    /// <summary>Did Steam actually come up? False is a perfectly good answer.</summary>
    public static bool Running { get; private set; }

    /// <summary>Why Steam is or is not running. Diagnostics only.</summary>
    public static string Status { get; private set; } = "not started";

    /// <summary>The ISteamUserStats interface pointer, once we have one.</summary>
    private static IntPtr _stats;

    /// <summary>ISteamApps, which is who knows what DLC this player owns.</summary>
    private static IntPtr _apps;

    /// <summary>
    /// ISteamFriends, which owns the overlay — and therefore the only way to
    /// show somebody a store page from inside the game.
    /// </summary>
    private static IntPtr _friends;

    /// <summary>Bring Steam up if it is there to be brought up.</summary>
    public static void Start()
    {
        Resolve();
        Note(Status);
    }

    /// <remarks>
    /// The file check comes first deliberately. Letting the P/Invoke throw
    /// <see cref="DllNotFoundException"/> would work, but the overwhelmingly
    /// common case for this game is "no Steam", and that case should not cost an
    /// exception on every launch.
    /// </remarks>
    private static void Resolve()
    {
        if (!File.Exists(Path.Combine(AppContext.BaseDirectory, Dll)))
        {
            Status = $"{Dll} not present, running without Steam";
            return;
        }

        try
        {
            // SteamErrMsg is a char[1024] the SDK fills in with a reason.
            var reason = new byte[1024];
            var result = SteamAPI_InitFlat(reason);

            if (result != InitOk)
            {
                // Steam not running, not logged in, a different OS user, or the
                // app is not configured. All of them are survivable.
                Status = $"init failed ({Explain(result)}): {Ascii(reason)}";
                return;
            }

            _stats = SteamAPI_SteamUserStats_v013();

            // Neither of these is worth failing over. Without ISteamApps every
            // pack reads as unowned, which is wrong but safe; without
            // ISteamFriends the store link does nothing, which is a dead button
            // and not a broken game. Both are named in the status line so the
            // log says which one went missing rather than leaving somebody to
            // work it out from the symptom.
            _apps = SteamAPI_SteamApps_v008();
            _friends = SteamAPI_SteamFriends_v017();

            Running = true;
            Status = _stats == IntPtr.Zero
                ? "up, but ISteamUserStats is null: stats and achievements unavailable"
                : _apps == IntPtr.Zero
                    ? "up, but ISteamApps is null: DLC will read as unowned"
                    : _friends == IntPtr.Zero
                        ? "up, but ISteamFriends is null: the store link will do nothing"
                        : "up";
        }
        catch (Exception e)
        {
            // A missing entry point means the shipped DLL is a different SDK
            // version than this code expects. Worth saying rather than crashing
            // a widget over a feature nobody asked for.
            Running = false;
            Status = $"{e.GetType().Name}: {e.Message}";
        }
    }

    /// <summary>ESteamAPIInitResult values worth naming.</summary>
    private const int InitOk = 0;

    private static string Explain(int result) => result switch
    {
        0 => "ok",
        1 => "generic failure",
        2 => "no Steam client",
        3 => "version mismatch",
        _ => $"result {result}",
    };

    /// <summary>Read a NUL-terminated buffer the SDK filled in.</summary>
    private static string Ascii(byte[] buffer)
    {
        var end = Array.IndexOf<byte>(buffer, 0);
        return end <= 0 ? "(no detail)" : System.Text.Encoding.UTF8.GetString(buffer, 0, end);
    }

    /// <summary>
    /// Record how Steam went, beside the save file.
    /// </summary>
    /// <remarks>
    /// A widget with no console, no title bar and no error surface needs
    /// somewhere to say "the DLL you shipped is a different SDK version than the
    /// game expects". Otherwise that failure is invisible, and indistinguishable
    /// from Steam simply being absent. One line, overwritten each launch.
    /// </remarks>
    private static void Note(string status)
    {
        try
        {
            var folder = Path.GetDirectoryName(Saves.Path);
            if (string.IsNullOrEmpty(folder))
            {
                return;
            }
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "steam.log"), $"steam: {status}{Environment.NewLine}");
        }
        catch
        {
            // Diagnostics are not worth an exception on startup.
        }
    }

    /// <summary>
    /// Let Steam run its callbacks. Wants calling at least once a second.
    /// </summary>
    public static void Pump()
    {
        if (Running)
        {
            SteamAPI_RunCallbacks();
        }
    }

    public static void Stop()
    {
        if (Running)
        {
            SteamAPI_Shutdown();
            Running = false;
            Status = "shut down";
        }
    }

    /// <summary>
    /// Set a stat. In memory only; <see cref="Flush"/> is what persists it.
    /// </summary>
    public static void SetStat(string name, int value)
    {
        if (Running && _stats != IntPtr.Zero)
        {
            SteamAPI_ISteamUserStats_SetStatInt32(_stats, name, value);
        }
    }

    /// <summary>
    /// Unlock an achievement. In memory only, and idempotent, so re-awarding
    /// something already earned is free. That is what makes a reconcile pass over
    /// the whole list on load the right design.
    /// </summary>
    public static void Award(string apiName)
    {
        if (Running && _stats != IntPtr.Zero)
        {
            SteamAPI_ISteamUserStats_SetAchievement(_stats, apiName);
        }
    }

    public static bool Awarded(string apiName)
    {
        if (Running && _stats != IntPtr.Zero
            && SteamAPI_ISteamUserStats_GetAchievement(_stats, apiName, out var got))
        {
            return got;
        }
        return false;
    }

    /// <summary>
    /// Show a progress toast without unlocking anything. Purely cosmetic, and
    /// stores no state.
    /// </summary>
    public static void ShowProgress(string apiName, uint current, uint target)
    {
        if (Running && _stats != IntPtr.Zero)
        {
            SteamAPI_ISteamUserStats_IndicateAchievementProgress(_stats, apiName, current, target);
        }
    }

    /// <summary>
    /// Push everything set since the last call, and fire any unlock toasts.
    /// </summary>
    /// <remarks>
    /// <b>The expensive one, and rate limited.</b> Valve's guidance is a call
    /// frequency "on the order of minutes, rather than seconds", and excess calls
    /// simply fail. This game changes its central number sixty times a second, so
    /// calling this on every change would drop achievement unlocks on the floor.
    /// Setting stats and achievements is free; only this is not.
    /// </remarks>
    public static void Flush()
    {
        if (Running && _stats != IntPtr.Zero)
        {
            SteamAPI_ISteamUserStats_StoreStats(_stats);
        }
    }

    /// <summary>
    /// Does this player have the DLC with this app id, and is it on disk?
    /// </summary>
    /// <remarks>
    /// <para><c>BIsDlcInstalled</c> rather than <c>BIsSubscribedApp</c>, and the
    /// difference matters here. Ownership is the question a storefront asks;
    /// this game's question is whether the art it is about to draw exists,
    /// because a pack lives in its own depot. Owned-but-not-downloaded would
    /// pass an ownership check and then show every skin in the pack as flat
    /// type, which looks like a bug rather than like a download.</para>
    ///
    /// <para>False whenever there is nothing to ask — no Steam, no ISteamApps,
    /// or no app id yet. Unowned is the safe answer: it hides content rather
    /// than granting it, and <see cref="Pack.Resolve"/> has its own rule for
    /// the case where Steam is not the authority at all.</para>
    /// </remarks>
    public static bool OwnsDlc(uint appId) =>
        Running
        && _apps != IntPtr.Zero
        && appId != 0
        && SteamAPI_ISteamApps_BIsDlcInstalled(_apps, appId);

    /// <summary>
    /// Open the overlay on a store page. Does nothing if there is no overlay.
    /// </summary>
    /// <remarks>
    /// Silent when it cannot work, because every caller is a click on something
    /// the player can see and the alternative is a dialog explaining Steam to
    /// somebody who is not running it. The button being inert is the message.
    /// </remarks>
    public static void ShowInStore(uint appId)
    {
        if (Running && _friends != IntPtr.Zero && appId != 0)
        {
            SteamAPI_ISteamFriends_ActivateGameOverlayToStore(_friends, appId, StoreNone);
        }
    }

    /// <summary>
    /// EOverlayToStoreFlag: show the page and do nothing else. The other values
    /// add to cart, which is not a thing to do to somebody who clicked a tile.
    /// </summary>
    private const int StoreNone = 0;

    // ------------------------------------------------------------------------
    //  The flat C API. Verified present in steam_api64.dll, FileVersion
    //  10.51.08.25, which is the version this is written against.
    // ------------------------------------------------------------------------

    /// <remarks>
    /// <c>SteamAPI_Init</c> is <b>not an export</b> — it is an inline macro in the
    /// SDK header that calls <c>SteamInternal_SteamAPI_Init</c>, so the name
    /// appears in the binary as a string while no entry point of that name
    /// exists. Verified by reading the PE export table: 1054 exports, and
    /// <c>SteamAPI_Init</c> is not among them.
    ///
    /// <c>SteamAPI_InitFlat</c> is the entry point meant for exactly this case —
    /// bindings that are not C++ — and it returns an <c>ESteamAPIInitResult</c>
    /// plus a reason string rather than a bare bool, which is what makes a useful
    /// log line possible.
    /// </remarks>
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern int SteamAPI_InitFlat(
        [Out, MarshalAs(UnmanagedType.LPArray, SizeConst = 1024)] byte[] errorMessage);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void SteamAPI_Shutdown();

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void SteamAPI_RunCallbacks();

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr SteamAPI_SteamUserStats_v013();

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool SteamAPI_ISteamUserStats_SetAchievement(
        IntPtr self, [MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool SteamAPI_ISteamUserStats_GetAchievement(
        IntPtr self, [MarshalAs(UnmanagedType.LPUTF8Str)] string name,
        [MarshalAs(UnmanagedType.I1)] out bool achieved);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool SteamAPI_ISteamUserStats_SetStatInt32(
        IntPtr self, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, int data);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool SteamAPI_ISteamUserStats_IndicateAchievementProgress(
        IntPtr self, [MarshalAs(UnmanagedType.LPUTF8Str)] string name,
        uint currentProgress, uint maxProgress);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool SteamAPI_ISteamUserStats_StoreStats(IntPtr self);

    /// <remarks>
    /// Version-stamped like the stats accessor above, and the same warning
    /// applies: Valve bumps the number when the interface changes, so a much
    /// newer SDK dropped into <c>steam\redist</c> can turn these into null
    /// pointers. <see cref="Status"/> names whichever one it was, in
    /// <c>steam.log</c>, rather than letting DLC quietly read as unowned.
    /// </remarks>
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr SteamAPI_SteamApps_v008();

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool SteamAPI_ISteamApps_BIsDlcInstalled(IntPtr self, uint appID);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr SteamAPI_SteamFriends_v017();

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void SteamAPI_ISteamFriends_ActivateGameOverlayToStore(
        IntPtr self, uint appID, int flag);
}
