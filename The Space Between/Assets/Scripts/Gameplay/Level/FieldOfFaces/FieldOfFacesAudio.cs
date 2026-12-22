using System.Collections.Generic;
using UnityEngine;

namespace TheSpaceBetween
{
    /// <summary>
    /// The sound of the Field of Faces, answering how the protagonist moves:
    /// - Walking: a small clank of plates with each footstep (Walk Clanks), over the usual metal footsteps.
    /// - Running: faster, harder impacts (Run Clanks).
    /// - Skulls rising from the floor: a short scream from under the foot in the same moment (Step Screams).
    /// - Landing: a heavier impact (Landing Impacts).
    /// - Heavy landing: a crash (Heavy Crashes) and a stronger scream far off (Distant Screams), with the large ghost.
    /// - A small ghost rising: a faint scream (Faint Screams).
    /// Under it all: indistinct voices beneath the floor (Voice Clips, played by the Underfloor Voices sources placed under
    /// the plates, muffled by their low-pass filters), a low drone (Drone), the chamber's long reverb (an Audio Reverb
    /// Zone in the scene) and silences: now and then the voices stop and the drone sinks for a while. The voices are never
    /// heard before the first faces (nor, after a return to the checkpoint, before they have risen again), and while the
    /// player moves they start together with a row of them.
    ///
    /// Everything fades in along the passage and out towards the end doorway (Fade), and the sounds of the bridge behind
    /// (Fade Behind) fade out as the passage is entered. Every clip slot may be left empty; an empty slot is silent and
    /// nothing else is played in its place. There are no words: use only indistinct voices. Game time.
    /// </summary>
    public sealed class FieldOfFacesAudio : MonoBehaviour
    {
        //==================== HEARING =====================
        [Header("Hearing")]
        [Tooltip("Hears the steps and landings on the field.")]
        [SerializeField] private FaceFieldSteps steps;

        [Tooltip("The skulls that rise from the floor: every row of them brings a step scream in the same moment. Found in the scene when empty.")]
        [SerializeField] private FaceFieldSkulls skulls;

        [Tooltip("The ghosts, for the screams that go with them.")]
        [SerializeField] private FaceFieldGhosts ghosts;

        //==================== PLATES UNDERFOOT =====================
        [Header("Plates Underfoot")]
        [Tooltip("Small clanks of plates under a walking step. Empty is silent.")]
        [SerializeField] private AudioClip[] walkClanks = new AudioClip[0];

        [Tooltip("Faster, harder impacts under a running step. Empty uses Walk Clanks.")]
        [SerializeField] private AudioClip[] runClanks = new AudioClip[0];

        [Tooltip("The share of footsteps that clank.")]
        [SerializeField, Range(0f, 1f)] private float clankChance = 0.75f;

        [Tooltip("Volume of the clanks.")]
        [SerializeField, Range(0f, 1f)] private float clankVolume = 0.45f;

        [Tooltip("A heavier impact on landing. Empty is silent.")]
        [SerializeField] private AudioClip[] landingImpacts = new AudioClip[0];

        [Tooltip("Volume of a landing impact.")]
        [SerializeField, Range(0f, 1f)] private float landingVolume = 0.75f;

        [Tooltip("The crash of a heavy landing. Empty is silent.")]
        [SerializeField] private AudioClip[] heavyCrashes = new AudioClip[0];

        [Tooltip("Volume of a heavy crash.")]
        [SerializeField, Range(0f, 1f)] private float crashVolume = 1f;

        //==================== SCREAMS =====================
        [Header("Screams (no words)")]
        [Tooltip("Short screams that come with the skulls, never the same one twice in a row. How often is set by Steps Per Wave on the skulls. Each clip should begin with the scream itself, without silence. Empty is silent.")]
        [SerializeField] private AudioClip[] stepScreams = new AudioClip[0];

        [Tooltip("Volume of a step scream.")]
        [SerializeField, Range(0f, 1f)] private float stepScreamVolume = 0.45f;

        [Tooltip("A faint scream when a small ghost rises. Empty is silent.")]
        [SerializeField] private AudioClip[] faintScreams = new AudioClip[0];

        [Tooltip("Volume of a faint scream.")]
        [SerializeField, Range(0f, 1f)] private float faintVolume = 0.3f;

        [Tooltip("A stronger scream, far off, with a heavy landing and the large ghost. Empty is silent.")]
        [SerializeField] private AudioClip[] distantScreams = new AudioClip[0];

        [Tooltip("Volume of a distant scream.")]
        [SerializeField, Range(0f, 1f)] private float distantVolume = 0.7f;

