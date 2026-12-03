using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Cyverse.Core;
using Cyverse.Settings;

namespace Cyverse.UI
{
    /// <summary>
    /// Builds the heads-up display entirely in code (no scene references to
    /// break): captions, an animated crosshair, a popping "E" interaction
    /// badge, and an objective banner. Other systems call the public methods;
    /// the crosshair/badge animate smoothly in Update.
    /// </summary>
    public class HudUI : MonoBehaviour
    {
        public static HudUI Instance { get; private set; }
        public static Font UIFont { get; private set; }

        public Canvas Canvas { get; private set; }

        public static readonly Color Accent = UiTheme.Info;

        private const float ToastTopOffset = -144f;
        private const float ToastRowGap = 12f;
        private const float ToastMaxTextWidth = 580f;
        private const float CardWidth = 570f;
        private const float CardPad = 24f;
        private const float ChipHeight = 54f;
        private const float ScoreChipWidth = 216f;
        private const float ProgressChipWidth = 150f;
        private const float CaptionWidth = 1290f;
        private const float CaptionPad = 36f;

        // Captions / objective
        private GameObject captionPanel;
        private Text captionText;
        private GameObject objectivePanel;
        private CanvasGroup objectiveGroup;
        private float objectiveHideAt = float.PositiveInfinity;
        private Image objectiveBackground;
        private RectTransform objectiveCue;
        private Text objectiveStepLabel;
        private Text objectiveKicker;
        private int segmentsStep = -1, segmentsTotal = -1;
        private bool objectiveBorderTinted;
        private Text objectiveText;
        private string objectiveRawText = string.Empty;

        // Crosshair
        private RectTransform crosshairRect;
        private Image crosshairImage;
        private float crosshairScale = 1f;
        private float crosshairHiddenUntil;

        // Interaction prompt
        private CanvasGroup interactGroup;
        private RectTransform interactRect;
        private Text badgeLetter;
        private Text interactLabel;
        private bool interactActive;

        // Score counter
        private Text scoreText;
        private float scorePop = 1f;
        private Text scorePopup;
        private Coroutine scorePopupRoutine;
        private int scorePopupDelta;
        private float objectivePop = 1f;
        private float objectiveHighlight;
        private readonly List<Text> activeToasts = new List<Text>();

        private static Color ObjectiveBackground
        {
            get { Color c = UiTheme.Surface; c.a = UiTheme.PanelAlpha; return c; }
        }

        private static Color ObjectiveHighlight
        {
            get { Color c = Color.Lerp(UiTheme.Raised, UiTheme.Action, 0.18f); c.a = 0.96f; return c; }
        }

        // Progress chip (top-right, left of the score): endowed-progress tracker.
        private Image ringFill;
        private Text ringLabel;
        private GameObject helpHint;
        private float ringDisplayed = 0.15f;
        private float ringTarget = 0.15f;
        private const float RingEndowedStart = 0.15f;

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(this); return; }
            Instance = this;

            UIFont = LoadFont();
            BuildCanvas();
            BuildObjective();
            BuildScore();
            BuildProgressRing();
            BuildHelpHint();
            BuildCaption();
            BuildInteractPrompt();
            BuildCrosshair();

