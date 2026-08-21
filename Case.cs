using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Ngu;

/// <summary>
/// The trophy case: a walnut cabinet shaped like a 42, one alcove per number
/// worth stopping for, each earned trophy alive in its alcove.
/// </summary>
/// <remarks>
/// <para>The case is one still of the empty cabinet with a looping film patch
/// composited over each earned alcove — an empty alcove <i>is</i> the unearned
/// state, so showing nothing is not a fallback, it is the design. See
/// TROPHY-CASE.md for how the art is made and why the patches carry the
/// cabinet's own pixels.</para>
///
/// <para>Earning is a threshold on <c>HighestDecades</c>, the same high-water
/// mark the achievements spec wires (ACHIEVEMENTS.md §wiring): a Googol is
/// decade 100, a Millinillion 3003. The mark never goes down, so a trophy once
/// on display stays on display across every prestige.</para>
///
/// <para>Assets live in <c>Assets/Case</c>, every one of them a packed mp4 in
/// the same colour-over-alpha layout the digits use — <c>case.mp4</c> is the
/// cabinet as a one-frame clip, and each trophy names its own patch. One
/// decoder for the whole game, and the case degrades exactly as a skin does:
/// no file, no cabinet, and the menu row simply does not open a broken
/// window.</para>
///
/// <para>Chrome and manners are the gallery's — see <see cref="Picker"/>, whose
/// acrylic, header drag and clamp this copies move for move.</para>
/// </remarks>
internal sealed class Case : Window
{
    /// <summary>
    /// One alcove: the number it celebrates, the decade that earns it, and
    /// where its patch sits on the cabinet, in the cabinet's own pixels.
    /// </summary>
    internal sealed record Trophy(string Id, string Name, int RequiresDecades,
        int X0, int Y0, int X1, int Y1);

    /// <summary>
    /// The roster on display. Add an entry and drop its patch in
    /// <c>Assets/Case</c> and the rest picks it up — the shape
    /// <see cref="Palette.All"/> establishes.
    /// </summary>
    /// <remarks>
    /// Two at launch, by decision (TROPHY-CASE.md §shipping scope). The boxes
    /// are the alcove interiors measured off the cabinet render and recorded in
    /// <c>art/case/case.json</c>; the two files carry the same numbers, and the
    /// json is where the art pipeline reads them from.
    /// </remarks>
    public static readonly IReadOnlyList<Trophy> All =
    [
        new("googol", "Googol", 100, 1105, 722, 1390, 824),
        new("millinillion", "Millinillion", 3003, 933, 647, 1065, 829),
    ];

    /// <summary>
    /// Is there a cabinet to open? False when the art is absent.
    /// </summary>
    /// <remarks>
    /// The case is the one window in the game with nothing to fall back to. A
    /// skin with no art draws its digits as type and a trophy with no patch
    /// leaves an empty alcove, but a cabinet with no cabinet is a blank
    /// rectangle — so the menu drops the row entirely rather than offering a
    /// door into an empty room. Put <c>case.mp4</c> back and the row returns.
    /// </remarks>
    public static bool Available => File.Exists(
        Path.Combine(AppContext.BaseDirectory, "Assets", "Case", "case.mp4"));

    /// <summary>How many trophies a given high-water mark has earned.</summary>
    public static int Earned(int highestDecades) =>
        All.Count(t => highestDecades >= t.RequiresDecades);

    /// <summary>The cabinet render's own size. Boxes are in these pixels.</summary>
    private const double CaseWidth = 1672;
    private const double CaseHeight = 941;

    /// <summary>The rate every patch was authored at, same as the idles.</summary>
    private const double PatchFps = 24.0;

    // The gallery's palette, so the two windows read as one piece of UI.
    private const uint SlabTint = 0xF2201A16;
    private static readonly Brush Ink = Frozen(Color.FromRgb(0xED, 0xF1, 0xF6));

    private static Brush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    /// <summary>An earned alcove's moving parts: its picture and its frames.</summary>
    private sealed class Patch
    {
        public required Image Image;
        public IReadOnlyList<BitmapSource>? Frames;
    }

    private readonly List<Patch> _patches = [];
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly DispatcherTimer _tick;

