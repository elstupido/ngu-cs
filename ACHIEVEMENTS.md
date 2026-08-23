# Achievements — the design and the spec

The first twelve, and everything needed to build them. For the Steamworks
mechanics behind this see [STEAM-ACHIEVEMENTS.md](STEAM-ACHIEVEMENTS.md); this
document is what we are actually shipping and why.

## The model

**The save is authoritative. Steam is a projection of it.** This is §6.5 of the
research doc and it is the load-bearing decision here, for a reason particular
to this game: the portable build ships without `steam_api64.dll` at all, so a
design that lets Steam own achievement state would leave every DRM-free copy
with no achievements, no toasts, and — since achievements pay credits — no
rewards.

So: `Save.Earned` holds the earned ids. Nothing else is consulted to decide
whether an achievement has been earned, whether its credit has been paid, or
what the toast should say. Steam gets told afterwards, idempotently, and does
not get asked.

**Achievements grant credits through the prestige system.** `Progression`
already owns the credit economy — `Credits`, `Prestige()`, `Unlock()` — and
becomes the single grantor. An achievement that carries a credit calls into it
exactly as a prestige does, which means the star lights the same way, the
picker opens the same way, and an unspendable credit banks the same way. No
second economy.

**Everything is re-evaluated on load.** A reconcile pass walks all twelve
predicates against the save at startup and on the existing stats tick. This is
what makes achievements added after launch pop for existing players on their
next run (§6.6), and it costs twelve integer comparisons.

## The twelve

Times are wall-clock on Normal, measured with `tools\Tune`, climbing from 1.

| # | Name | Earned by | When | Credit | Hidden |
|---|---|---|---|---|---|
| 1 | Ten Thousand | The number reaches 10⁴ | ~40 min | ✅ | |
| 2 | Achievement Unlocked | Click an achievement toast | ~40 min | ✅ | 🔒 |
| 3 | Seven Figures | The number reaches a Million, 10⁶ | ~69 min | | |
| 4 | Back to One | Prestige once | ~69 min | | |
| 5 | Decillion | The number reaches 10³³ | 5.5 h | ✅ | |
| 6 | Googol | The number reaches 10¹⁰⁰ | ~15 h | ✅ | |
| 7 | Centillion | The number reaches 10³⁰³ | 35.7 h | ✅ | |
| 8 | Ten Times Over | Prestige ten times | days | ✅ | |
| 9 | Mileage | 1,000 decades on the odometer | days | ✅ | |
| 10 | Half Dressed | Own 25 skins | weeks | | |
| 11 | Millinillion | The number reaches 10³⁰⁰³ | 36.5 d | ✅ | |
| 12 | The Whole Wardrobe | Own every skin | the summit | | |

The numbering is fixed and load-bearing: it is the numeral on the Steam icon.
Order is roughly the order they are met, which makes the icon set read as a
ramp.

### Copy

Descriptions are Community-facing and localisable. The register is the rest of
the game's — dry, specific, never congratulatory.

| # | Description |
|---|---|
| 1 | The number reached ten thousand. It seemed worth mentioning. |
| 2 | You clicked an achievement. This is also an achievement. |
| 3 | A Million. The first number anyone brags about. |
| 4 | You gave the number back and started again. |
| 5 | Thirty-three zeroes, and the pace has not finished quickening. |
| 6 | Ten to the hundredth, named by a mathematician's nine-year-old nephew. This system does not have a word for it; it reads as ten duotrigintillion. |
| 7 | Three hundred and three zeroes, at the fastest the game ever runs. |
| 8 | Ten resets, and ten climbs back. |
| 9 | A thousand decades on the odometer that never resets. |
| 10 | Twenty-five skins earned. |
| 11 | Where the names begin composing themselves out of other names. |
| 12 | Every skin in the game. Nothing left to unlock. |

### The tension worth knowing about

Achievements 6, 7 and 11 are measured on `highest_decade`, which is a high-water
mark of **the number** — and prestige puts the number back to 1. Reaching a
Googol therefore means about fifteen hours *without prestiging*, and a
Millinillion means thirty-six days of it.

This is deliberate and it is the only real strategic choice the game contains:
prestige for skins, or hold for the deep magnitudes. Both paths pay credits, so
neither is a trap. Do not "fix" it by measuring these against the odometer —
that would collapse the two paths into one and delete the decision.

## Credits

Eight of the twelve pay a credit, which is 8 of the 44 currently locked skins.
The rest come from prestiging.

Four pay nothing, on two principles:

**Do not pay twice for one action.** *Back to One* fires on the prestige that
already paid a credit, and *Seven Figures* fires at a Million — which is the
first rung of the prestige ladder, so the prestige pays at the same instant.

**Do not pay skins for collecting skins.** *Half Dressed* and *The Whole
Wardrobe* are badges. At 12 there is by definition nothing left to spend on
anyway.

