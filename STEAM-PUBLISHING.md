# Publishing a Game on Steam — Research Report

**Compiled:** 2026-08-14 · Sources are live Steamworks docs + current industry reporting (linked at bottom).
**Status:** Reference doc. Re-verify dates and dollar figures before acting — Valve changes things quietly.

---

## TL;DR

- **Who you sign up with:** Valve, directly. There is no gatekeeper, no publisher required, no application to "get accepted." The program is called **Steam Direct**.
- **What it costs:** **$100 USD per app.** Refundable-ish — you get it back once that app clears **$1,000 in Adjusted Gross Revenue**.
- **Minimum time from "I paid" to "I can press release":** **30 days** (hard rule), and realistically **6–8 weeks** because the store page has to be publicly live as "Coming Soon" for **2 weeks** and reviews take **3–5 business days each**.
- **What Valve takes:** **30%** of gross, dropping to 25% after $10M lifetime revenue per game, and 20% after $50M. You will not hit those tiers. Assume 30%.
- **The hard part is not publishing.** Publishing is a form and a hundred bucks. The hard part is that Steam changed its store in June 2026 and the visibility bar for new games went through the roof. See [The Part That Actually Matters](#7-the-part-that-actually-matters-visibility).

---

## 1. Accounts and Paperwork

### 1.1 Prerequisites before you can even start

- A **regular Steam account** with **at least one prior purchase on it**. A brand-new account doesn't have the features Steamworks needs unlocked. Use an existing account with buy history.
- Steam Guard / two-factor enabled on that account.
- **Do not** use a throwaway account you might lose. This account becomes the admin on your partner org.

### 1.2 Steamworks partner signup

Go to `partner.steamgames.com` → sign up as a new partner. You will provide:

| Item | Detail |
|---|---|
| **Legal identity** | Legal ID documentation. Name on file must match the bank account holder exactly. |
| **Company info** | Individual / sole proprietor / LLC / corporation. See §1.5. |
| **Banking** | Routing number, account number, bank address, account holder name. |
| **Tax** | Tax interview, 5–10 min. US → W-9. Non-US → W-8BEN. |
| **Digital paperwork** | The **Steam Distribution Agreement (SDA)**. Signed electronically. |

Verification is not instant. Bank/tax/identity checks gate everything downstream — you can't create your first app until they clear. **Start this first, before you need it.**

### 1.3 The $100 Steam Direct fee

- **$100 USD per app**, not per account. Each game, each standalone DLC published as its own app, each separately-listed demo = its own $100.
  - (A demo attached to your main app does **not** need its own fee. A demo published as a standalone store listing does.)
  - **Add-on DLC does not need its own fee either, and that is what ngu's skin packs are.** The word *standalone* above is load-bearing: the $100 buys an app credit, and a new Application is created by redeeming one. A DLC AppID never touches that flow — it is minted from the base game's own *Associated Packages & DLC* page with an **Add New DLC** button and no payment step. See [DLC.md](DLC.md).
- Paid via any Steam-supported payment method in your country — **Steam Wallet funds are excluded.**
- Only a user with **Admin permission** on the partner account can buy app credits.
- The credit attaches to **the individual person who paid**, and **only that person can activate it**. Don't have someone else pay it for you.
- **Non-refundable, but recoupable:** shows up as a line item credit in your payment report once that product hits **$1,000 Adjusted Gross Revenue**.
- VAT/GST applies depending on your country. Invoice issues to the individual who paid, not the company.

### 1.4 Tax specifics

**US (W-9):**
- Individuals and sole proprietors get a **1099** by Jan 31. Corporations do **not** get a 1099 for royalty payments (Valve isn't required to issue one) — you still owe the tax, you just track it yourself.
- No US withholding.

**Non-US (W-8BEN):**
- Default withholding on US-source income is **30%**.
- A tax treaty can drop this to **0–30%**, but claiming treaty benefits **requires a TIN** — either a US EIN/ITIN or a foreign TIN.
- **This is the single most common money mistake.** If you skip the TIN, you eat 30% off the top for no reason. Valve will **not** refund amounts already withheld if you fix it later. Get the TIN before the first payment cycle.
- You receive a **1042-S** by Mar 15.

**Sales tax / VAT:** Valve collects and remits VAT/GST in most countries (baked into the displayed price) and sales tax in some US/Canadian jurisdictions (added at checkout). Not your problem. You're paid on net.

### 1.5 Sole proprietor vs. LLC — the actual decision

Not a legal question I can answer for you, but the practical shape:

- **Sole proprietor / individual** is faster to set up, zero cost, and totally fine for a first game. Your personal name and address are what Valve has on file.
- **LLC** gives liability separation and lets you put a studio name on things instead of your legal name. Costs money and annual filings.
- **You can change it later**, but it's a hassle — it means new banking, new tax forms, and potentially transferring the app.
- **Reality check:** most solo devs ship their first game as an individual. Form an LLC when there's revenue or a collaborator to worry about. Talk to an accountant if the game starts making real money.

---

## 2. Creating the App

Once verified and the fee is paid:

1. Create a new application in Steamworks → get your **AppID**.
2. The **30-day clock starts** at fee payment. You cannot release before it expires, no exceptions, no appeals.
3. You now have two parallel workstreams that both have to finish: **Store Presence** and **Game Build**.

### 2.1 Apps, Depots, Packages — the mental model

- **App** = your game. Has an AppID. The thing with a store page.
- **Depot** = a bucket of content files. You typically have one per platform (Windows / macOS / Linux) or per language. Each has its own DepotID.
- **Package** = what a purchase actually grants. Bundles depots and gives ownership.
- **Branch** = a channel a build can be assigned to. `default` is what customers get. You can have public and private beta branches for testing.

For a simple single-platform indie game: one app, one depot, one package, one branch. Don't overthink it.

---

## 3. Store Page Assets — Exact Specs

Everything in "Your Store Presence" is **required** before you can post a Coming Soon page. Get an artist on this early; it's the most commonly underestimated task.

### 3.1 Capsule images (all required)

| Asset | Dimensions | Where it shows |
|---|---|---|
| **Header capsule** | **920 × 430** | Top of your store page, recommended sections, Big Picture |
| **Small capsule** | **462 × 174** | Search results, top sellers, new releases lists |
| **Main capsule** | **1232 × 706** | Store home page main carousel |
| **Vertical capsule** | **748 × 896** | Seasonal sales, sale pages |
| **Page background** | **1438 × 810** | Optional — auto-generated from your last screenshot if omitted |

**Capsule rules that get pages rejected:**
- Logo/title must be **legible against the background**. The small capsule auto-downscales to 184×69 and 120×45 — if your title is unreadable at 120px wide, it fails.
- Your logo should **nearly fill** the small capsule.
- **No quotes, no review scores, no marketing text** beyond the title. "9/10 — IGN" on a capsule = rejection.

### 3.2 Screenshots

- **Minimum 5.** Minimum **1920×1080**, 16:9.
- **Gameplay only.** No concept art, no cinematics, no key art, no marketing copy overlays, no award laurels. This is enforced.
- Mark **at least 4** as "suitable for all ages" or you won't appear in front-page features.

### 3.3 Trailer — required

- **At least one trailer is mandatory** before release.
- Formats: **.mov, .wmv, .mp4**. Prefer **H.264 video + AAC audio**.
- Max resolution **1920×1080**. 30/29.97 or 60/59.94 fps. 16:9 preferred (4:3 accepted).
- Bitrate **5,000+ Kbps** — Valve's own recommended encode is H.264 @ 20 Mbps with AAC stereo @ 192 Kbps. Adobe Media Encoder presets are downloadable from the docs.
- Audio: 44kHz or 48kHz, gets downmixed to stereo on transcode.
- **Lead with gameplay**, first-person player perspective, HUD visible. Categorize trailers (Gameplay / Cinematic / Teaser / Dev Diary).

### 3.4 Written content

- Full description, short description, "About This Game."
- **No external links** in the description. This gets flagged.
- Only describe **features that exist at launch.** Roadmap items must be removed or explicitly labeled as future. Valve compares your description against the actual build.
- System requirements, supported languages, genre/tags, categories.

---

## 4. The Build Side

### 4.1 Uploading with SteamPipe

Two options, both from the Steamworks SDK:

**SteamCmd (command line, the real one):**
```bash
steamcmd.exe +login <account> <password> +run_app_build <path_to_app_build_script> +quit
```

**SteamPipe GUI** — Windows GUI tool in the SDK's `tools` folder. Fine if you hate VDF, but you'll outgrow it.

### 4.2 VDF config files

Two scripts, Valve's VDF format:

**App build script** — `AppID`, `ContentRoot` (where your files are), `BuildOutput` (logs/cache), and a `Depots` block referencing depot scripts.

**Depot build script** — `FileMapping` (local → depot path, wildcards supported), `FileExclusion`, `FileProperties` (mark files `userconfig` so patches don't clobber player settings — **do this for save/config files or you will nuke people's saves on update**).

### 4.3 What happens on upload

Files get chunked (~1MB), compressed, encrypted, and only **new/changed chunks** upload. You get a **BuildID**. Then you go to the builds page and assign that BuildID to a branch. Nothing is live until you assign it.

### 4.4 Build requirements Valve checks

- Launches successfully **on every OS you listed**. If you check the macOS box, it must run on macOS.
- **Every store page feature must be present in the build.** Achievements checked but not implemented = rejection. Leave boxes unchecked until the feature actually ships.
- **All in-game transactions must use Steam Wallet.** No linking out to your own store, no external payment. This is a hard rule and a ban-level violation if you try to route around it.

---

## 5. Content Survey (mandatory)

Required before you can submit for review. Three sections:

1. **General content** — generates the regional age-rating badges shown on your store page.
2. **Mature content** — you must disclose **all adult content present in the build, even if it's unreachable or cut**. If it's in the files, declare it.
3. **Generative AI** — covers both *pre-generated* AI content (made during dev) and *live-generated* AI content (created at runtime). For live-gen you must describe the **guardrails** preventing illegal content generation.

**This is binding.** Valve compares your answers against the actual game. Once approved you **cannot edit it without contacting Steam Support.** Answer honestly the first time.

Consequences: affects age gates, content filters, and **country availability**. Germany and Indonesia have mandatory rating requirements with their own doc pages.

---

## 6. Reviews and the Timing Gates

### 6.1 Two separate checklists, two separate reviews

**Store Presence Checklist** → "Mark as ready for review" → **3–5 business days**.
Valve recommends submitting **at least 7 business days** before you want the page live, to absorb a round of revisions.

**Game Build Checklist** → reviewed after store presence.
Upload a "mostly final" build to the default branch. It doesn't have to be shipping-final — you can keep updating during review.

**Store presence must be submitted before the build gets reviewed.** They're sequential.

### 6.2 The two hard timing gates

```
[Pay $100] ──────── 30 days minimum ──────────────────► [Can release]
                          ▲
[Coming Soon page live] ── 2 weeks minimum ────────────┘
```

Both must be satisfied. Whichever finishes later is your real earliest release date.

### 6.3 The release button

Green **"Release App"** button on the product landing page. It shows a summary of what's about to happen (publish store package, apply launch discount, set playable, stamp release time as NOW), then you confirm with **"Release Now."**

You need **both** "Publish app changes to Steam" **and** "Manage pricing and discounts" permissions. Check this before launch day — a solo dev with the admin account is fine, a team member might not be.

### 6.4 After approval

**Updates require no further review.** Once you're through, you ship patches freely. This is the good part.

### 6.5 Common rejection reasons

- Capsule text illegible at small size, or contains review quotes/scores
- Screenshots that aren't gameplay
- Store page describes features not in the build
- External links in the description
- Build doesn't launch on a listed OS
- In-game purchases not routed through Steam Wallet
- Content survey answers don't match the build

---

## 7. Money

### 7.1 Revenue share

| Lifetime revenue (per game) | Your cut | Valve |
|---|---|---|
| First $10,000,000 | 70% | 30% |
| $10M – $50M | 75% | 25% |
| Above $50M | 80% | 20% |

Tiers are **per game**, not per catalog, and unchanged since October 2018. Plan on 30%.

### 7.2 Payment mechanics

- **Paid 30 days after the sale month**, usually end of month. February sales → paid end of March.
- **$100 minimum threshold.** Under that, it rolls forward.
- **EFT only** — ACH for US banks, USD SWIFT wire for international. SWIFT fees are yours.
- Near-real-time **Sales & Activations** dashboard, plus a detailed monthly report showing refunds, chargebacks, and tax deductions.

### 7.3 Refunds

Steam's policy: **under 2 hours playtime AND within 14 days of purchase = auto-approved.** You have no say and no appeal.

- Refunds are processed **before** the revenue split — you don't pay 30% on a refunded copy. The revenue just never lands.
- Realistic refund rate: a 2024 GameDiscoverCo survey of ~150 devs found a **median of 9.5%, average 10.8%**. Budget for ~10%.
- **A game under 2 hours long has a structural problem.** Short games get refunded after being completed. If your game is 90 minutes, price it accordingly and expect it.

### 7.4 What you actually take home

For a $20 game, per copy sold, US developer:

```
$20.00  list price
-$6.00  Valve 30%
-$2.00  ~10% refund allowance (amortized)
─────
~$12.00 gross to you, before income tax
```

Non-US without a TIN filed: knock another 30% off that. Get the TIN.

---

## 8. The Part That Actually Matters: Visibility

Everything above is administrative. This section is the one that determines whether the game makes money.

### 8.1 The June 2026 store overhaul — read this

Valve shipped its biggest Store Home redesign in years to all users on **June 4, 2026**. What changed:

- Hover-triggered micro-trailers on capsules
- **A personalized release calendar** built from play history, wishlists, and genre affinity
- Permanent wishlist-sale and discounted-DLC homepage sections
- Rebuilt Discovery Queue with overlay browsing
- Higher-res artwork, wider layout, better gamepad nav

**The consequence for new games:** the effective wishlist count needed to hit the **Popular Upcoming** section reportedly jumped from **~7,000 to somewhere in the 80,000–100,000 range**.

> ⚠️ **Caveat:** those numbers are third-party analysis (GameDiscoverCo-adjacent trade press and store analytics tools), **not a Valve-stated figure.** Treat the direction as real and the exact number as an estimate. Verify against current trade reporting before building a plan around it.

**Net effect:** Popular Upcoming is effectively dead as a discovery path for a first-time solo indie. Stop optimizing for it.

### 8.2 What replaced it

The **Personal Calendar** is now the meaningful surface, and it's arguably better for small games:

- Recommends a title for **up to two months before release** (vs. Popular Upcoming's day or two)
- **Keeps promoting after launch**
- Targets players who already play your genre — much higher intent, much higher click-through

This rewards **early store page + genre-accurate tags + sustained wishlist accumulation over months** rather than a spike right before launch. Old advice about "hoard wishlists for a launch-day spike" is now partially obsolete.

### 8.3 Wishlist benchmarks (rough, treat as directional)

| Wishlists at launch | Realistic outcome |
|---|---|
| < 1,000 | Effectively invisible. Launch is a non-event. |
| 2,000 – 7,000 | Modest launch. Some organic tail. |
| 25,000 – 50,000 | Real shot at front-page featuring and the Featured carousel. |
| 80,000+ | Popular Upcoming territory under the new bar. |

### 8.4 Practical implications

1. **Put the Coming Soon page up early.** Valve's own docs say there's no meaningful downside. Months early is fine. The Personal Calendar needs time to work.
2. **Tags are load-bearing now.** Genre-affinity targeting means wrong tags = wrong audience = no recommendations. Spend real time on tags.
3. **Steam Next Fest is your one shot.** See below.
4. **Steam Deck compatibility is free marketing** — Verified badge and Deck-specific landing pages. See §9.

---

## 9. Steam Next Fest

A week-long festival where playable demos get their own storefront. Three per year: **February, June, October.**

**The rule that matters: a game may participate in exactly ONE Next Fest, ever.** No second bites, no "different edition," no re-submitting a re-titled version. Pick your fest deliberately — it's a one-time resource, and the consensus is to spend it when you're **2–5 months from launch**, not the week before.

**Eligibility:**
- Never participated before
- Partner account in good standing
- Base game store page **published and public**
- **Playable public demo** live by fest start
- **Cannot release the game before the fest ends**
- Not a prologue or short-form version of an existing Steam game

**October 2026 edition (dates confirmed from Steamworks docs):**

| Date | Milestone |
|---|---|
| **Aug 31, 2026** (11:59pm PDT) | Registration deadline |
| **Sep 21, 2026** | Last day to submit demo for Press Preview inclusion |
| **Oct 5, 2026** | Deadline for all required items submitted for review |
| **Oct 8, 2026** (10am PDT) | Press preview begins |
| **Oct 19, 2026** (10am PDT) | Festival opens — demo must be live or opted out |
| **Oct 26, 2026** (10am PDT) | Festival ends, wrap-up featuring top-played demos |

**February 2027 edition:** Feb 22, 2027 (10am PST) → Mar 1, 2027 (10am PST). Registration deadline not published as of this writing; the pattern is ~7–8 weeks prior, so expect **late Dec 2026 / early Jan 2027**. Confirm on the official page.

**June 2027 edition:** dates listed in Steamworks docs, not yet detailed here.

> **For this project:** October 2026 registration closes Aug 31 — 17 days out — and requires a public store page and a playable demo by Oct 5. That is not happening for a game that hasn't been built. **February 2027 or June 2027 is the realistic target.** Don't burn the one-shot on a demo that isn't ready.

---

## 10. Steam Deck / Steam Machine Compatibility

Four badges: **Verified**, **Playable**, **Unsupported**, **Unknown**.

**This review is NOT optional.** Games enter the queue automatically based on popularity or Valve priority, and **results auto-publish after one week** unless you submit an updated build first. You can also request a review manually.

Criteria for **Verified**:
- **Input:** full controller support, correct button glyphs, controller-friendly text input (via Steam API or built-in)
- **Performance:** default settings hit **30fps at 800p** (Deck) or **1080p** (Steam Machine)
- **Seamlessness:** no compatibility warning dialogs; any launcher must be fully controller-navigable
- **Proton:** Windows builds run through the Proton compat layer
- **Display (Deck only):** supported resolutions, **minimum 9-pixel font height at 1280×800**

Ratings don't block availability — an Unsupported game still sells. But Verified gets you onto Deck landing pages and in front of a large, buying audience. **If your game is controller-friendly, chase Verified. It's the cheapest marketing available.**

---

## 11. Pricing

- Set a **base USD price**. Steam suggests regional prices via three methods: exchange-rate conversion, purchasing-power conversion, or multi-variable (purchasing power + comparable entertainment cost + exchange rate). Accept the suggestions or override per-region.
- **37 currencies across 4 region groups. Any currency missing a price makes your game unpurchasable in that market.** Fill them all in.
- **Minimum base price:** the multi-variable equivalent of $0.99 USD. Lowest possible transaction price is ~$0.49.
- **Price changes must wait 30 days after release.** Raising the price triggers a 30-day cooldown before you can discount.
- **You cannot discount within 30 days of release**, or within 30 days after a launch discount ends. A **launch discount** is set up in advance and applied automatically at release — that's your one early discount lever.

---

## 12. Realistic Timeline (working backwards from launch day)

| When | What |
|---|---|
| **T-minus 6+ months** | Steamworks account created, bank/tax/ID verified, SDA signed. Do this now — verification is slow and blocks everything. |
| **T-6 to T-4 months** | Pay the $100 (starts the 30-day clock). Create the app. Build capsule art + trailer + 5 gameplay screenshots. |
| **T-4 months** | Submit store presence for review. Get the **Coming Soon page live** and start accumulating wishlists. Earlier is strictly better under the new Personal Calendar. |
| **T-3 months** | Steam Next Fest with a playable demo — if the demo is genuinely good. One shot only. |
| **T-4 weeks** | Upload a near-final build via SteamPipe. Complete the content survey. Set regional prices in all 37 currencies. |
| **T-2 weeks** | Submit build for review (3–5 business days; allow 7). Confirm Coming Soon has been live ≥2 weeks and ≥30 days have passed since the fee. |
| **T-1 week** | Launch discount configured. Permissions verified on the release account. Press/streamer keys out. |
| **Launch day** | Press "Release App." Steam auto-emails everyone who wishlisted. |
| **T+30 days** | First payment lands (if you cleared $100). |

**Absolute floor from a standing start: ~6 weeks.** Anything faster is impossible by policy, not by effort.

---

## 13. Gotchas Worth Repeating

1. **Start the account/tax/banking verification immediately.** It's free, it's slow, and it blocks everything. There's no reason to wait for the game to be done.
2. **Non-US: get a TIN before your first payment.** 30% withholding is not recoverable retroactively from Valve.
3. **The 30-day fee clock and the 2-week Coming Soon clock are independent.** Paying early costs nothing and starts one of them.
4. **Only the person who paid the $100 can activate it.** Pay it from the account that will actually manage the app.
5. **Next Fest is once per game, forever.** Don't waste it on a bad demo or one that's too far from launch.
6. **Mark save/config files as `userconfig` in the depot script** or your first patch wipes player saves.
7. **Don't check store page feature boxes for things that aren't in the build.** It's the most common review failure.
8. **The content survey is not editable after approval** without a support ticket.
9. **Sub-2-hour games get refunded after completion.** Length and price have to be honest with each other.
10. **Tags are now load-bearing** for the Personal Calendar's genre targeting. This is not a place to be cute.

---

## Sources

**Official Steamworks documentation:**
- [Steam Direct](https://partner.steamgames.com/steamdirect)
- [Getting Started](https://partner.steamgames.com/doc/gettingstarted)
- [Steam Direct Fee](https://partner.steamgames.com/doc/gettingstarted/appfee)
- [Content Survey](https://partner.steamgames.com/doc/gettingstarted/contentsurvey)
- [Store Graphical Assets](https://partner.steamgames.com/doc/store/assets/standard)
- [Trailers](https://partner.steamgames.com/doc/store/trailer)
- [Coming Soon Pages](https://partner.steamgames.com/doc/store/coming_soon)
- [Release Process](https://partner.steamgames.com/doc/store/releasing)
- [Review Process](https://partner.steamgames.com/doc/store/review_process)
- [Pricing](https://partner.steamgames.com/doc/store/pricing)
- [SteamPipe / Uploading to Steam](https://partner.steamgames.com/doc/sdk/uploading)
- [Reporting and Payments](https://partner.steamgames.com/doc/finance/payments_salesreporting)
- [Taxes FAQ](https://partner.steamgames.com/doc/finance/taxfaq)
- [Steam Deck & Steam Machine Compatibility Review](https://partner.steamgames.com/doc/steamhardware/compat)
- [Steam Next Fest](https://partner.steamgames.com/doc/marketing/upcoming_events/nextfest)
- [Steam Next Fest: October 2026](https://partner.steamgames.com/doc/marketing/upcoming_events/nextfest/2026october)
- [Steam Next Fest: February 2027](https://partner.steamgames.com/doc/marketing/upcoming_events/nextfest/feb_2027)
- [New Revenue Share Tiers — Steamworks announcement, Nov 2018](https://steamcommunity.com/groups/steamworks/announcements/detail/1697191267930157838)

**Third-party analysis (treat wishlist numbers as estimates, not Valve figures):**
- [Steam Store Redesign 2026: Indie Wishlist Bar Hits 80K — Tech Insider](https://tech-insider.org/steam-store-redesign-2026/)
- [Steam's new 100,000 wishlist rule — PC Guide](https://www.pcguide.com/news/steams-new-100000-wishlist-rule-means-many-indie-devs-will-have-to-rely-on-a-different-feature-to-be-discovered/)
- [Changes to the Steam Shop Algorithm: The Rise of the Personal Calendar — Inven Global](https://www.invenglobal.com/articles/23483/changes-to-the-steam-shop-algorithm-the-rise-of-the-personal-calendar)
- [How Many Wishlists Before Launch? Steam Benchmarks 2026 — Steam Page Analyzer](https://www.steampageanalyzer.com/blog/how-many-wishlists-before-launch)
- [Steam Revenue Share Explained — Fungies.io](https://fungies.io/steam-revenue-share-explained/)
- [Everything you need to know about Steam refunds — PC Gamer](https://www.pcgamer.com/steam-refunds/)
- [Steam Next Fest guide — GamesRadar+](https://www.gamesradar.com/games/steam-next-fest-guide/)
