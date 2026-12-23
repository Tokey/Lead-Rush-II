"""Builds the instrument kits of the live score (LR2.Score): py make_kit.py [band|rust|nightdrive|warmachine|<map>|maps] [instrument ...]

Palettes: band (guitars, picked bass, live kick and snare: what the maps play), rust (the same guitars through a darker amplifier), night drive
(synth pulse, drones, cymbals, toms) and war machine (big drums, metal, brass), and one kit.json for every map that points into them. Recorded sounds are CC0 (fetch_samples.py, list in the notes), the rest is synthesis of this folder.
Output: <repo>/_Local/AudioSources/score_kits/Score/<kit>/ (kit.json, FLAC). check_kit.py measures it, `render pack` makes the files of the game.
Everything is seeded by its name: the same sources give the same kit again.
"""
import sys
import time

from kit_dsp import SR, bake_loop, eq, mtof, resample
from kit_file import Inst, rng_for, quiet
from kit_measure import f0, loud


# Memory: one map kit may hold 54 MB in the game. The mixer gives width and depth (pan, room), so these are kept as one channel, and what has
# nothing to say above 11 or 15 kHz gets a lower rate (one shots here, loops in their makers because the loop has to be whole samples).
# A single channel comes 3 dB lower out of each speaker than a pair: put back, so that the table of loudness stays true for the mix.
ONE = set('tomL tomM tomH bigdrum brass leadA leadB stab'.split())
RATE = dict(tomL=32000, tomM=32000, tomH=32000, bigdrum=32000, snare2=32000, riser=32000, downlift=24000, impact=32000)


# Air above the grit of steps (dB from 9 kHz on): the finished mix was 8 to 11 dB short of it.
AIR = dict(hatC=5, hatO=5, ride=5, shaker=4, crash=4, snare=2.5, snare2=2.5, clap=2.5)

# Room for the steps of an enemy (1.2 to 6 kHz): a wide dip in everything that plays for long and has teeth there.
DIP = dict(bassGrit=-6, bassPluck=-2.5, stab=-3, ostA=-2, ostB=-4, arp=-5, strings=-8, brass=-3, padWarm=-3, gtrMute=-6, gtrChord=-6, gtrNote=-6, leadA=-5, leadB=-2.5)


def slim(name, x, rate, loop):
    if name in DIP:
        x = eq(x, ('peak', 2800, DIP[name], 0.6), sr=rate)
    if name in AIR:
        x = eq(x, ('peak', 3200, -2.0, 0.8), ('high', 9000, AIR[name], 0.7), sr=rate)
    if name in ONE and getattr(x, 'ndim', 1) == 2:
        want = loud(x, rate, 0.3)
        x = x.mean(0)
        x = x * 10 ** ((want - loud(x, rate, 0.3)) / 20)      # notes lose unequally when two sides become one
    if loop is not None and name in DIP and loop[0] > 400:      # a filter after the loop was made: let both ends meet again
        x = bake_loop(x, loop[0], loop[1], min(loop[0] - 8, 2400))
    if loop is None and RATE.get(name, rate) < rate:
        x, rate = resample(x, rate, RATE[name]), RATE[name]
    return x, rate


def makers(kit):
    """name -> (maker, bus, mode, choke, release, loudness, window, low, high)"""
    import kit_drums
    import kit_fx
    import kit_orch
    import kit_rock
    import kit_synth
    drums = {'nightdrive': kit_drums.NIGHT, 'warmachine': kit_drums.WAR, 'band': kit_rock.DRUMS}.get(kit, {})
    out = {n: (fn, 'drums', 'oneshot', choke, None, lufs, 0.1, None, None) for n, (fn, lufs, choke) in drums.items()}
    for table in {'nightdrive': (kit_synth.NIGHT, kit_orch.NIGHT, kit_fx.NIGHT), 'warmachine': (kit_orch.WAR, kit_fx.WAR), 'band': (kit_rock.BAND,), 'rust': (kit_rock.RUST,)}.get(kit, (kit_fx.MAPS.get(kit, {}),)):
        for n, (fn, bus, mode, release, lufs, win, low, high) in table.items():
            out[n] = (fn, bus, mode, 0, release, lufs, win, low, high)
    return out


def build(kit, names=None):
    table = makers(kit)
    for n in names or table:
        fn, bus, mode, choke, release, lufs, win, low, high = table[n]
        t = time.time()
        inst = Inst(kit, n, bus, mode, choke, release, low, high)
        for s in fn(rng_for(kit, n)):
            if isinstance(s, dict):
                s['x'], s['rate'] = slim(n, s['x'], s['rate'], s.get('loop'))
                if bus != 'fx':      # what is left of a wrong pitch (a wave that is bent, a unison that leans) goes into the root
                    c, apart = f0(s['x'], float(mtof(s['root'])), s['rate'])
                    s['tune'] = c / 100 if 1.5 < abs(c) < 30 and apart < 20 else 0.0
                inst.add(**s)
            else:
                x, rate = slim(n, s[0], SR, None)
                inst.add(x, 60, vel=s[1], rr=s[2], rate=rate)
        inst.finish(lufs=lufs + (3.0 if n in ONE and kit not in ('band', 'rust') else 0.0), win=win, note=f'{time.time() - t:.0f} s')


if __name__ == '__main__':
    quiet()
    a = sys.argv[1:]
    if a and a[0] == 'maps':
        import kit_maps
        kit_maps.build_maps()
    else:
        for k in ([a[0]] if a else ['nightdrive', 'warmachine', 'band', 'rust']):
            build(k, a[1:])
        import kit_maps
        kit_maps.build_maps()