**Do not let money move an achievement, in either direction.** A skin bought in
a pack must not count toward one of these and must not be needed for one. Both
halves matter: counting them would fire a badge for a dozen skins nobody went
and got, and needing them would put a badge behind a purchase. Every
skin-counting condition here reads `Progression.EarnableSkins` rather than the
whole roster — see [DLC.md](DLC.md).

The first hour pays three credits — Ten Thousand at ~40 minutes, Achievement
Unlocked immediately after it, and the first prestige at ~69 minutes. That
front-loading is intentional: three skins inside seventy minutes teaches the
picker, the star and the whole loop while the player is still deciding whether
this thing is worth leaving open.

## Wiring

| # | Id / Steam API name | Condition | Steam progress stat |
|---|---|---|---|
| 1 | `ACH_HUNDRED` | `HighestDecades >= 2` | `highest_decade` ≥ 2 |
| 2 | `ACH_UNLOCKED` | `HighestDecades >= 2`, a beat behind #1 | `highest_decade` ≥ 2 |
| 3 | `ACH_MILLION` | `HighestDecades >= 6` | `highest_decade` ≥ 6 |
| 4 | `ACH_PRESTIGE_1` | `Prestiges >= 1` | `total_prestiges` ≥ 1 |
| 5 | `ACH_DECILLION` | `HighestDecades >= 33` | `highest_decade` ≥ 33 |
| 6 | `ACH_GOOGOL` | `HighestDecades >= 100` | `highest_decade` ≥ 100 |
| 7 | `ACH_CENTILLION` | `HighestDecades >= 303` | `highest_decade` ≥ 303 |
| 8 | `ACH_PRESTIGE_10` | `Prestiges >= 10` | `total_prestiges` ≥ 10 |
| 9 | `ACH_MILEAGE` | `TotalDecades >= 1000` | `total_decades` ≥ 1000 |
| 10 | `ACH_SKINS_25` | `Unlocked.Count >= 25` | `skins_unlocked` ≥ 25 |
| 11 | `ACH_MILLINILLION` | `HighestDecades >= 3003` | `highest_decade` ≥ 3003 |
| 12 | `ACH_SKINS_ALL` | `Unlocked.Count >= Progression.EarnableSkins` | — |

One id serves as both the save key and the Steam API name, so there is no
mapping table to keep in step. Steam API names are immutable in practice
(§2.1) — these are the names forever.

**One is granted manually rather than by a progress stat.** `ACH_SKINS_ALL` is
measured against a roster that grows most weeks, so a fixed Steam threshold
would quietly stop meaning "all"; the predicate reads the roster live instead.
It still reaches Steam through the ordinary reconcile pass, it simply gets no
progress bar.

**It reads `Progression.EarnableSkins`, not `Palette.All.Count`, and that is not
a detail.** Once a paid pack exists, `Palette.All` includes skins that are never
in the unlocked set — a pack skin's ownership is the pack's, asked of Steam and
written to no save. Compared against the whole roster this condition becomes
unreachable **by anybody** the day the first pack ships: not by a player who has
earned every skin, and not by one who has bought every pack either, since buying
puts nothing into the set being counted. Every skin-counting achievement counts
only what prestige can open, for the same reason — see [DLC.md](DLC.md).

`ACH_UNLOCKED` shares `ACH_HUNDRED`'s threshold rather than having one of its
own. Both are met in the same reconcile pass, and because `All` is in order and
the walk is in order, the second arrives a beat behind the first — which is
the joke.

Everything else names a progress stat purely for the free Community progress
bar. The game never reads those back — it evaluates its own predicates and
calls `SetAchievement` regardless, so a stat that Steam has not seen yet
changes nothing.

### Stats

| Stat | Type | Flags | Status |
|---|---|---|---|
| `highest_decade` | INT | increment only | exists |
| `total_prestiges` | INT | increment only | exists |
| `total_decades` | INT | increment only | exists |
| `skins_unlocked` | INT | increment only | **new** |

Leave Max Change unset on all four (§6.3): the odometer and the high-water mark
both make legitimate jumps a tight clamp would silently reject.

### Steam vs internal

All twelve are Steam achievements. The `Steam` flag exists on the definition
anyway, because it will matter: a new achievement is internal until the App
Admin entry is written, published, and the icons are drawn, and it should be
earnable and pay its credit in the meantime rather than waiting on paperwork.
An internal achievement is invisible to Steam and identical in every other way.

## The toast

**The toast is a number going up: your achievement count.** Earn the first and
the widget's face shows a **1**. Click it and it shows **2**. Every achievement
is itself a number going up, which is the only presentation that is on-theme
rather than borrowed from other games.

