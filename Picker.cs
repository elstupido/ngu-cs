using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Ngu;

/// <summary>
/// The skin gallery: every skin in the game as its own artwork, the owned ones
/// there to be worn and the locked ones there to be wanted.
/// </summary>
/// <remarks>
/// <para>One window does both jobs, and which job it is doing is not a mode
/// passed in — it is whether a prestige credit is banked. With none, the locked
/// tiles are scenery. With one, they are for sale. That means the player never
/// has to know which door they came in through: the same gallery opens from the
/// chrome's paint-drop icon and from the moment a prestige lands, and it behaves
/// according to what they have rather than to what they clicked.</para>
///
/// <para>An unlock costs one credit and buys one skin, so a player holding two
/// can spend both in one visit: a bought tile lights up in place and the window
/// stays open until the credits run out. Closing early is always allowed and
/// never costs anything — the credits live in the save, not in this window.</para>
///
/// <para>Locked skins are shown rather than hidden, for the reason the old menu
/// dimmed them instead of dropping them: the list doubles as the roadmap, and a
/// reward you cannot see is not one you can want. They are drained to grey and
/// wear a lock, so the state reads at a glance across a wall of colour.</para>
///
/// <para><b>A rail down the left, one group at a time in the grid.</b> Fifty-nine
/// skins in a single wall was already more than the eye sorts, and every pack
/// adds to it. The rail is three bands: what is owned and what is not, then the
/// shelves the game's own skins are grouped onto, then a row for each pack. It
/// builds itself — the shelves are the distinct <see cref="Palette.Shelf"/>
/// values in the order they first appear, so a new shelf is one new constant in
/// <see cref="Palette"/> and nothing here changes.</para>
///
/// <para>Showing one group at a time is also what keeps the window quick. Only
/// the row on screen has tiles at all, and <see cref="Stills"/> holds every
/// thumbnail it has decoded for the life of the run, so changing row is a
/// repaint out of memory rather than fifty decodes.</para>
///
/// <para>Built in code rather than XAML for the same reason the menu is: every
/// tile is stamped from <see cref="Palette.All"/>, so a new skin appears here
/// without this file being touched. The chrome is the context menu grown up —
/// same slab colour, same ink, and the widget's own acrylic, which a menu Popup
/// cannot have but a real window can.</para>
/// </remarks>
internal sealed class Picker : Window
{
    /// <summary>
    /// The skin to wear when this closes, or null for "not now".
    /// </summary>
    /// <remarks>
    /// Set by wearing an owned skin and by buying a locked one, because both are
    /// a choice of what to look at. It survives being set twice: buy one skin
    /// and then wear another and the purchase stands, it just is not the one on
    /// screen.
    /// </remarks>
    public Palette? Chosen { get; private set; }

    /// <summary>The preview square, and the tile it sits in with its label.</summary>
    private const double ArtSize = 104;
    private const double TileWidth = 124;

    /// <summary>The rail, and one of its rows.</summary>
    private const double RailWidth = 176;
    private const double RowHeight = 30;

    /// <summary>The gap between the rail and the grid.</summary>
    private const double Gutter = 14;

    /// <summary>
    /// Room kept for the grid's scrollbar whether or not it is showing.
    /// </summary>
    /// <remarks>
    /// Without it, a row that scrolls and a row that does not would lay their
    /// tiles out fourteen pixels apart, and every click on the rail would shunt
    /// the whole grid sideways.
    /// </remarks>
    private const double BarWidth = 14;

