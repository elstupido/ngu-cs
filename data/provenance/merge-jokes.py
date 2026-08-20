#!/usr/bin/env python3
"""Merge joke-numbers workflow output (lanes + verifications) into data/joke-numbers.json."""
import json
import math
import re
import sys
from pathlib import Path

sys.set_int_max_str_digits(2_000_000)

RAW = Path(sys.argv[1])
OUT = Path(sys.argv[2])
LOG = Path(sys.argv[3])

result = json.load(open(RAW, encoding="utf-8"))
if "result" in result:
    result = result["result"]

ID_RE = re.compile(r"^[a-z0-9]+(-[a-z0-9]+)*$")
INT_RE = re.compile(r"^-?[0-9]+$")
log = []


def kebab(s):
    return re.sub(r"[^a-z0-9]+", "-", s.lower()).strip("-") or "unnamed"


def sanitize(v):
    """Same shape rules as the main registry merge."""
    if v.get("exponent") is None and v.get("expression"):
        return {"mantissa": None, "base": None, "exponent": None,
                "expression": v["expression"], "magnitude_hint": v.get("magnitude_hint")}
    if v.get("exponent") is None and v.get("mantissa"):
        m = v["mantissa"]
        digits = m.replace(".", "").lstrip("0")
        point = m.find(".")
        intlen = point if point >= 0 else len(m)
        norm = (digits[0] + "." + digits[1:]).rstrip("0").rstrip(".") if digits else "1"
        return {"mantissa": None if norm == "1" else norm, "base": 10, "exponent": str(intlen - 1),
                "expression": None, "magnitude_hint": v.get("magnitude_hint")}
    if v.get("exponent") is not None and not INT_RE.match(v["exponent"]):
        expr = f"{v.get('base') or 10}^({v['exponent']})"
        if v.get("mantissa"):
            expr = f"{v['mantissa']}*{expr}"
        return {"mantissa": None, "base": None, "exponent": None,
                "expression": v.get("expression") or expr, "magnitude_hint": v.get("magnitude_hint")}
    if v.get("mantissa") is not None and re.match(r"^1(\.0+)?$", v["mantissa"]):
        v = dict(v, mantissa=None)
    # a bare digit-string expression duplicating the positional value is noise
    if v.get("exponent") is not None and v.get("expression") and re.match(r"^[0-9]+$", v["expression"]):
        v = dict(v, expression=None)
    return v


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


# ---- collect entries across lanes ----
entries, byid, seenkey = [], {}, set()
for lane in result["lanes"]:
    for e in lane["entries"]:
        key = (e["name"].lower(), e["system"])
        if key in seenkey:
            continue
        seenkey.add(key)
        i = e["id"] if ID_RE.match(e.get("id") or "") else kebab(e["name"])
        if i in byid:
            i2 = f"{i}-{kebab(e['system'])}"
            n = 2
            while i2 in byid:
                i2 = f"{i}-{kebab(e['system'])}-{n}"
                n += 1
            i = i2
        ne = {"id": i, "name": e["name"], "aliases": e["aliases"], "script": e["script"],
              "value": sanitize(e["value"]), "magnitude10": None, "kind": e["kind"],
              "system": e["system"], "language": e["language"], "era": e["era"],
              "attestation": e["attestation"], "source": e["source"], "conflicts": [],
              "notes": e["notes"]}
        byid[i] = ne
        entries.append(ne)

# ---- apply verification issues ----
FIELDS = {"value", "kind", "attestation", "era", "script", "source", "system", "aliases", "name", "notes"}
skipped, removed = [], []
for v in result["verifications"]:
    for i in v["issues"]:
        e = byid.get(i["id"])
        if e is None or i["confidence"] not in ("certain", "likely"):
            skipped.append(i)
            continue
        fix = i["fix"]
        if fix == "REMOVE":
            removed.append(i["id"])
            byid.pop(i["id"], None)
            log.append(f"removed {i['id']}: {i['problem'][:120]}")
            continue
        try:
            fix = json.loads(fix)
        except (ValueError, TypeError):
            pass
        f = i["field"]
        if f == "value" and isinstance(fix, dict) and set(fix) == {"mantissa", "base", "exponent", "expression", "magnitude_hint"}:
            e["value"] = sanitize(fix)
        elif f == "aliases" and isinstance(fix, list):
            e["aliases"] = [str(a) for a in fix]
        elif f == "kind" and fix in ("unit", "landmark", "indefinite"):
            e["kind"] = fix
        elif f == "attestation" and fix in ("standard", "historical", "regional", "informal", "contested"):
            e["attestation"] = fix
        elif f in ("era", "script", "source", "system", "name", "notes") and isinstance(fix, str) and fix.strip():
            e[f] = fix
        else:
            skipped.append(i)
            continue
        log.append(f"fix: {i['id']}.{f} ({i['confidence']}) - {i['problem'][:100]}")
