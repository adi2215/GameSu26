#!/usr/bin/env python3
"""
Рендер слоёв боевой музыки (adaptive / vertical layering). Всё синтезируется кодом (numpy), без сторонних сэмплов.

Темп 147 BPM, 16 тактов 4/4, ре минор (Dm - Bb - Gm - A | Dm - F - Bb - A).
Каждый слой — отдельный стерео-файл ОДИНАКОВОЙ длины, зациклен бесшовно (хвосты реверба/дилея «сворачиваются»
на начало), поэтому в Unity их запускают одним PlayScheduled и мешают громкостями по интенсивности боя.

Запуск:  python3 render_battle_music.py <папка-вывода>
Результат: battle_*.flac (слои) + stinger_start.flac, stinger_victory.flac.
"""
import os
import subprocess
import sys
import wave

import numpy as np

SR = 44100
BPM = 147
STEP = int(round(SR * 60 / BPM / 4))      # 16-я нота = 4500 сэмплов
BARS = 16
N = STEP * 16 * BARS                       # длина петли
RNG = np.random.default_rng(7)

def midi(n):
    return 440.0 * 2 ** ((n - 69) / 12.0)

# ---------------------------------------------------------------- DSP-утилиты

def lowpass(x, fc):
    """Однополюсный ФНЧ (через FFT-свёртку с экспоненциальной импульсной)."""
    a = 1 - np.exp(-2 * np.pi * fc / SR)
    k = np.arange(int(min(len(x), 8 / a)))
    h = a * (1 - a) ** k
    n = len(x) + len(h)
    return np.fft.irfft(np.fft.rfft(x, n) * np.fft.rfft(h, n), n)[: len(x)]

def highpass(x, fc):
    return x - lowpass(x, fc)

def env_ad(n, attack, decay):
    t = np.arange(n) / SR
    a = np.minimum(1.0, t / max(attack, 1e-4))
    return a * np.exp(-t / decay)

def env_asr(n, attack, release):
    t = np.arange(n) / SR
    a = np.minimum(1.0, t / max(attack, 1e-4))
    r = np.minimum(1.0, (n / SR - t) / max(release, 1e-4))
    return a * np.clip(r, 0, 1)

def saw(freq, n, kmax=24, cutoff=7000, phase0=0.0, vib=None):
    """Band-limited пила (аддитивно). vib — массив мгновенного множителя частоты."""
    t = np.arange(n) / SR
    if vib is not None:
        ph = 2 * np.pi * np.cumsum(freq * vib) / SR + phase0
    else:
        ph = 2 * np.pi * freq * t + phase0
    k = int(max(1, min(kmax, cutoff / freq)))
    out = np.zeros(n)
    for h in range(1, k + 1):
        out += np.sin(h * ph) / h
    return out * (2 / np.pi)

def square(freq, n, kmax=15, cutoff=5000, vib=None):
    t = np.arange(n) / SR
    ph = 2 * np.pi * (np.cumsum(freq * vib) / SR if vib is not None else freq * t)
    k = int(max(1, min(kmax, cutoff / freq)))
    out = np.zeros(n)
    for h in range(1, k + 1, 2):
        out += np.sin(h * ph) / h
    return out * (4 / np.pi) * 0.5

def sine(freq, n):
    return np.sin(2 * np.pi * freq * np.arange(n) / SR)

def noise(n):
    return RNG.uniform(-1, 1, n)

def new_buf():
    return np.zeros((2, N))

def put(buf, start, sig, pan=0.0, gain=1.0):
    """Кладёт сигнал в петлю с заворотом; pan -1..1."""
    l = gain * np.cos((pan + 1) * np.pi / 4)
    r = gain * np.sin((pan + 1) * np.pi / 4)
    n = len(sig)
    start %= N
    first = min(n, N - start)
    buf[0, start:start + first] += sig[:first] * l
    buf[1, start:start + first] += sig[:first] * r
    if first < n:
        rest = n - first
        buf[0, :rest] += sig[first:] * l
        buf[1, :rest] += sig[first:] * r

def reverb(buf, seconds=1.8, wet=0.25, damp=3500):
    """Круговая свёртка с шумовой импульсной — хвост сам заворачивается (бесшовно)."""
    ln = int(SR * seconds)
    out = np.zeros_like(buf)
    for c in range(2):
        ir = RNG.uniform(-1, 1, ln) * np.exp(-np.arange(ln) / (SR * seconds / 4.5))
        ir = lowpass(ir, damp)
        ir[0] = 0
        ir /= np.sqrt(np.sum(ir ** 2)) + 1e-9
        out[c] = np.fft.irfft(np.fft.rfft(buf[c]) * np.fft.rfft(ir, N), N)
    return buf * (1 - wet * 0.5) + out * wet

