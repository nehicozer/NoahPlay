#!/usr/bin/env python3
"""Gera os sons de interface do NoahPlay (macios, curtos, sem estalos).

Uso: python3 gerar_sons.py <pasta de saida>
Saida: um .wav por som (mono, 16 bits, 44,1 kHz) e demos para ouvir.

Tres "modelos" de som, cada um com personalidade propria:
  A = madeira e sinos   B = gotas e cristal   C = sintetizador macio
Todos os niveis (pico em dBFS) ficam na tabela NIVEL, para ajustar o volume em um so lugar.
"""
import os
import sys
import wave

import numpy as np
from scipy.signal import butter, lfilter, fftconvolve

SR = 44100
rng = np.random.default_rng(7)  # ruido sempre igual: o resultado nao muda entre execucoes

# pico de cada som, em dBFS (quanto menor, mais baixo)
NIVEL = {
    "mover": -28, "rapido": -31, "aba": -26, "abertura": -22, "abrir": -22,
    "fechar": -24, "confirmar": -25, "voltar": -26, "favoritar": -26, "aviso": -24, "erro": -24,
}


def tvec(d):
    return np.arange(int(SR * d)) / SR


def lowpass(x, hz, order=2):
    b, a = butter(order, hz / (SR / 2), "low")
    return lfilter(b, a, x)


def bandpass(x, lo, hi, order=2):
    b, a = butter(order, [lo / (SR / 2), hi / (SR / 2)], "band")
    return lfilter(b, a, x)


def _fim(env, ms=12):
    f = int(SR * ms / 1000)
    env[-f:] *= np.linspace(1, 0, f)
    return env


def note(freq, dur, tau, attack=0.006, harm=((1, 1.0), (2, 0.10), (3, 0.03)), slide=0.0, detune=0.0):
    t = tvec(dur)
    f = freq * (1 + slide * (t / dur))
    ph = 2 * np.pi * np.cumsum(f) / SR * (1 + detune)
    y = sum(a * np.sin(h * ph) for h, a in harm)
    env = np.minimum(1.0, t / max(attack, 1e-4))
    env = (0.5 - 0.5 * np.cos(np.pi * env)) * np.exp(-t / tau)
    return y * _fim(env)


def curve(f_of_t, dur, tau, attack=0.004, harm=((1, 1.0),)):
    """Nota cuja afinacao segue uma curva (gotas, deslizes)."""
    t = tvec(dur)
    ph = 2 * np.pi * np.cumsum(f_of_t(t)) / SR
    y = sum(a * np.sin(h * ph) for h, a in harm)
    env = np.minimum(1.0, t / attack)
    env = (0.5 - 0.5 * np.cos(np.pi * env)) * np.exp(-t / tau)
    return y * _fim(env)


def drop(f0, f1, dur=0.08, tau=0.022):
    # gota: a afinacao sobe rapido de f0 ate f1
    return curve(lambda t: f1 - (f1 - f0) * np.exp(-t / 0.012), dur, tau, harm=((1, 1.0), (2, 0.05)))


def bell(freq, dur, tau, attack=0.004):
    t = tvec(dur)
    y = np.zeros_like(t)
    for mult, amp, k in ((1.0, 1.0, 1.0), (2.0, 0.28, 0.6), (2.76, 0.10, 0.4), (5.4, 0.03, 0.2)):
        y += amp * np.sin(2 * np.pi * freq * mult * t) * np.exp(-t / (tau * k))
    env = 0.5 - 0.5 * np.cos(np.pi * np.minimum(1.0, t / attack))
    return y * _fim(env, 20)


