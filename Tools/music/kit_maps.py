"""One kit.json for every map and for the menu. They hold no copies: a file with a slash points into a palette (Score/<palette>/<file>)."""
import json
import os

from kit_file import BUILD, NAMES, OUT, dump_kit, lock, read_kit

ND, WM = 'nightdrive', 'warmachine'
TONAL = 'bassSus bassPluck bassGrit ostA ostB arp padDark padWarm strings brass leadA leadB stab sub'.split()

# which palette a name comes from; everything not named comes from 'base'
MAPS = {
    # salt plant by the sea: wide, wind and strings over an electric floor
    'Saltworks': dict(base=ND, wm='tomL tomM tomH bigdrum strings brass ostB perc2 impact padDark'.split(),
                      extra=['wm.ostA', 'wm.kick', 'nd.strings', 'nd.brass', 'nd.ostB']),
    # abandoned blocks at night: the electro palette nearly pure
    'Deadsector': dict(base=ND, wm='bigdrum strings impact'.split(),
                       extra=['wm.ostA', 'wm.ostB', 'wm.brass', 'nd.strings']),
    # steel works: the war palette with the gritty bass
    'Foundry': dict(base=WM, nd='bassGrit bassPluck leadA arp hatC hatO snare clap stab'.split(),
                    extra=['nd.ostA', 'nd.kick', 'nd.bassSus', 'nd.padWarm', 'wm.leadA']),
    # training range: lighter and drier, the drums and sequences in front
    'TestRange': dict(base=ND, wm='bigdrum strings tomL tomM tomH'.split(),
                      extra=['wm.ostA', 'wm.brass', 'nd.strings']),
    # menu: slow and dark, strings and big chords
    'Menu': dict(base=WM, nd='kick snare hatC hatO ride shaker bassSus bassPluck bassGrit padWarm arp ostA leadA leadB stab sub'.split(),
                 extra=['wm.ostA', 'nd.strings', 'nd.brass', 'wm.sub']),
}


# dB for the whole kit: measured on finished pieces, whole matches come out at about -17 LUFS
MASTER = dict(Saltworks=2.0, Deadsector=2.0, Foundry=2.0, TestRange=2.0, Menu=2.0)


def own(map_name):
    """Instruments made for this map alone (parts in the build folder), or nothing."""
    p = os.path.join(BUILD, map_name)
    out = {}
    if os.path.isdir(p):
        for f in os.listdir(p):
            if f.endswith('.json'):
                with open(os.path.join(p, f), encoding='utf-8') as fh:
                    out[f[:-5]] = json.load(fh)['entry']
    return out


def point(entry, palette):
    e = json.loads(json.dumps(entry))
    for s in e['samples']:
        s['file'] = palette + '/' + s['file']
    return e


def build_maps(gains=None):
    pal = {ND: read_kit(ND)['instruments'], WM: read_kit(WM)['instruments']}
    for m, d in MAPS.items():
        mine = own(m)
        other = ND if d['base'] == WM else WM
        swap = set(d.get('nd' if other == ND else 'wm', []))
        out = {}
        for n in NAMES:
            if n in mine:
                out[n] = mine[n]
                continue
            p = other if n in swap else d['base']
            if n in pal[p]:
                out[n] = point(pal[p][n], p)
        for e in d['extra']:
            pre, n = e.split('.')
            p = ND if pre == 'nd' else WM
            if n in pal[p]:
                out[e] = point(pal[p][n], p)
        for n, g in (gains or {}).get(m, {}).items():
            if n in out:
                out[n]['gain'] = round(out[n]['gain'] * 10 ** (g / 20), 4)
        with lock(m):
            os.makedirs(os.path.join(OUT, m), exist_ok=True)
            dump_kit(os.path.join(OUT, m, 'kit.json'), m, out, MASTER.get(m, 0.0))
        files = {}
        for e in out.values():
            for s in e['samples']:
                files[s['file']] = e
        print(f'{m}: {len(out)} instruments, {len(files)} files')


if __name__ == '__main__':
    build_maps()
