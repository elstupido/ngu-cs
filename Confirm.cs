using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace Ngu;

/// <summary>
/// A yes-or-no, in the widget's own clothes.
/// </summary>
/// <remarks>
/// <para>Here rather than a <see cref="MessageBox"/> because the system one
/// arrives in system chrome — square corners, its own title bar, its own
/// colours — beside a window that has gone to some trouble not to have any of
/// that. The gallery and the picker already establish what a window of this
/// game looks like; this is the same slab, the same ink, the same acrylic.</para>
///
/// <para>It is deliberately hard to answer by accident: the destructive button
/// is not the default, Escape cancels, and closing the window is a no. The one
/// thing this is used for so far vaporises a month of growth if it is wrong.</para>
/// </remarks>
internal sealed class Confirm : Window
{
    /// <summary>Did they say yes? False for every other way out.</summary>
    public bool Confirmed { get; private set; }

    private const uint SlabTint = 0xF2201A16;
    private static readonly Brush Ink = Frozen(Color.FromRgb(0xED, 0xF1, 0xF6));
    private static readonly Brush Hot = Frozen(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));
    private static readonly Brush Edge = Frozen(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF));

    private static Brush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    public Confirm(string heading, string body, string yes, string no)
    {
        Title = "ngu";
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

        Content = Build(heading, body, yes, no);

        // Borderless and full of Borders rather than controls, so nothing
        // here takes focus on its own and Escape would go unheard.
        Focusable = true;
        Loaded += (_, _) => Focus();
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

    private UIElement Build(string heading, string body, string yes, string no)
    {
        var title = new TextBlock
        {
            Text = heading,
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 15,
            FontWeight = FontWeights.SemiBold,
            Foreground = Ink,
            Margin = new Thickness(0, 0, 0, 8),
        };

        var text = new TextBlock
        {
            Text = body,
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 12,
            Foreground = Ink,
            Opacity = 0.8,
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 340,
            Margin = new Thickness(0, 0, 0, 16),
        };

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        // Cancel first and nearest the corner the pointer arrives from, because
        // the safe answer should be the easy one.
        buttons.Children.Add(Button(no, false));
        buttons.Children.Add(Button(yes, true));

        var panel = new StackPanel { Margin = new Thickness(18, 16, 18, 14) };
        panel.Children.Add(title);
        panel.Children.Add(text);
        panel.Children.Add(buttons);

        // Only the heading drags. A window-wide DragMove captures the mouse
        // and swallows the button's release, so every button below it goes
        // dead and the dialog cannot be answered at all - which is the same
        // one-button collision the picker resolves by geography.
        title.Background = Brushes.Transparent;
        title.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ChangedButton == MouseButton.Left)
            {
                DragMove();
            }
        };
        return panel;
    }

    private Border Button(string label, bool answer)
    {
        var border = new Border
        {
            Child = new TextBlock
            {
                Text = label,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 12,
                Foreground = Ink,
                HorizontalAlignment = HorizontalAlignment.Center,
            },
            Padding = new Thickness(14, 6, 14, 6),
            Margin = new Thickness(8, 0, 0, 0),
            CornerRadius = new CornerRadius(5),
            BorderBrush = Edge,
            BorderThickness = new Thickness(1),
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
        };

        border.MouseEnter += (_, _) => border.Background = Hot;
        border.MouseLeave += (_, _) => border.Background = Brushes.Transparent;
        border.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            Confirmed = answer;
            Close();
        };
        return border;
    }

    /// <summary>Ask, and wait for the answer.</summary>
    /// <remarks>
    /// The owner may be absent. That is how the startup warning arrives: it
    /// runs before there is a widget to centre on, and CenterOwner with
    /// nothing owning it puts the window in the top-left corner.
    /// </remarks>
    public static bool Ask(Window? owner, string heading, string body,
                           string yes = "Yes", string no = "Cancel")
    {
        var dialog = new Confirm(heading, body, yes, no);
        if (owner is not null)
        {
            dialog.Owner = owner;
        }
        else
        {
            dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        dialog.ShowDialog();
        return dialog.Confirmed;
    }
}
