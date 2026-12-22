using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace TheSpaceBetween
{
    /// <summary>
    /// Subtitles for the facility's announcements. Each line of the list holds a recording, the words spoken in it, and
    /// where in the recording they begin and end. While an Audio Source of the scene plays one of the recordings, the
    /// words are shown for exactly that part of it. The text follows the sound itself, so it stays in time however the
    /// announcement was started, and it goes when the sound ends or is cut off.
    ///
    /// Put it on the Facility UI. It draws on the same page: over the view and its fades, under the loading screen, and
    /// hidden while a menu is open. The look is fui-caption in FacilityUI.uss, the same caption as in the trailer.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class NarrationSubtitles : MonoBehaviour
    {
        private const string LoadingLayer = "Loading";

        /// <summary>One recording and its words.</summary>
        [Serializable]
        public sealed class Line
        {
            [Tooltip("The recording.")]
            public AudioClip clip;

            [Tooltip("The words exactly as they are spoken. Shown in capitals.")]
            [TextArea(1, 2)] public string text;

            [Tooltip("Where in the recording the words begin, in seconds (after the intercom's beeps).")]
            [Min(0f)] public float from;

            [Tooltip("Where in the recording the words end, in seconds.")]
            [Min(0f)] public float to;
        }

        private readonly struct Speaker
        {
            public readonly AudioSource Source;
            public readonly Line Line;

            public Speaker(AudioSource source, Line line)
            {
                Source = source;
                Line = line;
            }
        }

        //==================== LINES =====================
        [Header("Lines")]
        [Tooltip("Every recording with words in it. A recording that is not listed plays without a subtitle.")]
        [SerializeField] private List<Line> lines = new List<Line>();

        //==================== TIMING =====================
        [Header("Timing")]
        [Tooltip("Seconds the text takes to fade in.")]
        [SerializeField, Min(0.01f)] private float fadeInSeconds = 0.25f;

        [Tooltip("Seconds the text takes to fade out once the words have been spoken.")]
        [SerializeField, Min(0.01f)] private float fadeOutSeconds = 0.35f;

        private readonly List<Speaker> speakers = new List<Speaker>();
        private FacilityUI ui;
        private VisualElement layer;
        private Label label;
        private float alpha;

        public IReadOnlyList<Line> Lines => lines;

        /// <summary>The subtitle on screen right now, or null.</summary>
        public string CurrentText => layer != null && alpha > 0.5f && layer.style.display.value != DisplayStyle.None ? label.text : null;

        //==================== LIFECYCLE =====================
        // In Start, once the Facility UI has built its page.
        private void Start()
        {
            ui = GetComponent<FacilityUI>();
            BuildLayer(GetComponent<UIDocument>().rootVisualElement);

            // Also the ones that are switched off now, such as those of a room further on.
            foreach (AudioSource source in FindObjectsByType<AudioSource>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                Line line = source.clip != null ? lines.Find(l => l.clip == source.clip) : null;
                if (line != null)
                {
                    speakers.Add(new Speaker(source, line));
                }
            }
        }

        private void Update()
        {
            Line spoken = FindSpoken();
            if (spoken != null)
            {
                label.text = spoken.text.ToUpperInvariant();
            }

            float step = Time.unscaledDeltaTime / (spoken != null ? fadeInSeconds : fadeOutSeconds);
            alpha = Mathf.MoveTowards(alpha, spoken != null ? 1f : 0f, step);
            bool visible = alpha > 0f && (ui == null || ui.TopScreen == null);
            layer.style.opacity = alpha;
            layer.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        }

        //==================== WHAT IS BEING SAID =====================
        // When two announcements overlap, the one whose words began last is shown.
        private Line FindSpoken()
        {
            Line spoken = null;
            float shortest = float.MaxValue;
            foreach (Speaker speaker in speakers)
            {
                if (speaker.Source == null || !speaker.Source.isPlaying)
                {
                    continue;
                }

                float at = speaker.Source.time;
                if (at >= speaker.Line.from && at < speaker.Line.to && at - speaker.Line.from < shortest)
                {
                    shortest = at - speaker.Line.from;
                    spoken = speaker.Line;
                }
            }

            return spoken;
        }

        //==================== DRAWING =====================
        private void BuildLayer(VisualElement root)
        {
            layer = new VisualElement { name = "Subtitles", pickingMode = PickingMode.Ignore };
            layer.AddToClassList("fui-layer");
            layer.style.display = DisplayStyle.None;

            var line = new VisualElement { pickingMode = PickingMode.Ignore };
            line.AddToClassList("fui-caption-line");
            label = new Label { pickingMode = PickingMode.Ignore };
            label.AddToClassList("fui-caption");
            line.Add(label);
            layer.Add(line);

            VisualElement loading = root.Q(LoadingLayer);
            if (loading != null)
            {
                loading.parent.Insert(loading.parent.IndexOf(loading), layer);
            }
            else
            {
                root.Add(layer);
            }
        }
    }
}
