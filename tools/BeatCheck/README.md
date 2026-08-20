# BeatCheck

Proves that [`Beat.cs`](../../Beat.cs), [`Onset.cs`](../../Onset.cs) and
[`Fft.cs`](../../Fft.cs) still behave like the C++ they were ported from.

The tracker is a port of [BTrack](https://github.com/adamstark/BTrack) by Adam
Stark, Matthew Davies and Mark Plumbley — GPL-3, like this game. A port is only
worth having if it can be shown to agree with its original, so this drives both
with identical input and diffs them hop by hop.

## What it checks

`beatcheck --fft` checks the hand-written transform against a direct one, which
is the entire justification for having written it by hand.

`beatcheck <signal.f64>` prints a CSV of `hop,odf,cumulative,tempo,beat` — the
same columns, in the same order and precision, as `harness.cpp` does from the
C++ side.

## Running it

```
python signals.py
dotnet run --project . -- --fft
dotnet run --project . -- clicks.f64 > cs-clicks.csv
```

For the C++ side, which is what makes this a check rather than a recording:

1. `git clone https://github.com/adamstark/BTrack`, and build `libsamplerate`
   somewhere it can find. **Build outside a deep path** — MSVC fails on the
   agent scratchpad's path length, which reads as a broken compiler.
2. BTrack does not compile under MSVC as it stands. It needs `_USE_MATH_DEFINES`
   before `<cmath>`, and its six variable-length arrays — a GCC extension —
   replaced with `std::vector`. Neither changes a number.
3. Build with `-Dkiss_fft_scalar=double`. Kiss FFT defaults to single precision,
   which would floor the comparison at float epsilon and hide real errors in
   the noise.
4. Drop in `harness.cpp`, link it against `BTrack`, and run it on the same
   `.f64` files.

## What "passing" means

Beat positions must be **identical**. The numbers only need to be close, and how
close was itself measured: building the reference at single and at double
precision moves the onset function by 2.7e-05 relative and does not move a
single beat, so the algorithm is insensitive well past any difference a faithful
port can introduce.

Last run, against the C++ built at double precision with the same identity
resampling:

| signal | beats | identical | onset function | cumulative score |
| ------ | ----: | --------- | -------------- | ---------------- |
| clicks |    39 | yes       | 2.2e-16        | 1.4e-16          |
| drums  |    42 | yes       | 3.9e-12        | 8.5e-13          |
| noise  |    15 | yes       | 4.1e-16        | 4.5e-16          |

## The one deliberate difference

BTrack resamples its onset history to 512 points before estimating tempo, using
libsamplerate at `SRC_SINC_BEST_QUALITY` — **including when the ratio is exactly
1.0**, which it is at the hop size this game uses. That is not a copy: measured,
it moves an impulse by up to 0.07 of full scale. It looks like an oversight, and
reproducing it would mean shipping a resampling library to slightly blur a curve.

`Beat.Resample` copies instead. The cost of that was measured rather than
assumed, against stock BTrack:

| signal | effect                                              |
| ------ | --------------------------------------------------- |
| drums  | no change at all                                     |
| clicks | 1 beat of 39 moves by 3 hops (35 ms)                 |
| noise  | scattered, and meaningless — noise has no beat       |

On music it makes no difference. If that ever needs closing, the honest fix is a
windowed-sinc resample in `Beat.Resample`, not a dependency.
