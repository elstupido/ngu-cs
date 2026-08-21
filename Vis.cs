using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace Ngu;

/// <summary>
/// The visualisation gallery: every MilkDrop preset the page found, to be
/// picked from while it is playing.
/// </summary>
/// <remarks>
/// <para><b>Built to match <see cref="Picker"/>.</b> Same slab colour, same
/// ink, same acrylic, same draggable header with a cross on the right, same
/// escape key, same clamp back onto the screen. Two galleries that opened
/// differently would read as two different programs, and the skin gallery got
/// there first.</para>
///
/// <para><b>Not the same tiles, though.</b> A skin has artwork and a preset has
/// none — it is a page of equations — so a wall of thumbnails is not available
/// without rendering a hundred WebGL scenes to make it. What a preset has is a
/// name, often a very long one with its author in it, so the tiles are rows
/// wide enough to read and the grid is columns of them.</para>
///
/// <para><b>It picks live.</b> Clicking a row wears it immediately rather than
/// on close, because the whole point is seeing what it looks like and the
/// visualiser is running behind this window while it is open. Closing keeps
/// whatever is on.</para>
/// </remarks>
internal sealed class Vis : Window
{
    private const double RowWidth = 260;
    private const int Columns = 3;

    // Lifted from Picker rather than shared through a third file: they are four
    // colours, and a Chrome static class holding four brushes would be more
    // ceremony than the duplication costs.
    private const uint SlabTint = 0xF2201A16;
    private static readonly Brush Ink = Frozen(Color.FromRgb(0xED, 0xF1, 0xF6));
    private static readonly Brush Hot = Frozen(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));
    private static readonly Brush Worn = Frozen(Color.FromArgb(0x59, 0xFF, 0xFF, 0xFF));

    private static Brush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private readonly List<Border> _rows = [];
    private readonly Action<int> _wear;
    private int _worn;

    /// <param name="names">Every preset, in the order the page indexes them.</param>
    /// <param name="worn">Which one is on now.</param>
    /// <param name="wear">Put one on, by index. Called as they are clicked.</param>
    public Vis(IReadOnlyList<string> names, int worn, Action<int> wear)
    {
        _wear = wear;
        _worn = worn;

        Title = "ngu — visualisations";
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
            if (PresentationSource.FromVisual(this) is HwndSource source
                && source.CompositionTarget is not null)
            {
                source.CompositionTarget.BackgroundColor = Colors.Transparent;
            }

            Acrylic.ExtendFrame(this);
            Acrylic.RoundCorners(this);
            Acrylic.Apply(this, Glass.Acrylic, SlabTint);
        };

        Loaded += (_, _) =>
        {
            Clamp();

            // Open on what is playing. A hundred presets is several screens and
            // the only defensible scroll position is where the player already
            // is.
            if (_worn >= 0 && _worn < _rows.Count)
            {
                _rows[_worn].BringIntoView();
            }
        };

        Content = Build(names);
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

    private UIElement Build(IReadOnlyList<string> names)
    {
        var heading = new TextBlock
        {
            Text = names.Count == 1 ? "1 visualisation" : $"{names.Count} visualisations",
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

        // The header is the handle, and only the header — a window-wide drag
        // would swallow the press a row needs to see as a click.
        top.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ChangedButton == MouseButton.Left)
            {
                DragMove();
            }
        };

        var grid = new WrapPanel
        {
            Width = RowWidth * Math.Min(Columns, Math.Max(1, names.Count)),
        };
        for (var i = 0; i < names.Count; i++)
        {
            grid.Children.Add(Row(names[i], i));
        }

        var scroller = new ScrollViewer
        {
            Content = grid,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            MaxHeight = Math.Max(320, SystemParameters.WorkArea.Height - 180),
            Padding = new Thickness(0, 0, 2, 0),
        };

        var panel = new StackPanel { Margin = new Thickness(16, 12, 16, 16) };
        panel.Children.Add(top);
        panel.Children.Add(scroller);
        return panel;
    }

    private Border Row(string name, int index)
    {
        var label = new TextBlock
        {
            // The packs prefix a good many names with sigils that sort them into
            // groups and mean nothing to anybody reading a list.
            Text = name.TrimStart('$', '_', ' '),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 12,
            Foreground = Ink,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap,
            VerticalAlignment = VerticalAlignment.Center,
        };

        var tile = new Border
        {
            Width = RowWidth - 8,
            Margin = new Thickness(4, 2, 4, 2),
            Padding = new Thickness(10, 7, 10, 7),
            CornerRadius = new CornerRadius(4),
            Background = index == _worn ? Worn : Brushes.Transparent,
            Cursor = Cursors.Hand,
            Child = label,
            // The whole name for the ones the row is too narrow to finish.
            ToolTip = name,
        };

        tile.MouseEnter += (_, _) =>
        {
            if (index != _worn)
            {
                tile.Background = Hot;
            }
        };
        tile.MouseLeave += (_, _) =>
        {
            if (index != _worn)
            {
                tile.Background = Brushes.Transparent;
            }
        };

        tile.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            Put(index);
        };

        _rows.Add(tile);
        return tile;
    }

    /// <summary>Wear one, and get out of the way.</summary>
    /// <remarks>
    /// Closing on the pick rather than staying open to browse. Staying open was
    /// the first arrangement, on the theory that the thing being chosen is
    /// playing in full right behind this window so trying several in a row is
    /// the useful gesture — but the window is a good few hundred pixels of slab
    /// sitting over the very thing it is picking, so browsing in it means
    /// browsing with most of the view covered. Picking one and being able to
    /// see it beats picking several and seeing none.
    /// </remarks>
    private void Put(int index)
    {
        if (index != _worn)
        {
            _worn = index;
            _wear(index);
        }

        Close();
    }
}
