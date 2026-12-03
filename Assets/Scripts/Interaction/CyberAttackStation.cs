using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Cyverse.Audio;
using Cyverse.Core;
using Cyverse.Level;
using Cyverse.Player;
using Cyverse.UI;

namespace Cyverse.Interaction
{
    /// <summary>
    /// One station in the controlled Level 4 red-team simulation. The station
    /// presents conceptual, fictional choices only; it never executes a
    /// command, contacts a host, or accepts real credentials. The manager owns
    /// progression and scoring while this component owns the world target and
    /// WebGL-safe choice UI.
    /// </summary>
    public sealed class CyberAttackStation : MonoBehaviour, IInteractable, IGameplayActionTarget
    {
        public int StationIndex { get; private set; }
        public Level4CyberAttackContent.StationKind Kind { get; private set; }

        private Level4CyberAttackManager manager;
        private GameObject panel;
        private RectTransform card;
        private RectTransform feedbackBox;
        private Text titleText, objectiveText, situationText, feedbackText, meterText, controlsText;
        private Text progressText;
        private Image currentSegment;
        private Button continueButton;
        private Button[] optionButtons;
        private Text[] optionLabels, optionTags;
        private int wrongOption = -1;
        private static readonly string[] BorderNames = { "Border_T", "Border_B", "Border_L", "Border_R" };
        private bool open;
        // The lesson card: the same panel with the choices swapped for what
        // the player did and which defense stops it. Shown after a correct
        // pick made by a person (automated routes skip straight on), and when
        // a finished machine is reopened for review.
        private bool lessonOpen;
        private bool fromPlayer;
        // The arcade round a person plays after a correct pick, if this
        // machine has one. The choice panel hides while it runs and comes
        // back as the lesson card when it ends.
        private ArcadeRound round;
        private int roundEndedFrame = -1;
        // The lesson card was opened on a finished machine (review). From
        // there a person can play the machine's round again for practice.
        private bool reviewing;
        private bool replaying;

        /// <summary>The review card is up and this machine has a round to
        /// play again.</summary>
        public bool CanPlayAgain => open && lessonOpen && reviewing && round == null && HasRound;

        private bool HasRound => ArcadeRoundsEnabled &&
            (Kind == Level4CyberAttackContent.StationKind.SpotThePhish ||
             Kind == Level4CyberAttackContent.StationKind.NetworkAttack ||
             Kind == Level4CyberAttackContent.StationKind.BypassMfa ||
             Kind == Level4CyberAttackContent.StationKind.EscalatePrivileges);

        /// <summary>An arcade round is on screen for this machine.</summary>
        public bool RoundPlaying => round != null;

        /// <summary>The lesson card is on screen.</summary>
        public bool LessonOpen => open && lessonOpen;
        private bool screenLive;
        private int openedFrame = -1;
        private ModalSession.Lease modal;

        public bool CanInteract => manager != null &&
            !GameState.AnyMenuOpen && !manager.IsLevelComplete;

        public string Prompt
        {
            get
            {
                if (manager == null) return "Cyber Attack Simulation";
                return manager.StationPrompt(this);
            }
        }

        public void Configure(Level4CyberAttackManager owner, int index,
            Level4CyberAttackContent.StationKind kind)
        {
            manager = owner;
            StationIndex = index;
            Kind = kind;
            RefreshWorldLabel();
        }

        public void Interact(GameObject interactor)
        {
            if (manager == null) return;
            if (!manager.CanAttempt(this))
            {
                if (manager.IsStationComplete(this)) OpenLesson(review: true);
                else manager.ExplainUnavailable(this);
                return;
            }
            OpenPanel();
        }

