// The pond, coloured.
//
// Compiled to Ripples.ps -- see Ripples.cs for the fxc line.
//
// The input is not a picture, it is the simulation: Pond writes the wave into
// red, signed about a mid grey so a trough survives an unsigned byte, and the
// trail into green. This turns those two numbers into light.
//
// WPF wants premultiplied colour back, which is why the tint is multiplied by
// the glow and the glow is also the alpha -- the water is transparent where it
// is still, so the widget's acrylic shows through everywhere nothing is
// happening.

sampler2D Input : register(s0);

/// The water's colour -- the skin's accent, turned by the beat.
float4 Tint : register(c0);

/// How hard the wave's crest reads as a line.
float Crest : register(c1);

/// How hard the trail behind it shows.
float Trail : register(c2);

float4 main(float2 uv : TEXCOORD) : COLOR
{
    float4 pond = tex2D(Input, uv);

    // Already a magnitude: Pond writes how big the wave is, not which way it
    // is going, so zero here is still water. That matters at the edge of the
    // layer, where a bilinear sample blends the last texel with nothing.
    float wave = pond.r;

    float glow = saturate((wave * Crest) + (pond.g * Trail));

    // Still water is mid grey, so *nothing* -- a sample from outside the
    // bitmap, which reads as zero -- comes back as a full-strength wave. That
    // painted a bright hairline along the edge of the layer where the sampler
    // reached past the last texel. The pond is opaque everywhere it exists and
    // absent everywhere it does not, so its own alpha says which is which.
    glow *= pond.a;

    return float4(Tint.rgb * glow, glow);
}
