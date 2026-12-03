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
        private TMP_Text titleText;
        private TMP_Text objectiveText;
        private TMP_Text situationText;
        private TMP_Text feedbackText;
        private TMP_Text meterText;
        private TMP_Text controlsText;
        private Button[] optionButtons;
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

        private static Color Accent => Palette.Accent("Level4");
        private static readonly Color SafeGreen = new Color(0.30f, 1f, 0.55f);
        private static readonly Color Gold = new Color(0.90f, 0.66f, 0.14f);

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
            titleText.text = scenario.title + "  //  CONTROLLED SIMULATION";
            objectiveText.text = scenario.objective;
            situationText.text = scenario.situation;
            for (int i = 0; i < optionButtons.Length; i++)
            {
                bool available = scenario.options != null && i < scenario.options.Length;
                optionButtons[i].gameObject.SetActive(available);
                if (available)
                {
                    TMP_Text label = optionButtons[i].GetComponentInChildren<TMP_Text>();
                    if (label != null) label.text = $"[{i + 1}]  {scenario.options[i]}";
                }
            }
            feedbackText.text = scenario.hint;
            feedbackText.color = new Color(0.72f, 0.86f, 0.92f);
            RefreshMeter();
            UiMotion.PanelIn(panel, null, 0.985f);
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
                if (go && CanPlayAgain) PlayAgain();
                else if (GameInput.CancelDown || go) Close();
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
            feedbackText.color = new Color(1f, 0.48f, 0.34f);
            RefreshMeter();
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
                feedbackText.text += $"\n\n<color=#FFC838><b>+{finished.Tickets} PRIZE TICKETS</b></color>";
            UiMotion.PanelIn(panel, null, 0.985f);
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
            UiMotion.PanelIn(panel, null, 0.985f);
        }

        private void ShowLesson(bool review)
        {
            Level4CyberAttackContent.StationScenario scenario = manager.ScenarioFor(this);
            if (scenario == null) { Close(); return; }

            lessonOpen = true;
            reviewing = review;
            SetLessonLayout(true);
            titleText.text = scenario.title + (review ? "  //  REVIEW" : "  //  STAGE COMPLETE");
            objectiveText.text = scenario.objective;
            situationText.text = scenario.situation;
            string move = scenario.options != null && scenario.correctOption >= 0 &&
                scenario.correctOption < scenario.options.Length
                ? scenario.options[scenario.correctOption] : string.Empty;
            feedbackText.color = Color.white;
            feedbackText.text =
                "<color=#4CE087><b>WHAT WORKED</b></color>\n" + move + "\n\n" +
                "<color=#4CE087>" + scenario.successMessage + "</color>\n\n" +
                "<color=#E5A823><b>THE DEFENSE THAT STOPS IT</b></color>\n" + scenario.lesson;
            string realCase = Level4CyberAttackContent.RealWorldCase(scenario.kind);
            if (!string.IsNullOrEmpty(realCase))
                feedbackText.text += "\n\n<color=#5BC8FF><b>IT REALLY HAPPENED</b></color>\n" + realCase;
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
                    SetRect(feedbackText.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 1f),
                        new Vector2(42f, 95f), new Vector2(-42f, -254f));
                    feedbackText.alignment = TextAlignmentOptions.TopLeft;
                    // The real-world case makes the card longer: shrink to fit
                    // rather than run off the panel.
                    feedbackText.enableAutoSizing = true;
                    feedbackText.fontSizeMax = 19f;
                    feedbackText.fontSizeMin = 14f;
                }
                else
                {
                    SetRect(feedbackText.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f),
                        new Vector2(42f, 95f), new Vector2(-42f, 145f));
                    feedbackText.alignment = TextAlignmentOptions.MidlineLeft;
                    feedbackText.enableAutoSizing = false;
                    feedbackText.fontSize = 19f;
                }
            }
            if (controlsText != null)
                controlsText.text = lesson
                    ? (reviewing && HasRound
                        ? "ENTER / SPACE PLAY AGAIN (PRACTICE)     ·     " + GameInput.CancelLabel + " CLOSE     ·     SYNTHETIC DATA ONLY"
                        : "PRESS ENTER OR SPACE TO CONTINUE     ·     SYNTHETIC DATA ONLY")
                    : "CLICK A CHOICE OR PRESS 1 / 2 / 3     ·     TAB CLOSE     ·     SYNTHETIC DATA ONLY";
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
            RectTransform panelRect = panel.GetComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(0.10f, 0.08f);
            panelRect.anchorMax = new Vector2(0.90f, 0.92f);
            panelRect.offsetMin = Vector2.zero;
            panelRect.offsetMax = Vector2.zero;
            HudUI.StylePanel(panel, new Color(0.025f, 0.018f, 0.035f, 0.985f), Accent);

            titleText = MakeText("Title", 26f, TextAlignmentOptions.TopLeft);
            SetRect(titleText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(36f, -82f), new Vector2(-130f, -28f));
            titleText.color = Accent;
            titleText.fontStyle = FontStyles.Bold;
            titleText.enableAutoSizing = true;
            titleText.fontSizeMin = 18f;
            titleText.fontSizeMax = 26f;
            titleText.enableWordWrapping = false;

            Button close = MakeButton("Close", "TAB", new Color(0.12f, 0.10f, 0.15f, 1f));
            SetRect(close.GetComponent<RectTransform>(), new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-124f, -68f), new Vector2(-32f, -27f));
            TMP_Text closeLabel = close.GetComponentInChildren<TMP_Text>();
            closeLabel.alignment = TextAlignmentOptions.Center;
            closeLabel.fontSize = 15f;
            closeLabel.enableWordWrapping = false;
            close.onClick.AddListener(() =>
                GameplayActions.TryApply(this, GameplayAction.Cancel()));

            objectiveText = MakeText("Objective", 20f, TextAlignmentOptions.TopLeft);
            SetRect(objectiveText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(38f, -132f), new Vector2(-38f, -88f));
            objectiveText.color = new Color(0.78f, 0.90f, 0.96f);

            situationText = MakeText("Situation", 19f, TextAlignmentOptions.TopLeft);
            SetRect(situationText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(42f, -230f), new Vector2(-42f, -142f));
            situationText.color = Color.white;

            optionButtons = new Button[3];
            for (int i = 0; i < optionButtons.Length; i++)
            {
                Button choice = MakeButton("Option_" + i, "", new Color(0.055f, 0.07f, 0.10f, 1f));
                optionButtons[i] = choice;
                const float choiceHeight = 68f;
                float top = -254f - i * 80f;
                SetRect(choice.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(1f, 1f),
                    new Vector2(40f, top - choiceHeight), new Vector2(-40f, top));
                int captured = i;
                choice.onClick.AddListener(() => PlayerChoose(captured));
            }

            feedbackText = MakeText("Feedback", 19f, TextAlignmentOptions.MidlineLeft);
            SetRect(feedbackText.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f),
                new Vector2(42f, 95f), new Vector2(-42f, 145f));
            feedbackText.color = new Color(0.72f, 0.86f, 0.92f);

            meterText = MakeText("Meter", 18f, TextAlignmentOptions.MidlineRight);
            SetRect(meterText.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f),
                new Vector2(42f, 48f), new Vector2(-42f, 92f));
            meterText.color = Gold;

            TMP_Text controls = MakeText("Controls", 16f, TextAlignmentOptions.Center);
            SetRect(controls.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f),
                new Vector2(42f, 12f), new Vector2(-42f, 43f));
            controls.text = "CLICK A CHOICE OR PRESS 1 / 2 / 3     ·     TAB CLOSE     ·     SYNTHETIC DATA ONLY";
            controlsText = controls;
            controls.color = new Color(0.60f, 0.74f, 0.82f);

            panel.SetActive(false);
        }

        private TMP_Text MakeText(string name, float fontSize, TextAlignmentOptions alignment)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(panel.transform, false);
            TMP_Text text = go.GetComponent<TMP_Text>();
            text.font = TMP_Settings.defaultFontAsset;
            text.fontSize = fontSize;
            text.alignment = alignment;
            text.richText = true;
            text.enableWordWrapping = true;
            text.overflowMode = TextOverflowModes.Ellipsis;
            return text;
        }

        private Button MakeButton(string name, string label, Color background)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(panel.transform, false);
            Image image = go.GetComponent<Image>();
            image.color = background;
            Button button = go.GetComponent<Button>();
            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1f, 0.78f, 0.64f);
            colors.pressedColor = new Color(1f, 0.55f, 0.40f);
            button.colors = colors;
            UiMotion.AddPress(button, row: name.StartsWith("Option_"));

            TMP_Text text = MakeText(name + "Label", 19f, TextAlignmentOptions.MidlineLeft);
            text.transform.SetParent(go.transform, false);
            text.text = label;
            text.color = Color.white;
            text.raycastTarget = false;
            RectTransform rt = text.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(18f, 5f);
            rt.offsetMax = new Vector2(-18f, -5f);
            return button;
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