            ScoreSystem.Changed += OnScoreChanged;
        }

        void OnDestroy()
        {
            if (Instance == this) ScoreSystem.Changed -= OnScoreChanged;
        }

        private void OnScoreChanged(int total, int delta)
        {
            if (scoreText == null) return;
            scoreText.text = total.ToString();
            if (delta > 0 && !AccessibilitySettings.ReduceMotion)
            {
                scorePop = 1.25f;
                SpawnScorePopup(delta);
            }
        }

        /// <summary>Combine rapid awards into one "+N" below the score counter.</summary>
        private void SpawnScorePopup(int delta)
        {
            if (scorePopupRoutine != null) StopCoroutine(scorePopupRoutine);
            if (scorePopup == null)
            {
                scorePopupDelta = 0;
                scorePopup = CreateText("ScorePopup", Canvas.transform, 30, TextAnchor.UpperRight);
                UiTheme.Style(scorePopup, UiTheme.TextRole.Mono);
                scorePopup.fontSize = 30;
                scorePopup.horizontalOverflow = HorizontalWrapMode.Wrap;
                AddOutline(scorePopup);
            }
            scorePopupDelta += delta;
            var t = scorePopup;
            t.color = scorePopupDelta >= 100 ? UiTheme.Action : Accent;
            t.text = "+" + scorePopupDelta;
            var rt = t.rectTransform;
            rt.anchorMin = new Vector2(1f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 1f);
            // Starts under the score and drifts down and away. It used to
            // rise through the score digits.
            rt.anchoredPosition = new Vector2(-UiTheme.SafeMargin, -(UiTheme.SafeMargin + ChipHeight + 8f));
            rt.sizeDelta = new Vector2(200, 40);
            scorePopupRoutine = StartCoroutine(ScorePopupRoutine(t));
        }

        private IEnumerator ScorePopupRoutine(Text t)
        {
            const float duration = 0.9f;
            Vector2 start = t.rectTransform.anchoredPosition;
            float e = 0f;
            while (e < duration && t != null)
            {
                e += Time.unscaledDeltaTime;
                float p = e / duration;
                t.rectTransform.anchoredPosition = start + Vector2.down * (30f * UiMotion.OutCubic(p));
                var c = t.color;
                c.a = 1f - p * p;
                t.color = c;
                yield return null;
            }
            if (t != null) Destroy(t.gameObject);
            scorePopup = null;
            scorePopupRoutine = null;
            scorePopupDelta = 0;
        }

        void Update()
        {
            float k = 1f - Mathf.Exp(-14f * Time.deltaTime); // frame-rate independent ease

            // Crosshair grows + tints toward the accent colour when targeting.
            float targetScale = interactActive ? 2.4f : 1f;
            crosshairScale = Mathf.Lerp(crosshairScale, targetScale, k);
            crosshairRect.localScale = Vector3.one * crosshairScale;

            Color targetColor = interactActive ? Accent : new Color(1f, 1f, 1f, 0.75f);
            if (Time.unscaledTime < crosshairHiddenUntil) targetColor.a = 0f;
            crosshairImage.color = Color.Lerp(crosshairImage.color, targetColor, k);

            // Interaction badge fades + pops in, with a gentle pulse while active.
            float targetAlpha = interactActive ? 1f : 0f;
            interactGroup.alpha = Mathf.MoveTowards(interactGroup.alpha, targetAlpha, Time.deltaTime * 9f);

            bool visible = interactGroup.alpha > 0.001f;
            if (interactGroup.gameObject.activeSelf != visible)
                interactGroup.gameObject.SetActive(visible);

            if (visible)
            {
                PlaceInteractPrompt();
                float pop = Mathf.Lerp(0.8f, 1f, interactGroup.alpha);
                bool doPulse = interactActive && !AccessibilitySettings.ReduceMotion;
                float pulse = doPulse ? 1f + 0.05f * Mathf.Sin(Time.unscaledTime * 6f) : 1f;
                interactRect.localScale = Vector3.one * pop * pulse;
            }

            // Score counter pops when points are awarded, then settles back.
            if (scoreText != null)
            {
                scorePop = Mathf.Lerp(scorePop, 1f, k);
                scoreText.rectTransform.localScale = Vector3.one * scorePop;
            }
            if (objectiveText != null)
            {
                objectivePop = Mathf.Lerp(objectivePop, 1f, k);
                if (objectivePanel != null)
                    objectivePanel.transform.localScale = Vector3.one * objectivePop;

                objectiveHighlight = Mathf.MoveTowards(
                    objectiveHighlight, 0f, Time.unscaledDeltaTime / 1.8f);
                if (objectiveBackground != null)
                    objectiveBackground.color = Color.Lerp(
                        ObjectiveBackground, ObjectiveHighlight, objectiveHighlight);
                if (objectiveHighlight > 0f || objectiveBorderTinted)
                {
                    objectiveBorderTinted = objectiveHighlight > 0f;
                    UiKit.Border(objectivePanel, Color.Lerp(UiTheme.Hairline, UiTheme.Action,
                        objectiveHighlight));
                }
            }

            // The objective banner sits at the top of the screen, where full-
            // screen menus put their title bars; step aside while one is up.
            if (objectivePanel != null)
            {
                bool showObjective = !GameState.AnyMenuOpen && Time.unscaledTime < objectiveHideAt;
                objectiveGroup.alpha = Mathf.Clamp01((objectiveHideAt - Time.unscaledTime) / 0.35f);
                if (objectivePanel.activeSelf != showObjective) objectivePanel.SetActive(showObjective);
            }

            if (helpHint != null)
            {
                bool showHint = !GameState.AnyMenuOpen;
                if (helpHint.activeSelf != showHint) helpHint.SetActive(showHint);
            }

            if (ringFill != null)
            {
                ringDisplayed = Mathf.Lerp(ringDisplayed, ringTarget, k);
                ringFill.fillAmount = ringDisplayed;
            }
        }

        /// <summary>Hide the crosshair for this frame (and a beat after), e.g.
        /// while the player reads the briefing screen. Call every frame it
        /// should stay hidden.</summary>
        public void SuppressCrosshair() => crosshairHiddenUntil = Time.unscaledTime + 0.15f;

        /// <summary>Quick crosshair "kick" when the player activates something.</summary>
        public void PulseCrosshair()
        {
            if (AccessibilitySettings.ReduceMotion) return;
            crosshairScale = 3.2f; // Update eases it back to the resting size
        }

        /// <summary>Resources path of the game's own font (see the README
        /// beside it).</summary>
        public const string FontResource = "Fonts/CyverseSans";

        private static Font loadedFont;

        /// <summary>
        /// The font for HUD text and for 3D signs that are not TextMesh Pro.
        ///
        /// Not Unity's built-in font: in a WebGL build that one is a small
        /// subset with no em dash, arrows, bullet or ellipsis, so those
        /// characters drew as gaps or empty boxes in the browser (the editor
        /// hides this by falling back to system fonts). The game's own font
        /// carries them. The built-in font remains as a fallback so text
        /// still draws if the asset is ever missing.
        /// </summary>
        public static Font LoadFont()
        {
            if (loadedFont != null) return loadedFont;
            Font f = Resources.Load<Font>(FontResource);
            if (f == null) f = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (f == null) f = Resources.GetBuiltinResource<Font>("Arial.ttf");
            loadedFont = f;
            return f;
        }

        /// <summary>Give a panel the Signal look: a square tinted background with a
        /// hairline border. Shared by the dialogue box, settings card and controls
        /// overlay. The accent is kept for callers but no longer drawn.</summary>
        public static void StylePanel(GameObject panel, Color bg, Color accent)
        {
            var img = panel.GetComponent<Image>();
            if (img == null) img = panel.AddComponent<Image>();
            if (bg.a == 0f)
            {
                bg = UiTheme.Surface;
                bg.a = UiTheme.PanelAlpha;
            }
            img.color = bg;

            // Clear what an older style (or an earlier call) left behind.
            var outline = panel.GetComponent<Outline>();
            if (outline != null) DestroyImmediate(outline);
            Transform oldBar = panel.transform.Find("AccentBar");
            if (oldBar != null) DestroyImmediate(oldBar.gameObject);

            UiKit.Border(panel, UiTheme.Hairline);
        }

        /// <summary>Cheap dark outline behind text for legibility on any background.</summary>
        public static void AddOutline(Graphic g)
        {
            var o = g.gameObject.AddComponent<Outline>();
            o.effectColor = new Color(0f, 0f, 0f, 0.85f);
            o.effectDistance = new Vector2(1.5f, -1.5f);
        }

        // ---- Public API -----------------------------------------------------

        /// <summary>Show/hide the interaction affordance (crosshair grow + E badge).</summary>
        public void SetInteract(bool active, string action = null, string key = null)
        {
            interactActive = active;
            if (active)
            {
                bool changed = false;
                if (!string.IsNullOrEmpty(action) && interactLabel.text != action)
                {
                    interactLabel.text = action;
                    changed = true;
                }
                if (!string.IsNullOrEmpty(key) && badgeLetter.text != key)
                {
                    badgeLetter.text = key;
                    changed = true;
                }
                if (changed) SizeInteractPlate();
            }
        }

        public void ShowCaption(string text)
        {
            float scale = AccessibilitySettings.Instance != null
                ? AccessibilitySettings.Instance.CaptionScale
                : 1f;
            captionText.fontSize = Mathf.RoundToInt(UiTheme.Size(UiTheme.TextRole.Body) * scale);
            captionText.text = text;
            SizeCaption();
            if (!captionPanel.activeSelf)
            {
                // Only the first line of a conversation glides in; later lines
                // swap in place so reading is never held up.
                captionPanel.SetActive(true);
                UiMotion.Reveal(captionPanel);
            }
        }

        private Text continueHint;
        private Text skipHint;
        private Text replayHint;
        private RectTransform replayKey, continueKey, skipKey, captionHintRow;

        /// <summary>Shows the "R Replay" key hint in the dialogue box while the
        /// current line has a voice to replay.</summary>
        public void SetReplayHint(bool canReplay)
        {
            if (replayHint == null) return;
            replayHint.gameObject.SetActive(canReplay);
            replayKey.gameObject.SetActive(canReplay);
            LayoutCaptionHints();
        }

        public void HideCaption()
        {
            captionText.text = string.Empty;
            captionPanel.SetActive(false);
        }

        /// <summary>The next-step line in the one format every level uses: a
        /// step count beside the kicker ("Step 3 of 6"), progress segments and a
        /// short instruction (verb + place). Keys belong on the prompt at the
        /// object, not here.</summary>
        public void ShowStep(int step, int totalSteps, string text)
        {
            objectiveStep = Mathf.Max(0, step);
            objectiveStepTotal = Mathf.Max(0, totalSteps);
            ShowObjectiveCore(text);
        }

        /// <summary>Show a step briefly, then softly fade the banner away.</summary>
        public void ShowStepFor(int step, int totalSteps, string text, float seconds)
        {
            ShowStep(step, totalSteps, text);
            objectiveHideAt = Time.unscaledTime + seconds;
        }

        public void ShowObjective(string text)
        {
            objectiveStep = 0;
            objectiveStepTotal = 0;
            ShowObjectiveCore(text);
        }

        private int objectiveStep, objectiveStepTotal;

        /// <summary>The step number last shown by ShowStep (0 when the
        /// banner is not showing a step).</summary>
        public int CurrentStep => objectiveStep;

        private string objectiveTag;

        /// <summary>A short topic shown after the step count in the banner's
        /// kicker ("STEP 3 OF 6 · AUTHORIZATION: only what each role needs"),
        /// or null for none. Applies from the next objective update.</summary>
        public void SetObjectiveTag(string tag)
        {
            objectiveTag = string.IsNullOrEmpty(tag) ? null : tag.ToUpperInvariant();
        }

        private void ShowObjectiveCore(string text)
        {
            PinObjectiveToTop();
            objectiveHideAt = float.PositiveInfinity;
            objectiveGroup.alpha = 1f;
            bool hadObjective = !string.IsNullOrEmpty(objectiveRawText);
            bool changed = objectiveRawText != text && hadObjective;
            objectiveRawText = text ?? string.Empty;

            string display = objectiveRawText.StartsWith("Objective: ")
                ? objectiveRawText.Substring("Objective: ".Length)
                : objectiveRawText;
            bool complete = display.Contains("COMPLETE");
            objectiveKicker.text = complete ? "MISSION UPDATE" : "NEXT TASK";
            objectiveKicker.color = complete ? UiTheme.Correct : UiTheme.Action;
            bool hasStep = !complete && objectiveStep > 0 && objectiveStepTotal > 0;
            objectiveStepLabel.text = hasStep
                ? $"Step {Mathf.Min(objectiveStep, objectiveStepTotal)} of {objectiveStepTotal}" + (objectiveTag == null ? string.Empty : "  ·  " + objectiveTag)
                : string.Empty;
            objectiveText.text = display;
            RebuildSegments(hasStep);
            PinObjectiveToTop();

            if (changed || !hadObjective)
                PlaytestMetrics.RecordObjective(display);

            if (changed)
            {
                objectiveHighlight = 1f;
                if (!AccessibilitySettings.ReduceMotion) objectivePop = 1.04f;
                UiMotion.FadeIn(objectiveText, UiMotion.Base);
            }
        }

        /// <summary>Updates the progress chip left of the score. Starts pre-filled
        /// (endowed progress — "you're already underway") rather than empty, so
        /// the visible gap to 100% always looks smaller and more finishable.</summary>
        public void SetProgress(int completed, int total, string label = null)
        {
            if (ringFill == null) return;
            float frac = total > 0 ? Mathf.Clamp01((float)completed / total) : 0f;
            ringTarget = Mathf.Lerp(RingEndowedStart, 1f, frac);
            if (ringLabel != null)
            {
                // The ring label is a legacy UnityEngine.UI.Text drawn with the
                // built-in dynamic font (LegacyRuntime/Arial), whose glyph set on
                // WebGL has no U+2713 (✓) or U+25B6 (▶) — they render as tofu
                // squares. Fold the known non-ASCII markers to the ASCII subset,
                // matching the same substitution ShowObjective already uses.
                // One set of marks in every level: a count while underway,
                // OK when done. (Levels used to pass their own glyphs.)
                ringLabel.text = total > 0 && completed >= total ? "OK" : $"{completed}/{total}";
            }
        }

        /// <summary>Short-lived centred announcement — used for combo call-outs
        /// and "glossary entries unlocked" — fades after a beat.</summary>
        public void ShowToast(string message, Color color)
        {
            CompactToastRows();
            var t = CreateText("Toast", Canvas.transform, 28, TextAnchor.MiddleCenter);
            UiTheme.Style(t, UiTheme.TextRole.BodyStrong, color);
            t.text = message;
            var rt = t.rectTransform;
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.sizeDelta = new Vector2(ToastMaxTextWidth, 40f);
            // The text rect is the whole plate's height, so rows stack by it.
            rt.sizeDelta = new Vector2(ToastMaxTextWidth,
                Mathf.Clamp(t.preferredHeight + UiTheme.Unit * 2f, 54f, 170f));
            AddToastPlate(t, color);
            activeToasts.Add(t);
            CompactToastRows();
            // Rise into its row from just below: never across the objective.
            UiMotion.SlideIn(rt, new Vector2(0f, -UiMotion.Rise));
            StartCoroutine(ToastRoutine(t, color));
        }

        /// <summary>Re-stack the active toasts, e.g. when the task-complete
        /// banner appears or goes away.</summary>
        public void RelayoutToasts() => CompactToastRows();

        /// <summary>Destroys every active toast immediately. The editor
        /// capture toolbar uses this so a leftover briefing message cannot
        /// clip through a large investigation panel.</summary>
        public void ClearToasts()
        {
            for (int i = 0; i < activeToasts.Count; i++)
                if (activeToasts[i] != null)
                    Destroy(activeToasts[i].gameObject);
            activeToasts.Clear();
        }

        /// <summary>The top edge (a negative anchored y from the canvas top) for
        /// a top-centre element of the given width: <paramref name="topY"/>, or
        /// just below the objective card when the canvas is too narrow to fit
        /// the element beside the card.</summary>
        public float ClearOfObjective(float topY, float width)
        {
            if (objectivePanel == null || !objectivePanel.activeSelf) return topY;
            float canvasWidth = ((RectTransform)Canvas.transform).rect.width;
            float left = (canvasWidth - width) / 2f;
            float cardRight = UiTheme.SafeMargin + CardWidth;
            if (left >= cardRight + UiTheme.Unit) return topY;
            float cardHeight = ((RectTransform)objectivePanel.transform).sizeDelta.y;
            return Mathf.Min(topY, -(UiTheme.SafeMargin + cardHeight + UiTheme.Unit));
        }

        private void CompactToastRows()
        {
            activeToasts.RemoveAll(toast => toast == null);
            // The task-complete banner shares this slot; stack toasts below it
            // while it is up instead of drawing both over each other.
            // On a narrow window the centred toast would run under the objective
            // card; then it starts below the card instead.
            float y = ClearOfObjective(ToastTopOffset, ToastMaxTextWidth + UiTheme.Unit * 4f)
                - TaskCelebration.ReservedHeight;
            for (int i = 0; i < activeToasts.Count; i++)
            {
                RectTransform rect = activeToasts[i].rectTransform;
                // Rows close up smoothly when one above leaves.
                UiMotion.MoveTo(rect, new Vector2(0, y));
                y -= rect.sizeDelta.y + ToastRowGap;
            }
        }

        private const string ToastPlateName = "Plate";
        private const float ToastPlateAlpha = 0.94f;

        /// <summary>A square Surface plate with a hairline border behind a toast
        /// (Correct border when the toast is green). It is a child of the text,
        /// so it moves and dies with it; its own canvas sorts it behind the HUD
        /// text instead of on top.</summary>
        private void AddToastPlate(Text toast, Color color)
        {
            Image image = UiKit.Panel(toast.transform, ToastPlateName, ToastPlateAlpha);
            GameObject plate = image.gameObject;
            var rt = (RectTransform)plate.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            float width = Mathf.Min(toast.preferredWidth, toast.rectTransform.sizeDelta.x)
                + UiTheme.Unit * 4f;
            rt.sizeDelta = new Vector2(width, toast.rectTransform.sizeDelta.y);
            rt.anchoredPosition = Vector2.zero;
            Color.RGBToHSV(color, out float hue, out float sat, out _);
            if (sat > 0.2f && hue >= 0.25f && hue <= 0.45f) UiKit.Border(plate, UiTheme.Correct);
            plate.AddComponent<CanvasGroup>();
            var canvas = plate.AddComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingOrder = Canvas.sortingOrder - 1;
        }

        private IEnumerator ToastRoutine(Text t, Color baseColor)
        {
            const float hold = 1.7f, fade = 0.4f;
            Transform plateT = t != null ? t.transform.Find(ToastPlateName) : null;
            CanvasGroup plate = plateT != null ? plateT.GetComponent<CanvasGroup>() : null;
            UiMotion.FadeIn(t, UiMotion.Base);
            yield return new WaitForSecondsRealtime(hold);
            float e = 0f;
            while (e < fade && t != null)
            {
                e += Time.unscaledDeltaTime;
                var c = baseColor;
                float left = 1f - UiMotion.InOutCubic(Mathf.Clamp01(e / fade));
                c.a = baseColor.a * left;
                t.color = c;
                if (plate != null) plate.alpha = left;
                yield return null;
            }
            activeToasts.Remove(t);
            if (t != null) Destroy(t.gameObject);
            CompactToastRows();
        }

        // ---- Construction ---------------------------------------------------

        private void BuildCanvas()
        {
            // IMPORTANT: keep this a ROOT object. If it were parented under a
            // GameObject that has a Canvas (e.g. GameSystems), it would become a
            // nested canvas whose RectTransform collapses to a zero-size rect at
            // screen centre — making every HUD element ignore its anchors and
            // pile up in the middle.
            var go = new GameObject("HUDCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));

            Canvas = go.GetComponent<Canvas>();
            Canvas.renderMode = RenderMode.ScreenSpaceOverlay;

            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
        }

        private void BuildObjective()
        {
            objectiveBackground = UiKit.Panel(Canvas.transform, "NextTaskPanel");
            objectivePanel = objectiveBackground.gameObject;
            objectiveGroup = objectivePanel.AddComponent<CanvasGroup>();
            objectiveBackground.raycastTarget = false;
            objectiveBackground.color = ObjectiveBackground;

            var cue = new GameObject("NextTaskCue", typeof(RectTransform));
            cue.transform.SetParent(objectivePanel.transform, false);
            objectiveCue = (RectTransform)cue.transform;
            cue.SetActive(false);

            objectiveKicker = UiKit.Label(objectivePanel.transform, "NextTaskLabel", "NEXT TASK",
                UiTheme.TextRole.Label, TextAnchor.UpperLeft);
            objectiveKicker.color = UiTheme.Action;
            objectiveKicker.raycastTarget = false;

            objectiveStepLabel = UiKit.Label(objectivePanel.transform, "NextTaskStep", string.Empty,
                UiTheme.TextRole.Small, TextAnchor.UpperRight);
            objectiveStepLabel.color = UiTheme.TextSecondary;
            objectiveStepLabel.raycastTarget = false;

            objectiveText = UiKit.Label(objectivePanel.transform, "Objective", string.Empty,
                UiTheme.TextRole.H2, TextAnchor.UpperLeft);
            objectiveText.raycastTarget = false;
            objectiveText.horizontalOverflow = HorizontalWrapMode.Wrap;
            objectiveText.verticalOverflow = VerticalWrapMode.Overflow;
            PinObjectiveToTop();
        }

        /// <summary>Rebuild the card's step segments when the step changes.</summary>
        private void RebuildSegments(bool show)
        {
            objectiveCue.gameObject.SetActive(show);
            if (!show) { segmentsStep = segmentsTotal = -1; return; }
            int step = Mathf.Min(objectiveStep, objectiveStepTotal);
            if (segmentsStep == step && segmentsTotal == objectiveStepTotal) return;
            segmentsStep = step;
            segmentsTotal = objectiveStepTotal;
            for (int i = objectiveCue.childCount - 1; i >= 0; i--)
                DestroyImmediate(objectiveCue.GetChild(i).gameObject);
            RectTransform row = UiKit.Segments(objectiveCue, step - 1, step - 1, objectiveStepTotal);
            row.anchorMin = Vector2.zero;
            row.anchorMax = Vector2.one;
            row.offsetMin = Vector2.zero;
            row.offsetMax = Vector2.zero;
        }

        /// <summary>Place the objective card top-left, inside the safe margin, and
        /// size it to its wrapped text. Called whenever the text changes.</summary>
        private void PinObjectiveToTop()
        {
            if (objectivePanel == null || objectiveText == null) return;

            const float kickerHeight = 28f, gap = UiTheme.Unit, segHeight = 6f;
            float inner = CardWidth - CardPad * 2f;
            bool segments = objectiveCue.gameObject.activeSelf;

            var textRt = objectiveText.rectTransform;
            textRt.anchorMin = textRt.anchorMax = textRt.pivot = new Vector2(0f, 1f);
            textRt.sizeDelta = new Vector2(inner, 40f);
            float textHeight = Mathf.Max(objectiveText.preferredHeight, 44f);
            textRt.sizeDelta = new Vector2(inner, textHeight);
            textRt.anchoredPosition = new Vector2(CardPad, -(CardPad + kickerHeight + gap / 2f));

            float height = CardPad + kickerHeight + gap / 2f + textHeight + CardPad;
            if (segments)
            {
                objectiveCue.anchorMin = objectiveCue.anchorMax = objectiveCue.pivot = new Vector2(0f, 1f);
                objectiveCue.sizeDelta = new Vector2(inner, segHeight);
                objectiveCue.anchoredPosition = new Vector2(CardPad, -(height - CardPad + gap));
                height += gap + segHeight;
            }

            var kickerRt = objectiveKicker.rectTransform;
            kickerRt.anchorMin = kickerRt.anchorMax = kickerRt.pivot = new Vector2(0f, 1f);
            kickerRt.anchoredPosition = new Vector2(CardPad, -CardPad);
            float kickerWidth = Mathf.Ceil(objectiveKicker.preferredWidth) + UiTheme.Unit;
            kickerRt.sizeDelta = new Vector2(kickerWidth, kickerHeight);

            var stepRt = objectiveStepLabel.rectTransform;
            stepRt.anchorMin = stepRt.anchorMax = stepRt.pivot = new Vector2(1f, 1f);
            stepRt.anchoredPosition = new Vector2(-CardPad, -CardPad);
            stepRt.sizeDelta = new Vector2(inner - kickerWidth, kickerHeight);

            var panelRt = objectivePanel.GetComponent<RectTransform>();
            panelRt.anchorMin = panelRt.anchorMax = panelRt.pivot = new Vector2(0f, 1f);
            panelRt.anchoredPosition = new Vector2(UiTheme.SafeMargin, -UiTheme.SafeMargin);
            panelRt.sizeDelta = new Vector2(CardWidth, height);
            if (activeToasts.Count > 0) CompactToastRows();
        }

        private void BuildScore()
        {
            // A Surface chip keeps the score readable over bright ceilings and
            // beams. Built first so it draws behind the text.
            Image plate = UiKit.Panel(Canvas.transform, "ScorePlate");
            plate.raycastTarget = false;
            var plateRt = (RectTransform)plate.transform;
            plateRt.anchorMin = plateRt.anchorMax = plateRt.pivot = new Vector2(1f, 1f);
            plateRt.anchoredPosition = new Vector2(-UiTheme.SafeMargin, -UiTheme.SafeMargin);
            plateRt.sizeDelta = new Vector2(ScoreChipWidth, ChipHeight);

            Text label = UiKit.Label(plate.transform, "ScoreLabel", "SCORE",
                UiTheme.TextRole.Label, TextAnchor.MiddleLeft);
            label.raycastTarget = false;
            var lrt = label.rectTransform;
            lrt.anchorMin = lrt.anchorMax = lrt.pivot = new Vector2(0f, 0.5f);
            lrt.anchoredPosition = new Vector2(UiTheme.Unit * 1.5f, 0f);
            lrt.sizeDelta = new Vector2(100f, 30f);

            // The value is a child of the Canvas, not the chip, so its pop
            // never scales the chip; it is placed over the chip's right half.
            scoreText = UiKit.Label(Canvas.transform, "Score", "0", UiTheme.TextRole.Mono,
                TextAnchor.MiddleRight);
            scoreText.fontSize = UiTheme.Size(UiTheme.TextRole.Body);
            scoreText.color = Accent;
            scoreText.raycastTarget = false;
            var rt = scoreText.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 1f);
            rt.anchoredPosition = new Vector2(-(UiTheme.SafeMargin + UiTheme.Unit * 1.5f), -UiTheme.SafeMargin);
            rt.sizeDelta = new Vector2(ScoreChipWidth - 110f, ChipHeight);
        }

        // Quiet "H Help" reminder (bottom-left; the evidence inventory takes the
        // bottom-right) for the controls card; the key
        // itself is handled by ControlsOverlay. Hidden while a menu owns the screen.
        private void BuildHelpHint()
        {
            helpHint = new GameObject("HelpHint", typeof(RectTransform));
            helpHint.transform.SetParent(Canvas.transform, false);
            var rt = (RectTransform)helpHint.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 0f);
            rt.anchoredPosition = new Vector2(UiTheme.SafeMargin, UiTheme.SafeMargin);
            rt.sizeDelta = new Vector2(150f, 42f);

            RectTransform cap = UiKit.Keycap(helpHint.transform, "H", false);
            cap.anchorMin = cap.anchorMax = cap.pivot = new Vector2(0f, 0.5f);
            cap.anchoredPosition = Vector2.zero;

            Text label = UiKit.Label(helpHint.transform, "HelpLabel", "Help",
                UiTheme.TextRole.Small, TextAnchor.MiddleLeft);
            label.raycastTarget = false;
            var lrt = label.rectTransform;
            lrt.anchorMin = lrt.anchorMax = lrt.pivot = new Vector2(0f, 0.5f);
            lrt.anchoredPosition = new Vector2(cap.sizeDelta.x + UiTheme.Unit, 0f);
            lrt.sizeDelta = new Vector2(90f, 30f);
            AddOutline(label);
        }

        private void BuildProgressRing()
        {
            Image chip = UiKit.Panel(Canvas.transform, "ProgressRing");
            chip.raycastTarget = false;
            var rt = (RectTransform)chip.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 1f);
            rt.anchoredPosition = new Vector2(
                -(UiTheme.SafeMargin + ScoreChipWidth + UiTheme.Unit), -UiTheme.SafeMargin);
            rt.sizeDelta = new Vector2(ProgressChipWidth, ChipHeight);
            var container = chip.gameObject;

            Sprite donut = BuildDonutSprite();
            const float ringSize = 36f;

            var baseGo = new GameObject("RingBase", typeof(RectTransform), typeof(Image));
            baseGo.transform.SetParent(container.transform, false);
            PlaceRing(baseGo.GetComponent<RectTransform>(), ringSize);
            var ringBase = baseGo.GetComponent<Image>();
            ringBase.sprite = donut;
            ringBase.color = UiTheme.KeyBorder;
            ringBase.raycastTarget = false;

            var fillGo = new GameObject("RingFill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(container.transform, false);
            PlaceRing(fillGo.GetComponent<RectTransform>(), ringSize);
            ringFill = fillGo.GetComponent<Image>();
            ringFill.sprite = donut;
            ringFill.color = UiTheme.Action; // reads as "reward" vs the cyan HUD
            ringFill.type = Image.Type.Filled;
            ringFill.fillMethod = Image.FillMethod.Radial360;
            ringFill.fillOrigin = (int)Image.Origin360.Top;
            ringFill.fillClockwise = true;
            ringFill.fillAmount = RingEndowedStart; // endowed progress: never starts empty
            ringFill.raycastTarget = false;

            ringLabel = UiKit.Label(container.transform, "RingLabel", "0/3",
                UiTheme.TextRole.Mono, TextAnchor.MiddleLeft);
            ringLabel.raycastTarget = false;
            var lrt = ringLabel.rectTransform;
            lrt.anchorMin = Vector2.zero;
            lrt.anchorMax = Vector2.one;
            lrt.offsetMin = new Vector2(UiTheme.Unit + ringSize + UiTheme.Unit, 0f);
            lrt.offsetMax = new Vector2(-UiTheme.Unit, 0f);

            ringDisplayed = RingEndowedStart;
            ringTarget = RingEndowedStart;
        }

        private static void PlaceRing(RectTransform rt, float size)
        {
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 0.5f);
            rt.anchoredPosition = new Vector2(UiTheme.Unit, 0f);
            rt.sizeDelta = new Vector2(size, size);
        }

        /// <summary>Procedural donut texture for the progress ring — a plain
        /// white ring shape with antialiased edges, tinted by the Image color.</summary>
        private static Sprite BuildDonutSprite(int size = 128, float innerFrac = 0.66f)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color[size * size];
            float c = (size - 1) / 2f;
            float outerR = size / 2f - 1f;
            float innerR = outerR * innerFrac;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - c, dy = y - c;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(outerR - d + 1f) * Mathf.Clamp01(d - innerR + 1f);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(a));
                }
            }
            tex.SetPixels(pixels);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
        }

        private void BuildCaption()
        {
            Image panel = UiKit.Panel(Canvas.transform, "CaptionPanel");
            captionPanel = panel.gameObject;
            var prt = (RectTransform)captionPanel.transform;
            prt.anchorMin = prt.anchorMax = new Vector2(0.5f, 0f);
            prt.pivot = new Vector2(0.5f, 0f);
            prt.anchoredPosition = new Vector2(0, 60);
            prt.sizeDelta = new Vector2(CaptionWidth, 170);

            captionText = UiKit.Label(captionPanel.transform, "CaptionText", string.Empty,
                UiTheme.TextRole.Body, TextAnchor.UpperLeft);
            captionText.raycastTarget = false;
            captionText.horizontalOverflow = HorizontalWrapMode.Wrap;
            captionText.verticalOverflow = VerticalWrapMode.Overflow;

            // Key hints in the corner of the dialogue box.
            captionHintRow = new GameObject("CaptionHints", typeof(RectTransform)).GetComponent<RectTransform>();
            captionHintRow.SetParent(captionPanel.transform, false);
            replayKey = UiKit.Keycap(captionHintRow, "R", false);
            replayHint = UiKit.Label(captionHintRow, "ReplayHint", "Replay",
                UiTheme.TextRole.Small, TextAnchor.MiddleLeft);
            continueKey = UiKit.Keycap(captionHintRow, "Space", false);
            continueHint = UiKit.Label(captionHintRow, "ContinueHint", "Continue",
                UiTheme.TextRole.Small, TextAnchor.MiddleLeft);
            skipKey = UiKit.Keycap(captionHintRow, GameInput.CancelLabel, false);
            skipHint = UiKit.Label(captionHintRow, "SkipHint", "Skip", UiTheme.TextRole.Small, TextAnchor.MiddleLeft);
            replayHint.raycastTarget = continueHint.raycastTarget = skipHint.raycastTarget = false;
            replayHint.gameObject.SetActive(false);
            replayKey.gameObject.SetActive(false);

            SizeCaption();
            captionPanel.SetActive(false);
        }

        private const float HintRowHeight = 42f;
        private const float HintBottom = 18f;

        /// <summary>Size the dialogue panel to its wrapped text so a large Caption
        /// Size grows the box upward instead of clipping the line.</summary>
        private void SizeCaption()
        {
            if (captionText == null) return;
            const float maxHeight = 640f;
            float width = CaptionWidth - CaptionPad * 2f;
            float hintBand = HintRowHeight + HintBottom + UiTheme.Unit;
            var rt = captionText.rectTransform;
            // Measure at the wrap width; the typewriter calls this every frame,
            // so the rest only runs when the wrapped height actually changes.
            if (!captionSized || rt.sizeDelta.x != width)
                rt.sizeDelta = new Vector2(width, rt.sizeDelta.y);
            float textHeight = Mathf.Clamp(captionText.preferredHeight, 40f,
                maxHeight - hintBand - UiTheme.Unit * 2f);
            if (captionSized && Mathf.Approximately(textHeight, lastCaptionTextHeight)) return;
            captionSized = true;
            lastCaptionTextHeight = textHeight;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
            rt.sizeDelta = new Vector2(width, textHeight);
            rt.anchoredPosition = new Vector2(CaptionPad, -UiTheme.Unit * 2f);
            ((RectTransform)captionPanel.transform).sizeDelta = new Vector2(CaptionWidth,
                Mathf.Max(170f, UiTheme.Unit * 2f + textHeight + hintBand));
            LayoutCaptionHints();
        }

        private bool captionSized;
        private float lastCaptionTextHeight;

        /// <summary>Right-align the caption key hints along the panel's bottom edge.</summary>
        private void LayoutCaptionHints()
        {
            if (captionHintRow == null) return;
            captionHintRow.anchorMin = captionHintRow.anchorMax = captionHintRow.pivot = new Vector2(1f, 0f);
            captionHintRow.anchoredPosition = new Vector2(-CaptionPad, HintBottom);
            captionHintRow.sizeDelta = new Vector2(600f, HintRowHeight);

            float x = PlaceHint(skipHint, skipKey, 0f);
            x = PlaceHint(continueHint, continueKey, x - UiTheme.Unit * 2f);
            if (replayHint.gameObject.activeSelf)
                PlaceHint(replayHint, replayKey, x - UiTheme.Unit * 2f);
        }

        // Places a key and its label leftward from x (0 = row's right edge);
        // returns the x of the key's left edge.
        private static float PlaceHint(Text label, RectTransform key, float x)
        {
            float labelWidth = Mathf.Ceil(label.preferredWidth) + 4f;
            var lrt = label.rectTransform;
            lrt.anchorMin = lrt.anchorMax = lrt.pivot = new Vector2(1f, 0.5f);
            lrt.sizeDelta = new Vector2(labelWidth, 30f);
            lrt.anchoredPosition = new Vector2(x, 0f);
            x -= labelWidth + UiTheme.Unit;
            key.anchorMin = key.anchorMax = key.pivot = new Vector2(1f, 0.5f);
            key.anchoredPosition = new Vector2(x, 0f);
            return x - key.sizeDelta.x;
        }

        private void BuildInteractPrompt()
        {
            var container = new GameObject("InteractPrompt", typeof(RectTransform), typeof(CanvasGroup));
            container.transform.SetParent(Canvas.transform, false);
            interactRect = container.GetComponent<RectTransform>();
            // A bottom-relative lane stays clear of world-space monitor copy
            // even when the WebGL canvas is short or not maximized; it lifts
            // above the caption panel while a caption is showing.
            interactRect.anchorMin = interactRect.anchorMax = new Vector2(0.5f, 0f);
            interactRect.pivot = new Vector2(0.5f, 0f);
            interactRect.anchoredPosition = new Vector2(0, PromptLaneBottom);
            interactRect.sizeDelta = new Vector2(300f, PromptHeight);

            interactGroup = container.GetComponent<CanvasGroup>();
            interactGroup.alpha = 0f;
            container.SetActive(false);

            // A Surface plate behind the keycap and label, sized each time they
            // change (see SizeInteractPlate).
            Image plate = UiKit.Panel(container.transform, "PromptPlate");
            plate.raycastTarget = false;
            interactPlate = (RectTransform)plate.transform;
            interactPlate.anchorMin = interactPlate.anchorMax = interactPlate.pivot = new Vector2(0.5f, 0.5f);
            interactPlate.anchoredPosition = Vector2.zero;

            // Key badge (the large Action keycap).
            RectTransform badge = UiKit.Keycap(container.transform, "E", true);
            badge.name = "KeyBadge";
            badgeKey = badge;
            badgeLetter = badge.Find("Key").GetComponent<Text>();
            badgeLetter.name = "KeyLetter";
            badgeLetter.fontSize = 32;

            // Action label to the right of the badge.
            interactLabel = UiKit.Label(container.transform, "InteractLabel", "Interact",
                UiTheme.TextRole.BodyStrong, TextAnchor.MiddleLeft);
            interactLabel.raycastTarget = false;
            interactLabel.horizontalOverflow = HorizontalWrapMode.Wrap;
            SizeInteractPlate();
        }

        private RectTransform interactPlate, badgeKey;
        private const float PromptHeight = 84f;
        private const float PromptLaneBottom = 28f;
        private const float CaptionPanelBottom = 60f;

        /// <summary>The prompt's bottom edge: the old bottom lane, or just above
        /// the caption panel while a caption is showing.</summary>
        private void PlaceInteractPrompt()
        {
            float y = PromptLaneBottom;
            if (captionPanel != null && captionPanel.activeSelf)
                y = CaptionPanelBottom + ((RectTransform)captionPanel.transform).sizeDelta.y + UiTheme.Unit;
            if (!Mathf.Approximately(interactRect.anchoredPosition.y, y))
                interactRect.anchoredPosition = new Vector2(0f, y);
        }
        private const float PromptKeySize = 60f;
        private const float PromptLabelMax = 600f;

        private void SizeInteractPlate()
        {
            if (interactPlate == null || interactLabel == null) return;
            float pad = UiTheme.Unit;
            float keyWidth = Mathf.Max(PromptKeySize, badgeLetter.preferredWidth + 24f);
            float label = Mathf.Min(Mathf.Ceil(interactLabel.preferredWidth) + 4f, PromptLabelMax);
            float total = pad + keyWidth + pad + label + pad * 1.5f;

            interactRect.sizeDelta = new Vector2(total, PromptHeight);
            interactPlate.sizeDelta = new Vector2(total, PromptHeight);

            badgeKey.anchorMin = badgeKey.anchorMax = badgeKey.pivot = new Vector2(0f, 0.5f);
            badgeKey.sizeDelta = new Vector2(keyWidth, PromptKeySize);
            badgeKey.anchoredPosition = new Vector2(pad, 0f);

            var lrt = interactLabel.rectTransform;
            lrt.anchorMin = lrt.anchorMax = lrt.pivot = new Vector2(0f, 0.5f);
            lrt.sizeDelta = new Vector2(label, PromptKeySize);
            lrt.anchoredPosition = new Vector2(pad + keyWidth + pad, 0f);
        }

        private void BuildCrosshair()
        {
            var dot = new GameObject("Crosshair", typeof(RectTransform), typeof(Image));
            dot.transform.SetParent(Canvas.transform, false);
            crosshairRect = dot.GetComponent<RectTransform>();
            crosshairRect.anchorMin = new Vector2(0.5f, 0.5f);
            crosshairRect.anchorMax = new Vector2(0.5f, 0.5f);
            crosshairRect.pivot = new Vector2(0.5f, 0.5f);
            crosshairRect.anchoredPosition = Vector2.zero;
            crosshairRect.sizeDelta = new Vector2(10, 10);
            crosshairImage = dot.GetComponent<Image>();
            crosshairImage.color = new Color(1f, 1f, 1f, 0.75f);
            crosshairImage.raycastTarget = false;
            // A dark rim keeps the dot visible on bright surfaces: on the
            // light-blue briefing screen the accent-tinted dot used to vanish.
            var rim = dot.AddComponent<Outline>();
            rim.effectColor = new Color(0f, 0.03f, 0.07f, 0.85f);
            rim.effectDistance = new Vector2(1.5f, -1.5f);
            var shadow = dot.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0.03f, 0.07f, 0.6f);
            shadow.effectDistance = new Vector2(-1.5f, 1.5f);
        }

        private Text CreateText(string name, Transform parent, int fontSize, TextAnchor anchor)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);

            var t = go.AddComponent<Text>();
            t.font = UIFont;
            t.fontSize = fontSize;
            t.alignment = anchor;
            t.color = Color.white;
            t.supportRichText = true;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }
    }
}
