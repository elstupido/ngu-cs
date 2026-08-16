using System.Diagnostics;
using System.IO;
using System.Numerics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace Ngu;

public partial class MainWindow : Window
{
    /// <summary>
    /// The number, exactly. <see cref="BigInteger"/> is in the base class
    /// library, so it costs no dependency and has no ceiling — a <c>double</c>
    /// reaches infinity inside a day of play and stays there, which for a game
    /// about a number going up is fatal rather than merely imprecise.
    /// </summary>
    private BigInteger _value = BigInteger.Zero;

    /// <summary>
    /// Exact integer growth at a fixed rate: <c>v = v + v/divisor + base</c>.
    /// That is what makes every digit real — a continuous model multiplies by an
    /// irrational, so the low digits would be rounding noise dressed as score.
    /// </summary>
    /// <remarks>
    /// Slowed 16x from the original. The shape of the curve is untouched because
    /// <c>Base * Divisor</c> is held constant — that product is what sets the
    /// curve, and the two terms only trade off against each other to set its
    /// speed. Change one without the other and the whole game is retuned rather
    /// than merely slowed.
    /// </remarks>
    private static readonly BigInteger Divisor = 1 << 22;
    private static readonly BigInteger Base = 5;

    private const double TickHz = 60.0;

    /// <summary>
    /// Nominal glyph size. The Viewbox scales whatever this produces to fill the
    /// widget, so this only sets the resolution the text is laid out at.
    /// </summary>
    private const double GlyphSize = 96;

    /// <summary>Seconds for the rollover flare to fade.</summary>
    private const double FlareDecay = 0.7;

    private readonly DispatcherTimer _timer = new(DispatcherPriority.Render);
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Glyphs _glyphs;
    private Palette _palette = Palette.Default;

    private double _last;

    /// <summary>1 the moment the number gains a digit, decaying to 0.</summary>
    private double _rollover;

    /// <summary>Showing every digit rather than the summary.</summary>
    private bool _expanded;

    /// <summary>The widget's resting size, kept so it can be restored.</summary>
    private Size _compactSize;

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

        SourceInitialized += (_, _) =>
        {
            // WPF's composition target paints an opaque colour behind
            // everything, and will happily paint it straight over DWM's
            // material. Clearing it is what actually lets the acrylic be seen —
            // extending the frame alone leaves a solid black rectangle, which is
            // exactly as useful as no acrylic at all.
            if (PresentationSource.FromVisual(this) is HwndSource source
                && source.CompositionTarget is not null)
            {
                source.CompositionTarget.BackgroundColor = Colors.Transparent;
            }

            Acrylic.ExtendFrame(this);
            Acrylic.RoundCorners(this);
            ApplyPalette();
        };