        private void OpenPanel()
        {
            if (open || manager == null) return;
            if (panel == null) BuildPanel();
            if (panel == null) return;

            Level4CyberAttackContent.StationScenario scenario = manager.ScenarioFor(this);
            if (scenario == null) return;
            if (!ModalSession.TryOpen(this, ModalSession.Channel.Quiz,
                out modal, releaseCursor: true)) return;

            open = true;
            lessonOpen = false;
            reviewing = false;
            SetLessonLayout(false);
            openedFrame = Time.frameCount;
            panel.SetActive(true);
            // The in-panel telemetry below is easier to read while choosing;
            // avoid layering the persistent scorecard over the same modal.
            Level4ExfiltrationMeter.Instance?.SetVisible(false);
            titleText.text = scenario.title;
            progressText.text = $"Question {StationIndex + 1} of {manager.StationCount}";
            objectiveText.text = scenario.objective;
            situationText.text = scenario.situation;
            for (int i = 0; i < optionButtons.Length; i++)
            {
                bool available = scenario.options != null && i < scenario.options.Length;
                optionButtons[i].gameObject.SetActive(available);
                if (available) optionLabels[i].text = scenario.options[i];
            }
            SetWrongOption(-1);
            feedbackText.text = scenario.hint;
            feedbackText.color = UiTheme.Info;
            RefreshMeter();
            UiMotion.PanelIn(panel, card, 0.985f);
            UiMotion.Stagger(optionButtons, 0.1f, UiMotion.Rise * 0.5f);
        }

