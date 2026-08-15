# Steam Achievements Integration — Research Report

**Compiled:** 2026-08-14 · Sources: live Steamworks docs + wrapper docs (linked at bottom).
**Context:** Written with `ngu` in mind — an incremental/"number go up" game. §6 is the part that matters most for that genre; the generic advice in §1–5 will actively bite you if you follow it naively.

---

## TL;DR

- Achievements are **free**, need **no extra fee**, and Valve's own doc claims "10 minutes and under 10 lines of code." That's true for the trivial case and a lie for an incremental game.
- Two concepts: **Stats** (numeric, persistent, per-user) and **Achievements** (boolean, per-user). Achievements can **auto-unlock off a stat** — use this, it's less code and gives you free progress bars.
- Everything is defined **in the Steamworks App Admin backend**, not in code. Code only references the API name string. **You must click Publish** or nothing works.
- **Three things will hurt you on an incremental game:** the `StoreStats()` rate limit (minutes, not seconds), stats being **int32 / 32-bit float** (you'll blow past int32 in the first session), and the **100-achievement soft cap** on new apps.

---

## 1. The Mental Model

| | **Stat** | **Achievement** |
|---|---|---|
| Type | `INT` (int32), `FLOAT` (32-bit), `AVGRATE` | Boolean (locked/unlocked) |
| Purpose | Track a number over time | Reward a milestone |
| Per-user | Yes, roams with the Steam account | Yes, shows on Community profile |
| Set from | Client or game server | Client or game server (`Set By` field) |
| Can drive | Achievement auto-unlock + progress bar | — |

**The key relationship:** an achievement can name a **Progress Stat** and an unlock threshold. When that stat crosses the threshold, **Steam unlocks the achievement automatically** and shows a progress bar on the Community page. You never write `SetAchievement()` for those.

For an incremental game this is the dominant pattern. Most of your achievements are "reach N of X," which is exactly a stat threshold.

---

## 2. Backend Configuration (App Admin)

App Admin → **Stats & Achievements**. Nothing exists until it's defined here.

### 2.1 Achievement fields

| Field | Notes |
|---|---|
| **API Name** | The string you use in code, e.g. `ACH_PRESTIGE_10`. **Immutable in practice** — pick a naming scheme now and stick to it. |
| **Display Name** | Shown in the unlock toast and on Community. Localizable. |
| **Description** | Community-facing. Localizable. |
| **Set By** | `Client` (default), `Game Server`, or `Official Game Server`. Client is right for a single-player idle game. |
| **Hidden?** | Hidden achievements show as "???" on profiles until earned. |
| **Progress Stat** | Optional. Links a stat + threshold for auto-unlock and progress bar. |
| **Achieved Icon** | Shown once unlocked. |
| **Unachieved Icon** | Shown while locked. |

### 2.2 Icons

- Valve **recommends 256×256** source images; they get downscaled (the classic display size is 64×64). Steamworks doesn't hard-enforce dimensions, but 256×256 PNG is the safe answer.
- **Both** achieved and unachieved icons are required per achievement.
- Must be **all-ages appropriate** — these show on public profiles and are reviewed.
- Practical note: 100 achievements × 2 icons = **200 images**. This is the single most underestimated cost of adding achievements. Design a template/desaturation pipeline (unachieved = greyscale + dimmed version of achieved) and generate them programmatically.

### 2.3 Stat fields

- **Name** (API name), **Display Name**, **Type** (`INT` / `FLOAT` / `AVGRATE`).
- **Default value**, **Min/Max** clamps, **Max Change** (rejects implausible jumps — anti-cheat), **Increment Only** (rejects decreases).
- ⚠️ **Set Max Change carefully on an incremental game.** Idle games make enormous legitimate jumps (offline progress, prestige multipliers). A tight Max Change will silently reject real progress. Either leave it generous or off.

### 2.4 The Publish step — read this or lose an hour

New/edited stats and achievements sit in a **draft state**. There's a red banner at the top of the Steamworks dashboard when you have pending changes. **Click it and publish.** Until you do:

- `SetAchievement()` returns `false`
- `SetStat()` returns `false`
- Nothing appears in-game and you'll swear the SDK is broken

This is the #1 "why isn't it working" cause.

### 2.5 Limits

- **Default cap: 100 achievements** for a new app. More unlock once the app crosses the threshold for **Profile Features** (Valve's "confidence metric," introduced in 2018 to kill achievement-spam games — same gate as trading cards).
- Reported hard cap is **5,000** achievements (third-party reporting, not in the docs I could reach — treat as trivia).
- **No documented limit on stats.**

> **For an incremental:** the genre convention is hundreds of achievements. **You get 100 at launch.** Design the first 100 to be the good ones and hold the long tail for a post-launch update once Profile Features unlock.

---

## 3. The Code — Canonical (C++ / Steamworks SDK)

### 3.1 Startup

```cpp
// Before anything else. Relaunches through Steam if the exe was run directly.
if (SteamAPI_RestartAppIfNecessary(YOUR_APPID)) {
    return 1;  // exit immediately; Steam relaunches us
}

if (!SteamAPI_Init()) {
    // Steam not running, missing steam_appid.txt, wrong OS user, or app not configured
    return 1;
}
```

- **`RequestCurrentStats()` is deprecated.** Modern SDK syncs stats at client boot. Old tutorials all call it; you don't need to.
- During development you need a **`steam_appid.txt`** next to your executable containing just the AppID. **Do not ship it.**

### 3.2 The loop

```cpp
SteamAPI_RunCallbacks();   // once per frame, minimum once per second
```

Miss this and your callbacks never fire and the overlay toast never appears.

### 3.3 Setting things

```cpp
// Achievement — in-memory only, cheap, safe to call repeatedly
SteamUserStats()->SetAchievement("ACH_PRESTIGE_10");

// Stat — also in-memory only. Absolute value, NOT an increment.
SteamUserStats()->SetStat("total_prestiges", 10);

// THIS is what persists it and fires the overlay toast
SteamUserStats()->StoreStats();
```

**Critical:** `SetAchievement()` and `SetStat()` only touch local memory. Nothing reaches Steam and **no toast appears** until `StoreStats()`.

### 3.4 Reading

```cpp
bool unlocked;
SteamUserStats()->GetAchievement("ACH_PRESTIGE_10", &unlocked);

int32 prestiges;
SteamUserStats()->GetStat("total_prestiges", &prestiges);

uint32 count = SteamUserStats()->GetNumAchievements();

bool ach; uint32 unlockTime;
SteamUserStats()->GetAchievementAndUnlockTime("ACH_X", &ach, &unlockTime);
```

### 3.5 Progress toast without unlocking

```cpp
// Shows "Prestige Master — 50/100" popup. Does NOT set progress or unlock.
SteamUserStats()->IndicateAchievementProgress("ACH_PRESTIGE_100", 50, 100);
```

Purely cosmetic. Great for incrementals — fire it at 25/50/75% to give the player a dopamine tick. **It does not track anything**; you still need the stat or the manual unlock.

### 3.6 Global rarity

```cpp
SteamUserStats()->RequestGlobalAchievementPercentages();  // async, do this first
// ...after the callback...
float pct;
SteamUserStats()->GetAchievementAchievedPercent("ACH_X", &pct);
```

Nice for an in-game achievement screen showing "only 0.4% of players have this."

### 3.7 Shutdown

```cpp
SteamAPI_Shutdown();
```

`StoreStats()` is auto-called on clean exit if there are pending changes — but **don't rely on it.** A crash loses everything since your last store.

### 3.8 Shipping files

| Platform | Link | Ship |
|---|---|---|
| Windows | `steam_api64.lib` | `steam_api64.dll` |
| macOS | `libsteam_api.dylib` | same (universal x64 + arm64) |
| Linux | `libsteam_api.so` | same |

---

## 4. Engine / Language Wrappers

I don't know what you're building `ngu` in yet, so here's the landscape. All of them are thin shims over the same C API described above — the concepts in §3 and the constraints in §6 apply identically.

### Unity (C#) — two options

| | **Steamworks.NET** | **Facepunch.Steamworks** |
|---|---|---|
| Philosophy | 1:1 mapping of the C++ API | Re-interpreted, idiomatic C# |
| Docs | Valve's own docs apply directly | Own wiki |
| Learning curve | Steeper — you must understand Steamworks proper | Gentler, async/await, cleaner |
| Best for | Full API surface, exotic features | Achievements/stats/basic features |

**Recommendation for an idle game:** Facepunch. You need maybe six functions and Facepunch's `SteamUserStats` surface is far more pleasant. Both are actively used in 2026.

```csharp
// Facepunch
SteamUserStats.SetStat("total_prestiges", 10);
var ach = new Achievement("ACH_PRESTIGE_10");
ach.Trigger();          // wraps SetAchievement + StoreStats
SteamUserStats.StoreStats();
```

### Godot — GodotSteam

The de-facto standard. Godot 4 + GodotSteam 4.14+:

```gdscript
Steam.set_achievement("gator_god")
Steam.get_achievement("gator_god")
Steam.user_stats.set_stat("kills", 5)
Steam.store_stats()
```

**Note:** GodotSteam 3.28 / 4.14 and newer **auto-sync** user stats at boot — you don't need the old `request_current_stats()` dance that older tutorials show.

### Unreal — Online Subsystem Steam

Enable `Online Subsystem` + `Online Subsystem Steam` plugins, configure `DefaultEngine.ini` (`bEnabled=true`, `SteamDevAppId`). Then use the **Achievements Interface**:

- `WriteAchievements()` — takes achievement updates, fires `FOnAchievementsWrittenDelegate` on completion
- Supports **partial** progress natively (e.g. 0.1% of a "do this 1000 times" achievement)
- Available from Blueprints too

Heavier and more abstracted than the raw SDK. Fine if you're already in Unreal; overkill otherwise.

### Web / HTML5 / JS

There is **no browser path to the Steam API.** If `ngu` is a web game, you ship it wrapped in Electron/Tauri/NW.js and talk to the Steamworks SDK from the native side:

- **Electron/Node:** `steamworks.js` (actively maintained) or the older `greenworks`
- **Tauri (Rust):** `steamworks-rs`

This is a real architectural decision, not a detail — decide before you build the save system.

---

## 5. Server-Side (Steam Web API)

If you ever want to grant achievements from a backend rather than the client:

| Method | Auth |
|---|---|
| `SetUserStatsForGame` | **Publisher API key. Secure server ONLY — never from a client.** |
| `GetPlayerAchievements` | User/publisher key |
| `GetUserStatsForGame` | User/publisher key |
| `GetSchemaForGame` | Publisher key |
| `GetGlobalAchievementPercentagesForApp` | Public |
| `GetNumberOfCurrentPlayers` | Public |

For a single-player idle game you almost certainly don't need this. Worth knowing it exists if you ever add a server-authoritative leaderboard.

---

## 6. ⚠️ The Incremental-Game Problems

This is the section that matters. The standard tutorials assume a shooter with "kill 100 enemies." An idle game breaks three assumptions at once.

### 6.1 `StoreStats()` rate limit — the big one

Valve's own words: call frequency should be **"on the order of minutes, rather than seconds."** Excessive calls **fail**.

An incremental game mutates its core numbers 60×/second. If you naively call `StoreStats()` whenever a number changes, you will get rate-limited and **lose achievement unlocks**.

**Do this instead:**

```
Every frame:      update your own in-memory game state (free)
On a real change: SetStat() / SetAchievement()   ← in-memory, cheap, spam-safe
Throttled:        StoreStats()                    ← the expensive one
```

Call `StoreStats()` on:
- A timer, every **60–120 seconds**
- Prestige / reset events
- Any achievement unlock — **but debounce it.** If five achievements pop in the same frame, `SetAchievement()` all five, then **one** `StoreStats()`.
- App pause/focus-loss and clean shutdown

⚠️ **Toast latency tradeoff:** the unlock notification only appears on `StoreStats()`. Throttle too aggressively and the player unlocks something at t=0 but sees the popup 90 seconds later. Compromise: a short debounce (~2–5s) after an unlock, plus the slow periodic timer for pure stat updates. That keeps toasts responsive without hammering the API.

### 6.2 Stats are int32 and 32-bit float — you WILL overflow

This is a genuine, load-bearing constraint for a game literally named "number go up."

| Stat type | Ceiling | Precision |
|---|---|---|
| `INT` | **2,147,483,647** (int32) | exact |
| `FLOAT` | ~**3.4e38** (32-bit float) | **~7 significant digits** |

Your game's internal numbers are presumably `double` (max ~1.8e308) or a bignum/`Decimal` library (unbounded). **Steam stats cannot hold them.** An incremental typically passes 2^31 within the first session.

**Do NOT** store your currency directly in an INT stat. It overflows, and the behavior on overflow is not something you want to find out about in production.

**Three patterns that work:**

**A) Store the exponent (recommended).** Track magnitude, not value.
```
stat: "log10_total_currency"  (FLOAT)
SetStat("log10_total_currency", log10(currency));   // 1e500 → 500.0
```
A float holds this trivially, it's monotonic, and it sorts correctly. Achievement thresholds become "reach 1e50" → threshold `50`. Progress bars work naturally and are even *nicer* — log scale is the right mental model for an incremental anyway.

**B) Store a milestone counter.** For achievements only:
```
stat: "highest_magnitude_reached"  (INT, increment-only)
// player hits 1e75 → SetStat(75)
```
Clean, exact, int32 is wildly sufficient for exponents.