        _timer.Interval = TimeSpan.FromSeconds(1.0 / TickHz);
        _timer.Tick += Tick;
        _timer.Start();
    }

    /// <summary>
    /// Which skin request is current. Bumped on every switch so a set that
    /// finishes loading after the player has moved on is discarded rather than
    /// appearing over the top of a newer choice.
    /// </summary>
    private int _skinRequest;

    private async void ApplyPalette()
    {
        // The colours land immediately — tint, chrome, flare — so the switch is
        // felt on the click rather than whenever the art happens to arrive.
        Acrylic.Apply(this, _palette.Tint);
        Magnitude.Foreground = new SolidColorBrush(_palette.Magnitude);
        CloseButton.Foreground = new SolidColorBrush(_palette.Chrome);
        _flare.Color = _palette.Rollover;
        Title = $"ngu — {_palette.Name}";

        // The art follows, off the UI thread. The previous set stays on screen
        // until the new one is ready: swapping to type for the second it takes
        // to decode, then swapping back, is a more conspicuous glitch than the
        // digits simply changing a moment late.
        var request = ++_skinRequest;
        var wanted = _palette;
        var film = await Film.LoadAsync(wanted.Art);

        if (request != _skinRequest)
        {
            // Overtaken — the player kept clicking. Dropping this on the floor
            // is what lets it be collected instead of lingering.
            return;
        }

        // Art if the skin has any, type if not. The widget works either way, so
        // a missing or half-finished set degrades to Sitka rather than nothing.
        _glyphs.Film = film;
    }

    private void Tick(object? sender, EventArgs e)
    {
        var now = _clock.Elapsed.TotalSeconds;
        var dt = Math.Min(now - _last, 0.1);
        _last = now;

        _value += _value / Divisor + Base;

        if (_expanded)
        {
            // `ToString()` on a big integer is the one operation that becomes
            // ruinous with size — three orders of magnitude dearer than a tick
            // at a million digits. It is confined to this branch deliberately:
            // the summary view never calls it, so an idle widget never pays it.
            ShowEveryDigit(_value.ToString());
            return;
        }

        var (mantissa, magnitude) = Format(_value);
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
    /// Three significant figures, and the magnitude spelled out in full —
    /// "Thousand", not "k".
    /// </summary>
    /// <remarks>
    /// Never calls <c>ToString()</c> to find the number's size. Decimal
    /// conversion of a big integer is the operation that becomes ruinous as the
    /// number grows — at a million digits it is three orders of magnitude dearer
    /// than a tick, and doing it per frame is what makes an idle game seize up
    /// years in. The digit count comes off the logarithm instead.
    /// </remarks>
    private static (string Mantissa, string Magnitude) Format(BigInteger value)
    {
        if (value < 1000)
        {
            return (value.ToString(), string.Empty);
        }

        var digits = (int)Math.Floor(BigInteger.Log10(value)) + 1;
        var tier = (digits - 1) / 3;
        var scaled = (double)value / Math.Pow(1000, tier);

        // Rounding can push 999.9 over a tier boundary; promote rather than
        // print "1000 Thousand".
        if (scaled >= 999.5)
        {
            scaled /= 1000;
            tier++;
        }

        var mantissa = scaled switch
        {
            >= 100 => scaled.ToString("F0"),
            >= 10 => scaled.ToString("F1"),
            _ => scaled.ToString("F2"),
        };

        return (mantissa, TierName(tier).ToUpperInvariant());
    }

    private static readonly string[] Tiers =
    [
        "", "Thousand", "Million", "Billion", "Trillion", "Quadrillion",
        "Quintillion", "Sextillion", "Septillion", "Octillion", "Nonillion",
        "Decillion",
    ];

    private static string TierName(int tier) =>
        tier < Tiers.Length ? Tiers[tier] : $"e{tier * 3}";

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

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        var wasClick = _pressed is not null && !_dragging;
        _pressed = null;
        _dragging = false;

        if (wasClick)
        {
            ToggleExpanded();
        }
    }

    /// <summary>
    /// Swap between the summary and every digit, growing the widget to hold
    /// them.
    /// </summary>
    private void ToggleExpanded()
    {
        _expanded = !_expanded;

        if (!_expanded)
        {
            FullNumber.Visibility = Visibility.Collapsed;
            DigitsBox.Visibility = Visibility.Visible;
            MagnitudeBox.Visibility = Visibility.Visible;
            Resize(_compactSize);
            return;
        }

        _compactSize = new Size(Width, Height);
        DigitsBox.Visibility = Visibility.Collapsed;
        MagnitudeBox.Visibility = Visibility.Collapsed;
        FullNumber.Visibility = Visibility.Visible;
        Resize(ExpandedSize(DigitCount()));
    }

    /// <summary>
    /// Grow and shrink about the centre. Anchoring at the top-left would shove
    /// the widget off a screen edge every time it expanded.
    /// </summary>
    private void Resize(Size size)
    {
        Left += (Width - size.Width) / 2;
        Top += (Height - size.Height) / 2;
        Width = size.Width;
        Height = size.Height;
    }

    /// <summary>Smallest widget that holds this many digits comfortably.</summary>
    private static Size ExpandedSize(int digits)
    {
        // A monospace glyph occupies roughly 0.6 x 1.3 of its size, and the box
        // is 16:9 — so solve for the width that fits them all, then clamp.
        const double PerGlyph = 15 * 0.62 * (15 * 1.3);
        var area = Math.Max(digits, 1) * PerGlyph / 0.75;
        var width = Math.Sqrt(area * 16.0 / 9.0);

        width = Math.Clamp(width, 360, 1000);
        return new Size(width, Math.Clamp(width * 9.0 / 16.0, 180, 560));
    }

    /// <summary>
    /// The largest monospace size at which <paramref name="count"/> characters
    /// still fit inside <paramref name="width"/> x <paramref name="height"/>,
    /// wrapping into rows.
    /// </summary>
    /// <remarks>
    /// Starts from the analytic answer — every glyph occupies about
    /// <c>0.6f x 1.3f</c>, so <c>f = sqrt(area / (0.78 * count))</c> — and then
    /// steps down until the whole integer rows and columns genuinely fit.
    /// Rounding the column count down can push the last row over the edge, and
    /// the closed form does not know that.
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

    private int DigitCount() =>
        _value.IsZero ? 1 : (int)Math.Floor(BigInteger.Log10(_value)) + 1;

    /// <summary>Right-click cycles the skin, until there is a proper menu.</summary>
    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
    {
        _palette = _palette.Next();
        ApplyPalette();
        e.Handled = true;
    }

    private void OnClose(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        Close();
    }
}
