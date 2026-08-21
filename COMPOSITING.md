# Compositing animated images — the law of the anchor

How this project builds living pictures out of generated parts: a still
ground with animated patches composited over it. The scene cinemagraphs work
this way, the trophy case works this way, and anything after them will too.
This document exists because the first trophy-case art was built the wrong
way round and had to be thrown away entirely; the full case study is in
[TROPHY-CASE.md](TROPHY-CASE.md). The lesson is bigger than the case, so it
lives here.

## Compositing is the way

One still ground plus N independently animated patches is the right
architecture, and it was never the problem. It keeps every region
independently regenerable, makes state (a patch drawn or not drawn) free,
and matches how the game already thinks about art: packed clips, composited
at known rectangles, decoded by one decoder.

## The mistake that costs everything: starting with a model

Generative models invent geometry every time they touch an image. An image
model recomposes the reference it was handed. A video model recomposes
subject-against-scene even under an explicitly static camera, even when it
looks obedient. None of this can be prompted away, because composition is
part of what these models think making an image *is*.

So the one fatal ordering is the tempting one: generate something handsome
first, adopt it as ground truth, and derive coordinates from it afterwards.
From that moment "where is anything" is only answerable by measurement —
template matching, edge correlation, registration — against pixels that
were never fixed in the first place. Each downstream model conditions on
the previous model's drift, the errors compound, and every patch becomes a
registration fight against sources that keep moving. That was the whole
first trophy-case night: surveying work inside someone else's dream.

## The law: author the anchor, feed it forward

**Geometry is settled by us, before any model is involved.** The anchor is
an authored artifact — a render of our own layout, boxes placed by hand, a
camera we chose — and its coordinates are facts because we wrote them down,
not estimates because we measured them back.

**Every model is handed the anchor and asked to add material, never
geometry.** The image model dresses the anchor — walnut, brass, gold —
changing nothing structural. The infill model receives an anchor-crop whose
rectangle we authored. The video model receives an anchor-derived frame and
animates what is in it. A model's output is acceptable exactly insofar as
the anchor is still *in* it.

**Coordinates flow forward and are never recovered.** A crop carries its
rectangle with it from the anchor; the patch it becomes composites back at
that rectangle by construction. Nothing needs snapping back, verifying, or
re-registering, because nothing was ever free to move. If a stage's output
has visibly abandoned the anchor, the output is rejected and re-rolled —
it is never repaired downstream, because repair is measurement and
measurement is how the first night was lost.

Compositing over authored coordinates is trivial. Compositing over
discovered coordinates is a research project with a deadline of never.
