// ngu-steam — the Steamworks half of ngu, in a process of its own.
//
// Copyright (c) 2026 elstupido. Zlib licence; see LICENSE beside this file.
//
// This file is NOT under the game's GPL-3.0-or-later, and that is the entire
// reason it exists as a separate program. See README.md.

using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text;

namespace NguSteam;

/// <summary>
/// A line of text in, a Steamworks call out.
/// </summary>
/// <remarks>
/// <para>Reads commands from standard input, one per line, and calls the
/// Steamworks flat C API. Writes back only three things: whether Steam came up,
/// and answers to the one question the game can ask. The whole vocabulary is in
/// <see cref="Execute"/> and it fits on a screen.</para>
///
/// <para><b>Why a whole process for a handful of functions.</b> ngu links The Powder
/// Toy and is therefore GPL-3.0-or-later, and GPL-3 does not permit a combined
/// work with Valve's proprietary <c>steam_api64.dll</c>. Two programs exchanging
/// text over a pipe are two programs. So the game holds no reference to
/// Steamworks at all and talks to this instead, and this — original code, zlib
/// licensed, containing nothing of The Powder Toy — is free to link whatever it
/// likes.</para>
///
/// <para>That makes the arm's-length protocol below load-bearing rather than a
/// style choice. It is deliberately dumb: newline-delimited ASCII, no handles,
/// no pointers, no shared structures, nothing either side must know about the
/// other's internals. Keep it that way. A "faster" protocol that passed a struct
/// across would be giving up the only thing this process is for.</para>
///
/// <para>Prior art: <b>steamshim</b> by Ryan C. Gordon, which solves this same
/// problem the same way for C and C++ games. Its design is the design here; none
/// of its code is, because both halves of it are C and both halves of this are
/// C#. <see href="https://github.com/icculus/steamshim"/></para>
///
/// <para>Runtime strings stay plain ASCII, as in the game: they end up in a log
/// read by whatever is to hand, and a stray em dash arriving as mojibake makes a
/// diagnostic look like a bug.</para>
/// </remarks>
internal static class Program
{
    private const string Dll = "steam_api64.dll";

    /// <summary>The ISteamUserStats interface pointer, once we have one.</summary>
    private static IntPtr _stats;

    /// <summary>
    /// ISteamApps, which is who knows what downloadable content this player has.
    /// </summary>
    /// <remarks>
    /// Optional in a way <see cref="_stats"/> is not. Without it the game is
    /// told every pack is unowned, which hides content that was paid for -- bad,
    /// but survivable and visible. Without stats there are no achievements at
    /// all, which is why that one refuses to start and this one does not.
    /// </remarks>
    private static IntPtr _apps;

    /// <summary>
    /// Where replies go: standard output, and nothing else ever.
    /// </summary>
    /// <remarks>
    /// <b>The choice of stream is not arbitrary.</b> Steamworks prints chatter of
    /// its own the moment it initialises — the breakpad AppID line, the cached
    /// Steam ID — and it prints them to <b>stderr</b>. Verified by running this
    /// with each stream discarded in turn. So stdout is ours alone and stays
    /// clean, and the game leaves stderr unredirected so Valve can talk into a
    /// handle nobody is listening to.
    /// </remarks>
    private static StreamWriter _out = StreamWriter.Null;

    private static int Main()
    {
        // Explicit UTF-8 without a BOM on both pipes. The default depends on the
        // console code page, and there is no console here — pinning it means the
        // two processes cannot disagree about bytes.
        var encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        _out = new StreamWriter(Console.OpenStandardOutput(), encoding) { AutoFlush = false };
        using var input = new StreamReader(Console.OpenStandardInput(), encoding);

        if (Resolve() is { } reason)
        {
            // No Steam, and that is a perfectly ordinary answer: the game is a
            // desktop widget that must run the same handed to someone in a zip.
            // Say why, then leave rather than idle — a process sitting on 30 MB
            // to discard commands nobody can fulfil is just rude.
            Reply($"down {reason}");
            return 0;
        }

        Reply("up");

        // stdin is read on its own thread so the main one is never blocked in
        // ReadLine while Steam's callbacks go unpumped. Everything that touches
        // Steamworks stays on the main thread; this thread only ferries strings.
        var queue = new BlockingCollection<string>(new ConcurrentQueue<string>());
        var reader = new Thread(() => Read(input, queue))
        {
            IsBackground = true,
            Name = "stdin",
        };
        reader.Start();

        while (true)
        {
            // The timeout is the callback clock. Valve wants RunCallbacks at
            // least once a frame in a game; for stats and achievements alone,
            // ten times a second is generous and costs nothing measurable.
            if (queue.TryTake(out var line, 100))
            {
                Execute(line);
            }
            else if (queue.IsCompleted)
            {
                // stdin hit EOF, which is how the game says goodbye — and also
                // how we find out it died without saying anything.
                break;
            }

            SteamAPI_RunCallbacks();
        }

        SteamAPI_Shutdown();
        return 0;
    }

    /// <summary>Pull lines off stdin until the far end closes it.</summary>
    private static void Read(StreamReader input, BlockingCollection<string> queue)
    {
        try
        {
            while (input.ReadLine() is { } line)
            {
                queue.Add(line);
            }
        }
        catch
        {
            // A broken pipe is the parent going away, which is not an error;
            // it is the same event as EOF and gets the same handling.
        }
        finally
        {
            queue.CompleteAdding();
        }
    }

