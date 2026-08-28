using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Numerics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Ngu;

public partial class MainWindow : Window
{
    /// <summary>
    /// The number, exactly, and shifted left by <see cref="Shift"/> bits.
    /// </summary>
    /// <remarks>
    /// <para><see cref="BigInteger"/> is in the base class library, so it costs
    /// no dependency and has no ceiling — a <c>double</c> reaches infinity inside
    /// a day of play and stays there, which for a game about a number going up is
    /// fatal rather than merely imprecise.</para>
    ///
    /// <para>The shift is what allows a slow opening. Growth is
    /// <c>v += v / divisor</c>, and at a pace slow enough to watch, the divisor is
    /// around twenty thousand — so at a value of a hundred that division is
    /// <b>zero</b> and the number never moves at all. The old formula carried a
    /// <c>+ Base</c> term for exactly this reason, and because <c>Base</c> cannot
    /// be less than one per tick it imposed a floor of sixty a second, which is
    /// far too fast to see a digit change.</para>
    ///
    /// <para>Keeping the fraction below the ones column removes the floor without
    /// giving up exactness: this is still integer arithmetic and every displayed
    /// digit is real, rather than a continuous model multiplying by an irrational
    /// and dressing the rounding noise up as score.</para>
    /// </remarks>
    private BigInteger _scaled = BigInteger.One << Shift;

    /// <summary>
    /// The odometer: the number that never resets, shifted like
    /// <see cref="_scaled"/> so the two can move in the same integer steps.
    /// </summary>
    /// <remarks>
    /// Zero means it does not exist yet. The first prestige births it at the
    /// number's full value — everything climbed so far — and from then on
    /// <see cref="Grow"/> feeds it exactly the increments the number earns, so
    /// it records every step the number ever takes while prestige takes nothing
    /// back off it. It is deliberately <b>not</b> "the number had it never been
    /// reset": it grows by the number's gains, not at its own compounding pace,
    /// which is what makes it an odometer rather than a second game.
    /// </remarks>
    private BigInteger _odometerScaled = BigInteger.Zero;

    /// <summary>
    /// Bits of fraction carried below the number. Enough that the smallest
    /// increment anywhere on the curve is still comfortably non-zero at a value
    /// of one, which is where the divisor is largest relative to the number.
    /// </summary>
    private const int Shift = 32;

    /// <summary>The number as shown.</summary>
    private BigInteger Value => _scaled >> Shift;

    private const double TickHz = 60.0;

    /// <summary>log10(2), for reading a size off a bit length.</summary>
    private const double LogTwo = 0.30102999566398;

    /// <summary>
    /// Nominal glyph size. The Viewbox scales whatever this produces to fill the
    /// widget, so this only sets the resolution the text is laid out at.
    /// </summary>
    private const double GlyphSize = 96;

    /// <summary>Seconds for the rollover flare to fade.</summary>
    private const double FlareDecay = 0.7;

    private readonly DispatcherTimer _timer = new(DispatcherPriority.Render);

    /// <summary>Cancelled when the widget is closing, for work nobody is waiting on.</summary>
    /// <remarks>
    /// Stops the thumbnail prewarm queueing more decodes. It cannot stop one
    /// already inside Media Foundation, and does not try — see the note on
    /// <c>Decode.Start</c> about a shutdown racing a reader.
    /// </remarks>
    private readonly CancellationTokenSource _shutdown = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Glyphs _glyphs;
    private Palette _palette = Palette.Default;
    private Difficulty _difficulty = Difficulty.Default;

    /// <summary>
    /// The naming system the magnitudes read in. A player choice like
    /// difficulty, not a property of the number: the number is the same number
    /// in every tongue.
    /// </summary>
    private Notation _notation = Notation.Short;

    /// <summary>
    /// What the window is made of, from clear through to solid.
    /// </summary>
    /// <remarks>
    /// <para>A player choice like the notation, and the only one that changes
    /// what the widget is rather than what it says.</para>
    ///
    /// <para>Tinted by default. Clear was the first answer — a thing that lives
    /// on a desktop all day should not be in the way — but it puts the digits
    /// against whatever wallpaper happens to be under them, and every skin ships
    /// a tint picked to suit its own art. Sheet honours that tint's alpha and
    /// costs no blur, so the number arrives with something behind it and the
    /// widget still reads as an object rather than as loose digits. Clear is one
    /// click away for anyone who preferred it.</para>
    ///
    /// <para>Only the opening position: a save that names a glass wins, so this
    /// moves fresh installs and the saves written before the setting existed,
    /// and leaves anyone who has chosen alone.</para>
    /// </remarks>
    private Glass _glass = Glass.Sheet;

    /// <summary>Skins owned, prestiges counted, unlocks banked.</summary>
    private Progression _progress = Progression.Restore(null, null);

    private double _last;

    /// <summary>1 the moment the number gains a digit, decaying to 0.</summary>
    private double _rollover;

    /// <summary>Showing every digit rather than the summary.</summary>
    private bool _expanded;

    /// <summary>Showing the time rather than the number.</summary>
    private bool _clockMode;

    /// <summary>Showing what the machine is playing rather than the number.</summary>
    private bool _scopeMode;

    /// <summary>
    /// The ear on the system's audio, or null when the scope is off.
    /// </summary>
    /// <remarks>
    /// Opened on demand and closed again on the way out, rather than held for
    /// the life of the process. Holding it means holding a loopback client on
    /// the default endpoint, and a widget that sits on the desktop all day
    /// should not be listening to the speakers all day to draw a line nobody
    /// has asked to see.
    /// </remarks>
    private Listen? _ears;

    /// <summary>The window of audio being drawn, sized to the scope's width.</summary>
    private float[] _wave = [];

    /// <summary>
    /// Where the beat is. Lives exactly as long as the ear does: it integrates
    /// a score over time, and there is nothing to integrate while nothing is
    /// listening.
    /// </summary>
    private Pulse? _pulse;

    /// <summary>
    /// How the surge feels, re-read from a file while the widget runs.
    /// </summary>
    /// <remarks>
    /// Held for the life of the window rather than with the ear, so an edit
    /// made while the surge is off is already in force when it comes back on.
    /// </remarks>
    private readonly Tuning _tune = new();

    /// <summary>
    /// MilkDrop, behind the number, when somebody has asked for it.
    /// </summary>
    /// <remarks>
    /// <para>Null until the mode comes on, and null again the moment it goes
    /// off. Everything expensive about it — the control, the browser, a couple
    /// of hundred megabytes — is built in <see cref="Milk.Start"/> and
    /// destroyed in <see cref="Milk.Stop"/>, so the widget only carries a
    /// visualiser while it is showing one.</para>
    ///
    /// <para>It replaced a pond simulated here on the CPU, and the reason is
    /// worth keeping: the pond was a good effect that could only ever be one
    /// effect, and tuning it was tuning a single look rather than building
    /// something looks could run on. MilkDrop already is that, and its presets
    /// already exist in their thousands.</para>
    /// </remarks>
    private Milk? _milk;

    /// <summary>
    /// The Powder Toy, behind the number, when somebody has asked for it.
    /// </summary>
    /// <remarks>
    /// <para>Built and destroyed on demand exactly as <see cref="_milk"/> is,
    /// and for the same reason: a simulation stepping sixty times a second is
    /// not something a widget that is only counting should be carrying.</para>
    ///
    /// <para><b>Not on the music button's ring, on purpose.</b> The scope
    /// styles and the skin surge are all things the widget does <i>with what it
    /// hears</i>, and the powder hears nothing — it is a physics sandbox, and
    /// it would run the same in silence. Putting it on that ring would make the
    /// music control switch on something with no opinion about music. It lives
    /// on the body's own menu instead, where the question is what is behind the
    /// number rather than what the number is listening to.</para>
    ///
    /// <para>Only ever one visualiser at a time: see <see cref="SetPowder"/>,
    /// which takes the other one off first.</para>
    /// </remarks>
    private Powder? _powder;

    /// <summary>The powder was on when the save was written, and there was no
    /// visual tree to put it back into yet.</summary>
    private bool _wantPowder;

    /// <summary>
    /// Listening, but leaving the number alone — the skin surges on the beat
    /// and nothing else changes.
    /// </summary>
    /// <remarks>
    /// The last stop on the chrome squiggle's ring, after the two scope
    /// styles. That placement is the whole opt-in: the widget listens exactly
    /// when the squiggle is off its rest position, so a player who never
    /// presses it never has a capture opened on their speakers, and one who
    /// wants the skin to move does not have to give up looking at the number
    /// to get it.
    /// </remarks>
    private bool _pulseSkin;

    /// <summary>
    /// Where a left press landed, and whether it has turned into a drag yet.
    /// </summary>
    /// <remarks>
    /// A press and a drag share one button, so they have to be told apart by
    /// distance. <see cref="Window.DragMove"/> hands control to a modal OS drag
    /// loop that swallows the release, so calling it on mouse-down — which is
    /// what this did first — makes a plain click indistinguishable from a
    /// zero-distance drag, and the number can never be clicked at all.
    /// </remarks>
    private Point? _pressed;
    private bool _dragging;

    private const double DragThreshold = 4.0;

    private readonly DropShadowEffect _flare = new()
    {
        BlurRadius = 36,
        ShadowDepth = 0,
        Opacity = 0,
    };

    public MainWindow()
    {
        InitializeComponent();

        _glyphs = new Glyphs(Digits);
        Digits.Effect = _flare;

        // Optional, and silent when absent — see Steam. A widget must not care
        // whether it was launched from a store.
        //
        // First, because the restore below asks what this player owns and Steam
        // is who knows. Nothing in Steam's own startup wants the window to
        // exist; it finds a DLL or it does not.
        Steam.Start();

        // Which packs are in hand, asked once and held for the session. Between
        // Steam coming up and the save being read, because a save that names a
        // skin from a refunded pack must not be able to put it back on.
        Pack.Resolve();

        // Before the window is shown, so the restored skin is the one
        // SourceInitialized goes on to apply and the widget never appears in the
        // wrong place and then jumps.
        Restore();

        // Before the star is marked, because a credit earned here has to be
        // lit by it.
        if (Reconcile() > 0)
        {
            SaveInBackground();
        }

        // What the eager watch below starts from: the opening pair are settled
        // for this save already, so it only has to care about the next decade.
        _eager = Achievement.AnyEager(_progress.IsEarned);
        _watched = HighWater();

        RaiseSplash();
        ApplyMode();
        BuildMenu();
        MarkPrestige();

        // Covers signing out and shutting down, which do not always come through
        // as an ordinary close.
        if (Application.Current is { } app)
        {
            app.SessionEnding += (_, _) => Saves.Write(Snapshot());
        }

        SourceInitialized += (_, _) =>
        {
            Dress();
            ApplyPalette();

            // Windows can take the chrome away again without asking. Nothing
            // else in the window notices, so the hook is the only warning.
            if (PresentationSource.FromVisual(this) is HwndSource hooked)
            {
                hooked.AddHook(Chrome);
            }

            WatchTheDesktop();
        };

        // The startup case, and the one that actually gets seen: a widget parked
        // on a monitor at a different scale than the primary is created, dressed,
        // and *then* moved onto it, which is a DPI change arriving after
        // SourceInitialized has already done its work. Dressing once more when
        // the first frame is on screen is what makes a cold start on the 100%
        // monitor look like a cold start on the 125% one.
        ContentRendered += (_, _) => Redress();
        ContentRendered += (_, _) => Prewarm();

        _timer.Interval = TimeSpan.FromSeconds(1.0 / TickHz);
        _timer.Tick += Tick;
        _timer.Start();
    }

    // ========================================================================
    //  The startup splash
    // ========================================================================

    /// <summary>
    /// The studio card is up and the number's views are keeping off the stage.
    /// Set once, before the first frame, and cleared once, when the first art
    /// has landed — nothing raises it again.
    /// </summary>
    private bool _splashing;

    /// <summary>
    /// Seconds the splash holds even when the decode beats it, measured from
    /// launch.
    /// </summary>
    /// <remarks>
    /// The decode this covers takes a fifth of a second on a warm machine, and
    /// a card that appears for a fifth of a second is not a splash, it is a
    /// flicker — the one thing worse than the type-to-art snap it exists to
    /// hide. Long enough to be read as deliberate, short enough that nobody
    /// waits on it: the number is already growing underneath.
    /// </remarks>
    private const double SplashLeast = 1.2;

    /// <summary>Seconds the splash takes to fade off the stage.</summary>
    private const double SplashFade = 0.45;

    /// <summary>
    /// Put the studio card on the stage, if this launch has a decode worth
    /// covering.
    /// </summary>
    /// <remarks>
    /// <para>Skipped entirely when the restored skin has no art: the type the
    /// splash would be hiding is the final look, so there is nothing to cover
    /// and the number should simply be there, the way it always was.</para>
    ///
    /// <para>The logo is loose content like the digit art, not a baked
    /// resource, so it is loaded by hand and a missing file falls back to the
    /// wordmark — the same degradation the digits have always had, applied to
    /// the studio's name.</para>
    /// </remarks>
    private void RaiseSplash()
    {
        if (string.IsNullOrEmpty(_palette.Art))
        {
            return;
        }

        _splashing = true;
        Splash.Visibility = Visibility.Visible;

        try
        {
            var path = Path.Combine(AppContext.BaseDirectory, "Assets", "splash.png");
            if (File.Exists(path))
            {
                var logo = new BitmapImage();
                logo.BeginInit();
                logo.UriSource = new Uri(path);
                logo.CacheOption = BitmapCacheOption.OnLoad;
                logo.EndInit();
                logo.Freeze();

                SplashLogo.Source = logo;
                SplashLogo.Visibility = Visibility.Visible;
                SplashMark.Visibility = Visibility.Collapsed;
            }
        }
        catch
        {
            // A splash is not worth an exception. The wordmark stands in.
        }
    }

