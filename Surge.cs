using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace Ngu;

/// <summary>
/// What the beat looks like this frame, for the digits to wear.
/// </summary>
/// <remarks>
/// Every number here was a knob before it was a constant. How hard the surge
/// hits, how tight the outline reads, how far the digit swells: none of it can
/// be reasoned about, only watched against real music. <see cref="Tuning"/>
/// still owns them, and still re-reads them from a file while the widget runs.
/// </remarks>
internal readonly record struct Surging(
    double Lift,
    double Reach,
    double Core,
    double Swell,
    double Stroke,
    double Level,
    Color Tint);

/// <summary>
/// Makes the digits surge on the beat: the neon flaring, and a tight line drawn
/// round the digit's own silhouette.
/// </summary>
/// <remarks>
/// <para><b>Two things, both out of the art itself.</b> The outline comes from
/// the alpha the pipeline already carries - neon keyed off black puts the
/// silhouette and its halo into the alpha channel, so the edge is there to be
/// found on any skin with nothing added to the assets. The core is that same
/// neon, lifted.</para>
///
/// <para><b>A contour, not a blur.</b> The first version averaged eight alpha
/// taps and subtracted the middle one, which is a box blur by another name and
/// so could only ever produce a halo - fuzz, at any width. This one finds where
/// the alpha crosses a level and divides by how fast it is crossing, which
/// gives the distance to the silhouette's edge in pixels rather than a smear
/// around it. Thresholded, that is a line: the same width on a hard-keyed skin
/// as on one with a soft halo, and four taps instead of eight.</para>
///
/// <para><b>Nothing behind the digit is here.</b> This is the digit itself and
/// only the digit. What fills the space between them is <see cref="Milk"/>, a
/// whole MilkDrop running on its own — and it takes nothing from the number,
/// which is the arrangement that let it become somebody else's engine rather
/// than another effect of ours.</para>
///
/// <para><b>The compiled shader is committed.</b> <c>Surge.ps</c> is built from
/// <c>Surge.fx</c> by the Direct3D compiler in the Windows SDK:</para>
/// <code>fxc /T ps_2_0 /E main /Fo Surge.ps Surge.fx</code>
/// <para>A kilobyte, changes about never, and building it would put the Windows
/// SDK between this game and anyone trying to compile it. Rebuild it by hand
/// after editing the <c>.fx</c>.</para>
///
/// <para>Shader model 2 rather than 3, deliberately: WPF software-renders a
/// ps_2_0 effect on hardware that cannot manage it and simply <i>skips</i> a
/// ps_3_0 one. The failure worth designing for is a pulse that quietly does not
/// happen on a widget that otherwise works.</para>
/// </remarks>
internal sealed class Surge : ShaderEffect
{
    private static readonly PixelShader Compiled = new()
    {
        UriSource = new Uri("pack://application:,,,/Surge.ps", UriKind.Absolute),
    };

    public Surge()
    {
        PixelShader = Compiled;

        UpdateShaderValue(InputProperty);
        UpdateShaderValue(LiftProperty);
        UpdateShaderValue(TintProperty);
        UpdateShaderValue(ReachProperty);
        UpdateShaderValue(CoreProperty);
        UpdateShaderValue(PenProperty);
        UpdateShaderValue(LevelProperty);
    }

    public static readonly DependencyProperty InputProperty =
        RegisterPixelShaderSamplerProperty("Input", typeof(Surge), 0);

    public Brush Input
    {
        get => (Brush)GetValue(InputProperty);
        set => SetValue(InputProperty, value);
    }


    /// <summary>The beat swell, 0 between beats and 1 on one.</summary>
    public static readonly DependencyProperty LiftProperty =
        DependencyProperty.Register(
            nameof(Lift), typeof(double), typeof(Surge),
            new UIPropertyMetadata(0.0, PixelShaderConstantCallback(0)));

    public double Lift
    {
        get => (double)GetValue(LiftProperty);
        set => SetValue(LiftProperty, value);
    }

    /// <summary>The surge's colour - the skin's accent, turned by the beat.</summary>
    public static readonly DependencyProperty TintProperty =
        DependencyProperty.Register(
            nameof(Tint), typeof(Color), typeof(Surge),
            new UIPropertyMetadata(Colors.White, PixelShaderConstantCallback(1)));

    public Color Tint
    {
        get => (Color)GetValue(TintProperty);
        set => SetValue(TintProperty, value);
    }

    /// <summary>
    /// How far apart to measure the alpha's slope, in texture coordinates.
    /// </summary>
    /// <remarks>
    /// <para>Set from the glyph's real size every frame, because the digits sit
    /// in a Viewbox and the pixels they occupy have nothing to do with the size
    /// they were laid out at. Without it the outline is measured over a
    /// hairline on a large widget and over half a stroke on a small one.</para>
    ///
    /// <para>It is the ruler, not the pen. Short reads the edge exactly and
    /// picks up whatever noise the key left in the alpha; long averages over
    /// more of the art, which steadies the line and rounds its corners. The
    /// width of the line is <see cref="Pen"/>.</para>
    /// </remarks>
    public static readonly DependencyProperty ReachProperty =
        DependencyProperty.Register(
            nameof(Reach), typeof(Point), typeof(Surge),
            new UIPropertyMetadata(new Point(0, 0), PixelShaderConstantCallback(2)));

    public Point Reach
    {
        get => (Point)GetValue(ReachProperty);
        set => SetValue(ReachProperty, value);
    }

    /// <summary>How much the digit's own colour lifts on the beat.</summary>
    public static readonly DependencyProperty CoreProperty =
        DependencyProperty.Register(
            nameof(Core), typeof(double), typeof(Surge),
            new UIPropertyMetadata(0.85, PixelShaderConstantCallback(3)));

    public double Core
    {
        get => (double)GetValue(CoreProperty);
        set => SetValue(CoreProperty, value);
    }

    /// <summary>Half the outline's width, in <see cref="Reach"/> steps.</summary>
    /// <remarks>
    /// In steps rather than pixels because that is the unit the shader's
    /// distance comes out in, and doing the conversion here in managed code
    /// keeps the arithmetic somewhere it can be read. Glyphs divides the wanted
    /// width in pixels by the reach.
    /// </remarks>
    public static readonly DependencyProperty PenProperty =
        DependencyProperty.Register(
            nameof(Pen), typeof(double), typeof(Surge),
            new UIPropertyMetadata(0.8, PixelShaderConstantCallback(4)));

    public double Pen
    {
        get => (double)GetValue(PenProperty);
        set => SetValue(PenProperty, value);
    }

    /// <summary>
    /// Where in the art's own fade from ink to nothing the silhouette is taken
    /// to be.
    /// </summary>
    /// <remarks>
    /// Half way by default, so the line straddles the edge the way a pen would.
    /// Lower walks it out into the halo, higher tucks it inside the ink.
    /// </remarks>
    public static readonly DependencyProperty LevelProperty =
        DependencyProperty.Register(
            nameof(Level), typeof(double), typeof(Surge),
            new UIPropertyMetadata(0.5, PixelShaderConstantCallback(5)));

    public double Level
    {
        get => (double)GetValue(LevelProperty);
        set => SetValue(LevelProperty, value);
    }
}
