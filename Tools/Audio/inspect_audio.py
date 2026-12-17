"""Draw sound files as pictures (a log-frequency spectrogram over a loudness line) so takes can be checked by eye.

    <MOSS python> Tools/Audio/inspect_audio.py out.png a.wav b.ogg ... [--cols 4] [--height 180]
"""
import argparse, sys
import numpy as np
import torch
import soundfile as sf
from PIL import Image, ImageDraw


def picture(f, w, h):
    d, sr = sf.read(f, dtype='float32', always_2d=True)
    x = torch.from_numpy(d.mean(1))
    n_fft = 2048 if len(x) > sr * 8 else 1024
    hop = max(64, len(x) // w)
    s = torch.stft(x, n_fft, hop, window=torch.hann_window(n_fft), return_complex=True).abs().numpy()
    freqs = np.linspace(0, sr / 2, s.shape[0])
    # log-frequency rows from 40 Hz to 16 kHz
    rows = np.geomspace(40, min(16000, sr / 2), h - 40)
    idx = np.clip(np.searchsorted(freqs, rows), 0, s.shape[0] - 1)
    img = 20 * np.log10(s[idx] + 1e-6)
    img = np.clip((img - (img.max() - 70)) / 70, 0, 1)[::-1]
    cols = np.linspace(0, img.shape[1] - 1, w).astype(int)
    img = img[:, cols]
    rgb = np.stack([img ** 0.7 * 255, img ** 1.6 * 230, (1 - img) * 60 + img ** 3 * 255], -1).astype(np.uint8)
    pic = Image.new("RGB", (w, h), (12, 12, 16)); pic.paste(Image.fromarray(rgb), (0, 0))
    d = ImageDraw.Draw(pic)
    # loudness line (dB of RMS per column) in the strip below
    seg = np.array_split(x.numpy(), w)
    lv = [20 * np.log10(np.sqrt((g ** 2).mean()) + 1e-9) if len(g) else -90 for g in seg]
    pts = [(i, h - 4 - int(np.clip((v + 60) / 60, 0, 1) * 30)) for i, v in enumerate(lv)]
    d.line(pts, fill=(120, 220, 140))
    secs = len(x) / sr
    d.text((4, h - 40), f"{f.replace(chr(92), '/').split('/')[-2]}/{f.replace(chr(92), '/').split('/')[-1]}  {secs:.1f}s", fill=(255, 255, 255))
    step = 1 if secs < 4 else 5 if secs < 40 else 30
    for t in np.arange(step, secs, step): d.line([(int(t / secs * w), h - 40), (int(t / secs * w), h - 34)], fill=(200, 200, 200))
    return pic


if __name__ == "__main__":
    ap = argparse.ArgumentParser()
    ap.add_argument("out"); ap.add_argument("files", nargs="+")
    ap.add_argument("--cols", type=int, default=4); ap.add_argument("--width", type=int, default=0); ap.add_argument("--height", type=int, default=180)
    a = ap.parse_args()
    cols = min(a.cols, len(a.files)); w = a.width or (1600 // cols)
    rows = (len(a.files) + cols - 1) // cols
    sheet = Image.new("RGB", (cols * w, rows * a.height), (0, 0, 0))
    for i, f in enumerate(a.files):
        sheet.paste(picture(f, w - 4, a.height - 4), ((i % cols) * w, (i // cols) * a.height))
    sheet.save(a.out)
    print(a.out)