        [Tooltip("How far behind the route (Z) a distant scream is placed, in units.")]
        [SerializeField] private Vector2 distantDepth = new Vector2(40f, 90f);

        //==================== BENEATH THE FLOOR =====================
        [Header("Beneath The Floor")]
        [Tooltip("Sources placed under the plates (each with an Audio Channel in Ambience and a low-pass filter).")]
        [SerializeField] private AudioSource[] underfloorVoices = new AudioSource[0];

        [Tooltip("Indistinct overlapping voices, with no words that can be understood. Empty is silent.")]
        [SerializeField] private AudioClip[] voiceClips = new AudioClip[0];

        [Tooltip("Volume of the voices.")]
        [SerializeField, Range(0f, 1f)] private float voiceVolume = 0.5f;

        [Tooltip("Seconds between one voice starting and the next. A voice that is due starts with the next row of skulls, or by itself when the player stands still.")]
        [SerializeField] private Vector2 voiceGap = new Vector2(1.5f, 6f);

        [Tooltip("The chance that a gap becomes a silence instead.")]
        [SerializeField, Range(0f, 1f)] private float silenceChance = 0.25f;

        [Tooltip("Seconds a silence lasts.")]
        [SerializeField] private Vector2 silenceLength = new Vector2(6f, 14f);

        //==================== DRONE =====================
        [Header("Drone")]
        [Tooltip("The low drone of the chamber, looping (an Audio Channel in Ambience on it). Its clip may be left empty.")]
        [SerializeField] private AudioSource drone;

        [Tooltip("Volume of the drone.")]
        [SerializeField, Range(0f, 1f)] private float droneVolume = 0.6f;

        [Tooltip("How far the drone sinks during a silence, as a share of its volume.")]
        [SerializeField, Range(0f, 1f)] private float droneInSilence = 0.3f;

        //==================== FADE =====================
        [Header("Fade")]
        [Tooltip("The chamber's sound fades in from this X (world)...")]
        [SerializeField] private float fadeInFromX;

        [Tooltip("...to full at this X.")]
        [SerializeField] private float fadeInToX = 30f;

        [Tooltip("It starts to fade out at this X...")]
        [SerializeField] private float fadeOutFromX = 200f;

        [Tooltip("...and is gone at this X.")]
        [SerializeField] private float fadeOutToX = 240f;

        [Tooltip("Sounds of the level behind (the bridge) that fade out as the passage is entered.")]
        [SerializeField] private AudioSource[] fadeBehind = new AudioSource[0];

        [Tooltip("The sounds behind fade from this X...")]
        [SerializeField] private float behindFromX;

        [Tooltip("...to nothing at this X.")]
        [SerializeField] private float behindToX = 20f;

        //==================== SOURCES =====================
        [Header("Sources")]
        [Tooltip("How many one-off sounds can play at once.")]
        [SerializeField, Range(2, 12)] private int oneShotSources = 6;

        [Tooltip("The same seed gives the same choices.")]
        [SerializeField] private int seed = 23;

        //==================== DEBUG =====================
        [Header("Debug")]
        [ReadOnly, SerializeField] private float envelope;
        [ReadOnly, SerializeField] private bool inSilence;
        [ReadOnly, SerializeField] private int oneShotsPlayed;
        [ReadOnly, SerializeField] private int voicesPlayed;
        [ReadOnly, SerializeField] private int stepScreamsPlayed;

        // At a run a scream starts about every 0.9 s and lasts 2.3 s: with four in turn, none is moved or bent while it sounds.
        private const int StepScreamSources = 4;

        // How long a voice that is due waits for the next row of skulls: longer than three walking steps take.
        private const float VoicePatience = 2.5f;

        private readonly List<AudioSource> pool = new List<AudioSource>();
        private readonly Dictionary<AudioSource, float> behindBase = new Dictionary<AudioSource, float>();
        private readonly List<AudioSource> screamPool = new List<AudioSource>();
        private System.Random random;
        private System.Random screamRandom;
        private int next;
        private bool facesSeen;
        private int lastScream = -1;
        private float nextVoiceAt;
        private float silenceUntil;
        private float droneLevel = 1f;

        /// <summary>How loud the chamber is now, 0 to 1, from where the player is.</summary>
        public float Envelope => envelope;

        public int OneShotsPlayed => oneShotsPlayed;

        public int VoicesPlayed => voicesPlayed;

        /// <summary>Screams that came with a row of skulls.</summary>
        public int StepScreamsPlayed => stepScreamsPlayed;