    /// <summary>
    /// Bring Steam up. Returns null on success, or why not.
    /// </summary>
    /// <remarks>
    /// The file check comes first deliberately. Letting the P/Invoke throw
    /// <see cref="DllNotFoundException"/> would work, but a missing DLL is a
    /// shipping mistake worth naming rather than a stack trace worth catching.
    /// </remarks>
    private static string? Resolve()
    {
        if (!File.Exists(Path.Combine(AppContext.BaseDirectory, Dll)))
        {
            return $"{Dll} not present beside the shim";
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
                return $"init failed ({Explain(result)}): {Ascii(reason)}";
            }

            _stats = SteamAPI_SteamUserStats_v013();
            if (_stats == IntPtr.Zero)
            {
                SteamAPI_Shutdown();
                return "up, but ISteamUserStats is null: stats and achievements unavailable";
            }

            // Not fatal, and not reported. A null here costs the game its DLC
            // answers and nothing else, and the "up" it is about to be sent is
            // still true of everything the game mainly wants Steam for.
            _apps = SteamAPI_SteamApps_v008();

            return null;
        }
        catch (Exception e)
        {
            // A missing entry point means the shipped DLL is a different SDK
            // version than this code expects. Worth saying rather than crashing
            // over a feature nobody asked for.
            return $"{e.GetType().Name}: {e.Message}";
        }
    }

    /// <summary>
    /// The whole protocol.
    /// </summary>
    /// <remarks>
    /// <para>Space-delimited because Steam's own API names are
    /// <c>[A-Za-z0-9_]</c> by convention and cannot contain one — see
    /// STEAM-ACHIEVEMENTS.md. The game validates before sending; this validates
    /// again by simply not matching, because a shim that trusted its input would
    /// be the one place a malformed line could take the game's Steam integration
    /// down with it.</para>
    ///
    /// <para>Unknown verbs are ignored rather than reported. The two halves ship
    /// together and always agree, so an unknown verb means a mixed pair of
    /// binaries, and refusing to run would turn a cosmetic mismatch into a dead
    /// achievement system.</para>
    /// </remarks>
    private static void Execute(string line)
    {
        var part = line.Split(' ');

        switch (part[0])
        {
            // Set a stat. In memory only; "flush" is what persists it.
            case "stat" when part.Length == 3 && int.TryParse(part[2], out var value):
                SteamAPI_ISteamUserStats_SetStatInt32(_stats, part[1], value);
                break;

            // Unlock an achievement. In memory, and idempotent, so re-awarding
            // something already earned is free -- which is what makes the game's
            // reconcile pass over the whole list on load the right design.
            case "ach" when part.Length == 2:
                SteamAPI_ISteamUserStats_SetAchievement(_stats, part[1]);
                break;

            // A progress toast without unlocking anything. Cosmetic, stores
            // nothing.
            case "prog" when part.Length == 4
                && uint.TryParse(part[2], out var current)
                && uint.TryParse(part[3], out var target):
                SteamAPI_ISteamUserStats_IndicateAchievementProgress(_stats, part[1], current, target);
                break;

            // The only question the game asks. Answered even when the lookup
            // fails, because the game is waiting on a line and silence would
            // cost it the whole timeout.
            case "get" when part.Length == 2:
                var got = SteamAPI_ISteamUserStats_GetAchievement(_stats, part[1], out var achieved) && achieved;
                Reply($"is {part[1]} {(got ? 1 : 0)}");
                break;

            // Does this player have this piece of downloadable content, and is
            // it on disk? BIsDlcInstalled rather than BIsSubscribedApp: owning
            // it is the storefront's question, and the game's is whether the
            // art it is about to draw is actually there.
            //
            // Answered even when ISteamApps is null or the id will not parse,
            // for the same reason "get" is -- the game is blocked on a line,
            // and silence costs it the whole timeout to learn nothing.
            case "dlc" when part.Length == 2:
                var owns = _apps != IntPtr.Zero
                    && uint.TryParse(part[1], out var app)
                    && app != 0
                    && SteamAPI_ISteamApps_BIsDlcInstalled(_apps, app);
                Reply($"owns {part[1]} {(owns ? 1 : 0)}");
                break;

            // The expensive one, and the rate-limited one. Valve's guidance is a
            // call frequency on the order of minutes rather than seconds, and
            // excess calls fail rather than queue. The game owns that throttle;
            // this just does as it is told.
            case "flush":
                SteamAPI_ISteamUserStats_StoreStats(_stats);
                break;
        }
    }

    /// <summary>Write one line back and push it out of the pipe immediately.</summary>
    /// <remarks>
    /// Flushed on every line rather than left to the buffer. There are perhaps a
    /// dozen of these in a session, and the game blocks on one of them.
    /// </remarks>
    private static void Reply(string line)
    {
        try
        {
            _out.Write(line);
            _out.Write('\n');
            _out.Flush();
        }
        catch
        {
            // The parent is gone. The stdin thread is about to notice too.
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
        var text = end <= 0 ? "(no detail)" : Encoding.UTF8.GetString(buffer, 0, end);

        // One line in, one line out. A reason string with a newline in it would
        // desynchronise the protocol, and Valve's are not contractually free of
        // one.
        return text.Replace('\r', ' ').Replace('\n', ' ');
    }

    // ------------------------------------------------------------------------
    //  The flat C API. Verified present in steam_api64.dll, FileVersion
    //  10.51.08.25, which is the version this is written against.
    //
    //  Moved here from the game's Steam.cs unchanged. These declarations
    //  are the entire reason this process exists: they are what may not appear
    //  in a GPL-3 binary, and now they do not.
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
    /// Version-stamped like the stats accessor above, and carrying the same
    /// warning: Valve bumps the number when the interface changes, so a much
    /// newer SDK dropped into the depot can turn this into a null
    /// pointer and every pack into an unowned one.
    /// </remarks>
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr SteamAPI_SteamApps_v008();

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool SteamAPI_ISteamApps_BIsDlcInstalled(IntPtr self, uint appID);
}