**C) Use INT only for genuinely small counters.** Prestiges, upgrades bought, buildings owned, days played. These stay well under 2^31 forever. Perfectly safe.

**Also:** float's ~7 significant digits means a FLOAT stat can't be an exact counter past ~16.7 million — it'll start skipping values. Use INT for exact counts, FLOAT only for magnitudes/rates where precision doesn't matter.

### 6.3 Max Change / Increment Only

Idle games make huge legitimate jumps — offline progress after 8 hours, a prestige multiplier, an ascension. Steam's **Max Change** anti-cheat clamp will silently reject those as implausible.

- Leave **Max Change** generous or unset for anything that can jump.
- **Increment Only** is genuinely useful for "highest ever reached" stats — it makes prestige resets safe automatically, since the stat can't go back down.

### 6.4 The 100-achievement cap vs. genre expectations

Incrementals conventionally ship with 200–500 achievements. **You get 100** until Profile Features unlock via Valve's confidence metric.

**Plan:** ship the best 100. Structure them so the long tail is an obvious post-launch content drop. Don't design a 300-achievement grid and then discover the cap two weeks before launch.

### 6.5 Offline / cloud-sync conflicts

Steam stats roam with the account and sync at client boot. Your game also has its own save (probably Steam Cloud). If a player plays on two machines you now have two sources of truth that can disagree.