        //==================== LIFECYCLE =====================
        private void Awake()
        {
            if (skulls == null)
            {
                skulls = FindAnyObjectByType<FaceFieldSkulls>();
            }

            random = new System.Random(seed);
            screamRandom = new System.Random(seed + 1);
            for (int i = 0; i < oneShotSources; i++)
            {
                pool.Add(MakeSource("One Shot " + (i + 1)));
            }

            // The step screams have their own sources: a clank on the same one would change the pitch of a scream still heard.
            for (int i = 0; i < StepScreamSources; i++)
            {
                screamPool.Add(MakeSource("Step Scream " + (i + 1)));
            }

            foreach (AudioSource source in fadeBehind)
            {
                if (source != null && !behindBase.ContainsKey(source))
                {
                    AudioChannel channel = source.GetComponent<AudioChannel>();
                    behindBase.Add(source, channel != null ? channel.BaseVolume : source.volume);
                }
            }
        }

        private AudioSource MakeSource(string sourceName)
        {
            var holder = new GameObject(sourceName);
            holder.transform.SetParent(transform, false);
            AudioChannel channel = holder.AddComponent<AudioChannel>();
            AudioSource source = channel.Source;
            source.playOnAwake = false;
            source.spatialBlend = 0.6f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 25f;
            source.maxDistance = 220f;
            source.dopplerLevel = 0f;
            channel.Refresh();
            return source;
        }

        private void OnEnable()
        {
            if (steps != null)
            {
                steps.Stepped += OnStepped;
                steps.Landed += OnLanded;
            }

            if (skulls != null)
            {
                skulls.Waved += OnWaved;
            }

            if (ghosts != null)
            {
                ghosts.SmallGhostRose += OnSmallGhost;
                ghosts.LargeGhostRose += OnLargeGhost;
            }
        }

        private void OnDisable()
        {
            if (steps != null)
            {
                steps.Stepped -= OnStepped;
                steps.Landed -= OnLanded;
            }

            if (skulls != null)
            {
                skulls.Waved -= OnWaved;
            }

            if (ghosts != null)
            {
                ghosts.SmallGhostRose -= OnSmallGhost;
                ghosts.LargeGhostRose -= OnLargeGhost;
            }

            RestoreBehind();
        }

        private void Update()
        {
            Transform player = steps != null ? steps.Player : null;
            if (player == null)
            {
                return;
            }

            float x = player.position.x;
            envelope = Ramp(x, fadeInFromX, fadeInToX) * (1f - Ramp(x, fadeOutFromX, fadeOutToX));
            UpdateBehind(1f - Ramp(x, behindFromX, behindToX));

            inSilence = Time.time < silenceUntil;
            droneLevel = Mathf.MoveTowards(droneLevel, inSilence ? droneInSilence : 1f, Time.deltaTime * 0.4f);
            SetLevel(drone, droneVolume * envelope * droneLevel);
            if (drone != null && drone.clip != null && envelope > 0f && !drone.isPlaying)
            {
                drone.loop = true;
                drone.Play();
            }

            foreach (AudioSource voice in underfloorVoices)
            {
                SetLevel(voice, voiceVolume * envelope);
            }

            // After a return to the checkpoint the voices wait for the first faces again, as on the first visit.
            if (skulls != null && skulls.StepsCounted == 0)
            {
                facesSeen = false;
            }

            if (facesSeen && Time.time >= nextVoiceAt + VoicePatience)
            {
                PlayNextVoice();
            }
        }

        //==================== RESPONSES =====================
        // Raised by the skulls in the moment they come out of the floor, so what is seen and what is heard begin together.
        private void OnWaved(Vector3 feet)
        {
            PlayStepScream(feet);
            if (!facesSeen)
            {
                facesSeen = true;
                nextVoiceAt = Time.time + Range(voiceGap);
            }
            else if (Time.time >= nextVoiceAt)
            {
                PlayNextVoice();
            }
        }

        private void OnStepped(FaceFieldSteps.Step step)
        {
            if ((float)random.NextDouble() > clankChance)
            {
                return;
            }

            AudioClip[] set = step.Running && runClanks.Length > 0 ? runClanks : walkClanks;
            PlayAt(set, step.Point, clankVolume * (step.Running ? 1.15f : 1f), step.Running ? 1.08f : 1f);
        }

        private void OnLanded(FaceFieldSteps.Landing landing)
        {
            if (landing.Heavy)
            {
                PlayAt(heavyCrashes, landing.Point, crashVolume, 1f);
                PlayDistantScream(landing.Point);
            }
            else
            {
                PlayAt(landingImpacts, landing.Point, landingVolume, 1f);
            }
        }