entries = [e for e in entries if e["id"] in byid]

# ---- curation pass (optional 4th arg): cross-lane duplicate merges + system relabels ----
if len(sys.argv) > 4:
    cur = json.load(open(sys.argv[4], encoding="utf-8"))
    for m in cur.get("merges", []):
        k = byid.get(m["keep"])
        if k is None:
            continue
        for rid in m["remove"]:
            r = byid.pop(rid, None)
            if r is None:
                continue
            for a in [r["name"]] + r["aliases"]:
                if a != k["name"] and a not in k["aliases"]:
                    k["aliases"].append(a)
            if k["script"] is None and r["script"]:
                k["script"] = r["script"]
            log.append(f"curation merge: {rid} -> {m['keep']} ({m.get('reason','')[:80]})")
    entries = [e for e in entries if e["id"] in byid]
    for s in cur.get("systems", []):
        if s["id"] in byid:
            byid[s["id"]]["system"] = s["system"]
            log.append(f"curation system: {s['id']} -> {s['system']}")

# ---- id cleanups: system slugs baked into ids make bad save keys ----
RENAMES = {
    "number-of-the-beast-666-biblical-numerology-adopted-into-recreational-math-trivia": "beast-number-math-trivia",
}
for old, new in RENAMES.items():
    if old in byid and new not in byid:
        byid[old]["id"] = new
        byid[new] = byid.pop(old)
        log.append(f"rename: {old} -> {new}")

# ---- normalize language labels (researchers mixed codes and names) ----
LANG = {"en": "English", "zh": "Chinese", "ja": "Japanese", "ko": "Korean", "ar": "Arabic",
        "he": "Hebrew", "sa": "Sanskrit", "th": "Thai", "it": "Italian", "de": "German",
        "fr": "French", "es": "Spanish", "ru": "Russian", "Chinese (Mandarin)": "Chinese"}
for e in entries:
    e["language"] = LANG.get(e["language"], e["language"])

# ---- conflicts within the joke file (same name-ish, different value) ----
def valkey(v):
    return (v.get("mantissa") or "1", v.get("base"), v.get("exponent"), v.get("expression"))


byname = {}
for e in entries:
    for n in {e["name"].lower()} | {a.lower() for a in e["aliases"] if len(a) >= 3}:
        byname.setdefault(n, []).append(e)
for group in byname.values():
    for a in group:
        for b in group:
            if a is not b and valkey(a["value"]) != valkey(b["value"]) and b["id"] not in a["conflicts"]:
                a["conflicts"].append(b["id"])
for e in entries:
    e["conflicts"] = sorted(set(e["conflicts"]))

# ---- magnitude10, sort, write ----
for e in entries:
    if e["kind"] == "indefinite":
        e["value"] = {"mantissa": None, "base": None, "exponent": None, "expression": None, "magnitude_hint": None}
        continue
    e["magnitude10"] = magnitude10(e["value"])

entries.sort(key=lambda e: (e["magnitude10"] is None,
                            int(e["magnitude10"]) if e["magnitude10"] else 0,
                            (e["value"]["mantissa"] or "1"), e["id"]))
OUT.write_text(json.dumps(entries, ensure_ascii=False, indent=1) + "\n", encoding="utf-8", newline="\n")
LOG.write_text("\n".join(log) + "\n\n# skipped/unapplied\n" +
               "\n".join(f"- {i['id']}.{i['field']} ({i['confidence']}): {i['problem'][:160]}" for i in skipped) + "\n",
               encoding="utf-8", newline="\n")
print(f"{len(entries)} entries ({len(removed)} removed by verifiers); "
      f"{len([l for l in log if l.startswith('fix')])} fixes, {len(skipped)} skipped")
