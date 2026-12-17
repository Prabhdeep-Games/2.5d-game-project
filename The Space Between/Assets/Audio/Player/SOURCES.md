# Player sounds: sources and licences

Cut on 26 Nov 2026 into single mono clips (fades added, each set matched in level). Credits stay empty until the
user supplies them; this list is what to credit then.

| Clips | Source | Author | Licence | Credit needed |
|---|---|---|---|---|
| `VOC_Jump_01` to `VOC_Jump_04` | Freesound pack "Male jumping and landing" (https://freesound.org/people/pekena_larva/packs/37220/): VOC_Male_Jump_01 to 04 (sounds 667293, 667292, 667291, 667290) | pekena_larva | CC BY 4.0 | **Yes**: "VOC_Male_Jump_01-04 by pekena_larva (freesound.org), CC BY 4.0" |
| `FS_Walk_01` to `FS_Walk_06` | Pixabay "Footsteps, Concrete" (https://pixabay.com/sound-effects/footsteps-concrete-26375/), file `freesound_community-footsteps-concrete-26375.mp3` | freesound_community (Pixabay) | Pixabay Content License | No |
| `FS_Run_01` to `FS_Run_06` | Pixabay "footsteps cellar" (https://pixabay.com/sound-effects/film-special-effects-footsteps-cellar-26890/), file `freesound_community-footsteps-cellar-26890.mp3` | freesound_community (Pixabay) | Pixabay Content License | No |
| `SFX_Slide_01` to `SFX_Slide_03` | Pixabay "footstep_concrete_walking_running_scuff_clean_concrete_dry_hard-001" (https://pixabay.com/sound-effects/film-special-effects-footstep-concrete-walking-running-scuff-clean-concrete-dry-hard-001-61491/), downloaded 26 Nov 2026 with the user's OK; scuffs at 145.9 s, 151.1 s and 91.2 s | EricsSoundschmiede (Freesound), via freesound_community (Pixabay) | Pixabay Content License | No |
| `FS_Metal_Walk_01` to `06`, `FS_Metal_Run_01` to `06` | Made on 8 Dec 2026 from `FS_Walk_01` to `06` and `FS_Run_01` to `06` above (no download): each concrete step drives a synthesised steel-tread ring and a short loose-plate rattle. Script: `04_documentation/audio_tools/make_metal_steps.py` (removed 17 Dec 2026 at the user's request; the sounds it made are kept) (seeded, so it rebuilds the same set) | freesound_community (Pixabay) for the source steps; the processing is ours | Pixabay Content License (source steps) | No |

## How they were taken
- **Jump grunts:** the user's screen recording `Videos/Screen Recordings/Jump sounds.mp4` (26 Nov 2026), which plays the Freesound previews.
  - Each clip is cut from the moment its preview starts.
  - The take-off grunts (described "while executing a jump") are used.
  - The pack's landing grunts (Land_01 to 04, Jump_05, Jump_06) are in the same recording, unused.
  - The original WAVs need a Freesound login to download, and would be cleaner than the browser preview.
- **Footsteps:** the two Pixabay files in the user's Downloads.
  - Walking steps: the steady first 13 s of "concrete".
  - Running steps: "cellar", cut short so its room noise stays out.
- **Metal steps (8 Dec 2026):** for the spiral stairs in L06 and L07, played through a Footstep Surface on each stair and top landing.
  - Each concrete step's own transient (high-passed) is kept, and also drives a steel-tread resonance: a low thump plus eight plate modes from 430 Hz to 6 kHz, which fade out within about 0.3 s.
  - A quiet two- or three-tap rattle of a loose plate follows.
  - The mode tunings vary a little from clip to clip.
  - Loudness: walking -24 dB RMS, running -20 dB RMS, about 2 dB above the concrete sets.
  - Lengths: 0.5 s walking, 0.34 s running.
