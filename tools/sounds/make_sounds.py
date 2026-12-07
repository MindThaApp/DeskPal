"""Synthesizes Bloop's short interaction sounds into src/DeskPal/Assets/Sounds/ (mono, 16-bit, 22.05 kHz).

Run: python tools/sounds/make_sounds.py   (needs numpy)
Soft, warm voices built from sine/triangle oscillators with a few gentle harmonics, attack/decay envelopes,
small pitch glides and low-pass smoothing; noise parts are band-limited. All pitched notes come from one
C-major pentatonic set (C D E G A) so they never clash. Every file is DC-removed, faded at both ends,
normalised to the same RMS and capped at -6 dBFS peak. No recorded samples, so everything is original.
Each file is written to a temporary name first and only replaces the old copy of that same file.
"""
import os
import wave

import numpy as np

RATE = 22050
OUT = os.path.join(os.path.dirname(__file__), "..", "..", "src", "DeskPal", "Assets", "Sounds")
TARGET_RMS = 0.11   # about -19 dBFS
PEAK_CAP = 0.5      # -6 dBFS

# C-major pentatonic (Hz): C4 D4 E4 G4 A4 C5 D5 E5 G5 A5 C6
C4, D4, E4, G4, A4 = 261.63, 293.66, 329.63, 392.00, 440.00
C5, D5, E5, G5, A5, C6 = 523.25, 587.33, 659.25, 783.99, 880.00, 1046.50

rng = np.random.default_rng(7)


def t_of(dur):
    return np.arange(int(dur * RATE)) / RATE


def adsr(n, attack=0.01, decay_tau=0.08, hold=0.0):
    t = np.arange(n) / RATE
    a = np.minimum(1.0, t / attack) ** 1.5
    d = np.exp(-np.maximum(0.0, t - attack - hold) / decay_tau)
    return a * d


def glide(f_curve, harm=(1.0, 0.25, 0.08), tri=0.0):
    """Oscillator following a per-sample frequency curve."""
    ph = 2 * np.pi * np.cumsum(f_curve) / RATE
    out = np.zeros_like(ph)
    for k, a in enumerate(harm, start=1):
        out += a * np.sin(k * ph)
    if tri:
        out += tri * (2 / np.pi) * np.arcsin(np.sin(ph))
    return out


def lowpass(x, fc, order=3):
    n = len(x)
    size = 1 << int(np.ceil(np.log2(n * 2)))
    f = np.fft.rfftfreq(size, 1 / RATE)
    h = 1.0 / np.sqrt(1.0 + (f / fc) ** (2 * order))
    return np.fft.irfft(np.fft.rfft(x, size) * h, size)[:n]


def bandpass(x, lo, hi):
    return lowpass(x, hi) - lowpass(x, lo)


def noise(n):
    return rng.standard_normal(n)


def place(parts, total):
    out = np.zeros(int(total * RATE))
    for sig, off in parts:
        o = int(off * RATE)
        m = min(len(sig), len(out) - o)
        out[o:o + m] += sig[:m]
    return out


def blip(f0, f1, dur, attack=0.008, tau=0.05, shape=0.6, harm=(1.0, 0.2, 0.06)):
    t = t_of(dur)
    x = (t / dur) ** shape
    return glide(f0 + (f1 - f0) * x, harm) * adsr(len(t), attack, tau)


def finish(sig, name):
    sig = sig - sig.mean()
    fade = int(0.012 * RATE)
    ramp = np.linspace(0, 1, fade) ** 2
    sig[:fade] *= ramp
    sig[-fade:] *= ramp[::-1]
    sig = lowpass(sig, 4500, 2)
    sig *= TARGET_RMS / max(1e-9, np.sqrt(np.mean(sig ** 2)))
    pk = np.abs(sig).max()
    if pk > PEAK_CAP:
        sig *= PEAK_CAP / pk
    data = (sig * 32767).astype("<i2").tobytes()
    os.makedirs(OUT, exist_ok=True)
    path = os.path.join(OUT, name + ".wav")
    tmp = path + ".tmp"
    with wave.open(tmp, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(RATE)
        w.writeframes(data)
    os.replace(tmp, path)


def main():
    # Squish: quick downward chirp with a soft, filtered noise burst.
    ch = blip(A4, G4 * 0.6, 0.18, attack=0.006, tau=0.06, shape=0.5)
    nb = lowpass(noise(int(0.12 * RATE)), 700) * adsr(int(0.12 * RATE), 0.006, 0.03) * 4
    finish(place([(ch, 0), (nb, 0)], 0.2), "squish")

    # Boing: pitch rises then settles back, gentle decay.
    t = t_of(0.45)
    f = C4 + (G4 - C4) * np.sin(np.pi * np.minimum(1, t / 0.22) / 2) ** 2 * 1.0
    f = np.where(t < 0.22, f, G4 - (G4 - E4) * (1 - np.exp(-(t - 0.22) / 0.08)))
    f = f * (1 + 0.012 * np.sin(2 * np.pi * 14 * t) * np.exp(-t / 0.15))
    finish(glide(f, (1.0, 0.3, 0.1), tri=0.2) * adsr(len(t), 0.012, 0.15), "boing")

    # Giggle: three quick rising pentatonic blips.
    notes = [E5, G5, A5]
    finish(place([(blip(n * 0.97, n * 1.02, 0.1, 0.008, 0.035, 0.5, (1.0, 0.15, 0.04)), 0.095 * i)
                  for i, n in enumerate(notes)], 0.4), "giggle")

    # Purr: soft low hum, amplitude-modulated near 27 Hz, gentle fade in and out.
    t = t_of(0.48)
    car = glide(np.full(len(t), C4 / 2), (1.0, 0.5, 0.2))
    am = 0.55 + 0.45 * np.sin(2 * np.pi * 27 * t)
    env = np.sin(np.pi * np.minimum(1, t / t[-1])) ** 0.8
    finish(lowpass(car * am * env, 900), "purr")

    # Whoosh: band-passed noise with a smooth swell.
    n = int(0.4 * RATE)
    t = np.arange(n) / RATE
    sw = np.sin(np.pi * t / t[-1]) ** 2
    w = bandpass(noise(n), 300, 2600) * sw
    finish(w, "whoosh")

    # Clap: two soft filtered noise taps.
    def tap(d):
        k = int(d * RATE)
        return bandpass(noise(k), 500, 3000) * adsr(k, 0.004, 0.018)
    finish(place([(tap(0.12), 0), (tap(0.12), 0.07)], 0.2), "clap")

    # Hop: tiny rising blip.
    finish(blip(C5, G5, 0.12, 0.008, 0.045, 0.6), "hop")

    # Bonk: soft rounded thud with fast decay.
    t = t_of(0.2)
    f = G4 / 2 * (1 + 0.5 * np.exp(-t / 0.03))
    finish(glide(f, (1.0, 0.2)) * adsr(len(t), 0.006, 0.05), "bonk")


if __name__ == "__main__":
    main()
