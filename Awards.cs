using System.Globalization;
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
/// you cannot see is not one you can want. The exceptions are two, and they
/// differ by how much they keep back. <see cref="Achievement.Hidden"/> holds
/// the name and the sentence both — a secret that spoils itself is not one.
/// <see cref="Achievement.Redacted"/> holds only the sentence, leaving the
/// name on the board where the roadmap needs it, because for those entries
/// the sentence <i>is</i> the reward.</para>
/// </remarks>
internal sealed class Awards : Window
{
    /// <summary>The art square, and the tile it sits in with its name.</summary>
    /// <remarks>
    /// Small on purpose. Fifty tiles carrying a sentence each made a window
    /// taller than most screens; the sentence moved to the tooltip and the
    /// tile kept the two things worth seeing at a glance -- the picture and
    /// whether it is lit. Ten columns, like the skin gallery, so the two
    /// windows are the same width and read as a pair.
    /// </remarks>
    private const double ArtSize = 58;
    private const double TileWidth = 86;
    private const int Columns = 10;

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

    public Awards(Func<Achievement, bool> earned, string odometer)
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

        Content = Build(earned, odometer);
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

    private UIElement Build(Func<Achievement, bool> earned, string odometer)
    {
        // The save is the authority on what has been earned, not the
        // predicates: an achievement is earned once it has been awarded and
        // paid for, and nothing may quietly un-earn it later.
        var count = Achievement.All.Count(earned);

        var heading = new TextBlock
        {
            // A score, like the picker with nothing to spend: this is a
            // collection, and the interesting number is how far along.
            Text = $"Achievements — {count} of {Achievement.All.Count}",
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
        if (Odometer(odometer) is { } reading)
        {
            panel.Children.Add(reading);
        }
        panel.Children.Add(scroller);
        return panel;
    }

    /// <summary>
    /// The odometer at full length: every digit of the number that never
    /// resets, above the achievements it is the running total of.
    /// </summary>
    /// <remarks>
    /// <para>The widget can only ever say this in summary -- a mantissa and a
    /// magnitude name, because it is a strip a couple of hundred pixels wide.
    /// This window has room, so here it is said in full, which is the only
    /// place in the game the whole thing is ever written down.</para>
    ///
    /// <para>It scrolls, because at the top of the ladder this is several
    /// thousand digits and there is no honest way to shorten it. Null before
    /// the first prestige, when the odometer does not exist yet.</para>
    /// </remarks>
    private static UIElement? Odometer(string digits)
    {
        if (string.IsNullOrEmpty(digits))
        {
            return null;
        }

        var label = new TextBlock
        {
            Text = "Prestige Acquired:",
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 11,
            Foreground = Ink,
            Opacity = 0.5,
            Margin = new Thickness(2, 0, 0, 4),
        };

        // Fixed, and not for tidiness: SizeToContent measures at infinite
        // width, so an unbounded TextBlock never wraps at all and a long
        // number opens a window several times wider than the desktop.
        var width = (TileWidth * Columns) - 26;
        var face = new Typeface(
            new FontFamily("Sitka Display"),
            FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        var size = Fit(digits, width, face);

        // No scroller. The whole number is shown, however many lines that
        // takes, and the window grows down to hold it.
        var value = new TextBlock
        {
            Text = digits,
            // The number's own face, not the interface's.
            FontFamily = face.FontFamily,
            FontSize = size,
            Foreground = Ink,
            Opacity = 0.85,
            TextWrapping = TextWrapping.Wrap,
            Width = width,
            LineHeight = size * 1.28,
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
        };

        var frame = new Border
        {
            Child = new StackPanel { Children = { label, value } },
            Padding = new Thickness(10, 8, 10, 8),
            Margin = new Thickness(0, 0, 0, 12),
            CornerRadius = new CornerRadius(6),
            Background = Worn,
        };
        return frame;
    }

    private static Border Tile(Achievement achievement, bool earned)
    {
        // A hidden achievement keeps everything back but its number, which is
        // the one thing the icon set gives away anyway.
        var secret = achievement.Hidden && !earned;

        // A redacted one keeps only its sentence back, and keeps its name and
        // its picture on the board.
        var withheld = secret || (achievement.Redacted && !earned);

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
            FontSize = 10,
            Foreground = Ink,
            TextAlignment = TextAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 5, 0, 0),
        };

        var stack = new StackPanel();
        stack.Children.Add(frame);
        stack.Children.Add(name);

        var tile = new Border
        {
            Child = stack,
            Width = TileWidth,
            Padding = new Thickness(5, 6, 5, 6),
            CornerRadius = new CornerRadius(6),
            Background = earned ? Worn : Brushes.Transparent,

            // The full name and its sentence, for the one tile being looked
            // at rather than for all fifty at once.
            ToolTip = new ToolTip
            {
                Content = new TextBlock
                {
                    Text = secret
                        ? "Hidden — earned by doing something you have not done yet."
                        : withheld
                            ? achievement.Name + " — there is a sentence under this one. "
                              + "Earn it and you can read it."
                            : achievement.Name + " — " + achievement.Description
                              + (achievement.Credit ? " Pays a skin." : ""),
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 12,
                    TextWrapping = TextWrapping.Wrap,
                    MaxWidth = 300,
                },
            },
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
    /// <summary>
    /// The type size at which <paramref name="count"/> digits fill whole lines
    /// exactly, across <paramref name="width"/>.
    /// </summary>
    /// <remarks>
    /// <para>A wrapped number ends on a ragged half-line, which on a block of
    /// nothing but digits looks like the number was cut off rather than
    /// finished. The fix is not to justify it -- there are no spaces in a
    /// number to stretch -- but to choose a size at which the digits come out
    /// even: pick a line length that divides the count, then set the size so
    /// exactly that many digits span the width.</para>
    ///
    /// <para>So the search is over the divisors of the digit count, and the
    /// winner is whichever lands nearest a comfortable reading size. A count
    /// with no usable divisor -- a prime one, most obviously -- gets the
    /// comfortable size and a short last line. That is allowed: there is no
    /// size that would fix it, and shrinking the type to chase one would be
    /// worse to read than the ragged edge.</para>
    /// </remarks>
    private static double Fit(string text, double width, Typeface face)
    {
        const double Ideal = 13, Smallest = 7, Largest = 20;

        var count = text.Length;

        // Measured off the real string rather than off ten digits, because the
        // number carries group separators now and a comma is narrower than a
        // digit. Averaging the whole thing keeps the separators in proportion;
        // assuming all-digits would run every line slightly wide.
        var probe = new FormattedText(
            text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            face, 100, Brushes.White, 96);
        var perPoint = probe.WidthIncludingTrailingWhitespace / count / 100.0;
        if (perPoint <= 0 || count <= 0)
        {
            return Ideal;
        }

        var best = Ideal;
        var closest = double.MaxValue;
        for (var perLine = 1; perLine <= count; perLine++)
        {
            if (count % perLine != 0)
            {
                continue;
            }

            var size = width / (perLine * perPoint);
            if (size < Smallest || size > Largest)
            {
                continue;
            }

            var off = Math.Abs(size - Ideal);
            if (off < closest)
            {
                closest = off;
                best = size;
            }
        }

        return best;
    }
}
