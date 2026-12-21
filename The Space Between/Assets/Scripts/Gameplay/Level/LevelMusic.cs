using System.Collections;
using UnityEngine;

namespace TheSpaceBetween
{
    /// <summary>
    /// A level's music, started and stopped by the level's own events (for example the Sector Entry's Chase Begins and
    /// the endpoint's Run Started). Play fades it in; Stop fades it out. The loop source on this object loops without a
    /// gap; an optional Intro on another source plays once first, and the loop is scheduled to start on its last sample.
    ///
    /// Both sources need an AudioChannel set to Music, so the Music slider in Settings changes them. Their Base Volume
    /// is the full volume the fades rise to. Fades run in real time, so slow motion doesn't stretch them. While an
    /// intercom announcement is talking, the music dips to Duck To and comes back after.
    ///
    /// After names the music this one takes over from: Play fades that one out first and starts when it has gone quiet,
    /// so two tracks are never heard together.
    ///
    /// Optional build: with Build From and Build To set, the music is quiet (and muffled, with a Low Pass Filter) while the
    /// player is at Build From and rises to full as they near Build To, so it peaks just before what waits there. Cut
    /// stops it dead, for a moment that should land in silence.
    /// </summary>
    [RequireComponent(typeof(AudioSource), typeof(AudioChannel))]
    public sealed class LevelMusic : MonoBehaviour
    {
        [Tooltip("Plays once before the loop. Optional: another object with an AudioSource and an AudioChannel (Music).")]
        [SerializeField] private AudioChannel intro;

        [Tooltip("The music this one takes over from. Optional: Play fades it out first, and this one starts when it is silent.")]
        [SerializeField] private LevelMusic after;

        [Tooltip("Real seconds the music takes to rise to full volume.")]
        [SerializeField, Min(0f)] private float fadeInSeconds = 0.4f;

        [Tooltip("Real seconds the music takes to fade out when Stop is called.")]
        [SerializeField, Min(0f)] private float fadeOutSeconds = 3f;

        [Header("Announcements")]
        [Tooltip("Share of the volume the music keeps while an intercom announcement is talking, so the voice stays clear. 1 never dips.")]
        [SerializeField, Range(0f, 1f)] private float duckTo = 0.45f;

        [Tooltip("Real seconds the dip takes to go down or come back up.")]
        [SerializeField, Min(0.01f)] private float duckSeconds = 0.4f;

        [Header("Build (optional)")]
        [Tooltip("Where the build starts: the music is at Quiet Share here and before. Empty: no build, always full.")]
        [SerializeField] private Transform buildFrom;

        [Tooltip("Where the build peaks: full volume (and no muffling) here and beyond.")]
        [SerializeField] private Transform buildTo;

        [Tooltip("Share of the volume at Build From.")]
        [SerializeField, Range(0f, 1f)] private float quietShare = 0.2f;

        [Tooltip("Optional: a Low Pass Filter on this object, opened up by the build (muffled at Build From, clear at Build To).")]
        [SerializeField] private AudioLowPassFilter muffle;

        [Tooltip("The filter's cutoff at Build From, in Hz. It opens to 22000 at Build To.")]
        [SerializeField, Min(100f)] private float muffledCutoff = 900f;

        [Header("Debug")]
        [ReadOnly, SerializeField] private string state = "Waiting";

        [ReadOnly, SerializeField, Range(0f, 1f)] private float built = 1f;

        private AudioChannel loop;
        private float loopVolume;
        private float introVolume;
        private float level;
        private float duck = 1f;
        private bool playing;
        private Coroutine fade;
        private Transform follow;

        public string State => state;

        public bool IsPlaying => playing;

        /// <summary>Whether any of it can be heard, including while it fades out.</summary>
        public bool IsAudible => level > 0f;

        /// <summary>How far the build has come, 0 at Build From to 1 at Build To (1 without a build).</summary>
        public float Built => built;

        /// <summary>The loop's volume now, after the fades, the build and any dip for an announcement.</summary>
        public float Volume => Loop.BaseVolume;

        private bool Builds => buildFrom != null && buildTo != null;

        private AudioChannel Loop => loop != null ? loop : loop = GetComponent<AudioChannel>();

        private void Awake()
        {
            loopVolume = Loop.BaseVolume;
            Loop.Source.playOnAwake = false;
            Loop.Source.loop = true;
            if (Builds)
            {
                built = 0f;
                if (muffle != null)
                {
                    muffle.cutoffFrequency = muffledCutoff;
                }
            }

            if (intro != null)
            {
                introVolume = intro.BaseVolume;
                intro.Source.playOnAwake = false;
                intro.Source.loop = false;
            }

            Apply(0f);
        }