    public Case(int highestDecades)
    {
        Title = "ngu — trophy case";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = Brushes.Transparent;
        Topmost = true;

        SourceInitialized += (_, _) =>
        {
            // The same three moves the gallery makes, for the same reasons.
            if (PresentationSource.FromVisual(this) is HwndSource source
                && source.CompositionTarget is not null)
            {
                source.CompositionTarget.BackgroundColor = Colors.Transparent;
            }

            Acrylic.ExtendFrame(this);
            Acrylic.RoundCorners(this);
            Acrylic.Apply(this, SlabTint);
        };

        Loaded += (_, _) => Clamp();

        Content = Build(highestDecades);

        // One clock for every patch rather than a timer each: the alcoves are
        // films of the same cabinet under the same light, and they should run
        // on the same time. 24fps against a wall clock, so a missed tick skips
        // rather than slows.
        _tick = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromSeconds(1.0 / PatchFps),
        };
        _tick.Tick += (_, _) => Advance();
        _tick.Start();
        Closed += (_, _) => _tick.Stop();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
        }
        base.OnKeyDown(e);
    }

    private void Clamp()
    {
        var left = SystemParameters.VirtualScreenLeft;
        var top = SystemParameters.VirtualScreenTop;
        var right = left + SystemParameters.VirtualScreenWidth;
        var bottom = top + SystemParameters.VirtualScreenHeight;

        Left = Math.Max(left, Math.Min(Left, right - ActualWidth));
        Top = Math.Max(top, Math.Min(Top, bottom - ActualHeight));
    }

    private UIElement Build(int highestDecades)
    {
        var earned = Earned(highestDecades);

        var heading = new TextBlock
        {
            // A score, like the gallery with no credit banked: the case is a
            // collection, and the interesting number is how far along.
            Text = $"The trophy case — {earned} of {All.Count} on display",
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 13,
            Foreground = Ink,
            Opacity = 0.85,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(6, 0, 24, 0),
        };

        var close = new TextBlock
        {
            Text = "✕",
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 12,
            Foreground = Ink,
            Opacity = 0.5,
            Cursor = Cursors.Hand,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Padding = new Thickness(6, 2, 6, 2),
        };
        close.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            Close();
        };

        var top = new Grid { Background = Brushes.Transparent, Margin = new Thickness(0, 0, 0, 10) };
        top.Children.Add(heading);
        top.Children.Add(close);
        top.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ChangedButton == MouseButton.Left)
            {
                DragMove();
            }
        };

        // The cabinet at its own coordinates, scaled as one piece: the boxes
        // were measured on the render, and a Viewbox means they never have to
        // be measured anywhere else.
        var canvas = new Canvas { Width = CaseWidth, Height = CaseHeight };

        var cabinet = new Image
        {
            Width = CaseWidth,
            Height = CaseHeight,
            Stretch = Stretch.Fill,
        };
        canvas.Children.Add(cabinet);

        foreach (var trophy in All)
        {
            if (highestDecades < trophy.RequiresDecades)
            {
                // Unearned. The cabinet's empty alcove is the whole statement.
                continue;
            }

            var image = new Image
            {
                Width = trophy.X1 - trophy.X0,
                Height = trophy.Y1 - trophy.Y0,
                Stretch = Stretch.Fill,
            };
            Canvas.SetLeft(image, trophy.X0);
            Canvas.SetTop(image, trophy.Y0);
            canvas.Children.Add(image);

            var patch = new Patch { Image = image };
            _patches.Add(patch);
            Fill(patch, trophy.Id);
        }

        Fill(cabinet);

        var view = new Viewbox
        {
            Child = canvas,
            Stretch = Stretch.Uniform,
            // Big enough to be looked at, capped so a laptop still gets a
            // whole cabinet. The width cap is the one that binds on anything
            // wider than it is tall, which the case is.
            MaxWidth = Math.Max(640, SystemParameters.WorkArea.Width - 320),
            MaxHeight = Math.Max(400, SystemParameters.WorkArea.Height - 220),
        };

        var panel = new StackPanel { Margin = new Thickness(16, 12, 16, 16) };
        panel.Children.Add(top);
        panel.Children.Add(view);
        return panel;
    }

    /// <summary>Decode the cabinet still into its Image, off the UI thread.</summary>
    private static async void Fill(Image cabinet)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Assets", "Case", "case.mp4");
        var frames = await Task.Run(() => Decode.Clip(path));
        if (frames is [{ } still, ..])
        {
            cabinet.Source = still;
        }
        // No art, no cabinet: the window shows its chrome and an honest blank,
        // the same quiet answer the widget gives a skin with no files.
    }

    /// <summary>Decode one trophy's patch whenever it lands.</summary>
    /// <remarks>
    /// Fire-and-forget from the constructor, like the gallery's stills: if the
    /// window is gone by the time the decode finishes, the frames land on an
    /// orphaned Image and the garbage collector files them.
    /// </remarks>
    private static async void Fill(Patch patch, string id)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Assets", "Case", $"{id}.mp4");
        var frames = await Task.Run(() => Decode.Clip(path));
        if (frames is { Count: > 0 })
        {
            patch.Frames = frames;
            patch.Image.Source = frames[0];
        }
    }

    /// <summary>Every patch to the frame the clock says, each on its own loop.</summary>
    private void Advance()
    {
        var elapsed = (long)(_clock.Elapsed.TotalSeconds * PatchFps);
        foreach (var patch in _patches)
        {
            if (patch.Frames is { Count: > 1 } frames)
            {
                patch.Image.Source = frames[(int)(elapsed % frames.Count)];
            }
        }
    }
}