    // The menu's palette, so the two read as one piece of UI. The tint is
    // MenuBack's colour re-ordered to the ABGR the acrylic call wants.
    private const uint SlabTint = 0xF2201A16;
    private static readonly Brush Ink = Frozen(Color.FromRgb(0xED, 0xF1, 0xF6));
    private static readonly Brush Hot = Frozen(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));
    private static readonly Brush Worn = Frozen(Color.FromArgb(0x59, 0xFF, 0xFF, 0xFF));
    private static readonly Brush Shade = Frozen(Color.FromArgb(0x8C, 0x0E, 0x12, 0x18));

    /// <summary>The line between the rail's bands.</summary>
    private static readonly Brush Hair = Frozen(Color.FromArgb(0x1A, 0xED, 0xF1, 0xF6));

    /// <summary>The edge on a tile whose click can still do something.</summary>
    private static readonly Brush Edge = Frozen(Color.FromArgb(0x40, 0xED, 0xF1, 0xF6));

    private static Brush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    /// <summary>
    /// One tile's moving parts, kept so that buying a skin can light it where it
    /// stands rather than rebuilding the grid.
    /// </summary>
    /// <remarks>
    /// Rebuilding would throw away the scroll position at the exact moment the
    /// player is looking at something, and it would cut short the flourish that
    /// is the whole point of the purchase.
    /// </remarks>
    private sealed class Slot
    {
        public required Palette Palette;
        public required Border Tile;
        public required Image Art;
        public required TextBlock Fallback;
        public required TextBlock Name;
        public required UIElement Badge;
        public required bool Current;

        /// <summary>Came in a pack this player has not bought.</summary>
        public required bool Unbought;

        /// <summary>The still as decoded, before draining. Null until it lands.</summary>
        public BitmapSource? Colour;

        public bool Unlocked;
    }

    /// <summary>One row of the rail, and the skins it stands for.</summary>
    /// <remarks>
    /// <see cref="Members"/> is asked afresh every time the row is chosen rather
    /// than held as a list, because two of the rows — what is owned and what is
    /// not — change while the window is open.
    /// </remarks>
    private sealed class Row
    {
        public required string Label;
        public required Func<IEnumerable<Palette>> Members;
        public required Border Chrome;
        public required TextBlock Text;

        /// <summary>What to say when the row has nothing in it.</summary>
        public string Empty = "Nothing here yet.";

        /// <summary>A line above the grid, for a row that needs explaining.</summary>
        public string? Notice;
    }

    private readonly List<Slot> _slots = [];
    private readonly List<Row> _rows = [];
    private Row? _shown;

    /// <summary>
    /// The row the gallery was last left on, for the life of the run.
    /// </summary>
    /// <remarks>
    /// Not in the save. Where somebody was looking is a view cursor, not
    /// progress: writing it down would mean a schema field and a disk write on
    /// every click of the rail, to remember something whose whole useful life is
    /// one run of a widget that stays open for days.
    /// </remarks>
    private static string? _lastRow;

    /// <summary>Abandons the fills of a grid that is no longer on screen.</summary>
    /// <remarks>
    /// Cancels this window's interest only. The decode itself is shared with
    /// whoever else wants that skin and with the prewarm, so it finishes and
    /// fills the cache regardless — which is what makes coming back to a row
    /// instant even if it was left half loaded.
    /// </remarks>
    private CancellationTokenSource _fill = new();

    /// <summary>
    /// The tile or rail row this press started on, if it started on one.
    /// </summary>
    /// <remarks>
    /// One field for both, because both want the same rule — and because a press
    /// that starts on a row and ends on a tile should do nothing at all.
    /// </remarks>
    private object? _pressed;

    private readonly IReadOnlyList<Palette> _skins;
    private readonly Func<Palette, bool> _unlocked;
    private readonly Func<Palette, bool> _buy;
    private readonly Action<Palette> _show;
    private readonly Palette _current;
    private readonly int _columns;

    private TextBlock? _heading;
    private Border? _chip;
    private TextBlock? _chipText;
    private TextBlock? _notice;
    private TextBlock? _empty;
    private WrapPanel? _grid;
    private ScrollViewer? _scroller;
    private int _credits;
    private int _owned;
    private int _total;

    /// <param name="skins">Every skin in the game, in menu order.</param>
    /// <param name="unlocked">Does the player have this one?</param>
    /// <param name="buy">Spend a credit on it. False if there was none to spend.</param>
    /// <param name="show">
    /// Show this skin's pack in the store. Called for a tile from a pack the
    /// player has not bought, where the gallery has nothing of its own to offer:
    /// a credit does not open it and this window cannot take money.
    /// </param>
    /// <param name="credits">Banked prestige credits.</param>
    /// <param name="current">What is being worn.</param>
    public Picker(
        IReadOnlyList<Palette> skins,
        Func<Palette, bool> unlocked,
        Func<Palette, bool> buy,
        Action<Palette> show,
        int credits,
        Palette current)
    {
        _skins = skins;
        _unlocked = unlocked;
        _buy = buy;
        _show = show;
        _credits = credits;
        _current = current;

        Title = "ngu — skins";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = Brushes.Transparent;

        // Sized, rather than sized to content. The rows hold anything from two
        // skins to fifty-nine, and a window that resized itself on every click
        // of the rail would be the most conspicuous thing in it.
        var work = SystemParameters.WorkArea;
        _columns = work.Width >= 1064 ? 6 : 4;
        Width = 16 + RailWidth + Gutter + (TileWidth * _columns) + BarWidth + 16;
        Height = Math.Clamp(568, 420, Math.Max(420, work.Height - 120));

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
            // Frosted regardless of what the widget is wearing: the gallery is a
            // chooser full of small artwork, and a see-through one puts the
            // desktop through every thumbnail.
            Acrylic.Apply(this, Glass.Acrylic, SlabTint);
        };

        Loaded += (_, _) =>
        {
            // CenterOwner centres on the widget, and the widget lives wherever
            // the player parked it — often an edge. Nudge whatever hangs off
            // back on.
            Clamp();

            // Whatever they are wearing, if the row that opened is holding it.
            _slots.FirstOrDefault(s => s.Current)?.Tile.BringIntoView();
        };

        Content = Build();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape:
                e.Handled = true;
                Close();
                break;

            // The rail takes the arrows, because it is the only thing here with
            // a selection. The grid takes the paging keys, which it would never
            // see otherwise: nothing in this window ever holds focus.
            case Key.Up:
                e.Handled = true;
                Step(-1);
                break;
            case Key.Down:
                e.Handled = true;
                Step(1);
                break;
            case Key.PageUp:
                e.Handled = true;
                _scroller?.PageUp();
                break;
            case Key.PageDown:
                e.Handled = true;
                _scroller?.PageDown();
                break;
            case Key.Home:
                e.Handled = true;
                _scroller?.ScrollToTop();
                break;
            case Key.End:
                e.Handled = true;
                _scroller?.ScrollToBottom();
                break;
        }

        base.OnKeyDown(e);
    }

    /// <summary>Move the rail's selection, without wrapping.</summary>
    private void Step(int by)
    {
        var at = _shown is null ? -1 : _rows.IndexOf(_shown);
        var next = Math.Clamp(at + by, 0, _rows.Count - 1);
        if (next != at)
        {
            Select(_rows[next]);
        }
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

    // ========================================================================
    //  The window
    // ========================================================================

    private UIElement Build()
    {
        // The score counts the game's own skins and not the packs', because the
        // two are not the same collection. Mixing them would tell a player who
        // has opened everything prestige can open that they are "45 of 59",
        // purely because a pack exists that they may not even want -- and the
        // only way to finish the sentence would be to buy it, which makes a
        // score of how far somebody has played into an advertisement.
        var earnable = _skins.Where(s => s.Pack is null).ToArray();
        _total = earnable.Length;
        _owned = earnable.Count(_unlocked);

        var shell = new Grid { Margin = new Thickness(16, 12, 16, 16) };
        shell.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        shell.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var header = Header();
        Grid.SetRow(header, 0);
        shell.Children.Add(header);

        var body = new Grid();
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(RailWidth) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Gutter) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(body, 1);
        shell.Children.Add(body);

        var rail = Rail();
        Grid.SetColumn(rail, 0);
        body.Children.Add(rail);

        var stage = Stage();
        Grid.SetColumn(stage, 2);
        body.Children.Add(stage);

        Select(Opening());
        return shell;
    }

    private UIElement Header()
    {
        _heading = new TextBlock
        {
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 13,
            Foreground = Ink,
            Opacity = 0.85,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(6, 0, 16, 0),
        };

        // A credit made into an object that goes down when it is spent. A
        // sentence reading "two banked" is a fact about the save; a chip that
        // reads two and then reads one is the spending itself.
        _chipText = new TextBlock
        {
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 12,
            Foreground = Ink,
            VerticalAlignment = VerticalAlignment.Center,
        };
        _chip = new Border
        {
            Background = Shade,
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(9, 2, 9, 3),
            Margin = new Thickness(0, 0, 12, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = _chipText,
        };

        var close = new TextBlock
        {
            Text = "✕",
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 12,
            Foreground = Ink,
            Opacity = 0.5,
            Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center,
            Padding = new Thickness(6, 2, 6, 2),
        };
        close.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            Close();
        };

        var top = new DockPanel
        {
            Background = Brushes.Transparent,
            LastChildFill = true,
            Margin = new Thickness(0, 0, 0, 10),
        };
        DockPanel.SetDock(close, Dock.Right);
        DockPanel.SetDock(_chip, Dock.Right);
        top.Children.Add(close);
        top.Children.Add(_chip);
        top.Children.Add(_heading);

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

        return top;
    }

    /// <summary>The grid, and the two lines that stand in for it when it is bare.</summary>
    private UIElement Stage()
    {
        _notice = new TextBlock
        {
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 12,
            Foreground = Ink,
            Opacity = 0.55,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(2, 0, 0, 8),
            Visibility = Visibility.Collapsed,
        };

        _grid = new WrapPanel
        {
            Width = TileWidth * _columns,
            HorizontalAlignment = HorizontalAlignment.Left,
        };

        // Wider than its contents by exactly a scrollbar, so that a row which
        // scrolls and a row which does not put their tiles in the same place.
        _scroller = new ScrollViewer
        {
            Content = _grid,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Width = (TileWidth * _columns) + BarWidth,
            HorizontalAlignment = HorizontalAlignment.Left,
        };

        _empty = new TextBlock
        {
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 12.5,
            Foreground = Ink,
            Opacity = 0.45,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            MaxWidth = 320,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed,
        };

        var content = new Grid();
        content.Children.Add(_scroller);
        content.Children.Add(_empty);

        var stage = new Grid();
        stage.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        stage.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(_notice, 0);
        Grid.SetRow(content, 1);
        stage.Children.Add(_notice);
        stage.Children.Add(content);
        return stage;
    }

    // ========================================================================
    //  The rail
    // ========================================================================

    /// <summary>
    /// Three bands of rows, every one of them read off the roster.
    /// </summary>
    /// <remarks>
    /// <para>The facets come first, because they are what somebody arriving with
    /// a credit wants; then the shelves; then the packs. Only the last two bands
    /// carry a count, and that is not decoration — the header's score
    /// deliberately leaves pack skins out, so an "Owned" row counting them in
    /// would put two true numbers that disagree on the same screen.</para>
    ///
    /// <para>Shelves and packs alike are discovered from the roster in
    /// first-appearance order, so neither a new shelf nor a new pack needs this
    /// file opened. Packs are found through the skins rather than through
    /// <see cref="Pack.All"/> on purpose: a pack with nothing in it yet gets no
    /// empty row.</para>
    /// </remarks>
    private UIElement Rail()
    {
        var bands = new List<Row[]>();

        bands.Add(
        [
            Add("All", () => _skins),
            Add("Owned", () => _skins.Where(_unlocked),
                empty: "Nothing owned yet."),

            // What a credit is for. Packs are left out because a credit does not
            // open one; the star skins are left in, because the row is the
            // roadmap as much as the shopfront and a mark that refuses the click
            // still says the thing worth saying.
            Add("Locked", () => _skins.Where(s => s.Pack is null && !_unlocked(s)),
                empty: "Nothing left to unlock — the whole wardrobe."),
        ]);

        var shelves = _skins
            .Where(s => s.Pack is null)
            .Select(s => s.Shelf)
            .Distinct()
            .ToArray();

        bands.Add(shelves
            .Select(shelf => Add(
                shelf,
                () => _skins.Where(s => s.Pack is null && s.Shelf == shelf),
                count: _skins.Count(s => s.Pack is null && s.Shelf == shelf)))
            .ToArray());

        var packs = _skins
            .Where(s => s.Pack is not null)
            .Select(s => s.Pack!)
            .Distinct()
            .ToArray();

        if (packs.Length > 0)
        {
            bands.Add(packs.Select(PackRow).ToArray());
        }

        var stack = new StackPanel();
        for (var i = 0; i < bands.Count; i++)
        {
            // The rule goes between bands, so the last one does not draw one
            // under itself with nothing below it to divide from.
            stack.Children.Add(Band(bands[i], rule: i < bands.Count - 1));
        }

        // Twelve rows fit today and a couple more packs would not. A rail that
        // scrolls is a smaller failure than one with rows below the sill.
        return new ScrollViewer
        {
            Content = stack,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
    }

    private Row PackRow(string id)
    {
        var pack = Pack.ById(id);
        var name = pack?.Name ?? id;
        var count = _skins.Count(s => s.Pack == id);
        var row = Add(name, () => _skins.Where(s => s.Pack == id), count: count);

        // A pack row is the one place in the game where a pack is shown as a set
        // rather than as strays in a wall, so it is worth saying what it is.
        // Only while it is unbought: once it is owned the skins are just skins.
        if (!Pack.Owned(id))
        {
            row.Notice = $"In {name} — {count} {(count == 1 ? "skin" : "skins")}. "
                + "Click one to see it in the store.";
        }

        return row;
    }

    /// <summary>A run of rows, with a hairline under it if anything follows.</summary>
    private static UIElement Band(Row[] rows, bool rule)
    {
        var stack = new StackPanel { Margin = new Thickness(0, 0, 0, rule ? 9 : 0) };
        foreach (var row in rows)
        {
            stack.Children.Add(row.Chrome);
        }

        return new Border
        {
            Child = stack,
            BorderBrush = Hair,
            BorderThickness = new Thickness(0, 0, 0, rule ? 1 : 0),
            Margin = new Thickness(0, 0, 0, rule ? 9 : 0),
        };
    }

    private Row Add(
        string label,
        Func<IEnumerable<Palette>> members,
        int? count = null,
        string? empty = null)
    {
        var text = new TextBlock
        {
            Text = label,
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 12.5,
            Foreground = Ink,
            Opacity = 0.72,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,

            // A pack's name is longer than the rail is wide, and the rail is not
            // the place to find that out by having it silently cut.
            ToolTip = label,
        };

        var panel = new DockPanel { LastChildFill = true };
        if (count is { } many)
        {
            var tally = new TextBlock
            {
                Text = many.ToString(),
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 11,
                Foreground = Ink,
                Opacity = 0.45,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0),
            };
            DockPanel.SetDock(tally, Dock.Right);
            panel.Children.Add(tally);
        }

        panel.Children.Add(text);

        var chrome = new Border
        {
            Child = panel,
            Height = RowHeight,
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10, 0, 8, 0),
            Margin = new Thickness(0, 0, 0, 2),
            Cursor = Cursors.Hand,
            Background = Brushes.Transparent,
        };

        var row = new Row { Label = label, Members = members, Chrome = chrome, Text = text };
        if (empty is not null)
        {
            row.Empty = empty;
        }

        // The rail speaks the tiles' language: the same lift on hover, and for
        // the selected row the same fill a worn tile wears.
        chrome.MouseEnter += (_, _) =>
        {
            if (!ReferenceEquals(_shown, row))
            {
                chrome.Background = Hot;
                text.Opacity = 0.90;
            }
        };
        chrome.MouseLeave += (_, _) => Paint(row);

        // The same whole-click rule the tiles keep, for the same reason: the
        // press that opened this window arrives here as a release over whatever
        // happens to be under the pointer.
        chrome.MouseLeftButtonDown += (_, e) =>
        {
            _pressed = row;
            e.Handled = true;
        };
        chrome.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            if (ReferenceEquals(_pressed, row))
            {
                _pressed = null;
                Select(row);
            }
        };

        _rows.Add(row);
        return row;
    }

    private void Paint(Row row)
    {
        var on = ReferenceEquals(_shown, row);
        row.Chrome.Background = on ? Worn : Brushes.Transparent;
        row.Text.Opacity = on ? 1.0 : 0.72;
    }

    /// <summary>Which row the gallery opens on.</summary>
    /// <remarks>
    /// A banked credit wins, because a banked credit is why the window is open:
    /// arriving from a prestige or from the star, the gallery is being shown so
    /// that something can be spent, and the row that is entirely spendable is
    /// where to land. Failing that, wherever they were last; failing that, the
    /// shelf the skin they are wearing lives on — which beats the old behaviour
    /// of opening a wall of fifty-nine scrolled to one of them.
    /// </remarks>
    private Row Opening()
    {
        if (_credits > 0
            && _rows.FirstOrDefault(r => r.Label == "Locked") is { } locked
            && locked.Members().Any())
        {
            return locked;
        }

        if (_lastRow is not null
            && _rows.FirstOrDefault(r => r.Label == _lastRow) is { } remembered)
        {
            return remembered;
        }

        var home = _current.Pack is { } pack
            ? Pack.ById(pack)?.Name ?? pack
            : _current.Shelf;

        return _rows.FirstOrDefault(r => r.Label == home) ?? _rows[0];
    }

    /// <summary>Throw the grid away and stamp out the row that was chosen.</summary>
    /// <remarks>
    /// Tiles are built fresh rather than pooled. What made rebuilding expensive
    /// was the decoding, and <see cref="Stills"/> has taken that away — so a row
    /// switch is a few dozen Borders and a repaint out of memory, and a decode
    /// still in flight for the row being left can simply be dropped.
    /// </remarks>
    private void Select(Row row)
    {
        if (_grid is null || _scroller is null || _empty is null || _notice is null)
        {
            return;
        }

        // Cancelled and dropped, not disposed. A fill from the row being left is
        // an async void sitting on this token, and disposing underneath it risks
        // an ObjectDisposedException with nowhere to go but the top of the
        // process. These carry no timer and no surviving registrations once
        // cancelled, so letting the collector have them costs nothing, and there
        // is at most one per click of the rail.
        _fill.Cancel();
        _fill = new CancellationTokenSource();

        var was = _shown;
        _shown = row;
        _lastRow = row.Label;
        if (was is not null)
        {
            Paint(was);
        }

        Paint(row);

        _slots.Clear();
        _grid.Children.Clear();

        var members = row.Members().ToArray();
        foreach (var skin in members)
        {
            _grid.Children.Add(Tile(skin, _unlocked(skin)));
        }

        var bare = members.Length == 0;
        _empty.Text = row.Empty;
        _empty.Visibility = bare ? Visibility.Visible : Visibility.Collapsed;
        _scroller.Visibility = bare ? Visibility.Collapsed : Visibility.Visible;
        _scroller.ScrollToTop();

        _notice.Text = row.Notice ?? string.Empty;
        _notice.Visibility = row.Notice is null ? Visibility.Collapsed : Visibility.Visible;

        Restyle();
        Dress();
    }

    // ========================================================================
    //  Tiles
    // ========================================================================

    private Border Tile(Palette palette, bool unlocked)
    {
        // Each skin shows a digit of its own -- its place in the roster, counted
        // in its own base. A property of the skin rather than of where it sits
        // in this grid, so a skin reached through two different rows is one
        // decode rather than two, and coming back to a row costs nothing.
        var digit = Stills.Digit(palette);

        // Type until — and unless — the art arrives, in the skin's own colours:
        // the same degrade the widget lives by when a set is missing.
        var fallback = new TextBlock
        {
            Text = digit.ToString(),
            FontFamily = new FontFamily("Sitka Banner"),
            FontSize = 68,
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

        var unbought = Progression.Unbought(palette);

        // Three states, three marks. A padlock is a skin a credit opens, a star
        // is one that has to be earned, and a plus is one that came in a pack
        // nobody here has bought -- three different answers to "how do I get
        // this", and one badge for all of them would tell the player nothing.
        var badge = Badge(
            unbought ? Mark.Unbought
            : palette.Award is not null ? Mark.Earned
            : Mark.Locked);

        var frame = new Grid { Width = ArtSize, Height = ArtSize };
        frame.Children.Add(fallback);
        frame.Children.Add(art);
        frame.Children.Add(badge);

        var name = new TextBlock
        {
            Text = palette.Name,
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 12,
            Foreground = Ink,
            TextAlignment = TextAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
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
            BorderThickness = new Thickness(1),
            BorderBrush = Brushes.Transparent,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = new ScaleTransform(1, 1),
        };

        var slot = new Slot
        {
            Palette = palette,
            Tile = tile,
            Art = art,
            Fallback = fallback,
            Name = name,
            Badge = badge,
            Current = ReferenceEquals(palette, _current),
            Unbought = unbought,
            Unlocked = unlocked,
        };
        _slots.Add(slot);

        // Handlers go on every tile and ask the slot what it is, rather than
        // being hung and unhung as the state changes. Buying a skin moves a tile
        // from locked to owned while the window is open, and a rule read at
        // click time cannot go stale the way a subscription can.
        tile.MouseEnter += (_, _) =>
        {
            if (Live(slot))
            {
                tile.Background = Hot;
            }
        };
        tile.MouseLeave += (_, _) => tile.Background = Rest(slot);

        // A tile answers to a whole click of its own -- pressed here and
        // released here -- rather than to a release on its own.
        //
        // The gallery opens on a press somewhere else entirely: the skin icon,
        // a menu row, the star. That press's release arrives after this window
        // is already up and under the pointer, and a tile listening for a bare
        // release takes it as a choice nobody made. Requiring the press too
        // costs one field, and the stray release lands on nothing.
        tile.MouseLeftButtonDown += (_, e) =>
        {
            _pressed = slot;
            e.Handled = true;
        };
        tile.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            if (!ReferenceEquals(_pressed, slot))
            {
                return;
            }

            _pressed = null;
            Click(slot);
        };

        // A warm cache paints the tile before it is ever on screen. Only a miss
        // goes asynchronous, and only a miss shows the type underneath first.
        if (Stills.Cached(palette) is { } warm)
        {
            Wear(slot, warm);
        }
        else
        {
            Fill(slot);
        }

        return tile;
    }

    /// <summary>Is this tile something the player can act on right now?</summary>
    /// <remarks>
    /// <para>An earned skin is never live while it is locked: no amount of
    /// credit opens it, so it must not light up, take a hand cursor, or accept
    /// a click that would do nothing.</para>
    ///
    /// <para>An unbought pack skin is the opposite -- always live, whatever the
    /// credits say, because there is always something a click can do: it opens
    /// the store page. That it costs money rather than a credit is exactly why
    /// the credit count has no bearing on it.</para>
    /// </remarks>
    private bool Live(Slot slot) =>
        slot.Unlocked
        || slot.Unbought
        || (_credits > 0 && slot.Palette.Award is null);

    private static Brush Rest(Slot slot) => slot.Current ? Worn : Brushes.Transparent;

    private void Click(Slot slot)
    {
        if (slot.Unlocked)
        {
            Chosen = slot.Palette;
            Close();
            return;
        }

        // Not for sale here. Hand it to the store and stay open: the overlay
        // comes up over this window, and closing the gallery underneath it
        // would mean coming back to nothing after deciding not to buy.
        if (slot.Unbought)
        {
            _show(slot.Palette);
            return;
        }

        // The callback is the authority on whether a credit was there to spend,
        // not the count this window is holding for its own labels. If it says
        // no, nothing moved and nothing here should pretend otherwise.
        if (_credits <= 0 || !_buy(slot.Palette))
        {
            return;
        }

        _credits--;
        _owned++;
        slot.Unlocked = true;
        Relight(slot);

        // Worn on the way out, so a player who buys one skin and closes is
        // wearing what they just bought.
        Chosen = slot.Palette;

        // The tile stays in the row it was bought from, lit, even when that is
        // the row it no longer belongs in. A grid that rebuilt itself here would
        // delete the tile the player is looking at, mid-flourish, as the reward
        // for a month of growth.
        Restyle();
        Dress();

        if (_credits > 0)
        {
            // Still money in the bank: stay open, because one credit buys one
            // skin and they have another to spend.
            return;
        }

        // Long enough for the bloom to finish. Closing on the same tick the tile
        // lights up means the one moment the whole system builds towards is
        // never actually seen.
        var wait = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        wait.Tick += (_, _) =>
        {
            wait.Stop();
            Close();
        };
        wait.Start();
    }

    /// <summary>
    /// Turn a bought tile from grey and locked into owned, where it stands.
    /// </summary>
    /// <remarks>
    /// Animated rather than switched. What happens here is the payoff for
    /// everything the prestige system asks of a player, and as a state change
    /// applied between two frames it lasted no time at all — the skin was simply
    /// already bought.
    /// </remarks>
    private static void Relight(Slot slot)
    {
        if (slot.Colour is not null)
        {
            slot.Art.Source = slot.Colour;
        }

        var ease = new QuadraticEase { EasingMode = EasingMode.EaseOut };

        // The lock goes first, and is gone before the colour has finished
        // arriving: the answer to "can I have this" lands before the reward.
        var lift = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease };
        lift.Completed += (_, _) => slot.Badge.Visibility = Visibility.Collapsed;
        slot.Badge.BeginAnimation(OpacityProperty, lift);

        var bloom = TimeSpan.FromMilliseconds(240);
        slot.Art.BeginAnimation(OpacityProperty, new DoubleAnimation(1.0, bloom) { EasingFunction = ease });
        slot.Fallback.BeginAnimation(OpacityProperty, new DoubleAnimation(1.0, bloom) { EasingFunction = ease });
        slot.Name.BeginAnimation(OpacityProperty, new DoubleAnimation(1.0, bloom) { EasingFunction = ease });

        // One beat of the tile itself, so the eye is told which of the dozen on
        // screen just changed.
        if (slot.Tile.RenderTransform is ScaleTransform scale)
        {
            var pop = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(280) };
            pop.KeyFrames.Add(new EasingDoubleKeyFrame(1.06, KeyTime.FromPercent(0.4), ease));
            pop.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromPercent(1.0), ease));
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, pop);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, pop);
        }
    }

    /// <summary>What the window is for, said in whichever case is true.</summary>
    /// <remarks>
    /// With credits in hand the sentence is an instruction, because the player
    /// has just earned something and wants telling how to spend it; without one
    /// it is a score, because the gallery is then a collection and the
    /// interesting number is how far along. The chip beside it is the credit
    /// itself, and it is there to be watched going down.
    /// </remarks>
    private void Restyle()
    {
        // A credit can be banked with nothing left to spend it on -- an
        // unspendable one banks like any other. Both the instruction and the
        // score would be lies in that case.
        var spendable = _skins.Any(s => s.Pack is null && s.Award is null && !_unlocked(s));

        if (_heading is not null)
        {
            _heading.Text = _credits > 0 && !spendable
                ? $"{(_credits > 1 ? $"{_credits} banked" : "One banked")} — nothing left to unlock"
                : _credits > 1
                    ? $"Pick a locked skin to unlock — {_credits} banked, one skin each"
                    : _credits == 1
                        ? "Pick a locked skin to unlock, or any other to wear it"
                        : $"Choose a skin — {_owned} of {_total} unlocked";
        }

        if (_chip is not null && _chipText is not null)
        {
            _chip.Visibility = _credits > 0 ? Visibility.Visible : Visibility.Collapsed;
            _chipText.Text = $"★ {_credits}";
        }
    }

    /// <summary>
    /// Bring every tile on screen into line with the credits left.
    /// </summary>
    /// <remarks>
    /// Runs after each row is stamped out and after each purchase, because
    /// spending the last credit turns every remaining locked tile from a thing
    /// you can buy back into a thing you can only look at.
    /// </remarks>
    private void Dress()
    {
        foreach (var slot in _slots)
        {
            var live = Live(slot);
            slot.Tile.Background = Rest(slot);
            slot.Tile.Cursor = live ? Cursors.Hand : Cursors.Arrow;

            // Every tile is built with a mark and the owned ones drop it here,
            // rather than the mark being added only where it is wanted. One
            // place decides what a tile looks like, and it is this loop.
            slot.Badge.Visibility = slot.Unlocked ? Visibility.Collapsed : Visibility.Visible;

            // An edge on anything whose click can still do something. Across a
            // wall of padlocks, the difference between "a credit opens this" and
            // "you are only looking at this" was two shades of grey -- which is
            // no difference at all, in the one moment it matters.
            slot.Tile.BorderBrush = live && !slot.Unlocked ? Edge : Brushes.Transparent;

            if (slot.Unlocked)
            {
                continue;
            }

            // The same mark either way, lit differently: bright when the tile is
            // one click from opening, dim when it is only a statement of fact. A
            // pack tile is always the first of those -- its click goes to the
            // store, which is open whether or not a credit is banked.
            slot.Badge.Opacity = slot.Unbought || _credits > 0 ? 0.95 : 0.55;
            slot.Art.Opacity = 0.45;
            slot.Fallback.Opacity = 0.35;
            slot.Name.Opacity = 0.5;
        }
    }

    /// <summary>How a tile that is not owned says why not.</summary>
    private enum Mark
    {
        /// <summary>A credit opens it.</summary>
        Locked,

        /// <summary>Only an achievement opens it.</summary>
        Earned,

        /// <summary>It is in a pack, and the pack has not been bought.</summary>
        Unbought,
    }

    /// <summary>
    /// The badge over a tile that is not owned: a padlock for a skin a credit
    /// opens, a star for one that has to be earned, a plus for one that came in
    /// a pack.
    /// </summary>
    /// <remarks>
    /// <para>The star is the whole hint. It says this one is gettable and that a
    /// credit is not how, and it deliberately does not say what is -- an
    /// unexplained star on the wall is a better reason to keep going than a line
    /// of text naming a threshold thirty-six days away.</para>
    ///
    /// <para>The plus is the opposite kind of mark, and has to be: withholding
    /// the answer is charming for something the player can go and earn and
    /// merely annoying for something they can go and buy. It reads as "there is
    /// more", the tile takes the click, and the store page does the explaining
    /// -- which is the one part of this the game should not be improvising.</para>
    /// </remarks>
    private static UIElement Badge(Mark mark) => new Border
    {
        Width = 34,
        Height = 34,
        CornerRadius = new CornerRadius(17),
        Background = Shade,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
        Child = new TextBlock
        {
            Text = mark switch
            {
                Mark.Earned => "★",
                Mark.Unbought => "＋",
                _ => "🔒",
            },
            FontFamily = new FontFamily("Segoe UI Symbol"),
            FontSize = 16,
            Foreground = Ink,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        },
    };

    /// <summary>Put the still into the tile whenever the decode finishes.</summary>
    /// <remarks>
    /// Fire-and-forget, resuming on the UI thread it started on. If the row has
    /// changed by then the token is cancelled and nothing lands; if the window
    /// is gone the assignment falls on an orphaned Image and nothing cares; if
    /// the art is missing the source stays null and the type underneath goes on
    /// showing.
    /// </remarks>
    private async void Fill(Slot slot)
    {
        if (await Stills.GetAsync(slot.Palette, _fill.Token) is { } still)
        {
            Wear(slot, still);
        }
    }

    /// <summary>Put a decoded still into its tile, lit for what the tile is.</summary>
    private static void Wear(Slot slot, Stills.Still still)
    {
        // Both copies are kept, because a skin bought while this window is open
        // needs its colour back and the grey one is what it was wearing.
        slot.Colour = still.Colour;
        slot.Art.Source = slot.Unlocked ? still.Colour : still.Drained;
    }
}
