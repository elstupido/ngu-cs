#!/usr/bin/env python3
"""Validator for data/named-numbers.json against the rules in NAMED-NUMBERS.md.

Stdlib only. Exit 0 = clean. Errors fail; warnings do not.
Usage: python data/validate.py [path-to-json]
"""
import json
import math
import re
import sys
from pathlib import Path

sys.set_int_max_str_digits(2_000_000)  # 10^100000 has more digits than the CPython default cap

HERE = Path(__file__).parent
KINDS = {"unit", "landmark", "indefinite"}
ATTESTATIONS = {"standard", "historical", "regional", "informal", "contested"}
ID_RE = re.compile(r"^[a-z0-9]+(-[a-z0-9]+)*$")
INT_RE = re.compile(r"^-?[0-9]+$")
DEC_RE = re.compile(r"^-?[0-9]+(\.[0-9]+)?$")
REQUIRED = ["id", "name", "aliases", "script", "value", "magnitude10", "kind",
            "system", "language", "era", "attestation", "source", "conflicts", "notes"]
VALUE_FIELDS = ["mantissa", "base", "exponent", "expression", "magnitude_hint"]

errors, warnings = [], []


def err(msg): errors.append(msg)
def warn(msg): warnings.append(msg)


def no_floats(x):
    """json.load hook target: floats are banned outright."""
    raise ValueError(f"float literal in JSON: {x}")


def expected_magnitude10(v):
    """floor(log10(mantissa * base^exponent)) or None if not computable."""
    if v["base"] is None or v["exponent"] is None:
        return None
    base, exp = v["base"], int(v["exponent"])
    if exp < 0:
        return None  # sub-unity (small SI prefixes); magnitude10 left null
    mant = v["mantissa"]
    if base == 10 and mant is None:
        return exp
    if exp <= 500_000:  # exact integer math
        n = base ** exp
        if mant is not None:
            # scale mantissa to an exact integer
            whole, _, frac = mant.partition(".")
            n = n * int(whole + frac)
            digits = len(str(n)) - 1 - len(frac)
        else:
            digits = len(str(n)) - 1
        return digits
    # too big for exact: log10, with a guard band for float error
    lg = exp * math.log10(base) + (math.log10(float(mant)) if mant else 0.0)
    if abs(lg - round(lg)) < 1e-6:
        return None  # boundary-ambiguous; skip the check
    return math.floor(lg)


def check_entry(i, e):
    tag = e.get("id", f"[{i}]") if isinstance(e, dict) else f"[{i}]"
    if not isinstance(e, dict):
        return err(f"{tag}: entry is not an object")
    for k in REQUIRED:
        if k not in e:
            err(f"{tag}: missing field '{k}'")
    extra = set(e) - set(REQUIRED)
    if extra:
        err(f"{tag}: unknown fields {sorted(extra)}")
    if not (isinstance(e.get("id"), str) and ID_RE.match(e["id"])):
        err(f"{tag}: id must be kebab-case")
    for k in ("name", "system", "language", "source"):
        if not (isinstance(e.get(k), str) and e[k].strip()):
            err(f"{tag}: '{k}' must be a non-empty string")
    for k in ("aliases", "conflicts"):
        v = e.get(k)
        if not (isinstance(v, list) and all(isinstance(s, str) for s in v)):
            err(f"{tag}: '{k}' must be a list of strings")
    for k in ("script", "era", "notes"):
        if not (e.get(k) is None or isinstance(e.get(k), str)):
            err(f"{tag}: '{k}' must be string or null")
    if e.get("kind") not in KINDS:
        err(f"{tag}: kind must be one of {sorted(KINDS)}")
    if e.get("attestation") not in ATTESTATIONS:
        err(f"{tag}: attestation must be one of {sorted(ATTESTATIONS)}")

    v = e.get("value")
    if not isinstance(v, dict) or set(v) != set(VALUE_FIELDS):
        return err(f"{tag}: value must have exactly the fields {VALUE_FIELDS}")
    if v["mantissa"] is not None and not (isinstance(v["mantissa"], str) and DEC_RE.match(v["mantissa"])):
        err(f"{tag}: value.mantissa must be a decimal string or null")
    if v["base"] is not None and not (isinstance(v["base"], int) and v["base"] >= 2):
        err(f"{tag}: value.base must be an int >= 2 or null")
    if v["exponent"] is not None and not (isinstance(v["exponent"], str) and INT_RE.match(v["exponent"])):
        err(f"{tag}: value.exponent must be an integer string or null")
    for k in ("expression", "magnitude_hint"):
        if v[k] is not None and not (isinstance(v[k], str) and v[k].strip()):
            err(f"{tag}: value.{k} must be a non-empty string or null")

    positional = v["base"] is not None and v["exponent"] is not None
    if (v["base"] is None) != (v["exponent"] is None):
        err(f"{tag}: value.base and value.exponent must be set together")
    if e.get("kind") == "indefinite":
        if positional or v["expression"] is not None:
            err(f"{tag}: indefinite entries carry no value")
    else:
        if not positional and v["expression"] is None:
            err(f"{tag}: {e.get('kind')} entry needs base+exponent or expression")

    m10 = e.get("magnitude10")
    if m10 is not None and not (isinstance(m10, str) and INT_RE.match(m10)):
        err(f"{tag}: magnitude10 must be an integer string or null")
    elif isinstance(m10, str) and positional:
        want = expected_magnitude10(v)
        if want is not None and int(m10) != want:
            err(f"{tag}: magnitude10 is {m10}, computed {want}")
    if m10 is None and positional and (v["exponent"] and int(v["exponent"]) >= 0):
        err(f"{tag}: positional value but magnitude10 is null")


