"""One kit.json for every map and for the menu. They hold no copies: a file with a slash points into a palette (Score/<palette>/<file>)."""
import json
import os

from kit_file import BUILD, NAMES, OUT, dump_kit, lock, read_kit

ND, WM, RB, RU = 'nightdrive', 'warmachine', 'band', 'rust'

# the band: the same on every map, only the amplifier of the riff differs
BAND = {n: RB for n in 'kick kick2 snare snare2 bassSus bassPluck bassGrit leadA leadB arp strings scrape gtrMute gtrChord gtrNote'.split()}
RIFF = ('gtrMute', 'gtrChord', 'gtrNote')
# the drummer's cymbals and toms, the synth pulse, the drones: what is behind the band
BEHIND = {n: ND for n in 'tomL tomM tomH bigdrum metalA metalB hatC hatO ride shaker perc1 crash ostA ostB padDark riser downlift impact sub texture1 texture2 heartbeat'.split()}

# what a map does in its own way: name -> palette
MAPS = {
    # salt plant by the sea: open and wide
    'Saltworks': dict(padDark=WM, impact=WM),
    # abandoned blocks at night: the dark amplifier over a synth pulse
    'Deadsector': dict({n: RU for n in RIFF}, bigdrum=WM, impact=WM),
    # steel works: the dark amplifier, war drums, anvils
    'Foundry': dict({n: RU for n in RIFF}, tomL=WM, tomM=WM, tomH=WM, bigdrum=WM, metalA=WM, metalB=WM, crash=WM, impact=WM, padDark=WM),
    # training range: tight and dry
    'TestRange': dict(),
    # menu: the clean guitar over a drone
    'Menu': dict(tomL=WM, tomM=WM, tomH=WM, bigdrum=WM, padDark=WM, impact=WM),
}
# instruments no composer of this map asks for
WITHOUT = {'TestRange': ('metalA',), 'Menu': ('metalA',)}

# how much goes into the shared room and into the echo on dotted eighths (rock is close; only the tunes and the clean guitar are far)
SPACE = dict(gtrMute=(0.07, 0), gtrChord=(0.13, 0), gtrNote=(0.12, 0), leadA=(0.34, 0.26), leadB=(0.40, 0.34), arp=(0.42, 0.42), strings=(0.5, 0), scrape=(0.3, 0), ostA=(0.12, 0),
             snare=(0.20, 0), snare2=(0.24, 0))
# dB on top of the level in the palette, for all maps
TRIM = dict(gtrMute=2.0, gtrChord=2.5, gtrNote=2.0, kick=-0.5, kick2=-0.5, strings=-1.5, leadA=1.5, leadB=1.0)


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
    pal = {p: read_kit(p)['instruments'] for p in (ND, WM, RB, RU)}
    for m, d in MAPS.items():
        mine = own(m)
        source = {**BEHIND, **BAND, **d}
        out = {}
        for n in NAMES:
            if n in WITHOUT.get(m, ()) or (n not in source and n not in mine):
                continue
            out[n] = mine[n] if n in mine else point(pal[source[n]][n], source[n])
            out[n]['gain'] = round(out[n]['gain'] * 10 ** (TRIM.get(n, 0.0) / 20), 4)
            if n in SPACE:
                e = out[n]
                out[n] = dict([(k, v) for k, v in e.items() if k != 'samples'] + [('room', SPACE[n][0]), ('echo', SPACE[n][1]), ('samples', e['samples'])])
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
