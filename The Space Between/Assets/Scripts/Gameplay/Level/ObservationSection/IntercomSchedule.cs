using System.Collections.Generic;
using UnityEngine;

namespace TheSpaceBetween
{
    /// <summary>
    /// Routine announcements from the ceiling speakers: every Min to Max Interval seconds one speaker plays its clip,
    /// taking turns, never while another speaker or an Intercom Announcement is still talking and never during a
    /// failure, a cutscene or a level change.
    /// Observing does not stop it. A speaker without a clip is skipped, so the slots can stay empty until the
    /// recordings are supplied.
    /// </summary>
    public sealed class IntercomSchedule : MonoBehaviour
    {
        [Tooltip("The speakers (3D AudioSources on the Ambience channel), in the order they take turns.")]
        [SerializeField] private List<AudioSource> speakers = new List<AudioSource>();

        [SerializeField, Min(1f)] private float minInterval = 45f;

        [SerializeField, Min(1f)] private float maxInterval = 90f;

        [Tooltip("Real seconds before the first announcement.")]
        [SerializeField, Min(0f)] private float firstAfter = 20f;

        [ReadOnly, SerializeField] private int next;
        [ReadOnly, SerializeField] private float nextAt;

        public int Played { get; private set; }

        private void OnEnable()
        {
            foreach (AudioSource s in speakers)
            {
                IntercomAnnouncement.Register(s);
            }
        }

        private void OnDisable()
        {
            foreach (AudioSource s in speakers)
            {
                IntercomAnnouncement.Unregister(s);
            }
        }

        private void Start()
        {
            nextAt = Time.unscaledTime + firstAfter;
        }

        private void Update()
        {
            if (Time.unscaledTime < nextAt || speakers.Count == 0)
            {
                return;
            }

            FacilityUI ui = FacilityUI.Current;
            bool busy = ui != null && (ui.IsReturning || ui.IsLeaving || ui.IsCutscene || ui.IsPaused);
            busy |= IntercomAnnouncement.AnyPlaying;
            foreach (AudioSource s in speakers)
            {
                busy |= s != null && s.isPlaying;
            }

            if (busy)
            {
                nextAt = Time.unscaledTime + 2f;
                return;
            }

            AudioSource speaker = speakers[next % speakers.Count];
            next++;
            if (speaker != null && speaker.clip != null)
            {
                speaker.Play();
                Played++;
            }

            nextAt = Time.unscaledTime + Random.Range(minInterval, Mathf.Max(minInterval, maxInterval));
        }
    }
}
