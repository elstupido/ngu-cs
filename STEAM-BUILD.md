# Shipping ngu to Steam — the runbook

Operational notes, not research. For the business side see
[STEAM-PUBLISHING.md](STEAM-PUBLISHING.md); for stats and achievements see
[STEAM-ACHIEVEMENTS.md](STEAM-ACHIEVEMENTS.md); for paid packs and their own
depots see [DLC.md](DLC.md).

## There is no installer

Steam installs a game by copying depot files into the install folder. No
setup.exe, no MSI, no registry, no prerequisites — we publish self-contained, so
there is no .NET runtime to install either. The artifact is a **folder** plus two
**VDF scripts**, and that is the whole of it.

## Two builds, on purpose

| | `publish-portable\` | `steam\content\` |
|---|---|---|
| Made by | `dotnet publish -p:PublishSingleFile=true` | `steam\ship.ps1` |
| Shape | one 146 MB exe + 6 DLLs | 1,405 files, 265 MB |
| For | handing someone a folder | the Steam depot |
| Steamworks DLL | absent | present |

Single-file is right for a zip you send a friend: one obvious thing to
double-click. Separate files is right for a store that patches, though **by less
than you might assume** — see below.

Single-file is not quite one file. The WPF natives and `WebView2Loader.dll`
cannot be bundled into the host, so six DLLs sit beside the exe — and the loader
arrives twice, once there where it is actually found and once under
`runtimes\win-x64\native\`, which is 164 KB of harmless duplicate.

## Patch sizes, measured

SteamPipe breaks content into ~1 MiB chunks, hashes them, and only transfers
chunks it has never seen. Publishing two builds that differ by one change and
diffing them in those same chunks:

| Change | Single file | Separate files |
|---|---|---|
| Edit that keeps the assembly the same size | 3.0 MB | ~1 MB |
| Edit that changes the assembly's size | 5.0 MB | 2.0 MB |

Measured when the single file was 121 MB. It is 146 MB now and these two rows
have not been re-run, though the mechanism below is indifferent to the total.

Separate files wins, but by **2–3 MB, not by 145**. The intuition that a
single-file bundle forces a near-total re-download is wrong: .NET aligns the
assemblies it embeds, so a small size change is absorbed by existing padding
rather than shifting everything after it, and Steam's chunks are content-addressed
so unchanged data is a cache hit wherever it lands.

That proportion has since flipped. When the digits were PNG frames the art was
**485 MB** and rebuilding one skin re-uploaded about **32 MB**, next to which a
couple of megabytes of app was noise. Stored as mp4 the whole set is **98 MB**
across 49 skins and rebuilding one re-uploads about **2 MB** — the same order as
the single-file penalty. Separate files is still kept, but now only because it
is free and slightly better, not because anything dwarfs it.

## Build it

```
powershell -ExecutionPolicy Bypass -File steam\ship.ps1
```

Publishes to `steam\content\`, copies in `steam_api64.dll`, strips PDBs, and
**refuses to finish if the Steamworks DLL is missing** rather than quietly
producing a depot where achievements and the overlay are silently dead.

It also lifts any paid pack out of the published output. The csproj globs sweep
`Assets\**\*.mp4` and a pack's art is under `Assets\Packs\<pack>\Digits` like
everything else, so it publishes into `steam\content` along with the game —
where leaving it would ship it to everybody, which is the one thing a paid pack
must not do. Each pack moves to `steam\packs\<pack>\`, keeping its full relative
layout, and the script prints what each one weighs. With no packs the folder
does not exist and nothing moves. See [DLC.md](DLC.md).

The portable build has no script of its own. It is one command:

```
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:DebugType=none -o publish-portable
```

Zip the *contents* of `publish-portable\` rather than the folder itself, so
`ngu.exe` lands at the root of the archive.

### steam_api64.dll

Not in version control. Put the 64-bit Windows redistributable at
`steam\redist\steam_api64.dll`, from the SDK at
partner.steamgames.com/downloads under `redistributable_bin\win64`.

> The copy currently there was scavenged off this machine to get the plumbing
> working before the partner account exists. **Replace it from a real SDK
> download.** It is genuine Valve — FileVersion 10.51.08.25 — but its provenance
> is a temp folder, which is no way to ship a binary.

## Upload it

```
steamcmd.exe +login <account> +run_app_build C:\Users\marti\ngu-cs\steam\scripts\app_build_480.vdf +quit
```

- The VDF path must be **absolute**, or relative to `steamcmd.exe` — *not* to your
  shell's working directory. This catches everyone once.
- First login needs a Steam Guard code interactively; credentials persist after.
- `"preview" "1"` in the app script validates the scripts and file mapping and
  writes a manifest **without uploading**. Flip it to `0` for a real build.
- `"setlive" ""` is deliberate. A build should never go live as a side effect of
  being uploaded — assign the BuildID to a branch by hand.

## Swapping in the real AppID

480 is Spacewar, Valve's public test app, standing in until the real app exists.
Then:

1. Rename `steam/scripts/app_build_480.vdf` → `app_build_<appid>.vdf`.
2. Rename `depot_build_481.vdf` → `depot_build_<depotid>.vdf`.
3. Change `appid`, the `depots` key, and `DepotID` to match.
4. Put the real AppID in `steam_appid.txt` for local testing — and note it is
   excluded from the depot, because launched by Steam the AppID comes from the
   client and a stale file would override it.

Spacewar is fine for proving init, callbacks and shutdown. It is **not** fine for
achievements: its achievement names are not ours.

`depot_build_482.vdf` is the same job for a paid pack and is **deliberately not
referenced** — an app build naming a depot the app does not own fails the whole
upload, base game included, so it stays out of the `depots` block until a real
DLC app exists. When it goes in, it goes into **this** app build and never one of
its own: a pack is an add-on, its depot belongs to the base app, and there is no
second build script. [DLC.md](DLC.md) has the full checklist.

## What works with no AppID, and what does not

Verified working against Spacewar:

- `SteamAPI_InitFlat` succeeds, Steam's own `RunningAppID` reads `480`
- `ISteamUserStats` resolves
- Clean shutdown
- With Steam absent, or an AppID we do not own, **the game runs exactly as
  normal** and says why in `%APPDATA%\ngu\steam.log`

Blocked until the app exists: stat and achievement definitions, Auto-Cloud
config, store page, content survey, and any real upload.

## Two traps that are already handled

**`SteamAPI_Init` is not an exported function.** It is an inline macro in the SDK
header, so the string is present in the DLL while no entry point of that name
exists — a `DllImport` of it fails at runtime with
`EntryPointNotFoundException`. The export to use for a non-C++ binding is
**`SteamAPI_InitFlat`**, which additionally returns a result code and a reason
string instead of a bare bool. Confirmed by reading the PE export table: 1,054
exports, and `SteamAPI_Init` is not among them.

**The save is outside the install directory.** It lives in
`%APPDATA%\ngu\save.json`, which means:

- Auto-Cloud maps onto it with **no code** — root `WinAppDataRoaming`,
  subdirectory `ngu`, pattern `save.json`, configured entirely on the partner
  site.
- The `userconfig` trap in `STEAM-PUBLISHING.md` §13.6, where the first patch
  wipes player saves, cannot bite: there is nothing of the player's inside the
  depot. **If a save ever moves into the install folder, that stops being true.**

## Windows only

WPF does not run on Linux, and the acrylic backdrop is `DwmSetWindowAttribute`
and `SetWindowCompositionAttribute` — Windows compositor APIs with no Proton
equivalent worth relying on. One Windows depot; Windows-only on the store page.

Per `STEAM-PUBLISHING.md` §10 the Steam Deck review is **not optional** and
publishes automatically after a week. Expect **Unsupported**. It does not block
sales.
