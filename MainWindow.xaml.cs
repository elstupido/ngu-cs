using System.Numerics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace Ngu;

/// <summary>
/// The widget. For now it proves the window works; the game grows into it.
/// </summary>
public partial class MainWindow : Window
{
    /// <summary>
    /// The number, exactly. <see cref="BigInteger"/> is in the base class
    /// library, so unlike the previous build this costs no dependency and has no
    /// ceiling — a <c>double</c> would hit infinity inside a day of play and
    /// stay there, which for a game about a number going up is fatal rather than
    /// merely imprecise.
    /// </summary>
    private BigInteger _value = BigInteger.Zero;

    /// <summary>
    /// Growth is exact integer arithmetic at a fixed rate: every tick,
    /// <c>v = v + v/divisor + base</c>. That is what makes every digit real. A
    /// continuous model multiplies by an irrational, so the low digits would be
    /// rounding noise dressed up as score.
    /// </summary>
    private static readonly BigInteger Divisor = 1 << 18;
    private static readonly BigInteger Base = 80;

    private const double TickHz = 60.0;

    private readonly DispatcherTimer _timer = new(DispatcherPriority.Render);

    public MainWindow()
    {
        InitializeComponent();

        _timer.Interval = TimeSpan.FromSeconds(1.0 / TickHz);
        _timer.Tick += Tick;
        _timer.Start();
    }

    private void Tick(object? sender, EventArgs e)
    {
        _value += _value / Divisor + Base;

        var (mantissa, magnitude) = Format(_value);
        Value.Text = mantissa;
        Magnitude.Text = magnitude;
    }

    /// <summary>
    /// Three significant figures, and the magnitude spelled out in full —
    /// "Thousand", not "k".
    /// </summary>
    /// <remarks>
    /// Deliberately does not call <c>ToString()</c> on the value to find its
    /// size. Decimal conversion of a big integer is the one operation that gets
    /// catastrophically slow as the number grows — at a million digits it is
    /// three orders of magnitude more expensive than a tick, and doing it every
    /// frame is what makes an idle game seize up years in. Digit count comes off
    /// the bit length instead, which is O(1).
    /// </remarks>
    private static (string Mantissa, string Magnitude) Format(BigInteger value)
    {
        if (value < 1000)
        {
            return (value.ToString(), string.Empty);
        }

        // log10 from the bit length: cheap, and never touches the decimal form.
        var digits = (int)Math.Floor(BigInteger.Log10(value)) + 1;
        var tier = (digits - 1) / 3;
        var scaled = (double)value / Math.Pow(1000, tier);

        // Rounding can push 999.9 up a tier; promote rather than print "1000".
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

        return (mantissa, TierName(tier));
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
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void OnClose(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        Close();
    }
}
