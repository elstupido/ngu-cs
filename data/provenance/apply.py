#!/usr/bin/env python3
"""Apply verification-workflow fixes + gapfill entries to data/named-numbers.json."""
import json
import math
import re
import sys
from pathlib import Path

sys.set_int_max_str_digits(2_000_000)

REG = Path("data/named-numbers.json")
OUT_LOG = Path(sys.argv[2])
raw = json.load(open(sys.argv[1], encoding="utf-8"))["result"]
entries = json.load(open(REG, encoding="utf-8"))
byid = {e["id"]: e for e in entries}
log = []

issues = list(raw["conflictAudit"]["issues"]) + list(raw["dupAudit"]["issues"])
for v in raw["verifications"]:
    issues += v["issues"]
apply_conf = {"certain", "likely"}

# ---- 1. duplicate removals (resolve chains, merge aliases) ----
dupmap = {}
for i in issues:
    if i["field"] == "duplicate-of" and i["confidence"] in apply_conf:
        if i["id"] in byid and i["fix"] in byid and i["id"] != i["fix"]:
            dupmap[i["id"]] = i["fix"]


def resolve(x, seen=None):
    seen = seen or set()
    while x in dupmap and x not in seen:
        seen.add(x)
        x = dupmap[x]
    return x


removed = {}
for rm in list(dupmap):
    keep = resolve(rm)
    if keep == rm or keep not in byid:
        continue
    k, r = byid[keep], byid.get(rm)
    if r is None:
        continue
    for a in [r["name"]] + r["aliases"]:
        if a != k["name"] and a not in k["aliases"]:
            k["aliases"].append(a)
    if k["script"] is None and r["script"]:
        k["script"] = r["script"]
    removed[rm] = keep
    del byid[rm]
    log.append(f"dup: removed {rm} -> kept {keep}")
entries = [e for e in entries if e["id"] in byid]

# ---- 2. field fixes ----
FIELDS = {"value", "conflicts", "kind", "attestation", "era", "script", "source", "system", "aliases", "name"}
skipped = []
for i in issues:
    f = i["field"]
    if f == "duplicate-of":
        continue
    if f not in FIELDS or i["confidence"] not in apply_conf:
        skipped.append(i)
        continue
    tid = removed.get(i["id"], i["id"])
    e = byid.get(tid)
    if e is None:
        skipped.append(i)
        continue
    fix = i["fix"]
    try:
        fix = json.loads(fix)
    except (ValueError, TypeError):
        pass
    if f == "value" and isinstance(fix, dict) and set(fix) == {"mantissa", "base", "exponent", "expression", "magnitude_hint"}:
        e["value"] = fix
    elif f == "conflicts" and isinstance(fix, list):
        e["conflicts"] = [str(c) for c in fix]
    elif f == "aliases" and isinstance(fix, list):
        e["aliases"] = [str(a) for a in fix]
    elif f == "kind" and fix in ("unit", "landmark", "indefinite"):
        e["kind"] = fix
    elif f == "attestation" and fix in ("standard", "historical", "regional", "informal", "contested"):
        e["attestation"] = fix
    elif f in ("era", "script", "source", "system", "name") and isinstance(fix, str) and fix.strip():
        if f == "name":
            log.append(f"NAME fix on {tid}: {e['name']!r} -> {fix!r} ({i['problem'][:80]})")
        e[f] = fix
    else:
        skipped.append(i)
        continue
    log.append(f"fix: {tid}.{f} ({i['confidence']}) - {i['problem'][:100]}")

# ---- 3. gapfill entries ----
ID_RE = re.compile(r"^[a-z0-9]+(-[a-z0-9]+)*$")


def kebab(s):
    return re.sub(r"[^a-z0-9]+", "-", s.lower()).strip("-") or "unnamed"


