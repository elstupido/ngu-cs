using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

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
    private const int Columns = 10;

    // The menu's palette, so the two read as one piece of UI. The tint is
    // MenuBack's colour re-ordered to the ABGR the acrylic call wants.
    private const uint SlabTint = 0xF2201A16;
    private static readonly Brush Ink = Frozen(Color.FromRgb(0xED, 0xF1, 0xF6));
    private static readonly Brush Hot = Frozen(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));
    private static readonly Brush Worn = Frozen(Color.FromArgb(0x59, 0xFF, 0xFF, 0xFF));
    private static readonly Brush Shade = Frozen(Color.FromArgb(0x8C, 0x0E, 0x12, 0x18));

    private static Brush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    /// <summary>
    /// One tile's moving parts, kept so that buying a skin can light it where it
    /// stands rather than rebuilding the window.
    /// </summary>
    /// <remarks>
    /// Rebuilding would mean decoding fifty-odd stills again to show one change,
    /// and it would throw away the scroll position at the exact moment the
    /// player is looking at something.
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

    private readonly List<Slot> _slots = [];

    /// <summary>The tile this press started on, if it started on one.</summary>
    private Slot? _pressed;
    private readonly Func<Palette, bool> _buy;
    private readonly Action<Palette> _show;
    private TextBlock? _heading;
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
        _buy = buy;
        _show = show;
        _credits = credits;

        Title = "ngu — skins";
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

            // Open on what they are wearing. Past a screenful of skins the
            // gallery has a scroll position, and the only defensible one is
            // where the player already is.
            _slots.FirstOrDefault(s => s.Current)?.Tile.BringIntoView();
        };

        Content = Build(skins, unlocked, current);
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

    private UIElement Build(
        IReadOnlyList<Palette> skins,
        Func<Palette, bool> unlocked,
        Palette current)
    {
        // The score counts the game's own skins and not the packs', because the
        // two are not the same collection. Mixing them would tell a player who
        // has opened everything prestige can open that they are "45 of 59",
        // purely because a pack exists that they may not even want -- and the
        // only way to finish the sentence would be to buy it, which makes a
        // score of how far somebody has played into an advertisement.
        var earnable = skins.Where(s => s.Pack is null).ToArray();
        _total = earnable.Length;
        _owned = earnable.Count(unlocked);

        _heading = new TextBlock
        {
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
        top.Children.Add(_heading);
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
            Width = TileWidth * Math.Min(Columns, Math.Max(1, skins.Count)),
        };
        for (var i = 0; i < skins.Count; i++)
        {
            grid.Children.Add(Tile(skins[i], i, unlocked(skins[i]), current));
        }

        // The gallery outgrew the screen somewhere around the thirtieth skin and
        // is still growing, so it scrolls. Capped against the work area rather
        // than a constant, because the widget is as at home on a laptop as on
        // the monitor this was written on, and SizeToContent would otherwise
        // cheerfully build a window taller than the display.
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

        Restyle();
        return panel;
    }

    private Border Tile(Palette palette, int index, bool unlocked, Palette current)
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
        };

        var slot = new Slot
        {
            Palette = palette,
            Tile = tile,
            Art = art,
            Fallback = fallback,
            Name = name,
            Badge = badge,
            Current = ReferenceEquals(palette, current),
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

        Fill(slot, digit);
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

        if (_credits > 0)
        {
            // Still money in the bank: stay open, because one credit buys one
            // skin and they have another to spend.
            Restyle();
            return;
        }

        Close();
    }

    /// <summary>Turn a bought tile from grey and locked into owned, in place.</summary>
    private static void Relight(Slot slot)
    {
        slot.Badge.Visibility = Visibility.Collapsed;
        slot.Art.Opacity = 1.0;
        slot.Fallback.Opacity = 1.0;
        slot.Name.Opacity = 1.0;

        if (slot.Colour is not null)
        {
            slot.Art.Source = slot.Colour;
        }
    }

    /// <summary>
    /// Bring the heading and every locked tile into line with the credits left.
    /// </summary>
    /// <remarks>
    /// Runs at build and after each purchase, because spending the last credit
    /// turns every remaining locked tile from a thing you can buy back into a
    /// thing you can only look at.
    /// </remarks>
    private void Restyle()
    {
        if (_heading is not null)
        {
            // What the window is for, in whichever of the cases is true right
            // now. With credits in hand the sentence is an instruction, because
            // the player has just earned something and wants telling how to
            // spend it; without one it is a score, because the gallery is then a
            // collection and the interesting number is how far along.
            _heading.Text = _credits > 1
                ? $"Pick a locked skin to unlock — {_credits} banked, one skin each"
                : _credits == 1
                    ? "Pick a locked skin to unlock, or any other to wear it"
                    : $"Choose a skin — {_owned} of {_total} unlocked";
        }

        foreach (var slot in _slots)
        {
            slot.Tile.Background = Rest(slot);
            slot.Tile.Cursor = Live(slot) ? Cursors.Hand : Cursors.Arrow;

            // Every tile is built with a mark and the owned ones drop it here,
            // rather than the mark being added only where it is wanted. One
            // place decides what a tile looks like, and it is this loop.
            slot.Badge.Visibility = slot.Unlocked ? Visibility.Collapsed : Visibility.Visible;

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
    /// Fire-and-forget from the constructor, resuming on the UI thread it
    /// started on. If the window is gone by then, the assignment lands on an
    /// orphaned Image and nothing cares; if the art is missing, the source stays
    /// null and the type underneath goes on showing.
    /// </remarks>
    private static async void Fill(Slot slot, char digit)
    {
        // Twice the display size, so the thumbnail still reads on a 200% laptop.
        var still = await Film.StillAsync(slot.Palette, digit, (int)(ArtSize * 2));
        if (still is null)
        {
            return;
        }

        // Kept whatever the state, because a skin bought while this window is
        // open needs its colour back and decoding it twice to get there would be
        // paying for the same frame to answer the same question.
        slot.Colour = still;
        slot.Art.Source = slot.Unlocked ? still : Drain(still);
    }

    /// <summary>
    /// The same picture with the colour taken out of it, alpha untouched.
    /// </summary>
    /// <remarks>
    /// <para>Done by hand rather than with a format conversion.
    /// <see cref="FormatConvertedBitmap"/> to a grey pixel format throws the
    /// alpha channel away, and these are cut-out digits — losing alpha would put
    /// a grey box round every locked skin, which is worse than not draining them
    /// at all.</para>
    ///
    /// <para>Runs once per locked tile as its decode lands, off the back of an
    /// already-async fill, on a picture about two hundred pixels square. It is
    /// nowhere near any path the number takes.</para>
    /// </remarks>
    internal static BitmapSource Drain(BitmapSource source)
    {
        // Straight alpha, not premultiplied: the arithmetic below is the same
        // either way, but writing the result back as Bgra32 when it arrived
        // premultiplied would apply the alpha a second time.
        var straight = source.Format == PixelFormats.Bgra32
            ? source
            : new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);

        var width = straight.PixelWidth;
        var height = straight.PixelHeight;
        var stride = width * 4;
        var pixels = new byte[stride * height];
        straight.CopyPixels(pixels, stride, 0);

        for (var i = 0; i < pixels.Length; i += 4)
        {
            // Rec. 601 luma, in integers. A flat average of the channels would
            // leave the greens too dark and the blues too light, and half this
            // library is green.
            var grey = (byte)((pixels[i + 2] * 77 + pixels[i + 1] * 150 + pixels[i] * 29) >> 8);
            pixels[i] = grey;
            pixels[i + 1] = grey;
            pixels[i + 2] = grey;
        }

        var drained = BitmapSource.Create(
            width, height, straight.DpiX, straight.DpiY,
            PixelFormats.Bgra32, null, pixels, stride);
        drained.Freeze();
        return drained;
    }
}
