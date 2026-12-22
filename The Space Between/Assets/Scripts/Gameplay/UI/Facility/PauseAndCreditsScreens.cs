using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace TheSpaceBetween
{
    /// <summary>The pause menu: a narrow panel on the left, so the paused level stays in view behind it.</summary>
    internal sealed class PauseScreen : FacilityScreen
    {
        public const string ScreenName = "Pause";

        public PauseScreen(FacilityUI ui) : base(ui, ScreenName, "fui-pause")
        {
            VisualElement panel = Box("fui-pause-panel");
            panel.Add(Text("PAUSED", "fui-heading"));
            panel.Add(Box("fui-rule"));

            menu = new MenuList(ui, "fui-pause-menu");
            Menu.Add("Resume", ui.Resume);
            Menu.Add("Restart Checkpoint", ui.RestartCheckpoint);
            Menu.Add("Settings", ui.OpenSettings);
            Menu.Add("Main Menu", ui.GoToMainMenu);
            panel.Add(Menu.Root);
            Root.Add(panel);
        }

        private readonly MenuList menu;

        public override MenuList Menu => menu;

        public override void OnShow()
        {
            Menu.Reset();
        }

        public override void Back()
        {
            ui.PlayBack();
            ui.Resume();
        }

        public override void HandleInput(MenuInput input)
        {
            if (input.Back || input.Pause)
            {
                Back();
                return;
            }

            Menu.HandleInput(input);
        }
    }

    /// <summary>
    /// The credits: a slow list scrolling up over a darkened view. The names come from the Facility UI's Credits list;
    /// while it is empty, only the heading and the note are shown. Any confirm or back key ends it early.
    ///
    /// How a line is written decides how it looks: "# Music" is a section, "Role: Name" shows the role small above the
    /// name ("Role:" alone is a small caption over the lines that follow), "> text" is a small line for sources and
    /// licences, an empty line leaves a gap, anything else is a name. "## Title" begins the closing lines: they come to
    /// rest in the middle of the screen, stay a moment and fade, which ends the credits.
    /// </summary>
    internal sealed class CreditsScreen : FacilityScreen
    {
        public const string ScreenName = "Credits";

        // Where the top of the list starts, as a share of the screen height from the top.
        private const float StartHeight = 0.7f;

        // How long the closing lines rest in the middle of the screen, and how long they take to fade.
        private const float ClosingHoldSeconds = 4f;
        private const float ClosingFadeSeconds = 2f;

        private const string ClosingMark = "##";
        private const string SectionMark = "#";
        private const string NoteMark = ">";

        private readonly VisualElement column;
        private readonly VisualElement closing;
        private readonly float speed;
        private readonly Action finished;
        private float offset;
        private float rested;
        private bool done;

        public CreditsScreen(FacilityUI ui, string heading, IReadOnlyList<string> lines, string emptyNote, float speed, Action finished)
            : base(ui, ScreenName, "fui-credits")
        {
            this.speed = speed;
            this.finished = finished;
            column = Box("fui-credits-column");
            column.Add(Text(heading.ToUpperInvariant(), "fui-credits-heading"));

            bool any = false;
            VisualElement block = column;
            foreach (string line in lines)
            {
                if (string.IsNullOrWhiteSpace(line))
                {
                    block.Add(Box("fui-credits-gap"));
                    continue;
                }

                any = true;
                if (line.StartsWith(ClosingMark))
                {
                    closing = Box("fui-credits-closing");
                    closing.Add(Text(line.Substring(ClosingMark.Length).Trim().ToUpperInvariant(), "fui-credits-heading"));
                    column.Add(closing);
                    block = closing;
                    continue;
                }

                if (line.StartsWith(SectionMark))
                {
                    block.Add(Text(line.Substring(SectionMark.Length).Trim().ToUpperInvariant(), "fui-credits-section"));
                    block.Add(Box("fui-credits-rule"));
                    continue;
                }

                if (line.StartsWith(NoteMark))
                {
                    block.Add(Text(line.Substring(NoteMark.Length).Trim(), "fui-credits-note"));
                    continue;
                }

                // "Role: Name" shows the role small and muted above the name.
                int colon = line.IndexOf(':');
                string name = line.Substring(colon + 1).Trim();
                if (colon > 0)
                {
                    block.Add(Text(line.Substring(0, colon).Trim().ToUpperInvariant(), "fui-credits-role"));
                }

                if (name.Length > 0)
                {
                    block.Add(Text(name, "fui-credits-name"));
                }
            }

            if (!any && !string.IsNullOrEmpty(emptyNote))
            {
                column.Add(Text(emptyNote.ToUpperInvariant(), "fui-credits-role"));
            }

            Root.Add(column);
        }

        public bool IsFinished => done;

        public override void OnShow()
        {
            offset = 0f;
            rested = 0f;
            done = false;
            column.style.opacity = 1f;
        }

        public override void HandleInput(MenuInput input)
        {
            if (done)
            {
                return;
            }

            if (input.Back || input.Confirm)
            {
                Back();
                return;
            }

            // The column starts in the lower part of the screen and rolls up until its end has left the top, or until its
            // closing lines are in the middle.
            float height = Root.layout.height;
            float start = height * StartHeight;
            if (float.IsNaN(start) || start <= 0f)
            {
                return;
            }

            offset += speed * Time.unscaledDeltaTime;
            float end = closing != null ? start + closing.layout.center.y - height * 0.5f : start + column.layout.height;
            bool atEnd = offset >= end;
            if (atEnd && closing != null)
            {
                offset = end;
                rested += Time.unscaledDeltaTime;
                column.style.opacity = 1f - Mathf.Clamp01((rested - ClosingHoldSeconds) / ClosingFadeSeconds);
                atEnd = rested >= ClosingHoldSeconds + ClosingFadeSeconds;
            }

            column.style.translate = new Translate(0f, start - offset, 0f);
            if (atEnd)
            {
                Finish();
            }
        }

        public override void Back() => Finish();

        private void Finish()
        {
            done = true;
            finished?.Invoke();
        }
    }
}
