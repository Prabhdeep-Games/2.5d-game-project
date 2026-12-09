# L01 chase music: sources

The four `Chase_L01_*.wav` files in this folder are AI-generated music, made on 8 Dec 2026 for the L01 Sector Pursuit chase. No credits are listed yet: the user will add them once everything is in the game.

## How they were made

- **Tool:** ACE-Step 1.5 (MIT licence), run locally on this PC from `Desktop\Educations\UE\Ai Skills\ACE-Step-1.5-main`. Models: `acestep-v15-turbo` (DiT) with the `acestep-5Hz-lm-0.6B` planner.
- **Caption:** "dark cinematic electronic chase score, relentless driving synth bass ostinato, tight industrial percussion, metallic impacts, tense staccato low strings, cold clinical atmosphere, brutalist facility, urgent pursuit, sparse minor-key motif, instrumental, no vocals, polished game soundtrack"
- **Structure tags (no words):** Intro (tense pulse), Instrumental (driving), Build, Instrumental (high energy), Breakdown, Build, Instrumental (relentless), Outro.
- **Settings:** 150 s, 140 BPM, D minor, 4/4, two takes in one batch. Seeds 3142369751 (take 1) and 860793876 (take 2).
- **Vocal check:** Whisper (small.en) found no sung or spoken words in either take.
- **The raw takes** stay in `ACE-Step-1.5-main\acestep_output\4eddcc34-035f-4fee-a653-114398a811ac_1.wav` and `_2.wav`.

## The files

At 140 BPM one bar is 1.714 s. Every cut is on a bar line, and every loop is a whole number of 8-bar phrases.

| File | From | Length | Use |
|---|---|---|---|
| `Chase_L01_Intro.wav` | Take 1, bars 0-7 | 13.714 s | Plays once when the chase starts (in L01). |
| `Chase_L01_Loop.wav` | Take 1, bars 8-71 | 109.714 s (64 bars) | Loops after the intro (in L01). It includes the take's breakdown (bars 40-47). |
| `Chase_L01_Alt_Intro.wav` | Take 2, bars 0-39 | 68.571 s | Alternate, not used: a longer build. |
| `Chase_L01_Alt_Loop.wav` | Take 2, bars 40-71 | 54.857 s (32 bars) | Alternate loop, not used. |

- **The seam:** each loop's last 60 ms is cross-faded into the audio just before its first bar, so the wrap continues the way the original take does.
- **Levels:** peaks are at -1 dBFS (no gain change was needed). 48 kHz stereo, 16-bit.
- **Import:** Compressed In Memory, Vorbis quality 70, Preload Audio Data on, so the loop is gapless and the intro hands over on the exact sample.