        private void Update()
        {
            bool changed = UpdateBuild();
            float target = IntercomAnnouncement.AnyPlaying ? duckTo : 1f;
            if (!Mathf.Approximately(duck, target))
            {
                float rate = Mathf.Max(0.01f, 1f - duckTo) / duckSeconds;
                duck = Mathf.MoveTowards(duck, target, rate * Time.unscaledDeltaTime);
                changed = true;
            }

            if (changed)
            {
                Apply(level);
            }
        }

        // The build follows the player along the way from Build From to Build To, so a restart back at the start is
        // quiet again.
        private bool UpdateBuild()
        {
            if (!Builds)
            {
                return false;
            }

            if (follow == null)
            {
                PlaceholderPlayerController player = FindAnyObjectByType<PlaceholderPlayerController>();
                if (player == null)
                {
                    return false;
                }

                follow = player.transform;
            }

            float next = Mathf.InverseLerp(buildFrom.position.x, buildTo.position.x, follow.position.x);
            if (Mathf.Approximately(next, built))
            {
                return false;
            }

            built = next;
            if (muffle != null)
            {
                muffle.cutoffFrequency = Mathf.Lerp(muffledCutoff, 22000f, built * built);
            }

            return true;
        }

        /// <summary>Stops the music dead, with no fade: for a moment that should land in silence.</summary>
        public void Cut()
        {
            if (fade != null)
            {
                StopCoroutine(fade);
                fade = null;
            }

            playing = false;
            Apply(0f);
            Loop.Source.Stop();
            if (intro != null)
            {
                intro.Source.Stop();
            }

            state = "Cut";
        }


        /// <summary>Starts the music (the intro first, if there is one) and fades it in. Ignored while it is playing.</summary>
        public void Play()
        {
            if (playing || !isActiveAndEnabled || Loop.Source.clip == null)
            {
                return;
            }

            playing = true;
            if (after != null && after.IsAudible)
            {
                after.Stop();
                state = "Waiting For The Last Track";
                fade = StartCoroutine(BeginWhenQuiet());
                return;
            }

            Begin();
        }

        private IEnumerator BeginWhenQuiet()
        {
            while (after.IsAudible)
            {
                yield return null;
            }

            fade = null;
            Begin();
        }

        private void Begin()
        {
            AudioSource loopSource = Loop.Source;
            if (intro != null && intro.Source.clip != null)
            {
                // The loop starts exactly where the intro ends, on the audio clock, so there is no gap or overlap.
                AudioSource introSource = intro.Source;
                double start = AudioSettings.dspTime + 0.1;
                double introLength = (double)introSource.clip.samples / introSource.clip.frequency;
                introSource.PlayScheduled(start);
                loopSource.PlayScheduled(start + introLength);
            }
            else
            {
                loopSource.Play();
            }

            FadeTo(1f, fadeInSeconds, "Playing");
        }

        /// <summary>Fades the music out over Fade Out Seconds, then stops it.</summary>
        public void Stop()
        {
            if (!playing)
            {
                return;
            }

            playing = false;
            FadeTo(0f, fadeOutSeconds, "Stopped");
        }

        private void FadeTo(float target, float seconds, string after)
        {
            if (fade != null)
            {
                StopCoroutine(fade);
            }

            fade = StartCoroutine(Fade(target, seconds, after));
        }

        private IEnumerator Fade(float target, float seconds, string after)
        {
            state = target > level ? "Fading In" : "Fading Out";
            float from = level;
            float start = Time.unscaledTime;
            while (seconds > 0f && Time.unscaledTime - start < seconds)
            {
                Apply(Mathf.Lerp(from, target, (Time.unscaledTime - start) / seconds));
                yield return null;
            }

            Apply(target);
            if (target <= 0f)
            {
                Loop.Source.Stop();
                if (intro != null)
                {
                    intro.Source.Stop();
                }
            }

            state = after;
            fade = null;
        }

        private void Apply(float value)
        {
            level = value;
            float build = Builds ? Mathf.Lerp(quietShare, 1f, built * built) : 1f;
            Loop.BaseVolume = loopVolume * value * duck * build;
            if (intro != null)
            {
                intro.BaseVolume = introVolume * value * duck * build;
            }
        }
    }
}
