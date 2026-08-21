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

## Generate, then push down

The anchor law above governs geometry. This governs **style**, and it is the
same shape of idea: decide once, then feed the decision forward.

A set of images that must look like one set will not get there by describing
the look in fifty prompts. Words drift, and each image is generated in
ignorance of its siblings. So:

1. **Generate the guides.** One image per style, and nothing else — a swatch,
   a plain subject, whatever carries the look and no content worth copying.
   Look at them. These are cheap and they are the decision.
2. **Push down.** Every real image is generated with its guide as a reference
   latent. The guide supplies material, lighting and finish; the prompt
   supplies only the subject.

The guides being *generated* rather than described is the point. A prompt
saying "iridescent black ceramic with violet seams" means something slightly
different in every image; a picture of it means one thing in all of them.

### Prompts are everything — read the prompt before blaming the model

The first push-down run leaked badly: clay-tier pieces came back with gold
beads on them. The guide was not weak and the model was not confused. The
subjects had been written when every achievement was gold, so most of them
still *said* "a gold hourglass", and a subject that names a material argues
with its own tier and wins.

Nothing about the pipeline needed changing. Deleting the material words from
fifty subject strings fixed all of it in one pass. Before reaching for a
bigger model, a reference image, more steps or another seed: **read the prompt
that was actually sent.** It is usually the prompt.
