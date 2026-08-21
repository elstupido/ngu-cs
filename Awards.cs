using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Ngu;

/// <summary>
/// The achievement gallery: the twelve as their own artwork, the earned ones
/// there to be looked at and the rest there to be wanted.
/// </summary>
/// <remarks>
/// <para>The skin gallery's twin — same slab, same ink, same tile grid, same
/// drained-and-padlocked treatment for what you do not have yet. See
/// <see cref="Picker"/>; where the two disagree it is because an achievement
/// carries a sentence and a skin carries only a name.</para>
///
/// <para>It sells nothing. The picker exists to spend a credit, and this one
/// exists to be read, so a tile does not respond to a click — the only thing
/// it can do is say what it is, and it does that without being asked.</para>
///
/// <para>Locked achievements are shown rather than hidden, for the reason the
/// picker shows locked skins: the list doubles as the roadmap, and a reward
/// you cannot see is not one you can want. The exception is an achievement
/// marked <see cref="Achievement.Hidden"/>, which keeps its name and its
/// sentence back until it is earned — a secret that spoils itself is not
/// one.</para>
/// </remarks>
internal sealed class Awards : Window
{
    /// <summary>The art square, and the tile it sits in with its text.</summary>
    private const double ArtSize = 92;
    private const double TileWidth = 208;
    private const int Columns = 4;

    // The picker's palette, so the two galleries read as one piece of UI.
    private const uint SlabTint = 0xF2201A16;
    private static readonly Brush Ink = Frozen(Color.FromRgb(0xED, 0xF1, 0xF6));
    private static readonly Brush Worn = Frozen(Color.FromArgb(0x59, 0xFF, 0xFF, 0xFF));
    private static readonly Brush Shade = Frozen(Color.FromArgb(0x8C, 0x0E, 0x12, 0x18));

    private static Brush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    public Awards(Func<Achievement, bool> earned)
    {
        Title = "ngu — achievements";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = Brushes.Transparent;

        // The widget is topmost, and a window that opens underneath the thing
        // that opened it looks broken.
        Topmost = true;

        SourceInitialized += (_, _) =>
        {
            // The same three moves the picker makes, for the same reasons —
            // without them this is a black rectangle with square corners.
            if (PresentationSource.FromVisual(this) is HwndSource source
                && source.CompositionTarget is not null)
            {
                source.CompositionTarget.BackgroundColor = Colors.Transparent;
            }

            Acrylic.ExtendFrame(this);
            Acrylic.RoundCorners(this);
            Acrylic.Apply(this, Glass.Acrylic, SlabTint);
        };

        Loaded += (_, _) => Clamp();

        Content = Build(earned);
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

    private UIElement Build(Func<Achievement, bool> earned)
    {
        // The save is the authority on what has been earned, not the
        // predicates: an achievement is earned once it has been awarded and
        // paid for, and nothing may quietly un-earn it later.
        var count = Achievement.All.Count(earned);
        var credits = Achievement.All.Count(a => a.Credit && earned(a));

        var heading = new TextBlock
        {
            // A score, like the picker with nothing to spend: this is a
            // collection, and the interesting number is how far along.
            Text = credits > 0
                ? $"Achievements — {count} of {Achievement.All.Count}, {credits} of them paying a skin"
                : $"Achievements — {count} of {Achievement.All.Count}",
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

        // The header doubles as the handle, and only the header — the same
        // geography the picker uses to keep a drag off the tiles.
        top.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ChangedButton == MouseButton.Left)
            {
                DragMove();
            }
        };

        var grid = new WrapPanel
        {
            Width = TileWidth * Math.Min(Columns, Math.Max(1, Achievement.All.Count)),
        };
        foreach (var achievement in Achievement.All)
        {
            grid.Children.Add(Tile(achievement, earned(achievement)));
        }

        // Capped against the work area rather than a constant: twelve tiles fit
        // anywhere today, and the array is meant to be added to.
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

    private static Border Tile(Achievement achievement, bool earned)
    {
        // A hidden achievement keeps everything back but its number, which is
        // the one thing the icon set gives away anyway.
        var secret = achievement.Hidden && !earned;

        // Type until — and unless — the art arrives, which is the degrade the
        // whole game lives by. The numeral, because the numeral is what the
        // Steam icon carries.
        var fallback = new TextBlock
        {
            Text = secret ? "?" : achievement.Number.ToString(),
            FontFamily = new FontFamily("Sitka Banner"),
            FontSize = 46,
            Foreground = Ink,
            Opacity = 0.5,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };

        var art = new Image
        {
            Width = ArtSize,
            Height = ArtSize,
            Stretch = Stretch.Uniform,
        };

        var padlock = Padlock();
        padlock.Visibility = earned ? Visibility.Collapsed : Visibility.Visible;

        var frame = new Grid { Width = ArtSize, Height = ArtSize };
        frame.Children.Add(fallback);
        frame.Children.Add(art);
        frame.Children.Add(padlock);

        var name = new TextBlock
        {
            Text = secret ? "Hidden" : achievement.Name,
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = Ink,
            TextAlignment = TextAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 8, 0, 0),
        };

        var blurb = new TextBlock
        {
            Text = secret
                ? "Earned by doing something you have not done yet."
                : achievement.Description,
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 11,
            Foreground = Ink,
            Opacity = earned ? 0.62 : 0.42,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 3, 0, 0),
        };

