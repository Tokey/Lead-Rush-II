"""Counts the shader states recorded by B319 trace runs and tells what a new run needs that the shipped lists do not have.

    py -3 -X utf8 Tools/pso_states.py <file> [<file> ...]                    one line per file, then all together
    py -3 -X utf8 Tools/pso_states.py --have <file> ... --run <file> ...     states of the runs that are not in the shipped files
    py -3 -X utf8 Tools/pso_states.py --merge <out> <file> ...               one file with the states of all (the one in StreamingAssets)

A state is a shader variant (shader, keywords, pass) with its vertex layout, render pass and render state, or a compute variant.
"""
import argparse
import json
from collections import Counter


def states(path):
    """Set of (name, key) of one *.graphicsstate file. The hashes inside a file are those of the content, so they compare between files."""
    with open(path, encoding="utf-8", errors="replace") as f:
        j = json.load(f)
    out = set()
    for e in j["m_VariantInfoMap"]:
        v = e["second"]
        name = v["shaderName"]
        key = (name, v["keywordNames"], v["subShaderIndex"], v["passIndex"])
        for g in v["graphicsStateInfoSet"]:
            out.add((name, key + (json.dumps(g, sort_keys=True),)))
    for e in j["m_ComputeVariantInfoMap"]:
        v = e["second"]
        out.add(("compute " + str(v.get("computeShaderName", v.get("shaderName", ""))), (json.dumps(v, sort_keys=True),)))
    return out


def merge(out, files):
    """The hashes are made of the content, so the same hash is the same thing in every file."""
    js = [json.load(open(f, encoding="utf-8")) for f in files]
    base = js[0]
    for part in ("m_VariantInfoMap", "m_VertexLayoutInfoMap", "m_RenderPassInfoMap", "m_RenderStateMap", "m_ComputeVariantInfoMap"):
        at = {}
        for j in js:
            for e in j[part]:
                k = json.dumps(e["first"], sort_keys=True)
                if k not in at:
                    at[k] = e
                elif part == "m_VariantInfoMap":
                    have = at[k]["second"]["graphicsStateInfoSet"]
                    seen = {json.dumps(g, sort_keys=True) for g in have}
                    have += [g for g in e["second"]["graphicsStateInfoSet"] if json.dumps(g, sort_keys=True) not in seen]
                elif json.dumps(at[k], sort_keys=True) != json.dumps(e, sort_keys=True):
                    raise SystemExit(f"{part}: the same hash with another content, not merged")
        base[part] = sorted(at.values(), key=lambda e: json.dumps(e["first"], sort_keys=True))
    with open(out, "w", encoding="utf-8", newline="\n") as f:
        json.dump(base, f, indent=1)


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("files", nargs="*")
    p.add_argument("--have", nargs="+", default=[])
    p.add_argument("--run", nargs="+", default=[])
    p.add_argument("--merge", metavar="OUT")
    a = p.parse_args()
    if a.merge:
        merge(a.merge, a.files)
        a.files.append(a.merge)
    if a.files:
        total = set()
        for f in a.files:
            s = states(f)
            fresh = len(s - total)
            total |= s
            print(f"{len(s):5d} states, {fresh:4d} new  {f}")
        print(f"{len(total):5d} together")
    if a.run:
        have = set().union(*(states(f) for f in a.have)) if a.have else set()
        run = set().union(*(states(f) for f in a.run))
        miss = run - have
        print(f"{len(run)} states in the runs, {len(run) - len(miss)} known, {len(miss)} missing ({100 * len(miss) / max(1, len(run)):.1f} %)")
        for name, n in Counter(m[0] for m in miss).most_common(20):
            print(f"  {n:4d}  {name}")


if __name__ == "__main__":
    main()