def pingpong(buf, steps=3, fb=0.38, taps=5, wet=0.5):
    out = buf.copy()
    d = steps * STEP
    for i in range(1, taps + 1):
        g = (fb ** i) * wet * 2
        sh = np.roll(buf, i * d, axis=1)
        if i % 2:
            out[0] += sh[1] * g
            out[1] += sh[0] * g
        else:
            out[0] += sh[0] * g
            out[1] += sh[1] * g
    return out

# ---------------------------------------------------------------- Гармония

# (корень баса, аккорд пэда, нота для арпеджио) по 2 такта на аккорд
CHORDS = [
    (38, [50, 53, 57, 62]),   # Dm
    (34, [46, 50, 53, 58]),   # Bb
    (43, [43, 50, 55, 58]),   # Gm
    (33, [45, 52, 57, 61]),   # A (C#)
    (38, [50, 53, 57, 62]),   # Dm
    (41, [41, 48, 53, 57]),   # F
    (34, [46, 50, 53, 58]),   # Bb
    (33, [45, 52, 57, 61]),   # A (C#)
]
CHORD_STEPS = 32

LEAD = [  # (midi, шагов) — по 32 шага на аккорд
    [(69, 12), (67, 4), (65, 8), (64, 4), (62, 4)],
    [(74, 12), (72, 4), (70, 8), (69, 8)],
    [(70, 8), (74, 8), (72, 4), (70, 4), (69, 8)],
    [(73, 12), (76, 4), (74, 4), (73, 4), (69, 8)],
    [(77, 8), (76, 4), (74, 4), (69, 16)],
    [(69, 8), (72, 8), (77, 12), (76, 4)],
    [(74, 8), (77, 8), (74, 8), (72, 4), (70, 4)],
    [(76, 8), (74, 4), (73, 4), (69, 16)],
]

# ---------------------------------------------------------------- Ударные (сэмплы)

def kick(vel=1.0):
    n = int(SR * 0.45)
    t = np.arange(n) / SR
    f = 42 + 120 * np.exp(-t / 0.028)
    body = np.sin(2 * np.pi * np.cumsum(f) / SR) * np.exp(-t / 0.20)
    click = highpass(noise(n), 2500) * np.exp(-t / 0.004) * 0.25
    return (body + click) * vel

def snare(vel=1.0):
    n = int(SR * 0.32)
    t = np.arange(n) / SR
    nz = highpass(noise(n), 1500) * np.exp(-t / 0.10)
    tone = np.sin(2 * np.pi * 190 * t) * np.exp(-t / 0.06) * 0.6
    return (nz * 0.8 + tone) * vel

def hat(open_=False, vel=1.0):
    n = int(SR * (0.4 if open_ else 0.07))
    t = np.arange(n) / SR
    return highpass(noise(n), 7000) * np.exp(-t / (0.16 if open_ else 0.022)) * vel * 0.5

def tom(freq, vel=1.0):
    n = int(SR * 0.45)
    t = np.arange(n) / SR
    f = freq * (1 + 0.6 * np.exp(-t / 0.05))
    return np.sin(2 * np.pi * np.cumsum(f) / SR) * np.exp(-t / 0.16) * vel

def crash(vel=1.0):
    n = int(SR * 2.6)
    t = np.arange(n) / SR
    return highpass(noise(n), 4500) * np.exp(-t / 0.75) * vel * 0.35

# ---------------------------------------------------------------- Слои

def layer_pad():
    buf = new_buf()
    for ci, (_, tones) in enumerate(CHORDS):
        start = ci * CHORD_STEPS * STEP
        n = (CHORD_STEPS * STEP) + int(SR * 1.2)
        env = env_asr(n, 1.1, 1.2)
        for vi, m in enumerate(tones):
            f = midi(m)
            for d, pan in ((-9, -0.6), (0, 0.0), (9, 0.6)):
                fd = f * 2 ** (d / 1200.0)
                sig = saw(fd, n, kmax=14, cutoff=2600, phase0=RNG.uniform(0, 6.28)) * env
                put(buf, start, sig, pan=pan * (1 if vi % 2 else -1), gain=0.075)
    # медленное «дыхание» громкости пэда по 4 тактам
    t = np.arange(N) / SR
    breathe = 0.82 + 0.18 * np.sin(2 * np.pi * t / (STEP * 64 / SR) + 1.0)
    buf *= breathe
    buf[0] = lowpass(buf[0], 2200)
    buf[1] = lowpass(buf[1], 2200)
    return reverb(buf, 2.2, 0.35)

