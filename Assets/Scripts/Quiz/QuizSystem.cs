using System;
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.UI;
using Cyverse.Audio;
using Cyverse.Core;
using Cyverse.Interaction;
using Cyverse.UI;

namespace Cyverse.Quiz
{
    /// <summary>One multiple-choice knowledge-check question.</summary>
    [Serializable]
    public class QuizQuestion
    {
        public string question;
        public string[] options;    // exactly 3
        public int correctIndex;    // 0..2
        public string explanation;  // shown after answering, right or wrong

        public QuizQuestion(string question, string[] options, int correctIndex, string explanation)
        {
            this.question = question;
            this.options = options;
            this.correctIndex = correctIndex;
            this.explanation = explanation;
        }

        /// <summary>A copy with the options in random order and correctIndex
        /// remapped, so the original (shared, authored) question is untouched.</summary>
        public QuizQuestion Shuffled()
        {
            if (options == null || options.Length < 2) return this;
            int n = options.Length;
            int[] order = new int[n];
            for (int i = 0; i < n; i++) order[i] = i;
            for (int i = n - 1; i > 0; i--)
            {
                int j = UnityEngine.Random.Range(0, i + 1);
                (order[i], order[j]) = (order[j], order[i]);
            }
            var shuffled = new string[n];
            int correct = correctIndex;
            for (int i = 0; i < n; i++)
            {
                shuffled[i] = options[order[i]];
                if (order[i] == correctIndex) correct = i;
            }
            return new QuizQuestion(question, shuffled, correct, explanation);
        }
    }

    /// <summary>
    /// Gamified assessment: shows a styled multiple-choice card, answered with
    /// the 1/2/3 keys. Awards points (more for a correct first answer), gives
    /// immediate feedback, then reports back via callback. The feedback (with
    /// the explanation) stays up until the player presses Enter or Space, so
    /// it can actually be read; automated playthroughs and batch runs move on
    /// after <see cref="feedbackSeconds"/> instead. Keyboard-only, so it needs
    /// no EventSystem and stays accessible.
    /// </summary>
    public class QuizSystem : MonoBehaviour, IGameplayActionTarget
    {
        public static QuizSystem Instance { get; private set; }

        public int correctPoints = 100;
        public int wrongPoints = 25;
        public float feedbackSeconds = 2.2f;

        /// <summary>Automated playthroughs set this so they need not wait out the read delay.</summary>
        public bool skipReadDelay;

        private GameObject card;
        private Text bodyText;
        private Text feedbackText;
        private Text headerText;
        private GameObject dimmer;
        private Text explanationText;
        private Text progressText;
        private GameObject progressBar;
        private GameObject explanationBox;
        private Button nextButton;
        private Button continueButton;
        private readonly List<AnswerRow> rows = new List<AnswerRow>();
        private bool questionMode;
        private bool hasProgress;

        private sealed class AnswerRow
        {
            public GameObject go;
            public Image fill;
            public Text option;
            public Text tag;
        }

        private QuizQuestion current;
        private float askedAt;
        private Action<bool> onAnswered;
        private bool awaitingInput;
        private bool awaitingContinue;
        private bool lastAnswerCorrect;
        private bool automatedAnswer;
        private float continueAt;
        // A key still down from answering must not also dismiss the feedback.
        private const float ContinueGuardSeconds = 0.4f;

        /// <summary>Feedback is on screen, waiting for the player to continue.</summary>
        public bool IsAwaitingContinue => awaitingContinue;
        private bool AutoAdvance => Application.isBatchMode || skipReadDelay || automatedAnswer;
        private float acceptInputAt;
        private Action onMessageDone;
        private bool messageOpen;
        private ModalSession.Lease modal;