**Rule: your save file is authoritative. Steam stats are a projection of it.**

On load, recompute every Steam stat from your save and push it. Never read a Steam stat back as game state. Same for achievements — on load, re-evaluate all unlock conditions against the save and call `SetAchievement()` for any that qualify. It's idempotent and cheap (in-memory), so a "reconcile all achievements on load" pass is the correct, boring design.

### 6.6 Retroactive unlocks

You *will* add achievements after launch. Existing players must be able to earn them from their existing save. The §6.5 reconcile-on-load pass gives you this for free — new achievement, next launch, it evaluates and pops. Build it from day one.

---

## 7. Testing

### 7.1 Steam client console

Launch Steam with `steam://open/console` or the `-console` flag:

```
achievement_clear <appid> <achievement_api_name>
reset_all_stats <appid>
```

No code changes needed. This is how you test repeatedly without a fresh account.

### 7.2 In-code (dev builds only)

```cpp
SteamUserStats()->ClearAchievement("ACH_X");
SteamUserStats()->ResetAllStats(true);  // true = also wipe achievements; auto-calls StoreStats
```

**Gate these behind a debug flag.** Shipping a reachable `ResetAllStats` is a great way to wipe a player's progress.

### 7.3 Checklist before you trust it

- [ ] Changes **published** in App Admin (red banner cleared)
- [ ] `steam_appid.txt` present in dev, **absent** from the shipped build
- [ ] Steam client running, logged in, same OS user as the game
- [ ] `SteamAPI_RunCallbacks()` in the loop
- [ ] `SetAchievement()` returns `true` (false = not published or wrong API name)
- [ ] Toast actually appears — proves `StoreStats()` landed
- [ ] Achievement shows on your Community profile
- [ ] Overflow test: force a stat past 2^31 and confirm nothing breaks
- [ ] Rate-limit test: unlock 10 achievements in one frame, confirm all persist

