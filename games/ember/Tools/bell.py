"""The abbey's bell, made from the partial tones of a real one: hum, prime, tierce, quint, nominal and those above, each beating a little and dying at its own pace.
python3 bell.py  writes Assets/Sounds/bell.ogg. Needs numpy and ffmpeg."""
import subprocess, wave
from pathlib import Path
import numpy as np

rate, seconds, note = 44100, 9.0, 146.0
t = np.arange(int(rate * seconds)) / rate
rng = np.random.default_rng(4)
sound = np.zeros((len(t), 2))
# ratio to the prime, loudness, seconds until it is quiet
for ratio, loud, lasts in ((.5, .8, 7.5), (1, .7, 5.2), (1.19, .75, 4.4), (1.5, .3, 3.0), (2, 1, 3.4), (2.52, .32, 2.0), (3.01, .38, 1.6), (4.1, .3, 1.0), (5.4, .2, .7), (6.8, .16, .45), (8.4, .1, .3)):
    for side in (0, 1):
        beat = note * ratio * (1 + rng.uniform(-.0011, .0011)), note * ratio * (1 + rng.uniform(-.0022, .0022))
        for f in beat:
            sound[:, side] += loud * .5 * np.sin(2 * np.pi * f * t + rng.uniform(0, 6.28)) * np.exp(-t * 3 / lasts)
strike = rng.normal(size=(len(t), 2)) * np.exp(-t * 90)[:, None] * .25
sound = (sound + strike) * np.minimum(1, t * 900)[:, None] * np.minimum(1, (seconds - t) * 1.5)[:, None]
# The church answers
for delay, gain in ((.061, .22), (.097, .17), (.163, .12), (.29, .1), (.41, .06)):
    n = int(delay * rate); sound[n:] += sound[:-n, ::-1] * gain
sound *= .8 / np.abs(sound).max()
folder = Path(__file__).resolve().parents[1] / "Assets/Sounds"; folder.mkdir(parents=True, exist_ok=True)
raw = folder / "bell.wav"
with wave.open(str(raw), "wb") as w:
    w.setnchannels(2); w.setsampwidth(2); w.setframerate(rate); w.writeframes((sound * 32767).astype("<i2").tobytes())
subprocess.run(["ffmpeg", "-y", "-loglevel", "error", "-i", str(raw), "-c:a", "libvorbis", "-q:a", "5", str(folder / "bell.ogg")], check=True)
raw.unlink()