        public bool IsAwaitingInput => awaitingInput;
        public QuizQuestion CurrentQuestion => current;
        public bool IsShowingMessage => messageOpen;
        private bool ReadDelayOver => skipReadDelay || Time.unscaledTime >= acceptInputAt;

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(this); return; }
            Instance = this;
        }

        /// <summary>Show a question; the callback receives whether it was correct.</summary>
        public void Ask(QuizQuestion q, Action<bool> answered, float readDelay = 0f, string header = null)
        {
            if (q == null) { answered?.Invoke(true); return; }
            if (card == null) Build();
            if (!ModalSession.TryOpen(this, ModalSession.Channel.Quiz, out modal))
            {
                // Another panel still owns the screen. Wait for it to close
                // rather than marking a question the player never saw as wrong.
                StartCoroutine(AskWhenFree(q, answered, readDelay, header));
                return;
            }
            modal.AllowSettingsOverlay();

            current = q;
            onAnswered = answered;
            askedAt = Time.unscaledTime;

            ShowQuestion(q, header ?? "KNOWLEDGE CHECK");
            acceptInputAt = Time.unscaledTime + readDelay;
            feedbackText.text = ReadDelayOver ? PromptText : ReadingText;
            FitLayout();
            SetCardActive(true);
            awaitingInput = true;
        }

        private IEnumerator AskWhenFree(QuizQuestion q, Action<bool> answered,
            float readDelay, string header)
        {
            float giveUpAt = Time.unscaledTime + 30f;
            while (Time.unscaledTime < giveUpAt)
            {
                yield return null;
                if (ModalSession.TryOpen(this, ModalSession.Channel.Quiz, out modal))
                {
                    // Hand the lease back and take the normal path.
                    modal.Close();
                    modal = null;
                    Ask(q, answered, readDelay, header);
                    yield break;
                }
            }
            answered?.Invoke(false);
        }

        private const string PromptText = "Press 1, 2 or 3 to answer";
        private const string ReadingText = "Read the question carefully...";

        /// <summary>Show a titled text card (e.g. exam results) until the player confirms.</summary>
        public void ShowMessage(string header, string body, Action done)
        {
            if (card == null) Build();
            if (!ModalSession.TryOpen(this, ModalSession.Channel.Quiz, out modal))
            {
                done?.Invoke();
                return;
            }
            modal.AllowSettingsOverlay();

            questionMode = false;
            HideQuestionParts();
            headerText.text = header;
            bodyText.text = body;
            feedbackText.text = "Press 1 or Enter to continue";
            nextButton.gameObject.SetActive(false);
            continueButton.gameObject.SetActive(true);
            FitLayout();
            onMessageDone = done;
            SetCardActive(true);
            messageOpen = true;
        }

        void Update()
        {
            if (GameState.MenuOpen || ModalSession.IsTransitionFrame) return;
            if (messageOpen)
            {
                if (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Keypad1) ||
                    Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
                    GameplayActions.TryApply(this, GameplayAction.Choose(0));
                return;
            }
            if (awaitingContinue)
            {
                if (Time.unscaledTime >= continueAt &&
                    (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) ||
                     Input.GetKeyDown(KeyCode.Space)))
                    FinishQuestion();
                return;
            }
            if (!awaitingInput || !ReadDelayOver) return;
            if (feedbackText.text == ReadingText) feedbackText.text = PromptText;

            int choice = -1;
            if (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Keypad1)) choice = 0;
            else if (Input.GetKeyDown(KeyCode.Alpha2) || Input.GetKeyDown(KeyCode.Keypad2)) choice = 1;
            else if (Input.GetKeyDown(KeyCode.Alpha3) || Input.GetKeyDown(KeyCode.Keypad3)) choice = 2;

            if (choice >= 0)
                GameplayActions.TryApply(this, GameplayAction.Choose(choice));
        }

        public bool TryApply(GameplayAction action, GameObject actor)
        {
            if (action.Kind == GameplayActionKind.Choose && messageOpen)
            {
                CloseMessage();
                return true;
            }
            if (action.Kind == GameplayActionKind.Choose && awaitingContinue)
            {
                FinishQuestion();
                return true;
            }
            if (action.Kind != GameplayActionKind.Choose || !awaitingInput || !ReadDelayOver || current == null ||
                current.options == null || action.Index < 0 || action.Index >= current.options.Length)
                return false;

            Answer(action.Index);
            return true;
        }

        /// <summary>Answers the current question correctly, ignoring the read delay. For automated playthroughs.</summary>
        public bool AnswerCorrectly(GameObject actor = null)
        {
            if (current == null || !awaitingInput) return false;
            bool previous = skipReadDelay;
            skipReadDelay = true;
            automatedAnswer = true;
            bool applied = GameplayActions.TryApply(this, GameplayAction.Choose(current.correctIndex), actor);
            automatedAnswer = false;
            skipReadDelay = previous;
            return applied;
        }

        private void CloseMessage()
        {
            messageOpen = false;
            SetCardActive(false);
            modal?.Close();
            modal = null;
            var cb = onMessageDone;
            onMessageDone = null;
            cb?.Invoke();
        }

        private void Answer(int choice)
        {
            awaitingInput = false;
            bool correct = choice == current.correctIndex;
            Core.PlaytestMetrics.RecordAnswer("quiz", correct, Time.unscaledTime - askedAt, current.question,
                current.options != null && choice >= 0 && choice < current.options.Length ? current.options[choice] : choice.ToString());

            ScoreSystem.QuizTotal++;
            if (correct)
            {
                ScoreSystem.QuizCorrect++;
                ScoreSystem.Streak++;
                if (ScoreSystem.Streak > ScoreSystem.BestStreak) ScoreSystem.BestStreak = ScoreSystem.Streak;

                float mult = ScoreSystem.ComboMultiplier;
                int awarded = Mathf.RoundToInt(correctPoints * mult);
                ScoreSystem.Add(awarded);

                string comboTag = mult > 1f ? $"  <color=#{Hex(UiTheme.Action)}><b>COMBO x{mult:0.#}!</b></color>" : "";
                feedbackText.text = $"<color=#{Hex(UiTheme.Correct)}><b>Correct!</b>  +{awarded} points</color>{comboTag}";

                if (Sfx.Instance != null) Sfx.Instance.PlayStreak(ScoreSystem.Streak);
                if (mult > 1f && UI.HudUI.Instance != null)
                    UI.HudUI.Instance.ShowToast($"COMBO x{mult:0.#}!", UiTheme.Action);
            }
            else
            {
                ScoreSystem.Streak = 0;
                ScoreSystem.Add(wrongPoints);
                // The rows say which option was picked and which is right; the
                // explanation box says why.
                feedbackText.text = $"<color=#{Hex(UiTheme.Wrong)}><b>Not quite.</b>  +{wrongPoints} points</color>";
                if (Sfx.Instance != null) Sfx.Instance.PlayDeny();
            }

            ShowAnswered(choice);
            lastAnswerCorrect = correct;
            if (AutoAdvance)
            {
                FitLayout();
                StartCoroutine(CloseAfterFeedback());
                return;
            }
            FitLayout();
            continueAt = Time.unscaledTime + ContinueGuardSeconds;
            awaitingContinue = true;
        }

        private IEnumerator CloseAfterFeedback()
        {
            yield return new WaitForSecondsRealtime(feedbackSeconds);
            FinishQuestion();
        }

        private void FinishQuestion()
        {
            bool correct = lastAnswerCorrect;
            awaitingContinue = false;
            SetCardActive(false);
            modal?.Close();
            modal = null;
            var cb = onAnswered;
            onAnswered = null;
            cb?.Invoke(correct);
        }

        private void OnDestroy()
        {
            modal?.Close();
        }

        // ---- Question card ------------------------------------------------------

        private static readonly Color CorrectTint = new Color32(0x0F, 0x2A, 0x20, 255);
        private static readonly Color WrongTint = new Color32(0x2A, 0x14, 0x14, 255);
        // "KNOWLEDGE CHECK  2 / 5" -> kicker "KNOWLEDGE CHECK", "Question 2 of 5".
        private static readonly Regex CountSuffix = new Regex(@"^(.*?)[\s\-:]*(\d+)\s*/\s*(\d+)\s*$");

        private static string Hex(Color c) => ColorUtility.ToHtmlStringRGB(c);

        private void SetCardActive(bool active)
        {
            if (dimmer != null) dimmer.SetActive(active);
            card.SetActive(active);
        }

        private void ShowQuestion(QuizQuestion q, string header)
        {
            questionMode = true;
            hasProgress = false;

            if (progressBar != null)
            {
                progressBar.SetActive(false);
                Destroy(progressBar);
                progressBar = null;
            }
            Match m = CountSuffix.Match(header);
            if (m.Success && int.TryParse(m.Groups[2].Value, out int n)
                && int.TryParse(m.Groups[3].Value, out int total) && total > 0 && n >= 1 && n <= total)
            {
                hasProgress = true;
                header = m.Groups[1].Value.Trim();
                progressText.text = $"Question {n} of {total}";
                progressBar = UiKit.Segments(card.transform, n - 1, n - 1, total).gameObject;
            }
            progressText.gameObject.SetActive(hasProgress);

            headerText.text = header;
            bodyText.text = q.question;

            int count = q.options.Length;
            for (int i = 0; i < rows.Count || i < count; i++)
            {
                while (rows.Count <= i) rows.Add(BuildRow(rows.Count));
                if (i < count) ResetRow(rows[i], q.options[i]);
                else rows[i].go.SetActive(false);
            }

            explanationText.text = q.explanation ?? "";
            explanationBox.SetActive(false);
            nextButton.gameObject.SetActive(false);
            continueButton.gameObject.SetActive(false);
        }

        private void HideQuestionParts()
        {
            progressText.gameObject.SetActive(false);
            if (progressBar != null) progressBar.SetActive(false);
            foreach (AnswerRow row in rows) row.go.SetActive(false);
            explanationBox.SetActive(false);
        }

        private void ResetRow(AnswerRow row, string option)
        {
            row.go.SetActive(true);
            row.fill.color = UiTheme.Surface;
            UiKit.Border(row.go, UiTheme.Hairline, RowBorder);
            row.option.text = option;
            row.option.color = UiTheme.Text;
            row.tag.gameObject.SetActive(false);
        }

        /// <summary>Colours the rows once an option is picked: the right one Correct,
        /// a wrong pick Wrong, the rest muted. The explanation and Next button appear.</summary>
        private void ShowAnswered(int choice)
        {
            for (int i = 0; i < current.options.Length && i < rows.Count; i++)
            {
                AnswerRow row = rows[i];
                bool right = i == current.correctIndex;
                bool pickedWrong = i == choice && !right;
                if (right || pickedWrong)
                {
                    Color accent = right ? UiTheme.Correct : UiTheme.Wrong;
                    row.fill.color = right ? CorrectTint : WrongTint;
                    UiKit.Border(row.go, accent, RowAnsweredBorder);
                    row.tag.text = right ? "Correct answer" : "Your answer";
                    row.tag.color = accent;
                    row.tag.gameObject.SetActive(true);
                }
                else
                {
                    row.option.color = UiTheme.TextTertiary;
                }
            }
            explanationBox.SetActive(!string.IsNullOrEmpty(explanationText.text));
            nextButton.gameObject.SetActive(true);
        }

        private AnswerRow BuildRow(int index)
        {
            Image fill = UiKit.Panel(card.transform, "AnswerRow_" + (index + 1), 1f);
            fill.raycastTarget = false;
            var rt = (RectTransform)fill.transform;

            RectTransform cap = UiKit.Keycap(rt, (index + 1).ToString());
            cap.anchorMin = cap.anchorMax = new Vector2(0f, 0.5f);
            cap.pivot = new Vector2(0f, 0.5f);
            cap.anchoredPosition = new Vector2(RowPad, 0f);

            Text option = MakeLabel(rt, "Option", "", UiTheme.TextRole.Body, TextAnchor.MiddleLeft);
            var ort = option.rectTransform;
            ort.anchorMin = Vector2.zero; ort.anchorMax = Vector2.one;
            ort.offsetMin = new Vector2(RowTextLeft, 0f);
            ort.offsetMax = new Vector2(-(RowTagWidth + 2f * RowPad), 0f);

            Text tag = MakeLabel(rt, "Tag", "", UiTheme.TextRole.BodyStrong, TextAnchor.MiddleRight);
            var trt = tag.rectTransform;
            trt.anchorMin = trt.anchorMax = new Vector2(1f, 0.5f);
            trt.pivot = new Vector2(1f, 0.5f);
            trt.sizeDelta = new Vector2(RowTagWidth, 40f);
            trt.anchoredPosition = new Vector2(-RowPad, 0f);
            tag.gameObject.SetActive(false);

            return new AnswerRow { go = fill.gameObject, fill = fill, option = option, tag = tag };
        }

        private void Build()
        {
            var canvas = UI.HudUI.Instance != null ? UI.HudUI.Instance.Canvas.transform : null;

            // Ground dimmer behind the card.
            dimmer = new GameObject("QuizDimmer", typeof(RectTransform), typeof(Image));
            dimmer.transform.SetParent(canvas, false);
            var dimRect = (RectTransform)dimmer.transform;
            dimRect.anchorMin = Vector2.zero; dimRect.anchorMax = Vector2.one;
            dimRect.offsetMin = dimRect.offsetMax = Vector2.zero;
            var dimImage = dimmer.GetComponent<Image>();
            Color dim = UiTheme.Ground;
            dim.a = UiTheme.DimAlpha;
            dimImage.color = dim;
            dimImage.raycastTarget = false;

            Image panel = UiKit.Panel(canvas, "QuizCard", 1f);
            card = panel.gameObject;
            var rt = (RectTransform)card.transform;
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(0, RestingOffsetY);
            rt.sizeDelta = new Vector2(CardWidth, MinCardHeight);

            headerText = MakeLabel(card.transform, "Header", "KNOWLEDGE CHECK",
                UiTheme.TextRole.Label, TextAnchor.MiddleLeft, UiTheme.Info);

            progressText = MakeLabel(card.transform, "Progress", "", UiTheme.TextRole.Small,
                TextAnchor.MiddleLeft, UiTheme.TextSecondary);

            bodyText = MakeLabel(card.transform, "Body", "", UiTheme.TextRole.H1, TextAnchor.UpperLeft);

            // Explanation box: Raised, an Info "i" and the explanation.
            Image box = UiKit.Panel(card.transform, "Explanation", 1f);
            box.color = UiTheme.Raised;
            box.raycastTarget = false;
            explanationBox = box.gameObject;
            var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            iconGo.transform.SetParent(explanationBox.transform, false);
            iconGo.GetComponent<Image>().color = Color.clear;
            iconGo.GetComponent<Image>().raycastTarget = false;
            var irt = (RectTransform)iconGo.transform;
            irt.anchorMin = irt.anchorMax = new Vector2(0f, 1f);
            irt.pivot = new Vector2(0f, 1f);
            irt.sizeDelta = new Vector2(ExplanationIcon, ExplanationIcon);
            irt.anchoredPosition = new Vector2(RowPad, -ExplanationPad);
            UiKit.Border(iconGo, UiTheme.Info, 2f);
            Text glyph = MakeLabel(iconGo.transform, "Glyph", "i", UiTheme.TextRole.BodyStrong,
                TextAnchor.MiddleCenter, UiTheme.Info);
            var grt = glyph.rectTransform;
            grt.anchorMin = Vector2.zero; grt.anchorMax = Vector2.one;
            grt.offsetMin = grt.offsetMax = Vector2.zero;
            explanationText = MakeLabel(explanationBox.transform, "ExplanationText", "",
                UiTheme.TextRole.Body, TextAnchor.UpperLeft);
            var ert = explanationText.rectTransform;
            ert.anchorMin = Vector2.zero; ert.anchorMax = Vector2.one;
            ert.offsetMin = new Vector2(ExplanationTextLeft, ExplanationPad);
            ert.offsetMax = new Vector2(-RowPad, -ExplanationPad);

            // Footer: Small score line on the left, the Continue button on the right.
            feedbackText = MakeLabel(card.transform, "Feedback", "", UiTheme.TextRole.Small,
                TextAnchor.MiddleLeft, UiTheme.TextSecondary);
            var frt = feedbackText.rectTransform;
            frt.anchorMin = new Vector2(0, 0); frt.anchorMax = new Vector2(1, 0);
            frt.pivot = new Vector2(0.5f, 0);
            frt.offsetMin = new Vector2(Inset, Pad);
            frt.offsetMax = new Vector2(-(Inset + ButtonWidth + 2f * UiTheme.Unit), Pad + FooterHeight);

            nextButton = MakeFooterButton("Continue", "Space");
            continueButton = MakeFooterButton("Continue", "Enter");
            // Clicks take the same guarded paths as Space / Enter in Update().
            nextButton.onClick.AddListener(() =>
            {
                if (awaitingContinue && Time.unscaledTime >= continueAt) FinishQuestion();
            });
            continueButton.onClick.AddListener(() =>
            {
                if (messageOpen) CloseMessage();
            });
            ModalSession.EnsureEventSystem();

            SetCardActive(false);
        }

        private Button MakeFooterButton(string label, string key)
        {
            Button b = UiKit.MakeButton(card.transform, label, key, true);
            var brt = (RectTransform)b.transform;
            brt.anchorMin = brt.anchorMax = new Vector2(1f, 0f);
            brt.pivot = new Vector2(1f, 0f);
            brt.sizeDelta = new Vector2(ButtonWidth, FooterHeight);
            brt.anchoredPosition = new Vector2(-Inset, Pad);
            b.gameObject.SetActive(false);
            return b;
        }

        private static Text MakeLabel(Transform parent, string name, string text,
            UiTheme.TextRole role, TextAnchor anchor, Color? color = null)
        {
            Text t = UiKit.Label(parent, name, text, role, anchor);
            if (color.HasValue) t.color = color.Value;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            return t;
        }

        // ---- Layout ------------------------------------------------------------
        // A 1200 wide modal, laid out top to bottom: kicker, progress, question,
        // answer rows, explanation, footer. The card grows to fit (up to what the
        // screen allows below the objective bar). A question that needs more than
        // two lines drops from H1 to H2; if the card still cannot fit, the
        // explanation and option text step down towards 18 (the smallest allowed).
        // Message mode (exam review) is a kicker, one body block and the footer.

        private const float CardWidth = 1200f;
        private const float MinCardHeight = 520f;
        private const float RestingOffsetY = 40f;
        private const float Pad = UiTheme.Unit * 3f;       // 36, card edge to content
        private const float Inset = UiTheme.Unit * 4f;     // 48, card edge to text
        private const float Gap = UiTheme.Unit * 2f;
        private const float KickerHeight = 28f;
        private const float FooterHeight = 66f;
        private const float ButtonWidth = 360f;
        private const float RowMinHeight = 72f;
        private const float RowGap = UiTheme.Unit;
        private const float RowPad = UiTheme.Unit * 1.5f;
        private const float RowTextLeft = RowPad + 42f + RowPad;
        private const float RowTagWidth = 240f;
        private const float RowBorder = 1.5f;
        private const float RowAnsweredBorder = 3f;
        private const float ExplanationIcon = 40f;
        private const float ExplanationPad = 16f;
        private const float ExplanationTextLeft = RowPad + ExplanationIcon + RowPad;
        private const float ScreenMargin = 100f;   // kept clear above (objective bar) and below
        private const int MinTextSize = 18;

        /// <summary>The tallest card the screen allows, in canvas units.</summary>
        private float MaxCardHeight()
        {
            float screen = 1080f;
            var canvasRect = card.transform.parent as RectTransform;
            if (canvasRect != null && canvasRect.rect.height > 1f) screen = canvasRect.rect.height;
            return Mathf.Max(MinCardHeight, screen - 2f * ScreenMargin);
        }

        private static float Measure(Text text, string content, float width)
        {
            TextGenerationSettings settings = text.GetGenerationSettings(new Vector2(width, 0f));
            return text.cachedTextGeneratorForLayout.GetPreferredHeight(content, settings) / text.pixelsPerUnit;
        }

        private static float PreferredHeight(Text text, float width) => Measure(text, text.text, width);

        /// <summary>Pins a rect across the card between the side insets, y units below the top.</summary>
        private static void PlaceTop(RectTransform rt, float y, float height)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.offsetMin = new Vector2(Inset, -(y + height));
            rt.offsetMax = new Vector2(-Inset, -y);
        }

        /// <summary>Sizes the card and its parts so everything stays inside the
        /// panel and nothing runs into the footer.</summary>
        private void FitLayout()
        {
            if (card == null) return;
            var cardRect = (RectTransform)card.transform;
            float maxHeight = MaxCardHeight();
            float innerW = CardWidth - 2f * Inset;
            int bodySize = UiTheme.Size(UiTheme.TextRole.Body);

            PlaceTop(headerText.rectTransform, Pad, KickerHeight);
            float y = Pad + KickerHeight + UiTheme.Unit;
            float height;

            if (questionMode)
            {
                if (hasProgress)
                {
                    PlaceTop(progressText.rectTransform, y, 30f);
                    y += 30f + UiTheme.Unit * 0.5f;
                    PlaceTop((RectTransform)progressBar.transform, y, 6f);
                    y += 6f + Gap;
                }
                else y += UiTheme.Unit;

                UiTheme.Style(bodyText, UiTheme.TextRole.H1);
                float questionH = PreferredHeight(bodyText, innerW);
                if (questionH > 2f * Measure(bodyText, "Ag", innerW) + 1f)
                {
                    bodyText.fontSize = UiTheme.Size(UiTheme.TextRole.H2);
                    questionH = PreferredHeight(bodyText, innerW);
                }
                float questionTop = y;
                y += questionH + Gap;

                int count = Mathf.Min(current.options.Length, rows.Count);
                float optionW = innerW - RowTextLeft - (RowTagWidth + 2f * RowPad);
                float explanationW = innerW - ExplanationTextLeft - RowPad;
                bool hasExplanation = !string.IsNullOrEmpty(explanationText.text);
                var rowH = new float[count];
                float explanationH;
                float total;
                int optionSize = bodySize, explanationSize = bodySize;
                while (true)
                {
                    float rowsSum = RowGap * Mathf.Max(0, count - 1);
                    for (int i = 0; i < count; i++)
                    {
                        rows[i].option.fontSize = optionSize;
                        rowH[i] = Mathf.Max(RowMinHeight, PreferredHeight(rows[i].option, optionW) + 2f * RowGap);
                        rowsSum += rowH[i];
                    }
                    explanationH = 0f;
                    if (hasExplanation)
                    {
                        explanationText.fontSize = explanationSize;
                        explanationH = Mathf.Max(RowMinHeight, PreferredHeight(explanationText, explanationW) + 2f * ExplanationPad);
                    }
                    total = y + rowsSum + Gap + (hasExplanation ? explanationH + Gap : 0f) + FooterHeight + Pad;
                    if (total <= maxHeight || (optionSize <= MinTextSize && explanationSize <= MinTextSize)) break;
                    if (explanationSize > MinTextSize) explanationSize -= 2; else optionSize -= 2;
                }
                height = Mathf.Clamp(total, MinCardHeight, maxHeight);

                var brt = bodyText.rectTransform;
                brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one;
                brt.offsetMin = new Vector2(Inset, height - (questionTop + questionH));
                brt.offsetMax = new Vector2(-Inset, -questionTop);

                float rowY = y;
                for (int i = 0; i < count; i++)
                {
                    PlaceTop((RectTransform)rows[i].go.transform, rowY, rowH[i]);
                    rowY += rowH[i] + RowGap;
                }
                if (hasExplanation) PlaceTop((RectTransform)explanationBox.transform, rowY - RowGap + Gap, explanationH);
            }
            else
            {
                UiTheme.Style(bodyText, UiTheme.TextRole.Body);
                int size = bodySize;
                bodyText.fontSize = size;
                float need = PreferredHeight(bodyText, innerW);
                float chrome = y + Gap + FooterHeight + Pad;
                while (chrome + need > maxHeight && size > MinTextSize)
                {
                    bodyText.fontSize = size -= 2;
                    need = PreferredHeight(bodyText, innerW);
                }
                height = Mathf.Clamp(chrome + need, MinCardHeight, maxHeight);

                var brt = bodyText.rectTransform;
                brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one;
                brt.offsetMin = new Vector2(Inset, Pad + FooterHeight + Gap);
                brt.offsetMax = new Vector2(-Inset, -y);
            }

            cardRect.sizeDelta = new Vector2(CardWidth, height);
            // A taller card is centred so it stays clear of the objective bar.
            float extra = height - MinCardHeight;
            cardRect.anchoredPosition = new Vector2(0f, Mathf.Max(0f, RestingOffsetY - extra * 0.5f));
        }
    }
}
