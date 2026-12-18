"""Turn the AI takes into the game's sound files, run in the MOSS environment (it has numpy, torch and soundfile):

    D:/AI-Audio/MOSS-TTS/moss_soundeffect_v2/.venv/Scripts/python.exe Tools/Audio/finish.py [sfx|beds|music] [--only ids] [--report]

Effects: each take is made mono, trimmed to the sound (from just before it starts to where it dies away), given a short
fade, levelled to a common loudness and scored; the best `keep` takes are written as <id>_1.ogg... Background beds: two
takes are joined with long crossfades into one seamless loop. Music: the track is trimmed and its end crossfaded into
its start so it loops. --report prints every take's score without writing anything.

Picks can be overruled in picks.txt beside this file ("mine 3,5,1" keeps takes 3, 5 and 1 of mine, in that order).
"""
import argparse, sys
from pathlib import Path
import numpy as np
import soundfile as sf
import torch, torchaudio

sys.path.insert(0, str(Path(__file__).resolve().parent))
from sounds import SFX, BEDS, MUSIC

ROOT = Path(__file__).resolve().parents[2]
RES = ROOT / "Assets/RealmBound/Resources/Audio"
OUT = Path("D:/AI-Audio/out")
RATE = 44100

# loudness each kind of effect is levelled to (RMS of the sounding part, dBFS); interface sounds sit under the world
# dB RMS of the sounding part; the owner found the fishing splash and reel, the furnace and fletching too loud
LEVEL = {"click": -24, "page": -24, "pm": -22, "coins": -20, "levelup": -19, "quest": -19, "death": -20, "splash": -26, "reel": -26, "fire": -26, "fletch": -25}
DEFAULT_LEVEL = -18
# at most this long, faded out over the last 150 ms: the stony mining strike keeps its gravel tumbling, then stops
CAP = {"mine": 0.9, "quest": (1.0, 0.4)}   # (seconds, fade): quest keeps its opening and fades gently instead of stopping short
# played slower without changing pitch (librosa time stretch); the owner found a stretched tinker worse, so none for now
SLOW = {}
# everything above this many Hz removed: the model hears "magical" as a high fizz the owner found like nails on a chalkboard
LOWPASS = {"rune": 5000, "spell": 6000}   # keeps some sparkle; the screech sat at 10 to 13 kHz
# one blow each: the take is cut at the first gap of silence after the sound starts (the model likes to repeat a chop)
ONE_SHOT = {"click", "chop", "smith", "hit", "miss", "hurt", "trap", "agility", "page", "coins"}


def load(f, mono=True):
    d, sr = sf.read(str(f), dtype="float32", always_2d=True)      # soundfile: torchaudio's loader needs FFmpeg
    w = torch.from_numpy(d.T.copy())
    if sr != RATE: w = torchaudio.functional.resample(w, sr, RATE)
    x = w.numpy().astype(np.float64)
    return x.mean(0) if mono else x


def db(x): return 20 * np.log10(max(x, 1e-9))


def env(x, win=0.01):
    n = max(1, int(win * RATE)); k = len(x) // n
    return np.sqrt((x[:k * n].reshape(k, n) ** 2).mean(1)), n


