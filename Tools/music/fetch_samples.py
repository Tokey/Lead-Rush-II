"""Fetches the recorded sounds of the instrument kits: only libraries with a CC0 (public domain) licence, only the files make_kit.py uses.

py fetch_samples.py [library ...]   writes to <repo>/_Local/AudioSources/music_samples/<library>/ (not in git), with the licence text of each
"""
import concurrent.futures as cf
import json
import os
import re
import sys
import urllib.parse
import urllib.request

from kit_file import SAMPLES

UA = {'User-Agent': 'Mozilla/5.0 (compatible; sample-fetch/1.0)'}

# library folder: (repository, licence as stated there, patterns of the files)
LIBS = {
    'vsco2ce': ('sgossner/VSCO-2-CE', 'CC0 1.0', [
        r'Strings/Cello Section/susvib/susvib_.*_v3_1\.wav', r'Strings/Cello Section/spic/.*\.wav',
        r'Strings/Viola Section/susvib/.*_v2_1\.wav', r'Strings/Viola Section/spic/.*\.wav',
        r'Strings/Violin Section/susVib/.*_v2\.wav', r'Strings/Violin Section/Spic/.*\.wav',
        r'Strings/Solo Contrabass/SusVib/.*_v3_rr1\.wav', r'Strings/Solo Contrabass/Spic/.*\.wav',
        r'Brass/F Horn/sus/.*_v[234]_1\.wav', r'Brass/F Horn/stac/.*_v[23]_rr[12]\.wav',
        r'Brass/Tenor Trombone/sus/.*_v[23]_1\.wav', r'Brass/Tenor Trombone/stac/.*_v[34]_r+[12]\.wav',
        r'Brass/Tuba/sus/.*_v[23]_rr1_Mid\.wav', r'Brass/Tuba/stac/.*_v2_rr[1-4]_Sum\.wav',
    ]),
    'vcsl': ('sgossner/VCSL', 'CC0 1.0', [
        r'Idiophones/Struck Idiophones/(Anvil|Brake Drum|Claps|Slapstick)/.*\.wav',
        r'Idiophones/Struck Idiophones/Shaker, Large/.*\.wav', r'Idiophones/Struck Idiophones/Shaker, Small/Mid_Shaker(Double|High|Low).*\.wav',
        r'Idiophones/Struck Idiophones/Gong 1/gong_(2_f|f|fff|mf|scrape_mf)\.wav',
        r'Idiophones/Struck Idiophones/Suspended Cymbal 1/susCymb1_(cresc|bow|scrape).*\.wav',
        r'Idiophones/Struck Idiophones/Suspended Cymbal 2/susCymb2_(cresc|bowed|scrape).*\.wav',
        r'Idiophones/Struck Idiophones/Clash Cymbals 1/cymbal_crash1_(ff|mf|short).*\.wav',
        r'Membranophones/Struck Membranophones/Bass Drum 1/.*_v[57]_.*\.wav',
        r'Membranophones/Struck Membranophones/Bass Drum 2/bassdrum_(hit_(f|ff|mf\d|mp\d)|rub\d+|cresc_\w+)\.wav',
        r'Membranophones/Struck Membranophones/Frame Drum/HDrum[LS]_Hit(Muted)?_v.*\.wav',
        r'Membranophones/Struck Membranophones/Tom 2/(Mallet|Stick)/TomL_Hit[MS]_v[34]_.*\.wav', r'Membranophones/Struck Membranophones/Tom [12]/Tom[HL]_rim.*\.wav',
        r'Membranophones/Struck Membranophones/Tom 1/(Mallet|Stick)/TomH_Hit[MS]_v[34]_.*\.wav',
        r'Membranophones/Other Membranophones/Ocean Drum/.*\.wav',
    ]),
    'bigrusty': ('sfzinstruments/karoryfer.big-rusty-drums', 'CC0 1.0', [
        r'Samples/kick_24/kick/(kick|oh|sn)/k_vl(5|9|12|14)_rr\d\.flac', r'Samples/kick_24_nodamp/kick/(kick|oh|sn)/k_nodamp_vl(2|4|6)_rr\d\.flac',
        r'Samples/snare_14/center/(top|btm|oh)/sn_center_vl(3|6|8|10)_rr\d\.flac', r'Samples/snare_14/rimshot/(top|btm|oh)/sn_rims_vl(2|4|6)_rr\d\.flac',
        r'Samples/snare_14/tcenter/(top|btm|oh)/sn_tall_vl(2|4|6)_rr\d\.flac', r'Samples/snare_14/sidestick/(top|oh)/sn_ss_vl(2|4)_rr\d\.flac',
        r'Samples/snare_14/pcenter/(top|btm|oh)/sn_prep_vl(3|5|7)_rr\d\.flac',
        r'Samples/snare_14/sc/(top|oh)/sn_sc_vl4_rr\d\.flac', r'Samples/kick_24/(rc|sc)/(cl|oh)/k_.._vl(3|4|5)_rr\d\.flac',
        r'Samples/tom_14/center/(cl|oh|sn)/t14_vl(2|4|6)_rr\d\.flac', r'Samples/tom_15/center/(cl|oh|sn)/t15_vl(3|5|7)_rr\d\.flac',
        r'Samples/tom_18/center/(cl|oh|sn)/t18_vl(3|6|8)_rr\d\.flac', r'Samples/tom_22/center/(cl|oh|sn)/t22_vl(3|5|7)_rr\d\.flac',
        r'Samples/tom_18/mallet/(cl|oh|sn)/t18_m_vl(3|5|7)_rr\d\.flac', r'Samples/tom_22/mallet/(cl|oh|sn)/t22_m_vl(3|5|7)_rr\d\.flac',
        r'Samples/hihat_14/tc/(cl|oh)/ht_tc_vl(2|4|6|8)_rr\d\.flac', r'Samples/hihat_14/cl/(cl|oh)/ht_cl_vl(2|4|6)_rr\d\.flac',
        r'Samples/hihat_14/(qo|ho)/(cl|oh)/ht_.o_vl(2|4)_rr\d\.flac', r'Samples/hihat_14/open/(cl|oh)/ht_open_vl(2|4|6)_rr\d\.flac',
        r'Samples/ride_22/rd/(cl|oh)/rd_vl(3|6|9)_rr\d\.flac', r'Samples/ride_22/bl/(cl|oh)/rd_bl_vl(2|4)_rr\d\.flac',
        r'Samples/crash_17/cr/oh/cr_vl(3|5)_rr\d\.flac', r'Samples/crash_sizzle_17/cr/oh/crs_vl(4|6)_rr\d\.flac',
        r'Samples/china_18/cn/oh/cn_vl(3|5)_rr\d\.flac', r'Samples/stack_3_layer/(ed|mid)/(cl|oh)/st_.*_vl(2|4|6)_rr\d\.flac',
    ]),
    'frankensnare': ('sfzinstruments/karoryfer.frankensnare', 'CC0 1.0', [
        r'Samples/(14a|14t|16|20m)_(basic|tight)/(top|btm|oh)/sn_vl\d+_rr\d\.flac', r'Samples/14a_rimshot/(top|btm|oh)/.*\.flac', r'Samples/xtra_claps/.*\.flac',
    ]),
    'growlybass': ('sfzinstruments/karoryfer.growlybass', 'CC0 1.0', [r'sustain/.*_(f|ff)_rr\d\.wav', r'staccato/.*\.wav', r'scrape/.*\.wav']),
    'guitars': ('sfzinstruments/karoryfer.black-and-green-guitars', 'CC0 1.0', [r'Samples/(black|green)/stac/.*\.wav', r'Samples/(black|green)/ord/twang_[a-g]b?[3-7]_f_rr\d\.wav']),
    'stringcyborgs': ('sfzinstruments/karoryfer.string-cyborgs', 'CC0 1.0', [r'Samples/(ironface|blackheart)/(?!singlecycle|.*single_cycle).*\.wav']),
}


