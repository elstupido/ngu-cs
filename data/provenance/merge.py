#!/usr/bin/env python3
"""One-off merge: raw workflow results -> data/named-numbers.json (+ notes dump)."""
import json
import math
import re
import sys
from pathlib import Path

RAW = Path(sys.argv[1])
OUT = Path(sys.argv[2])
NOTES_OUT = Path(sys.argv[3])

raw = json.load(open(RAW, encoding="utf-8"))["result"]

ID_RE = re.compile(r"^[a-z0-9]+(-[a-z0-9]+)*$")


def kebab(s):
    s = re.sub(r"[^a-z0-9]+", "-", s.lower()).strip("-")
    return s or "unnamed"


def magnitude10(v):
    if v["base"] is None or v["exponent"] is None:
        return None
    exp = int(v["exponent"])
    if exp < 0:
        return None
    base, mant = v["base"], v["mantissa"]
    if base == 10 and mant is None:
        return v["exponent"]
    if exp <= 500_000:
        n = base ** exp
        if mant is not None:
            whole, _, frac = mant.partition(".")
            n = n * int(whole + frac)
            return str(len(str(n)) - 1 - len(frac))
        return str(len(str(n)) - 1)
    lg = exp * math.log10(base) + (math.log10(float(mant)) if mant else 0.0)
    if abs(lg - round(lg)) < 1e-6:
        return None
    return str(math.floor(lg))


def valkey(v):
    return (v.get("mantissa") or "1", v.get("base"), v.get("exponent"), v.get("expression"))


# researcher mistakes: Nahuatl vigesimal units came back with the plain value in
# `expression`; they are exact powers of 20, so record them in their natural base
VALUE_PATCHES = {
    "cempohualli": {"mantissa": None, "base": 20, "exponent": "1", "expression": None, "magnitude_hint": None},
    "tzontli":     {"mantissa": None, "base": 20, "exponent": "2", "expression": None, "magnitude_hint": None},
    "xiquipilli":  {"mantissa": None, "base": 20, "exponent": "3", "expression": None, "magnitude_hint": None},
}

entries, notes, seen = [], [], {}
for fam in raw:
    notes.append(f"## {fam['family']}\n\n{fam.get('notes', '')}\n")
    for e in fam["entries"]:
        key = (e["name"].lower(), e["system"])
        if key in seen:
            # same name+system twice: keep first, merge aliases, note the loss
            prev = seen[key]
            if valkey(prev["value"]) != valkey(e["value"]):
                prev.setdefault("_dupvals", []).append(e)
            for a in e.get("aliases", []):
                if a not in prev["aliases"]:
                    prev["aliases"].append(a)
            continue
        e["_family"] = fam["family"]
        seen[key] = e
        entries.append(e)

# fix/dedup ids
used = {}
for e in entries:
    i = e["id"] if ID_RE.match(e.get("id") or "") else kebab(e["name"])
    if i in used:
        i2 = f"{i}-{kebab(e['system'])}"
        n = 2
        while i2 in used:
            i2 = f"{i}-{kebab(e['system'])}-{n}"
            n += 1
        i = i2
    used[i] = e
    e["id"] = i

# conflicts: same lowercase name (or alias overlap), different value
byname = {}
for e in entries:
    # aliases shorter than 3 chars are symbols (G, GB, 兆) — not name collisions
    names = {e["name"].lower()} | {a.lower() for a in e["aliases"] if len(a) >= 3}
    for n in names:
        byname.setdefault(n, []).append(e)
for e in entries:
    e["conflicts"] = []
for group in byname.values():
    if len(group) < 2:
        continue
    for a in group:
        for b in group:
            if a is b or valkey(a["value"]) == valkey(b["value"]):
                continue
            if b["id"] not in a["conflicts"]:
                a["conflicts"].append(b["id"])

# finalize shape
final = []
dupval_notes = []
for e in entries:
    if e["id"] in VALUE_PATCHES:
        e["value"] = VALUE_PATCHES[e["id"]]
    v = e["value"]
    m10 = magnitude10(v)
    for d in e.pop("_dupvals", []):
        dupval_notes.append(f"- {e['id']}: duplicate (name,system) with differing value dropped: {json.dumps(valkey(d['value']))} (kept {json.dumps(valkey(v))}) — source {d.get('source')}")
    fam = e.pop("_family")
    final.append({
        "id": e["id"], "name": e["name"], "aliases": e["aliases"], "script": e["script"],
        "value": v, "magnitude10": m10, "kind": e["kind"], "system": e["system"],
        "language": e["language"], "era": e["era"], "attestation": e["attestation"],
        "source": e["source"], "conflicts": sorted(e["conflicts"]), "notes": e["notes"],
    })

final.sort(key=lambda e: (e["magnitude10"] is None, int(e["magnitude10"]) if e["magnitude10"] else 0, e["id"]))
OUT.write_text(json.dumps(final, ensure_ascii=False, indent=1) + "\n", encoding="utf-8", newline="\n")
NOTES_OUT.write_text("\n".join(notes) + "\n\n# Dropped duplicate values\n" + "\n".join(dupval_notes) + "\n", encoding="utf-8", newline="\n")
print(f"{len(final)} entries written; {len(dupval_notes)} dropped dup-values; conflicts on {sum(1 for e in final if e['conflicts'])} entries")
