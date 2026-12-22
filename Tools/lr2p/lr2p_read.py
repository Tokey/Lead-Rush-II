"""B212: read and check an LR2P pose log (Pose_<idTag>.lr2p, see Assets/LR2/Runtime/World/LR2PoseFormat.cs).

Usage:  python -I Tools/lr2p/lr2p_read.py <Pose_X.lr2p> [--ticks Ticks_X.csv] [--json out.json]

Decodes every chunk (raw Deflate, CRC32, byte-plane unshuffle, then the delta against the previous sample: zigzag integer
difference of the float bits in version 2, XOR in version 1), so a clean run proves
the file is intact and decodable outside Unity. Prints per soldier: segments, transforms, samples, time span, sample
rate, compressed bytes per sample, compression ratio, root quaternion norm range. With --ticks it compares the logged
root position with the Ticks CSV position at the nearest tick (same match clock). Exit code 1: the file is cut short or
damaged, or the Ticks are not those of its match (another file name, no common times, or the soldiers stand elsewhere).
Needs numpy.
"""
import sys, json, struct, zlib, argparse, csv, bisect
import numpy as np

MAGIC = 0x5032524C
HEAD_WORDS = 17
# p95 of the distance between a pose and its tick. A match and its own Ticks: under 0.001 m; two matches: tens of metres.
# The file name does not tell them apart, two runs of the same bench write the same names
ROOT_LIMIT_M = 0.05


def read(path):
    b = open(path, 'rb').read()
    magic, ver = struct.unpack_from('<IH', b, 0)
    if magic != MAGIC:
        raise ValueError('not an LR2P file')
    hl, = struct.unpack_from('<i', b, 6)
    header = json.loads(b[10:10 + hl].decode('utf-8'))
    pos = 10 + hl
    actors = {}
    ended = False
    while pos < len(b):
        kind = b[pos]; pos += 1
        if kind == 255:
            ended = True
            break
        aid, seg = struct.unpack_from('<ii', b, pos); pos += 8
        a = actors.setdefault(aid, {'tables': {}, 'chunks': []})
        if kind == 1:
            n, = struct.unpack_from('<i', b, pos); pos += 4
            paths, parents = [], []
            for _ in range(n):
                ln, = struct.unpack_from('<H', b, pos); pos += 2
                paths.append(b[pos:pos + ln].decode('utf-8')); pos += ln
                pi, = struct.unpack_from('<i', b, pos); pos += 4
                parents.append(pi)
            a['tables'][seg] = {'paths': paths, 'parents': parents}
        elif kind == 2:
            frames, words, t0, t1, rawlen, complen, crc = struct.unpack_from('<iiffiiI', b, pos); pos += 28
            a['chunks'].append(dict(seg=seg, frames=frames, words=words, t0=t0, t1=t1, rawlen=rawlen, complen=complen, crc=crc,
                                    data=b[pos:pos + complen]))
            pos += complen
        else:
            raise ValueError(f'unknown record {kind} at {pos - 1}')
    header['_version'] = ver
    return header, actors, ended, len(b)


def decode(c, version=2):
    raw = zlib.decompress(c['data'], -15)
    if len(raw) != c['rawlen']:
        raise ValueError('short chunk')
    if (zlib.crc32(raw) & 0xFFFFFFFF) != c['crc']:
        raise ValueError('CRC mismatch')
    f, w = c['frames'], c['words']
    planes = np.frombuffer(raw, np.uint8).reshape(w, 4, f)        # word j, byte plane, frame
    u = (planes[:, 0, :].astype(np.uint32) | (planes[:, 1, :].astype(np.uint32) << 8)
         | (planes[:, 2, :].astype(np.uint32) << 16) | (planes[:, 3, :].astype(np.uint32) << 24)).T   # frames x words
    if version <= 1:
        return np.bitwise_xor.accumulate(u, axis=0)
    # version 2: zigzag-coded wrapping differences of the uint32 bits
    z = u.astype(np.int64)
    d = (z >> 1) ^ -(z & 1)
    d[0] = u[0]
    return (np.cumsum(d, axis=0) & 0xFFFFFFFF).astype(np.uint32)


