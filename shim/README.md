# ngu-steam — Steamworks, in a process of its own

`ngu-steam.exe` is a ~9 KB program that does nothing but read lines from a pipe
and call the Steamworks API. The game talks to it and never to Valve.

**This is a licensing structure, not an architecture.** Nothing about achievements
wants a second process. The GPL does.

## The problem

ngu links The Powder Toy and is therefore **GPL-3.0-or-later** — see
[../native/powder/README.md](../native/powder/README.md), where that chain and
its obligations are set out in full.

GPL-3 §5 requires that a work combined with GPL code be licensed as a whole under
the GPL. Valve's `steam_api64.dll` is proprietary, redistributable-but-not-modifiable,
and carries no linking exception. Loading it into the game's process — statically
or dynamically, `DllImport` counts — makes one combined work out of GPL code and
a proprietary library, which GPL-3 does not permit and which the copyright holders
of The Powder Toy, not us, would be the ones wronged by.

The comfortable answer is that nobody would ever sue. That is probably true and it
is not a reason. If the licence is worth taking from other people it is worth
keeping.

## The fix

Two programs that exchange data over a pipe are two programs.

```
   ngu.exe                        ngu-steam.exe
   GPL-3.0-or-later               zlib
   links The Powder Toy           links steam_api64.dll
   knows nothing of Steamworks    knows nothing of the game
        |                              ^
        |   stdin:  "ach ACH_TEN"      |
        +----------------------------->+
        |   stdout: "is ACH_TEN 1"     |
        +<-----------------------------+
```

The FSF's own line on this is that separate programs communicating by fork/exec,
pipes, sockets or command-line arguments are normally separate works — the test
being the *intimacy* of the communication, not the fact of it. Programs that
exchange arm's-length messages stay separate; programs that share complex internal
data structures do not.

So the protocol below being dumb is the feature. **Newline-delimited ASCII, no
handles, no pointers, no shared structures, nothing either side needs to know
about the other's internals.** A cleverer, faster protocol that passed a struct
across the boundary would be giving up the only thing this process is for.

`ngu.exe` contains no reference to `steam_api64.dll` — not a symbol, not the
string. [`../steam/ship.ps1`](../steam/ship.ps1) reads the built assembly and
refuses to produce a depot if that ever stops being true, because the only thing
holding it apart is one line of `Ngu.csproj` and a build that violates the licence
would otherwise succeed in silence.

## Prior art

**[steamshim](https://github.com/icculus/steamshim)** by Ryan C. Gordon solves
exactly this problem the same way, for C and C++ games, under the zlib licence.
Its design is the design here and this licence is its licence.

None of its *code* is here: both halves of steamshim are C, both halves of this
are C#, and its parent process launches your game rather than the other way
round — which would put a console process in front of a WPF window and mean the
DRM-free build had to launch differently from the Steam one. What was worth taking
was the argument, which is the load-bearing part.

## The protocol

One command per line, UTF-8, `\n`. Space-delimited, which is safe because Steam's
API names are `[A-Za-z0-9_]` by convention — see
[../STEAM-ACHIEVEMENTS.md](../STEAM-ACHIEVEMENTS.md) §2.1. Both ends validate
anyway.

**Game → shim**

| Line | Effect |
|---|---|
| `stat <name> <int>` | `SetStatInt32`. In memory until a flush. |
| `ach <name>` | `SetAchievement`. In memory, idempotent. |
| `prog <name> <cur> <max>` | `IndicateAchievementProgress`. A toast, stores nothing. |
| `get <name>` | `GetAchievement`. Answered with `is`. |
| `dlc <appid>` | `BIsDlcInstalled`. Answered with `owns`. |
| `flush` | `StoreStats`. The expensive, rate-limited one. |
| *(closing stdin)* | `SteamAPI_Shutdown` and exit. |

**Shim → game**

| Line | Meaning |
|---|---|
| `up` | Steam is up and `ISteamUserStats` resolved. Sent once. |
| `down <reason>` | It is not, and why. Sent once, then the shim exits. |
| `is <name> <0\|1>` | The answer to a `get`. |
| `owns <appid> <0\|1>` | The answer to a `dlc`. |

Unknown verbs are ignored rather than refused: the two halves ship together and
always agree, so an unknown verb means a mismatched pair of binaries, and refusing
to run would turn a cosmetic problem into a dead achievement system.

### Streams

**The protocol is on stdout. Steamworks writes its own chatter to stderr** — the
breakpad AppID line, the cached Steam ID — which is why it is on stdout and not
the other way round. Verified by running the shim with each stream discarded in
turn.

The game therefore leaves stderr *unredirected*, so Valve talks into an invalid
handle and is swallowed. Redirecting it would hand the shim a pipe nobody drains,
and Steamworks would wedge on a full buffer the moment it had more than four
kilobytes to say. Do not redirect stderr.

## What this costs

**The Steam overlay.** Steam hooks the process that initialised the API, and that
is now a windowless console program, so `Shift+Tab` inside ngu is gone and so are
Valve's own achievement toasts — and with them `ActivateGameOverlayToStore`,
which is why a paid pack's store link is a plain web address opened in the
browser rather than an overlay call. See [../DLC.md](../DLC.md).

Both are close to free to give up here. WPF renders through DWM rather than a
swapchain the overlay knows how to hook, so it is doubtful the overlay ever worked
in this game — that is worth confirming once there is a real AppID rather than
Spacewar — and the game draws [its own achievement toasts](../ACHIEVEMENTS.md)
regardless. Nothing else in ngu wants the overlay: there is no store, no
screenshot flow, no friend invite.

**Not** affected: achievements, stats, and Steam Cloud. Auto-Cloud is configured
entirely on the partner site against `%APPDATA%\ngu`, with no code in either
process — see [../STEAM-BUILD.md](../STEAM-BUILD.md).

## Building it

Handled by [`../steam/ship.ps1`](../steam/ship.ps1), which publishes it into the
depot beside the game. By hand:

```
dotnet publish shim/NguSteam.csproj -c Release -r win-x64 --self-contained true -o steam/content
```

It targets plain `net9.0` where the game targets `net9.0-windows`, so its runtime
is a strict subset of the one already published there and every framework DLL is a
byte-identical overwrite. The real cost of the second process on disk is its own
three files.

`steam_api64.dll` goes beside it, from the SDK — see `../STEAM-BUILD.md`. It ends
up in the same folder as `ngu.exe`, which is mere aggregation on a medium and not
a combined work: what matters is that nothing in the game binary names it.

## Rules for whoever touches this next

1. **Never add a `DllImport` to the game.** Not to `Steam.cs`, not anywhere. The
   whole structure is one careless P/Invoke away from being decorative.
2. **Never delete `<Compile Remove="shim\**" />` from `Ngu.csproj`.** Default
   globbing would compile `Program.cs` straight back into the game, and it would
   build clean.
3. **Never reference this project from `Ngu.csproj`.** A `ProjectReference` is a
   combined work no matter how the code is arranged.
4. **Keep the protocol stupid.** Text in, text out. See above for why.
5. **This directory stays zlib.** If it ever becomes GPL it can no longer link
   Steamworks, and the problem comes straight back.
