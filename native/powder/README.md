# ngupowder — The Powder Toy, headless

`ngupowder.dll` is a C ABI over The Powder Toy with no SDL, no window, no
scripting engine and no network. The game loads it, hands it a save, steps it,
and draws the framebuffer that comes back.

It has two modes. As **wallpaper** it runs the simulation and renderer alone —
612×384, no interface, because none is built on that path. Asked to hand over
**control** it stands up upstream's own `ui::Engine` and `GameController` and
becomes the genuine Powder Toy at 629×424: the element menu, the tools, the
brush, all two hundred elements. Not an impression of them.

> **Control mode is built but not wired up in the game.** Leaving it did not
> reliably let go of the mouse, so the menu entry that reached it is commented
> out in `MainWindow.BuildMenus` pending a fix. Everything below describes the
> library as built, control mode included — the library still carries it, and
> `Powder.Control` still drives it. Only the way in is missing.

This directory holds everything needed to reproduce that DLL, and everything
required to comply with the licence it is distributed under. Read
[Attribution and licensing](#attribution-and-licensing) before shipping a
build.

## What upstream is, and what we changed

| | |
|---|---|
| Upstream | The Powder Toy — <https://github.com/The-Powder-Toy/The-Powder-Toy> |
| Version | v100.1.400 |
| Commit | `b31f4462bc7d217159b83859a35405db9b640455` (2026-08-21) |
| Licence | GNU General Public License v3.0 |

Three files here are the whole of the modification:

- **`NguPowder.cpp`** — new. The C ABI: create, load a save, step, render,
  take and give back control, forward input, destroy.
- **`NguPlatform.cpp`** — new. Our answer to the contract in `PowderToySDL.h`.
  That header is the whole of what the interface asks of its host: a clock, a
  clipboard, the modifier state, somewhere to put a finished frame, and some
  window chores. Upstream answers it with SDL; this answers it with `chrono`,
  the Windows clipboard, and honest no-ops for the chores that have no window.
  `Graphics`, where every pixel is actually drawn, never mentions SDL at all —
  which is why swapping the frontend is twenty functions rather than a port.
- **`tpt-build.patch`** — 189 lines across five files. It adds a
  `build_ngupowder` option and a `shared_library` target, and it splits two
  source lists so the new target can reuse them:
  - `render_files` is separated from `render_main_files`, so a target other
    than `render` can take the non-GUI source set without also taking
    `render`'s `main()`.
  - the Newtonian gravity backend becomes a per-target choice
    (`gravity_null_files` / `gravity_fft_files`). `render` only draws a still,
    so it keeps the stub; anything that actually *steps* the simulation needs
    the real FFTW one, and this library does.
  - the SDL frontend is named apart from the rest of the game
    (`powder_frontend_files`), so a target can take the whole of The Powder Toy
    except the part that owns a window and an event loop. That is four files;
    everything else arrives through the subdirectories.

  It also makes **one change to a source file**, `src/gui/game/IntroText.h`:
  ten lines adding a `hostIntroText` string that the host fills in and
  `IntroText()` prints. ngu reserves right-click for its own menu and remaps
  The Powder Toy's onto `Alt+right-click`, and the honest place to say so is
  inside the list of controls the player is already reading — in the same text,
  the same styling and the same colour codes as every other control, rather
  than in a box of ours stapled next to it. The hook is empty unless a host
  sets it, so upstream's own text is unchanged when nobody does.

Nothing else in upstream is touched. **No behaviour of the simulation is
altered** — every change is to the build, to how the interface is hosted, or to
one string.

## Building

```powershell
pwsh -File native\powder\build.ps1
```

Needs `git`, `meson`, `ninja`, and Visual Studio with the C++ x64 workload. It
clones upstream at the pinned commit into `%LOCALAPPDATA%\ngu\tpt-build`,
resets it to pristine, applies the patch, builds, and drops `ngupowder.dll`
into `Assets\Powder\`. Pass `-Clean` to discard the checkout first.

The dependencies come from upstream's own prebuilt bundle (`-Dstatic=prebuilt`),
so there is no vcpkg step and no system libraries to install.

Build options, and why:

| Option | Why |
|---|---|
| `-Dbuild_powder=false` | upstream's SDL frontend is not built |
| `-Dcan_install=no` | no "install The Powder Toy?" prompt on first run |
| `-Dlua=none` | no scripting engine; nothing in a save can execute code |
| `-Dhttp=false` | no libcurl; the DLL cannot reach the network |
| `-Dstatic=prebuilt` | upstream's dependency bundle, so the build is turnkey |

`lua=none` and `http=false` are worth keeping. A save is somebody else's data,
and this build gives that data no scripting engine to run in and no socket to
talk to — the interface reports `NOHTTP` in its corner and logs `network
disabled upon request`, and the request manager it links is
`requestmanager/Null.cpp`.

### One thing control mode changes

The wallpaper path only ever reads. **The interface writes** — preferences,
stamps, autosaves — and writes them relative to the working directory, which
for a game launched from Steam is a directory it must not touch. `Powder.Start`
calls `ngu_powder_data_dir` first, pointing it under
`LocalAppData\ngu\powder`, and that does what upstream's `ddir` argument does: `Platform::ChangeDir` plus
`Platform::sharedCwd`.

That changes the working directory of the **whole host process**. ngu can
afford it because it resolves every one of its own files from
`AppContext.BaseDirectory` rather than relatively; a host that used relative
paths could not.

## Attribution and licensing

**ngu is GPL-3.0-or-later, and links GPL-3.0 code. That is the licence working
as intended, not a loophole** — but it carries obligations, and they are ours.

### The copyright chain

The Powder Toy:

> Copyright © 2008–2011 Stanislaw K Skowronek
> Copyright © 2011–2026 Simon Robertshaw
> Copyright © 2016–2026 jacob1
> and The Powder Toy contributors

`NguPowder.cpp` and `NguPlatform.cpp` are Copyright © 2026 elstupido, released
under the same licence. Each carries a notice at its head saying what it is and
what it is part of, as GPL-3 §5(a) requires of a modified work.

### Shipping obligations

When a build goes out — Steam included — all of the following must be true:

1. **The full GPL-3 text ships.** `LICENSE` at the repo root is it.
2. **The Corresponding Source is available.** For the DLL that means upstream
   at the pinned commit above, *plus* `NguPowder.cpp`, `NguPlatform.cpp` and
   `tpt-build.patch` from this directory. All of it is in this repository and
   the repository is public, which satisfies §6(b)–(d). **If this repository
   ever goes private, that stops being true and a written offer has to replace
   it.**
3. **The modification is marked.** The patch and the file header do that.
4. **Attribution is visible in the game**, not just in a text file — see below.
5. **Nothing proprietary is linked into the game.** GPL-3 §5 makes the combined
   work GPL, and Valve's `steam_api64.dll` cannot be. So on Steam the game does
   not load it: Steamworks runs in a separate program, `ngu-steam.exe`, under a
   separate licence, reached over a pipe. See [../../shim/README.md](../../shim/README.md).
   `steam/ship.ps1` refuses to build a depot whose game binary names that DLL,
   because the alternative is a licence violation that compiles cleanly.

   This obligation is ours to The Powder Toy's authors rather than the other way
   round — it is their licence we would be breaking — which is exactly why it is
   written down here beside the rest of what we owe them.

### Third-party libraries inside the DLL

Linked statically from upstream's prebuilt bundle.

| Library | Version | Licence |
|---|---|---|
| FFTW | 3.3.8 | **GPL-2.0-or-later** — compatible with GPL-3 via "or later" |
| SDL2 | 2.30.9 | zlib (permissive) |
| libpng | 1.6.49 | libpng (permissive) |
| zlib | 1.3.1 | zlib (permissive) |
| bzip2 | 1.0.8 | BSD-style (permissive) |
| JsonCpp | 1.9.5 | MIT |

**Lua and libcurl are genuinely absent** — `lua=none` and `http=false` keep them
out of the link entirely.

**SDL2 is linked but never used.** It arrives with the interface's dependency
set, and once linked it stays linked; what does not happen is any call into it.
`NguPlatform.cpp` replaces every function that would have, so `SDL_Init` is
never reached and no window is ever created. Linked-and-dormant rather than
absent is the honest description, and it is an attribution entry either way.

### The scenarios

The saves in `Assets\Powder\scenarios\` are **not** ours and are **not**
covered by the GPL. They are user-generated content from
<https://powdertoy.co.uk>, and each one belongs to the person who built it.

`Assets\Powder\scenarios.json` records, for every save shipped: its numeric ID,
title, author's username, the URL it came from, the date it was created, and a
SHA-256 of the exact bytes.

**Where the author is shown is a deliberate choice.** Not in the scenario
picker, and never over the artwork while it plays: this is a game about a
number, and a username set across the wallpaper is a caption nobody asked for.
The picker lists titles. `Credits` lists the people, by name, with links.
`ATTRIBUTION.md` beside the saves carries the whole of it. Crediting somebody
and captioning the scenery are different acts, and only the first is owed.

The Powder Toy's own format also carries a provenance chain — an `authors` tree
naming who made a save and whose work is nested inside it. `ngu_powder_authors`
returns it verbatim and the game keeps it. **When adding a scenario, take the
chain the save carries; do not summarise it and do not drop it.**

> **Outstanding:** shipping other people's saves in a commercial release is a
> rights question the engine's GPL does not answer. The manifest exists so that
> asking each author for permission is a mail-merge rather than an
> investigation. That permission has not been sought yet.