seenkey = {(e["name"].lower(), e["system"]) for e in entries}
added = 0
newids = []
for g in raw["gapEntries"]:
    for e in g["entries"]:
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
        v = e["value"]
        # a "base" alongside an expression is the notation's base, not a positional value
        if v.get("exponent") is None and v.get("expression"):
            v = {"mantissa": None, "base": None, "exponent": None,
                 "expression": v["expression"], "magnitude_hint": v.get("magnitude_hint")}
            e["value"] = v
        # a bare mantissa with no exponent is a plain number — normalize to mantissa*10^exp
        elif v.get("exponent") is None and v.get("mantissa"):
            digits = v["mantissa"].replace(".", "").lstrip("0")
            point = v["mantissa"].find(".")
            intlen = point if point >= 0 else len(v["mantissa"])
            norm = (digits[0] + "." + digits[1:]).rstrip("0").rstrip(".")
            v = {"mantissa": None if norm == "1" else norm, "base": 10, "exponent": str(intlen - 1),
                 "expression": None, "magnitude_hint": v.get("magnitude_hint")}
            e["value"] = v
            log.append(f"gap sanitize: {i} plain number normalized to {norm}x10^{intlen - 1}")
        # non-integer exponent means the researcher wrote an expression in the wrong slot
        if v.get("exponent") is not None and not re.match(r"^-?[0-9]+$", v["exponent"]):
            expr = f"{v.get('base') or 10}^({v['exponent']})"
            if v.get("mantissa"):
                expr = f"{v['mantissa']}*{expr}"
            v = {"mantissa": None, "base": None, "exponent": None,
                 "expression": v.get("expression") or expr,
                 "magnitude_hint": v.get("magnitude_hint")}
            e["value"] = v
            log.append(f"gap sanitize: {i} exponent moved to expression {expr!r}")
        ne = {"id": i, "name": e["name"], "aliases": e["aliases"], "script": e["script"],
              "value": e["value"], "magnitude10": None, "kind": e["kind"], "system": e["system"],
              "language": e["language"], "era": e["era"], "attestation": e["attestation"],
              "source": e["source"], "conflicts": [], "notes": e["notes"]}
        byid[i] = ne
        entries.append(ne)
        newids.append(i)
        added += 1


# ---- 4. conflicts hygiene: remap removed, drop dangling, wire new entries, symmetrize ----
def valkey(v):
    return (v.get("mantissa") or "1", v.get("base"), v.get("exponent"), v.get("expression"))


byname = {}
for e in entries:
    names = {e["name"].lower()} | {a.lower() for a in e["aliases"] if len(a) >= 3}
    for n in names:
        byname.setdefault(n, []).append(e)
for i in newids:
    e = byid[i]
    for n in {e["name"].lower()} | {a.lower() for a in e["aliases"] if len(a) >= 3}:
        for o in byname.get(n, []):
            if o is not e and valkey(o["value"]) != valkey(e["value"]):
                if o["id"] not in e["conflicts"]:
                    e["conflicts"].append(o["id"])

for e in entries:
    e["conflicts"] = sorted({removed.get(c, c) for c in e["conflicts"]
                             if removed.get(c, c) in byid and removed.get(c, c) != e["id"]})
for e in entries:
    for c in e["conflicts"]:
        o = byid[c]
        if e["id"] not in o["conflicts"]:
            o["conflicts"] = sorted(o["conflicts"] + [e["id"]])


# ---- 5. magnitude10 + sort + write ----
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


bad = []
for e in entries:
    v = e["value"]
    if v.get("mantissa") is not None and re.match(r"^1(\.0+)?$", v["mantissa"]):
        v["mantissa"] = None
    if e["kind"] == "indefinite":
        e["value"] = {"mantissa": None, "base": None, "exponent": None, "expression": None, "magnitude_hint": None}
        e["magnitude10"] = None
        continue
    if (v["base"] is None) != (v["exponent"] is None):
        bad.append(e["id"])
        continue
    try:
        e["magnitude10"] = magnitude10(v)
    except ValueError:
        bad.append(e["id"])
        continue
    if e["magnitude10"] is None and v["base"] is None and v["expression"] is None:
        bad.append(e["id"])

if bad:
    print("MALFORMED (need manual fix):")
    for b in bad:
        print(" ", b, json.dumps(byid[b]["value"]))

entries.sort(key=lambda e: (e["magnitude10"] is None, int(e["magnitude10"]) if e["magnitude10"] else 0, e["id"]))
REG.write_text(json.dumps(entries, ensure_ascii=False, indent=1) + "\n", encoding="utf-8", newline="\n")
OUT_LOG.write_text("\n".join(log) + "\n\n# skipped/unapplied issues\n" +
                   "\n".join(f"- {i['id']}.{i['field']} ({i['confidence']}): {i['problem'][:160]} | fix: {str(i['fix'])[:120]}" for i in skipped) + "\n",
                   encoding="utf-8", newline="\n")
print(f"{len(entries)} entries ({len(removed)} dups removed, {added} gap entries added); "
      f"{len([l for l in log if l.startswith('fix')])} fixes applied, {len(skipped)} skipped; {len(bad)} malformed")
