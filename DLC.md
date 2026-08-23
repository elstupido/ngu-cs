# Packs — the DLC plumbing

How this game sells content, and what it takes to add a pack. The machinery is
built and there is nothing in it: `Pack.All` is empty, so every rule below
currently answers exactly what it answered before any of this existed.

For the store side see [STEAM-PUBLISHING.md](STEAM-PUBLISHING.md); for the depot
and upload see [STEAM-BUILD.md](STEAM-BUILD.md).

## Add-ons, not standalone products

A pack is **downloadable content for ngu**. It requires the base game, it does
not launch, it is not a second application, and it has no executable of its own —
it is art, plus an entry in a list, plus an AppID whose entire job is to answer
whether somebody bought it.

That single decision settles most of what follows, so it is worth being explicit
about what it rules out:

| | an add-on pack | a standalone product |
|---|---|---|
| Needs the base game | yes | no |
| Its own build script | **no** — the base game's build uploads it | yes |
| Its own depot | yes, but owned by the base app | yes, owned by itself |
| Its own `steam_appid.txt`, exe, save | no | yes |
| Steam Direct fee | none — see below | $100 |
| Installs to | the base game's folder | its own |

The last row is why [`Film.Root`](Film.cs) can simply look under
`Assets/Packs/<pack>` and find the art there or not: Steam installs every depot
of an app into the same folder, so a pack's files arrive beside the base game's
as though they had always been there.

## The one rule

**A pack skin's unlocked state is whether the pack is owned. It is never
written to the save.**

Everything else falls out of that. It is asked of Steam once at startup and held
for the session, because ownership can be taken away — a refund, a
family-sharing session ending, a second machine that has not downloaded the DLC
yet — and a save that remembered *owns the pack* would be a save that keeps
content the player no longer has.

So there are two economies that never touch:

| | base game | pack |
|---|---|---|
| Opened by | a prestige credit, or an achievement | money |
| Recorded in | `save.Unlocked` | nowhere |
| Asked of | the save | Steam, every launch |
| Taken back by | nothing | a refund |

[Progression.IsUnlocked](Progression.cs) is where the two meet, and it is three
lines. Keeping pack skins out of the unlocked set entirely — rather than
granting them into it at load — is what makes the rest true by construction:
there is no path by which one gets written to a save, no path by which a credit
opens one, and nothing to go stale.

Four places that would each have been a bug, all of them closed by that one
rule:

- **A credit cannot buy one.** `Progression.Unlock` refuses a pack skin the way
  it already refuses an achievement skin. Otherwise the game would charge twice
  for one thing — money at the store and then five and a half hours at the
  widget — and hand over a name with no art behind it.
- **Buying a pack does not earn an achievement.** `EarnedSkins` counts what is
  in the unlocked set, and pack skins are never in it, so a dozen arriving at
  once cannot fire *Skinwalker* for skins nobody went and got. That is the same
  trap the starter list was written to close, wearing a different hat.
- **A refunded pack comes off.** `Progression.Restore` drops pack names from the
  save's list, and refuses to re-add the worn skin if it came from a pack — that
  force-add is the migration rule that stops anyone loading into a widget that
  locked them out, and it is the one case it must not apply to. `MainWindow`
  then puts the player back in the default rather than drawing the number as
  flat type under a pack skin's name.
- **The dev back door does not grant them.** `UnlockAll` skips packs. Not
  primness: the grant would be written to the save, where `IsUnlocked` does not
  read, so it would show up nowhere and leave the save carrying a lie. A pack is
  tested by installing it.

## No achievement moves when money does

Five of the fifty count skins, and all five count **earnable** skins — what
prestige can open — never `Palette.All`. That is not tidiness, it is two
separate bugs that a pack would otherwise cause on the day it shipped:

- ***Skinwalker*, *Counting with Style*, *Half Dressed*, *Nearly Everything***
  ask whether enough skins have been collected. Pack skins are not in the set
  they count, so a dozen arriving at once cannot fire them for skins nobody went
  and got.
- ***The Whole Wardrobe*** asks whether the count has reached the total, and is
  the nastier one. Measured against every skin in the game it becomes
  **unreachable by anybody** the moment one pack exists — not for a player who
  has earned everything, and not for one who has bought every pack either, since
  buying puts nothing into the set being counted. It reads
  `Progression.EarnableSkins` for exactly that reason.