BASS_PATTERN = [  # (шаг, октава-вверх?, громкость, длина в шагах)
    (0, 0, 1.0, 3), (3, 0, 0.7, 1), (4, 0, 0.95, 2), (6, 1, 0.8, 1),
    (8, 0, 1.0, 3), (11, 0, 0.7, 1), (12, 0, 0.95, 2), (14, 1, 0.8, 1),
]

def layer_bass():
    buf = new_buf()
    for bar in range(BARS):
        root = CHORDS[bar // 2][0]
        for step, up, vel, ln in BASS_PATTERN:
            m = root + 12 * up
            f = midi(m)
            n = int(STEP * ln + SR * 0.12)
            sig = saw(f, n, kmax=18, cutoff=900) * 0.6 + sine(f, n) * 0.7 + sine(f / 2, n) * 0.25
            e = env_ad(n, 0.004, 0.20 * ln / 2 + 0.08)
            e *= env_asr(n, 0.004, 0.05)
            put(buf, (bar * 16 + step) * STEP, sig * e, gain=0.45 * vel)
    buf[0] = lowpass(buf[0], 1400)
    buf[1] = lowpass(buf[1], 1400)
    return buf

def layer_drums_low():
    buf = new_buf()
    k = kick(1.0)
    for bar in range(BARS):
        for step in (0, 8):
            put(buf, (bar * 16 + step) * STEP, k, gain=0.95)
        if bar % 2 == 1:
            put(buf, (bar * 16 + 10) * STEP, k, gain=0.7)
        for step in (2, 6, 10, 14):
            put(buf, (bar * 16 + step) * STEP, hat(False, 0.5), pan=0.25, gain=0.5)
    return buf

def layer_drums_high():
    buf = new_buf()
    sn = snare(1.0)
    k = kick(0.85)
    for bar in range(BARS):
        base = bar * 16
        for step in (4, 12):
            put(buf, (base + step) * STEP, sn, gain=0.85)
            put(buf, (base + step) * STEP, k, gain=0.6)
        for step in range(16):
            if step % 4 == 2:
                continue  # 8-е уже в нижнем слое
            vel = 0.65 if step % 2 == 0 else 0.35
            put(buf, (base + step) * STEP, hat(False, vel), pan=-0.3 if step % 4 else 0.3, gain=0.55)
        put(buf, (base + 14) * STEP, hat(True, 0.8), pan=0.35, gain=0.5)
        if bar % 4 == 3:  # филл: ролл на томах и снейре
            for i, f in enumerate((210, 180, 150, 120)):
                put(buf, (base + 12 + i) * STEP, tom(f, 0.9), pan=-0.4 + 0.27 * i, gain=0.8)
        if bar % 8 == 0:
            put(buf, base * STEP, crash(1.0), pan=0.2, gain=0.9)
    return reverb(buf, 0.9, 0.12)

ARP_PATTERN = [0, 2, 1, 3, 2, 3, 1, 2]

def layer_arp():
    buf = new_buf()
    for bar in range(BARS):
        tones = CHORDS[bar // 2][1]
        for step in range(16):
            m = tones[ARP_PATTERN[step % 8]] + 12 + (12 if (step % 8) == 3 else 0)
            f = midi(m)
            n = int(SR * 0.30)
            sig = saw(f, n, kmax=10, cutoff=4200) * env_ad(n, 0.003, 0.085)
            vel = 1.0 if step % 4 == 0 else 0.62
            put(buf, (bar * 16 + step) * STEP, sig, pan=-0.45 if step % 2 else 0.45, gain=0.22 * vel)
    buf = pingpong(buf, steps=3, fb=0.4, taps=5, wet=0.45)
    return reverb(buf, 1.4, 0.2)

def layer_lead():
    buf = new_buf()
    for ci, notes in enumerate(LEAD):
        pos = ci * CHORD_STEPS
        for m, ln in notes:
            f = midi(m)
            n = int(ln * STEP + SR * 0.25)
            t = np.arange(n) / SR
            vib = 1 + 0.006 * np.minimum(1, t / 0.5) * np.sin(2 * np.pi * 5.4 * t)
            sig = (saw(f * 1.0, n, kmax=14, cutoff=3200, vib=vib) * 0.6
                   + saw(f * 1.004, n, kmax=14, cutoff=3200, vib=vib) * 0.4
                   + square(f * 0.5, n, kmax=9, cutoff=1500, vib=vib) * 0.3)
            e = env_asr(n, 0.03, 0.22) * (0.75 + 0.25 * np.exp(-t / 0.4))
            put(buf, pos * STEP, sig * e, pan=0.1, gain=0.20)
            pos += ln
    buf[0] = lowpass(buf[0], 4000)
    buf[1] = lowpass(buf[1], 4000)
    return reverb(pingpong(buf, steps=6, fb=0.3, taps=3, wet=0.25), 2.0, 0.32)

# ---------------------------------------------------------------- Стингеры

def stinger_start():
    n = int(SR * 3.2)
    out = np.zeros((2, n))
    t = np.arange(n) / SR
    # бум
    f = 34 + 90 * np.exp(-t / 0.09)
    boom = np.sin(2 * np.pi * np.cumsum(f) / SR) * np.exp(-t / 0.9)
    # обратный свист перед ударом не нужен — сразу удар и тёмный аккорд
    for m in (38, 45, 50, 53, 57):
        f0 = midi(m)
        out += (saw(f0, n, kmax=10, cutoff=1800) * np.exp(-t / 1.2) * env_asr(n, 0.01, 0.5) * 0.06)[None, :]
    hit = highpass(noise(n), 3000) * np.exp(-t / 0.7) * 0.22
    out[0] += boom * 0.9 + hit
    out[1] += boom * 0.9 + np.roll(hit, 40)
    return out

def stinger_victory():
    n = int(SR * 7.0)
    t = np.arange(n) / SR
    out = np.zeros((2, n))
    for i, m in enumerate((50, 57, 62, 66, 69, 74)):  # D major
        f0 = midi(m)
        sig = (sine(f0, n) + 0.4 * sine(f0 * 2, n) + 0.15 * sine(f0 * 3, n)) * env_ad(n, 0.15, 2.2)
        pan = (i / 5 - 0.5) * 1.2
        out[0] += sig * 0.11 * np.cos((pan + 1) * np.pi / 4)
        out[1] += sig * 0.11 * np.sin((pan + 1) * np.pi / 4)
    ir_len = int(SR * 3.0)
    for c in range(2):
        ir = RNG.uniform(-1, 1, ir_len) * np.exp(-np.arange(ir_len) / (SR * 0.7))
        ir = lowpass(ir, 3500)
        ir /= np.sqrt(np.sum(ir ** 2)) + 1e-9
        wet = np.fft.irfft(np.fft.rfft(out[c], n + ir_len) * np.fft.rfft(ir, n + ir_len), n + ir_len)[:n]
        out[c] = out[c] * 0.6 + wet * 0.5
    out *= np.minimum(1.0, (n / SR - t) / 1.5)[None, :]
    return out

# ---------------------------------------------------------------- Вывод

def write_wav(path, data):
    pcm = np.clip(data.T, -1, 1)
    pcm = (pcm * 32767).astype("<i2")
    with wave.open(path, "wb") as w:
        w.setnchannels(2)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(pcm.tobytes())

def main():
    out_dir = sys.argv[1] if len(sys.argv) > 1 else "out"
    os.makedirs(out_dir, exist_ok=True)

    layers = {
        "battle_pad": layer_pad(),
        "battle_bass": layer_bass(),
        "battle_drums": layer_drums_low(),
        "battle_arp": layer_arp(),
        "battle_drums_hi": layer_drums_high(),
        "battle_lead": layer_lead(),
    }

    # Баланс слоёв (ударные звучат громче всего по пику, поэтому их приглушаем, мелодику поднимаем)
    trims = {"battle_pad": 1.4, "battle_bass": 0.85, "battle_drums": 0.6,
             "battle_arp": 1.7, "battle_drums_hi": 0.6, "battle_lead": 1.65}
    for k, v in trims.items():
        layers[k] = layers[k] * v

    # Общий множитель: сумма всех слоёв не должна клипать (баланс между слоями сохраняется)
    mix = sum(layers.values())
    peak = float(np.max(np.abs(mix)))
    scale = min(1.0, 0.62 / peak)
    print(f"peak of full mix {peak:.3f} -> scale {scale:.3f}")
    stingers = {"stinger_start": stinger_start(), "stinger_victory": stinger_victory()}

    for name, data in list(layers.items()) + list(stingers.items()):
        if name in layers:
            data = data * scale
        else:
            data = data * (0.85 / max(1e-6, float(np.max(np.abs(data)))))
        wav = os.path.join(out_dir, name + ".wav")
        flac = os.path.join(out_dir, name + ".flac")
        write_wav(wav, data)
        subprocess.run(["ffmpeg", "-y", "-loglevel", "error", "-i", wav, "-c:a", "flac", flac], check=True)
        os.remove(wav)
        rms = float(np.sqrt(np.mean(data ** 2)))
        print(f"{name:18s} {data.shape[1] / SR:6.2f}s  peak {np.max(np.abs(data)):.3f}  rms {rms:.3f}")

if __name__ == "__main__":
    main()