    /// <summary>
    /// Fade the card off and hand the stage to the number.
    /// </summary>
    /// <remarks>
    /// The number's views come back before the fade begins, so the splash
    /// dissolves into a number already ticking — a crossfade rather than a
    /// blackout. The visibility flip waits for the animation because a
    /// collapsed element stops rendering mid-fade.
    /// </remarks>
    private void DropSplash()
    {
        if (!_splashing)
        {
            return;
        }

        _splashing = false;
        ApplyMode();

        // The visualiser is restored here rather than where the save is read,
        // because it needs a visual tree to be built into and there is not one
        // yet at that point. Without this the mode comes back on from the save
        // as far as everything else is concerned -- the ear opens, the digits
        // pulse -- and the one thing nobody built is the visualiser itself.
        if (_pulseSkin && _milk is null)
        {
            Pour();
        }
        else if (_wantPowder && _powder is null)
        {
            SetPowder(true);
        }

        var fade = new DoubleAnimation(1, 0, TimeSpan.FromSeconds(SplashFade));
        fade.Completed += (_, _) => Splash.Visibility = Visibility.Collapsed;
        Splash.BeginAnimation(OpacityProperty, fade);
    }

    /// <summary>
    /// Which skin request is current. Bumped on every switch so a set that
    /// finishes loading after the player has moved on is discarded rather than
    /// appearing over the top of a newer choice.
    /// </summary>
    private int _skinRequest;

    /// <summary>
    /// Put the window's chrome on: no WPF background, the frame extended across
    /// the client area, rounded corners, and the material behind it all.
    /// </summary>
    /// <remarks>
    /// <para>Gathered into one method because it has to be done more than once.
    /// Every part of it is state on the HWND, and Windows resets that state
    /// whenever it recreates the window's render surface — which it does on a
    /// DPI change, and on a DWM restart. The calls all report success both
    /// times; it is their effect that is quietly dropped, which is why this was
    /// so hard to see.</para>
    ///
    /// <para>What gives it away is Clear. Every other material has DWM drawing
    /// something of its own, so a lost frame extension hides underneath it, but
    /// <see cref="Glass.Off"/> is nothing but the extension — and when it goes,
    /// the window turns solid black. A widget that came up black on one monitor
    /// and correct on another, and could be talked round by cycling the
    /// material, was this the whole time.</para>
    /// </remarks>
    private void Dress()
    {
        // WPF's composition target paints an opaque colour behind everything,
        // and will happily paint it straight over DWM's material. Clearing it
        // is what actually lets the material be seen — extending the frame
        // alone leaves a solid black rectangle, which is exactly as useful as
        // no material at all.
        if (PresentationSource.FromVisual(this) is HwndSource source
            && source.CompositionTarget is not null)
        {
            source.CompositionTarget.BackgroundColor = Colors.Transparent;
        }

        Acrylic.ExtendFrame(this);
        Acrylic.RoundCorners(this);

        // Twice, one bit apart.
        //
        // Setting the accent to the state it is already in does nothing, and a
        // policy Windows has silently dropped still reads to Windows as already
        // set — so asking for it again is asking for no change, and no change
        // is what happens. This is why cycling the material by hand fixed a
        // broken window and re-applying the same one never did.
        //
        // The evidence is the asymmetry between the materials. Tinted breaks on
        // a DPI change and stays broken however many times it is dressed; Clear
        // breaks and comes back on its own. Clear's whole appearance is the
        // extended frame, which does re-apply, and its accent state is "none" —
        // exactly what a dropped policy leaves behind. It self-heals because
        // there is nothing to restore.
        //
        // So the restore has to be a change rather than a repeat. It does not
        // have to be a change anyone can see, and that distinction is the whole
        // trick. Passing through Off works and flickers, because a frame of Off
        // is a frame with the tint missing, and this runs every frame. One step
        // of red is a different policy to Windows and the same colour to an eye.
        Acrylic.Apply(this, _glass, _palette.Tint ^ 1);
        Acrylic.Apply(this, _glass, _palette.Tint);
    }

    /// <summary>
    /// How long the chrome keeps being put back after something disturbed it.
    /// </summary>
    /// <remarks>
    /// <para>A window rather than a single call, because the moment WPF finishes
    /// rebuilding its render surface is not observable from here. Dressing on
    /// the DPI change itself was tried and is not enough — the surface is
    /// rebuilt afterwards and takes the chrome with it — and so was queueing
    /// one dress behind it at Render priority. Anything that names a single
    /// moment is a bet on WPF's internal ordering. Covering the interval is not
    /// a bet.</para>
    ///
    /// <para>Half a second, because a measured crossing of the boundary put
    /// three DPI transitions 270ms apart, and dressing has to outlast the last
    /// of them.</para>
    ///
    /// <para>Every frame within that window, and this part was learned the hard
    /// way. The first version counted frames down and dressed on every fifth,
    /// which reads as thrifty and was in fact broken: WINDOWPOSCHANGED arrives
    /// between ticks all the way through a drag, each one restarting the
    /// countdown, so the counter never reached a fifth frame and the window was
    /// never dressed at all until the drag ended. The delay that showed up as
    /// was not the cadence, it was that nothing happened until you let go.
    /// Dressing unconditionally has no such hole, and costs two P/Invokes a
    /// frame while something is actually happening — microseconds, against a
    /// widget that is already decoding video into sixty frames a second.</para>
    /// </remarks>
    private const double DressFor = 0.5;

    /// <summary>The scale factor the chrome was last put on for.</summary>
    private double _dressedAt;

    /// <summary>Seconds left of putting the chrome back on every frame.</summary>
    private double _dressing;

    /// <summary>Start putting the chrome back, and keep at it for a moment.</summary>
    private void Redress() => _dressing = DressFor;

    /// <summary>
    /// Watch for the window changes that quietly strip the chrome, and put it
    /// back when one happens.
    /// </summary>
    /// <remarks>
    /// <para>Every part of what <see cref="Dress"/> applies is state on the
    /// HWND, and Windows drops all of it whenever the render surface is
    /// rebuilt. The calls report success either way; only the effect goes. So
    /// there is no error to catch and nothing to ask — the only reliable move
    /// is to notice the conditions that cause it and dress again.</para>
    ///
    /// <para>The scale factor is the signal. It is read rather than waited for,
    /// which is what makes this a guard instead of another event handler: it
    /// catches the drag across a monitor boundary, the startup on a monitor
    /// that is not the primary, and the display scale being changed in Settings
    /// while the widget is running — including any of them that arrive without
    /// an OnDpiChanged anyone can hook.</para>
    /// </remarks>
    private void Guard(double dt)
    {
        var dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        if (Math.Abs(dpi - _dressedAt) > 0.001)
        {
            _dressedAt = dpi;
            Redress();
        }

        if (_dressing <= 0)
        {
            return;
        }

        // Note the order: dress first, then spend the time. A disturbance that
        // arrives and is over within one frame still gets dressed once.
        Dress();
        _dressing -= dt;
    }

    /// <summary>
    /// Dress again after a DPI change: dragging between a 125% monitor and a
    /// 100% one is exactly the move that strips it.
    /// </summary>
    /// <remarks>
    /// The fast path only. <see cref="Guard"/> would catch this by itself on
    /// the next tick, but starting the moment the message arrives shortens the
    /// window in which the widget is on screen looking wrong.
    /// </remarks>
    protected override void OnDpiChanged(DpiScale before, DpiScale after)
    {
        base.OnDpiChanged(before, after);
        Redress();
    }

    /// <summary>
    /// The messages after which the chrome may quietly not be there any more.
    /// </summary>
    /// <remarks>
    /// <para>None of these is reported as a failure — that is the whole
    /// difficulty. Windows rebuilds the window's render surface, the HWND state
    /// the chrome is made of goes with it, and every call still says it
    /// succeeded. So the only defence is to know which events cause it and
    /// dress again afterwards.</para>
    ///
    /// <para><c>WINDOWPOSCHANGED</c> is the broad one and deliberately so: it
    /// covers moving, resizing, showing and z-order in a single message, and
    /// during a drag it arrives continuously, which keeps the dressing window
    /// open for the whole crossing rather than for half a second after whichever
    /// DPI change happened to be noticed. It costs a counter assignment.</para>
    ///
    /// <para>The rest are the desktop changing underneath: a monitor arriving or
    /// leaving, a resolution change, DWM restarting after a driver reset, a
    /// theme switch.</para>
    /// </remarks>
    private IntPtr Chrome(IntPtr hwnd, int message, IntPtr wparam, IntPtr lparam, ref bool handled)
    {
        const int WindowPosChanged = 0x0047;
        const int DisplayChange = 0x007E;
        const int DpiChanged = 0x02E0;
        const int ThemeChanged = 0x031A;
        const int DwmCompositionChanged = 0x031E;
        const int DwmColorizationChanged = 0x0320;

        switch (message)
        {
            case WindowPosChanged:
            case DisplayChange:
            case DpiChanged:
            case ThemeChanged:
            case DwmCompositionChanged:
            case DwmColorizationChanged:
                Redress();
                break;
        }

        return IntPtr.Zero;
    }

    /// <summary>
    /// The disturbances that arrive as system events rather than as messages to
    /// this window.
    /// </summary>
    /// <remarks>
    /// Locking the workstation, connecting over remote desktop and waking from
    /// sleep all tear down and rebuild the composition surfaces, and none of
    /// them sends this window anything it would otherwise notice. They fire on a
    /// pool thread, so both hops go through the dispatcher.
    /// </remarks>
    private void WatchTheDesktop()
    {
        Microsoft.Win32.SystemEvents.SessionSwitch += OnSessionSwitch;
        Microsoft.Win32.SystemEvents.PowerModeChanged += OnPowerModeChanged;
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
    }

    private void StopWatchingTheDesktop()
    {
        Microsoft.Win32.SystemEvents.SessionSwitch -= OnSessionSwitch;
        Microsoft.Win32.SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
    }

    private void OnSessionSwitch(object sender, Microsoft.Win32.SessionSwitchEventArgs e) =>
        Dispatcher.BeginInvoke(Redress);

    private void OnPowerModeChanged(object sender, Microsoft.Win32.PowerModeChangedEventArgs e) =>
        Dispatcher.BeginInvoke(Redress);

    private void OnDisplaySettingsChanged(object? sender, EventArgs e) =>
        Dispatcher.BeginInvoke(Redress);

    private async void ApplyPalette()
    {
        // The colours land immediately — tint, chrome, flare — so the switch is
        // felt on the click rather than whenever the art happens to arrive.
        //
        // The material goes through the guard for the same reason choosing one
        // does: a skin change is a tint change, and a lone apply of a tint is
        // as unreliable as a lone apply of anything else here. This was the
        // last path still dressing the window by hand.
        Redress();

        // Scope and Number Line are skins now, not modes, so wearing one is
        // what turns the ear on and choosing another is what turns it off.
        // Nothing here fights the clock any more: a skin has never had an
        // opinion about what the clock is doing.
        var drawn = _palette.Wave;
        _scopeMode = drawn is not null;
        if (drawn is { } style)
        {
            Wave.Mode = style;

            // The scope takes the whole stage, and the expanded view is the
            // other thing that wants it.
            _expanded = false;
        }
        else
        {
            CloseEarsIfIdle();
        }

        // Without this the skin changes and nothing on screen does: ApplyMode
        // is what shows the scope and hides the digits, and the ear opens on
        // the next tick because Listening reads the same flag.
        ApplyMode();

        Magnitude.Foreground = new SolidColorBrush(_palette.Magnitude);
        CloseButton.Foreground = new SolidColorBrush(_palette.Chrome);
        ClockButton.Foreground = new SolidColorBrush(_palette.Chrome);
        MiniNumber.Foreground = new SolidColorBrush(_palette.Magnitude);
        Odometer.Foreground = new SolidColorBrush(_palette.Magnitude);
        PrestigeMark.Foreground = new SolidColorBrush(_palette.Chrome);
        ScopeMark.Stroke = new SolidColorBrush(_palette.Chrome);
        PowderMark.Stroke = new SolidColorBrush(_palette.Chrome);
        SkinMark.Stroke = new SolidColorBrush(_palette.Chrome);
        DifficultyMark.Stroke = new SolidColorBrush(_palette.Chrome);
        NotationMark.Foreground = new SolidColorBrush(_palette.Chrome);
        GlassMark.Stroke = new SolidColorBrush(_palette.Chrome);
        _flare.Color = _palette.Rollover;
        Wave.Dress(_palette);

        // The wordmark fallback wears the palette like the number it stands
        // where. The logo does not — it has its own colours, which is the
        // point of a logo.
        SplashMark.Foreground = new SolidColorBrush(_palette.Rollover);
        SplashWord.Foreground = new SolidColorBrush(_palette.Magnitude);
        Title = $"ngu — {_palette.Name}";

        // The art follows, off the UI thread. The previous set stays on screen
        // until the new one is ready: swapping to type for the second it takes
        // to decode, then swapping back, is a more conspicuous glitch than the
        // digits simply changing a moment late.
        var request = ++_skinRequest;
        var wanted = _palette;
        // The prewarm stands aside: this is the one art load a player is
        // actually watching for, and it is measured in tenths of a second
        // precisely because every clip in the set decodes at once.
        Film film;
        using (Stills.Hold())
        {
            film = await Film.LoadAsync(wanted);
        }

        if (request != _skinRequest)
        {
            // Overtaken — the player kept clicking. Dropping this on the floor
            // is what lets it be collected instead of lingering.
            return;
        }

        // Art if the skin has any, type if not. The widget works either way, so
        // a missing or half-finished set degrades to Sitka rather than nothing.
        _glyphs.Film = film;

        // The first art has landed, so the card has done its job — after its
        // minimum, counted from launch so the hold covers the whole startup
        // rather than restarting here. Any completing apply drops it: if the
        // player somehow switches skin mid-splash, the overtaken load returns
        // above and the newer one carries the splash down with it.
        if (_splashing)
        {
            var left = SplashLeast - _clock.Elapsed.TotalSeconds;
            if (left > 0)
            {
                await Task.Delay(TimeSpan.FromSeconds(left));
            }
            DropSplash();
        }
    }

