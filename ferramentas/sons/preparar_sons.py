#!/usr/bin/env python3
"""Prepara os sons do Mixkit escolhidos pelo Neto para o NoahPlay: corta, tira o silencio e ajusta o volume.

Uso: python3 preparar_sons.py <pasta com os .wav originais do Mixkit>    atualiza assets/sons
Precisa de numpy e do ffmpeg. Os originais nao ficam no repositorio, so as versoes ajustadas.

A abertura nao muda: continua a de gerar_sons.py.
"""
import os
import subprocess
import sys
import wave

import numpy as np

SR = 44100
PICO_MAX = -18.5   # dBFS: na TV o som ganha +12 dB e, no volume 100, mais 3 dB. Acima disso estouraria.

# som do app: (original, duracao em s, descida final em s, afinacao, volume em dB)
# afinacao 0.95 = um pouco mais grave; volume = nivel percebido (curva K) nos 50 ms mais fortes,
# igual ao do som antigo de cada acao (gerar_sons.py)
TOQUE = "mixkit-cool-interface-click-tone-2568.wav"
REVELAR = "mixkit-tile-game-reveal-960.wav"
SONS = {
    "mover_1": (TOQUE, 0.060, 0.020, 1.00, -34.0),
    "mover_2": (TOQUE, 0.060, 0.020, 0.95, -34.0),
    "rapido": (TOQUE, 0.030, 0.015, 1.00, -39.0),
    "categoria": ("mixkit-light-button-2580.wav", 0.130, 0.060, 1.00, -29.0),
    "abrir": (REVELAR, 1.300, 0.500, 1.00, -28.7),
    "fechar": (REVELAR, 0.400, 0.250, 0.70, -28.7),
    "confirmar": ("mixkit-select-click-1109.wav", 0.260, 0.060, 1.00, -31.4),
    "voltar": ("mixkit-interface-device-click-2577.wav", 0.110, 0.040, 1.00, -33.2),
    "favoritar": ("mixkit-quick-win-video-game-notification-269.wav", 0.560, 0.150, 1.00, -31.8),
    "aviso": ("mixkit-positive-notification-951.wav", 0.450, 0.200, 1.00, -29.6),
    "erro": ("mixkit-game-quick-warning-notification-268.wav", 0.350, 0.150, 1.00, -29.3),
}


def ler(arquivo, afinacao):
    taxa = int(round(SR / afinacao))
    bruto = subprocess.run(["ffmpeg", "-v", "error", "-i", arquivo, "-map", "0:a:0", "-ac", "1", "-ar", str(taxa),
                            "-f", "f32le", "-"], stdout=subprocess.PIPE, check=True).stdout
    return np.frombuffer(bruto, np.float32).astype(float)


def filtro(x, b, a):
    y = np.zeros(len(x))
    x1 = x2 = y1 = y2 = 0.0
    for i, v in enumerate(x):
        s = b[0] * v + b[1] * x1 + b[2] * x2 - a[0] * y1 - a[1] * y2
        x2, x1, y2, y1 = x1, v, y1, s
        y[i] = s
    return y


def nivel(x):
    """Volume percebido em dB: curva K (ITU-R BS.1770, 48 kHz; em 44,1 kHz a diferenca e desprezivel aqui)."""
    x = np.concatenate([x, np.zeros(SR // 10)])
    x = filtro(x, (1.53512485958697, -2.69169618940638, 1.19839281085285), (-1.69065929318241, 0.73248077421585))
    x = filtro(x, (1.0, -2.0, 1.0), (-1.99004745483398, 0.99007225036621))
    n = SR // 20
    soma = np.concatenate([[0], np.cumsum(x ** 2)])
    return 10 * np.log10(np.max(soma[n:] - soma[:-n]) / n + 1e-20)


def preparar(pasta, original, duracao, descida, afinacao, volume):
    x = ler(os.path.join(pasta, original), afinacao)
    inicio = max(0, int(np.argmax(np.abs(x) > np.max(np.abs(x)) * 0.02)) - SR // 500)
    x = x[inicio:inicio + int(duracao * SR)].copy()
    sobe, desce = SR // 1000, int(descida * SR)
    x[:sobe] *= np.linspace(0, 1, sobe)
    x[-desce:] *= 0.5 + 0.5 * np.cos(np.linspace(0, np.pi, desce))
    x *= 10 ** ((volume - nivel(x)) / 20)
    pico = 20 * np.log10(np.max(np.abs(x)))
    if pico > PICO_MAX:
        x *= 10 ** ((PICO_MAX - pico) / 20)
    return x


def main(pasta):
    saida = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "assets", "sons")
    for nome, receita in SONS.items():
        x = preparar(pasta, *receita)
        with wave.open(os.path.join(saida, nome + ".wav"), "wb") as w:
            w.setnchannels(1)
            w.setsampwidth(2)
            w.setframerate(SR)
            w.writeframes(np.round(x * 32767).astype("<i2").tobytes())
        print(f"{nome:10s} {len(x) / SR * 1000:5.0f} ms  pico {20 * np.log10(np.max(np.abs(x))):6.1f} dB  volume {nivel(x):6.1f} dB")


if __name__ == "__main__":
    if len(sys.argv) != 2:
        sys.exit(__doc__)
    main(sys.argv[1])
