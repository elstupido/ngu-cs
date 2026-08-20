# Named Numbers — research report

The written report for [NAMED-NUMBERS.md](../NAMED-NUMBERS.md), deliverables 3
and 4. The registry itself is [named-numbers.json](named-numbers.json) (869
entries), validating against [named-numbers.schema.json](named-numbers.schema.json)
via [validate.py](validate.py). Raw research output, verification findings,
researcher notes, and the merge/apply scripts that produced the registry are
kept under [provenance/](provenance/).

---

## 1. What was gathered

869 entries. 700 are `unit` (countable magnitudes that could replace a
generated name), 136 are `landmark` (crossing events), 33 are `indefinite`
(zillion and its relatives, included because they are funny). By attestation:
408 standard, 227 historical, 117 informal, 89 contested, 28 regional. Every
entry has a source. Values span 10⁻¹²⁸ (the Korean extended fractional unit
*jeong*) to 10^(7×2¹²²) — the Avatamsaka Sutra's 不可說不可說轉, whose exponent
is a 38-digit integer — with the mathematics and googology families past any
exponent at all. 706 entries carry an integer exponent, 262 carry an
expression (Graham's number, TREE(3), the tetration towers), and 16 are
natively non-decimal: the IEC binary prefixes and JEDEC customary readings in
base 2, the Nahuatl vigesimal roots in base 20.

Method, in two stages. First, thirteen web-research agents each took one
family from the brief's scope list and ran up to three passes, the later
passes hunting gaps the earlier ones flagged; their 724 raw entries went
through a deterministic merge and dedup to a 716-entry draft. Second, an audit
pass went over that draft: a conflict auditor (98 issues — mostly conflict
rings missing members), a duplicate auditor (64 survivors of the merge, where
two research rounds had recorded the same word under different system labels),
eight batch verifiers re-checking values and sources against fetched pages,
and a completeness critic reading the draft against the brief family by
family. The 330 findings were applied mechanically: 64 duplicates removed, 198
field fixes, and 217 new entries plugging the critic's holes — which is how
716 became 869. One finding was left unapplied (§6).

## 2. Coverage table

Brief scope families against final entry counts. The `system` field is finer
than the brief's checklist (181 distinct system strings — Chinese alone
needs four), so this table groups them back to the checklist.

| Brief family | Entries | Notes |
|---|---:|---|
| Short scale | 33 | Full dictionary ladder million–vigintillion, decade and century rungs to nongentillion, centillion, millinillion |
| Long scale | 87 | -illion/-illiard alternation plus per-language ladders: French, German, Spanish, Dutch, Italian, Portuguese, Polish, Scandinavian, Finnish, Czech, Hungarian; pre-1974 British usage as its own system |
| Chuquet (1484) / Peletier | 11 | Chuquet's original spellings through nonyllion; no tenth term exists in his text, so none was invented |
| Conway–Wechsler proper | 19 | Named waypoints plus the system meta-entry; the infinite tail stays with the generator, which is the point |
| Indefinite / hyperbolic | 21 | zillion through bajillion, umpteen, umpty, eleventy, sagan; plus non-English cousins (milliasse, ørten, tropecientos, csillió…) |
| Googol family | 12 | googol, googolplex, the -plex ladder to googolquadriplex, gargoogol/gargoogolplex, fz- and fuga- variants |
| SI / metric prefixes | 30 | All 24 official including 2022 ronna/quetta and the sub-1 half; proposed hella/bronto/geop; the deprecated French myria |
| IEC binary + JEDEC | 13 | kibi–yobi, proposed robi/quebi, and the JEDEC kilo/mega/giga conflict entries |
| Indian / South Asian | 280 | Largest family: modern lakh–mahashankh, Vedic ladders, Āryabhaṭa/Śrīdhara/Mahāvīra scales, the full Lalitavistara ladder, Jain classifications and cosmological measures, Hindu cosmological time units |
| East Asian | 163 | All four Chinese scaling systems per character, Japanese/Korean/Vietnamese ladders, Buddhist-derived extensions in both reading traditions, and the fractional (sub-1) unit ladders nobody asked for |
| Ancient Mediterranean | 13 | Myriad, myriad-myriad, Archimedes' octad machinery with both terminal numbers, Apollonius' tetrads via Pappus, and Rome's near-absence (3 entries — the absence is the finding) |
| Knuth -yllion | 21 | myriad through decyllion plus the mechanical continuation to vigintyllion |
| Mathematics | 30 | Both Skewes, Graham, Moser/mega/megiston, TREE, SCG/SSCG, Rayo, Loader, BB(1)–BB(6), Ackermann values, Friedman's n() |
| Science | 13 | Avogadro, Eddington, Shannon, atoms-in-universe, Poincaré recurrence, plus Bremermann, Bekenstein, Tromp's Go count, the vacuum catastrophe |
| Googology community | 74 | Bowers' BEAF tail through the -plex companions, Saibian's Hyper-E/Cascading-E series, Fish 1–7, BIG FOOT, Oblivion tier, Large Number Garden Number |
| Other traditions | 49 | Hebrew (5), Arabic (4), Persian (3) as briefed; plus Sumerian/Akkadian/Berossus (9), Egyptian hieroglyphic (6), Maya Long Count (8), Ethiopic (4), Turkish (4), Mongolian (3), Nahuatl (3) |
| **Total** | **869** | |