    private void Tick(object? sender, EventArgs e)
    {
        var now = _clock.Elapsed.TotalSeconds;
        var dt = Math.Clamp(now - _last, 0, 0.1);
        _last = now;

        Guard(dt);
        Grow(dt);

        // The number arriving at the prestige threshold is marked with the
        // rollover flare — the menu says the rest. Checked exactly, but only
        // within sight of the boundary: the bit-length estimate is off by up
        // to a sixth of a decade, so it opens the gate early and the exact
        // comparison settles it. Once set this stays set until a prestige
        // clears it, so the compare runs for minutes out of a lifetime of ticks.
        if (!_prestigeReady
            && (_scaled.GetBitLength() - Shift) * LogTwo >= _progress.ThresholdDecades - 0.2
            && _progress.Ready(Value))
        {
            _prestigeReady = true;
            _rollover = 1.0;

            // The star is the announcement, so it has to arrive on the crossing
            // rather than at the next launch.
            MarkPrestige();
        }

        _sinceSave += dt;
        if (_sinceSave >= SaveEvery)
        {
            _sinceSave = 0;
            SaveInBackground();
        }

        Steam.Pump();

        // The opening pair do not wait on the stats tick. See Achievement.Eager
        // for why that tick is the wrong clock for them; this runs only while
        // one of them is outstanding, and only where the number gained a decade,
        // which is the only tick a predicate on decades can turn true on.
        if (_eager)
        {
            var decades = HighWater();
            if (decades != _watched)
            {
                _watched = decades;
                if (Reconcile() > 0)
                {
                    MarkPrestige();
                    SaveInBackground();
                }

                _eager = Achievement.AnyEager(_progress.IsEarned);
            }
        }

        _sinceStats += dt;
        if (_sinceStats >= StatsEvery)
        {
            _sinceStats = 0;

            // The same tick, because a reconcile is twelve comparisons and
            // wants no schedule of its own.
            if (Reconcile() > 0)
            {
                MarkPrestige();
                SaveInBackground();
            }
            PushStats();
        }

        // Before the modes branch, because more than one of them wants it and
        // the skin surge wants it without drawing a scope at all.
        Hear(dt);
        DressGlyphs();

        if (_clockMode)
        {
            // The clock has the stage and the number the corner. The growth
            // above ran regardless: this is a display mode, not a pause.
            ShowClock(dt, now);
            return;
        }

        if (_scopeMode)
        {
            // Same bargain as the clock: the stage is the audio's, the number
            // keeps climbing behind it and reports from the corner.
            ShowScope(dt);
            return;
        }

        ShowOdometer();

        if (_expanded)
        {
            // Writing a big integer out in digits is the one operation that
            // becomes ruinous with size — three orders of magnitude dearer than
            // a tick at a million digits. It is confined to this branch
            // deliberately: the summary view never calls it, so an idle widget
            // never pays it.
            ShowEveryDigit(Naming.Digits(Value, _palette.Radix));
            return;
        }

        var (mantissa, magnitude) = Naming.Summarise(
            Value, FitFigures(), _palette.Radix, _notation);
        Magnitude.Text = magnitude;

        // A rollover is the number gaining a digit — 999 to 1,000, and every
        // milestone the achievements will hang on. Worth marking.
        var grew = _glyphs.Show(mantissa, GlyphSize);
        if (grew && _glyphs.Count > 1)
        {
            _rollover = 1.0;
        }

        _rollover = Math.Max(0, _rollover - dt / FlareDecay);
        _flare.Opacity = _rollover * _rollover * 0.9;

        _glyphs.Animate(dt, now, _palette);
    }

    // ========================================================================
    //  Saving
    // ========================================================================

    /// <summary>
    /// Seconds between automatic saves.
    /// </summary>
    /// <remarks>
    /// Closing the widget saves, but that only covers the polite exits. A kill
    /// from Task Manager, a power cut or a blue screen never reach a close
    /// handler, so the file has to be kept current regardless. Fifteen seconds
    /// costs a few kilobytes and caps the worst case at a fraction of a percent
    /// of one decade, which at the fastest the game ever runs is about thirty
    /// digit changes.
    /// </remarks>
    private const double SaveEvery = 15.0;

    private double _sinceSave;

    /// <summary>Non-zero while a save is in flight, so they cannot overlap.</summary>
    private int _saving;

    /// <summary>The current state, read on the UI thread.</summary>
    /// <remarks>
    /// Straight off the window now. Expanding used to resize it, so the live
    /// bounds while expanded were not the ones worth keeping and had to be undone
    /// here; both views share one size, so there is nothing left to undo.
    /// </remarks>
    private Save Snapshot() => new()
    {
        Scaled = _scaled.ToString(),
        Skin = _palette.Name,
        Difficulty = _difficulty.Name,
        Notation = _notation.ToString(),
        Glass = _glass.ToString(),
        Prestiges = _progress.Prestiges,
        Credits = _progress.Credits,
        Unlocked = _progress.UnlockedNames,
        Earned = _progress.EarnedIds,
        HighestDecades = HighWater(),
        Odometer = _odometerScaled.ToString(),
        Clock = _clockMode,
        Scope = _scopeMode,
        Surge = _pulseSkin,
        Powder = _powder is not null,
        Marks = Wave.Mode.ToString(),

        // Always true from here: the widget does not exist until the warning
        // has been answered, so anything writing a save has already seen it.
        // Carried rather than assumed, because Snapshot is the whole save and
        // a field it forgets is a field that reverts on the next write.
        Warned = true,
        Left = Left,
        Top = Top,
        Width = Width,
        Height = Height,
    };

    /// <summary>
    /// Write the save without blocking the number.
    /// </summary>
    /// <remarks>
    /// The state is read here, on the UI thread, and the serialising and the
    /// disk write happen off it. At the far end of the curve the number is
    /// thousands of digits long, and turning that into decimal on the dispatcher
    /// every fifteen seconds would show up as a hitch in the one thing the player
    /// is looking at.
    /// </remarks>
    private void SaveInBackground()
    {
        if (Interlocked.Exchange(ref _saving, 1) == 1)
        {
            return;
        }

        var snapshot = Snapshot();
        Task.Run(() =>
        {
            try
            {
                Saves.Write(snapshot);
            }
            finally
            {
                Volatile.Write(ref _saving, 0);
            }
        });
    }

