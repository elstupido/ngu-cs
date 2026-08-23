using System.Diagnostics;
using System.IO;
using System.Text;

namespace Ngu;

/// <summary>
/// The Steamworks API, at arm's length — or nothing at all.
/// </summary>
/// <remarks>
/// <para><b>There is no Steamworks in this file, and there must never be.</b>
/// ngu links The Powder Toy and is therefore GPL-3.0-or-later, and GPL-3 does
/// not permit a combined work with Valve's proprietary <c>steam_api64.dll</c>.
/// So the P/Invokes this class used to hold now live in a separate
/// program, <c>ngu-steam.exe</c>, under a separate licence, and everything below
/// is a client for a pipe. Two programs exchanging newline-delimited text are
/// two programs. See <c>shim/README.md</c> for the argument in full.</para>
///
/// <para>That is a licence constraint expressed as an architecture, which means
/// it is not free to ignore later. Adding a <c>DllImport</c> here to save a
/// round trip would quietly undo the whole thing.</para>
///
/// <para><b>Everything here is optional at runtime.</b> The same build has to run
/// under Steam and as a folder handed to somebody with no Steam installed, so the
/// gate is whether <c>ngu-steam.exe</c> is sitting next to the executable. No
/// shim, no Steam, no complaints: every call becomes a no-op and the game neither
/// knows nor cares. The portable build simply omits it.</para>
///
/// <para><b>Nothing here blocks except <see cref="Awarded"/>.</b> The shim is
/// launched and then written to; commands sent before it has finished bringing
/// Steam up wait in the pipe buffer and run in order the moment it starts
/// reading. There is deliberately no handshake to wait on, because
/// <see cref="Start"/> is called during window construction and a widget must not
/// spend the user's first frame waiting on a store.</para>
///
/// <para>Runtime strings here stay plain ASCII on purpose. They end up in a log
/// file that gets read by whatever is to hand, and a stray em dash coming back as
/// mojibake makes a diagnostic look like a bug.</para>
/// </remarks>
internal static class Steam
{
    /// <summary>The other half. Beside the game, or not shipped at all.</summary>
    private const string Shim = "ngu-steam.exe";

    /// <summary>
    /// How long <see cref="Awarded"/> will wait for the shim to answer.
    /// </summary>
    /// <remarks>
    /// Generous for a round trip through a pipe to a process that answers off a
    /// dictionary lookup, and short enough that a wedged shim cannot be felt as a
    /// dropped frame. The fallback is "not awarded", which is also what the whole
    /// class returns when Steam is absent, so a timeout degrades to the ordinary
    /// no-Steam path rather than to anything new.
    /// </remarks>
    private static readonly TimeSpan AskTimeout = TimeSpan.FromMilliseconds(250);

    /// <summary>How long <see cref="Stop"/> waits before it stops being polite.</summary>
    private static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(2);

    private static volatile bool _running;
    private static volatile string _status = "not started";

    /// <summary>Did Steam actually come up? False is a perfectly good answer.</summary>
    public static bool Running => _running;

    /// <summary>Why Steam is or is not running. Diagnostics only.</summary>
    public static string Status => _status;

    private static Process? _shim;
    private static StreamWriter? _writer;

    /// <summary>Set by <see cref="Stop"/> so the reader does not report a goodbye as a death.</summary>
    private static volatile bool _stopping;

    /// <summary>Serialises writes into the pipe. Stats can be set from any thread.</summary>
    private static readonly Lock Gate = new();

    /// <summary>Holds <see cref="Awarded"/> to one outstanding question at a time.</summary>
    /// <remarks>
    /// The protocol has no request ids because it does not need them: this lock
    /// is what guarantees there is only ever one answer in flight, which is
    /// cheaper than correlating and a great deal easier to read. The reader
    /// thread deliberately does <b>not</b> take this lock — it publishes through
    /// <see cref="_answer"/> and <see cref="Replied"/> instead, because a reader
    /// that waited on a lock held by a thread waiting on the reader is the one
    /// deadlock this design could have.
    /// </remarks>
    private static readonly Lock AskGate = new();