def whoosh(dur, lo, hi, amp=1.0):
    n = int(SR * dur)
    t = tvec(dur)
    sw = rng.standard_normal(n)
    out = np.zeros(n)
    steps = 14
    seg = n // steps
    for i in range(steps):
        c = lo * (hi / lo) ** (i / (steps - 1))
        a, b = i * seg, ((i + 1) * seg if i < steps - 1 else n)
        out[a:b] = bandpass(sw, c, c * 1.8)[a:b]
    out *= np.sin(np.pi * np.minimum(1, t / dur)) ** 2
    return out / np.max(np.abs(out)) * amp


def place(buf, sig, at):
    i = int(SR * at)
    n = min(len(sig), len(buf) - i)
    if n > 0:
        buf[i:i + n] += sig[:n]


def reverb(x, tail=0.35, mix=0.18):
    n = int(SR * tail)
    ir = rng.standard_normal(n) * np.exp(-np.arange(n) / (SR * tail / 4.5))
    ir = lowpass(ir, 3500)
    ir /= np.sqrt(np.sum(ir ** 2))
    wet = fftconvolve(x, ir)
    dry = np.concatenate([x, np.zeros(len(wet) - len(x))])
    return dry * (1 - mix) + wet * mix * 1.6


def finish(x, peak_db, lp=None, tail_fade=0.02):
    if lp:
        x = lowpass(x, lp)
    x = x - x[0]
    x = x / np.max(np.abs(x)) * 10 ** (peak_db / 20)
    f = int(SR * tail_fade)
    x[-f:] *= np.linspace(1, 0, f)
    x[:8] *= np.linspace(0, 1, 8)
    return x


WARM = ((1, 1.0), (3, 0.12), (5, 0.04))       # timbre de sintetizador macio
SAW = ((1, 1.0), (2, 0.5), (3, 0.33), (4, 0.25))


# ============ MODELO A: madeira e sinos ============

def mover_A(freq):
    return finish(note(freq, 0.085, 0.020, 0.004, ((1, 1.0), (4, 0.10))), NIVEL["mover"], 4200)

def rapido_A(freq):
    return finish(note(freq, 0.045, 0.010, 0.003, ((1, 1.0), (4, 0.06))), NIVEL["rapido"], 3800)

def aba_A():
    n = int(SR * 0.16)
    t = tvec(0.16)
    sw = bandpass(rng.standard_normal(n), 500, 2200)
    sw *= np.sin(np.pi * np.minimum(1, t / 0.16)) ** 2 * np.exp(-t / 0.07)
    y = 0.55 * sw / np.max(np.abs(sw)) + note(392, 0.16, 0.040, 0.008, slide=0.06)
    return finish(y, NIVEL["aba"], 3600)

def abertura_A():
    dur = 3.0
    y = np.zeros(int(SR * dur))
    t = tvec(dur)
    pad = np.zeros_like(t)
    for f, a in ((130.81, 0.9), (196.00, 0.8), (329.63, 0.7), (493.88, 0.55), (659.25, 0.35)):
        for d in (-0.0025, 0.0025):
            pad += a * np.sin(2 * np.pi * f * (1 + d) * t)
    e = 0.5 - 0.5 * np.cos(np.pi * np.minimum(1, t / 0.9))
    e *= np.clip((dur - 0.15 - t) / 1.4, 0, 1) ** 1.5
    pad = lowpass(pad * e, 1800)
    y += pad / np.max(np.abs(pad)) * 0.55
    place(y, bell(659.25, 1.6, 0.45), 0.85)
    place(y, bell(987.77, 1.6, 0.40), 1.15)
    return finish(reverb(y, 0.6, 0.22), NIVEL["abertura"], 6500, 0.15)

def abrir_A():
    y = np.zeros(int(SR * 1.7))
    place(y, whoosh(0.7, 300, 2600, 0.35), 0.0)
    for i, f in enumerate((329.63, 415.30, 493.88, 659.25)):
        place(y, bell(f, 1.2, 0.20 if i < 3 else 0.55), 0.22 + i * 0.09)
    return finish(reverb(y, 0.5, 0.2), NIVEL["abrir"], 6000, 0.12)

