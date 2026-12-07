using UnityEngine;

namespace TheSpaceBetween
{
    /// <summary>
    /// Plays a sound once, the first time the player's middle enters this object's Box Collider: for example distant
    /// machinery heard behind the player. A source with no clip yet stays silent, so the cue is ready for the final sound.
    /// A finished intercom announcement (an ANN_ clip from Audio/Announcements) waits until no other announcement is
    /// talking, and the others wait for it.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public sealed class SoundCue : MonoBehaviour
    {
        [Tooltip("The sound to play. It can be anywhere in the scene, for example behind the player.")]
        [SerializeField] private AudioSource source;

        [Tooltip("The player. Empty means the object with a PlaceholderPlayerController.")]
        [SerializeField] private Transform player;

        [Header("Debug")]
        [ReadOnly, SerializeField] private bool played;

        private BoxCollider area;

        public bool Played => played;

        private void Reset()
        {
            GetComponent<BoxCollider>().isTrigger = true;
            gameObject.layer = LayerMask.NameToLayer("Ignore Raycast");
        }

        private void Awake()
        {
            area = GetComponent<BoxCollider>();
            if (player == null)
            {
                PlaceholderPlayerController controller = FindAnyObjectByType<PlaceholderPlayerController>();
                player = controller != null ? controller.transform : null;
            }
        }

        private void OnEnable()
        {
            if (IsAnnouncement)
            {
                IntercomAnnouncement.Register(source);
            }
        }

        private void OnDisable()
        {
            IntercomAnnouncement.Unregister(source);
        }

        private void Update()
        {
            if (played || player == null || !area.bounds.Contains(player.position + Vector3.up))
            {
                return;
            }

            played = true;
            if (source == null || source.clip == null)
            {
                return;
            }

            if (IsAnnouncement)
            {
                StartCoroutine(PlayWhenQuiet());
            }
            else
            {
                source.Play();
            }
        }

        // A finished intercom announcement (ANN_ clip) never talks over another one: it waits for quiet, for up to
        // AnnouncementMaxWait real seconds, and is dropped after that.
        private bool IsAnnouncement => source != null && source.clip != null && source.clip.name.StartsWith("ANN_", System.StringComparison.Ordinal);

        private const float AnnouncementMaxWait = 8f;

        private System.Collections.IEnumerator PlayWhenQuiet()
        {
            float from = Time.unscaledTime;
            while (IntercomAnnouncement.AnyPlaying)
            {
                if (Time.unscaledTime - from > AnnouncementMaxWait)
                {
                    yield break;
                }

                yield return null;
            }

            source.Play();
        }
    }
}
