"""Make candidate takes of every music theme with ACE-Step 1.5, run in its own environment:

    cd D:/AI-Audio/ACE-Step-1.5 && uv run python <repo>/Tools/Audio/make_music.py [--only wilds] [--cands 3]

Takes go to D:/AI-Audio/out/music/<id>/<n>.wav; a take already there is skipped. finish.py makes them loop.
"""
import argparse, os, shutil, sys, time
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
from sounds import MUSIC

ACE = Path("D:/AI-Audio/ACE-Step-1.5")
# tempo, key and metre for each theme, kept the same as the code-made themes so the cities keep their character
META = {
    "wilds": (104, "D minor", "4"), "highcrown": (84, "C major", "4"), "rimehold": (60, "C# minor", "4"),
    "corvane": (104, "E major", "3"), "goldhallow": (76, "D# major", "4"), "zarathel": (88, "D minor", "4"),
    "dungeon": (52, "A minor", "4"), "camp": (96, "B minor", "4"), "boss": (104, "D minor", "4"), "boss_delve": (88, "D minor", "4"),
    "title": (96, "D minor", "4"),
}


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--only", default="")
    ap.add_argument("--cands", type=int, default=2)
    ap.add_argument("--backend", default="pt")
    ap.add_argument("--dit", default="acestep-v15-turbo", help="acestep-v15-xl-turbo: the 4B model, better but slower on 12 GB")
    ap.add_argument("--out", default="", help="folder under D:/AI-Audio/out for the takes (default: music, or music_xl for an XL model)")
    a = ap.parse_args()

    sys.path.insert(0, str(ACE)); os.chdir(ACE)
    from acestep.handler import AceStepHandler
    from acestep.llm_inference import LLMHandler
    from acestep.inference import GenerationParams, GenerationConfig, generate_music

    xl = "-xl-" in a.dit
    out = Path("D:/AI-Audio/out") / (a.out or ("music_xl" if xl else "music"))
    dit = AceStepHandler()
    # the 4B model only fits a 12 GB card with the text encoder and VAE moved off it between uses
    msg, ok = dit.initialize_service(project_root=str(ACE), config_path=a.dit, device="cuda", offload_to_cpu=xl)
    if not ok: sys.exit("DiT: " + msg)
    lm = LLMHandler()
    msg, ok = lm.initialize(checkpoint_dir=str(ACE / "checkpoints"), lm_model_path="acestep-5Hz-lm-1.7B", backend=a.backend, device="cuda", offload_to_cpu=xl, dtype=None)
    if not ok: sys.exit("LM: " + msg)

    only = set(filter(None, a.only.split(",")))
    for sid, (secs, caption) in MUSIC.items():
        if only and sid not in only: continue
        d = out / sid; d.mkdir(parents=True, exist_ok=True)
        bpm, key, ts = META[sid]
        for k in range(1, a.cands + 1):
            f = d / f"{k}.wav"
            if f.exists(): continue
            t = time.time()
            p = GenerationParams(task_type="text2music", thinking=True, caption=caption, lyrics="[Instrumental]", instrumental=True,
                                 bpm=bpm, keyscale=key, timesignature=ts, duration=secs, inference_steps=8, guidance_scale=1.0, seed=k * 1009 + len(sid))
            r = generate_music(dit, lm, params=p, config=GenerationConfig(batch_size=1, audio_format="wav"), save_dir=str(d / "tmp"))
            if not r.success: print(f"{sid} {k} FAILED: {r.status_message}", flush=True); continue
            shutil.move(r.audios[0]["path"], f)
            print(f"{sid} {k}/{a.cands} {time.time() - t:.0f}s", flush=True)
        shutil.rmtree(d / "tmp", ignore_errors=True)


if __name__ == "__main__":
    main()