No family landed at zero. The visible thinness is deliberate in two places
(Roman vocabulary, because it barely existed; the Conway–Wechsler tail,
because the game generates it) and genuine in one (Saibian — see §6).

## 3. Conflicts discovered

203 entries carry conflict links, forming 72 same-name-different-value
clusters. The registry records them; it resolves none.

**billion** is the flagship, as the brief predicted: 10⁹ (short scale, what
the game ships) against 10¹² (long scale — living usage in most of
continental Europe, and British English before 1974, both recorded as
separate systems). *trillion* and *quadrillion* repeat the pattern one and
two rungs up, and Chuquet's own *byllion*/*tryllion* spellings sit beside
them at yet other historical values. Knuth's -yllion names then collide with
all of it — his byllion is 10¹⁶, his tryllion 10³².

**The Chinese scale characters are the worst offenders by volume.** The same
twelve characters (萬億兆京垓秭穰溝澗正載極) carry four attested value
systems — 下數 xiashu (×10 steps), 中數 wanjin (×10⁴, the modern standard),
中數 wanwanjin (×10⁸), and 上數 shangshu (repeated squaring, where 載 reaches
10⁴⁰⁹⁶). Every character is a five-way cluster: 兆 zhào is 10⁶, 10¹², 10¹⁶,
or 10³² depending on system, with the 10¹² reading being what Taiwan uses for
"tera" today. Ten of the twelve largest clusters in the registry are these
character families; the biggest single cluster (8 entries) is asamkhyeya/asogi,
where three Avatamsaka translation traditions and two Sino-Japanese reading
traditions all disagree.

**Others of note:** the Sanskrit ladder names reused at different values by
different texts — ayuta is 10⁴ (Yajurveda), 10⁹ (Lalitavistara), or 10¹⁰
(Avatamsaka); arbuda and samudra each carry three values; śaṅkha two.
Japanese jo (10²⁸) against Korean jo (10¹²), same romanization. The Japanese
large/fractional pun pairs (jo 10²⁸ vs jō 10⁻²³, kei 10¹⁶ vs kyo 10⁻²⁰).
JEDEC kilo (1024) against SI kilo (1000). Sumerian šar sat in this section
too until verification moved it to §4.

## 4. Disputed / corrected values

What the verifiers caught and fixed (198 field fixes; the full log is
[provenance/apply-log.md](provenance/apply-log.md)):

- **shar-sumerian: 10³ → 3600.** The headline catch. šar is 60², and the
  recorded 1000 contradicted every source on Sumerian sexagesimal counting.
  The correction cascaded: soss (10→60), ner (10→600), ĝeš (10→60), ĝešu
  (100→600), šaru (10⁴→36,000), plus wrong cuneiform glyphs on two entries.
- **Maya kinchiltun and alautun were ×1000 too large** — a day-count slip
  that made alautun 63 billion years instead of 63 million.
- **ribbotayim (Hebrew): 10⁸ → 20,000.** It is the dual of ribbo, and it does
  not occur in Daniel 7:10 as cited; the source moved to Psalm 68:17.
- **Busy Beaver labeling:** BB(2)–BB(5) values (6, 21, 107, 47,176,870) are
  the max-steps function S(n), not the max-1s sigma the system field claimed
  — labels corrected rather than values swapped. The BB(6) lower bound was
  stored as "10↑15" (a trivially weak 10¹⁵); corrected to the 2025 bound.
- **Misattributions:** abja/nikharva/mahāpadma were credited to Āryabhaṭa,
  whose 499 CE list actually ends at vṛnda 10⁹ — moved to the later
  Śrīdhara/Līlāvatī family. śaṅkha-at-10¹³ is properly śaṅku. The Egyptian
  1000-glyph reads *kha*, not *seshen*. Mongolian million is *saya*, not
  "sayan". Spanish 10¹⁵ is *billardo*, not "billiardo".
- **gargoogolplex** was filed as an alias of googolplexian; it is
  googolplex² = 10^(2×10¹⁰⁰), a different number — split out.
- **Two dead sources** (millinillion, the Conway–Wechsler meta-entry) pointed
  at a content-farm squatting a hijacked Nigerian .gov.ng domain; replaced.