def fechar_A():
    y = np.zeros(int(SR * 1.1))
    for i, f in enumerate((659.25, 493.88, 329.63)):
        place(y, bell(f, 0.8, 0.16 + i * 0.05), i * 0.13)
    place(y, note(82.41, 0.4, 0.09, 0.01, ((1, 1.0), (2, 0.2))), 0.26)
    return finish(reverb(y, 0.45, 0.18), NIVEL["fechar"], 4200, 0.1)


# ============ MODELO B: gotas e cristal ============

def mover_B(f0, f1):
    return finish(drop(f0, f1, 0.075, 0.020), NIVEL["mover"], 3200)

def rapido_B(f0, f1):
    return finish(drop(f0, f1, 0.04, 0.009), NIVEL["rapido"], 3000)

def aba_B():
    y = np.zeros(int(SR * 0.22))
    place(y, drop(330, 520, 0.11, 0.030), 0.0)
    place(y, drop(440, 700, 0.12, 0.035), 0.075)
    return finish(y, NIVEL["aba"], 3200)

def abertura_B():
    # tres sinos de cristal subindo, com um brilho suave por baixo
    dur = 2.4
    y = np.zeros(int(SR * dur))
    t = tvec(dur)
    pad = (np.sin(2 * np.pi * 246.94 * t) + 0.6 * np.sin(2 * np.pi * 369.99 * t)) * np.sin(np.pi * np.minimum(1, t / dur)) ** 2
    y += lowpass(pad, 1200) * 0.30
    for f, at, tau in ((493.88, 0.05, 0.55), (739.99, 0.40, 0.55), (987.77, 0.75, 0.75)):
        place(y, bell(f, 1.8, tau), at)
    return finish(reverb(y, 0.8, 0.30), NIVEL["abertura"], 7000, 0.2)

def abrir_B():
    y = np.zeros(int(SR * 1.5))
    place(y, curve(lambda t: 300 * (3.0 ** (t / 0.5)), 0.5, 0.35, 0.05), 0.0)
    place(y, bell(880, 1.0, 0.35), 0.45)
    place(y, bell(1318.5, 0.9, 0.25), 0.55)
    return finish(reverb(y, 0.45, 0.2), NIVEL["abrir"], 6000, 0.12)

def fechar_B():
    y = np.zeros(int(SR * 1.0))
    place(y, curve(lambda t: 760 * (0.33 ** (t / 0.45)), 0.5, 0.25, 0.01), 0.0)
    place(y, bell(329.63, 0.6, 0.2), 0.36)
    return finish(reverb(y, 0.4, 0.16), NIVEL["fechar"], 3800, 0.1)


# ============ MODELO C: sintetizador macio ============

def mover_C(freq):
    return finish(note(freq, 0.07, 0.016, 0.004, WARM), NIVEL["mover"], 2200)

def rapido_C(freq):
    return finish(note(freq, 0.04, 0.009, 0.003, WARM), NIVEL["rapido"], 2000)

def aba_C():
    n = int(SR * 0.2)
    t = tvec(0.2)
    sw = whoosh(0.2, 250, 1800, 1.0)
    y = 0.6 * sw + note(196, 0.2, 0.05, 0.01, WARM, slide=0.10)
    return finish(y, NIVEL["aba"], 2400)