        // The credit is the only thing here that is a fact about the game
        // rather than about the player, so it gets its own quiet line.
        var pays = new TextBlock
        {
            Text = achievement.Credit && !secret ? "pays a skin" : "",
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 10,
            Foreground = Ink,
            Opacity = earned ? 0.5 : 0.3,
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 4, 0, 0),
        };

        var stack = new StackPanel();
        stack.Children.Add(frame);
        stack.Children.Add(name);
        stack.Children.Add(blurb);
        stack.Children.Add(pays);

        var tile = new Border
        {
            Child = stack,
            Width = TileWidth,
            Padding = new Thickness(10, 10, 10, 8),
            CornerRadius = new CornerRadius(6),
            Background = earned ? Worn : Brushes.Transparent,
        };

        if (!earned)
        {
            art.Opacity = 0.45;
            fallback.Opacity = 0.3;
            name.Opacity = 0.55;
        }

        if (!secret)
        {
            Fill(art, achievement, earned);
        }

        return tile;
    }

    /// <summary>The badge over an unearned tile.</summary>
    private static UIElement Padlock() => new Border
    {
        Width = 30,
        Height = 30,
        CornerRadius = new CornerRadius(15),
        Background = Shade,
        Opacity = 0.85,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
        Child = new TextBlock
        {
            Text = "🔒",
            FontFamily = new FontFamily("Segoe UI Symbol"),
            FontSize = 14,
            Foreground = Ink,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        },
    };

    /// <summary>Put the thumbnail into the tile whenever the decode finishes.</summary>
    /// <remarks>
    /// Fire-and-forget, resuming on the UI thread it started on. If the window
    /// is gone by then the assignment lands on an orphaned Image and nothing
    /// cares; if there is no art, the source stays null and the numeral
    /// underneath goes on showing.
    /// </remarks>
    private static async void Fill(Image image, Achievement achievement, bool earned)
    {
        var still = await Still(achievement.Art, (int)(ArtSize * 2));
        if (still is null)
        {
            return;
        }

        // Unearned art is drained of colour rather than hidden, the same way a
        // locked skin is: the shape still reads, the reward does not.
        image.Source = earned ? still : Picker.Drain(still);
    }

    /// <summary>
    /// One thumbnail off the UI thread: a packed clip's first frame, or a
    /// still, or nothing.
    /// </summary>
    /// <remarks>
    /// Probed in the same order <see cref="Film.StillAsync"/> uses, so an
    /// achievement whose art later becomes an animation needs no change here —
    /// the mp4 simply starts winning.
    /// </remarks>
    private static Task<BitmapSource?> Still(string? art, int decodeWidth)
    {
        if (string.IsNullOrEmpty(art))
        {
            return Task.FromResult<BitmapSource?>(null);
        }

        return Task.Run(() =>
        {
            try
            {
                var root = Path.Combine(AppContext.BaseDirectory, "Assets", "Achievements");

                var clip = Path.Combine(root, $"{art}.mp4");
                if (File.Exists(clip) && Decode.FirstFrame(clip, decodeWidth) is { } packed)
                {
                    return packed;
                }

                var path = Path.Combine(root, $"{art}.png");
                if (!File.Exists(path))
                {
                    return null;
                }

                var image = new BitmapImage();
                image.BeginInit();
                image.UriSource = new Uri(path);
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.DecodePixelWidth = decodeWidth;
                image.EndInit();
                image.Freeze();
                return (BitmapSource?)image;
            }
            catch
            {
                // A thumbnail is not worth an exception. The numeral stands in.
                return null;
            }
        });
    }
}
