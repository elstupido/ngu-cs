"""Test signals for the beat tracker, written as raw float64 mono at 44100.

Both the C# and the C++ harness read the same files, so any disagreement is
the code rather than the input.
"""

import math
import random
import struct

RATE = 44100


def write(name, samples):
    with open(name, "wb") as f:
        f.write(struct.pack("<%dd" % len(samples), *samples))
    print(f"{name}: {len(samples)} samples, {len(samples) / RATE:.1f}s")


def clicks(bpm=120, seconds=20):
    """An impulse train. The unambiguous case: if this does not lock, nothing will."""
    period = int(RATE * 60 / bpm)
    n = RATE * seconds
    out = [0.0] * n
    for i in range(0, n, period):
        out[i] = 1.0
    return out


def drums(bpm=128, seconds=20):
    """Kick, snare and hats. Broadband, and the case that actually matters."""
    beat = RATE * 60 / bpm
    n = RATE * seconds
    out = [0.0] * n
    rng = random.Random(20260820)

    def place(at, gen, length):
        start = int(at)
        for k in range(length):
            if start + k < n:
                out[start + k] += gen(k)

    step = 0
    t = 0.0
    while t < n:
        q = step % 8
        if q in (0, 6):
            place(t, lambda k: 0.9 * math.exp(-k / 2200.0) * math.sin(2 * math.pi * 58 * k / RATE), 6000)
        if q == 4:
            place(t, lambda k: 0.5 * math.exp(-k / 1400.0) * (math.sin(2 * math.pi * 190 * k / RATE) + rng.uniform(-1, 1)), 4000)
        place(t, lambda k: 0.22 * math.exp(-k / 250.0) * rng.uniform(-1, 1), 1200)
        step += 1
        t += beat / 2
    return out


def noise(seconds=8):
    """No beat to find. Must not produce NaN and must not crash."""
    rng = random.Random(1234567)
    return [rng.uniform(-0.5, 0.5) for _ in range(RATE * seconds)]


if __name__ == "__main__":
    write("clicks.f64", clicks())
    write("drums.f64", drums())
    write("noise.f64", noise())