    /// <summary>Pick up exactly where the last run left off.</summary>
    private void Restore()
    {
        if (Saves.Load() is not { } save)
        {
            return;
        }

        // The number resumes at its stored value rather than being credited for
        // the time the widget was shut. "Where it left off" is meant literally.
        if (BigInteger.TryParse(save.Scaled, out var scaled) && scaled > 0)
        {
            _scaled = scaled;
        }

        if (!string.IsNullOrEmpty(save.Skin))
        {
            _palette = Palette.ByName(save.Skin);

            // The save is the authority on what was being worn, except about a
            // pack. A refund, a machine that has not downloaded the DLC, a
            // family-sharing session that ended: all of them leave a perfectly
            // valid save naming a skin whose art is not on this disk, and
            // wearing it would draw the number as flat type under the pack's
            // name. Back to the default, which is always owned.
            if (!Pack.Owned(_palette))
            {
                _palette = Palette.Default;
            }
        }

        if (!string.IsNullOrEmpty(save.Difficulty))
        {
            _difficulty = Ngu.Difficulty.ByName(save.Difficulty);
        }

        if (Enum.TryParse<Notation>(save.Notation, out var notation))
        {
            _notation = notation;
        }

        if (Enum.TryParse<Glass>(save.Glass, out var glass))
        {
            _glass = glass;
        }

        // After the skin is settled, because "whatever you were wearing stays
        // yours" is part of what a save from before prestige existed is owed.
        _progress = Progression.Restore(save, _palette.Name);
        _highestDecades = Math.Max(0, save.HighestDecades);

        if (BigInteger.TryParse(save.Odometer, out var odometer) && odometer > 0)
        {
            _odometerScaled = odometer;
        }
        else if (_progress.Prestiges > 0)
        {
            // A save that prestiged before the odometer existed — which is also
            // before the ladder, when every prestige was priced at the steady
            // rung. The least it can honestly read is the number as it stands
            // plus that rung once per prestige counted.
            _odometerScaled = _scaled + _progress.Prestiges * (Progression.SteadyThreshold << Shift);
        }

        // Quietly, so a save already past the threshold does not flare on
        // every launch — the flare marks the crossing, and this one is old news.
        _prestigeReady = _progress.Ready(Value);

        // The clock and the scope come back like everything else on the
        // window. ApplyMode runs after this, in the constructor, so the
        // restored mode is on screen from the first frame rather than after a
        // click.
        //
        // The clock wins a file that somehow claims both. Nothing writes one —
        // the two setters are exclusive — but a hand-edited save should land
        // on a mode rather than on both at once.
        _clockMode = save.Clock;
        _scopeMode = save.Scope && !save.Clock;

        // One ring, one position: the scope and the surge are consecutive
        // stops on it and a file claiming both lands on the earlier one.
        _pulseSkin = save.Surge && !_scopeMode;

        // Only remembered here, not acted on -- the panel it draws into does
        // not exist yet. Put back with the other visualiser once there is a
        // tree to build into. A file claiming both lands on the music one,
        // which is the older setting and so the likelier intent.
        _wantPowder = save.Powder && !_pulseSkin;

        if (Enum.TryParse<Marks>(save.Marks, out var marks) && Enum.IsDefined(marks))
        {
            Wave.Mode = marks;
        }

        // The size is the player's now, so it comes back. Clamped to the same
        // minimum the window enforces, so a save written before that minimum
        // existed cannot restore something unusably small.
        if (save.Width >= MinWidth && save.Height >= MinHeight)
        {
            Width = save.Width;
            Height = save.Height;
        }

        // Only if that place still exists. Monitors get unplugged and
        // resolutions change, and a widget restored onto a screen that is no
        // longer there is a widget the player cannot reach to close.
        if (OnScreen(save.Left, save.Top, Width, Height))
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = save.Left;
            Top = save.Top;
        }
    }

    /// <summary>Is enough of this rectangle on a monitor to grab hold of?</summary>
    private static bool OnScreen(double left, double top, double width, double height)
    {
        if (double.IsNaN(left) || double.IsNaN(top))
        {
            return false;
        }

        var screenLeft = SystemParameters.VirtualScreenLeft;
        var screenTop = SystemParameters.VirtualScreenTop;
        var screenRight = screenLeft + SystemParameters.VirtualScreenWidth;
        var screenBottom = screenTop + SystemParameters.VirtualScreenHeight;

        // A corner is not enough; insist on a decent patch of the widget being
        // visible, so it can always be dragged somewhere better.
        const double Grabbable = 80;
        return left + width - Grabbable > screenLeft
            && left + Grabbable < screenRight
            && top + height - Grabbable > screenTop
            && top + Grabbable < screenBottom;
    }

    // ========================================================================
    //  Prestige
    // ========================================================================

    /// <summary>
    /// The number has reached <see cref="Progression.Threshold"/>. Cached so the
    /// tick only pays for an exact comparison near the boundary, and so the
    /// crossing itself can be flared exactly once.
    /// </summary>
    private bool _prestigeReady;

    /// <summary>Put the number back to 1 and bank the unlock that buys.</summary>
    /// <remarks>
    /// <para>Back to <i>one</i>, which is where the game starts — growth is
    /// multiplicative, and a zero would never move again.</para>
    ///
    /// <para>The save is synchronous, like the one on closing: of all the writes
    /// this file ever takes, the one that says "the number is gone and here is
    /// what it bought" is the one that cannot be lost to a crash a moment later.
    /// It is also cheap here of all places, since the number it writes is 1.</para>
    /// </remarks>
    private void Prestige()
    {
        // The menu only enables this at the threshold, but a stale menu is two
        // clicks from vaporising a month of growth — cheap to make certain.
        if (!_progress.Ready(Value))
        {
            return;
        }

        // Ask first. This is the only irreversible thing the widget can do,
        // and the menu row that fires it sits one slip away from the corner
        // the pointer lives in.
        if (!Confirm.Ask(
                this,
                "Prestige",
                "The number goes back to 1.\n\n"
                + "Everything it has reached is kept on the lifetime odometer, "
                + "which never resets, and you bank one skin unlock.",
                yes: "Prestige",
                no: "Not yet"))
        {
            return;
        }

        // The one thing known for certain here is that this rung was reached,
        // and HighWater's estimate can read a sixth of a decade low. Read
        // before the prestige is counted, while it is still this rung.
        HighWater();
        _highestDecades = Math.Max(_highestDecades, _progress.ThresholdDecades);

        // The first prestige births the odometer, at the number's full value:
        // it IS every gain so far, so from here it only needs the increments,
        // which Grow feeds it. Later prestiges have nothing to do — the
        // odometer already holds everything this run added.
        if (_odometerScaled.IsZero)
        {
            _odometerScaled = _scaled;
        }

        _scaled = BigInteger.One << Shift;
        _prestigeReady = false;
        _progress.Prestige();
        MarkPrestige();
        ApplyMode();

        // The same flare a rollover gets. The number just did the biggest thing
        // it will ever do; the least the widget can do is glow.
        _rollover = 1.0;

        Saves.Write(Snapshot());

        // Event-driven rather than waiting out the 90-second timer: prestige is
        // exactly the rare, meaningful moment the Steam guidance says to push on.
        Steam.SetStat("total_prestiges", _progress.Prestiges);
        Steam.SetStat("total_decades", TotalDecades);
        Steam.Flush();

        OpenPicker();
    }

    /// <summary>
    /// Show the star when the prestige system has something to say, and word
    /// it for how many there have been.
    /// </summary>
    /// <remarks>
    /// <para>Three things bring it out: the number arriving at the threshold,
    /// a prestige already behind you, or a credit banked and still unspent.
    /// Anything else and the widget does not mention prestige at all, which is
    /// the point — the star appearing <i>is</i> the announcement, and it is the
    /// only one the system gets.</para>
    ///
    /// <para>A bare star before the first prestige, because there is no count
    /// worth printing yet and "★ 0" reads as a broken label. After that it
    /// carries the number: the star alone stops meaning anything on the second
    /// one, and this is the only place the level shows.</para>
    ///
    /// <para>Brighter while there is something to do. The same trick the clock
    /// toggle uses — the widget has two states to tell apart here, a badge and
    /// an invitation, and they are the same glyph.</para>
    /// </remarks>
    private void MarkPrestige()
    {
        var ready = _progress.Ready(Value);
        var spendable = _progress.Credits > 0 && _progress.Locked.Count > 0;

        // A credit is what brings the star out, and that now covers the case
        // it used to miss: achievements pay credits, so the first one earned
        // banks one and the star arrives with it -- no prestige required, and
        // no separate rule about achievements. The star is how a credit gets
        // spent, so a credit is the thing worth announcing.
        PrestigeMark.Text = _progress.Prestiges > 0 ? $"★ {_progress.Prestiges}" : "★";
        PrestigeMark.Visibility = ready || spendable || _progress.Prestiges > 0
            ? Visibility.Visible
            : Visibility.Collapsed;
        PrestigeMark.Opacity = ready || spendable ? 0.85 : 0.5;
    }

    /// <summary>Open the prestige menu on the star.</summary>
    private void OnPrestigeMark(object sender, MouseButtonEventArgs e) =>
        OpenUnder(_starMenu, sender, e);

    /// <summary>
    /// Open the skin gallery: browse and wear, or spend a banked unlock.
    /// </summary>
    /// <remarks>
    /// <para>Both doors lead here — the menu's Skin row and the star's unlock
    /// entry — and the gallery decides what it is for by whether a credit is
    /// banked. That is why this no longer refuses to open when there is nothing
    /// to spend: with no credit it is the skin picker, and it always has
    /// something to do.</para>
    ///
    /// <para>Buying happens inside the gallery, through the handle passed in,
    /// rather than out here on the way back: one credit buys one skin, so a
    /// player holding two should be able to spend both without the window
    /// shutting between them. What comes back is only the skin to wear.</para>
    /// </remarks>
    /// <summary>
    /// What the achievement predicates are allowed to read, gathered from
    /// wherever the game already keeps it.
    /// </summary>
    /// <remarks>
    /// HighWater rather than the stored field, so a magnitude crossed since the
    /// last save already counts.
    /// </remarks>
    private Tally Score() => new(
        HighestDecades: HighWater(),
        Prestiges: _progress.Prestiges,
        TotalDecades: TotalDecades,
        Skins: _progress.UnlockedNames.Length,
        SkinsEarned: _progress.EarnedSkins,
        SkinsTotal: Progression.EarnableSkins);

    /// <summary>
    /// Walk all twelve against the save, award what has been met, and tell
    /// Steam. Returns how many were newly earned.
    /// </summary>
    /// <remarks>
    /// <para>Re-evaluating everything rather than reacting to the moment a
    /// threshold is crossed is what makes an achievement added after launch pop
    /// for an existing player on their next run, and it costs twelve integer
    /// comparisons.</para>
    ///
    /// <para>Steam is told about every earned achievement, not only the new
    /// ones, because SetAchievement is idempotent and free; only the flush is
    /// expensive. The save has already decided who is earned by the time this
    /// says anything - Steam is a projection of the save and is never asked
    /// what it thinks.</para>
    /// </remarks>
    private int Reconcile()
    {
        var tally = Score();
        var fresh = 0;

        foreach (var achievement in Achievement.All)
        {
            if (achievement.Met(tally) && _progress.Award(achievement))
            {
                fresh++;
            }

            // Told every pass, new or not. Cheap, idempotent, and it is what
            // repairs an account that missed an unlock while Steam was away.
            if (_progress.IsEarned(achievement))
            {
                SteamMock.Award(achievement.Id);
            }
        }

        if (fresh > 0)
        {
            // Event-driven rather than waiting out the ninety-second timer, for
            // the same reason prestige pushes immediately: this is exactly the
            // rare, meaningful moment the guidance says to spend a flush on.
            SteamMock.Flush();
        }

        return fresh;
    }

    /// <summary>Open the achievement gallery, from the star.</summary>
    /// <remarks>
    /// Nothing comes back from it: it sells nothing and chooses nothing, so
    /// unlike the picker there is no result to apply.
    /// </remarks>
    private void OpenAwards()
    {
        // In the skin's own base, like every other reading of the number.
        // Grouped the way the chosen notation groups: threes for the
        // short and long scales, twos after the first three for Indian,
        // fours for myriad and for any base above ten.
        var odometer = _odometerScaled.IsZero
            ? string.Empty
            : Naming.Group(
                Naming.Digits(_odometerScaled >> Shift, _palette.Radix),
                _notation,
                _palette.Radix);

        new Awards(_progress.IsEarned, odometer) { Owner = this }.ShowDialog();
    }

    /// <summary>Send the player to a pack's store page.</summary>
    /// <remarks>
    /// <para>Everything the game does about selling anything, and it is one
    /// line on purpose: the store page is Valve's, the price is Valve's, and a
    /// widget improvising its own shopfront would be building a worse copy of
    /// something the player already trusts.</para>
    ///
    /// <para>The browser rather than the Steam overlay, because there is no
    /// overlay to open -- it hooks whichever process holds the Steamworks API
    /// and that is the shim, which has no window. A plain address works
    /// anyway, including for somebody running the portable build who has never
    /// had Steam open. See <see cref="Pack.Store"/>.</para>
    ///
    /// <para>Silent when it fails. This is a click on a tile, and a player who
    /// has no browser association does not need a dialog about it.</para>
    /// </remarks>
    private static void ShowPack(Palette skin)
    {
        if (Pack.ById(skin.Pack)?.Store is not { } address)
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(address) { UseShellExecute = true });
        }
        catch (Exception)
        {
            // No browser, or the shell refused. Nothing to say about it.
        }
    }

    /// <summary>
    /// Decode the gallery's thumbnails quietly, long before anybody opens it.
    /// </summary>
    /// <remarks>
    /// <para>A still costs about 190ms to decode and almost none of that is the
    /// picture — it is Media Foundation building a reader for the file. Fifty
    /// odd of those on the click that opens the gallery is a wall that appears
    /// piece by piece; the same work done while nobody is looking is a gallery
    /// that is simply already there.</para>
    ///
    /// <para>Five seconds in, rather than at once: the splash has its minimum
    /// on screen, the first skin's film has loaded, and the powder view's
    /// browser has been poured. This is the least important work the widget
    /// ever does and it should be last in the queue for the machine — which is
    /// also why <see cref="Stills"/> throttles it and why anything a player is
    /// waiting on can push it aside.</para>
    /// </remarks>
    private async void Prewarm()
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(5), _shutdown.Token);
            await Stills.PrewarmAsync(Palette.All, _shutdown.Token);
        }
        catch (OperationCanceledException)
        {
            // Closed before it finished. There was nothing to finish for.
        }
    }

    private void OpenPicker()
    {
        var picker = new Picker(
            Palette.All,
            _progress.IsUnlocked,
            _progress.Unlock,
            ShowPack,
            _progress.Credits,
            _palette)
        {
            Owner = this,
        };
        picker.ShowDialog();

        if (picker.Chosen is not { } chosen)
        {
            // Closed without choosing. Any credit stays banked, and the star
            // keeps its entry to come back through whenever.
            return;
        }

        // Worn immediately — a reward should be seen, not filed, and a skin
        // chosen from a gallery of artwork was chosen to be looked at.
        _palette = chosen;
        ApplyPalette();
        RefreshMenu();

        // A credit may have just been spent, so the star may have nothing left
        // to invite — back to a quiet badge if so.
        MarkPrestige();
        SaveInBackground();
    }

    // ========================================================================
    //  Steam
    // ========================================================================

    /// <summary>
    /// Seconds between pushes to Steam.
    /// </summary>
    /// <remarks>
    /// Far slower than the save, and for a different reason. Valve's guidance is
    /// a call frequency "on the order of minutes, rather than seconds", and
    /// excess calls fail rather than queue — so an idle game that pushed on every
    /// change would quietly lose achievement unlocks. Ninety seconds is inside
    /// that guidance with room to spare.
    /// </remarks>
    private const double StatsEvery = 90.0;

    private double _sinceStats;

    /// <summary>Is an <see cref="Achievement.Eager"/> one still outstanding?</summary>
    /// <remarks>False for all but the opening minutes of a save, and false
    /// forever after that, which is what makes the watch free.</remarks>
    private bool _eager;

    /// <summary>The decade count the eager watch last acted on.</summary>
    private int _watched = -1;

    /// <summary>
    /// Tell Steam how far the number has got.
    /// </summary>
    /// <remarks>
    /// <para>What gets stored is the <b>decade</b>, not the number. Steam's INT
    /// stats are int32, and this game passes two billion within a couple of
    /// minutes — storing the value itself would overflow almost immediately. The
    /// decade count is the same information for anything an achievement would ask
    /// ("reach 10^50" is a threshold of 50), it sorts correctly, and it will not
    /// trouble an int32 in any imaginable amount of play. It is kept monotonic by
    /// hand — see <see cref="HighWater"/> — because prestige resets the number,
    /// and a stat named "highest" must not reset with it.</para>
    ///
    /// <para>Nothing is defined in App Admin yet, so these calls currently do
    /// nothing at all. They are here because the throttling is the part that has
    /// to be right from the start.</para>
    /// </remarks>
    private void PushStats()
    {
        if (!Steam.Running)
        {
            return;
        }

        Steam.SetStat("highest_decade", HighWater());
        Steam.SetStat("total_prestiges", _progress.Prestiges);
        Steam.SetStat("total_decades", TotalDecades);
        Steam.Flush();
    }

    /// <summary>The most decades the number has ever reached, across prestiges.</summary>
    private int _highestDecades;

    /// <summary>How many decades the current number has climbed, from 1.</summary>
    /// <remarks>Off the bit length, like everything that asks how big the
    /// number is more often than once — accurate to a sixth of a decade, which
    /// every reader here either tolerates or floors away.</remarks>
    private int CurrentDecades() =>
        Math.Max(0, (int)((_scaled.GetBitLength() - Shift) * LogTwo));

    /// <summary>
    /// Decades of the never-reset number, for the stat: the odometer once it
    /// exists, and the number itself before any prestige has split the two.
    /// </summary>
    private int TotalDecades =>
        _odometerScaled.IsZero
            ? CurrentDecades()
            : Math.Max(0, (int)((_odometerScaled.GetBitLength() - Shift) * LogTwo));

    /// <summary>
    /// Refresh the high-water mark from the number as it stands, and read it.
    /// </summary>
    /// <remarks>
    /// Refreshed on every read — every save, every stats push — so wherever the
    /// mark lands it is current. It exists because prestige makes the number
    /// non-monotonic: the value goes back to 1, and neither the save's record
    /// nor the "highest_decade" stat is allowed to follow it down.
    /// </remarks>
    private int HighWater()
    {
        _highestDecades = Math.Max(_highestDecades, CurrentDecades());
        return _highestDecades;
    }

    /// <summary>
    /// The odometer as it shows: the leftmost significant digit and the name,
    /// nothing else.
    /// </summary>
    /// <remarks>
    /// One digit deliberately — "4 QUINTILLION" for a value of 409 quintillion.
    /// This is a lifetime odometer, not a readout: the order of magnitude is
    /// the story, and the main number is there for anyone who wants digits.
    /// Refreshed every tick like the magnitude label above it; the string only
    /// actually changes when a decade rolls, which at this size is rarely.
    /// </remarks>
    private void ShowOdometer()
    {
        if (_odometerScaled.IsZero)
        {
            return;
        }

        var (mantissa, magnitude) = Naming.Summarise(
            _odometerScaled >> Shift, Naming.FewestFigures, _palette.Radix,
            _notation);
        Odometer.Text = magnitude.Length == 0 ? mantissa : $"{mantissa[0]} {magnitude}";
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        // SystemEvents keeps its handlers on a static, so a window that goes
        // without unhooking is a window the process keeps alive. It matters
        // less here than in a library — this one closing is the process
        // ending — but leaving it is the kind of thing that only becomes
        // untrue later.
        StopWatchingTheDesktop();
        _shutdown.Cancel();

        // Synchronous, deliberately. The process is about to go away and a
        // backgrounded write would race it — this is the save that has to land.
        Saves.Write(Snapshot());

        // Last chance to push anything set since the periodic flush, then let go
        // of Steam — and of the audio endpoint — before the process does.
        PushStats();
        Steam.Stop();
        CloseEars();

        // And the visualiser. Not because it would otherwise be left behind --
        // measured, and it is not: WebView2 puts its child processes in a job
        // object tied to this one, so Windows reaps them whatever we do. This
        // is so the browser is asked to stop rather than killed underneath
        // itself, which lets it write its own profile out cleanly.
        _milk?.Stop();
        _milk = null;

        // And the powder, which matters more than asking the browser nicely
        // did: its thread is inside native code that owns the simulation, and
        // letting the process tear down around a step in progress is how a
        // clean exit becomes a crash on the way out. Stop joins it.
        _powder?.Stop();
        _powder = null;

        base.OnClosing(e);
    }

    /// <summary>
    /// Advance the number by <paramref name="dt"/> seconds, at whatever pace its
    /// current size calls for.
    /// </summary>
    /// <remarks>
    /// The size comes off <see cref="BigInteger.GetBitLength"/> rather than
    /// <see cref="BigInteger.Log10"/>, and never off <c>ToString</c>. Bit length
    /// is a read of the top word; the other two get dearer as the number grows,
    /// and this runs sixty times a second for the life of the process. It is only
    /// accurate to a sixth of a decade or so, which is far inside the resolution
    /// of a curve that bends over tens of decades.
    /// </remarks>
    private void Grow(double dt)
    {
        if (dt <= 0)
        {
            return;
        }

        var decades = (_scaled.GetBitLength() - Shift) * LogTwo;

        // How many digit changes a decade is worth depends on how many digits
        // are on screen, which only varies below a hundred. The bit-length
        // estimate is too coarse to place those two boundaries — a sixth of a
        // decade of error, in a decade only nine changes wide — so while the
        // number is that small, take it exactly. It costs nothing at that size.
        var ticks = decades < 2.5 ? Pacing.TicksPerDecade(Value) : 900.0;

        // Difficulty scales the whole curve rather than bending it, so the shape
        // of the game is the same at every setting — only its length changes.
        var pace = Pacing.At(decades) * _difficulty.Speed;
        var divisor = Pacing.Divisor(pace, ticks, dt);

        // Truncating division only ever rounds the gain down, and by less than
        // one part in the increment — invisible against a number this size, and
        // it can never round to zero because of the fraction the shift carries.
        var gain = _scaled / new BigInteger(Math.Max(1.0, divisor));
        _scaled += gain;

        // The odometer takes the same step, whole — in step with the number is
        // its entire definition. One add against a number already in hand, so
        // the tick pays nothing it was not already paying for the division.
        if (!_odometerScaled.IsZero)
        {
            _odometerScaled += gain;
        }
    }

    /// <summary>Draw every digit, as type.</summary>
    /// <remarks>
    /// Type, always — the artwork is deliberately not used here. It was tried:
    /// the digit art is roughly square, so wrapping it onto several rows reads
    /// as a grid of pictures rather than as one number, which is the opposite of
    /// what this view is for. Letterforms wrap into a block and stay a number.
    ///
    /// It also keeps this view cheap at any size, which matters because there is
    /// no upper bound on how many digits there eventually are.
    /// </remarks>
    private void ShowEveryDigit(string all)
    {
        FullNumber.Text = all;
        // Measured against the *container*, never against the TextBlock itself.
        // A TextBlock auto-sizes to its content, so asking it how big it is
        // answers with the size of the text you are trying to choose — the font
        // would settle wherever it started and stay there.
        FullNumber.FontSize = FitFontSize(all.Length, Body.ActualWidth, Body.ActualHeight);
        FullNumber.Foreground = new SolidColorBrush(_palette.Rollover);
    }

    /// <summary>
    /// Grab anywhere and the whole widget moves. <see cref="Window.DragMove"/>
    /// hands off to the OS, which is what gets monitor edges, snapping and DPI
    /// changes handled for free.
    /// </summary>
    private void OnDrag(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left)
        {
            return;
        }
        _pressed = e.GetPosition(this);
        _dragging = false;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_dragging || _pressed is not { } origin || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        var moved = e.GetPosition(this) - origin;
        if (Math.Abs(moved.X) < DragThreshold && Math.Abs(moved.Y) < DragThreshold)
        {
            return;
        }

        // Far enough to be a drag rather than a click. Handing off to the OS is
        // what gets monitor edges, snapping and DPI changes for free.
        _dragging = true;
        DragMove();
    }

    // ========================================================================
    //  Resizing
    // ========================================================================

    /// <summary>Which edge is being dragged, and where from.</summary>
    private string? _grip;
    private Point _gripFrom;
    private Rect _gripStart;

    /// <summary>
    /// Take hold of an edge.
    /// </summary>
    /// <remarks>
    /// Marking the event handled is what keeps this from also starting a window
    /// drag: <c>OnDrag</c> is attached to the window and would otherwise see the
    /// same press bubbling up, and a handled event does not reach it. It is also
    /// what stops the release counting as a click and toggling the view, since
    /// the press never reaches <c>OnDrag</c> to record itself.
    /// </remarks>
    private void OnGripDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement grip || grip.Tag is not string edge)
        {
            return;
        }

        _grip = edge;
        _gripStart = new Rect(Left, Top, Width, Height);
        _gripFrom = OnScreen(e);
        grip.CaptureMouse();
        e.Handled = true;
    }

    /// <summary>
    /// Where the pointer is on the desktop, in the same units as
    /// <see cref="Window.Left"/>.
    /// </summary>
    /// <remarks>
    /// Position within the window plus the window's own position. It has to be
    /// screen-relative: dragging a left or top edge moves the window as it
    /// resizes, so a window-relative reading changes even when the pointer has
    /// not, and the drag either drifts or runs away. This composes to the same
    /// answer whatever the window is doing.
    /// </remarks>
    private Point OnScreen(MouseEventArgs e)
    {
        var local = e.GetPosition(this);
        return new Point(Left + local.X, Top + local.Y);
    }

    private void OnGripMove(object sender, MouseEventArgs e)
    {
        if (_grip is null || !ReferenceEquals(Mouse.Captured, sender))
        {
            return;
        }

        var now = OnScreen(e);
        var dx = now.X - _gripFrom.X;
        var dy = now.Y - _gripFrom.Y;

        // Measured from where the drag began rather than from the last move, so
        // dragging past the minimum and back again lands exactly where it should
        // instead of accumulating the difference.
        if (_grip.Contains('E'))
        {
            Width = Math.Max(MinWidth, _gripStart.Width + dx);
        }
        if (_grip.Contains('S'))
        {
            Height = Math.Max(MinHeight, _gripStart.Height + dy);
        }
        if (_grip.Contains('W'))
        {
            Width = Math.Max(MinWidth, _gripStart.Width - dx);
            Left = _gripStart.X + (_gripStart.Width - Width);
        }
        if (_grip.Contains('N'))
        {
            Height = Math.Max(MinHeight, _gripStart.Height - dy);
            Top = _gripStart.Y + (_gripStart.Height - Height);
        }

        e.Handled = true;
    }

    private void OnGripUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement grip)
        {
            grip.ReleaseMouseCapture();
        }
        _grip = null;
        e.Handled = true;

        // The size is part of the save, and having just changed it deliberately
        // is a good moment to keep it rather than waiting out the timer.
        SaveInBackground();
    }

    /// <summary>Right-click the body for what is behind the number.</summary>
    /// <remarks>
    /// <para><b>It opens when there is something in it, and not otherwise.</b>
    /// Neither visualiser is switched on from here — the squiggle and the
    /// falling grains in the title bar are the two switches — so this is a
    /// menu about what to do with one that is already running. With neither
    /// running it has nothing to offer, and an empty slab explains less than
    /// no slab at all.</para>
    ///
    /// <para>The entries come and go rather than greying out, for the same
    /// reason: an entry that cannot say what it would show is worse than no
    /// entry. Ready rather than merely on, for the browser, which takes a
    /// moment to come up and has no preset list until it has.</para>
    /// </remarks>
    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseRightButtonUp(e);

        if (_visMenu is null)
        {
            return;
        }

        RefreshVisMenu();

        // Nothing on means nothing to say. The menu is what to do with a
        // visualiser that is running, and both switches live in the title bar,
        // so with neither running this would be an empty slab that explains
        // nothing about why. Opening no menu is the same answer with less
        // furniture -- which is how this menu behaved before the powder had
        // anything in it.
        var anything = false;
        foreach (var row in _visMenu.Items)
        {
            if (row is MenuItem { Visibility: Visibility.Visible })
            {
                anything = true;
                break;
            }
        }
        if (!anything)
        {
            return;
        }

        e.Handled = true;
        _visMenu.PlacementTarget = this;
        _visMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
        _visMenu.IsOpen = true;
    }

    /// <summary>Bring the body menu up to date with what is actually running.</summary>
    private void RefreshVisMenu()
    {
        if (_visItem is not null)
        {
            // Only while the music visualiser is up and has reported its
            // presets. Off, or still starting, it has no list to offer.
            _visItem.Visibility = _milk is { Ready: true, Names.Count: > 0 }
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        if (_powderScenesItem is not null)
        {
            _powderScenesItem.Visibility = _powder is { Ready: true, Scenes.Count: > 0 }
                ? Visibility.Visible
                : Visibility.Collapsed;
        }


    }

    /// <summary>The scenario gallery, on what the manifest listed.</summary>
    /// <remarks>
    /// The same <see cref="Vis"/> window the presets use. It takes a list of
    /// names, which is all a scenario has to offer here — the author is not in
    /// that name on purpose, and is in <see cref="Credits"/> instead.
    /// </remarks>
    private void OpenPowderScenes()
    {
        if (_powder is not { Ready: true } powder || powder.Scenes.Count == 0)
        {
            return;
        }

        var names = new List<string>(powder.Scenes.Count);
        foreach (var scene in powder.Scenes)
        {
            names.Add(scene.Label);
        }

        var gallery = new Vis(names, powder.Wearing, index => powder.Wear(index))
        {
            Owner = this,
        };
        gallery.ShowDialog();
    }

    /// <summary>
    /// Stand the number back while somebody is using the powder.
    /// </summary>
    /// <remarks>
    /// <para>The Powder Toy's interface puts its element menu down the right
    /// edge and its tools along the bottom, and the number is a wall across the
    /// middle of both. Left as it is, control mode is a game you cannot see the
    /// controls of.</para>
    ///
    /// <para>So the number fades rather than leaves. Taking it off screen
    /// entirely was the other option and it is the wrong one: this is a game
    /// about a number, the number is still counting, and a player who has
    /// picked up the brush for a minute should still be able to see it go up.
    /// Dimmed, it reads as the backdrop it has temporarily become.</para>
    ///
    /// <para>Hit testing goes with it, so every click reaches the powder rather
    /// than landing on a glyph on the way.</para>
    /// </remarks>
    private void PowderDress()
    {
        var controlling = _powder is { Controlling: true };
        var ink = controlling ? 0.16 : 1.0;

        DigitsBox.Opacity = ink;
        MagnitudeBox.Opacity = ink;
        DigitsBox.IsHitTestVisible = !controlling;
        MagnitudeBox.IsHitTestVisible = !controlling;
    }

    /// <summary>The keyboard, while the powder has it.</summary>
    /// <remarks>
    /// Preview rather than the bubbling event, because the widget's own
    /// shortcuts would otherwise get first refusal on keys the interface wants
    /// — and it wants most of the alphabet. Nothing is forwarded unless the
    /// powder is actually being controlled, so the widget keeps every key it
    /// ever had the rest of the time.
    /// </remarks>
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (_powder is { Controlling: true } powder && powder.Typed(e.Key, true))
        {
            e.Handled = true;
            return;
        }
        base.OnPreviewKeyDown(e);
    }

    protected override void OnPreviewKeyUp(KeyEventArgs e)
    {
        if (_powder is { Controlling: true } powder && powder.Typed(e.Key, false))
        {
            e.Handled = true;
            return;
        }
        base.OnPreviewKeyUp(e);
    }

    /// <summary>Typed text, for the interface's own search and name boxes.</summary>
    protected override void OnPreviewTextInput(TextCompositionEventArgs e)
    {
        if (_powder is { Controlling: true } powder && powder.Wrote(e.Text))
        {
            e.Handled = true;
            return;
        }
        base.OnPreviewTextInput(e);
    }

    /// <summary>Put the powder on, or take it off.</summary>
    /// <remarks>
    /// <para>Takes the music visualiser off first when it goes on. They draw
    /// into sibling panels that both fill the widget, so running both would
    /// mean one of them painting over the other for no benefit and two engines
    /// running for one picture.</para>
    ///
    /// <para>The failure worth reporting is the native library being absent —
    /// a portable build assembled by hand, a depot that did not take the file.
    /// It is silent and permanent, so whoever asked for the mode gets told
    /// rather than left looking at an empty stage.</para>
    /// </remarks>
    private void SetPowder(bool on)
    {
        if (on == (_powder is not null))
        {
            return;
        }

        if (!on)
        {
            // Everything the powder is goes away here: the simulation thread
            // is joined, the native instance freed, the bitmap dropped and the
            // panel emptied. Nothing is kept warm for a second go.
            _powder?.Stop();
            _powder = null;
            PowderBox.Visibility = Visibility.Collapsed;
            PowderDress();
            ApplyMode();
            SaveInBackground();
            return;
        }

        // One visualiser at a time, and this is the whole of that rule.
        if (_milk is not null)
        {
            SetPulseSkin(false);
        }

        var powder = new Powder();
        PowderBox.Visibility = Visibility.Visible;

        if (!powder.Start(PowderBox))
        {
            var bad = powder.Trouble;
            powder.Stop();
            PowderBox.Visibility = Visibility.Collapsed;

            MessageBox.Show(
                this,
                $"The powder simulation could not be started."
                    + $"{Environment.NewLine}{Environment.NewLine}{bad}",
                "ngu",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            ApplyMode();
            return;
        }

        powder.Changed += (_, _) => Dispatcher.Invoke(PowderDress);
        _powder = powder;
        PowderDress();
        ApplyMode();
        SaveInBackground();
    }

    /// <summary>The visualisation gallery, on what the page reported.</summary>
    private void OpenVis()
    {
        if (_milk is not { Ready: true } milk || milk.Names.Count == 0)
        {
            return;
        }

        var gallery = new Vis(milk.Names, milk.Wearing, index => milk.Wear(index))
        {
            Owner = this,
        };
        gallery.ShowDialog();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        var wasClick = _pressed is not null && !_dragging;
        _pressed = null;
        _dragging = false;

        // A body click toggles the expanded view — but not over the clock or
        // the scope, where every digit of the number is exactly what was put
        // away. The corner number is the way back.
        if (wasClick && !_clockMode && !_scopeMode)
        {
            ToggleExpanded();
        }
    }

    /// <summary>
    /// The development back door: Ctrl+Alt+Shift+P unlocks every skin.
    /// </summary>
    /// <remarks>
    /// For working on skins and the picker without prestiging eighteen times
    /// first. It only ever grants — nothing resets, nothing is lost — and it
    /// takes a four-key chord aimed at a window that has to be clicked into
    /// focus first, so nobody falls into it. With Alt held WPF reports the key
    /// as <see cref="Key.System"/> and hides the real one in
    /// <see cref="KeyEventArgs.SystemKey"/>, hence the unwrap.
    /// </remarks>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.P
            && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift))
        {
            e.Handled = true;
            _progress.UnlockAll();

            // Everything downstream of ownership, brought up to date the same
            // way a prestige does it — and the flare, because the widget has
            // exactly one way of saying "that worked".
            MarkPrestige();
            _rollover = 1.0;
            SaveInBackground();
        }

        base.OnKeyDown(e);
    }

    /// <summary>
    /// The tallest a summary digit is allowed to get, in device-independent
    /// pixels.
    /// </summary>
    /// <remarks>
    /// A cap, not a target. This is the size the digits looked right at in a
    /// 570-wide window, and making the window wider does not make them bigger —
    /// it buys more of the number instead. Making it narrower does shrink them,
    /// because at that point there is nothing else to give.
    /// </remarks>
    private const double GlyphCap = 120;

    private int _figures = Naming.FewestFigures;

    /// <summary>
    /// How many significant figures the current window has room for, with the
    /// digits held at <see cref="GlyphCap"/>.
    /// </summary>
    /// <summary>
    /// Nominal width of one digit and of the decimal point, as fractions of the
    /// nominal glyph height.
    /// </summary>
    /// <remarks>
    /// <para><b>Fixed on purpose, rather than measured from the skin in use.</b>
    /// The art is not one shape — Cactus is square, most sets are 0.857, Kitten
    /// 0.714, and a type-only skin narrower than any of them — so measuring the
    /// live glyphs made the figure count depend on the skin. It filled every
    /// window beautifully and meant switching skin silently changed how precisely
    /// the number was quoted, which is worse than a little wasted margin.</para>
    ///
    /// <para>1.0 is the widest art there is, so no skin can overflow the cap:
    /// every one renders at or below <see cref="GlyphCap"/>, and the narrower
    /// sets simply sit in a little more space. Going over the cap would be the
    /// real failure; sitting under it is only ever cosmetic.</para>
    ///
    /// <para>0.17 for the point is measured — 21.2 against a glyph height of
    /// 129.6 — and is kept separate from the digits because a point is a fraction
    /// of a digit's width. Averaging the two together under-counts by about a
    /// figure.</para>
    /// </remarks>
    private const double NominalDigit = 1.00;
    private const double NominalPoint = 0.17;

    /// <remarks>
    /// The Viewbox scales uniformly, so when width is the binding constraint the
    /// rendered digit height is <c>glyphHeight * viewport / runWidth</c>. Setting
    /// that equal to the cap gives a width budget; the budget less the point,
    /// divided by one digit, is how many digits fit.
    /// </remarks>
    private int FitFigures()
    {
        // Measured against the *container*, never against the Viewbox. The
        // Viewbox is centre-aligned, so it sizes itself to its scaled content
        // rather than to the space it was offered — asking it how wide it is
        // answers with how wide the number already is, which makes this
        // calculation self-fulfilling and pins the figure count wherever it
        // started. Same trap FitFontSize documents for the expanded view.
        var viewport = Body.ActualWidth;

        // Nothing laid out yet. Keep what we had.
        if (viewport <= 1)
        {
            return _figures;
        }

        // Width alone, deliberately. Letting the row height lower the cap when
        // the window was shallow made this non-monotonic: measured, 130x72 gave
        // two figures where 200x120 gave one, because a shorter row meant a
        // smaller cap meant more glyphs across. Making a window smaller should
        // never show more of the number. Height still does its job — the Viewbox
        // shrinks the digits to fit it — it just no longer votes on how many
        // there are.
        //
        // The nominal height of one glyph, which is what Glyphs.Resize gives the
        // Image. Everything here is in those same pre-Viewbox units.
        var glyphHeight = GlyphSize * 1.35;
        var budget = glyphHeight * viewport / GlyphCap;

        // The upper bound is the skin's, not a constant: how many figures a
        // double can honestly carry depends on how much each digit is worth, so
        // a hexadecimal skin is held to seven where a decimal one gets nine.
        return _figures = Math.Clamp(
            (int)Math.Floor((budget - glyphHeight * NominalPoint) / (glyphHeight * NominalDigit)),
            Naming.FewestFigures,
            Naming.MostFigures(_palette.Radix));
    }

    /// <summary>
    /// Swap between the summary and every digit.
    /// </summary>
    /// <remarks>
    /// The window does <b>not</b> change size. It used to grow on expanding and
    /// shrink on collapsing, which meant clicking the number moved and resized
    /// the thing you had just deliberately placed. Both views take whatever size
    /// the window is and fit themselves to it, so the size stays the player's
    /// decision and clicking only changes what is drawn.
    /// </remarks>
    private void ToggleExpanded()
    {
        _expanded = !_expanded;
        ApplyMode();
    }

    /// <summary>Point the visuals at whichever mode is in force.</summary>
    /// <remarks>
    /// One place rather than toggles scattered through the handlers, because
    /// the modes share parts: the clock borrows the summary's digit and
    /// magnitude rows, the expanded view replaces both, the scope replaces
    /// everything, and the corner number belongs to the two views that put the
    /// number away. Deriving every visibility from the flags is what keeps a
    /// missed branch from leaving two views on screen at once.
    /// </remarks>
    private void ApplyMode()
    {
        // The scope takes the whole stage — it is a shape drawn to the room it
        // is given, and it has nothing to say about a magnitude. The splash
        // outranks every view while it is up: whichever mode was restored is
        // still ticking underneath, it just waits its turn on the stage.
        var typeset = !_scopeMode && !_splashing;

        DigitsBox.Visibility = typeset && !_expanded ? Visibility.Visible : Visibility.Collapsed;
        MagnitudeBox.Visibility = typeset && !_expanded ? Visibility.Visible : Visibility.Collapsed;
        FullNumber.Visibility = typeset && _expanded ? Visibility.Visible : Visibility.Collapsed;
        Wave.Visibility = _scopeMode && !_splashing ? Visibility.Visible : Visibility.Collapsed;

        // The corner number, and the way back from whichever view took the
        // stage off it.
        MiniNumberHit.Visibility = (_clockMode || _scopeMode) && !_splashing
            ? Visibility.Visible
            : Visibility.Collapsed;

        // The odometer rides along with the number's views, summary and
        // expanded both, but leaves the clock and the scope their stage — and
        // does not exist at all until the first prestige has given it a value.
        OdometerBox.Visibility = !_odometerScaled.IsZero && !_clockMode && !_scopeMode && !_splashing
            ? Visibility.Visible
            : Visibility.Collapsed;

        // The scrims ride with the stage. Either visualiser on means the
        // chrome and the corner numbers are sitting on a preset's colours,
        // which owe them nothing — the gradients give them their ground back.
        var staged = _milk is not null || _powder is not null;
        ScrimTop.Visibility = staged ? Visibility.Visible : Visibility.Collapsed;
        ScrimBottom.Visibility = staged ? Visibility.Visible : Visibility.Collapsed;

        // The toggles glow a little while they are on. What is on screen
        // already says which mode this is; the icons only have to agree.
        ClockButton.Opacity = _clockMode ? 0.85 : 0.5;
        // Off is off. While listening this is overwritten every frame by
        // Hear, which knows whether anything is actually arriving.
        ScopeMark.Opacity = Listening ? 0.62 : 0.5;
        PowderMark.Opacity = _powder is not null ? 0.85 : 0.5;

    }

    /// <summary>
    /// The largest size at which <paramref name="count"/> characters fit inside
    /// <paramref name="width"/> x <paramref name="height"/> — <b>on one line for
    /// as long as one line is possible</b>, and only wrapping once there is
    /// nowhere smaller left to go.
    /// </summary>
    /// <remarks>
    /// <para>A number is one thing. Breaking it across rows is a concession made
    /// when the alternative is illegibility, not a layout choice — so the type
    /// shrinks first, all the way down to the smallest size worth rendering, and
    /// only then does it wrap.</para>
    ///
    /// <para>At that floor a line holds a few hundred digits, which the number
    /// does not reach for a day or so of play. Past that, wrapping is genuinely
    /// the only option: a thousand digits on one line would be metres wide at any
    /// size at all.</para>
    ///
    /// <para>The wrapping branch starts from the analytic answer — every glyph
    /// occupies about <c>0.6f x 1.3f</c>, so <c>f = sqrt(area / (0.78 * count))</c>
    /// — and steps down until whole integer rows and columns genuinely fit.
    /// Rounding the column count down can push the last row over the edge, and
    /// the closed form does not know that.</para>
    /// </remarks>
    private static double FitFontSize(int count, double width, double height)
    {
        const double Advance = 0.60;
        const double LineHeight = 1.30;
        const double Smallest = 5;
        const double Largest = 128;

        if (count <= 0 || width <= 1 || height <= 1)
        {
            return 16;
        }

        // One line, if one line fits at a size worth reading. Bounded by the
        // height as well, or a short number in a tall window would be sized to
        // the width and overflow vertically.
        var oneLine = Math.Min(width / (count * Advance), height / LineHeight);
        if (oneLine >= Smallest)
        {
            return Math.Min(oneLine, Largest);
        }

        // Out of room to shrink, so it has to wrap.
        var size = Math.Min(Math.Sqrt(width * height / (Advance * LineHeight * count)), Largest);

        for (var i = 0; i < 64 && size > Smallest; i++)
        {
            var columns = Math.Max(1, Math.Floor(width / (size * Advance)));
            var rows = Math.Ceiling(count / columns);
            if (rows * size * LineHeight <= height)
            {
                break;
            }
            size *= 0.94;
        }

        return Math.Max(size, Smallest);
    }

    // ========================================================================
    //  Clock mode
    // ========================================================================

    /// <summary>Significant figures the corner number carries.</summary>
    /// <remarks>
    /// Three, fixed, rather than an answer from <see cref="FitFigures"/> —
    /// that answers "how many fit at the cap", and nothing about a label
    /// twelve pixels tall is at the cap. Three reads at a glance, which is all
    /// the corner is for.
    /// </remarks>
    private const int MiniFigures = 3;

    /// <summary>
    /// Rendered digit height, in device-independent pixels, below which the
    /// seconds come off the clock.
    /// </summary>
    private const double SecondsFloor = 48;

    /// <summary>Whether the clock is currently showing seconds.</summary>
    private bool _seconds = true;

    /// <summary>Draw the time, and the number small in the corner.</summary>
    /// <remarks>
    /// Through the same pipeline as the number, which is the whole trick: the
    /// glyphs neither know nor care that the string is a time. The art plays
    /// its transition clip when a digit flips — the seconds column at close to
    /// the pace the clips were made for — the colons have no art and fall back
    /// to type, exactly as the decimal point always has, and the idle loops
    /// carry the quiet stretches. The corner number is type, not art: at
    /// twelve pixels the pictures would be mud.
    /// </remarks>
    private void ShowClock(double dt, double time)
    {
        var (digits, label) = Clock.Compose(DateTime.Now, FitSeconds());
        Magnitude.Text = label;
        _glyphs.Show(digits, GlyphSize);

        // No rollover here — the clock gaining a digit at ten o'clock is not a
        // milestone — but a flare mid-decay when the mode switched still fades
        // out rather than freezing at whatever opacity it had.
        _rollover = Math.Max(0, _rollover - dt / FlareDecay);
        _flare.Opacity = _rollover * _rollover * 0.9;

        _glyphs.Animate(dt, time, _palette);

        ShowMiniNumber();
    }

    /// <summary>
    /// The number in the corner, for whichever view has taken the stage off it.
    /// </summary>
    private void ShowMiniNumber()
    {
        var (mantissa, magnitude) = Naming.Summarise(
            Value, MiniFigures, _palette.Radix, _notation);
        MiniNumber.Text = magnitude.Length == 0 ? mantissa : $"{mantissa} {magnitude}";
    }

    /// <summary>Whether the window is wide enough to show seconds.</summary>
    /// <remarks>
    /// The same trade <see cref="FitFigures"/> makes, in the same nominal
    /// units: surplus width buys more display — here the seconds — and a
    /// narrow window gives them up before the digits go illegible. Sized
    /// against the worst case of eight characters, six digits and two colons,
    /// so the answer cannot flap between "9:59:59" and "10:00:00". Width alone
    /// votes, as in FitFigures and for the same reason; the Viewbox handles
    /// the height. And unlike the number there is no cap above the floor: once
    /// the seconds are on there is nothing left for width to buy, so it buys
    /// size, which is what anyone making a clock enormous wanted.
    /// </remarks>
    private bool FitSeconds()
    {
        var viewport = Body.ActualWidth;

        // Nothing laid out yet. Keep what we had.
        if (viewport <= 1)
        {
            return _seconds;
        }

        // Rendered digit height when eight characters fill the width — the
        // Viewbox scales uniformly, so the nominal glyph size cancels out. A
        // colon costs about what the point does.
        var height = viewport / (6 * NominalDigit + 2 * NominalPoint);
        return _seconds = height >= SecondsFloor;
    }

    /// <summary>Show the clock, or the number again.</summary>
    /// <remarks>
    /// Entering drops the expanded view rather than remembering it: whoever
    /// comes back from a clock has been away a while, and the summary is the
    /// view that answers "how is it going" fastest. Saved immediately, like a
    /// difficulty change — a mode picked deliberately should survive a close
    /// that beats the autosave timer.
    /// </remarks>
    private void SetClockMode(bool on)
    {
        if (_clockMode == on)
        {
            return;
        }

        _clockMode = on;
        if (on)
        {
            _expanded = false;

            // One stage, three views. The scope steps off it here rather than
            // going on drawing behind the clock with its capture still open.
            // The scope is a skin now, and the clock has no business
            // taking someone's skin off. It only takes the stage.
            CloseEars();
        }

        ApplyMode();
        SaveInBackground();
    }

    private void OnClockToggle(object sender, MouseButtonEventArgs e)
    {
        // Handled, like the close: the press must not bubble to OnDrag, where
        // its release would read as a body click.
        e.Handled = true;
        SetClockMode(!_clockMode);
    }

    private void OnMiniNumber(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        SetClockMode(false);
        SetScopeMode(false);
    }

    // ========================================================================
    //  Scope mode
    // ========================================================================

    /// <summary>Draw whatever the machine is playing, once.</summary>
    /// <remarks>
    /// The point count comes off the scope's own width, so a resized widget
    /// gets more or fewer samples per pixel rather than the same line
    /// stretched. The buffer is reused between frames: a few hundred floats
    /// sixty times a second is not much, but it is not nothing either, and the
    /// only thing that changes its size is a drag on the edge of the window.
    /// </remarks>
    /// <summary>
    /// Keep the ear open and the beat current, whatever is drawn with it.
    /// </summary>
    /// <remarks>
    /// One place, called before the display modes branch, because two of them
    /// want the beat and they want the same one. Each mode advancing the
    /// tracker for itself would double-feed it on any frame they overlapped
    /// and starve it on any frame neither ran.
    /// </remarks>
    private void Hear(double dt)
    {
        if (!Listening)
        {
            return;
        }

        _ears ??= new Listen();
        _pulse ??= new Pulse();

        _tune.Watch(dt);
        _ears.Poll(dt);
        _pulse.Advance(_ears, dt, _tune);

        // Listening and hearing are not the same thing, and from outside the
        // widget they look identical: a loopback client is fed nothing at all
        // while its endpoint is idle, so a paused track, a player sending to a
        // different device, or one holding the device in exclusive mode all
        // arrive here as a scope that simply does not move.
        //
        // The squiggle answers it. Bright means audio is arriving; dim-but-lit
        // means the widget is listening and the endpoint is silent. Without
        // this the only way to tell a quiet room from a broken feature is to
        // go and read the code.
        ScopeMark.Opacity = _ears.Hearing ? 0.9 : 0.62;

        // The visualiser draws itself, on the browser's own clock. All it wants
        // from here is the newest window of what is playing -- and it wants that
        // every frame, because a page that stops being fed freezes rather than
        // fading out.
        _milk?.Feed(_ears);
    }

    /// <summary>Hand the glyphs the beat, as something they can wear.</summary>
    /// <remarks>
    /// Rebuilt every frame rather than kept: it is six doubles and a colour,
    /// and the alternative is a mutable object shared between the window and
    /// the glyph pool that both have to remember not to hold on to.
    /// </remarks>
    private void DressGlyphs()
    {
        if (!_pulseSkin || _pulse is null)
        {
            _glyphs.Beat = null;
            return;
        }

        // The visualiser has its own palette and does not want ours -- a
        // MilkDrop preset is a whole look, not a colour applied to one. This is
        // the digits' own flare on the beat, and nothing else reads it.
        var tint = Palette.Turn(_palette.Rollover, _pulse.Count * _tune.Turn, 0);

        _glyphs.Beat = new Surging(
            Lift: _pulse.Level,
            Reach: _tune.Reach,
            Core: _tune.Core,
            Swell: _tune.Swell,
            Stroke: _tune.Stroke,
            Level: _tune.Level,
            Tint: tint);
    }

    /// <summary>Is the widget listening at all?</summary>
    private bool Listening => _scopeMode || _pulseSkin;

    private void ShowScope(double dt)
    {
        WriteFigures(dt);

        // After the figures, not before: in the number style it is the length
        // of the number that decides how many marks there is room for.
        var points = Wave.Points;
        if (_wave.Length != points)
        {
            _wave = new float[points];
        }

        // False when nothing is playing. The scope holds and sinks the last
        // thing it heard rather than being handed the empty span, so a track
        // ending looks like a track ending.
        var live = _ears!.Trace(_wave, dt);

        // The beat came from Hear, off its own cursor on the ear rather than
        // off the samples just drawn. The display wants the newest window and
        // does not care what it skipped; a tracker that skips loses the beat.
        Wave.Beats = _pulse!.Count;
        Wave.Lift = _pulse.Level;

        Wave.Push(_wave, dt, live);

        ShowMiniNumber();
    }

    /// <summary>
    /// Decades past which the number is written out for the scope on a timer
    /// rather than every frame.
    /// </summary>
    /// <remarks>
    /// Writing a big integer out in digits is the one operation that becomes
    /// ruinous with size, and the expanded view is otherwise the only thing
    /// that pays it. Four hundred digits is nothing — a fraction of a
    /// millisecond — and the number spends most of a playthrough under it, so
    /// under that this runs every frame and the low digits tick as fast as
    /// they really change.
    /// </remarks>
    private const double FiguresEveryFrame = 400;

    /// <summary>Seconds between writings once the number is past that.</summary>
    /// <remarks>
    /// By then the scope is showing the leading hundred or so characters of a
    /// number thousands long, and those change about once a minute. Four times
    /// a second is indistinguishable from every frame at a fifteenth of the
    /// cost.
    /// </remarks>
    private const double FiguresEvery = 0.25;

    private double _sinceFigures = FiguresEvery;

    /// <summary>Hand the scope the number to ride on, if that is the style.</summary>
    private void WriteFigures(double dt)
    {
        if (Wave.Mode == Marks.Traced)
        {
            // The same few figures the summary shows. That style is the number
            // display as well as the scope — the digit row is hidden behind it
            // — and it is the only one where the count is set by what will fit
            // as a shape rather than by what will fit as a row.
            //
            // No throttle: Summarise takes a logarithm and formats four
            // characters. It never writes the number out, so it costs the same
            // at a thousand digits as at one.
            Wave.Figures = Naming.Summarise(
                Value, FitFigures(), _palette.Radix, _notation).Mantissa;
            return;
        }

        if (Wave.Mode != Marks.Number)
        {
            return;
        }

        _sinceFigures += dt;

        // The bit-length estimate, as everywhere else that asks how big the
        // number is without asking for the number.
        var small = (_scaled.GetBitLength() - Shift) * LogTwo <= FiguresEveryFrame;
        if (!small && _sinceFigures < FiguresEvery)
        {
            return;
        }

        _sinceFigures = 0;
        Wave.Figures = Naming.Digits(Value, _palette.Radix);
    }

    /// <summary>Show the audio, or the number again.</summary>
    /// <remarks>
    /// Exclusive with the clock and with the expanded view, the same way those
    /// two are with each other. Saved immediately, like a difficulty change —
    /// a mode picked deliberately should survive a close that beats the
    /// autosave timer.
    /// </remarks>
    private void SetScopeMode(bool on)
    {
        if (_scopeMode == on)
        {
            return;
        }

        _scopeMode = on;
        if (on)
        {
            _expanded = false;
            _clockMode = false;
        }
        else
        {
            CloseEarsIfIdle();
        }

        ApplyMode();
        SaveInBackground();
    }

    /// <summary>Let go of the audio endpoint.</summary>
    /// <summary>Let go of the ear, but only if nothing still wants it.</summary>
    /// <remarks>
    /// The scope and the skin surge are separate stops on the same ring and
    /// either can be listening. Whichever switches off asks; the ear closes
    /// when the answer is neither.
    /// </remarks>
    private void CloseEarsIfIdle()
    {
        if (Listening)
        {
            return;
        }

        CloseEars();
    }

    private void CloseEars()
    {
        _ears?.Dispose();
        _ears = null;

        // The swell goes with it, or switching back on would open on whatever
        // colour and size the last beat happened to leave behind.
        _pulse = null;
        Wave.Lift = 0;
        _glyphs.Beat = null;
    }

    /// <summary>
    /// The music button: the visualiser behind the number, on or off.
    /// </summary>
    /// <remarks>
    /// One thing rather than a ring of four. It used to cycle scope styles and
    /// the surge and off, which meant the button's meaning depended on where
    /// in the ring you happened to be -- and two of those stops are skins now.
    /// What is left is the one thing that is genuinely a switch.
    /// </remarks>
    private void OnScopeToggle(object sender, MouseButtonEventArgs e)
    {
        // Handled, like the clock and the close: the press must not bubble to
        // OnDrag, where its release would read as a body click.
        e.Handled = true;
        SetPulseSkin(!_pulseSkin);
        SaveInBackground();
    }

    /// <summary>
    /// The powder button: the simulation behind the number, on or off.
    /// </summary>
    /// <remarks>
    /// A switch and not a ring, like the squiggle beside it. Which scenario is
    /// playing is a different question from whether anything is, and it is
    /// asked in the body's right-click menu where there is room to answer it.
    /// </remarks>
    private void OnPowderToggle(object sender, MouseButtonEventArgs e)
    {
        // Handled, like the squiggle and the clock: the press must not bubble
        // to OnDrag, where its release would read as a body click.
        e.Handled = true;
        SetPowder(_powder is null);
    }

    /// <summary>
    /// The squiggle advances: off, then each style in turn, then off again.
    /// </summary>
    /// <remarks>
    /// A ring rather than a toggle, and the only way in: off, the digits on
    /// the wave, the wave bent into the number, off again. Three presses round,
    /// which is short enough that the button still behaves like a button.
    ///
    /// The styles had a row in the right-click menu for a while as well. It was
    /// redundant the moment the squiggle cycled — two ways to reach the same
    /// two things, one of which was a settings menu asking about something you
    /// change by looking at it.
    /// </remarks>
    private void Cycle()
    {
        var styles = Enum.GetValues<Marks>();

        if (_pulseSkin)
        {
            // Last stop. Round to silence, and wind the style back so the next
            // press starts the ring rather than ending it again.
            SetPulseSkin(false);
            Restyle(styles[0]);
        }
        else if (!_scopeMode)
        {
            SetScopeMode(true);
        }
        else
        {
            var next = Array.IndexOf(styles, Wave.Mode) + 1;
            if (next < styles.Length)
            {
                Restyle(styles[next]);
            }
            else
            {
                // Past the last scope style is the one that gives the stage
                // back: still listening, but the number is the number again
                // and only the skin moves.
                //
                // The surge goes on before the scope goes off, so Listening
                // never dips false between the two and the ear is not torn
                // down and rebuilt -- which would drop the beat and spend a
                // couple of seconds finding it again, on a transition where
                // the music never stopped.
                SetPulseSkin(true);
                SetScopeMode(false);
            }
        }

        SaveInBackground();
    }

    /// <summary>Surge the skin on the beat, or stop.</summary>
    private void SetPulseSkin(bool on)
    {
        if (_pulseSkin == on)
        {
            return;
        }

        _pulseSkin = on;

        if (on)
        {
            // One visualiser at a time, and this is the other half of that
            // rule — SetPowder does the same in reverse. Whichever is asked
            // for wins, and the one it displaces is not hidden but destroyed:
            // the simulation thread joins, the native instance is freed, the
            // bitmap goes. Two engines running to show one picture is two
            // engines too many.
            SetPowder(false);
            Pour();
        }
        else
        {
            // Everything the visualiser is goes away here: the control comes out
            // of the tree, the browser process ends, and the widget is back to
            // what it was before anybody asked. That is the whole reason it is
            // built on demand rather than kept warm.
            _milk?.Stop();
            _milk = null;
            MilkBox.Visibility = Visibility.Collapsed;

            CloseEarsIfIdle();
        }

        ApplyMode();
    }

    /// <summary>Build the visualiser, and say so if it cannot be built.</summary>
    /// <remarks>
    /// Deliberately not awaited. Standing up a browser takes a moment, and the
    /// widget has a number to keep counting while it happens -- so the mode
    /// switches immediately, the stage stays empty for a beat or two, and the
    /// visualiser appears when it is ready. The failure that matters is the
    /// runtime being absent, which is silent and permanent and therefore worth
    /// actually telling somebody about.
    /// </remarks>
    private async void Pour()
    {
        var milk = new Milk();
        _milk = milk;

        // Visible first, and this is not cosmetic ordering. The composition
        // control finishes initialising off its own Loaded event, and a
        // collapsed element never raises one -- so keeping the stage hidden
        // until the visualiser was ready meant it could never become ready, and
        // the await simply never returned.
        MilkBox.Visibility = Visibility.Visible;

        await milk.Start(MilkBox);

        // Turned off again while it was starting, or replaced by another go.
        if (!ReferenceEquals(_milk, milk))
        {
            milk.Stop();
            return;
        }

        if (milk.Trouble is { } bad)
        {
            _milk = null;
            MilkBox.Visibility = Visibility.Collapsed;
            SetPulseSkin(false);

            MessageBox.Show(
                this,
                $"The music visualiser needs Microsoft Edge WebView2, and it "
                    + $"could not be started.{Environment.NewLine}{Environment.NewLine}{bad}",
                "ngu",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }
    }

    /// <summary>Point the scope at a style, and give it what that style needs.</summary>
    private void Restyle(Marks marks)
    {
        Wave.Mode = marks;

        // Both of the number's styles count their marks off the number itself,
        // so the characters have to be there before the next frame asks how
        // many there is room for.
        _sinceFigures = FiguresEvery;
        WriteFigures(0);
    }

    // ========================================================================
    //  The menus
    // ========================================================================

    /// <summary>
    /// Build the dropdowns the chrome icons open, from the arrays that define
    /// their contents.
    /// </summary>
    /// <remarks>
    /// <para>There is no right-click menu any more. Each of the things it held
    /// has its own icon in the chrome row, and the icons that need a list —
    /// difficulty and notation — drop one under themselves the way the
    /// prestige star always has. The skin icon needs no list at all: it opens
    /// the <see cref="Picker"/>, which shows the artwork a menu never
    /// could.</para>
    ///
    /// <para>Built rather than declared in XAML, so that adding a difficulty
    /// to <see cref="Difficulty.All"/> is still all that adding one takes. A
    /// hand-written list here would be a second place to forget, and this
    /// codebase has already been bitten once by a skin that existed but could
    /// never be reached.</para>
    /// </remarks>
    /// <summary>
    /// The emblem for a menu row, or null when there is no such picture.
    /// </summary>
    /// <remarks>
    /// <para>Struck-brass medallions, generated as one set against a shared
    /// guide and keyed off magenta like every other picture here. They are the
    /// difference between a menu that looks composed and a menu that looks like
    /// a list of strings.</para>
    ///
    /// <para>Missing art returns null, which the row template renders as an
    /// empty column of the same width -- so a menu with no emblems at all is
    /// merely plain, never misaligned. That is the same degrade the digits and
    /// the achievements take.</para>
    /// </remarks>
    private static Image? Emblem(string name)
    {
        var path = System.IO.Path.Combine(
            AppContext.BaseDirectory, "Assets", "Menu", name + ".png");
        if (!System.IO.File.Exists(path))
        {
            return null;
        }

        try
        {
            var source = new BitmapImage();
            source.BeginInit();
            source.UriSource = new Uri(path);
            source.CacheOption = BitmapCacheOption.OnLoad;
            // Twice the drawn size, so it still reads on a 200% display.
            source.DecodePixelWidth = 40;
            source.EndInit();
            source.Freeze();

            return new Image
            {
                Source = source,
                Width = 18,
                Height = 18,
                Stretch = Stretch.Uniform,
                Opacity = 0.9,
            };
        }
        catch
        {
            // A picture is not worth an exception. The row goes without.
            return null;
        }
    }

    private void BuildMenu()
    {
        _difficultyMenu = new ContextMenu { Style = (Style)Resources["Slab"] };
        foreach (var difficulty in Difficulty.All)
        {
            var item = new MenuItem
            {
                Header = difficulty.Name,
                IsCheckable = true,
                Style = (Style)Resources["Row"],
                Icon = Emblem("diff_" + difficulty.Name.ToLowerInvariant()),
            };
            item.Click += (_, _) =>
            {
                _difficulty = difficulty;
                RefreshMenu();
                SaveInBackground();
            };
            _difficultyMenu.Items.Add(item);
        }

        // What the magnitudes are called. The ladders come from the named-number
        // registry; the entries come from the enum, so a new notation in
        // Naming.cs appears here without a second list to forget.
        _notationMenu = new ContextMenu { Style = (Style)Resources["Slab"] };
        foreach (var notation in Enum.GetValues<Notation>())
        {
            var item = new MenuItem
            {
                Header = Label(notation),
                Tag = notation,
                IsCheckable = true,
                Style = (Style)Resources["Row"],
                Icon = Emblem("note_" + notation.ToString().ToLowerInvariant()),
            };
            item.Click += (_, _) =>
            {
                _notation = notation;
                RefreshMenu();
                SaveInBackground();
            };
            _notationMenu.Items.Add(item);
        }

        // What the window is made of. Ordered by how much gets through rather
        // than by the enum, whose numbering is Windows' and runs clear, solid,
        // tinted — an order nobody reading a menu would choose.
        _glassMenu = new ContextMenu { Style = (Style)Resources["Slab"] };
        foreach (var glass in GlassOrder)
        {
            var item = new MenuItem
            {
                Header = Label(glass),
                Tag = glass,
                IsCheckable = true,
                Style = (Style)Resources["Row"],
                Icon = Emblem("glass_" + Label(glass).ToLowerInvariant()),
            };
            item.Click += (_, _) =>
            {
                _glass = glass;

                // Through the guard, not straight to the compositor. Choosing
                // a material is the moment it most obviously has to take, and a
                // single apply of it sometimes does not — the policy has to
                // differ from whatever Windows believes it is holding, and one
                // call cannot know whether it does. Half a second of dressing
                // settles it either way.
                //
                // Still not through ApplyPalette: the rest of that method is
                // the skin's colours and an art load that has not changed.
                Redress();
                RefreshMenu();
                SaveInBackground();
            };
            _glassMenu.Items.Add(item);
        }

        // Prestige, and the unlock it pays for — hung off the corner star.
        // See OnPrestigeMark.
        _prestigeItem = new MenuItem
        {
            Style = (Style)Resources["Row"],
            Icon = Emblem("star_prestige"),
        };
        _prestigeItem.Click += (_, _) => Prestige();

        _unlockItem = new MenuItem
        {
            Style = (Style)Resources["Row"],
            Icon = Emblem("star_unlock"),
        };
        _unlockItem.Click += (_, _) => OpenPicker();

        // The action sits at the top level here rather than under a header of
        // its own. That header was there to make firing it take two deliberate
        // clicks, and it still does: the star is a small target that has to be
        // hit on purpose, and the entry it opens spells out what it is about
        // to do. A submenu on top of that would be ceremony.
        // The achievements sit under the star because they pay into the
        // same purse: an achievement's credit is a prestige's credit, so
        // the place you go to spend one is the place you go to see where
        // they come from.
        _awardsItem = new MenuItem
        {
            Style = (Style)Resources["Row"],
            Icon = Emblem("star_awards"),
        };
        _awardsItem.Click += (_, _) => OpenAwards();

        _starMenu = new ContextMenu { Style = (Style)Resources["Slab"] };
        _starMenu.Items.Add(_prestigeItem);
        _starMenu.Items.Add(_unlockItem);
        _starMenu.Items.Add(_awardsItem);
        _starMenu.Opened += (_, _) => RefreshStar();

        // The body's own menu, which exists for one thing. It is not the old
        // settings menu coming back: those moved into the title bar and stayed
        // there. This is the visualiser, which has nowhere else to live —
        // a hundred presets is not a row of icons.
        _visItem = new MenuItem
        {
            Style = (Style)Resources["Row"],
            Header = "Change vis…",
            Icon = Emblem("vis_change"),
        };
        _visItem.Click += (_, _) => OpenVis();

        // No entry for switching the powder on or off. The falling-grains
        // icon in the title bar is that switch, exactly as the squiggle beside
        // it is the music visualiser's, and this menu is what to do with what
        // the switch turned on -- which is why it has nothing to say until
        // something is on. Same shape as Change vis, one row along.

        _powderScenesItem = new MenuItem
        {
            Style = (Style)Resources["Row"],
            Header = "Change scenario…",
        };
        _powderScenesItem.Click += (_, _) => OpenPowderScenes();

        // Handing the brush over is built and is not wired up. Everything it
        // needs is in place -- Powder.Control stands the real interface up, the
        // library carries it, the input path is written -- but left clicks were
        // not being let go of cleanly on the way back out, and a mode you can
        // enter and not fully leave is not a mode to ship.
        //
        // Putting it back is a field, these two lines, one Items.Add below, and
        // the block in RefreshVisMenu that sets its wording:
        //
        //   private MenuItem? _powderControlItem;
        //
        //   _powderControlItem = new MenuItem { Style = (Style)Resources["Row"] };
        //   _powderControlItem.Click += (_, _) => _powder?.Control(_powder is { Controlling: false });
        //   _visMenu.Items.Add(_powderControlItem);
        //
        //   _powderControlItem.Visibility = _powder is { Ready: true }
        //       ? Visibility.Visible : Visibility.Collapsed;
        //   _powderControlItem.Header = _powder is { Controlling: true }
        //       ? "Stop controlling the powder" : "Control the powder";

        _visMenu = new ContextMenu { Style = (Style)Resources["Slab"] };
        _visMenu.Items.Add(_visItem);
        _visMenu.Items.Add(_powderScenesItem);

        // Everything that depends on the current settings is brought up to
        // date when a menu opens, rather than kept fresh from the tick — the
        // menus are the only things that read it.
        _visMenu.Opened += (_, _) => RefreshVisMenu();
        _difficultyMenu.Opened += (_, _) => RefreshMenu();
        _notationMenu.Opened += (_, _) => RefreshMenu();
        _glassMenu.Opened += (_, _) => RefreshMenu();

        RefreshMenu();
    }

    /// <summary>The dropdowns the difficulty, notation and glass icons open.</summary>
    private ContextMenu? _difficultyMenu;
    private ContextMenu? _notationMenu;
    private ContextMenu? _glassMenu;

    /// <summary>The body's right-click menu: what is behind the number, and who made it.</summary>
    private ContextMenu? _visMenu;
    private MenuItem? _visItem;
    private MenuItem? _powderScenesItem;

    /// <summary>The star's popup, and the entries in it.</summary>
    private ContextMenu? _starMenu;
    private MenuItem? _prestigeItem;
    private MenuItem? _unlockItem;
    private MenuItem? _awardsItem;

    /// <summary>
    /// Open a chrome icon's dropdown under the icon that was pressed.
    /// </summary>
    /// <remarks>
    /// Anchored under the icon rather than at the pointer, so the menu is
    /// attached to the thing that opened it — the same choice the prestige
    /// star makes. The press is handled for the same reason the star's is:
    /// it must not reach <c>OnDrag</c>, where its release would read as a
    /// click on the body and toggle the view out from under the menu.
    /// </remarks>
    private static void OpenUnder(ContextMenu? menu, object icon, MouseButtonEventArgs e)
    {
        e.Handled = true;

        if (menu is null)
        {
            return;
        }

        menu.PlacementTarget = (UIElement)icon;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    /// <summary>Straight into the skin gallery — the Picker is the menu.</summary>
    private void OnSkinIcon(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        OpenPicker();
    }

    private void OnDifficultyIcon(object sender, MouseButtonEventArgs e) =>
        OpenUnder(_difficultyMenu, sender, e);

    private void OnNotationIcon(object sender, MouseButtonEventArgs e) =>
        OpenUnder(_notationMenu, sender, e);

    private void OnGlassIcon(object sender, MouseButtonEventArgs e) =>
        OpenUnder(_glassMenu, sender, e);

    /// <summary>
    /// Bring the dropdowns up to date: tick the difficulty and the notation
    /// currently in force.
    /// </summary>
    private void RefreshMenu()
    {
        if (_difficultyMenu is null || _notationMenu is null || _glassMenu is null)
        {
            return;
        }

        for (var i = 0; i < _difficultyMenu.Items.Count; i++)
        {
            ((MenuItem)_difficultyMenu.Items[i]!).IsChecked = ReferenceEquals(Difficulty.All[i], _difficulty);
        }

        foreach (MenuItem item in _notationMenu.Items)
        {
            item.IsChecked = item.Tag is Notation notation && notation == _notation;
        }

        foreach (MenuItem item in _glassMenu.Items)
        {
            item.IsChecked = item.Tag is Glass glass && glass == _glass;
        }
    }

    /// <summary>
    /// The materials in the order the menu offers them: how much of the desktop
    /// survives, most to least.
    /// </summary>
    /// <remarks>
    /// Not <c>Enum.GetValues</c>, unlike the notation menu. The numbering
    /// belongs to Windows' <c>ACCENT_STATE</c> and puts solid second, between
    /// clear and tinted, which is the one order a list of these could not be in.
    /// The cost of writing it out is that a new material has to be added twice;
    /// there will not be a new material, since there are only the five.
    /// </remarks>
    private static readonly Glass[] GlassOrder =
        [Glass.Off, Glass.Sheet, Glass.Blur, Glass.Acrylic, Glass.Solid];

    /// <summary>What a notation is called in the menu.</summary>
    /// <remarks>
    /// Off the enum rather than on it, like the scope styles: the enum names
    /// are identifiers and these are the words a player reads.
    /// </remarks>
    private static string Label(Notation notation) => notation switch
    {
        Notation.Short => "Short scale",
        Notation.Long => "Long scale",
        Notation.Indian => "Indian",
        Notation.Myriad => "Myriad",
        Notation.Si => "SI prefixes",
        _ => notation.ToString(),
    };

    /// <summary>What a material is called in the menu.</summary>
    /// <remarks>
    /// Named for the look rather than for the mechanism: nobody choosing how
    /// their widget sits on the desktop is thinking about accent states, and
    /// "Clear" is what <see cref="Glass.Off"/> does — the enum name is about
    /// there being no material, which is a fact about the compositor.
    /// </remarks>
    private static string Label(Glass glass) => glass switch
    {
        Glass.Off => "Clear",
        Glass.Sheet => "Tinted",
        Glass.Blur => "Blurred",
        Glass.Acrylic => "Frosted",
        Glass.Solid => "Solid",
        _ => glass.ToString(),
    };

    /// <summary>
    /// Word the star's entries for wherever the number currently is.
    /// </summary>
    /// <remarks>
    /// Split from <see cref="RefreshMenu"/> when prestige moved off the
    /// right-click: the two menus open independently now, and each brings its
    /// own contents up to date as it opens rather than either paying for the
    /// other's.
    /// </remarks>
    private void RefreshStar()
    {
        if (_prestigeItem is null || _unlockItem is null)
        {
            return;
        }

        var locked = _progress.Locked.Count;
        var ready = _progress.Ready(Value);

        // The entry says what it will do, not what it is called, because it is
        // one click from doing it. While the number is short of the threshold
        // it states what has been reached instead — the star reflects standing,
        // not the distance to the next one. Only a player who has never
        // prestiged sees the goal named, because for them there is no standing
        // to state and this dimmed entry is the only place the game says what
        // the first prestige is waiting for.
        _prestigeItem.IsEnabled = ready;
        _prestigeItem.Header = !ready
            ? _progress.Prestiges > 0
                ? $"You've reached Prestige {_progress.Prestiges}"
                : $"Prestige — at {_progress.ThresholdName}"
            : "Prestige Available";

        var credits = _progress.Credits;
        _unlockItem.Visibility = credits > 0 && locked > 0 ? Visibility.Visible : Visibility.Collapsed;
        _unlockItem.Header = credits > 1 ? $"Unlock a skin ({credits})" : "Unlock a skin";

        if (_awardsItem is not null)
        {
            _awardsItem.Header =
                $"Achievements — {_progress.EarnedCount} of {Achievement.All.Count}";
        }
    }

    private void OnClose(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        Close();
    }
}