def main():
    path = Path(sys.argv[1]) if len(sys.argv) > 1 else HERE / "named-numbers.json"
    try:
        data = json.loads(path.read_text(encoding="utf-8"), parse_float=no_floats)
    except ValueError as ex:
        print(f"FAIL: {path.name}: {ex}")
        return 1
    if not isinstance(data, list):
        print("FAIL: top level must be an array")
        return 1

    for i, e in enumerate(data):
        check_entry(i, e)

    ids = [e.get("id") for e in data if isinstance(e, dict)]
    for dup in {x for x in ids if ids.count(x) > 1}:
        err(f"duplicate id: {dup}")
    seen = {}
    for e in data:
        if isinstance(e, dict) and isinstance(e.get("name"), str):
            key = (e["name"].lower(), e.get("system"))
            if key in seen:
                err(f"{e.get('id')}: duplicate (name, system) with {seen[key]}")
            seen[key] = e.get("id")

    idset = set(ids)
    for e in data:
        if not isinstance(e, dict):
            continue
        for c in e.get("conflicts") or []:
            if c not in idset:
                err(f"{e.get('id')}: conflicts references unknown id '{c}'")
            elif c == e.get("id"):
                err(f"{e.get('id')}: conflicts references itself")
        for c in e.get("conflicts") or []:
            other = next((o for o in data if isinstance(o, dict) and o.get("id") == c), None)
            if other and e.get("id") not in (other.get("conflicts") or []):
                warn(f"conflict not symmetric: {e.get('id')} -> {c}")

    mags = [(i, int(e["magnitude10"])) for i, e in enumerate(data)
            if isinstance(e, dict) and isinstance(e.get("magnitude10"), str)]
    for (i, a), (j, b) in zip(mags, mags[1:]):
        if b < a:
            err(f"sort order broken: [{j}] {data[j].get('id')} (m10={b}) after [{i}] {data[i].get('id')} (m10={a})")
    tail = False
    for e in data:
        if isinstance(e, dict):
            if e.get("magnitude10") is None:
                tail = True
            elif tail:
                err(f"{e.get('id')}: magnitude10-bearing entry after null-magnitude tail")
                break

    for w in warnings:
        print(f"warn: {w}")
    if errors:
        for m in errors:
            print(f"FAIL: {m}")
        print(f"\n{len(errors)} error(s), {len(warnings)} warning(s), {len(data)} entries")
        return 1
    print(f"OK: {len(data)} entries, {len(warnings)} warning(s)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
