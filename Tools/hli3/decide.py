"""When is profile B better than profile A (S3). One bench decides nothing: its run to run SD is several points.

The rule (HLI v3.1, one value per bench):
  1. at least 8 benches per arm, run in turns (A B A B ...), on one build and one calibration;
  2. B's mean is higher and a two-sided permutation test gives p < 0.05;
  3. the winner is run again, 8 new benches per arm, and passes point 2 again. Only then it ships.
"""
from __future__ import annotations

import numpy as np

MIN_BENCHES = 8
ALPHA = 0.05


def permutation_p(a, b, n: int = 20000, seed: int = 3) -> float:
    """Two-sided p of the difference of means under random relabelling of the benches."""
    a, b = np.asarray(a, float), np.asarray(b, float)
    x = np.r_[a, b]
    rng = np.random.default_rng(seed)
    order = np.argsort(rng.random((n, len(x))), axis=1)
    p = x[order]
    diff = p[:, len(a):].mean(axis=1) - p[:, :len(a)].mean(axis=1)
    return float((np.sum(np.abs(diff) >= abs(b.mean() - a.mean()) - 1e-12) + 1) / (n + 1))


def screen(a, b) -> dict:
    """One set of benches: 'too few', 'no difference shown', 'B higher' or 'B lower'."""
    a, b = [x for x in a if np.isfinite(x)], [x for x in b if np.isfinite(x)]
    if min(len(a), len(b)) < MIN_BENCHES:
        return {"verdict": "too few", "n": (len(a), len(b))}
    d, p = float(np.mean(b) - np.mean(a)), permutation_p(a, b)
    verdict = "no difference shown" if p >= ALPHA else ("B higher" if d > 0 else "B lower")
    return {"verdict": verdict, "diff": round(d, 2), "p": round(p, 4), "n": (len(a), len(b))}


def decide(a, b, confirm_a=(), confirm_b=()) -> str:
    """'ship B' only after the screening set and a new confirmation set both say B is higher."""
    first = screen(a, b)
    if first["verdict"] != "B higher":
        return f"keep A ({first})"
    second = screen(confirm_a, confirm_b)
    if second["verdict"] == "too few":
        return f"run B again before it ships: {MIN_BENCHES} new benches per arm ({first})"
    return f"ship B ({first}, again {second})" if second["verdict"] == "B higher" else f"keep A, not repeated ({second})"