def get(url, path=None):
    q = urllib.request.Request(url, headers=UA)
    with urllib.request.urlopen(q, timeout=60) as r:
        d = r.read()
    if path is None:
        return d
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path + '.part', 'wb') as f:
        f.write(d)
    os.replace(path + '.part', path)
    return len(d)


def fetch(lib, listing=None):
    repo, lic, pats = LIBS[lib]
    home = os.path.join(SAMPLES, lib)
    os.makedirs(home, exist_ok=True)
    if listing:
        with open(listing, encoding='utf-8') as f:
            t = json.load(f)
    else:
        t = json.loads(get(f'https://api.github.com/repos/{repo}/git/trees/HEAD?recursive=1'))
    files = [(x['path'], x.get('size', 0)) for x in t['tree'] if x['type'] == 'blob']
    want = [(p, s) for p, s in files if any(re.fullmatch(q, p) for q in pats)]
    lic_files = [p for p, _ in files if re.fullmatch(r'(?i)(licen[sc]e|readme)(\.\w+)?', p)]
    todo = [(p, s) for p, s in want if not (os.path.exists(os.path.join(home, p)) and os.path.getsize(os.path.join(home, p)) == s)]
    print(f'{lib}: {len(want)} files, {sum(s for _, s in want) / 1e6:.0f} MB, to fetch {len(todo)}', flush=True)
    raw = lambda p: f'https://raw.githubusercontent.com/{repo}/HEAD/' + urllib.parse.quote(p)
    for p in lic_files:
        get(raw(p), os.path.join(home, p))
    bad = []
    with cf.ThreadPoolExecutor(8) as ex:
        jobs = {ex.submit(get, raw(p), os.path.join(home, p)): p for p, _ in todo}
        for j in cf.as_completed(jobs):
            if j.exception():
                bad.append((jobs[j], str(j.exception())))
    print(f'{lib}: done, {len(bad)} failed', bad[:3], flush=True)


if __name__ == '__main__':
    for a in sys.argv[1:] or LIBS:
        fetch(a)
