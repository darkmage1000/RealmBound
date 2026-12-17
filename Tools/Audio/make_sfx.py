"""Make candidate takes of every effect and background bed with MOSS-SoundEffect v2.0, run in its own environment:

    D:/AI-Audio/MOSS-TTS/moss_soundeffect_v2/.venv/Scripts/python.exe Tools/Audio/make_sfx.py [--only mine,chop] [--cands 8] [--beds]

Takes go to D:/AI-Audio/out/sfx/<id>/<seed>.wav (48 kHz); a take already there is skipped, so a run can be stopped
and resumed. finish.py then picks, trims and converts the ones the game keeps.
"""
import argparse, os, sys, time
from pathlib import Path

os.environ.setdefault("TORCHDYNAMO_DISABLE", "1")   # torch.compile/Triton is not available on Windows
import torch
import soundfile as sf

sys.path.insert(0, str(Path(__file__).resolve().parent))
from sounds import SFX, BEDS

MOSS = Path("D:/AI-Audio/MOSS-TTS")
OUT = Path("D:/AI-Audio/out")   # effects in out/sfx/<id>, beds in out/beds/<id> ("mine" is both)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--only", default="")
    ap.add_argument("--cands", type=int, default=0, help="takes to make per id (default: twice the takes kept)")
    ap.add_argument("--beds", action="store_true", help="make the background beds instead of the effects")
    ap.add_argument("--steps", type=int, default=100)
    ap.add_argument("--model", default="D:/AI-Audio/models/MOSS-SoundEffect-v2.0")   # fetched by fetch.py
    a = ap.parse_args()

    sys.path.insert(0, str(MOSS))
    from moss_soundeffect_v2 import MossSoundEffectPipeline
    pipe = MossSoundEffectPipeline.from_pretrained(a.model, torch_dtype=torch.bfloat16, device="cuda")
    # all of it doesn't fit a 12 GB card at once (it spills into shared memory and runs ~10x slower): keep each part in
    # system memory and move it onto the card only while it works (text encoder, then the DiT, then the decoder)
    pipe.engine.vram_management_enabled = True
    pipe.engine.load_models_to_device([])
    torch.cuda.empty_cache()

    jobs = {k: (30.0, 3, p) for k, p in BEDS.items()} if a.beds else SFX
    only = set(filter(None, a.only.split(",")))
    for sid, (secs, keep, prompt) in jobs.items():
        if only and sid not in only: continue
        d = OUT / ("beds" if a.beds else "sfx") / sid; d.mkdir(parents=True, exist_ok=True)
        n = a.cands or keep * 2
        for seed in range(1, n + 1):
            f = d / f"{seed}.wav"
            if f.exists(): continue
            t = time.time()
            audio = pipe(prompt=prompt, seconds=secs, num_inference_steps=a.steps, cfg_scale=4.0, sigma_shift=5.0, seed=seed * 7919)
            sf.write(str(f), audio[0].detach().float().cpu().numpy().T, pipe.sample_rate)   # soundfile: torchaudio's writer needs FFmpeg
            print(f"{sid} {seed}/{n} {time.time() - t:.1f}s", flush=True)


if __name__ == "__main__":
    main()
