# Facility announcements: sources

The facility's intercom voice. Every line is one of the user's own recordings in `Assets/Audio/Vrinda_Voice_recordings`, added 7 Dec 2026. No credits are listed yet: the user will add them once everything is in the game.

## The recordings

The recordings arrived as "New Recording 90" to "New Recording 106" (audio-only MP4, AAC). Each was renamed after what is said in it, with its .meta (and GUID) kept. The words below come from a Whisper (small.en) transcription of each recording, which heard every line as written here.

| Recording | Renamed to (Vrinda_Voice_recordings) | Line |
|---|---|---|
| 90 | VO_Transport_Sequence_Complete.m4a.mp4 | "Transport sequence complete." |
| 91 | VO_All_Containment_Units_Remain_Secured.m4a.mp4 | "All containment units remain secured." |
| 92 | VO_Proceeding_With_Standard_Facility_Operations.m4a.mp4 | "Proceeding with standard facility operations." |
| 93 | VO_Unauthorized_Movement_Detected.m4a.mp4 | "Unauthorized movement detected." |
| 94 | VO_Access_To_This_Sector_Is_Restricted.m4a.mp4 | "Access to this sector is restricted." |
| 95 | VO_Please_Remain_Within_The_Designated_Area.m4a.mp4 | "Please remain within the designated area." |
| 96 | VO_Security_Lockdown_Has_Been_Initiated.m4a.mp4 | "Security lockdown has been initiated." |
| 97 | VO_Movement_Outside_The_Permitted_Route_Detected.m4a.mp4 | "Movement outside the permitted route has been detected." |
| 98 | VO_Containment_Integrity_Compromised.m4a.mp4 | "Containment integrity compromised." |
| 99 | VO_An_Irregularity_Has_Been_Detected.m4a.mp4 | "An irregularity has been detected." |
| 100 | VO_Containment_Status_Requires_Attention.m4a.mp4 | "Containment status requires attention." |
| 101 | VO_Please_Await_Further_Instructions.m4a.mp4 | "Please await further instructions." |
| 102 | VO_Spatial_Alignment_Error_Detected.m4a.mp4 | "Spatial alignment error detected." |
| 103 | VO_System_Stability_Is_No_Longer_Guaranteed.m4a.mp4 | "System stability is no longer guaranteed." |
| 104 | VO_Restoring_Standard_Operating_Conditions.m4a.mp4 | "Restoring standard operating conditions." |
| 105 | VO_Please_Remain_Where_You_Are.m4a.mp4 | "Please remain where you are." |
| 106 | VO_Anomaly_Detected.m4a.mp4 | "Anomaly detected." |

Unity can't play these MP4 files as audio clips (it imports them as video and logs "Could not find supported video track"). The game uses the WAV files below instead; the originals are kept unchanged.

## Files in this folder

- `Voice/VO_<Line>.wav`: the recording trimmed to the speech (50 ms before, 120 ms after), levelled to the same speech loudness (-20 dB RMS), 48 kHz mono 16-bit. Clean, with no effect.
- `ANN_<Line>.wav`: the finished announcement, as played in the game:
  1. radio static fades in (0.2 s) and stays under everything, about 17 dB below the voice;
  2. the intercom beeps at 0.25 s;
  3. the voice starts at 2.55 s;
  4. the static fades out 0.35 s after the voice ends, and the hall rings on for about 1.5 s.

  The whole mix then goes through a station public address treatment: a horn speaker (nothing much below 200 Hz or above 6 kHz, a lift around 1.9 kHz, a little grit) and a long hard hall (late answers from speakers further along, then a dark 1.8 s tail at 30% of the dry level). Peak -3 dBFS.
- `ANN_Anomaly_Detected_Security_Lockdown.wav`: lines 106 and 96 in one announcement. Not used in any scene since the second pass (each line plays on its own now); kept in case it is wanted.

## Other sounds in the announcements

- `Audio/Music/Intercom_Chime.wav`: the beeps (already in the project; see the 1 Dec audio notes).
- `Audio/Music/Radio_Static.mp3`: the static bed. Only its steady part is used, looped with 0.3 s crossfades.

Both files are unchanged.