    private static readonly ManualResetEventSlim Replied = new(false);
    private static volatile string? _answer;

    /// <summary>
    /// Set once the shim has said its first word, whichever word that was.
    /// </summary>
    /// <remarks>
    /// "up" and "down" are equally good answers here: both mean the question
    /// has been settled and a caller can stop waiting. It is also set without
    /// any shim at all -- a missing executable, a refused start -- so the
    /// portable build never waits for a process that was never going to exist.
    /// </remarks>
    private static readonly ManualResetEventSlim Settled = new(false);

    /// <summary>
    /// How long <see cref="Settle"/> gives the shim to say something.
    /// </summary>
    /// <remarks>
    /// Generous, because it is paid at most once and only when a shim really
    /// was started: it spawns, initialises Steamworks and answers before it
    /// does anything else, which is tens of milliseconds on a machine where
    /// Steam is already running. The cap is there for the machine where it is
    /// not -- a shim wedged inside Valve's init should cost the widget a beat
    /// on startup, not the whole launch.
    /// </remarks>
    private static readonly TimeSpan SettleTimeout = TimeSpan.FromSeconds(3);

    /// <summary>
    /// Wait for the shim's first word, and report whether Steam came up.
    /// </summary>
    /// <remarks>
    /// <para>For the one caller that cannot use a "not yet" -- see
    /// <c>Pack.Resolve</c>, which decides what the player owns and would
    /// otherwise ask before there was anybody to answer, and quietly get the
    /// wrong answer from a fallback rule meant for a different situation.</para>
    ///
    /// <para>Everything else should read <see cref="Running"/> and accept that
    /// it is false for the first moment of a session. Achievements are
    /// reconciled from the save and pushed at Steam whenever it turns up, so
    /// nothing else in the game has a question it must have answered now.</para>
    /// </remarks>
    public static bool Settle()
    {
        Settled.Wait(SettleTimeout);
        return _running;
    }

