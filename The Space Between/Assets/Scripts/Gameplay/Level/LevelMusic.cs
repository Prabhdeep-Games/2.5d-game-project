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

        [Header("Debug")]
        [ReadOnly, SerializeField] private string state = "Waiting";

        private AudioChannel loop;
        private float loopVolume;
        private float introVolume;
        private float level;
        private float duck = 1f;
        private bool playing;
        private Coroutine fade;

        public string State => state;

        public bool IsPlaying => playing;

        /// <summary>Whether any of it can be heard, including while it fades out.</summary>
        public bool IsAudible => level > 0f;

        private AudioChannel Loop => loop != null ? loop : loop = GetComponent<AudioChannel>();

        private void Awake()
        {
            loopVolume = Loop.BaseVolume;
            Loop.Source.playOnAwake = false;
            Loop.Source.loop = true;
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
            float target = IntercomAnnouncement.AnyPlaying ? duckTo : 1f;
            if (Mathf.Approximately(duck, target))
            {
                return;
            }

            float rate = Mathf.Max(0.01f, 1f - duckTo) / duckSeconds;
            duck = Mathf.MoveTowards(duck, target, rate * Time.unscaledDeltaTime);
            Apply(level);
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
            Loop.BaseVolume = loopVolume * value * duck;
            if (intro != null)
            {
                intro.BaseVolume = introVolume * value * duck;
            }
        }
    }
}
