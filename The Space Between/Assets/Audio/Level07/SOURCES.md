# Level 7 (The Falling Bridge): falling-figure sounds

Every file here was synthesised from scratch on 9 Dec 2026 by
`04_documentation/audio_tools/make_l07_sounds.py` (removed 17 Dec 2026 at the user's request; the sounds it made are kept) (seeded, so it can be made again exactly). No recordings, no
downloads and no third-party material went into them, so nothing here needs a credit.

| Files | Used by | What it is |
|---|---|---|
| FIG_Drop_01-04 | Falling Figures, Drop Sounds | Air rushing past a falling figure |
| FIG_End_01-03 | Falling Figures, End Sounds | A figure going into the fire far below |

The machinery and Line sounds made by the same script (MCH_ and LINE_) were removed on 9 Dec 2026 at the user's
request; the user is looking for sounds online for those slots.

## Skull chamber music (added 12 Dec 2026)

`MUS_L07_Chamber_Intro.wav` and `MUS_L07_Chamber_Loop.wav` are AI-generated music for the Field of Faces (the skull
chamber). No credits are listed yet: the user will add them once everything is in the game.

- **Tool:** ACE-Step 1.5 (MIT licence), run locally from `Desktop\Educations\UE\Ai Skills\ACE-Step-1.5-main`
  (`acestep-v15-turbo` with the `acestep-5Hz-lm-0.6B` planner).
- **Caption:** "Dark ambient, slow evolving drone, deep sub-bass hum, distant wordless choir, ghostly human-like tones
  far away, cavernous long reverb, sparse, eerie, unsettling, cinematic horror atmosphere, no drums, no percussion"
- **Structure tags (no words):** Intro (near silence, low drone), Instrumental (distant voices enter), Build (voices
  swell, darker), Breakdown (sparse, low energy), Outro (fading).
- **Settings:** 150 s, 60 BPM, D minor, 4/4, seed 4108, two takes. Take 1 is used.
- **Raw takes:** `ACE-Step-1.5-main\acestep_output\407ef45a-ff8e-46c1-9cbb-101134376393_1.wav` (used) and `_2.wav`;
  a second caption ("haunting dark ambient soundscape, ghostly hummed voices...", seed 7310) gave
  `f5b70086-baa8-4879-a98b-6d00cee0b7f9_1.wav` and `_2.wav`. Those three are not used: all of them have more
  percussive hits or a steady pulse than take 1.
- **Vocal check:** not run this time (the faster-whisper packages used on 8 Dec are no longer installed). The words
  field held only structure tags, so no sung words were asked for.
- **The cut** (60 BPM, one bar = 4 s), by `04_documentation/audio_tools/cut_l07_chamber_music.py` (removed 17 Dec 2026 at the user's request; the sounds it made are kept) (it remakes both files exactly from take 1):
  - A long dark room tail was added under the whole take (synthetic, seeded noise impulse, about 6 s, 22% wet).
  - Intro = bars 0-9 (40 s). It opens from a muffled 350 Hz low-pass to the full range and rises 9 dB, so the music
    starts quietly and develops.
  - Loop = bars 10-33 (96 s, three 8-bar phrases). Its last 2 s are cross-faded into the 2 s just before its first bar,
    so the wrap continues the way the take does.
  - Peaks at -1 dBFS. 48 kHz stereo, 16-bit.