### 7.4 A caution on `steam_appid.txt`

Testing against AppID **480 (Spacewar)** is the classic trick for SDK plumbing, but Spacewar's achievements are not yours — you can't test your own achievement names against it. Once you have your real AppID, use it.

---

## 8. Design Notes (incremental-specific)

Achievements are unusually load-bearing for this genre — they function as a secondary progression system, not decoration. Worth doing well:

- **Lean on stat-driven auto-unlock.** Less code, free progress bars on the Community page, and it survives your game logic changing.
- **Hidden achievements for secrets only.** Incremental players use the achievement list as a roadmap. Hiding half of them removes a genuine progression signal. Hide the joke ones and the true-ending ones.
- **`IndicateAchievementProgress()` at 25/50/75%** on long grinds. Cheap dopamine, zero state.
- **Log-scale milestones, not linear.** `1e6 / 1e12 / 1e24 / 1e50 / 1e100` reads as progress. `1M / 2M / 3M` does not.
- **Rarity is content.** `GetAchievementAchievedPercent()` on your in-game achievement screen gives players a reason to chase the 0.1% ones.
- **Don't gate achievements behind real-time waiting alone.** "Play for 100 hours" is fine as one achievement; as a design pillar it reads as padding and shows up in reviews.

---

## 9. Open Question