        private void Update()
        {
            if (!screenLive && manager != null && manager.ScenarioStarted) RefreshWorldLabel();
            if (!open || Time.frameCount == openedFrame) return;
            // The round reads its own keys; the key that ended it must not
            // also dismiss the lesson card it hands back to.
            if (round != null || Time.frameCount == roundEndedFrame) return;
            if (lessonOpen)
            {
                bool go = Input.GetKeyDown(KeyCode.Return) ||
                    Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.Space);
                // On a finished machine, Enter/Space plays the round again.
                if (GameInput.CancelDown) Close();
                else if (go) ContinueLesson();
                return;
            }
            if (GameInput.CancelDown)
                GameplayActions.TryApply(this, GameplayAction.Cancel());
            else if (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Keypad1))
                PlayerChoose(0);
            else if (Input.GetKeyDown(KeyCode.Alpha2) || Input.GetKeyDown(KeyCode.Keypad2))
                PlayerChoose(1);
            else if (Input.GetKeyDown(KeyCode.Alpha3) || Input.GetKeyDown(KeyCode.Keypad3))
                PlayerChoose(2);
        }

        /// <summary>A choice made by a person (key or click), as opposed to an
        /// automated route: a correct one stays up as the lesson card.</summary>
        private void PlayerChoose(int index)
        {
            fromPlayer = true;
            try { GameplayActions.TryApply(this, GameplayAction.Choose(index)); }
            finally { fromPlayer = false; }
        }

        public bool TryApply(GameplayAction action, GameObject actor)
        {
            if (!open || round != null) return false;
            if (action.Kind == GameplayActionKind.Cancel)
            {
                Close();
                return true;
            }
            if (lessonOpen)
            {
                // Any further input on the lesson card just moves on.
                Close();
                return true;
            }
            if (action.Kind != GameplayActionKind.Choose || optionButtons == null ||
                action.Index < 0 || action.Index >= optionButtons.Length ||
                !optionButtons[action.Index].gameObject.activeSelf)
                return false;

            Choose(action.Index);
            return true;
        }

        private void Choose(int optionIndex)
        {
            if (!open || manager == null) return;
            bool resolved = manager.TryResolve(this, optionIndex);
            if (resolved)
            {
                // Automated routes skip both the round and the lesson card.
                if (!fromPlayer) Close();
                else if (!StartRound()) ShowLesson(review: false);
                return;
            }

            feedbackText.text = manager.LastFeedback;
            feedbackText.color = UiTheme.Wrong;
            SetWrongOption(optionIndex);
            RefreshMeter();
        }

        private void SetWrongOption(int index)
        {
            if (wrongOption >= 0) StyleOption(wrongOption, false);
            wrongOption = index;
            if (wrongOption >= 0) StyleOption(wrongOption, true);
        }

        private void StyleOption(int index, bool wrong)
        {
            Button row = optionButtons[index];
            row.image.color = wrong ? Color.Lerp(UiTheme.Raised, UiTheme.Wrong, 0.12f) : UiTheme.Raised;
            foreach (string name in BorderNames)
                row.transform.Find(name).GetComponent<Image>().color = wrong ? UiTheme.Wrong : UiTheme.KeyBorder;
            optionLabels[index].rectTransform.offsetMax = new Vector2(wrong ? -174f : -20f, 0f);
            optionTags[index].gameObject.SetActive(wrong);
        }

        private void ContinueLesson()
        {
            if (!lessonOpen || Time.frameCount == roundEndedFrame) return;
            if (CanPlayAgain) PlayAgain();
            else Close();
        }

        /// <summary>Plays a finished machine's round again from its review
        /// card. Practice only: no tickets or points, and progress is unchanged.</summary>
        public bool PlayAgain()
        {
            if (!CanPlayAgain) return false;
            replaying = true;
            if (Sfx.Instance != null) Sfx.Instance.PlayClick();
            if (StartRound(practice: true)) return true;
            replaying = false;
            return false;
        }

        /// <summary>Launches this machine's arcade round, if it has one.</summary>
        private bool StartRound(bool practice = false)
        {
            if (!ArcadeRoundsEnabled) return false;
            ArcadeRound launched;
            switch (Kind)
            {
                case Level4CyberAttackContent.StationKind.SpotThePhish:
                    if (panel != null) panel.SetActive(false);
                    launched = ArcadeRound.Launch<SpotPhishRound>(OnRoundDone, practice);
                    break;
                case Level4CyberAttackContent.StationKind.NetworkAttack:
                    if (panel != null) panel.SetActive(false);
                    launched = ArcadeRound.Launch<NetworkAttackRound>(OnRoundDone, practice);
                    break;
                case Level4CyberAttackContent.StationKind.BypassMfa:
                    if (panel != null) panel.SetActive(false);
                    launched = ArcadeRound.Launch<MailRunRound>(OnRoundDone, practice);
                    break;
                case Level4CyberAttackContent.StationKind.EscalatePrivileges:
                    if (panel != null) panel.SetActive(false);
                    launched = ArcadeRound.Launch<ClawDropRound>(OnRoundDone, practice);
                    break;
                default:
                    return false;
            }
            // Launch hands straight back when there is nothing to draw on.
            if (launched != null) round = launched;
            return true;
        }

        /// <summary>Off switch for the arcade rounds (tests that only check
        /// the lesson flow can turn them off).</summary>
        public static bool ArcadeRoundsEnabled = true;

        private void OnRoundDone(ArcadeRound finished)
        {
            round = null;
            roundEndedFrame = Time.frameCount;
            bool wasReplay = replaying;
            replaying = false;
            if (!open || panel == null) return;
            panel.SetActive(true);
            ShowLesson(review: wasReplay);
            if (!wasReplay && finished != null && !finished.Skipped && finished.Tickets > 0)
                feedbackText.text += $"\n\n<color=#{ColorUtility.ToHtmlStringRGB(UiTheme.Action)}><b>+{finished.Tickets} PRIZE TICKETS</b></color>";
            UiMotion.PanelIn(panel, card, 0.985f);
        }

        /// <summary>Reopens a finished machine on its lesson card.</summary>
        private void OpenLesson(bool review)
        {
            if (open || manager == null) return;
            if (panel == null) BuildPanel();
            if (panel == null || manager.ScenarioFor(this) == null) return;
            if (!ModalSession.TryOpen(this, ModalSession.Channel.Quiz,
                out modal, releaseCursor: true)) return;

            open = true;
            openedFrame = Time.frameCount;
            panel.SetActive(true);
            Level4ExfiltrationMeter.Instance?.SetVisible(false);
            ShowLesson(review);
            UiMotion.PanelIn(panel, card, 0.985f);
        }

        private void ShowLesson(bool review)
        {
            Level4CyberAttackContent.StationScenario scenario = manager.ScenarioFor(this);
            if (scenario == null) { Close(); return; }

            lessonOpen = true;
            reviewing = review;
            SetLessonLayout(true);
            titleText.text = scenario.title;
            progressText.text = review ? "Review" : "Stage complete";
            objectiveText.text = scenario.objective;
            situationText.text = scenario.situation;
            string move = scenario.options != null && scenario.correctOption >= 0 &&
                scenario.correctOption < scenario.options.Length
                ? scenario.options[scenario.correctOption] : string.Empty;
            feedbackText.color = UiTheme.Text;
            feedbackText.text =
                UiTheme.OutcomeText("<b>Correct answer</b>", true) + "\n" + move + "\n\n" +
                UiTheme.OutcomeText(scenario.successMessage, true) + "\n\n" +
                $"<color=#{ColorUtility.ToHtmlStringRGB(UiTheme.Info)}><b>The defense that stops it</b></color>\n" + scenario.lesson;
            string realCase = Level4CyberAttackContent.RealWorldCase(scenario.kind);
            if (!string.IsNullOrEmpty(realCase))
                feedbackText.text += $"\n\n<color=#{ColorUtility.ToHtmlStringRGB(UiTheme.Info)}><b>It really happened</b></color>\n" + realCase;
            RefreshMeter();
        }

        /// <summary>Swaps the panel between the choices and the lesson card:
        /// the lesson text takes over the space the three options use.</summary>
        private void SetLessonLayout(bool lesson)
        {
            if (optionButtons != null)
                foreach (Button button in optionButtons)
                    if (button != null && lesson) button.gameObject.SetActive(false);
            if (feedbackText != null)
            {
                if (lesson)
                {
                    SetRect(feedbackBox, Vector2.zero, Vector2.one,
                        new Vector2(36f, 108f), new Vector2(-36f, -342f));
                    feedbackText.alignment = TextAnchor.UpperLeft;
                    // The real-world case makes the card longer: shrink a
                    // little (never under the 18-unit readability floor)
                    // rather than run off the panel.
                    feedbackText.resizeTextForBestFit = true;
                    feedbackText.resizeTextMinSize = 18;
                    feedbackText.resizeTextMaxSize = Mathf.Max(18, feedbackText.fontSize);
                }
                else
                {
                    SetRect(feedbackBox, Vector2.zero, new Vector2(1f, 0f),
                        new Vector2(36f, 108f), new Vector2(-36f, 238f));
                    feedbackText.alignment = TextAnchor.MiddleLeft;
                    feedbackText.resizeTextForBestFit = false;
                }
            }
            controlsText.text = lesson ? "Synthetic data only" : "Click a choice or press 1–3 · Synthetic data only";
            currentSegment.color = lesson ? UiTheme.Correct : UiTheme.Action;
            continueButton.gameObject.SetActive(lesson);
            continueButton.transform.Find("Label").GetComponent<Text>().text =
                reviewing && HasRound ? "Play again" : "Continue";
        }

        public void CloseForManager()
        {
            if (open) Close();
        }

        private void Close()
        {
            if (!open) return;
            if (round != null) { round.Abort(); round = null; }
            open = false;
            lessonOpen = false;
            reviewing = false;
            replaying = false;
            if (panel != null) panel.SetActive(false);
            Level4ExfiltrationMeter.Instance?.SetVisible(true);
            modal?.Close();
            modal = null;
        }

        private void RefreshMeter()
        {
            if (meterText == null || manager == null) return;
            meterText.text = manager.MeterSummary;
        }

        private void RefreshWorldLabel()
        {
            // The machines are switched off until the briefing ends, which is
            // what gates the game floor now that the room has no locked door.
            screenLive = manager != null && manager.ScenarioStarted;
            TMP_Text[] labels = GetComponentsInChildren<TMP_Text>(true);
            foreach (TMP_Text label in labels)
            {
                if (label.gameObject.name == "StationScreenLabel")
                    label.text = screenLive
                        ? Level4CyberAttackContent.ShortLabel(Kind)
                        : Level4CyberAttackContent.OutOfOrderLabel;
            }
        }

        private void BuildPanel()
        {
            if (HudUI.Instance == null) return;
            ModalSession.EnsureEventSystem();

            panel = new GameObject("CyberAttackChoicePanel", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(HudUI.Instance.Canvas.transform, false);
            SetRect((RectTransform)panel.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            Color dim = UiTheme.Ground;
            dim.a = UiTheme.DimAlpha;
            panel.GetComponent<Image>().color = dim;

            card = (RectTransform)UiKit.Panel(panel.transform, "Card", 1f).transform;
            card.anchorMin = card.anchorMax = new Vector2(0.5f, 0.5f);
            card.sizeDelta = new Vector2(1200f, 850f);

            MakeTopLabel("Header", "KNOWLEDGE CHECK · CONTROLLED SIMULATION",
                UiTheme.TextRole.Label, UiTheme.Info, 24f, 54f, 220f);
            progressText = MakeTopLabel("Progress", "", UiTheme.TextRole.Small, UiTheme.TextSecondary, 57f, 87f);
            RectTransform progress = UiKit.Segments(card, StationIndex, StationIndex, manager.StationCount);
            currentSegment = progress.GetChild(StationIndex).GetComponent<Image>();
            SetRect(progress, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(250f, -80f), new Vector2(472f, -72f));

            Button close = UiKit.MakeButton(card, "Close", "Tab", false);
            SetRect((RectTransform)close.transform, Vector2.one, Vector2.one,
                new Vector2(-252f, -87f), new Vector2(-36f, -23f));
            close.onClick.AddListener(() => GameplayActions.TryApply(this, GameplayAction.Cancel()));

            titleText = MakeTopLabel("Title", "", UiTheme.TextRole.H2, UiTheme.Text, 108f, 158f);
            objectiveText = MakeTopLabel("Objective", "", UiTheme.TextRole.Small, UiTheme.TextSecondary, 160f, 198f);
            situationText = MakeTopLabel("Situation", "", UiTheme.TextRole.Body, UiTheme.Text, 202f, 330f);

            optionButtons = new Button[3];
            optionLabels = new Text[optionButtons.Length];
            optionTags = new Text[optionButtons.Length];
            for (int i = 0; i < optionButtons.Length; i++)
            {
                Button choice = UiKit.MakeButton(card, "Answer", null, false);
                choice.name = "Option_" + i;
                choice.GetComponent<Image>().color = UiTheme.Raised;
                UiMotion.AddPress(choice, row: true);
                optionButtons[i] = choice;
                float top = -342f - i * 84f;
                SetRect((RectTransform)choice.transform, new Vector2(0f, 1f), Vector2.one,
                    new Vector2(36f, top - 72f), new Vector2(-36f, top));

                RectTransform cap = UiKit.Keycap(choice.transform, (i + 1).ToString());
                cap.anchorMin = cap.anchorMax = new Vector2(0f, 0.5f);
                cap.pivot = new Vector2(0f, 0.5f);
                cap.anchoredPosition = new Vector2(12f, 0f);

                Text label = choice.transform.Find("Label").GetComponent<Text>();
                UiTheme.Style(label, UiTheme.TextRole.Body);
                SetRect(label.rectTransform, Vector2.zero, Vector2.one, new Vector2(72f, 0f), new Vector2(-20f, 0f));
                optionLabels[i] = label;

                Text tag = UiKit.Label(choice.transform, "Tag", "Your answer", UiTheme.TextRole.Small, TextAnchor.MiddleRight);
                tag.color = UiTheme.Wrong;
                tag.raycastTarget = false;
                SetRect(tag.rectTransform, new Vector2(1f, 0f), Vector2.one,
                    new Vector2(-162f, 0f), new Vector2(-18f, 0f));
                tag.gameObject.SetActive(false);
                optionTags[i] = tag;
                int captured = i;
                choice.onClick.AddListener(() => PlayerChoose(captured));
            }

            Image info = UiKit.Panel(card, "Explanation", 1f);
            info.color = UiTheme.Raised;
            feedbackBox = (RectTransform)info.transform;
            Text icon = UiKit.Label(feedbackBox, "InfoIcon", "i", UiTheme.TextRole.BodyStrong, TextAnchor.MiddleCenter);
            icon.color = UiTheme.Info;
            SetRect(icon.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(14f, -56f), new Vector2(56f, -14f));
            feedbackText = UiKit.Label(feedbackBox, "Feedback", "", UiTheme.TextRole.Small, TextAnchor.UpperLeft);
            SetRect(feedbackText.rectTransform, Vector2.zero, Vector2.one,
                new Vector2(68f, 16f), new Vector2(-24f, -16f));

            meterText = UiKit.Label(card, "Meter", "", UiTheme.TextRole.Small, TextAnchor.MiddleLeft);
            meterText.color = UiTheme.TextSecondary;
            SetRect(meterText.rectTransform, Vector2.zero, new Vector2(1f, 0f),
                new Vector2(36f, 57f), new Vector2(-330f, 96f));

            controlsText = UiKit.Label(card, "Controls", "", UiTheme.TextRole.Label, TextAnchor.MiddleLeft);
            SetRect(controlsText.rectTransform, Vector2.zero, new Vector2(1f, 0f),
                new Vector2(36f, 23f), new Vector2(-330f, 56f));

            continueButton = UiKit.MakeButton(card, "Continue", "Enter", true);
            SetRect((RectTransform)continueButton.transform, new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-322f, 26f), new Vector2(-36f, 92f));
            continueButton.onClick.AddListener(ContinueLesson);
            panel.SetActive(false);
        }

        private Text MakeTopLabel(string name, string value, UiTheme.TextRole role, Color color,
            float top, float bottom, float right = 36f)
        {
            Text label = UiKit.Label(card, name, value, role, TextAnchor.UpperLeft);
            label.color = color;
            SetRect(label.rectTransform, new Vector2(0f, 1f), Vector2.one,
                new Vector2(36f, -bottom), new Vector2(-right, -top));
            return label;
        }

        private static void SetRect(RectTransform rt, Vector2 anchorMin, Vector2 anchorMax,
            Vector2 offsetMin, Vector2 offsetMax)
        {
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
        }

        private void OnDestroy()
        {
            if (round != null) round.Abort();
            modal?.Close();
        }

        public static CyberAttackStation Build(Vector3 position, float yaw,
            Level4CyberAttackContent.StationKind kind, int index, Color accent)
        {
            GameObject root = new GameObject("CyberAttackStation_" + (index + 1));
            root.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));

            // Each attack step is a game-room machine; its screen carries the
            // station label (see Level4GameRoom).
            Level4GameRoom.Screen screen = Level4GameRoom.BuildMachine(root.transform, kind, accent);

            BuildKit.MakeSign(root.transform, position + new Vector3(0f, 3.38f, 0f),
                $"0{index + 1}  {Level4CyberAttackContent.DisplayName(kind).ToUpperInvariant()}", accent, 0.030f);
            TextMeshPro label = BuildScreenLabel(root.transform, screen.center, screen.pitch, screen.size,
                Level4CyberAttackContent.OutOfOrderLabel, new Color(1f, 0.90f, 0.84f));
            label.gameObject.name = "StationScreenLabel";

            GameObject glow = new GameObject("StationLight");
            glow.transform.SetParent(root.transform, false);
            glow.transform.localPosition = new Vector3(0f, 2.0f, -1.0f);
            Light light = glow.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = accent;
            light.range = 6.5f;
            light.intensity = 1.15f;
            light.shadows = LightShadows.None;
            light.renderMode = LightRenderMode.ForceVertex;

            BuildKit.AddAimCollider(root, height: 3.2f, width: 3.6f);
            CyberAttackStation station = root.AddComponent<CyberAttackStation>();
            station.StationIndex = index;
            station.Kind = kind;
            return station;
        }

        private static TextMeshPro BuildScreenLabel(Transform parent, Vector3 localPosition,
            float pitch, Vector2 screenSize, string text, Color color)
        {
            GameObject go = new GameObject("StationScreenLabel", typeof(TextMeshPro));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
            TextMeshPro tmp = go.GetComponent<TextMeshPro>();
            tmp.text = text;
            tmp.font = TMP_Settings.defaultFontAsset;
            // Machine screens differ in shape, so fit the words to the glass.
            tmp.rectTransform.sizeDelta = new Vector2(screenSize.x * 0.9f, screenSize.y * 0.85f);
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = 0.25f;
            tmp.fontSizeMax = 1.1f;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = color;
            tmp.enableWordWrapping = false;
            tmp.overflowMode = TextOverflowModes.Ellipsis;
            WorldTextLayoutIntent.Configure(go, WorldTextLayoutIntent.Mode.Mounted);
            return tmp;
        }
    }
}
