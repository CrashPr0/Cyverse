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

        public static readonly Color Accent = new Color(0.35f, 0.85f, 1f, 1f);

        private const int BaseCaptionSize = 28;
        private const int BaseObjectiveSize = 24;
        private const float ToastTopOffset = -118f;
        private const float ToastRowGap = 6f;

        // Captions / objective
        private GameObject captionPanel;
        private Text captionText;
        private GameObject objectivePanel;
        private CanvasGroup objectiveGroup;
        private float objectiveHideAt = float.PositiveInfinity;
        private Image objectiveBackground;
        private Outline objectiveOutline;
        private Text objectiveKicker;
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

        private static readonly Color ObjectiveBackground = new Color(0.018f, 0.035f, 0.06f, 0.90f);
        private static readonly Color ObjectiveHighlight = new Color(0.16f, 0.11f, 0.025f, 0.96f);
        private static readonly Color GuideGold = new Color(0.90f, 0.66f, 0.14f, 1f);

        // Progress ring (top-left): endowed-progress onboarding tracker.
        private Image ringFill;
        private Text ringLabel;
        private Text helpHint;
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
            scoreText.text = $"SCORE  <b>{total}</b>";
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
                scorePopup.fontStyle = FontStyle.Bold;
                AddOutline(scorePopup);
            }
            scorePopupDelta += delta;
            var t = scorePopup;
            t.color = scorePopupDelta >= 100 ? new Color(0.90f, 0.66f, 0.14f) : Accent;
            t.text = "+" + scorePopupDelta;
            var rt = t.rectTransform;
            rt.anchorMin = new Vector2(1f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 1f);
            // Starts under the score and drifts down and away. It used to
            // rise through the score digits.
            rt.anchoredPosition = new Vector2(-30, -66);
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
                if (objectiveOutline != null)
                    objectiveOutline.effectColor = Color.Lerp(
                        new Color(Accent.r, Accent.g, Accent.b, 0.75f),
                        GuideGold, objectiveHighlight);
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
                if (helpHint.gameObject.activeSelf != showHint) helpHint.gameObject.SetActive(showHint);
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

        /// <summary>Give a panel a consistent look: tinted bg, accent outline,
        /// and a thin accent bar along the top edge. Shared by the dialogue box,
        /// settings card and controls overlay.</summary>
        public static void StylePanel(GameObject panel, Color bg, Color accent)
        {
            var img = panel.GetComponent<Image>();
            if (img == null) img = panel.AddComponent<Image>();
            img.color = bg;

            var outline = panel.AddComponent<Outline>();
            outline.effectColor = new Color(accent.r, accent.g, accent.b, 0.9f);
            outline.effectDistance = new Vector2(2.5f, 2.5f);

            var bar = new GameObject("AccentBar", typeof(RectTransform), typeof(Image));
            bar.transform.SetParent(panel.transform, false);
            var brt = bar.GetComponent<RectTransform>();
            brt.anchorMin = new Vector2(0, 1);
            brt.anchorMax = new Vector2(1, 1);
            brt.pivot = new Vector2(0.5f, 1);
            brt.sizeDelta = new Vector2(0, 5);
            brt.anchoredPosition = Vector2.zero;
            var barImg = bar.GetComponent<Image>();
            barImg.color = accent;
            barImg.raycastTarget = false;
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
                if (!string.IsNullOrEmpty(action) && interactLabel.text != action)
                {
                    interactLabel.text = action;
                    SizeInteractPlate();
                }
                if (!string.IsNullOrEmpty(key)) badgeLetter.text = key;
            }
        }

        public void ShowCaption(string text)
        {
            float scale = AccessibilitySettings.Instance != null
                ? AccessibilitySettings.Instance.CaptionScale
                : 1f;
            captionText.fontSize = Mathf.RoundToInt(BaseCaptionSize * scale);
            captionText.text = text;
            if (!captionPanel.activeSelf)
            {
                // Only the first line of a conversation glides in; later lines
                // swap in place so reading is never held up.
                captionPanel.SetActive(true);
                UiMotion.Reveal(captionPanel);
            }
        }

        private Text continueHint;
        private const string ContinueText = "[Space] Continue   [" + GameInput.CancelLabel + "] Skip";

        /// <summary>Adds "[R] Hear again" to the dialogue box's hint while the
        /// current line has a voice to replay.</summary>
        public void SetReplayHint(bool canReplay)
        {
            if (continueHint != null)
                continueHint.text = canReplay ? "[R] Hear again   " + ContinueText : ContinueText;
        }

        public void HideCaption()
        {
            captionText.text = string.Empty;
            captionPanel.SetActive(false);
        }

        /// <summary>The next-step line in the one format every level uses: a
        /// step count in the kicker ("STEP 3 OF 6") and a short instruction
        /// (verb + place). Keys belong on the prompt at the object, not here.</summary>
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
            // Keep HUD markers in the ASCII subset so WebGL does not replace
            // arrows/checks with tofu squares when no fallback font exists.
            objectiveKicker.text = complete ? "[OK]  MISSION UPDATE"
                : objectiveStep > 0 && objectiveStepTotal > 0
                    ? $">  NEXT TASK  ·  STEP {Mathf.Min(objectiveStep, objectiveStepTotal)} OF {objectiveStepTotal}"
                      + (objectiveTag != null ? "  ·  " + objectiveTag : string.Empty)
                    : ">  NEXT TASK";
            objectiveKicker.color = complete ? new Color(0.30f, 1f, 0.55f) : GuideGold;
            objectiveText.text = display;

            if (changed || !hadObjective)
                PlaytestMetrics.RecordObjective(display);

            if (changed)
            {
                objectiveHighlight = 1f;
                if (!AccessibilitySettings.ReduceMotion) objectivePop = 1.04f;
                UiMotion.FadeIn(objectiveText, UiMotion.Base);
            }
        }

        /// <summary>Updates the top-left progress ring. Starts pre-filled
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
            var t = CreateText("Toast", Canvas.transform, 26, TextAnchor.UpperCenter);
            t.fontStyle = FontStyle.Bold;
            t.color = color;
            t.text = message;
            AddOutline(t);
            var rt = t.rectTransform;
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.sizeDelta = new Vector2(960f, 40f);
            rt.sizeDelta = new Vector2(960f,
                Mathf.Clamp(t.preferredHeight + 8f, 40f, 86f));
            AddToastPlate(t);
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

        private void CompactToastRows()
        {
            activeToasts.RemoveAll(toast => toast == null);
            // The task-complete banner shares this slot; stack toasts below it
            // while it is up instead of drawing both over each other.
            float y = ToastTopOffset - TaskCelebration.ReservedHeight;
            for (int i = 0; i < activeToasts.Count; i++)
            {
                RectTransform rect = activeToasts[i].rectTransform;
                // Rows close up smoothly when one above leaves.
                UiMotion.MoveTo(rect, new Vector2(0, y));
                y -= rect.sizeDelta.y + ToastRowGap;
            }
        }

        private const string ToastPlateName = "Plate";
        private const float ToastPlateAlpha = 0.66f;

        /// <summary>A dark plate behind a toast so it reads over bright rooms.
        /// It is a child of the text, so it moves and dies with it; its own
        /// canvas sorts it behind the HUD text instead of on top.</summary>
        private void AddToastPlate(Text toast)
        {
            var plate = new GameObject(ToastPlateName, typeof(RectTransform), typeof(Image), typeof(Canvas));
            plate.transform.SetParent(toast.transform, false);
            var rt = plate.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            float width = Mathf.Min(toast.preferredWidth, toast.rectTransform.sizeDelta.x) + 44f;
            rt.sizeDelta = new Vector2(width, toast.rectTransform.sizeDelta.y + 6f);
            rt.anchoredPosition = Vector2.zero;
            var image = plate.GetComponent<Image>();
            image.color = new Color(0.03f, 0.05f, 0.08f, ToastPlateAlpha);
            image.raycastTarget = false;
            var canvas = plate.GetComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingOrder = Canvas.sortingOrder - 1;
        }

        private IEnumerator ToastRoutine(Text t, Color baseColor)
        {
            const float hold = 1.7f, fade = 0.4f;
            Transform plateT = t != null ? t.transform.Find(ToastPlateName) : null;
            Image plate = plateT != null ? plateT.GetComponent<Image>() : null;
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
                if (plate != null)
                {
                    Color pc = plate.color;
                    pc.a = ToastPlateAlpha * left;
                    plate.color = pc;
                }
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
            objectivePanel = new GameObject("NextTaskPanel", typeof(RectTransform), typeof(Image));
            objectivePanel.transform.SetParent(Canvas.transform, false);
            objectiveGroup = objectivePanel.AddComponent<CanvasGroup>();
            objectiveBackground = objectivePanel.GetComponent<Image>();
            objectiveBackground.color = ObjectiveBackground;
            objectiveBackground.raycastTarget = false;
            objectiveOutline = objectivePanel.AddComponent<Outline>();
            objectiveOutline.effectColor = new Color(Accent.r, Accent.g, Accent.b, 0.75f);
            objectiveOutline.effectDistance = new Vector2(2f, -2f);

            var cue = new GameObject("NextTaskCue", typeof(RectTransform), typeof(Image));
            cue.transform.SetParent(objectivePanel.transform, false);
            var cueRt = cue.GetComponent<RectTransform>();
            cueRt.anchorMin = new Vector2(0f, 0f);
            cueRt.anchorMax = new Vector2(0f, 1f);
            cueRt.pivot = new Vector2(0f, 0.5f);
            cueRt.anchoredPosition = Vector2.zero;
            cueRt.sizeDelta = new Vector2(7f, 0f);
            cue.GetComponent<Image>().color = GuideGold;
            cue.GetComponent<Image>().raycastTarget = false;

            objectiveKicker = CreateText("NextTaskLabel", objectivePanel.transform, 15, TextAnchor.UpperLeft);
            objectiveKicker.fontStyle = FontStyle.Bold;
            objectiveKicker.color = GuideGold;
            objectiveKicker.text = ">  NEXT TASK";
            var kickerRt = objectiveKicker.rectTransform;
            kickerRt.anchorMin = new Vector2(0f, 1f);
            kickerRt.anchorMax = new Vector2(1f, 1f);
            kickerRt.pivot = new Vector2(0f, 1f);
            kickerRt.anchoredPosition = new Vector2(25f, -10f);
            kickerRt.sizeDelta = new Vector2(-50f, 22f);

            objectiveText = CreateText("Objective", objectivePanel.transform, BaseObjectiveSize, TextAnchor.UpperLeft);
            objectiveText.fontStyle = FontStyle.Bold;
            AddOutline(objectiveText);
            PinObjectiveToTop();
            objectiveText.text = string.Empty;
        }

        /// <summary>Force the objective banner to the top-centre of the screen.
        /// Re-asserted on every update so nothing can leave it stranded in the
        /// middle of the view (e.g. a reset RectTransform in a built scene).</summary>
        private void PinObjectiveToTop()
        {
            if (objectivePanel == null || objectiveText == null) return;

            var panelRt = objectivePanel.GetComponent<RectTransform>();
            panelRt.anchorMin = new Vector2(0.5f, 1f);
            panelRt.anchorMax = new Vector2(0.5f, 1f);
            panelRt.pivot = new Vector2(0.5f, 1f);
            panelRt.anchoredPosition = new Vector2(0f, -18f);
            panelRt.sizeDelta = new Vector2(1080f, 84f);

            var rt = objectiveText.rectTransform;
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(0f, 0f);
            rt.anchoredPosition = new Vector2(25f, 10f);
            rt.sizeDelta = new Vector2(-50f, 45f);
        }

        private void BuildScore()
        {
            // A dark plate keeps the score readable over bright ceilings and
            // beams. Built first so it draws behind the text.
            var plate = new GameObject("ScorePlate", typeof(RectTransform), typeof(Image));
            plate.transform.SetParent(Canvas.transform, false);
            var plateImage = plate.GetComponent<Image>();
            plateImage.color = new Color(0.03f, 0.05f, 0.08f, 0.62f);
            plateImage.raycastTarget = false;
            var plateRt = plate.GetComponent<RectTransform>();
            plateRt.anchorMin = plateRt.anchorMax = plateRt.pivot = new Vector2(1f, 1f);
            plateRt.anchoredPosition = new Vector2(-16f, -16f);
            plateRt.sizeDelta = new Vector2(236f, 44f);

            scoreText = CreateText("Score", Canvas.transform, 26, TextAnchor.UpperRight);
            var rt = scoreText.rectTransform;
            rt.anchorMin = new Vector2(1f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 1f);
            rt.anchoredPosition = new Vector2(-30, -24);
            rt.sizeDelta = new Vector2(320, 44);
            scoreText.color = Accent;
            AddOutline(scoreText);
            scoreText.text = "SCORE  <b>0</b>";
        }

        // Quiet "H  Help" reminder (bottom-left; the evidence inventory takes the
        // bottom-right) for the controls card; the key
        // itself is handled by ControlsOverlay. Hidden while a menu owns the screen.
        private void BuildHelpHint()
        {
            helpHint = CreateText("HelpHint", Canvas.transform, 18, TextAnchor.LowerLeft);
            var rt = helpHint.rectTransform;
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(0f, 0f);
            rt.pivot = new Vector2(0f, 0f);
            rt.anchoredPosition = new Vector2(30, 22);
            rt.sizeDelta = new Vector2(200, 30);
            helpHint.color = new Color(0.6f, 0.85f, 1f, 0.55f);
            AddOutline(helpHint);
            helpHint.text = "<b>H</b>  Help";
            helpHint.raycastTarget = false;
        }

        private void BuildProgressRing()
        {
            var container = new GameObject("ProgressRing", typeof(RectTransform));
            container.transform.SetParent(Canvas.transform, false);
            var rt = container.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(30, -24);
            rt.sizeDelta = new Vector2(60, 60);

            Sprite donut = BuildDonutSprite();

            var baseGo = new GameObject("RingBase", typeof(RectTransform), typeof(Image));
            baseGo.transform.SetParent(container.transform, false);
            FillParent(baseGo.GetComponent<RectTransform>());
            var ringBase = baseGo.GetComponent<Image>();
            ringBase.sprite = donut;
            ringBase.color = new Color(1f, 1f, 1f, 0.16f);
            ringBase.raycastTarget = false;

            var fillGo = new GameObject("RingFill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(container.transform, false);
            FillParent(fillGo.GetComponent<RectTransform>());
            ringFill = fillGo.GetComponent<Image>();
            ringFill.sprite = donut;
            ringFill.color = new Color(0.90f, 0.66f, 0.14f); // Spartan gold — reads as "reward" vs the cyan HUD
            ringFill.type = Image.Type.Filled;
            ringFill.fillMethod = Image.FillMethod.Radial360;
            ringFill.fillOrigin = (int)Image.Origin360.Top;
            ringFill.fillClockwise = true;
            ringFill.fillAmount = RingEndowedStart; // endowed progress: never starts empty
            ringFill.raycastTarget = false;

            ringLabel = CreateText("RingLabel", container.transform, 16, TextAnchor.MiddleCenter);
            FillParent(ringLabel.rectTransform);
            AddOutline(ringLabel);
            ringLabel.text = "0/3";

            ringDisplayed = RingEndowedStart;
            ringTarget = RingEndowedStart;
        }

        private static void FillParent(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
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
            captionPanel = new GameObject("CaptionPanel", typeof(RectTransform), typeof(Image));
            captionPanel.transform.SetParent(Canvas.transform, false);
            var prt = captionPanel.GetComponent<RectTransform>();
            prt.anchorMin = new Vector2(0.5f, 0f);
            prt.anchorMax = new Vector2(0.5f, 0f);
            prt.pivot = new Vector2(0.5f, 0f);
            prt.anchoredPosition = new Vector2(0, 60);
            prt.sizeDelta = new Vector2(1400, 170);
            StylePanel(captionPanel, new Color(0.02f, 0.04f, 0.07f, 0.82f), Accent);

            captionText = CreateText("CaptionText", captionPanel.transform, BaseCaptionSize, TextAnchor.MiddleCenter);
            var rt = captionText.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(28, 18);
            rt.offsetMax = new Vector2(-28, -18);
            AddOutline(captionText);

            // "continue" hint in the corner of the dialogue box
            var hint = CreateText("ContinueHint", captionPanel.transform, 18, TextAnchor.LowerRight);
            continueHint = hint;
            hint.color = new Color(0.6f, 0.85f, 1f, 0.9f);
            var hrt = hint.rectTransform;
            hrt.anchorMin = new Vector2(1, 0);
            hrt.anchorMax = new Vector2(1, 0);
            hrt.pivot = new Vector2(1, 0);
            hrt.anchoredPosition = new Vector2(-18, 8);
            hrt.sizeDelta = new Vector2(600, 26); // room for "[R] Hear again  [Space] Continue  [TAB] Skip"
            hint.text = ContinueText;

            captionPanel.SetActive(false);
        }

        private void BuildInteractPrompt()
        {
            var container = new GameObject("InteractPrompt", typeof(RectTransform), typeof(CanvasGroup));
            container.transform.SetParent(Canvas.transform, false);
            interactRect = container.GetComponent<RectTransform>();
            // A bottom-relative lane stays clear of world-space monitor copy
            // even when the WebGL canvas is short or not maximized.
            interactRect.anchorMin = new Vector2(0.5f, 0f);
            interactRect.anchorMax = new Vector2(0.5f, 0f);
            interactRect.pivot = new Vector2(0.5f, 0f);
            interactRect.anchoredPosition = new Vector2(0, 28f);
            interactRect.sizeDelta = new Vector2(420, 72);

            interactGroup = container.GetComponent<CanvasGroup>();
            interactGroup.alpha = 0f;
            container.SetActive(false);

            // A dark plate behind the badge and label, sized to the label
            // each time it changes (see SizeInteractPlate).
            var promptPlate = new GameObject("PromptPlate", typeof(RectTransform), typeof(Image));
            promptPlate.transform.SetParent(container.transform, false);
            interactPlate = promptPlate.GetComponent<RectTransform>();
            interactPlate.anchorMin = interactPlate.anchorMax = new Vector2(0.5f, 0.5f);
            interactPlate.pivot = new Vector2(0f, 0.5f);
            interactPlate.anchoredPosition = new Vector2(-192f, 0f);
            var promptPlateImage = promptPlate.GetComponent<Image>();
            promptPlateImage.color = new Color(0.03f, 0.05f, 0.08f, 0.6f);
            promptPlateImage.raycastTarget = false;

            // Key badge (the "large E").
            var badge = new GameObject("KeyBadge", typeof(RectTransform), typeof(Image));
            badge.transform.SetParent(container.transform, false);
            var brt = badge.GetComponent<RectTransform>();
            brt.anchorMin = new Vector2(0.5f, 0.5f);
            brt.anchorMax = new Vector2(0.5f, 0.5f);
            brt.pivot = new Vector2(0.5f, 0.5f);
            brt.anchoredPosition = new Vector2(-150, 0);
            brt.sizeDelta = new Vector2(58, 58);
            badge.GetComponent<Image>().color = Accent;

            badgeLetter = CreateText("KeyLetter", badge.transform, 36, TextAnchor.MiddleCenter);
            badgeLetter.fontStyle = FontStyle.Bold;
            badgeLetter.color = new Color(0.02f, 0.05f, 0.08f); // dark on cyan
            badgeLetter.text = "E";
            var lrt = badgeLetter.rectTransform;
            lrt.anchorMin = Vector2.zero;
            lrt.anchorMax = Vector2.one;
            lrt.offsetMin = Vector2.zero;
            lrt.offsetMax = Vector2.zero;

            // Action label to the right of the badge.
            interactLabel = CreateText("InteractLabel", container.transform, 26, TextAnchor.MiddleLeft);
            var ilrt = interactLabel.rectTransform;
            ilrt.anchorMin = new Vector2(0.5f, 0.5f);
            ilrt.anchorMax = new Vector2(0.5f, 0.5f);
            ilrt.pivot = new Vector2(0f, 0.5f);
            ilrt.anchoredPosition = new Vector2(-110, 0);
            // Wide enough for one line of "Put down PAYROLL DATA" or
            // "Place SECURITY TOKEN — TOKEN SLOT".
            ilrt.sizeDelta = new Vector2(600, 58);
            interactLabel.text = "Interact";
            SizeInteractPlate();
        }

        private RectTransform interactPlate;

        private void SizeInteractPlate()
        {
            if (interactPlate == null || interactLabel == null) return;
            // Badge (from -179) + gap + label + padding.
            float label = Mathf.Min(interactLabel.preferredWidth, 600f);
            interactPlate.sizeDelta = new Vector2(82f + label + 22f, 72f);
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
