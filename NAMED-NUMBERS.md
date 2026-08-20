# Named Numbers — research brief

**Status:** brief only. No data gathered, no code written. This is a scope
document for whoever picks the work up.

**Related:** [ACHIEVEMENTS.md](ACHIEVEMENTS.md) (the toast is the obvious vehicle
for landmark crossings), `Naming.cs` (the system this extends).

---

## TL;DR

The game names magnitudes with a **generated** system — Conway–Wechsler, in
`Naming.cs`, unbounded and correct. It cannot express any of the numbers humans
actually named: myriad, lakh, crore, googol, Avogadro's number, quetta, kibi,
Graham's number.

The principle we settled on:

> **Named beats generated.**

Conway–Wechsler stops being the primary namer and becomes the **fallback for the
gaps** — which is what a generator is genuinely good at, covering the infinite
unnamed spaces between the named points.

The ask is a **registry of every named number in existence**, as data. Gathering
only — the consumption design (display substitution, crossing announcements,
achievements) stays with the game team.

---

## Context

While speccing achievements we went looking for a Googol. The game reaches 10¹⁰⁰
in about fifteen hours, and it displays:

```
10.00 DUOTRIGINTILLION
```

Which is *correct*. Tier 33 covers 10⁹⁹–10¹⁰¹·⁹⁹, and 10¹⁰⁰ sits at mantissa 10
inside it. But the most famous large number in the English language went past and
the game had nothing to say about it, because Conway–Wechsler only names powers
of a thousand, and a googol isn't one.

That is the general problem, and it is structural rather than a bug. The number
should be met by the accumulated vocabulary humans have invented for bigness, and
only fall back on machine-generated Latin when nobody ever bothered to name that
spot.

## What we want

**Every named number in existence**, as data. Not a curated top forty — the whole
inheritance, from *myriad* to *meameamealokkapoowa oompa*. Breadth is the point;
if a number has been given a name by anyone, in any tradition, with any degree of
seriousness, we want the entry with its attestation recorded so *we* can decide
later what to use.

Err toward inclusion. A flagged, sourced, dubious entry is useful. A missing one
is invisible.

## Scope — the families to cover

Treat each as a checklist item. Exhaustive within each.

**Western counting scales**
- Short scale (US / modern UK) — thousand through the Conway–Wechsler infinite tail
- **Long scale** (continental Europe, historical UK) — milliard, billiard,
  trilliard; *billion* = 10¹² here, which directly contradicts what we currently
  ship and must be recorded as a conflict, not silently resolved
- Chuquet (1484) and Peletier's modification — the historical originals
- Conway–Wechsler proper — the formalisation already implemented
- Indefinite/hyperbolic: zillion, jillion, squillion, gazillion, bajillion, umpteen

**The googol family**
- googol (10¹⁰⁰), googolplex (10^googol), googolplexian, googolduplex/triplex…
- Kasner & Newman's original framing, and the Milton Sirotta attribution

**SI and metric prefixes**
- Large: deca, hecto, kilo, mega, giga, tera, peta, exa, zetta, yotta,
  **ronna, quetta** (added 2022)
- Small: deci through quecto — record them even though this game only climbs
- Proposed and unofficial: hella, bronto, geop

**Binary prefixes (IEC 80000-13)**
- kibi, mebi, gibi, tebi, pebi, exbi, zebi, yobi, and proposed robi/quebi
- **Directly relevant:** the game ships a Hex skin that reads the number in base 16

**Indian / South Asian**
- lakh (10⁵), crore (10⁷), arab, kharab, neel, padma, shankh, mahashankh
- Vedic/Sanskrit ladder: ayuta, niyuta, prayuta, arbuda, nyarbuda, samudra,
  madhya, anta, parardha
- Buddhist/Jain enormities: asamkhyeya, tallakshana, dhvajagravati; the
  *Lalitavistara Sutra* ladder running past 10⁴²¹
- Jain cosmological measures: rajju, palya, sagaropama

**East Asian**
- Chinese: wàn (10⁴), yì, zhào, jīng, gāi, zǐ, ráng, gōu, jiàn, zhèng, zài, jí
- **Critical complication:** Chinese has multiple competing systems (下數/中數/上數)
  in which the same character denotes different magnitudes. Record all readings
  with their system; do not pick a winner.
- Buddhist-derived: 恒河沙 (Ganges sands), 阿僧祇, 那由他, 不可思議, 無量大數
- Japanese, Korean, Vietnamese equivalents and where they diverge from Chinese

**Ancient Mediterranean**
- Greek myriad (10⁴), myriad myriad
- Archimedes' *Sand Reckoner* — octads, and his ceiling around 10^(8×10¹⁶)
- Apollonius' tetrads
- Roman practice (and its absence of large-number vocabulary)

**Knuth's -yllion**
- myllion (10⁸), byllion (10¹⁶), tryllion (10³²) — each squares the last

**Named numbers of mathematics** — mostly unreachable, all real
- Graham's number, Skewes' numbers (both), Moser's number and Steinhaus–Moser
  mega/megiston, TREE(3), SCG(13), Rayo's number, Loader's number, Busy Beaver
  BB(n), Ackermann values

**Named quantities of science**
- Avogadro's number (6.02214076×10²³, exact by definition since 2019)
- Eddington number (~10⁸⁰), Shannon number (~10¹²⁰), atoms in the observable
  universe, Poincaré recurrence estimates

