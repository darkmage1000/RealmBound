"""Download a Hugging Face model repo (or some of its files) with many parallel ranged requests.

Hugging Face can hold a single download stream to ~0.15 MB/s; this splits each file into pieces fetched at once.

    <any python with requests> Tools/Audio/fetch.py OpenMOSS-Team/MOSS-SoundEffect-v2.0 D:/AI-Audio/models/MOSS-SoundEffect-v2.0 [--only prefix] [--streams 64]
"""
import argparse, os, sys, threading, time
from concurrent.futures import ThreadPoolExecutor
import requests

PIECE = 8 * 1024 * 1024


def files(repo):
    r = requests.get(f"https://huggingface.co/api/models/{repo}?blobs=true", timeout=30); r.raise_for_status()
    return [(s["rfilename"], s.get("size") or 0) for s in r.json()["siblings"]]


def fetch(repo, name, size, dst, streams):
    out = os.path.join(dst, name)
    if os.path.exists(out) and os.path.getsize(out) == size: return 0
    os.makedirs(os.path.dirname(out), exist_ok=True)
    url = f"https://huggingface.co/{repo}/resolve/main/{name}"
    real = requests.head(url, allow_redirects=False, timeout=30).headers.get("location", url)
    if real.startswith("/"): real = "https://huggingface.co" + real
    part = out + ".part"
    with open(part, "wb") as f: f.truncate(size)
    lock = threading.Lock(); done = [0]

    def piece(a):
        b = min(a + PIECE, size) - 1
        for tries in range(8):
            try:
                r = requests.get(real, headers={"Range": f"bytes={a}-{b}"}, timeout=60)
                if r.status_code in (200, 206) and len(r.content) == b - a + 1:
                    with lock:
                        with open(part, "r+b") as f: f.seek(a); f.write(r.content)
                        done[0] += len(r.content)
                    return
            except requests.RequestException:
                pass
            time.sleep(2 + tries * 2)
        raise RuntimeError(f"{name}: piece at {a} failed")

    t = time.time()
    with ThreadPoolExecutor(streams) as ex:
        futs = [ex.submit(piece, a) for a in range(0, size, PIECE)]
        while not all(f.done() for f in futs):
            time.sleep(15)
            print(f"  {name}: {done[0] / 1e6:.0f}/{size / 1e6:.0f} MB, {done[0] / 1e6 / (time.time() - t):.1f} MB/s", flush=True)
        for f in futs: f.result()
    os.replace(part, out)
    return size


if __name__ == "__main__":
    ap = argparse.ArgumentParser()
    ap.add_argument("repo"); ap.add_argument("dst")
    ap.add_argument("--only", default="")
    ap.add_argument("--streams", type=int, default=64)
    a = ap.parse_args()
    for name, size in files(a.repo):
        if a.only and not name.startswith(a.only): continue
        if size < 20e6:   # small files: one request is fine
            out = os.path.join(a.dst, name)
            if os.path.exists(out) and os.path.getsize(out) == size: continue
            os.makedirs(os.path.dirname(out), exist_ok=True)
            r = requests.get(f"https://huggingface.co/{a.repo}/resolve/main/{name}", timeout=120); r.raise_for_status()
            open(out, "wb").write(r.content)
        else:
            fetch(a.repo, name, size, a.dst, a.streams)
        print(f"OK {name}", flush=True)
    print("ALL DONE", flush=True)