What stayed contested, on purpose: vrinda's derivation (10²² stated vs 10²⁴
implied by its own multiplier); uttaraparamanurajahpravesa (10⁴²¹ vs ~10⁴⁰⁴
across sources); asamkhyeya's three translation-dependent readings, one of
which Wikipedia itself flags as possibly erroneous; the Jain palyopama and
sagaropama, defined by parable and citable only as lower bounds; shirsaprahelika
(10⁶⁰ abstract vs ~10²⁰⁸ by formula — both recorded); atoms in the observable
universe (10⁷⁸–10⁸²); the holographic bound (10¹²⁰–10¹²²); BB(6), whose true
value is unknown; robi/quebi, which IEC has not actually ratified; and the
Korean extended fractional units, which diverge from Chinese/Japanese by up
to 10⁸⁴ for the same characters.

## 5. Things the brief did not anticipate

- **Sub-1 has its own vocabulary.** Chinese, Japanese, and Korean run
  fractional unit ladders (分 down through Buddhist-derived terms at 10⁻²⁴,
  extended in Korean to 10⁻¹²⁸) that mirror the large-number side, complete
  with their own wanjin-style system split. 79 negative-exponent entries the
  brief never asked for. The game only climbs, but the Hex skin precedent
  says record the base; same logic, record the direction.
- **The Avatamsaka Sutra is its own numbering system**, separate from the
  familiar five Buddhist terms: a pure doubling-squaring ladder of ~123 named
  rungs from 洛叉 (10⁵) to 不可說不可說轉 (10^(7×2¹²²)), the largest concrete
  numeral in scripture. The gap pass captured the full Śikṣānanda ladder —
  112 entries, the single largest system in the registry.
- **Nahuatl counts in base 20.** cempōhualli (20), tzontli (400), xiquipilli
  (8000) — a genuinely non-decimal named-number tradition, stored with
  base-20 values like the IEC entries store base 2.
- **JEDEC vs IEC is a standards fight, not a curiosity** — kilo meaning 1024
  is codified industry usage colliding with SI's 1000, directly relevant to a
  game with a base-16 skin.
- **Sumerian/Akkadian sexagesimal words** (ĝeš, šar, šaru, šar-gal) and
  Berossus' Hellenized soss/ner/sar triad — an entire tradition under the
  brief's "any others encountered" catch-all, and the one that produced the
  worst value errors in the draft (§4).
- **Some "ancient" names are modern.** Maya piktun/kalabtun/kinchiltun/alautun
  are Mayanist coinages, not attested Classic-period words; the eras now say
  so. Likewise Vietnamese kinh/cai rest on thin sourcing and are flagged.
- **Mongolian's large numbers are military.** myangan/tümen/saya trace to
  Genghis Khan's decimal army-household units.
- **Genuinely named numbers barely exist above 10³ in some major languages.**
  Classical Arabic, Persian, and Turkish all top out at their word for 1000
  and borrow French/Italian loans above it. Rome likewise. The absences are
  recorded as findings, not padded over.

## 6. Known limitations

- **One audit finding was not applied:** sagaropama.value. The verifier
  argued (confidence: unsure) that the stored exponent 210 presents a derived
  estimate as the denotation — canonically sāgaropama is 10¹⁵ palyopama, and
  palyopama itself has no exact value. The entry ships with the exponent and
  a `contested` flag; a consumer treating it as exact has been warned by the
  notes, not by the value shape. Reasonable to revisit.
- **Googology attestation is soft by nature.** Bird's own exposition concedes
  Bowers' rules above tetrational arrays were never rigorously defined;
  Guapamonga, the Oblivion tier, and BIG FOOT (whose oodle-theory foundation
  broke) are recorded as named but ill-defined. The family's entries lean
  heavily on the two googology wikis, whose pages intermittently returned
  402/403 during research — some values rest on mirrors and secondary
  write-ups rather than the primary wiki page.
- **Saibian remains the thin spot.** The critic called it the biggest gap —
  4 entries against a coinage corpus in the thousands — and the gap pass
  added his small-number series and more of the Hyper-E/Cascading-E ladder,
  but the full "regiment" tails (grand godgahlah, godgahlahgong, tethrathoth
  and beyond) are deliberately sampled, not enumerated. Same for Bowers'
  deepest BEAF tail (bongulus/bungulus siblings, the golapulus relatives).
- **Long scale is exhausted-in-practice, not in-theory** — the
  -illion/-illiard formula generates without limit; the registry stops where
  dictionary attestation does (centilliard, via German Zentilliarde).
- **Primary sources were not always reachable.** Chuquet's Triparty, the
  critical edition of Mahāvīra (whose 23rd place is flagged reconstructed),
  and Duden/TLFi-grade lexicography for the per-language long-scale entries
  are cited through secondary compilations; the attestation fields say so
  rather than overclaim.
- **The eras a research agent hedged with "as above" and similar dangling
  references were repaired during audit**, but the Lalitavistara ladder's
  Devanagari is absent for the rarer compound names — no consulted source
  gives it, and none was guessed. `script` is null there by policy.
