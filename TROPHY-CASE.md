# The Trophy Case — design blueprint

> **2026-08-20, late: the first art generation was thrown away entirely —
> the code survived it.** The window, the menu row, the manifest shape and
> the patch-compositing model are right and stay: compositing is the way,
> and compositing was never the problem.
>
> **The mistake was starting with a model at all.** The ground truth of
> everything was ChatGPT's hero render — a model's invention. We had
> authored geometry before that (the 3D sketch: exact alcove boxes, a
> chosen camera, an approved packing) and abandoned it the moment the
> generated cabinet looked handsome. From then on, "where is anything" was
> only answerable by measuring a hallucination, and every registration
> fight of the night was surveying work inside someone else's dream.
>
> **The rule: start from an authored anchor and feed it forward.** The
> anchor is ours — a render of our own geometry, boxes known a priori
> because we placed them. Every model in the chain is handed the anchor
> (or an anchor-crop) and asked to add *material* to it — walnut, brass,
> gold, motion — never to invent geometry, because geometry is settled
> before any model is involved. Coordinates flow forward from the anchor
> and are never recovered afterward; nothing needs snapping back because
> nothing was ever free to move. Compositing over authored coordinates is
> trivial. Compositing over discovered coordinates is what this night was.

The case for the game's "moment" numbers: a shadow-box cabinet shaped as the
game's icon, a giant **42**, whose stroke interiors hold recessed alcoves.
Each alcove holds one animated trophy representing a number worth stopping
for — the numeric achievements from [ACHIEVEMENTS.md](ACHIEVEMENTS.md) and
landmarks from [data/named-numbers.json](data/named-numbers.json) /
[data/joke-numbers.json](data/joke-numbers.json).

Sketched and approved 2026-08-20 (3D model, camera picker). Hero render
generated and accepted the same day: [art/case/hero-empty.png](art/case/hero-empty.png).
Where the render and the sketch disagree, **the render is canon** — every
trophy asset must sit believably in the case as it actually looks.

## Geometry

Grid unit: one cell. Both digits are 6 wide x 10 tall, strokes 2 cells wide,
cavities 1 cell deep, punched through to a walnut back panel. Outer frame
proud of the digit faces. All alcove floors at the same depth; every trophy
stands on its floor.

**Digit 4** outline: left arm cols 0-1 rows 0-5, crossbar rows 4-5 full
width, right stroke cols 4-5 rows 0-9.

**Digit 2** outline: top bar rows 0-1, right column cols 4-5 rows 0-5,
middle bar rows 4-5, left column cols 0-1 rows 4-9, bottom bar rows 8-9.

## The roster and the two ladders

Height in the frame is uniform; **Z-protrusion encodes difficulty** — the
harder the moment, the further the trophy juts out of its alcove toward the
viewer, bringing its plinth forward with it like a shelf slid out. The
unreachable mathematics pieces invert this: sunk against the back wall,
dimmed, where a hand cannot go.

Slots below name the alcoves of the hero render (the render's 4 is a
diagonal-head 4 with seven alcoves; the sketch's 2x2 joke block became one
tall curio column, four tiny pieces on mini-shelves in a single alcove).

| Slot (as rendered) | Trophy | Value | Kind | Z |
|---|---|---|---|---|
| 4 mid left arm, square | Ten Thousand | 10^4 | ach #1 | 0.15 |
| 4 lower row, left square | Million | 10^6 | ach #3 | 0.25 |
| 4 lower row, right square | Billion | 10^9 | landmark, scale-conflict piece | 0.40 |
| 4 bottom center, tall | nice, 420, 1337, over 9000 | — | joke curio column | 0.08 |
| 4 upper right, tall | Avogadro | 6.022x10^23 | landmark | 0.45 |
| 4 junction, small square | INT_MAX | 2^31−1 | joke-adjacent | 0.35 |
| 4 bottom right, tall | Decillion | 10^33 | ach #5 | 0.55 |
| 2 top bar 2x2 left | Eddington | 10^80 | landmark | 0.60 |
| 2 top bar 2x2 right | Shannon | 10^120 | landmark | 0.68 |
| 2 right col 2x4 | Centillion | 10^303 | ach #7 | 0.82 |
| 2 middle bar 2x2 x3 | TREE(3), Graham g64, Sand Reckoner | expressions | unreachable | sunk |
| 2 left col 2x4 | Millinillion | 10^3003 | ach #11 | 1.00 — furthest out |
| 2 bottom bar 4x2 | Googol | 10^100 | ach #6, marquee | 0.72 |

Narrative placement: the climb starts at the 4's top left, science in the
middle magnitudes, the unreachable mathematics corner in a row across the
2's middle bar, the summit pieces (Millinillion column, Googol marquee)
anchoring the bottom right where the eye ends.

All six numeric achievements are present (1, 3, 5, 6, 7, 11). The
non-numeric achievements (prestige, skins, the click) are not number
moments and stay out of the case.

## Camera — FIXED, decided

Sketch target was quarter-left yaw 22°, pitch 7°, ~38° fov. The accepted
hero render came out gentler — roughly 12° quarter-left with a slight
downward pitch — and **the render's viewpoint is the canon**: every trophy
asset is generated to sit believably in the case as rendered. Generators
will not hit an exact angle to the degree; match by eye against the hero,
prioritising clarity over blueprint fidelity.