    /// <summary>Bring the shim up if it is there to be brought up.</summary>
    public static void Start()
    {
        var exe = Path.Combine(AppContext.BaseDirectory, Shim);

        // The file check comes first deliberately. Letting Process.Start throw
        // would work, but the overwhelmingly common case for this game is "no
        // Steam", and that case should not cost an exception on every launch.
        if (!File.Exists(exe))
        {
            Update($"{Shim} not present, running without Steam");
            Settled.Set();
            return;
        }

        try
        {
            var info = new ProcessStartInfo(exe)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,

                // Standard error is deliberately NOT redirected, and that is
                // load-bearing. Steamworks writes its own chatter there without
                // being asked -- "Setting breakpad minidump AppID", a cached
                // Steam ID -- which is exactly why the protocol lives on stdout
                // instead, verified by running the shim with each stream
                // discarded in turn. Redirecting stderr as well would hand the
                // shim a pipe nobody drains, and Steamworks would wedge on a
                // full buffer the moment it had more than four kilobytes to say.
                // Left alone it inherits this process's stderr, which for a
                // windowed app is an invalid handle and swallows the lot.
                // Pinned rather than inherited from the console code page, of
                // which there is none. Both ends name the same encoding so
                // neither can be surprised by the other's bytes.
                StandardInputEncoding = new UTF8Encoding(false),
                StandardOutputEncoding = new UTF8Encoding(false),
                WorkingDirectory = AppContext.BaseDirectory,
            };

            var shim = Process.Start(info);
            if (shim is null)
            {
                Update("shim would not start");
                Settled.Set();
                return;
            }

            _shim = shim;
            _writer = shim.StandardInput;
            _stopping = false;
            Update("shim started");

            new Thread(() => Listen(shim.StandardOutput))
            {
                IsBackground = true,
                Name = "steam-shim",
            }.Start();
        }
        catch (Exception e)
        {
            Update($"{e.GetType().Name}: {e.Message}");
            Settled.Set();
        }
    }

    /// <summary>
    /// Read the shim's side of the conversation until it stops talking.
    /// </summary>
    /// <remarks>
    /// End of stream is the only death detection this class needs, and it is
    /// free: the pipe closes when the shim exits, however it exits. That is why
    /// <see cref="Pump"/> does not have to check.
    /// </remarks>
    private static void Listen(StreamReader output)
    {
        try
        {
            while (output.ReadLine() is { } line)
            {
                Handle(line);
            }
        }
        catch
        {
            // A broken pipe is the shim going away, which is the same event as
            // end of stream and gets the same handling.
        }

        _running = false;
        _writer = null;

        // Release anyone waiting on an answer that is now never coming.
        Replied.Set();

        if (!_stopping)
        {
            // It left on its own. Most likely Steam was not running, which the
            // shim reports and then exits over rather than idling on a runtime
            // to discard commands nobody can fulfil.
            Update(_status is "shim started" ? "shim exited without a word" : _status);
        }

        // Whatever happened, nobody is coming. A waiter must not sit out the
        // whole timeout for a process that has already gone.
        Settled.Set();
    }

    private static void Handle(string line)
    {
        if (line == "up")
        {
            _running = true;
            Update("up");
            Settled.Set();
        }
        else if (line.StartsWith("down ", StringComparison.Ordinal))
        {
            _running = false;
            Update(line[5..]);
            Settled.Set();
        }
        else if (line.StartsWith("is ", StringComparison.Ordinal))
        {
            _answer = line[3..];
            Replied.Set();
        }
        else if (line.StartsWith("owns ", StringComparison.Ordinal))
        {
            _answer = line[5..];
            Replied.Set();
        }
    }

    /// <summary>Write one command. Never throws, never blocks on the far end.</summary>
    private static bool Send(string line)
    {
        var writer = _writer;
        if (writer is null)
        {
            return false;
        }

        try
        {
            lock (Gate)
            {
                writer.Write(line);
                writer.Write('\n');
                writer.Flush();
            }
            return true;
        }
        catch
        {
            // The shim is gone. Listen is about to notice, or already has; a
            // dead Steam integration is not worth an exception reaching a game
            // loop.
            return false;
        }
    }

    /// <summary>
    /// Whether a name can cross the wire as-is.
    /// </summary>
    /// <remarks>
    /// The protocol is space-delimited and newline-terminated, which is safe
    /// because Steam's API names are <c>[A-Za-z0-9_]</c> by convention — see
    /// STEAM-ACHIEVEMENTS.md §2.1. This checks rather than trusts, because the
    /// cost of being wrong is a desynchronised pipe rather than a rejected call,
    /// and that is the kind of bug that looks like Steam being flaky.
    /// </remarks>
    private static bool Sendable(string name) =>
        !string.IsNullOrEmpty(name) && !name.AsSpan().ContainsAny(' ', '\r', '\n');

    /// <summary>
    /// Let Steam run its callbacks.
    /// </summary>
    /// <remarks>
    /// <b>Intentionally empty.</b> The shim owns Steam's callback pump and runs
    /// it on its own clock, ten times a second, because it is the process that
    /// holds the API. The call site stays because it is the honest place to
    /// document that boundary, and because it is the hook to use if the shim ever
    /// needs the game's frame clock for something.
    /// </remarks>
    public static void Pump()
    {
    }

    /// <summary>
    /// Set a stat. In memory only; <see cref="Flush"/> is what persists it.
    /// </summary>
    public static void SetStat(string name, int value)
    {
        if (Sendable(name))
        {
            Send($"stat {name} {value}");
        }
    }

    /// <summary>
    /// Unlock an achievement. In memory only, and idempotent, so re-awarding
    /// something already earned is free. That is what makes a reconcile pass over
    /// the whole list on load the right design.
    /// </summary>
    public static void Award(string apiName)
    {
        if (Sendable(apiName))
        {
            Send($"ach {apiName}");
        }
    }

    /// <summary>
    /// Ask Steam whether an achievement is already unlocked.
    /// </summary>
    /// <remarks>
    /// The one call that waits, because it is the one call with an answer. It is
    /// off any hot path by design — the save decides who is earned, and Steam is
    /// a projection of the save that is never asked what it thinks (see
    /// <c>MainWindow.Reconcile</c>). Keep it that way and the quarter second
    /// worst case never lands on a frame.
    /// </remarks>
    public static bool Awarded(string apiName)
    {
        if (!_running || !Sendable(apiName))
        {
            return false;
        }

        lock (AskGate)
        {
            _answer = null;
            Replied.Reset();

            if (!Send($"get {apiName}") || !Replied.Wait(AskTimeout))
            {
                return false;
            }

            var part = _answer?.Split(' ');
            return part is { Length: 2 } && part[0] == apiName && part[1] == "1";
        }
    }

    /// <summary>
    /// Does this player have the DLC with this app id, and is it on disk?
    /// </summary>
    /// <remarks>
    /// <para>The second question the game asks, and the second one that waits.
    /// It is asked once per pack at startup and never again -- see
    /// <c>Pack.Resolve</c> -- so the quarter second worst case lands while the
    /// widget is still being built rather than on a frame.</para>
    ///
    /// <para>False whenever there is nothing to ask: no shim, no Steam, or no
    /// app id yet. Unowned is the safe answer, because it hides content rather
    /// than granting it, and off Steam the question is answered a different way
    /// entirely.</para>
    /// </remarks>
    public static bool OwnsDlc(uint appId)
    {
        if (!_running || appId == 0)
        {
            return false;
        }

        var wanted = appId.ToString(System.Globalization.CultureInfo.InvariantCulture);

        lock (AskGate)
        {
            _answer = null;
            Replied.Reset();

            if (!Send($"dlc {wanted}") || !Replied.Wait(AskTimeout))
            {
                return false;
            }

            // The id is checked back, not assumed. A reply left over from an
            // ask that already timed out could be what woke this one, and
            // answering the wrong question with a yes would hand somebody
            // content they did not buy.
            var part = _answer?.Split(' ');
            return part is { Length: 2 } && part[0] == wanted && part[1] == "1";
        }
    }

    /// <summary>
    /// Show a progress toast without unlocking anything. Purely cosmetic, and
    /// stores no state.
    /// </summary>
    public static void ShowProgress(string apiName, uint current, uint target)
    {
        if (Sendable(apiName))
        {
            Send($"prog {apiName} {current} {target}");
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
    public static void Flush() => Send("flush");

    /// <summary>
    /// Say goodbye, and mean it.
    /// </summary>
    /// <remarks>
    /// Closing stdin is the whole protocol for shutdown: the shim reads end of
    /// stream, calls <c>SteamAPI_Shutdown</c> and exits on its own. That also
    /// means an ungraceful death of the game — a crash, a kill — shuts Steam down
    /// correctly too, because the pipe closes either way. There are no orphans to
    /// leave behind.
    /// </remarks>
    public static void Stop()
    {
        _stopping = true;

        var shim = _shim;
        var writer = _writer;
        _shim = null;
        _writer = null;
        _running = false;

        if (shim is null)
        {
            return;
        }

        try
        {
            writer?.Close();
            if (!shim.WaitForExit((int)StopTimeout.TotalMilliseconds))
            {
                shim.Kill(entireProcessTree: true);
            }
        }
        catch
        {
            // Already gone, or never really there.
        }
        finally
        {
            shim.Dispose();
        }

        Update("shut down");
    }

    /// <summary>Set the status and write it down, in that order.</summary>
    private static void Update(string status)
    {
        _status = status;
        Note(status);
    }

    /// <summary>
    /// Record how Steam went, beside the save file.
    /// </summary>
    /// <remarks>
    /// A widget with no console, no title bar and no error surface needs
    /// somewhere to say "the DLL you shipped is a different SDK version than the
    /// shim expects". Otherwise that failure is invisible, and indistinguishable
    /// from Steam simply being absent. One line, overwritten each time it
    /// changes — so what is left at the end is the last thing that was true.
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
}
