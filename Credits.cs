using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Navigation;

namespace Ngu;

/// <summary>
/// Who made the parts of this that nobody here made.
/// </summary>
/// <remarks>
/// <para><b>Why there is a window for it.</b> The widget stands on other
/// people's work — a physics sandbox, a visualiser, a beat tracker, an audio
/// stack — and most of it is copyleft. Some of that is a legal obligation and
/// some of it is just owed, and both are discharged by saying so somewhere a
/// person can actually read it.</para>
///
/// <para><b>Why it is here and not on the artwork.</b> The powder scenarios are
/// somebody's work and they are credited in full, on this page, by name. They
/// are deliberately not captioned over the simulation while it plays: the
/// number is the thing the game is about, the powder is what it stands in front
/// of, and a username burnt into the wallpaper serves nobody — not the player,
/// who did not ask for it, and not the author, who is better served by a page
/// that says what they made and links to it. Crediting someone and labelling
/// the scenery are different acts.</para>
///
/// <para><b>Built to match <see cref="Vis"/> and <see cref="Picker"/>.</b> Same
/// slab, same ink, same acrylic, same draggable header with a cross on the
/// right, same escape key. Three galleries that opened differently would read
/// as three different programs.</para>
///
/// <para>The scenario list is read from the manifest rather than written out
/// here, because the manifest is what ships beside the saves and a second copy
/// of the same names would be a second copy to get wrong.</para>
///
/// <para><b>Nothing opens this yet, and that is on purpose.</b> The window is
/// finished and stands on its own — <c>new Credits { Owner = this }.ShowDialog()</c>
/// is the whole of using it — but the menu it belongs on is being worked on
/// elsewhere, and two branches adding entries to the same context menu is a
/// conflict for no reason. It is deliberately unattached so it can be picked
/// up and hung wherever that work decides it goes.</para>
/// </remarks>
internal sealed class Credits : Window
{
    private const double PageWidth = 430;

    private const uint SlabTint = 0xF2201A16;
    private static readonly Brush Ink = Frozen(Color.FromRgb(0xED, 0xF1, 0xF6));
    private static readonly Brush Link = Frozen(Color.FromRgb(0x9C, 0xC4, 0xF0));

    private static Brush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    /// <summary>One thing the game is built on.</summary>
    /// <param name="Name">What it is called.</param>
    /// <param name="By">Who made it.</param>
    /// <param name="Licence">What it is under.</param>
    /// <param name="Url">Where it lives.</param>
    /// <param name="Note">Why it is here, in a line.</param>
    private sealed record Part(string Name, string By, string Licence, string Url, string Note);

    // The engines and libraries. Kept here rather than generated because these
    // are facts about the build, they change about once a year, and a wrong
    // licence line is worse than a stale one.
    private static readonly Part[] Parts =
    [
        new("The Powder Toy",
            "Stanislaw K Skowronek, Simon Robertshaw, jacob1, and contributors",
            "GPL-3.0",
            "https://powdertoy.co.uk",
            "The physics sandbox behind the number, run headless."),
        new("Butterchurn",
            "Jordan Berg",
            "MIT",
            "https://github.com/jberg/butterchurn",
            "MilkDrop, reimplemented in WebGL, and its preset packs."),
        new("BTrack",
            "Adam Stark, Matthew Davies and Mark Plumbley — Queen Mary University of London",
            "GPL-3.0",
            "https://github.com/adamstark/BTrack",
            "The beat tracker, ported to C#."),
        new("NAudio",
            "Mark Heath and contributors",
            "MIT",
            "https://github.com/naudio/NAudio",
            "The loopback capture the visualisers listen through."),
        new("FFTW",
            "Matteo Frigo and Steven G. Johnson — MIT",
            "GPL-2.0-or-later",
            "https://fftw.org",
            "Newtonian gravity, inside the powder library."),
        new("libpng, zlib, bzip2, JsonCpp",
            "their respective authors",
            "permissive",
            "https://github.com/The-Powder-Toy/The-Powder-Toy",
            "Bundled inside the powder library."),
    ];

