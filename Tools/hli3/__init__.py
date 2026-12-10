"""HLI v3: Human-Likeness Index, version 3 (Dec 10 2026).

Modules
  data      discovery of human sessions and bot benches, CSV -> parquet cache, common-rate resampling
  features  every behaviour metric, per actor-segment (movement, look-around, aim, recoil, fire, engagement, ...)
  score     the HLI v3 equation, human calibration (leave-one-match-out) and the C2ST detector
  report    the match breakdown, charts and the iteration record

Run `py -3 Tools/hli3_eval.py --help` for the command line.
"""
