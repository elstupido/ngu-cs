// The digits themselves, on the beat.
//
// Compiled to Surge.ps -- see Surge.cs for the fxc line and why the compiled
// output is committed.
//
// Two things, both from the art itself. The rim comes from the alpha the
// pipeline already carries: digit art is neon keyed off black, so
// tools/BuildArt puts the glyph's silhouette and halo into the alpha channel
// and nothing since throws it away. Eight taps turn that back into an edge, on
// any skin, with nothing added to the assets. The core is that same neon,
// lifted.
//
// The ripples are NOT here. They live one layer down, in a single pond behind
// the whole number -- see Pond and Ripples. Ripples belong to the water, not to
// any one digit, and a ripple that stopped at the edge of the digit that made
// it was the thing that made this look like five effects instead of one.
//
// WPF hands this PREMULTIPLIED colour and expects premultiplied back, which is
// why colour and alpha move together below.

sampler2D Input : register(s0);

/// The beat swell, 0 between beats and 1 on one.
float Lift : register(c0);

/// The rim's colour -- the skin's accent, turned by the beat.
float4 Tint : register(c1);

/// How far out to look for the silhouette edge, in UV.
float2 Reach : register(c2);

/// How much the digit's own colour lifts on the beat.
float Core : register(c3);

float4 main(float2 uv : TEXCOORD) : COLOR
{
    float4 here = tex2D(Input, uv);

    float2 straight = Reach;
    float2 corner = Reach * 0.70710678;

    float around =
        tex2D(Input, uv + float2( straight.x, 0)).a +
        tex2D(Input, uv + float2(-straight.x, 0)).a +
        tex2D(Input, uv + float2(0,  straight.y)).a +
        tex2D(Input, uv + float2(0, -straight.y)).a +
        tex2D(Input, uv + float2( corner.x,  corner.y)).a +
        tex2D(Input, uv + float2(-corner.x, -corner.y)).a +
        tex2D(Input, uv + float2( corner.x, -corner.y)).a +
        tex2D(Input, uv + float2(-corner.x,  corner.y)).a;

    // Ink nearby that is not ink here: just outside the keyed silhouette.
    float rim = saturate((around * 0.125) - here.a) * Lift;

    float4 lit;
    lit.rgb = here.rgb + (Tint.rgb * rim) + (here.rgb * Lift * Core);
    lit.a = here.a + rim;

    return saturate(lit);
}