    public Credits()
    {
        Title = "ngu — credits";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = Brushes.Transparent;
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

        Loaded += (_, _) => Clamp();
        Content = Build();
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

    private UIElement Build()
    {
        var heading = new TextBlock
        {
            Text = "Credits",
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
        close.MouseLeftButtonDown += (_, e) => { e.Handled = true; Close(); };

        var bar = new Grid { Background = Brushes.Transparent, Margin = new Thickness(0, 0, 0, 12) };
        bar.Children.Add(heading);
        bar.Children.Add(close);
        bar.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ChangedButton == MouseButton.Left)
            {
                DragMove();
            }
        };

        var page = new StackPanel { Width = PageWidth };

        page.Children.Add(Lead(
            "ngu is free software under the GNU General Public License, version 3 "
            + "or later, and it is built on the work below. Where that work is "
            + "copyleft, this one is too — which is the licence doing its job."));

        page.Children.Add(Header("Built on"));
        foreach (var part in Parts)
        {
            page.Children.Add(Entry(part.Name, part.By, $"{part.Licence} · {part.Note}", part.Url));
        }

        var scenes = Scenarios();
        if (scenes.Count > 0)
        {
            page.Children.Add(Header("Powder scenarios"));
            page.Children.Add(Lead(
                "Made by the people below and taken from The Powder Toy's public "
                + "save browser. These are their work, not ours, and not covered "
                + "by this game's licence."));

            foreach (var (title, author, url) in scenes)
            {
                page.Children.Add(Entry(title, author, null, url));
            }
        }

        var scroller = new ScrollViewer
        {
            Content = page,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            MaxHeight = Math.Max(340, SystemParameters.WorkArea.Height - 200),
            Padding = new Thickness(0, 0, 2, 0),
        };

        var panel = new StackPanel { Margin = new Thickness(18, 14, 18, 18) };
        panel.Children.Add(bar);
        panel.Children.Add(scroller);
        return panel;
    }

    private static TextBlock Lead(string text) => new()
    {
        Text = text,
        FontFamily = new FontFamily("Segoe UI"),
        FontSize = 11.5,
        Foreground = Ink,
        Opacity = 0.6,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(2, 0, 2, 14),
    };

    private static TextBlock Header(string text) => new()
    {
        Text = text,
        FontFamily = new FontFamily("Segoe UI"),
        FontSize = 11,
        FontWeight = FontWeights.SemiBold,
        Foreground = Ink,
        Opacity = 0.45,
        Margin = new Thickness(2, 8, 2, 8),
    };

    /// <summary>One credit: what it is, who made it, and a way to go and look.</summary>
    private static UIElement Entry(string name, string by, string? note, string url)
    {
        var stack = new StackPanel { Margin = new Thickness(2, 0, 2, 12) };

        var title = new TextBlock
        {
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 12.5,
            Foreground = Ink,
            TextWrapping = TextWrapping.Wrap,
        };

        if (string.IsNullOrEmpty(url))
        {
            title.Text = name;
        }
        else
        {
            // A real hyperlink rather than a styled label: it is the only way
            // somebody reading a credit can act on it, and going to look at
            // what an author made is the whole point of being told their name.
            var link = new Hyperlink(new Run(name))
            {
                NavigateUri = new Uri(url),
                Foreground = Link,
                TextDecorations = null,
            };
            link.RequestNavigate += Open;
            title.Inlines.Add(link);
        }

        stack.Children.Add(title);
        stack.Children.Add(new TextBlock
        {
            Text = by,
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 11,
            Foreground = Ink,
            Opacity = 0.65,
            TextWrapping = TextWrapping.Wrap,
        });

        if (!string.IsNullOrEmpty(note))
        {
            stack.Children.Add(new TextBlock
            {
                Text = note,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 10.5,
                Foreground = Ink,
                Opacity = 0.4,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 0, 0),
            });
        }

        return stack;
    }

    private static void Open(object sender, RequestNavigateEventArgs e)
    {
        e.Handled = true;
        try
        {
            Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception)
        {
            // No browser, or the shell refused. A credit that will not open is
            // still a credit, and there is nothing useful to say about it here.
        }
    }

    /// <summary>The scenarios and their authors, from the manifest that ships beside them.</summary>
    private static List<(string Title, string Author, string Url)> Scenarios()
    {
        var found = new List<(string, string, string)>();
        var manifest = Path.Combine(
            AppContext.BaseDirectory, "Assets", "Powder", "scenarios.json");

        if (!File.Exists(manifest))
        {
            return found;
        }

        try
        {
            using var note = JsonDocument.Parse(File.ReadAllText(manifest));
            if (!note.RootElement.TryGetProperty("scenarios", out var listed))
            {
                return found;
            }

            foreach (var entry in listed.EnumerateArray())
            {
                found.Add((
                    entry.TryGetProperty("title", out var t) ? t.GetString() ?? "?" : "?",
                    entry.TryGetProperty("author", out var a) ? a.GetString() ?? "?" : "?",
                    entry.TryGetProperty("url", out var u) ? u.GetString() ?? "" : ""));
            }
        }
        catch (JsonException)
        {
            // A manifest that will not parse means the powder mode is not
            // working either, and that is where it will be noticed.
        }

        return found;
    }
}