        private void OnSmallGhost(Vector3 at)
        {
            PlayAt(faintScreams, at, faintVolume, 1f);
        }

        private void OnLargeGhost(Vector3 at)
        {
            // The heavy landing already sent a distant scream; the large ghost has none of its own.
        }

        // At its full volume from the first faces on, not faded in with the chamber's own sound; it only fades out at the end.
        private void PlayStepScream(Vector3 at)
        {
            float level = 1f - Ramp(at.x, fadeOutFromX, fadeOutToX);
            if (stepScreams.Length == 0 || level <= 0.01f)
            {
                return;
            }

            int pick = screamRandom.Next(stepScreams.Length);
            if (pick == lastScream)
            {
                pick = (pick + 1) % stepScreams.Length;
            }

            lastScream = pick;
            if (stepScreams[pick] == null)
            {
                return;
            }

            AudioSource source = screamPool[stepScreamsPlayed % screamPool.Count];
            source.transform.position = at;
            source.pitch = Mathf.Lerp(0.95f, 1.05f, (float)screamRandom.NextDouble());
            source.PlayOneShot(stepScreams[pick], stepScreamVolume * level);
            stepScreamsPlayed++;
        }

        private void PlayDistantScream(Vector3 near)
        {
            var at = new Vector3(near.x + Range(new Vector2(-15f, 15f)), near.y + 4f, near.z + Range(distantDepth));
            PlayAt(distantScreams, at, distantVolume, 1f, 1f);
        }

        private void PlayNextVoice()
        {
            if ((float)random.NextDouble() < silenceChance)
            {
                float length = Range(silenceLength);
                silenceUntil = Time.time + length;
                nextVoiceAt = silenceUntil + Range(voiceGap);
                return;
            }

            nextVoiceAt = Time.time + Range(voiceGap);
            if (voiceClips.Length == 0 || underfloorVoices.Length == 0 || envelope <= 0.01f)
            {
                return;
            }

            AudioSource source = underfloorVoices[random.Next(underfloorVoices.Length)];
            AudioClip clip = voiceClips[random.Next(voiceClips.Length)];
            if (source == null || clip == null)
            {
                return;
            }

            source.pitch = Range(new Vector2(0.9f, 1.04f));
            source.PlayOneShot(clip);
            voicesPlayed++;
        }

        //==================== PLAYING =====================
        private void PlayAt(AudioClip[] set, Vector3 at, float volume, float pitch, float spatial = 0.6f)
        {
            if (set == null || set.Length == 0 || envelope <= 0.01f)
            {
                return;
            }

            AudioClip clip = set[random.Next(set.Length)];
            if (clip == null)
            {
                return;
            }

            AudioSource source = pool[next];
            next = (next + 1) % pool.Count;
            source.transform.position = at;
            source.spatialBlend = spatial;
            source.pitch = pitch * Range(new Vector2(0.94f, 1.06f));
            source.PlayOneShot(clip, volume * envelope);
            oneShotsPlayed++;
        }

        private static void SetLevel(AudioSource source, float level)
        {
            if (source == null)
            {
                return;
            }

            AudioChannel channel = source.GetComponent<AudioChannel>();
            if (channel != null)
            {
                if (!Mathf.Approximately(channel.BaseVolume, level))
                {
                    channel.BaseVolume = level;
                }
            }
            else
            {
                source.volume = level;
            }
        }

        private void UpdateBehind(float level)
        {
            foreach (KeyValuePair<AudioSource, float> pair in behindBase)
            {
                SetLevel(pair.Key, pair.Value * level);
            }
        }

        private void RestoreBehind()
        {
            UpdateBehind(1f);
        }

        private float Range(Vector2 range) => Mathf.Lerp(range.x, range.y, (float)random.NextDouble());

        private static float Ramp(float x, float from, float to)
        {
            if (Mathf.Approximately(from, to))
            {
                return x >= to ? 1f : 0f;
            }

            return Mathf.Clamp01((x - from) / (to - from));
        }

        //==================== GIZMOS =====================
        private void OnDrawGizmosSelected()
        {
            float y = transform.position.y;
            Gizmos.color = new Color(0.6f, 0.75f, 0.9f, 0.7f);
            Gizmos.DrawLine(new Vector3(fadeInFromX, y, 0f), new Vector3(fadeInToX, y + 4f, 0f));
            Gizmos.DrawLine(new Vector3(fadeInToX, y + 4f, 0f), new Vector3(fadeOutFromX, y + 4f, 0f));
            Gizmos.DrawLine(new Vector3(fadeOutFromX, y + 4f, 0f), new Vector3(fadeOutToX, y, 0f));
        }
    }
}
