using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using Cyverse.Audio;
using Cyverse.Core;
using Cyverse.Interaction;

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

        private QuizQuestion current;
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

            headerText.text = header ?? "KNOWLEDGE CHECK";
            bodyText.text = BodyFor(q, chosen: -1);
            acceptInputAt = Time.unscaledTime + readDelay;
            feedbackText.text = ReadDelayOver ? PromptText : ReadingText;
            FitLayout();
            card.SetActive(true);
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

        private const string PromptText = "<color=#8FB8CC>Press 1, 2 or 3 to answer</color>";
        private const string ReadingText = "<color=#8FB8CC>Read the question carefully...</color>";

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

            headerText.text = header;
            bodyText.text = body;
            feedbackText.text = "<color=#8FB8CC>Press 1 or Enter to continue</color>";
            FitLayout();
            onMessageDone = done;
            card.SetActive(true);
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
            card.SetActive(false);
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

            ScoreSystem.QuizTotal++;
            if (correct)
            {
                ScoreSystem.QuizCorrect++;
                ScoreSystem.Streak++;
                if (ScoreSystem.Streak > ScoreSystem.BestStreak) ScoreSystem.BestStreak = ScoreSystem.Streak;

                float mult = ScoreSystem.ComboMultiplier;
                int awarded = Mathf.RoundToInt(correctPoints * mult);
                ScoreSystem.Add(awarded);

                string comboTag = mult > 1f ? $"  <color=#E5A823><b>COMBO x{mult:0.#}!</b></color>" : "";
                string why = string.IsNullOrEmpty(current.explanation) ? "" : $"  <color=#CFE8D8>{current.explanation}</color>";
                feedbackText.text = $"<color=#4CE087><b>Correct!</b>  +{awarded} points</color>{comboTag}{why}";

                if (Sfx.Instance != null) Sfx.Instance.PlayStreak(ScoreSystem.Streak);
                if (mult > 1f && UI.HudUI.Instance != null)
                    UI.HudUI.Instance.ShowToast($"COMBO x{mult:0.#}!", new Color(0.90f, 0.66f, 0.14f));
            }
            else
            {
                ScoreSystem.Streak = 0;
                ScoreSystem.Add(wrongPoints);
                // Say what was picked and what the answer is, then why, so a
                // wrong answer is understood and not just marked.
                string picked = choice >= 0 && choice < current.options.Length ? current.options[choice] : "";
                string answer = current.options[current.correctIndex];
                string pickedLine = picked.Length > 0 ? $"You chose: {picked}\n" : "";
                feedbackText.text =
                    $"<color=#FFB347><b>Not quite.</b>  +{wrongPoints} points</color>\n" +
                    $"<color=#FFB347>{pickedLine}</color><color=#4CE087>Answer: {answer}</color>\n" +
                    $"<color=#CFE8D8>Why: {current.explanation}</color>";
                if (Sfx.Instance != null) Sfx.Instance.PlayDeny();
            }

            bodyText.text = BodyFor(current, choice);
            lastAnswerCorrect = correct;
            if (AutoAdvance)
            {
                FitLayout();
                StartCoroutine(CloseAfterFeedback());
                return;
            }
            // Under the explanation, so the eye reads the why before the key.
            feedbackText.text += "\n<size=20><color=#8FB8CC>Press Enter or Space to continue</color></size>";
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
            card.SetActive(false);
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

        private string BodyFor(QuizQuestion q, int chosen)
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine(q.question);
            sb.AppendLine();
            for (int i = 0; i < q.options.Length; i++)
            {
                string marker = "   ";
                if (chosen >= 0)
                {
                    if (i == q.correctIndex) marker = "<color=#4CE087>> </color>";
                    else if (i == chosen) marker = "<color=#FFB347>> </color>";
                }
                sb.AppendLine($"{marker}<color=#5BC8FF><b>[{i + 1}]</b></color>  {q.options[i]}");
                sb.AppendLine();
            }
            return sb.ToString();
        }

        private void Build()
        {
            var canvas = UI.HudUI.Instance != null ? UI.HudUI.Instance.Canvas.transform : null;
            card = new GameObject("QuizCard", typeof(RectTransform), typeof(Image));
            card.transform.SetParent(canvas, false);
            var rt = card.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(0, RestingOffsetY);
            rt.sizeDelta = new Vector2(CardWidth, MinCardHeight);
            UI.HudUI.StylePanel(card, new Color(0.02f, 0.04f, 0.07f, 0.95f), UI.HudUI.Accent);

            var header = MakeText(card.transform, "Header", 32, TextAnchor.UpperCenter);
            headerText = header;
            header.fontStyle = FontStyle.Bold;
            header.color = UI.HudUI.Accent;
            header.text = "KNOWLEDGE CHECK";
            var hrt = header.rectTransform;
            hrt.anchorMin = new Vector2(0, 1); hrt.anchorMax = new Vector2(1, 1); hrt.pivot = new Vector2(0.5f, 1);
            hrt.sizeDelta = new Vector2(0, 50); hrt.anchoredPosition = new Vector2(0, -22);

            bodyText = MakeText(card.transform, "Body", BodyFontSize, TextAnchor.UpperLeft);
            var brt = bodyText.rectTransform;
            brt.anchorMin = new Vector2(0, 0); brt.anchorMax = new Vector2(1, 1);
            brt.offsetMin = new Vector2(BodyInset, FeedbackBottom + FeedbackMinHeight + 4f);
            brt.offsetMax = new Vector2(-BodyInset, -HeaderSpace);

            feedbackText = MakeText(card.transform, "Feedback", FeedbackFontSize, TextAnchor.MiddleCenter);
            var frt = feedbackText.rectTransform;
            frt.anchorMin = new Vector2(0, 0); frt.anchorMax = new Vector2(1, 0); frt.pivot = new Vector2(0.5f, 0);
            frt.sizeDelta = new Vector2(-2f * FeedbackInset, FeedbackMinHeight);
            frt.anchoredPosition = new Vector2(0, FeedbackBottom);

            card.SetActive(false);
        }

        // ---- Layout ------------------------------------------------------------
        // The card used to be a fixed 920 x 520 box with text set to overflow,
        // so a long exam review (several missed questions, each with its
        // explanation) or a long wrong-answer explanation ran out of the panel
        // and over the "Press Enter" prompt. FitLayout sizes the feedback strip
        // to its text, stacks the body above it, grows the card to fit (up to
        // what the screen allows below the objective bar), and only then steps
        // the body text down a few sizes.

        private const float CardWidth = 920f;
        private const float MinCardHeight = 520f;
        private const float RestingOffsetY = 40f;
        private const float HeaderSpace = 84f;     // header band above the body
        private const float BodyInset = 50f;
        private const float FeedbackInset = 30f;
        private const float FeedbackBottom = 8f;
        private const float FeedbackMinHeight = 96f;
        private const float ScreenMargin = 100f;   // kept clear above (objective bar) and below
        private const int BodyFontSize = 26;
        private const int MinBodyFontSize = 18;
        private const int FeedbackFontSize = 24;
        private const int MinFeedbackFontSize = 18;

        /// <summary>The tallest card the screen allows, in canvas units.</summary>
        private float MaxCardHeight()
        {
            float screen = 1080f;
            var canvasRect = card.transform.parent as RectTransform;
            if (canvasRect != null && canvasRect.rect.height > 1f) screen = canvasRect.rect.height;
            return Mathf.Max(MinCardHeight, screen - 2f * ScreenMargin);
        }

        private static float PreferredHeight(Text text, float width)
        {
            TextGenerationSettings settings = text.GetGenerationSettings(new Vector2(width, 0f));
            return text.cachedTextGeneratorForLayout.GetPreferredHeight(text.text, settings) / text.pixelsPerUnit;
        }

        /// <summary>Sizes the card and its text blocks so everything stays
        /// inside the panel and the body never runs into the prompt.</summary>
        private void FitLayout()
        {
            if (card == null) return;
            var cardRect = (RectTransform)card.transform;
            float maxHeight = MaxCardHeight();
            float feedbackWidth = CardWidth - 2f * FeedbackInset;
            float bodyWidth = CardWidth - 2f * BodyInset;

            // Feedback strip: as tall as its text, at most a third of the card.
            int feedbackSize = FeedbackFontSize;
            feedbackText.fontSize = feedbackSize;
            float feedbackNeed = PreferredHeight(feedbackText, feedbackWidth);
            while (feedbackNeed + 12f > maxHeight / 3f && feedbackSize > MinFeedbackFontSize)
            {
                feedbackText.fontSize = feedbackSize -= 2;
                feedbackNeed = PreferredHeight(feedbackText, feedbackWidth);
            }
            float feedbackHeight = Mathf.Max(FeedbackMinHeight, feedbackNeed + 12f);
            feedbackText.rectTransform.sizeDelta = new Vector2(-2f * FeedbackInset, feedbackHeight);

            float bodyBottom = FeedbackBottom + feedbackHeight + 4f;
            bodyText.rectTransform.offsetMin = new Vector2(BodyInset, bodyBottom);
            bodyText.rectTransform.offsetMax = new Vector2(-BodyInset, -HeaderSpace);

            // Body: grow the card first, then shrink the text if it still won't fit.
            int bodySize = BodyFontSize;
            bodyText.fontSize = bodySize;
            float bodyNeed = PreferredHeight(bodyText, bodyWidth);
            while (HeaderSpace + bodyNeed + bodyBottom > maxHeight && bodySize > MinBodyFontSize)
            {
                bodyText.fontSize = bodySize -= 2;
                bodyNeed = PreferredHeight(bodyText, bodyWidth);
            }

            float height = Mathf.Clamp(HeaderSpace + bodyNeed + bodyBottom, MinCardHeight, maxHeight);
            cardRect.sizeDelta = new Vector2(CardWidth, height);
            // A taller card is centred so it stays clear of the objective bar.
            float extra = height - MinCardHeight;
            cardRect.anchoredPosition = new Vector2(0f, Mathf.Max(0f, RestingOffsetY - extra * 0.5f));
        }

        private static Text MakeText(Transform parent, string name, int size, TextAnchor anchor)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<Text>();
            t.font = UI.HudUI.UIFont;
            t.fontSize = size;
            t.alignment = anchor;
            t.color = Color.white;
            t.supportRichText = true;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }
    }
}