def sample_times(path):
    """Match time of every logged pose (word 0 of a sample) per soldier, checking each chunk on the way.
    Returns (header, {actor id: float32 array}, complete)."""
    header, actors, ended, _ = read(path)
    times = {}
    for aid, act in actors.items():
        t = [decode(c, header['_version'])[:, 0].copy().view(np.float32) for c in act['chunks']]
        times[aid] = np.concatenate(t) if t else np.zeros(0, np.float32)
    return header, times, ended


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('pose')
    ap.add_argument('--ticks')
    ap.add_argument('--json')
    a = ap.parse_args()
    import os
    failed = False
    try:
        header, actors, ended, size = read(a.pose)
    except Exception as exc:
        print(f'ERROR: {exc}', file=sys.stderr)
        sys.exit(1)
    report = {'file': a.pose, 'bytes': size, 'complete': ended, 'version': header['_version'],
              'header': {k: v for k, v in header.items() if k not in ('frameLayout', '_version')}, 'actors': {}}
    roots = {}
    for aid, act in sorted(actors.items()):
        n_samples = sum(c['frames'] for c in act['chunks'])
        comp = sum(c['complen'] for c in act['chunks'])
        raw = sum(c['rawlen'] for c in act['chunks'])
        ts, rp, qn, flags = [], [], [], []
        for c in act['chunks']:
            try:
                d = decode(c, header['_version'])
            except Exception as exc:
                print(f'ERROR decoding actor {aid} seg {c["seg"]}: {exc}', file=sys.stderr)
                failed = True
                continue
            fl = d.view(np.float32)
            ts.append(fl[:, 0]); rp.append(fl[:, 1:4]); qn.append(np.linalg.norm(fl[:, 4:8], axis=1)); flags.append(d[:, 16])
        t = np.concatenate(ts) if ts else np.zeros(0)
        span = float(t.max() - t.min()) if len(t) > 1 else 0.0
        dt = np.diff(np.sort(t)) if len(t) > 1 else np.zeros(0)
        q = np.concatenate(qn) if qn else np.zeros(0)
        tr = {seg: len(tb['paths']) for seg, tb in act['tables'].items()}
        r = dict(segments=len(act['tables']), transforms=tr, samples=n_samples, span_s=round(span, 2),
                 rate_hz=round(n_samples / span, 1) if span > 0 else None,
                 dt_p50_ms=round(float(np.median(dt)) * 1000, 2) if len(dt) else None,
                 dt_max_ms=round(float(dt.max()) * 1000, 1) if len(dt) else None,
                 bytes_per_sample=round(comp / max(1, n_samples), 1), ratio=round(raw / max(1, comp), 2),
                 root_quat_norm=[round(float(q.min()), 5), round(float(q.max()), 5)] if len(q) else None,
                 alive_share=round(float(np.mean((np.concatenate(flags) & 1) != 0)), 3) if flags else None,
                 first_person_share=round(float(np.mean((np.concatenate(flags) & 4) != 0)), 3) if flags else None)
        report['actors'][aid] = r
        roots[aid] = (t, np.concatenate(rp) if rp else np.zeros((0, 3)))
        print(aid, r, flush=True)
    if a.ticks:
        want_ticks = header.get('ticksFile')
        got_ticks = os.path.basename(a.ticks)
        if want_ticks and want_ticks != got_ticks:
            print(f'ticksFile mismatch: pose header expects {want_ticks!r}, got {got_ticks!r}', file=sys.stderr)
            report['ticks_file_mismatch'] = {'expected': want_ticks, 'actual': got_ticks}
            failed = True
        rows = list(csv.DictReader(open(a.ticks, encoding='utf-8-sig')))
        cols = rows[0].keys() if rows else []
        tcol = next((c for c in ('t', 'time', 'match_time', 't_match') if c in cols), None)
        pcols = next(((x, y, z) for x, y, z in (('pos_x', 'pos_y', 'pos_z'), ('x', 'y', 'z'), ('px', 'py', 'pz')) if x in cols), None)
        idcol = 'participant_id' if 'participant_id' in cols else None
        problem = None
        if tcol and pcols and idcol:
            errs = []
            for aid, (t, rp) in roots.items():
                ticks = [(float(r[tcol]), [float(r[c]) for c in pcols]) for r in rows if r[idcol] == str(aid) and r[tcol] not in ('', None)]
                if not ticks or len(t) == 0:
                    continue
                ticks.sort()
                tt = [x[0] for x in ticks]
                for k in range(0, len(t), 10):
                    i = bisect.bisect_left(tt, float(t[k]))
                    # the pose's time is a float32 copy, so its tick can sit a hair before it as well as after
                    if i > 0 and (i == len(tt) or t[k] - tt[i - 1] < tt[i] - t[k]):
                        i -= 1
                    if abs(tt[i] - t[k]) < 0.004:
                        errs.append(float(np.linalg.norm(np.array(ticks[i][1]) - rp[k])))
            if errs:
                e = np.array(errs)
                report['ticks_root_pos_err_m'] = dict(n=len(e), p50=round(float(np.median(e)), 4), p95=round(float(np.percentile(e, 95)), 4))
                print('root position vs Ticks:', report['ticks_root_pos_err_m'])
                if report['ticks_root_pos_err_m']['p95'] > ROOT_LIMIT_M:
                    problem = f"these Ticks are of another match: the soldiers stand elsewhere (p95 {report['ticks_root_pos_err_m']['p95']} m)"
            else:
                problem = 'nothing to compare: no pose has a tick at its time'
        else:
            problem = f'the columns of the Ticks are not recognised: {list(cols)[:12]}'
        if problem:
            print(f'ERROR: {problem}', file=sys.stderr)
            report['ticks_problem'] = problem
            failed = True
    print('complete' if ended else 'NO END RECORD (truncated)', size, 'bytes')
    if a.json:
        json.dump(report, open(a.json, 'w'), indent=1)
    if not ended or failed:
        sys.exit(1)


if __name__ == '__main__':
    main()