def abertura_C():
    dur = 2.6
    t = tvec(dur)
    pad = np.zeros_like(t)
    for f, a in ((110.0, 1.0), (164.81, 0.8), (220.0, 0.7), (329.63, 0.5)):
        for d in (-0.003, 0.003):
            ph = 2 * np.pi * f * (1 + d) * t
            pad += a * sum(w * np.sin(h * ph) for h, w in SAW)
    e = (0.5 - 0.5 * np.cos(np.pi * np.minimum(1, t / 0.8))) * np.clip((dur - 0.1 - t) / 0.9, 0, 1) ** 1.3
    lo, mid, hi = lowpass(pad, 350), lowpass(pad, 900), lowpass(pad, 2300)
    w = np.clip(t / 1.5, 0, 1)
    y = (lo * (1 - w) ** 2 + mid * 2 * w * (1 - w) + hi * w ** 2) * e
    y = y / np.max(np.abs(y)) * 0.6
    place(y, note(440, 1.0, 0.30, 0.01, WARM), 1.45)
    place(y, note(659.25, 1.0, 0.30, 0.01, WARM), 1.60)
    return finish(reverb(y, 0.6, 0.2), NIVEL["abertura"], 4500, 0.15)

def abrir_C():
    y = np.zeros(int(SR * 1.5))
    for i, f in enumerate((392.0, 523.25, 659.25, 783.99)):
        place(y, note(f, 0.35, 0.10, 0.006, WARM), 0.0 + i * 0.12)
    place(y, note(1046.5, 1.0, 0.30, 0.006, WARM), 0.52)
    place(y, note(130.81, 0.9, 0.35, 0.02, WARM), 0.0)
    return finish(reverb(y, 0.5, 0.2), NIVEL["abrir"], 4500, 0.12)

def fechar_C():
    y = np.zeros(int(SR * 0.95))
    place(y, note(659.25, 0.4, 0.12, 0.006, WARM), 0.0)
    place(y, note(440.0, 0.4, 0.14, 0.006, WARM), 0.14)
    place(y, note(220.0, 0.6, 0.2, 0.01, WARM), 0.28)
    return finish(reverb(y, 0.4, 0.16), NIVEL["fechar"], 3500, 0.1)


# ============ sons comuns (um so modelo) ============

def confirmar():
    y = np.zeros(int(SR * 0.24))
    place(y, note(523.25, 0.14, 0.045, 0.006), 0.0)
    place(y, note(783.99, 0.18, 0.055, 0.006), 0.075)
    return finish(y, NIVEL["confirmar"], 4500)

def voltar():
    y = np.zeros(int(SR * 0.22))
    place(y, note(659.25, 0.12, 0.040, 0.006), 0.0)
    place(y, note(493.88, 0.16, 0.050, 0.006), 0.07)
    return finish(y, NIVEL["voltar"], 3800)

def favoritar():
    y = np.zeros(int(SR * 0.36))
    for i, f in enumerate((783.99, 987.77, 1174.66)):
        place(y, bell(f, 0.3, 0.07), i * 0.06)
    return finish(reverb(y, 0.2, 0.12), NIVEL["favoritar"], 5000)

def aviso():
    y = np.zeros(int(SR * 0.42))
    place(y, note(440, 0.2, 0.06, 0.008), 0.0)
    place(y, note(440, 0.2, 0.06, 0.008), 0.16)
    return finish(y, NIVEL["aviso"], 3200)

def erro():
    y = note(246.94, 0.26, 0.09, 0.008, ((1, 1.0), (2, 0.22), (3, 0.08)), slide=-0.18)
    return finish(y, NIVEL["erro"], 2400)


# afinacoes que se alternam para o som nao enjoar (e o rapido sobe e desce em escada)
def sons():
    S = {
        "confirmar": confirmar(), "voltar": voltar(), "favoritar": favoritar(),
        "aviso": aviso(), "erro": erro(),
        "A_mover_1": mover_A(523.25), "A_mover_2": mover_A(587.33),
        "A_rapido_1": rapido_A(523.25), "A_rapido_2": rapido_A(659.25), "A_rapido_3": rapido_A(783.99),
        "A_aba": aba_A(), "A_abertura": abertura_A(), "A_abrir": abrir_A(), "A_fechar": fechar_A(),
        "B_mover_1": mover_B(420, 700), "B_mover_2": mover_B(470, 790),
        "B_rapido_1": rapido_B(480, 760), "B_rapido_2": rapido_B(560, 900), "B_rapido_3": rapido_B(660, 1050),
        "B_aba": aba_B(), "B_abertura": abertura_B(), "B_abrir": abrir_B(), "B_fechar": fechar_B(),
        "C_mover_1": mover_C(392.0), "C_mover_2": mover_C(440.0),
        "C_rapido_1": rapido_C(392.0), "C_rapido_2": rapido_C(493.88), "C_rapido_3": rapido_C(587.33),
        "C_aba": aba_C(), "C_abertura": abertura_C(), "C_abrir": abrir_C(), "C_fechar": fechar_C(),
    }
    return S