It is drawn with the same machinery as the number, because `Glyphs.Show()`
records each character's previous value and `Film.Frame()` looks up the
transition clip by the digit being *left* — and the clips are transitions: clip
`1` is literally a 1 becoming a 2. The count increments by exactly one, so the
real morph plays for free. The first one ever animates 0→1, a clip that
already exists.

Beat by beat:

```
0.0s   flare fires; the face swaps to the toast, showing the OLD count
0.3s   the digit morphs, ~0.5s
0.8s   the new count settles, idle loop under it
       the achievement's name in the label row
3.5s   back to the number
```

The 0.3s hold is the point — you watch 1 *become* 2 rather than 2 merely
appearing. The morph is the reward.

**It is a third display mode**, alongside `_expanded` and `_clockMode`, deriving
its visibility from `ApplyMode` exactly as they do. Clock mode already proves
the pipeline: push a different string through `Glyphs`, put a different label in
`Magnitude`, restore afterwards. No new layout, and therefore none of the
small-window overlap that the corner readouts have.

**The whole face is the click target** while a toast is showing — which is what
makes achievement 2 fair, since a 21-pixel label row is a cruel thing to ask
anyone to hit. Transparent background rather than none, or it is invisible to
hit-testing; `e.Handled = true` so the click does not also toggle the expanded
view.

**Art**: a dedicated numeral set rather than the player's current skin, so a
toast always looks like a toast and never like the number wearing fewer digits.
It also means type-only skins get art, and the same sheet renders the 24 Steam
icons — twelve numerals, achieved in colour and unachieved desaturated, which is
the pipeline §2.2 recommends. Loading a second film costs ~120 ms once, measured
against the ~190 ms a sixteen-digit Hex switch takes.

**Queue**: a reconcile pass can earn several at once. They show one at a time,
in index order, so five arrivals read as five beats rather than one mess.

## What to build

- `Achievements.cs` — the definitions, one array, in the shape `Palette.All` and
  `Difficulty.All` already establish: add an entry and the rest picks it up.
- `Save.Earned` — `string[]`, parallel to `Unlocked`.
- `Progression` — an `_earned` set, and `Award(achievement)` returning whether
  it was newly earned, paying the credit when it carries one.
- `MainWindow` — the reconcile pass on load and on the stats tick; the toast
  mode, its queue, and its click handler; `skins_unlocked` in `PushStats`.
- The art set, and the 24 icons rendered from it.

## Open

- **The achievement skin.** The numeral set is art either way, so it may as
  well also be wearable — one more entry in `Palette.All`, unlocked by the
  twelfth achievement. Decided in principle, not yet drawn.
- **Queue duration.** 3.5 s is right for a rare event and wrong for five in a
  row; shorten when queued, or let them run.
- **9 → 10.** The count gaining a digit has no transition clip and cuts, the
  same as the number does at every rollover. Happens once, ever. Author a
  bespoke clip only if it turns out to be conspicuous.

## The voices — Jay Groovy's pitch, taken 2026-08-22

The descriptions have an author, and then a second one who came first. Pitched
by Jay Groovy; built into `Achievements.cs`, where `Description` carries the
rules a new entry has to follow.

**Jacob** writes forty-three. Lower case, warm, reacts to the number instead of
explaining it. He signs `-J` only when he is talking about himself.

**Caleb** wrote seven, before Jacob, and is the reason the erudite register
exists at all: he knows the mathematics and resents being asked to make it
cute, so his facts land as rebukes. Capitalised, clipped, never signed. Jacob
notices him at *Ahead of the Curve* — Groovy's freebie line, verbatim.

Groovy's four intern lines are quoted, not paraphrased, and land at 1, 30, 37
and 41. His names all shipped except *Bigger, badder, bladder break* and
*World traveler*, which both need a clock the game does not keep.

### What this decided

The register the twelve were written in — *dry, specific, never
congratulatory* — is void. It was the right call to treat this as an
either/or rather than a garnish: a sentence is one voice or the other, and a
fact in Jacob's mouth is Caleb bleeding through.

The long Latin rungs settled themselves. Trigintillion through Nonagintillion
are eight entries that say nothing but *another three zeroes*, and they were
the weakest stretch of the fifty. Under Jacob they are the strongest, because
they are the only run long enough to feel like labour — so he stops
describing the number and starts describing the job.

Fifty turned out to be enough to hold an arc. Twelve would not have been.

### Redacted, not hidden

Eleven descriptions are `Redacted`: the name and the picture stay on the board,
the sentence does not until it is earned. Everything of Caleb's, and Jacob's
four beats about the job.

This is deliberately weaker than `Hidden`, which keeps a name back too. The
list is the roadmap and the roadmap is carried by *names* — hiding
*Googol* costs a rung the player was aiming at, while withholding the sentence
under it costs nothing and is the only reason to come back and read it. It
also fixes the surface this story is weakest on: the Steam overlay shows every
description at once, in its own order, earned or not, so an unredacted beat is
a beat already spent.