**Googology community coinages**
- Bowers: giggol, gaggol, geegol, boogol, tridecal, gongulus, and the long tail
- Saibian's notation and its named outputs
- These are genuinely *named* but of contested standing — flag accordingly

**Other language traditions**
- Hebrew (elef, revava), Arabic, Persian, and any others encountered

## Data format

JSON, one array, schema-validated. Per entry:

| Field | Notes |
|---|---|
| `name` | canonical name, as written |
| `aliases` | spellings, transliterations, plurals |
| `script` | original script where non-Latin (漢字, देवनागरी) |
| `value` | either `{mantissa, base, exponent}` **or** `{expression}` — see below |
| `kind` | `unit` \| `landmark` \| `indefinite` — see below |
| `system` | short-scale, long-scale, SI, IEC, Vedic, Chinese-中數, googology… |
| `language` | and region where it matters |
| `era` | when attested |
| `attestation` | `standard` \| `historical` \| `regional` \| `informal` \| `contested` |
| `source` | citation, ideally primary; Wikipedia is a starting point, not an endpoint |
| `conflicts` | ids of entries naming a different value with the same name |
| `notes` | anything a reader would want — etymology, the story, the dispute |

**Two fields carry most of the design weight:**

`value` — most entries are `10^n` and fit an integer exponent. Some do not:
Avogadro's is a mantissa times a power, kibi is a power of two, and googolplex
(10^10^100), Graham's number and TREE(3) exceed any positional notation at all.
Those get `expression` as a string, plus a `magnitude_hint` where one can be
given. **Do not force everything into an exponent field** — the unrepresentable
ones are exactly the most interesting entries.

`kind` — this determines what the game can do with an entry, so get it right:
- **`unit`** — the name works as a countable magnitude. You can say "three
  myriad", "five lakh", "two googol". These can *replace* a generated magnitude
  name in the display.
- **`landmark`** — the name denotes one specific quantity. "Avogadro's number"
  is not a unit; there is no such thing as three of them. These can only be
  *crossing events* — announced as the number passes.
- **`indefinite`** — zillion, umpteen. No value. Included for completeness and
  because they are funny.

## Constraints from the codebase

The researcher does not need to write game code, but the data has to survive
contact with it. Read `Naming.cs` and `MainWindow.xaml.cs` before finalising the
schema.

- **Values exceed every primitive.** The game's number is a `BigInteger` and the
  display maths already runs on logarithms because `double` dies at ~10³⁰⁸. Store
  exponents as integers or strings; never as floating point.
- **Lookup will be per-frame.** The display refreshes 60×/second and the codebase
  is fanatical about the hot path — no `ToString()` on the big number, bit-length
  instead of `Log10()` where possible. The registry must support O(1)-ish lookup
  by exponent. Sort it, or ship it pre-indexed.
- **Base is not always ten.** `Palette.Radix` supports 2–16 and the Hex skin runs
  the whole display in base 16. Record each entry's natural base; a system built
  around powers of a thousand does not transplant cleanly.
- **Names must not collide.** `tools/Tune` already asserts that 6000 generated
  tiers give 6000 distinct names — the elision machinery exists solely to prevent
  two magnitudes sharing a name. Real names collide constantly across traditions
  (*billion* being the worst offender). The registry must surface those in
  `conflicts` so the game can pick a lane per system rather than discovering the
  clash at runtime.
- **Long names already work.** The magnitude row is a `DownOnly` Viewbox sized for
  *quattuorquinquagintaquadringentillion* — 37 letters. Length is not a blocker;
  don't truncate anything for our benefit.

## Deliverables

1. **`named-numbers.json`** — the registry, schema-valid, sorted by magnitude.
2. **A schema file** the JSON validates against.
3. **A written report** covering: what was found, coverage per family, the
   conflicts discovered (especially short vs long scale), entries whose value is
   genuinely disputed, and anything encountered that this brief did not
   anticipate.
4. **A coverage table** — families from the scope list against entry counts, so
   gaps are visible rather than implied.

## Acceptance criteria

- Every entry has a source. Uncited entries are omitted or flagged `contested`.
- Every entry has a `kind`, and the unit/landmark call is defensible.
- Name collisions are recorded, not resolved.
- Non-Latin names carry original script *and* transliteration.
- The unrepresentable numbers are present as expressions, not dropped for being
  awkward.
- The JSON parses, validates, and sorts.

## What we are NOT asking for

- No game code. The consumption design — display substitution, crossing
  announcements, achievements — stays with us.
- No decision about which naming tradition the game adopts. Gather everything;
  we choose.
- No judgement calls about "real" names. Record the attestation level and let us
  argue about it.

## Open questions — for the game team, not the researcher

- Do `unit` entries replace the generated name in the display, or sit alongside
  it? A googol replacing *duotrigintillion* is the whole point — but does the
  mantissa then read in googols, and if so what happens at 10¹⁰³? **This is the
  question that decides whether this is a display change or a whole second
  notation system.**
- Short scale versus long scale is a player-facing choice we have never made.
  Notation could become a menu, like Difficulty.
- Landmark crossings want a presentation. The achievement toast in
  [ACHIEVEMENTS.md](ACHIEVEMENTS.md) is the obvious vehicle.
- The Hex skin implies notation and base are already entangled. Worth settling
  before the registry lands.
