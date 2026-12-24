"""The pass tests of the gun at a wall (B354 follow-on) over the wall.tsv of a run of

    ... -lr2PresentDrive LR2_Foundry -lr2PairShots -lr2BodyAnim -lr2GunAtWall -lr2PairParts wall

Usage: py -3 Tools/anim/wall_report.py <wall.tsv or its folder> [--old <wall.tsv of the same run with -lr2NoReadyPose>]

Per step: the deepest the muzzle stood in the wall after 0.3 s, the hands off their grips, the fastest turn of the gun, rounds fired.
Limits: 1 cm in the wall when he neither aims nor fires, 10 mm off the grips, 600 deg/s, no round while blocked.
With --old the steps in the open must have the same poses. Exit code 1: a limit is broken.
"""
import argparse, csv, math, os, sys

SETTLE = 18                                   # frames: 0.3 s at 60 a second
IN_WALL_CM, HANDS_MM, TURN_DPS = 1.0, 10.0, 600.0
POSE = ('degrees', 'right', 'up', 'ahead', 'qx', 'qy', 'qz', 'qw')


def load(path):
    if os.path.isdir(path):
        path = os.path.join(path, 'wall.tsv')
    with open(path, newline='') as f:
        return list(csv.DictReader(f, delimiter='\t'))


def runs(rows):
    """One list for each step as it was run; a step that comes twice in a row is one."""
    out = []
    for r in rows:
        key = (r['who'], r['step'])
        if not out or out[-1][0] != key or int(r['frame']) == 0:
            out.append((key, []))
        out[-1][1].append(r)
    return out


def turn(a, b):
    d = abs(sum(float(a[k]) * float(b[k]) for k in ('qx', 'qy', 'qz', 'qw')))
    return math.degrees(2 * math.acos(min(1.0, d)))


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('tsv')
    ap.add_argument('--old')
    ap.add_argument('--fps', type=float, default=60.0)
    ap.add_argument('--no-block', action='store_true', help='a pistol (-lr2CheckSlot 1) is too short to be blocked when he leans')
    a = ap.parse_args()
    steps = runs(load(a.tsv))
    bad = []
    print(f"{'who':6}{'step':18}{'in wall cm':>11}{'hands mm':>10}{'deg/s':>8}{'pose':>6}{'blocked':>9}{'rounds':>8}")
    for (who, step), rows in steps:
        lively = 'aim' in step or 'fire' in step
        settled = rows[SETTLE:] or rows[-1:]
        deep = max(float(r['in_wall']) for r in settled)
        loose = max(float(r['hands']) for r in rows)
        fast = max((turn(x, y) * a.fps for x, y in zip(rows, rows[1:])), default=0.0)
        rounds = max(int(r.get('rounds') or 0) for r in rows)
        blocked = sum(int(r.get('blocked') or 0) for r in rows)
        weight = max(float(r.get('u') or 0) for r in rows)
        print(f'{who:6}{step:18}{deep:11.1f}{loose:10.1f}{fast:8.0f}{weight:6.2f}{blocked:9}{rounds:8}')
        if not lively and deep > IN_WALL_CM:
            bad.append(f'{who} {step}: muzzle {deep:.1f} cm in the wall')
        if loose > HANDS_MM:
            bad.append(f'{who} {step}: hands {loose:.1f} mm off the grips')
        if not lively and fast > TURN_DPS:
            bad.append(f'{who} {step}: the gun turns at {fast:.0f} deg/s')
        if rows and all(int(r.get('blocked') or 0) for r in rows) and rounds:
            bad.append(f'{who} {step}: {rounds} rounds while blocked')
    # a run in which nothing happened passes every limit above
    by_step = {}
    for (who, step), rows in steps:
        by_step.setdefault((who, step), []).extend(rows)
    if not any(float(r.get('u') or 0) > 0.5 for _, rows in steps for r in rows):
        bad.append('the ready pose never came in (no u above 0.5): is -lr2BodyAnim -lr2GunAtWall on?')
    for step, fires in (('open_aim_fire', True), ('near_aim_fire', True), ('touch_aim_fire', a.no_block), ('touch_fire_hip', a.no_block)):
        rows = by_step.get(('own', step))
        if not rows:
            bad.append(f'own {step}: not in the run')
            continue
        rounds = max(int(r.get('rounds') or 0) for r in rows)
        if fires and not rounds:
            bad.append(f'own {step}: no round fired')
        if not fires and (rounds or not all(int(r.get('blocked') or 0) for r in rows[SETTLE:])):
            bad.append(f'own {step}: not blocked ({rounds} rounds)')
    if a.old:
        old = runs(load(a.old))
        for key, rows in steps:
            if not key[1].startswith('open'):
                continue
            other = next((o for k, o in old if k == key), None)
            if other is None:
                bad.append(f'{key}: not in the old run')
                continue
            differ = max((abs(float(x[c]) - float(y[c])) for x, y in zip(rows, other) for c in POSE), default=0.0)
            print(f'{key[0]} {key[1]}: largest difference from the old run {differ:.5f}')
            if differ > 0.0:
                bad.append(f'{key[0]} {key[1]}: pose differs from the old run by {differ:.5f}')
    for line in bad:
        print('FAIL ' + line)
    print('PASS' if not bad else f'{len(bad)} failed')
    sys.exit(1 if bad else 0)


if __name__ == '__main__':
    main()
