# ngupowder — The Powder Toy, headless

`ngupowder.dll` is a small C ABI over The Powder Toy's simulation and renderer,
with no SDL window, no GUI, no scripting engine and no network. The game loads
it, hands it a save, steps it, and draws the framebuffer that comes back behind
the number.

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

Two files here are the whole of the modification:

- **`NguPowder.cpp`** — new. The C ABI: create, load a save, step, render,
  destroy. Copied into `src/` of the checkout at build time.
- **`tpt-build.patch`** — 111 lines across four `meson.build` files. It adds a
  `build_ngupowder` option and a `shared_library` target, and it splits two
  source lists so the new target can reuse them:
  - `render_files` is separated from `render_main_files`, so a target other
    than `render` can take the non-GUI source set without also taking
    `render`'s `main()`.
  - the Newtonian gravity backend becomes a per-target choice
    (`gravity_null_files` / `gravity_fft_files`). `render` only draws a still,
    so it keeps the stub; anything that actually *steps* the simulation needs
    the real FFTW one, and this library does.

Nothing else in upstream is touched. No behaviour of the simulation is altered.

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
| `-Dbuild_powder=false` | the game itself is not built — no SDL window, no GUI |
| `-Dlua=none` | no scripting engine; nothing in a save can execute code |
| `-Dhttp=false` | no libcurl; the DLL cannot reach the network |
| `-Dstatic=prebuilt` | upstream's dependency bundle, so the build is turnkey |

The last two are worth keeping. A save is somebody else's data, and this build
gives that data no scripting engine to run in and no socket to talk to.

## Attribution and licensing

**ngu is GPL-3.0-or-later, and links GPL-3.0 code. That is the licence working
as intended, not a loophole** — but it carries obligations, and they are ours.

### The copyright chain

The Powder Toy:

> Copyright © 2008–2011 Stanislaw K Skowronek
> Copyright © 2011–2026 Simon Robertshaw
> Copyright © 2016–2026 jacob1
> and The Powder Toy contributors

`NguPowder.cpp` is Copyright © 2026 elstupido, released under the same licence.
It carries a notice at the top of the file saying what it is and what it is
part of, as GPL-3 §5(a) requires of a modified work.

### Shipping obligations

When a build goes out — Steam included — all of the following must be true:

1. **The full GPL-3 text ships.** `LICENSE` at the repo root is it.
2. **The Corresponding Source is available.** For the DLL that means upstream
   at the pinned commit above, *plus* `NguPowder.cpp` and `tpt-build.patch`
   from this directory. All three are in this repository and the repository is
   public, which satisfies §6(b)–(d). **If this repository ever goes private,
   that stops being true and a written offer has to replace it.**
3. **The modification is marked.** The patch and the file header do that.
4. **Attribution is visible in the game**, not just in a text file — see below.

### Third-party libraries inside the DLL

Linked statically from upstream's prebuilt bundle. SDL2, Lua and libcurl are
*not* among them; this build has no window, no scripting and no network.

| Library | Version | Licence |
|---|---|---|
| FFTW | 3.3.8 | **GPL-2.0-or-later** — compatible with GPL-3 via "or later" |
| libpng | 1.6.49 | libpng (permissive) |
| zlib | 1.3.1 | zlib (permissive) |
| bzip2 | 1.0.8 | BSD-style (permissive) |
| JsonCpp | 1.9.5 | MIT |

### The scenarios

The saves in `Assets\Powder\scenarios\` are **not** ours and are **not**
covered by the GPL. They are user-generated content from
<https://powdertoy.co.uk>, and each one belongs to the person who built it.

`Assets\Powder\scenarios.json` records, for every save shipped: its numeric ID,
title, author's username, the URL it came from, the date it was created, and a
SHA-256 of the exact bytes. The game shows the title and the author in the
scenario picker, so whoever made the thing on screen is credited on screen.

The Powder Toy's own format also carries a provenance chain — an `authors` tree
naming who made a save and whose work is nested inside it. `ngu_powder_authors`
returns it verbatim and the game keeps it. **When adding a scenario, take the
chain the save carries; do not summarise it and do not drop it.**

> **Outstanding:** shipping other people's saves in a commercial release is a
> rights question the engine's GPL does not answer. The manifest exists so that
> asking each author for permission is a mail-merge rather than an
> investigation. That permission has not been sought yet.