## Art plan — revised 2026-08-20 evening

The image generator cannot hold a camera angle across sixteen assets; the
video model can. And the case itself is not a composite: **the case is a
real-time 3D render in the game** (WPF `Viewport3D`, geometry from the
approved sketch — outlines and alcove boxes exist as data), textured from
the hero render's material language. Trophies live inside it as textured
quads playing their clips.

**SUPERSEDED — the orbit/angle-matching approach below was rejected on
sight** (matching one edge exactly just spotlights every other mismatched
cue; two independently-generated projections never share a world). Archived
under `art/case/_old_orbit-angle-matching/`. What replaced it:

## The infill pipeline — the one that works (Googol proven end to end)

1. **Divide**: crop the target alcove from the hero with margin
   (`plate-marquee.png`, 3x upscale). 2. **Infill**: Martin pastes the
   plate into ChatGPT — "keep the alcove exactly as it is, place <trophy>
   inside" — the model paints the trophy into the case's own pixels, so
   perspective/lighting/registration are inherited, not matched
   (`infill-googol-marquee.png`). 3. **Animate**: H3 i2v on the infilled
   plate, static camera, idle skit (`prompts\idle_googol_case.txt`,
   1344x832x158f — the 5090 handles it, ~9-13 min). H3 hard-cuts away from
   the plate's off-center composition in the first frames on every seed
   tried (f1 at seed 1234, f16 at 5678) then holds obediently — chop the
   pre-cut frames; the survivor is stable and loops (seam 5.5 vs mid-motion
   9.9). 4. **Re-register**: the post-cut framing differs from the plate;
   template-match the alcove interior (edge-map NCC over scales — global
   whole-frame correlation mis-locks, use the local template) to get
   scale/offset, then crop-resize each frame back into the hero's alcove
   interior box, feathered, NO gain correction (border-ring gain matching
   blows out the golds). 5. **Composite**: hero still + per-alcove looping
   patch = the living case (`case-alive-googol.mp4`, `patch-googol.mp4`).

End state: the case is the hero still (or later a real 3D `Viewport3D`
build) with one looping patch per earned trophy composited over its alcove;
unearned = patch absent. Adding a trophy = one plate through the loop.

**Shipping scope, decided 2026-08-20: the case launches with two trophies —
Googol and Millinillion.** Both patches are done. The other slots stay in
the manifest as unbuilt; the pipeline adds one alcove per infill whenever
the roster grows. Plates for INT_MAX, Avogadro and the joke curio box are
already cut in `art/case/` when wanted.

Old per-trophy pipeline (rejected, kept for the record):

1. **Generate the trophy straight-on** on flat magenta (ChatGPT, fresh
   chat, furniture language: gold sculpture of the number, walnut base,
   blank brass plaque). Angle does not matter — H3 fixes it.
2. **H3 orbit pass**: i2v from that still, camera orbits left to ~25° over
   2.4 s then holds (`prompts\orbit_googol.txt` is the template; 73 f,
   1344x768, seed 1234). The trophy is prompted as a rigid museum object.
3. **Chop by slope match, not by degrees.** "Sitting properly" is an
   observable: the trophy base's bottom edge must run parallel, in image
   space, to the target alcove's brass rail. Measure the rail slope once
   per alcove (brass-mask line fit on the hero); measure the base-edge
   slope per orbit frame (dark-mask line fit on the walnut base — every
   trophy has one, by design, as the fiducial); chop at the matching
   frame. The first attempt (frame 33 of a LEFT orbit, picked by assumed
   linearity) was wrong twice over: the ChatGPT "straight-on" start is not
   straight-on (Googol began at −2.9°), and the match direction was
   rightward. Orbit right; the slope curve crosses the target. Googol:
   frame 49 of the right orbit (err 0.0003). Millinillion: frame 14 (the
   portrait orbit wobbled — curve non-monotonic — but crosses the target).
   Per-alcove rail slopes vary (−0.65° marquee, +2.94° tall column): the
   generated case's perspective is not globally consistent, so matching is
   per-alcove, never global.
4. The chopped frame is the seated still; the hold tail and the orbit make
   turntable/idle material.

Proven on both formats the same evening — Googol (wide marquee, landscape
1344x768) and Millinillion (tall spire, portrait 768x1344), both chopped at
frame 33, both seating believably. `proof-two-seated.png` shows the pair in
the case. Assets per trophy in `art/case/`: `trophy-<name>.png`
(straight-on), `orbit-<name>.mp4`, `trophy-<name>-f33.png` (angled, keyed),
plus proofs. Alcove interior boxes measured so far (fractions of hero W/H):
marquee x 0.652-0.840, floor y 0.888; lower-left tall column x 0.555-0.640,
y 0.683-0.887.

Known keyer debt: magenta despill inside fine gold lattice still leaves a
warm pink cast (visible in the Googol's zero-wave); acceptable for proofs,
wants the import-digit despill treatment for shipping assets. The hero's
alcove interiors are also lit inconsistently (some read viewed-from-right)
— irrelevant once the case is real 3D, which is the plan.

## Open

- Where the case lives: widget display mode vs its own window. Undecided;
  decides final resolution, not layout.
- Roster is a starter sixteen; the registry holds 136 landmarks + 175
  jokes to promote as the case (or a sequel shelf) grows.
