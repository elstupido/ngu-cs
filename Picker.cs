using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace Ngu;

/// <summary>
/// The unlock chooser: every skin still locked, each shown as its own artwork,
/// one click to spend the prestige on it.
/// </summary>
/// <remarks>
/// <para>Built in code rather than XAML for the same reason the menu is: every
/// tile is stamped from <see cref="Palette.All"/>, so a new skin appears here
/// without this file being touched.</para>
///
/// <para>The chrome is the context menu grown up — same slab colour, same ink,
/// and the widget's own acrylic treatment, which a menu Popup cannot have but a
/// real window can. Each tile previews one digit, and the tiles count 0, 1, 2 …
/// across the grid, because in this game even the shop window is a number.</para>
///
/// <para>Closing without choosing is allowed and loses nothing: the credit is
/// banked in the save and the menu grows an "Unlock a skin" entry to come back
/// through. The one irreversible act here is the click on a tile.</para>
/// </remarks>
internal sealed class Picker : Window
{
    /// <summary>What the player picked, or null for "not now".</summary>
    public Palette? Chosen { get; private set; }

    /// <summary>The preview square, and the tile it sits in with its label.</summary>
    private const double ArtSize = 128;
    private const double TileWidth = 148;
    private const int Columns = 6;

    // The menu's palette, so the two read as one piece of UI. The tint is
    // MenuBack's colour re-ordered to the ABGR the acrylic call wants.
    private const uint SlabTint = 0xF2201A16;
    private static readonly Brush Ink = Frozen(Color.FromRgb(0xED, 0xF1, 0xF6));
    private static readonly Brush Hot = Frozen(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));

    private static Brush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    public Picker(IReadOnlyList<Palette> locked, int credits)
    {
        Title = "ngu — unlock a skin";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = Brushes.Transparent;

        // The widget is topmost, and a chooser that opens underneath the thing
        // that opened it looks broken.
        Topmost = true;

        SourceInitialized += (_, _) =>
        {
            // The same three moves the main window makes, for the same reasons —
            // see MainWindow's SourceInitialized. Without them this is a black
            // rectangle with square corners.
            if (PresentationSource.FromVisual(this) is HwndSource source
                && source.CompositionTarget is not null)
            {
                source.CompositionTarget.BackgroundColor = Colors.Transparent;
            }

            Acrylic.ExtendFrame(this);
            Acrylic.RoundCorners(this);
            Acrylic.Apply(this, SlabTint);
        };

        // CenterOwner centres on the widget, and the widget lives wherever the
        // player parked it — often an edge. Nudge whatever hangs off back on.
        Loaded += (_, _) => Clamp();

        Content = Build(locked, credits);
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

    private UIElement Build(IReadOnlyList<Palette> locked, int credits)
    {
        var heading = new TextBlock
        {
            Text = credits > 1
                ? $"Choose a skin to unlock — {credits} banked"
                : "Choose a skin to unlock",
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

        // The header doubles as the handle. Only the header: a window-wide drag
        // would swallow the press that a tile needs to see as a click — the same
        // one-button collision the widget resolves with a threshold, resolved
        // here by geography instead.
        top.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ChangedButton == MouseButton.Left)
            {
                DragMove();
            }
        };

        var grid = new WrapPanel
        {
            Width = TileWidth * Math.Min(Columns, Math.Max(1, locked.Count)),
        };
        for (var i = 0; i < locked.Count; i++)
        {
            grid.Children.Add(Tile(locked[i], i));
        }

        var panel = new StackPanel { Margin = new Thickness(16, 12, 16, 16) };
        panel.Children.Add(top);
        panel.Children.Add(grid);
        return panel;
    }

    private Border Tile(Palette palette, int index)
    {
        // Each tile shows a different digit, counting across the grid in the
        // skin's own base — a shop window that is itself a number going up.
        var digit = Naming.Alphabet[index % palette.Radix];

        // Type until — and unless — the art arrives, in the skin's own colours:
        // the same degrade the widget lives by when a set is missing.
        var fallback = new TextBlock
        {
            Text = digit.ToString(),
            FontFamily = new FontFamily("Sitka Banner"),
            FontSize = 84,
            Foreground = palette.Ink(0, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };

        var art = new Image
        {
            Width = ArtSize,
            Height = ArtSize,
            Stretch = Stretch.Uniform,
        };

        var frame = new Grid { Width = ArtSize, Height = ArtSize };
        frame.Children.Add(fallback);
        frame.Children.Add(art);

        var name = new TextBlock
        {
            Text = palette.Name,
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 12,
            Foreground = Ink,
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 6, 0, 0),
        };

        var stack = new StackPanel();
        stack.Children.Add(frame);
        stack.Children.Add(name);

        var tile = new Border
        {
            Child = stack,
            Width = TileWidth,
            Padding = new Thickness(10, 10, 10, 8),
            CornerRadius = new CornerRadius(6),
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
        };

        tile.MouseEnter += (_, _) => tile.Background = Hot;
        tile.MouseLeave += (_, _) => tile.Background = Brushes.Transparent;
        tile.MouseLeftButtonUp += (_, _) =>
        {
            Chosen = palette;
            Close();
        };

        Fill(art, palette.Art, digit);
        return tile;
    }

    /// <summary>Put the still into the tile whenever the decode finishes.</summary>
    /// <remarks>
    /// Fire-and-forget from the constructor, resuming on the UI thread it
    /// started on. If the window is gone by then, the assignment lands on an
    /// orphaned Image and nothing cares; if the art is missing, the source stays
    /// null and the type underneath goes on showing.
    /// </remarks>
    private static async void Fill(Image art, string? set, char digit)
    {
        // Twice the display size, so the thumbnail still reads on a 200% laptop.
        var still = await Film.StillAsync(set, digit, (int)(ArtSize * 2));
        if (still is not null)
        {
            art.Source = still;
        }
    }
}
