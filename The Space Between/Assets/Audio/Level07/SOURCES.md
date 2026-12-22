# Level 7 (The Falling Bridge): falling-figure sounds

Every `FIG_` file here was synthesised from scratch on 9 Dec 2026 by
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

## Skull chamber screams (added 19 Dec 2026)

Seven recordings from Freesound (the first two by JohnsonBrandEditing), all CC0 1.0 (public domain, https://creativecommons.org/publicdomain/zero/1.0/).
No credit is required; naming the authors is a courtesy. The public MP3 previews were downloaded with the user's approval.

| Files | Recording | Used by (Field of Faces Audio) |
|---|---|---|
| SCR_Distant_01 | "human male scream 1", https://freesound.org/people/JohnsonBrandEditing/sounds/243377 | Voice Clips: now and then, from under the floor |
| SCR_Distant_02 | "human male scream 2", https://freesound.org/people/JohnsonBrandEditing/sounds/243376 | Voice Clips |
| SCR_Step_01 to 03 | three short pieces of "human male scream 1" | Step Screams: one on every second footstep |
| SCR_Step_04 to 06 | three short pieces of "human male scream 2" | Step Screams |
| SCR_Distant_03, SCR_Step_07 and 08 | "Man Screaming - Again" by esmayorga, https://freesound.org/people/esmayorga/sounds/569083 | Voice Clips, Step Screams (added 20 Dec 2026, as all below) |
| SCR_Distant_04, SCR_Step_09 and 10 | "Wounded man scream" by joseppujol, https://freesound.org/people/joseppujol/sounds/221544 | Voice Clips, Step Screams |
| SCR_Distant_05 to 07, SCR_Step_11 to 16 | "Man screaming.wav" by Archeos (six screams), https://freesound.org/people/Archeos/sounds/325548 | Voice Clips, Step Screams |
| SCR_Distant_08, SCR_Step_17 and 18 | "A single scream of a young male" by akridiy, https://freesound.org/people/akridiy/sounds/759458 | Voice Clips, Step Screams |
| SCR_Distant_09, SCR_Step_19 and 20 | "Scream 2" by ihitokage, https://freesound.org/people/ihitokage/sounds/656065 | Voice Clips, Step Screams |

What was done to them: the start softened, low and high tones cut, darker echoes and a long dark hall added (synthetic), so
they sound far away. 48 kHz mono, 16-bit.

On 22 Dec 2026 the quiet start (28 to 183 ms) of the 20 `SCR_Step_` files was cut, so each one begins with the scream itself and is
heard in the same moment as the faces appear. Their loudness is unchanged.