The rule underneath both: an achievement is a record of how far somebody
played, so no amount of money may move one — in either direction.

There is a third thing that is not a bug but is worth knowing: the star's
"spend a credit" invitation reads `Progression.Locked`, which excludes packs
too. Otherwise owning every earnable skin while a pack sat unbought would light
the star and then open a gallery where the credit buys nothing.

## Asking Steam, through the shim

The game holds no Steamworks interop and may not — it links The Powder Toy and
is GPL-3, so Valve's proprietary library lives in `ngu-steam.exe` under a licence
of its own. See [shim/README.md](shim/README.md), which is the argument rather
than the summary.

So the ownership question crosses a pipe like everything else Steam-shaped:

```
game -> shim   dlc 3210330
shim -> game   owns 3210330 1
```

`BIsDlcInstalled` rather than `BIsSubscribedApp`. Owning it is the storefront's
question; the game's is whether the art it is about to draw is actually there,
because a pack lives in its own depot. Owned-but-not-downloaded would pass an
ownership check and then show every skin in the pack as flat type, which looks
like a bug rather than like a download.

`Steam.OwnsDlc` is one of only two calls that wait for an answer, and it is asked
once per pack at startup and never again — see `Pack.Resolve` — so its
quarter-second worst case lands while the widget is still being built rather than
on a frame.

**The store link does not go through any of this.** The Steam overlay hooks
whichever process initialised the API, and that is now a windowless one, so
`ActivateGameOverlayToStore` would be asking a process with no window to show
one. A pack tile opens `store.steampowered.com/app/<id>` in the browser instead —
which needs nothing of Steamworks, works with the overlay disabled, and works for
somebody running the portable build who has never had Steam open. The one piece
of pack machinery a player actually clicks does not cross the licence boundary at
all.

## Off Steam, the files are the licence

The portable build has no shim and no `steam_api64.dll`, and never has — it is a
zip handed to somebody, not a sales channel — so there is nothing to ask. There,
a pack is owned if its art is on disk.

That is self-enforcing in the way a licence check is not, and it closes the
ugliest failure mode by construction: entitlement saying yes while the art says
nothing, and every skin in the pack degrading to flat type. A pack nobody shipped
you is a folder you do not have.

## Where the art lives

```
Assets/Digits/<Set>/            the base game's, shipped to everybody
Assets/Packs/<pack>/Digits/<Set>/   a pack's, shipped to its owners
```

[Film.Root](Film.cs) is the only place that decides between them, and
`Palette.Pack` is what it decides on. The separate tree is not for the build's
sake — the csproj globs already sweep both — it is so the depot can describe a
pack as **one folder** that only its owners download, rather than a list of set
names threaded through the base game's.

A pack that is not installed is a path that does not exist, and a set that is
not there degrades to type digit by digit. That is the same graceful failure a
half-finished set already gets, and it is why the entitlement check has to come
*before* the art rather than being inferred from it.

## The gallery

Three ways a tile can be shut, three marks, three clicks:

| mark | means | a click does |
|---|---|---|
| 🔒 | a credit opens it | spends one |
| ★ | an achievement opens it | nothing — it is not for sale |
| ＋ | it is in a pack | opens the store page |

The plus is deliberately the opposite kind of mark from the star. Withholding
the answer is charming for something the player can go and earn, and merely
annoying for something they can go and buy. A pack tile is always live whatever
the credit count says, because its click always does something, and the gallery
stays open behind the overlay so that deciding not to buy does not also close
the window.

The store hand-off is [`MainWindow.ShowPack`](MainWindow.xaml.cs), and it is one
line on purpose. The page is Valve's and the price is Valve's; a widget
improvising its own shopfront would be building a worse copy of something the
player already trusts.

## Building a pack

