using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace TheSpaceBetween
{
    /// <summary>
    /// A facility announcement over the intercom. The clip on this object's AudioSource is a finished announcement from
    /// Audio/Announcements (ANN_*.wav): radio static under the whole of it, the intercom beeps, then the voice.
    ///
    /// It plays when its moment comes:
    /// - Level Start: Delay real seconds after the scene starts.
    /// - Sequence Stage: when a sequence (any script with a Stage, such as the Opening Sequence or Core Shutdown) reaches
    ///   Stage, or a stage that starts with it when Stage Starts With is on (for example "Step 1"). Without Once it plays
    ///   again each time the sequence comes back to that stage, after Cooldown. Pick a stage that lasts at least a frame.
    /// - Player Enters: the first time the player's middle enters this object's Box Collider.
    /// - Called: only when Play() is called, for example from a camera's Spotted event.
    /// - Player Caught: every time a room fails with Failure Title (CONTAINED when the drones or the guards catch the
    ///   player). With Interrupt Others it cuts off any other announcement, so being caught is the only thing heard.
    ///
    /// Announcements never talk over each other or over the routine intercom speakers: one that is due while another is
    /// playing waits for it, for up to Max Wait real seconds, and is dropped after that. It also waits out a failure, the
    /// pause menu and a level change, and cutscenes unless During Cutscenes is on.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public sealed class IntercomAnnouncement : MonoBehaviour
    {
        public enum Moment
        {
            LevelStart,
            SequenceStage,
            PlayerEnters,
            Called,
            PlayerCaught,
        }

        private static readonly List<AudioSource> Speaking = new List<AudioSource>();

        // When each announcement clip last started, across every object, so two objects with the same line (being seen,
        // then caught a moment later) never say it twice within Cooldown.
        private static readonly Dictionary<AudioClip, float> LastPlayed = new Dictionary<AudioClip, float>();

        [Tooltip("When the announcement plays.")]
        [SerializeField] private Moment playWhen = Moment.Called;

        [Tooltip("Real seconds between the moment and the announcement.")]
        [SerializeField, Min(0f)] private float delay;

        [Header("Sequence Stage")]
        [Tooltip("The sequence to watch: any script with a public Stage.")]
        [SerializeField] private MonoBehaviour sequence;

        [Tooltip("The stage that starts the announcement. It must last at least one frame (read the sequence's Debug Stage in Play Mode).")]
        [SerializeField] private string stage = "";

        [Tooltip("Also start on any stage that begins with Stage, for example \"Step 1\" for \"Step 1 of 3\".")]
        [SerializeField] private bool stageStartsWith;

        [Header("Player Enters")]
        [Tooltip("The player. Empty means the object with a PlaceholderPlayerController.")]
        [SerializeField] private Transform player;

        [Header("Player Caught")]
        [Tooltip("The failure title that counts as being caught. Empty means any failure.")]
        [SerializeField] private string failureTitle = "CONTAINED";

        [Header("Repeats")]
        [Tooltip("Plays only once per load of the level.")]
        [SerializeField] private bool once = true;

        [Tooltip("Without Once: real seconds after this line last played (from any object) before it can play again.")]
        [SerializeField, Min(0f)] private float cooldown = 30f;

        [Tooltip("Real seconds it waits for another announcement, a failure or the pause menu to be over before it is dropped.")]
        [SerializeField, Min(0f)] private float maxWait = 8f;

        [Tooltip("Plays during cutscenes too. Off waits until the cutscene is over.")]
        [SerializeField] private bool duringCutscenes = true;

        [Tooltip("Plays during a failure or a level change too, instead of waiting for it to be over.")]
        [SerializeField] private bool evenWhileFailing;

        [Tooltip("Stops every other announcement and intercom speaker when this one plays, instead of waiting for them.")]
        [SerializeField] private bool interruptOthers;

        [Header("Debug")]
        [ReadOnly, SerializeField] private string state = "Waiting";
        [ReadOnly, SerializeField] private int played;

        private AudioSource source;
        private BoxCollider area;
        private Func<string> readStage;
        private bool pending;
        private bool triggered;
        private bool wasAtStage;

        public int Played => played;

        public string State => state;

        public AudioSource Source => source != null ? source : source = GetComponent<AudioSource>();

        /// <summary>True while any announcement or routine intercom speaker is talking.</summary>
        public static bool AnyPlaying
        {
            get
            {
                for (int i = Speaking.Count - 1; i >= 0; i--)
                {
                    if (Speaking[i] == null)
                    {
                        Speaking.RemoveAt(i);
                    }
                    else if (Speaking[i].isPlaying)
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        /// <summary>Counts a source as an intercom voice, so announcements wait for it (used by the routine speakers).</summary>
        public static void Register(AudioSource speaker)
        {
            if (speaker != null && !Speaking.Contains(speaker))
            {
                Speaking.Add(speaker);
            }
        }

        public static void Unregister(AudioSource speaker)
        {
            Speaking.Remove(speaker);
        }

        private void Reset()
        {
            AudioSource s = GetComponent<AudioSource>();
            s.playOnAwake = false;
            s.loop = false;
            s.spatialBlend = 0f;
            s.priority = 64;
        }

        private void Awake()
        {
            Source.playOnAwake = false;
            area = GetComponent<BoxCollider>();
            if (playWhen == Moment.PlayerEnters && player == null)
            {
                PlaceholderPlayerController controller = FindAnyObjectByType<PlaceholderPlayerController>();
                player = controller != null ? controller.transform : null;
            }

            if (playWhen == Moment.SequenceStage && sequence != null)
            {
                PropertyInfo property = sequence.GetType().GetProperty("Stage", BindingFlags.Public | BindingFlags.Instance);
                if (property != null && property.PropertyType == typeof(string))
                {
                    readStage = (Func<string>)Delegate.CreateDelegate(typeof(Func<string>), sequence, property.GetGetMethod());
                }
                else
                {
                    Debug.LogWarning($"{name}: {sequence.GetType().Name} has no public Stage, so this announcement never plays.", this);
                }
            }
        }

        private void OnEnable()
        {
            Register(Source);
            if (playWhen == Moment.PlayerCaught)
            {
                RoomReset.Failed += OnRoomFailed;
            }
        }

        private void OnDisable()
        {
            Unregister(Source);
            RoomReset.Failed -= OnRoomFailed;
            pending = false;
        }

        private void OnRoomFailed(RoomReset room, string title)
        {
            if (string.IsNullOrEmpty(failureTitle) || title == failureTitle)
            {
                Play();
            }
        }

        private void Start()
        {
            if (playWhen == Moment.LevelStart)
            {
                Play();
            }
        }

        private void Update()
        {
            if (playWhen == Moment.SequenceStage && readStage != null && sequence.isActiveAndEnabled)
            {
                // Each time the sequence reaches the stage (again after a room reset, for example), within Once and Cooldown.
                string now = readStage();
                bool atStage = !string.IsNullOrEmpty(now) && (now == stage || (stageStartsWith && now.StartsWith(stage, StringComparison.Ordinal)));
                if (atStage && !wasAtStage)
                {
                    Play();
                }

                wasAtStage = atStage;
            }
            else if (playWhen == Moment.PlayerEnters && !triggered && area != null && player != null && area.bounds.Contains(player.position + Vector3.up))
            {
                triggered = true;
                Play();
            }
        }

        /// <summary>Plays the announcement after Delay, once nothing else is talking. Ignored when it is not allowed yet.</summary>
        public void Play()
        {
            if (!isActiveAndEnabled || pending || Source.clip == null)
            {
                return;
            }

            if (once ? played > 0 : JustSaid())
            {
                return;
            }

            pending = true;
            StartCoroutine(PlayWhenClear());
        }

        private IEnumerator PlayWhenClear()
        {
            state = "Due";
            if (delay > 0f)
            {
                yield return new WaitForSecondsRealtime(delay);
            }

            // Checked before interrupting, so a second object with the same line (seen, then caught a moment later) never
            // cuts off the first and then stays silent itself.
            if (JustSaid())
            {
                state = "Skipped (just said)";
                pending = false;
                yield break;
            }

            if (interruptOthers)
            {
                StopOthers();
            }

            float waitedFrom = Time.unscaledTime;
            while (Busy())
            {
                state = "Waiting for quiet";
                if (Time.unscaledTime - waitedFrom > maxWait)
                {
                    state = "Dropped (never quiet)";
                    pending = false;
                    yield break;
                }

                yield return null;
            }

            if (JustSaid())
            {
                state = "Skipped (just said)";
                pending = false;
                yield break;
            }

            Source.Play();
            played++;
            LastPlayed[Source.clip] = Time.unscaledTime;
            state = "Playing";
            pending = false;
            while (Source.isPlaying)
            {
                yield return null;
            }

            state = "Done";
        }

        // Without Once: this line already started (from any object) less than Cooldown real seconds ago.
        private bool JustSaid()
        {
            return !once && LastPlayed.TryGetValue(Source.clip, out float at) && Time.unscaledTime - at < cooldown;
        }

        private bool Busy()
        {
            FacilityUI ui = FacilityUI.Current;
            if (ui != null && (ui.IsPaused || (!evenWhileFailing && (ui.IsReturning || ui.IsLeaving)) || (!duringCutscenes && ui.IsCutscene)))
            {
                return true;
            }

            return AnyPlaying;
        }

        // Silences every other intercom voice: the announcements, the routine speakers, and any other source playing a
        // finished announcement (ANN_ clip), such as the First Gate's voice slot or a Sound Cue.
        private void StopOthers()
        {
            foreach (AudioSource speaker in Speaking)
            {
                if (speaker != null && speaker != Source && speaker.isPlaying)
                {
                    speaker.Stop();
                }
            }

            foreach (AudioSource other in FindObjectsByType<AudioSource>(FindObjectsSortMode.None))
            {
                if (other != Source && other.isPlaying && other.clip != null && other.clip.name.StartsWith("ANN_", StringComparison.Ordinal))
                {
                    other.Stop();
                }
            }
        }
    }
}