**What are you building `ngu` in?** The answer changes §4 substantially and I can write actual working integration code rather than a survey:

- **Unity/C#** → Facepunch.Steamworks, plus a throttled `SteamStatsManager` singleton
- **Godot** → GodotSteam, autoload singleton
- **Web wrapped in Electron/Tauri** → `steamworks.js` or `steamworks-rs`, plus an IPC bridge — this one has real architectural implications for your save system, worth settling early
- **Native C++/Rust** → SDK direct

---

## Sources

**Official Steamworks documentation:**
- [Stats and Achievements](https://partner.steamgames.com/doc/features/achievements)
- [Step by Step: Achievements](https://partner.steamgames.com/doc/features/achievements/ach_guide)
- [Step by Step: Stats](https://partner.steamgames.com/doc/features/achievements/stats_guide)
- [ISteamUserStats (client API)](https://partner.steamgames.com/doc/api/ISteamUserStats)
- [ISteamGameServerStats](https://partner.steamgames.com/doc/api/ISteamGameServerStats)
- [ISteamUserStats (Web API)](https://partner.steamgames.com/doc/webapi/ISteamUserStats)
- [Steamworks API Overview / SDK setup](https://partner.steamgames.com/doc/sdk/api)

**Wrapper documentation:**
- [Steamworks.NET](https://github.com/rlabrecque/Steamworks.NET)
- [Facepunch.Steamworks](https://github.com/Facepunch/Facepunch.Steamworks) · [SteamUserStats wiki](https://wiki.facepunch.com/steamworks/SteamUserStats)
- [GodotSteam — User Stats](https://godotsteam.com/classes/user_stats/) · [Stats & Achievements tutorial](https://godotsteam.com/tutorials/stats_achievements/) · [Achievement Icons](https://godotsteam.com/tutorials/achievement_icons/)
- [Unreal — Online Subsystem Achievements Interface](https://dev.epicgames.com/documentation/en-us/unreal-engine/online-subsystem-achievements-interface-in-unreal-engine)

**Background / third-party (verify before relying on):**
- [Valve Adds Limits To Steam Achievements — Kotaku (2018, origin of the 100-achievement confidence metric)](https://kotaku.com/valve-adds-limits-to-steam-achievements-to-fight-rise-o-1826873740)
- [Dealing with huge numbers in idle games — InnoGames](https://blog.innogames.com/dealing-with-huge-numbers-in-idle-games/)
- [Heathen Knowledge Base — Achievements (publish-step gotcha)](https://kb.heathen.group/steam/features/achievements)