`steam\ship.ps1` lifts every `Assets\Packs\<pack>` folder out of the published
output into `steam\packs\<pack>\`, keeping its full relative layout. The base
depot then contains the game and the base art and nothing else; each pack is a
content root of its own with a trivial `*` → `.` mapping, and because Steam
installs every depot of an app into the same folder, the installed layout is
identical whichever depot a file arrived in.

Inert with no packs: the folder does not exist and nothing moves.

[`steam/scripts/depot_build_482.vdf`](steam/scripts/depot_build_482.vdf) is the
depot script, written and **deliberately not referenced**. An app build naming a
depot the app does not own fails the whole upload, base game included, so it
stays out of `app_build_480.vdf` until a real DLC app exists.

When it is referenced, it is referenced from **the base game's** app build and
never from one of its own, because that is what an add-on is: "By default DLC
depots and their content are managed under the base game AppID." The other
arrangement — *Manage DLC depots separately*, where each DLC is built under its
own AppID — exists to keep the depot list short for a game carrying a lot of DLC,
and buys nothing for one pack while costing a second build script and a second
upload step.

## Adding a pack: the whole checklist

1. **Steamworks.** From the base game's page, *All Associated Packages, DLC,
   Demos And Tools* → **Add New DLC**. That mints the DLC's AppID. Then add a
   depot **to the base app** and set that DLC AppID on it — which is the switch
   that makes Steam download it for buyers and nobody else. The depot belongs to
   the base app on purpose: that is Valve's default for DLC, and it is why the
   pack is uploaded by the base game's build rather than by one of its own.
2. **`Pack.cs`.** One entry in `All`: an `Id` (lowercase, permanent — it is a
   path component), a `Name` for people to read, and the `AppId` from step 1.
   An `AppId` of `0` means "not on the store yet", which resolves as unowned
   under Steam and leaves the on-disk rule to answer off it — so a pack can be
   built and looked at before the store entry exists.
3. **`Palette.cs`.** Put the pack's `Id` on each skin in it. Nothing else about
   those entries is special.
4. **Art.** Sources into `art/sources/<source>/` as usual, then one entry per set
   in `art/sets.json` **carrying `"pack": "<id>"`** alongside the key and floor
   settings. `tools\BuildArt` reads that field and writes to
   `Assets/Packs/<id>/Digits/<Set>/` instead of `Assets/Digits/<Set>/`; it
   prints `-> pack '<id>'` on each set's header line and totals each pack
   separately at the end, so a set that has gone into the wrong tree is visible
   the moment it is built rather than at upload.

   **Omitting `pack` is the expensive mistake.** The art lands in the base tree,
   ships in the base depot, and is given away to everyone who owns the game.
   Nothing downstream catches it — the game finds the art and wears it happily,
   because as far as it is concerned that is where base-game art lives.
5. **Depot script.** Rename `depot_build_482.vdf` to the real depot id, fix
   `DepotID` and `ContentRoot`, and add one line to the app build's `depots`
   block. There is no second app build script — the pack rides along with the
   base game's.
6. **Build and upload.** `ship.ps1` splits it out and prints what each pack
   weighs. The upload command is the one already in
   [STEAM-BUILD.md](STEAM-BUILD.md), unchanged.

Step 2 is what makes the pack real to the game. Skipping it means the art ships
and nothing can wear it.

## The fee: there isn't one

[STEAM-PUBLISHING.md](STEAM-PUBLISHING.md) §1.3 puts the $100 Steam Direct fee on
"each standalone DLC published as its own app". That is a different animal from
this and the distinction is load-bearing, so: **an add-on pack does not cost
$100.**

The mechanism says so even where the documentation does not. A new *Application*
is created by redeeming an app credit, which is the thing the $100 buys — Valve's
wording is that once the fee "has been purchased or you have been granted an app
credit, it can be redeemed by clicking *Create new app*". A DLC AppID does not go
through that door at all. It is minted from the base game's own *Associated
Packages & DLC* page with an **Add New DLC** button and no payment step, which
Valve shipped under the title *Need a DLC appID? Now You Can Create it Yourself*.

Worth a glance on the partner site when the account clears, the way anything
involving money is. But plan on free, because the paid path is a purchase flow
this never touches.

## The interface version stamp

`SteamAPI_SteamApps_v008` in `shim/Program.cs` is a guess until it is read off
the SDK actually shipped in the depot, exactly as `SteamAPI_SteamUserStats_v013`
beside it already is. Valve bumps those numbers when an interface changes, and a
much newer SDK dropped in turns this one into a null pointer — at which point
every pack quietly reads as unowned.

Unlike the stats accessor, a null here is **not** fatal to the shim and is not
reported: it costs the game its DLC answers and nothing else, and the `up` it
sends is still true of everything Steam is mainly there for. That is the right
trade, and it is also why this paragraph exists — the failure has no symptom
other than paid content going missing.

## What is not built

No pack exists, and nothing here decides what one should contain — the content
question is separate and downstream of this. The plumbing does not care whether
a pack is one skin or twenty, nor what they look like.
