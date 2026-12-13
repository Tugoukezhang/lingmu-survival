"""Original Warm Cloud battle one-shots. Run with python -B tools/audio/make_gale.py."""
from pathlib import Path

import numpy as np
import soundfile as sf
from scipy.signal import butter, sosfilt

# // 12-13 (QW, owner feedback): Seed the air and felt noise locally, leaving the existing SFX generator untouched. 建议
ROOT = Path(__file__).resolve().parents[2] / 'unity/Assets/Resources/Audio/Sfx'
SR = 44100
rng = np.random.default_rng(1213)
t = np.arange(round(.56 * SR)) / SR


# // 12-13 (QW, owner feedback): An exponential pitch drop softens the attack without losing the note on a phone. 建议
def tone(hz, decay, at=0, bend=0, attack=.003):
    u = np.maximum(0, t - at)
    phase = hz * u + bend * .022 * (1 - np.exp(-u / .022))
    return np.sin(2 * np.pi * phase) * (1 - np.exp(-u / attack)) * np.exp(-u / decay)


# // 12-13 (QW, owner feedback): Narrow filtered noise for the felt surface and wind, with no sampled material. 建议
def air(low, high, attack, decay, at=0):
    u = np.maximum(0, t - at)
    noise = sosfilt(butter(2, [low, high], 'bandpass', fs=SR, output='sos'), rng.standard_normal(len(t)))
    return noise / noise.std() * (1 - np.exp(-u / attack)) * np.exp(-u / decay)


# // 12-13 (QW, owner feedback): Taper to silence and leave mixer headroom for simultaneous contact layers. 建议
def save(name, duration, signal):
    x = signal[:round(duration * SR)].copy()
    x[-882:] *= np.linspace(1, 0, 882) ** 2
    x *= .68 / np.max(np.abs(x))
    sf.write(ROOT / ('gale_' + name + '.ogg'), x, SR, subtype='VORBIS')


# // 12-13 (QW, owner feedback): Short wooden detent, then two strengths of launch air and a longer wind lane. 建议
save('tick', .085, tone(880, .016, bend=110) + .24 * tone(1760, .009))
for name, length, pitch in [('lift', .18, 530), ('launch', .24, 420), ('wind', .36, 690)]:
    save(name, length, air(pitch, pitch * 3, .024, length * .23)
         + .48 * air(pitch * 2, pitch * 5, .012, length * .2, length * .21)
         + .5 * tone(pitch * .6, length * .26, bend=-130, attack=.018))

# // 12-13 (QW, owner feedback): Hollow rim, round stone, then three weights of plush body with a small mallet overtone. 建议
for name, hz, decay in [('rim', 485, .029), ('rock', 318, .038), ('tap', 376, .024),
                        ('pop', 246, .043), ('thump', 175, .059)]:
    save(name, .055 + 4 * decay, tone(hz, decay, bend=hz * .85) + .49 * tone(hz * 2.04, decay * .69)
         + .22 * tone(hz * 3.13, decay * .42) + .22 * air(520, 2440, .001, .012))

# // 12-13 (QW, owner feedback): Leave the first frame to the body. Give each element a distinct gesture. 建议
a = 1 / 30
save('fire', .22, air(670, 3150, .004, .037, a) + .65 * tone(740, .032, a, 590)
     + .39 * tone(1108, .02, .091, 440))
save('water', .25, tone(784, .04, a, -480) + .62 * tone(1175, .032, .092, -620))
save('light', .33, tone(1319, .074, a) + .43 * tone(1976, .058, .069) + .18 * tone(2686, .026, a))
save('dark', .31, tone(330, .064, a, 86) + .58 * tone(494, .087, .062, -56) + .3 * tone(988, .036, a))
save('leaf', .26, air(1200, 2800, .012, .041, a) + tone(659, .027, a) + .76 * tone(880, .027, .084))
save('air', .26, air(560, 1100, .008, .055, a) + .68 * tone(988, .05, a, -294, .015))

# // 12-13 (QW, owner feedback): The soft after-ring starts two frames late. Link notes and the final arpeggio share a key. 建议
save('tail', .39, tone(392, .092, 2 * a, attack=.017) + .53 * tone(587, .071, .087, attack=.015))
save('link', .29, tone(784, .063) + .28 * tone(1568, .044) + .22 * tone(2352, .027))
save('finish', .56, sum(tone(hz, .095, i * .079, attack=.006) + .21 * tone(2 * hz, .06, i * .079)
                         for i, hz in enumerate((523.25, 659.25, 784, 1046.5))))
