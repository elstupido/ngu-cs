// The digits themselves, on the beat.
//
// Compiled to Surge.ps -- see Surge.cs for the fxc line and why the compiled
// output is committed.
//
// Two things, both from the art itself. The outline comes from the alpha the
// pipeline already carries: digit art is neon keyed off black, so
// tools/BuildArt puts the glyph's silhouette and halo into the alpha channel
// and nothing since throws it away. The core is that same neon, lifted.
//
// The outline is a CONTOUR of that alpha, not a blur of it. Eight taps averaged
// and subtracted -- which is what this did first -- is a box blur by another
// name, and a box blur can only produce a halo. Finding where the alpha crosses
// a level, and dividing by how fast it is crossing, gives the distance to the
// silhouette's own edge in pixels; threshold that and the line is as tight as
// asked for, the same width on a hard-keyed skin as on one with a soft halo,
// and it costs four taps instead of eight.
//
// Nothing behind the digit is here. This is the digit itself and only the
// digit. What fills the space between them is a whole MilkDrop running one
// layer down -- see Milk -- and it takes nothing from the number.
//
// WPF hands this PREMULTIPLIED colour and expects premultiplied back, which is
// why colour and alpha move together below.

sampler2D Input : register(s0);

/// The beat swell, 0 between beats and 1 on one.
float Lift : register(c0);

/// The outline's colour -- the skin's accent, turned by the beat.
float4 Tint : register(c1);

/// How far apart to measure the alpha's slope, in UV.
float2 Step : register(c2);

/// How much the digit's own colour lifts on the beat.
float Core : register(c3);

/// Half the outline's width, in those same steps.
float Pen : register(c4);

/// Where in the art's own fade from ink to nothing the silhouette is taken to be.
float Level : register(c5);

float4 main(float2 uv : TEXCOORD) : COLOR
{
    float4 here = tex2D(Input, uv);

    float ax = tex2D(Input, uv + float2(Step.x, 0)).a
             - tex2D(Input, uv - float2(Step.x, 0)).a;
    float ay = tex2D(Input, uv + float2(0, Step.y)).a
             - tex2D(Input, uv - float2(0, Step.y)).a;

    // How fast the alpha is changing, per step. The two taps straddle the point
    // by a step each way, hence the half.
    float slope = length(float2(ax, ay)) * 0.5;

    // How many steps away the silhouette's edge is. Where the art is flat --
    // deep inside the ink, or well clear of it -- the slope is nothing and this
    // runs off to a large number, which is the right answer: there is no edge
    // anywhere near here. The floor on the slope is what keeps that division
    // finite.
    float away = abs(here.a - Level) / max(slope, 0.002);

    // A step of ramp across the edge of the stroke, and the whole line only on
    // the beat.
    float rim = saturate(Pen - away + 0.5) * Lift;

    float4 lit;
    lit.rgb = here.rgb + (Tint.rgb * rim) + (here.rgb * Lift * Core);
    lit.a = here.a + rim;

    return saturate(lit);
}
