using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace Ngu;

/// <summary>
/// Turns the pond's two numbers into light.
/// </summary>
/// <remarks>
/// <para>Sits on the water layer, which is one image spanning the whole widget
/// behind the digits. Its pixels are not a picture: they are
/// <see cref="Pond"/>'s simulation, wave in red and trail in green. This reads
/// them and paints.</para>
///
/// <para>The result is transparent wherever the water is still, so the acrylic
/// behind the widget shows through untouched and the layer costs nothing to
/// look at when nothing is playing.</para>
///
/// <para><c>Ripples.ps</c> is committed, built from <c>Ripples.fx</c> by the
/// Direct3D compiler in the Windows SDK:</para>
/// <code>fxc /T ps_2_0 /E main /Fo Ripples.ps Ripples.fx</code>
/// <para>Model 2 rather than 3 for the same reason as <see cref="Surge"/>: WPF
/// software-renders a ps_2_0 effect where the hardware cannot, and silently
/// skips a ps_3_0 one.</para>
/// </remarks>
internal sealed class Ripples : ShaderEffect
{
    private static readonly PixelShader Compiled = new()
    {
        UriSource = new Uri("pack://application:,,,/Ripples.ps", UriKind.Absolute),
    };

    public Ripples()
    {
        PixelShader = Compiled;

        UpdateShaderValue(InputProperty);
        UpdateShaderValue(TintProperty);
        UpdateShaderValue(CrestProperty);
        UpdateShaderValue(TrailProperty);
    }

    public static readonly DependencyProperty InputProperty =
        RegisterPixelShaderSamplerProperty("Input", typeof(Ripples), 0);

    public Brush Input
    {
        get => (Brush)GetValue(InputProperty);
        set => SetValue(InputProperty, value);
    }

    /// <summary>The water's colour — the skin's accent, turned by the beat.</summary>
    public static readonly DependencyProperty TintProperty =
        DependencyProperty.Register(
            nameof(Tint), typeof(Color), typeof(Ripples),
            new UIPropertyMetadata(Colors.White, PixelShaderConstantCallback(0)));

    public Color Tint
    {
        get => (Color)GetValue(TintProperty);
        set => SetValue(TintProperty, value);
    }

    /// <summary>How hard the wave's crest reads as a line.</summary>
    public static readonly DependencyProperty CrestProperty =
        DependencyProperty.Register(
            nameof(Crest), typeof(double), typeof(Ripples),
            new UIPropertyMetadata(0.3, PixelShaderConstantCallback(1)));

    public double Crest
    {
        get => (double)GetValue(CrestProperty);
        set => SetValue(CrestProperty, value);
    }

    /// <summary>How hard the trail behind it shows.</summary>
    public static readonly DependencyProperty TrailProperty =
        DependencyProperty.Register(
            nameof(Trail), typeof(double), typeof(Ripples),
            new UIPropertyMetadata(0.08, PixelShaderConstantCallback(2)));

    public double Trail
    {
        get => (double)GetValue(TrailProperty);
        set => SetValue(TrailProperty, value);
    }
}