def trim(x, secs, one_shot=False):
    """From 10 ms before the sound starts to where it has died away for good, at most secs long. A one-shot ends at the
    first 120 ms of quiet (35 dB under the loudest point so far) after it starts."""
    e, n = env(x)
    if e.max() <= 0: return None
    top = e.max()
    on = np.argmax(e > top * 10 ** (-30 / 20))
    above = np.where(e > top * 10 ** (-42 / 20))[0]
    off = above[-1] + 1
    if one_shot:
        quiet, run, peak, low, low_at = int(0.12 * RATE / n), 0, 0.0, 1e9, on
        for i in range(on, len(e)):
            peak = max(peak, e[i])
            run = run + 1 if e[i] < peak * 10 ** (-35 / 20) else 0
            if run >= quiet: off = min(off, i - run + 1); break
            if i - on > int(0.08 * RATE / n):                # a second blow: a jump of 12 dB from the trough after the first
                if e[i] < low: low, low_at = e[i], i
                if e[i] > low * 10 ** (12 / 20) and e[i] > peak * 10 ** (-15 / 20): off = min(off, low_at); break
    a = max(0, on * n - int(0.01 * RATE)); b = min(len(x), off * n + int(0.04 * RATE), a + int(secs * RATE))
    y = x[a:b].copy()
    fi, fo = int(0.004 * RATE), min(int(0.06 * RATE), len(y) // 3)
    y[:fi] *= np.linspace(0, 1, fi); y[-fo:] *= np.linspace(1, 0, fo) ** 2
    return y


def cap(y, secs, fade=0.15):
    if isinstance(secs, tuple): secs, fade = secs
    if len(y) <= secs * RATE: return y
    y = y[:int(secs * RATE)].copy(); fo = int(fade * RATE)
    y[-fo:] *= np.linspace(1, 0, fo) ** 2
    return y


def level(y, target):
    e, n = env(y)
    act = e[e > e.max() * 0.1]
    rms = np.sqrt((act ** 2).mean()) if len(act) else 1e-9
    y = y * 10 ** ((target - db(rms)) / 20)
    pk = np.abs(y).max()
    return y * (0.89 / pk) if pk > 0.89 else y      # never above -1 dB


def score(x, y, secs):
    """Higher is better: the sound starts promptly, fills a sensible part of the ask, is clean, not clipped or buried."""
    e, n = env(x)
    top = e.max(); s = 0.0
    on = np.argmax(e > top * 10 ** (-30 / 20)) * n / RATE
    s -= min(on, 3) * 1.0                                  # the model put the sound near the start
    dur = len(y) / RATE
    s -= abs(np.log((dur + 0.05) / (secs * 0.6 + 0.05))) * 0.6
    floor = np.percentile(e, 10)
    s += min(db(top) - db(floor + 1e-9), 60) / 20          # a clear sound over little noise
    clip = (np.abs(x) > 0.985).mean()
    s -= clip * 200
    return s, on, dur


def picks():
    f = Path(__file__).with_name("picks.txt"); p = {}
    if f.exists():
        for line in f.read_text().splitlines():
            line = line.split("#")[0].strip()
            if line: k, v = line.split(None, 1); p[k] = [int(t) for t in v.replace(" ", "").split(",")]
    return p


def write(path, y, stereo=False):
    path.parent.mkdir(parents=True, exist_ok=True)
    data = (y.T if stereo else y).astype(np.float32)
    # in blocks: libsndfile's Vorbis writer crashes on one big buffer
    with sf.SoundFile(str(path), "w", RATE, 2 if stereo else 1, format="OGG", subtype="VORBIS") as f:
        for i in range(0, len(data), 16384): f.write(data[i:i + 16384])


def clear(folder, sid):
    for f in folder.glob(f"{sid}_*.ogg"): f.unlink()
    for f in folder.glob(f"{sid}_*.ogg.meta"):           # Unity's import settings for takes no longer there
        if not f.with_suffix("").exists(): f.unlink()


def do_sfx(only, report, preview=False):
    chosen = picks()
    for sid, (secs, keep, _) in SFX.items():
        if only and sid not in only: continue
        takes = sorted((OUT / "sfx" / sid).glob("*.wav"), key=lambda f: int(f.stem))
        if not takes: continue
        rows = []
        for f in takes:
            x = load(f); y = trim(x, secs, sid in ONE_SHOT)
            if y is not None and sid in CAP: y = cap(y, CAP[sid])
            if y is not None and sid in LOWPASS:
                w = torch.from_numpy(y.astype(np.float32))[None]
                for _ in range(3): w = torchaudio.functional.lowpass_biquad(w, RATE, LOWPASS[sid])   # steep: three passes
                y = w[0].numpy().astype(np.float64)
            if y is not None and sid in SLOW:
                import librosa
                y = librosa.effects.time_stretch(y.astype(np.float32), rate=SLOW[sid]).astype(np.float64)
            if y is None or len(y) < RATE * 0.05: continue
            s, on, dur = score(x, y, secs)
            rows.append((s, int(f.stem), y, on, dur))
        rows.sort(key=lambda r: -r[0])
        if sid in chosen:
            by = {r[1]: r for r in rows}; rows = [by[k] for k in chosen[sid] if k in by] + [r for r in rows if r[1] not in chosen[sid]]
            keep = len(chosen[sid])
        print(f"{sid:8} " + "  ".join(f"#{r[1]}:{r[0]:+.1f} ({r[4]:.2f}s)" + ("*" if i < keep else "") for i, r in enumerate(rows)))
        if report: continue
        if preview:   # every take, best first, to listen to
            for i, r in enumerate(rows): write(OUT / "preview" / f"sfx_{sid}_{i + 1}_take{r[1]}.ogg", level(r[2], LEVEL.get(sid, DEFAULT_LEVEL)))
            continue
        dst = RES / "Sfx"; clear(dst, sid)
        for i, r in enumerate(rows[:keep]):
            write(dst / f"{sid}_{i + 1}.ogg", level(r[2], LEVEL.get(sid, DEFAULT_LEVEL)))


def loop(x, fade):
    """The end crossfaded (equal power) into the start: plays seamlessly on repeat. x is (ch, n)."""
    f = int(fade * RATE)
    head, body, tail = x[:, :f], x[:, f:-f], x[:, -f:]
    t = np.linspace(0, np.pi / 2, f)
    return np.concatenate([body, tail * np.cos(t) + head * np.sin(t)], axis=1)


def join(a, b, fade):
    f = int(fade * RATE); t = np.linspace(0, np.pi / 2, f)
    return np.concatenate([a[:, :-f], a[:, -f:] * np.cos(t) + b[:, :f] * np.sin(t), b[:, f:]], axis=1)


def rms_to(x, target):
    r = np.sqrt((x ** 2).mean()); x = x * 10 ** ((target - db(r)) / 20)
    pk = np.abs(x).max()
    return x * (0.89 / pk) if pk > 0.89 else x


def stereo(f):
    x = load(f, mono=False)
    if x.ndim == 1: x = x[None]
    if x.shape[0] == 1: x = np.repeat(x, 2, 0)
    return x[:2]


def do_beds(only, report):
    chosen = picks()
    for sid in BEDS:
        if only and sid not in only: continue
        takes = sorted((OUT / "beds" / sid).glob("*.wav"), key=lambda f: int(f.stem))
        if len(takes) < 2: continue
        order = chosen.get("bed:" + sid, [int(f.stem) for f in takes])[:2]   # picks.txt: "bed:camp 2,3" ("camp" is the music)
        a, b = (stereo(OUT / "beds" / sid / f"{k}.wav") for k in order)
        trim_ = int(0.5 * RATE); a, b = a[:, trim_:-trim_], b[:, trim_:-trim_]   # the model's fade in and out
        y = rms_to(loop(join(a, b, 4.0), 4.0), -26)
        print(f"{sid:8} takes {order} -> {y.shape[1] / RATE:.1f}s")
        if not report: write(RES / "Beds" / f"{sid}.ogg", y, stereo=True)


def music_loop(f):
    x = stereo(f)
    e, n = env(x.mean(0), 0.05)
    on = np.argmax(e > e.max() * 0.05) * n                       # skip silence before the music starts
    above = np.where(e > e.max() * 0.05)[0]; off = (above[-1] + 1) * n
    x = x[:, on:off]
    cut = int(x.shape[1] - 6 * RATE)                             # drop the closing bars: the loop returns to the start instead
    return rms_to(loop(x[:, :cut], 5.0), -21)   # the code-made themes sit at -21 dB RMS


def do_music(only, report, src="music", preview=False):
    """Writes the picked take of each theme into the game; with preview, every take to out/preview to listen to."""
    for sid in MUSIC:
        if only and sid not in only: continue
        takes = sorted((OUT / src / sid).glob("*.wav"), key=lambda f: int(f.stem))
        if not takes: continue
        if preview:
            for f in takes:
                dst = OUT / "preview" / f"{src}_{sid}_{f.stem}.ogg"
                if not dst.exists(): write(dst, music_loop(f), stereo=True); print(dst)
            continue
        pick = picks().get(src + ":" + sid, picks().get(sid, [1]))[0]
        f = OUT / src / sid / f"{pick}.wav"
        y = music_loop(f)
        print(f"{sid:10} {src}/{f.name} -> {y.shape[1] / RATE:.1f}s")
        if not report: write(RES / "Music" / f"{sid}.ogg", y, stereo=True)


if __name__ == "__main__":
    ap = argparse.ArgumentParser()
    ap.add_argument("what", choices=["sfx", "beds", "music"])
    ap.add_argument("--only", default="")
    ap.add_argument("--report", action="store_true")
    ap.add_argument("--src", default="music", help="music takes folder under D:/AI-Audio/out (music, music_xl)")
    ap.add_argument("--preview", action="store_true", help="every take to out/preview to listen to (music looped; effects trimmed and levelled, best first)")
    a = ap.parse_args()
    only = set(filter(None, a.only.split(",")))
    if a.what == "music": do_music(only, a.report, a.src, a.preview)
    elif a.what == "sfx": do_sfx(only, a.report, a.preview)
    else: do_beds(only, a.report)
