"""B302 / hud27: the grenade of hud24 blended with a recorded blast, and louder.

User 12-18 05:5x: "blend the grenade with one of the explosiion sfx i sernt earlier.... have both be louder". The two
Pixabay files the user sent (416962, 416955) cannot be fetched by a tool (the site refuses automated downloads), so the
blend uses two public-domain (CC0) blasts from Freesound until the user saves one of theirs:
  752630  modusmogulus, "Explosion And Schrapnel Fly-by" (recorded with a Zoom H4n Pro)
  516914  Kinoton, "Explosion, Medium Blast" (medium distance, long reverb)
The front stays the hud24 grenade (the two charges the user liked, _Local/AudioSources/grenade_hud24/body); the blast
comes in under it, lined up on the hit, for weight and a roll of about 3 s. Takes alternate between the two blasts.
The echo clips (grenade_hud24/echo) are 3 dB louder. Loudness from the soft saturation of hud24 (tanh); a look-ahead limiter holds the peaks at -1 dB.

  python -E -P Tools/audio_grenade_blend.py <_Local/AudioSources> <Assets/LR2/Audio/Common>
To use another blast (for example one of the user's Pixabay files), pass it as a third argument: every take uses it.
"""
import sys, os
import numpy as np, soundfile as sf
from scipy.signal import resample_poly
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from audio_svd_web import load, limit, band, SR, rms_db

def onset(x, frac=0.2):
    a = np.abs(x).max(1); return int(np.argmax(a > a.max() * frac))

def main(src, out, extra=None):
    blasts = [load(extra)] if extra else [load(os.path.join(src, 'freesound_grenade', f)) for f in ('516914.mp3', '752630.mp3')]
    bodies = sorted(f for f in os.listdir(os.path.join(src, 'grenade_hud24', 'body')) if f.endswith('.wav'))
    L = int(3.2 * SR)
    for i, f in enumerate(bodies):
        body = load(os.path.join(src, 'grenade_hud24', 'body', f)); body /= np.abs(body).max() + 1e-9
        bl = blasts[i % len(blasts)]
        r = [0.97, 1.03, 0.94, 1.0, 1.06, 0.99][i % 6]
        bl = resample_poly(bl, 1000, int(round(1000 * r)), axis=0)
        b0 = onset(bl); bl = bl[max(0, b0 - int(0.004 * SR)):]; bl /= np.abs(bl).max() + 1e-9
        bo = onset(body)
        mix = np.zeros((L, 2))
        mix[:min(L, len(body))] += body[:L]
        s0 = max(0, bo - int(0.002 * SR)); n = min(L - s0, len(bl))
        mix[s0:s0 + n] += bl[:n] * 0.8 + band(bl[:n], None, 140) * 0.35
        f0 = int(2.0 * SR); mix[f0:] *= (np.cos(np.linspace(0, np.pi, L - f0)) * 0.5 + 0.5)[:, None] ** 1.5
        # the soft saturation of hud24 (the peaks bend, nothing is cut hard), then the limiter only as a guard
        mix = mix / (np.abs(mix).max() + 1e-9)
        z = limit(np.tanh(mix * 3.0) / np.tanh(3.0) * 0.95, release=0.05)
        sf.write(os.path.join(out, 'grenadeBody', f), z, SR, subtype='PCM_16')
        print(f'body {f}: {len(z)/SR:.2f}s 0-0.1 {rms_db(z,0,.1):.1f} 0.1-0.5 {rms_db(z,.1,.5):.1f} 0.5-1.5 {rms_db(z,.5,1.5):.1f} 1.5-3 {rms_db(z,1.5,3):.1f}')
    for f in sorted(os.listdir(os.path.join(src, 'grenade_hud24', 'echo'))):
        if not f.endswith('.wav'): continue
        x, sr = sf.read(os.path.join(src, 'grenade_hud24', 'echo', f), always_2d=True)
        z = limit(x * 10 ** (3 / 20), release=0.1)
        sf.write(os.path.join(out, 'grenadeEcho', f), z, sr, subtype='PCM_16')
        print(f'echo {f}: peak {20*np.log10(np.abs(z).max()):.1f} 0-2 {rms_db(z,0,2):.1f} (was {rms_db(x,0,2):.1f})')

if __name__ == '__main__':
    main(sys.argv[1], sys.argv[2], sys.argv[3] if len(sys.argv) > 3 else None)