def save(path, x):
    pcm = (np.clip(x, -1, 1) * 32767).astype("<i2")
    with wave.open(path, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(pcm.tobytes())


def sequence(items, total):
    """items: (som, instante). Cada som novo CORTA o anterior, como no app (um por vez)."""
    buf = np.zeros(int(SR * total))
    ordem = sorted(items, key=lambda it: it[1])
    for k, (s, at) in enumerate(ordem):
        i = int(SR * at)
        end = len(buf)
        if k + 1 < len(ordem):
            end = min(end, int(SR * ordem[k + 1][1]) + int(SR * 0.002))
        n = min(len(s), end - i)
        seg = s[:n].copy()
        if k + 1 < len(ordem) and n == end - i:
            f = min(n, int(SR * 0.004))
            seg[-f:] *= np.linspace(1, 0, f)
        buf[i:i + n] += seg
    return buf


# Roteiro igual para os tres modelos (para comparar de ouvido). Instantes em segundos.
ROTEIRO = [("abertura", 0.0), ("mover_1", 4.2), ("mover_2", 4.55), ("mover_1", 4.9), ("mover_2", 5.25),
           ("rapido", 6.3), ("aba", 8.4), ("aba", 9.0), ("abrir", 10.0), ("fechar", 12.8)]


def demo(S, v):
    it = [(S[f"{v}_abertura"], 0.0)]
    for nome, at in ROTEIRO[1:5]:
        it.append((S[f"{v}_{nome}"], at))
    ciclo = ["rapido_1", "rapido_2", "rapido_3", "rapido_2"]
    for i in range(14):
        it.append((S[f"{v}_{ciclo[i % 4]}"], 6.3 + i * 0.075))
    it += [(S[f"{v}_aba"], 8.4), (S[f"{v}_aba"], 9.0), (S[f"{v}_abrir"], 10.0), (S[f"{v}_fechar"], 12.8)]
    return sequence(it, 14.6)


def main(out):
    os.makedirs(out, exist_ok=True)
    S = sons()
    for k, v in S.items():
        save(os.path.join(out, k + ".wav"), v)
    for v in "ABC":
        save(os.path.join(out, f"modelo_{v}.wav"), demo(S, v))
    extras = [(S["confirmar"], 0.2), (S["voltar"], 1.0), (S["favoritar"], 1.8), (S["aviso"], 2.8), (S["erro"], 3.8)]
    save(os.path.join(out, "extras_confirmar_voltar_favoritar_aviso_erro.wav"), sequence(extras, 4.6))

    print(f"{'som':14s} {'dur(ms)':>8s} {'pico':>7s} {'RMS':>7s} {'1a':>8s} {'ultima':>8s} {'salto':>7s}")
    for k, v in S.items():
        rms = 20 * np.log10(np.sqrt(np.mean(v ** 2)) + 1e-12)
        print(f"{k:14s} {len(v) / SR * 1000:8.0f} {20 * np.log10(np.max(np.abs(v))):7.1f} {rms:7.1f} "
              f"{v[0]:8.5f} {v[-1]:8.5f} {np.max(np.abs(np.diff(v))):7.4f}")


if __name__ == "__main__":
    main(sys.argv[1] if len(sys.argv) > 1 else "sons_saida")
