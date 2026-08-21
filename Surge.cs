using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace Ngu;

/// <summary>
/// What the beat looks like this frame, for the digits to wear.
/// </summary>
/// <remarks>
/// Every number here was a knob before it was a constant. How hard the surge
/// hits, how sharp the ripple reads, how long its trail lasts: none of it can
/// be reasoned about, only watched against real music. <see cref="Tuning"/>
/// still owns them, and still re-reads them from a file while the widget runs.
/// </remarks>
internal readonly record struct Surging(
    double Lift, double Reach, double Core, double Swell, Color Tint);

/// <summary>
/// Makes the digits surge on the beat: the neon flaring, a ripple travelling
/// out from the digit's own outline, and the trail it leaves behind.
/// </summary>
/// <remarks>
/// <para><b>Two things, both out of the art itself.</b> The rim comes from the
/// alpha the pipeline already carries - neon keyed off black puts the
/// silhouette and its halo into the alpha channel, and eight taps turn that
/// back into an edge on any skin with nothing added to the assets. The core is
/// that same neon, lifted.</para>
///
/// <para><b>The ripples are not here.</b> They belong to <see cref="Pond"/>, a
/// single body of water behind the whole number. A ripple that stopped at the
/// edge of the digit that made it was what made this read as five effects
/// rather than one.</para>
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
    /// How far out to look for the silhouette edge, in texture coordinates.
    /// </summary>
    /// <remarks>
    /// Set from the glyph's real size every frame, because the digits sit in a
    /// Viewbox and the pixels they occupy have nothing to do with the size they
    /// were laid out at. Without it the rim is a hairline on a large widget and
    /// a smear on a small one.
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
}
