# Sound and music tools

The game's sound effects, background beds and music are made offline on this PC with two open AI models. The finished
files go to `Assets/RealmBound/Resources/Audio` (`Sfx/<id>_<n>.ogg`, `Beds/<id>.ogg`, `Music/<id>.ogg`). The game plays
those and falls back to its code-made sound (`Game/Audio/Sfx.cs`, `MusicSynth.cs`, `AmbientSynth.cs`) for anything
without a file.

| Model | Used for | Licence | Where it lives |
|---|---|---|---|
| [MOSS-SoundEffect v2.0](https://huggingface.co/OpenMOSS-Team/MOSS-SoundEffect-v2.0) (OpenMOSS) | effects and beds | Apache-2.0 | `D:/AI-Audio/MOSS-TTS`, weights in `D:/AI-Audio/models` |
| [ACE-Step 1.5](https://github.com/ace-step/ACE-Step-1.5) | music | MIT; its card allows commercial use of the music | `D:/AI-Audio/ACE-Step-1.5` (weights in `checkpoints`) |

Everything (Python, packages, caches) is on D:. Source `D:/AI-Audio/env.sh` in Git Bash before running anything.

## Files here

- `sounds.py`: every effect, bed and theme with the text the model is given. Effect ids are the names the game plays.
- `make_sfx.py`: effect takes (`--beds` for the background beds) to `D:/AI-Audio/out/sfx/<id>/<seed>.wav`. Resumable.
- `make_music.py`: music takes to `D:/AI-Audio/out/music/<id>/<n>.wav`.
- `finish.py sfx|beds|music`: trims, levels (effects at -18 dB RMS, beds -26, music -21: the code-made sound's levels),
  loops beds and music, and writes the Ogg files. `--report` scores takes without writing. `picks.txt` overrules its choice.
- `fetch.py`: Hugging Face downloads with 64 parallel streams (a single stream can be held to ~0.15 MB/s).

## Running

```bash
source /d/AI-Audio/env.sh
MOSS=/d/AI-Audio/MOSS-TTS/moss_soundeffect_v2/.venv/Scripts/python.exe
$MOSS Tools/Audio/make_sfx.py                 # all effects (twice the takes kept, so finish.py can choose)
$MOSS Tools/Audio/make_sfx.py --beds
(cd /d/AI-Audio/ACE-Step-1.5 && uv run python "$OLDPWD/Tools/Audio/make_music.py")
$MOSS Tools/Audio/finish.py sfx && $MOSS Tools/Audio/finish.py beds && $MOSS Tools/Audio/finish.py music
```

Run one model at a time: both together don't fit in the RTX 4070 Ti's 12 GB.

## Setting up again

```bash
source /d/AI-Audio/env.sh
cd /d/AI-Audio && git clone --depth 1 https://github.com/ACE-Step/ACE-Step-1.5.git && git clone --depth 1 https://github.com/OpenMOSS/MOSS-TTS.git
(cd ACE-Step-1.5 && uv sync && uv run acestep-download)
cd MOSS-TTS/moss_soundeffect_v2 && uv venv --python 3.12 .venv && uv pip install --python .venv/Scripts/python.exe \
   --index-strategy unsafe-best-match --extra-index-url https://download.pytorch.org/whl/cu128 -e ".[torch-cu128]"
.venv/Scripts/python.exe <repo>/Tools/Audio/fetch.py OpenMOSS-Team/MOSS-SoundEffect-v2.0 D:/AI-Audio/models/MOSS-SoundEffect-v2.0
```

`uv` itself is in `D:/AI-Audio/uv` (installed with `UV_INSTALL_DIR`). On Windows MOSS runs with `TORCHDYNAMO_DISABLE=1`
(`make_sfx.py` sets it).
