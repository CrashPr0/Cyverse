using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Cyverse.Core;

namespace Cyverse.UI
{
    /// <summary>
    /// End-of-level results card: score, knowledge-check accuracy, and time,
    /// with a "What you learned" recap beside it (<see cref="LevelRecap"/>).
    /// [Enter] continues to the next step (the Hub by default; a level can
    /// supply its own, e.g. Level 2 walks the evidence into the Forensics Lab),
    /// with an optional [R] replay (when the scene can be reloaded — i.e. it's
    /// a saved scene in Build Settings, not an untitled editor scene). The
    /// player is frozen while the card is up, so the card is the only way on.
    /// </summary>
    public class ResultsScreen : MonoBehaviour
    {
        public static ResultsScreen Instance { get; private set; }

        private GameObject card;
        private Text bodyText;           // the level title (the "granted" line)
        private Text kickerText, unlockText, metaText, noticeText;
        private Text scoreValue, scoreCaption, accuracyValue, timeValue;
        private GameObject recapPanel;
        private RectTransform recapList;
        private string recapString = string.Empty;
        private GameObject replayButton, continueButton, hubButton;
        private Text replayLabel, continueButtonLabel;
        private bool shown;
        private bool canReload;
        private bool canHub;
        private System.Action continueAction;
        private float shownAt;
        // Players reach the card still pressing keys from the last question;
        // a short guard keeps Continue from firing before the card is read.
        private const float ContinueGuardSeconds = 0.8f;

        /// <summary>The card is up and accepting keys.</summary>
        public bool IsShown => shown;
        /// <summary>The "What you learned" recap shown beside the card, or
        /// empty when this level has none.</summary>
        public string RecapText => recapPanel != null && recapPanel.activeSelf ? recapString : string.Empty;
        /// <summary>Label of the [Enter] action on the card, or null if none.</summary>
        public string ContinueLabel { get; private set; }
        private readonly CertificateCard certificate = new CertificateCard();
        private string certGrade, certRank;
        private int certScore, certPar;
        private bool certAvailable;

        private GameObject certButton;

        public bool CertificateOpen => certificate.IsOpen;
        /// <summary>Whether this card ends the whole game and offers the certificate.</summary>
        public bool CertificateAvailable => certAvailable;

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(this); return; }
            Instance = this;
        }

        /// <summary>
        /// Shows the results card. The trailing string params let a level
        /// customize the header, opening line, next-mission tease, and replay
        /// label; omitting them keeps Level 0's original text unchanged.
        /// </summary>
        public void Show(int score, int quizCorrect, int quizTotal, float seconds,
            string headerText = "LEVEL 0 COMPLETE",
            string grantedLine = "Access Granted — Level: Employee",
            string nextMissionText = null,
            string replaySuffix = "Level 0",
            int parScore = 550,
            string continueLabel = null,
            System.Action continueAction = null)
        {
            if (card == null) Build(headerText);

            var scene = SceneManager.GetActiveScene();
            canReload = scene.IsValid() && !string.IsNullOrEmpty(scene.name);
            string hub = Core.SceneCatalog.Preferred("Hub");
            canHub = Application.CanStreamedLevelBeLoaded(hub) && scene.name != hub;

            // Continue: the level's own next step when it has one, else the Hub.
            this.continueAction = continueAction;
            ContinueLabel = continueAction != null
                ? (string.IsNullOrEmpty(continueLabel) ? "Continue" : continueLabel)
                : canHub ? "Continue to the Hub" : null;
            TaskCelebration.Dismiss(); // its banner would sit on the card's header

            int m = Mathf.FloorToInt(seconds / 60f);
            int s = Mathf.FloorToInt(seconds % 60f);

            // Persistent best score (gamification: something to beat on replay).
            // Kept per level (and per Hard copy): a 1800-point level must not
            // set a bar that a 550-point level can never beat.
            string bestKey = BestKeyPrefix + (canReload ? scene.name : "level") +
                (Core.HardMode.Active ? "_hard" : string.Empty);
            int previousBest = PlayerPrefs.GetInt(bestKey, 0);
            int best = previousBest;
            // "New best" only means something once there is an earlier run.
            bool newBest = previousBest > 0 && score > previousBest;
            if (score > best)
            {
                best = score;
                PlayerPrefs.SetInt(bestKey, best);
                PlayerPrefs.Save();
            }

            // Grade on a FRACTION of the level's par score, not an absolute
            // number. The thresholds used to be hardcoded to Level 0's 550,
            // so richer levels (I/AM pars 1100, Forensics 1800) handed out an
            // S for any run at all and the grade stopped meaning anything.
            float par = Mathf.Max(1, parScore);
            float pct = score / par;

            string grade = pct >= 0.95f ? "S" : pct >= 0.82f ? "A" : pct >= 0.68f ? "B" : "C";

            // Rank title — a second, more human-readable layer of feedback.
            string rank = pct >= 0.90f ? "Senior Security Agent"
                        : pct >= 0.72f ? "Security Specialist"
                        : pct >= 0.55f ? "Security Analyst"
                        : "Security Recruit";

            certAvailable = CertificateCard.EarnedBy(headerText, LevelProgress.CompletedStoryLevels());
            certScore = score;
            certPar = parScore;
            certGrade = grade;
            certRank = rank;

            // Signal card: the same facts, laid out as kicker, title, tiles and buttons.
            kickerText.text = headerText.Length > 0
                ? headerText.Substring(0, 1) + headerText.Substring(1).ToLowerInvariant() : headerText;
            bodyText.text = grantedLine;
            unlockText.text = nextMissionText ?? string.Empty;
            unlockText.gameObject.SetActive(!string.IsNullOrEmpty(nextMissionText));

            var meta = new System.Text.StringBuilder();
            meta.Append($"Employee ID  <b>{PlayerIdentity.Callsign}</b>");
            meta.Append($"     Clearance  <b>{grade}</b>     Rank  <b>{rank}</b>");
            meta.Append($"\nBest streak  <b>{ScoreSystem.BestStreak}</b> correct in a row");
            if (previousBest > 0)
            {
                meta.Append($"     Best for this level  <b>{best}</b>");
                if (newBest) meta.Append("  <b>NEW BEST</b>");
            }
            // Score ranking on this computer (RunBoard), with the fastest time.
            string board = (canReload ? scene.name : "level") + (Core.HardMode.Active ? "_hard" : string.Empty);
            RunBoard.Placing placing = RunBoard.Record(board, score, seconds);
            LastPlacing = placing;
            meta.Append("\n" + RunBoard.Describe(placing));
            if (placing.Runs > 1)
                meta.Append(placing.FastestIsThisRun
                    ? "     <b>Fastest here!</b>"
                    : $"     Fastest here  <b>{RunBoard.Clock(placing.FastestSeconds)}</b>");
            metaText.text = meta.ToString();

            scoreValue.text = score.ToString();
            scoreCaption.text = $"of {parScore} par";
            accuracyValue.text = $"{quizCorrect} / {quizTotal}";
            timeValue.text = $"{m}:{s:00}";

            noticeText.text = "ALL MISSIONS COMPLETE — your certificate is ready.";
            noticeText.gameObject.SetActive(certAvailable);

            // Buttons mirror the keys Update() already handles.
            continueButton.SetActive(ContinueLabel != null);
            if (ContinueLabel != null)
            {
                continueButtonLabel.text = continueAction != null ? ContinueLabel : "Back to the Hub";
                SizeButton(continueButton);
            }
            replayButton.SetActive(canReload);
            if (canReload)
            {
                replayLabel.text = $"Replay {replaySuffix}";
                SizeButton(replayButton);
            }
            hubButton.SetActive(canHub && continueAction != null);

            PlaytestMetrics.RecordResult(headerText, score, quizCorrect, quizTotal, seconds);

            certButton.SetActive(certAvailable);
            ShowRecap(headerText);
            card.SetActive(true);
            UiMotion.PanelIn(card, null, 0.96f);
            shown = true;
            shownAt = Time.unscaledTime;
        }

        /// <summary>Takes the card's [Enter] action: the level's next step, or
        /// the Hub. Public so automated playthroughs can drive it.</summary>
        public void Continue()
        {
            if (!shown || ContinueLabel == null) return;
            if (continueAction != null) continueAction();
            else LoadHub();
        }

        // Mouse clicks take the same guarded paths as R / H / Enter.
        private bool ClickBlocked =>
            !shown || Core.GameState.MenuOpen || Core.ModalSession.IsTransitionFrame || certificate.IsOpen;

        /// <summary>Button click for the primary action; same guard as Enter.</summary>
        public void OnContinueClicked()
        {
            if (ClickBlocked) return;
            if (Application.isBatchMode || Time.unscaledTime - shownAt >= ContinueGuardSeconds)
                Continue();
        }

        private void OnReplayClicked()
        {
            if (ClickBlocked || !canReload) return;
            SceneManager.LoadScene(SceneManager.GetActiveScene().name);
        }

        private void OnHubClicked()
        {
            if (ClickBlocked || !canHub) return;
            LoadHub();
        }

        private static void LoadHub()
        {
            if (ScreenFader.Instance != null)
                ScreenFader.Instance.FadeToBlackThen(() => SceneManager.LoadScene(Core.SceneCatalog.Preferred("Hub")));
            else
                SceneManager.LoadScene(Core.SceneCatalog.Preferred("Hub"));
        }

        /// <summary>Opens the prototype certificate for finishing the whole
        /// game. Does nothing on any other results card.</summary>
        public void ShowCertificate()
        {
            if (!shown || card == null || !certAvailable) return;
            certificate.SaveRequested = SaveCertificate;
            certificate.Show(card.transform.parent, certScore, certPar, certGrade, certRank);
        }

        private bool savingCertificate;

        private void SaveCertificate()
        {
            if (savingCertificate || !CanvasImage.Supported || !certificate.IsOpen) return;
            StartCoroutine(SaveCertificateAtEndOfFrame());
        }

        /// <summary>The browser can only read the canvas back in the frame it
        /// was drawn, so the save waits for this frame to finish rendering.</summary>
        private System.Collections.IEnumerator SaveCertificateAtEndOfFrame()
        {
            savingCertificate = true;
            yield return new WaitForEndOfFrame();
            bool saved = CanvasImage.Save(CertificateCard.FileName);
            savingCertificate = false;
            if (Audio.Sfx.Instance != null)
            {
                if (saved) Audio.Sfx.Instance.PlayConfirm();
                else Audio.Sfx.Instance.PlayDeny();
            }
        }

        void Update()
        {
            if (!shown) return;
            // Settings can open over the card; its keys are not ours then.
            if (Core.GameState.MenuOpen || Core.ModalSession.IsTransitionFrame) return;
            if (certificate.IsOpen)
            {
                if (Input.GetKeyDown(KeyCode.C) || GameInput.CancelDown) certificate.Hide();
                else if (Input.GetKeyDown(KeyCode.S)) SaveCertificate();
                return;
            }
            if (certAvailable && Input.GetKeyDown(KeyCode.C))
                ShowCertificate();
            else if (canReload && Input.GetKeyDown(KeyCode.R))
                SceneManager.LoadScene(SceneManager.GetActiveScene().name);
            else if (canHub && Input.GetKeyDown(KeyCode.H))
                LoadHub();
            else if ((Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) &&
                     (Application.isBatchMode || Time.unscaledTime - shownAt >= ContinueGuardSeconds))
                Continue();
        }

        private const float PadX = 120f, PadY = 84f, RecapWidth = 680f, ButtonRow = 66f, ButtonGap = 24f;

        /// <summary>Fills the "What you practiced" list, or hides the panel when
        /// the level has no recap.</summary>
        private void ShowRecap(string headerText)
        {
            string[] points = LevelRecap.For(headerText);
            bool has = points != null && points.Length > 0;
            recapString = has ? LevelRecap.Format(points) : string.Empty;
            recapPanel.SetActive(has);
            for (int i = recapList.childCount - 1; i >= 0; i--)
                Destroy(recapList.GetChild(i).gameObject);
            if (!has) return;
            for (int i = 0; i < points.Length; i++)
            {
                var row = new GameObject("Point_" + (i + 1), typeof(RectTransform), typeof(HorizontalLayoutGroup));
                row.transform.SetParent(recapList, false);
                var h = row.GetComponent<HorizontalLayoutGroup>();
                h.spacing = UiTheme.Unit * 2f;
                h.childAlignment = TextAnchor.UpperLeft;
                h.childControlWidth = h.childControlHeight = true;
                h.childForceExpandWidth = h.childForceExpandHeight = false;
                Text num = UiKit.Label(row.transform, "Number", (i + 1).ToString("00"),
                    UiTheme.TextRole.Mono, TextAnchor.UpperLeft);
                num.color = UiTheme.Info;
                num.raycastTarget = false;
                // The body's preferred width is its whole unwrapped line, so the
                // row squeezes both children toward their minimum widths. Give
                // the number a real minimum and never wrap it ("0" / "1").
                num.horizontalOverflow = HorizontalWrapMode.Overflow;
                var numLayout = num.gameObject.AddComponent<LayoutElement>();
                numLayout.minWidth = numLayout.preferredWidth = 44f;
                Text body = UiKit.Label(row.transform, "Text", points[i], UiTheme.TextRole.Small,
                    TextAnchor.UpperLeft);
                body.color = UiTheme.TextSecondary;
                body.raycastTarget = false;
                body.horizontalOverflow = HorizontalWrapMode.Wrap;
                body.verticalOverflow = VerticalWrapMode.Overflow;
                body.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            }
        }

        private static Sprite checkSprite;

        /// <summary>A tiny procedural check mark (two strokes), white so the Image tints it.</summary>
        private static Sprite CheckSprite()
        {
            if (checkSprite != null) return checkSprite;
            const int n = 48;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            var px = new Color[n * n];
            Vector2 a = new Vector2(8, 26), b = new Vector2(19, 14), c = new Vector2(40, 36);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = Mathf.Min(SegDist(new Vector2(x, y), a, b), SegDist(new Vector2(x, y), b, c));
                    px[y * n + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(3.5f - d));
                }
            tex.SetPixels(px);
            tex.Apply();
            checkSprite = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f));
            return checkSprite;
        }

        private static float SegDist(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return Vector2.Distance(p, a + ab * t);
        }

        private static Text Line(Transform parent, string name, UiTheme.TextRole role, Color color)
        {
            Text t = UiKit.Label(parent, name, string.Empty, role, TextAnchor.UpperLeft);
            t.color = color;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }

        /// <summary>One stat tile: small label above a large number and a caption.</summary>
        private static Text Tile(Transform parent, string label, Color valueColor, out Text caption)
        {
            Image panel = UiKit.Panel(parent, "Tile_" + label);
            var le = panel.gameObject.AddComponent<LayoutElement>();
            le.flexibleWidth = 1f;
            le.preferredHeight = 168f;
            var v = panel.gameObject.AddComponent<VerticalLayoutGroup>();
            v.padding = new RectOffset(24, 24, 18, 12);
            v.spacing = 4f;
            v.childControlWidth = v.childControlHeight = true;
            v.childForceExpandWidth = true;
            v.childForceExpandHeight = false;
            Text l = Line(panel.transform, "Label", UiTheme.TextRole.Label, UiTheme.TextSecondary);
            l.text = label.ToUpperInvariant();
            Text value = Line(panel.transform, "Value", UiTheme.TextRole.H1, valueColor);
            value.fontSize = 66;
            value.horizontalOverflow = HorizontalWrapMode.Overflow;
            caption = Line(panel.transform, "Caption", UiTheme.TextRole.Small, UiTheme.TextTertiary);
            return value;
        }

        private static GameObject FooterButton(Transform row, string label, string key, bool primary,
            out Text labelText)
        {
            Button b = UiKit.MakeButton(row, label, key, primary);
            labelText = b.transform.Find("Label").GetComponent<Text>();
            b.gameObject.AddComponent<LayoutElement>().preferredHeight = ButtonRow;
            return b.gameObject;
        }

        /// <summary>Sizes a button to its label and keycap.</summary>
        private static void SizeButton(GameObject button)
        {
            Text label = button.transform.Find("Label").GetComponent<Text>();
            float cap = 0f;
            foreach (Transform c in button.transform)
                if (c.name.StartsWith("Keycap_")) cap = ((RectTransform)c).sizeDelta.x;
            button.GetComponent<LayoutElement>().preferredWidth =
                UiTheme.Unit * 6f + label.preferredWidth + cap;
        }

        /// <summary>Where the last shown run placed on this computer (tests).</summary>
        public static RunBoard.Placing LastPlacing { get; private set; }

        /// <summary>Best-score keys: this prefix plus the scene name, plus
        /// "_hard" for a Hard copy.</summary>
        public const string BestKeyPrefix = "cv_best_";

        private void Build(string headerText)
        {
            var canvas = HudUI.Instance != null ? HudUI.Instance.Canvas.transform : null;
            card = new GameObject("ResultsCard", typeof(RectTransform), typeof(Image));
            card.transform.SetParent(canvas, false);
            Stretch((RectTransform)card.transform);
            card.GetComponent<Image>().color = UiTheme.Ground;

            // Left column: kicker, title, unlock line, details, tiles.
            var left = new GameObject("Summary", typeof(RectTransform), typeof(VerticalLayoutGroup));
            left.transform.SetParent(card.transform, false);
            var lrt = (RectTransform)left.transform;
            lrt.anchorMin = Vector2.zero; lrt.anchorMax = Vector2.one;
            lrt.offsetMin = new Vector2(PadX, PadY + ButtonRow + ButtonGap);
            lrt.offsetMax = new Vector2(-(PadX + RecapWidth + 72f), -PadY);
            var col = left.GetComponent<VerticalLayoutGroup>();
            col.spacing = UiTheme.Unit;
            col.childAlignment = TextAnchor.UpperLeft;
            col.childControlWidth = col.childControlHeight = true;
            col.childForceExpandWidth = true;
            col.childForceExpandHeight = false;

            var kickerRow = new GameObject("Kicker", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            kickerRow.transform.SetParent(left.transform, false);
            var kh = kickerRow.GetComponent<HorizontalLayoutGroup>();
            kh.spacing = UiTheme.Unit;
            kh.childAlignment = TextAnchor.MiddleLeft;
            kh.childControlWidth = kh.childControlHeight = true;
            kh.childForceExpandWidth = kh.childForceExpandHeight = false;
            var icon = new GameObject("CheckIcon", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            icon.transform.SetParent(kickerRow.transform, false);
            var iimg = icon.GetComponent<Image>();
            iimg.sprite = CheckSprite();
            iimg.color = UiTheme.Correct;
            iimg.raycastTarget = false;
            var ile = icon.GetComponent<LayoutElement>();
            ile.preferredWidth = ile.preferredHeight = 30f;
            kickerText = Line(kickerRow.transform, "KickerText", UiTheme.TextRole.Label, UiTheme.Correct);

            bodyText = Line(left.transform, "Body", UiTheme.TextRole.H1, UiTheme.Text);
            bodyText.fontSize = 72; // H1 x 1.5
            bodyText.resizeTextForBestFit = true;
            bodyText.resizeTextMinSize = 36;
            bodyText.resizeTextMaxSize = 72;
            bodyText.verticalOverflow = VerticalWrapMode.Truncate;
            bodyText.gameObject.AddComponent<LayoutElement>().preferredHeight = 200f;

            unlockText = Line(left.transform, "Unlock", UiTheme.TextRole.Body, UiTheme.TextSecondary);
            metaText = Line(left.transform, "Details", UiTheme.TextRole.Small, UiTheme.TextSecondary);

            var spacer = new GameObject("Spacer", typeof(RectTransform), typeof(LayoutElement));
            spacer.transform.SetParent(left.transform, false);
            spacer.GetComponent<LayoutElement>().preferredHeight = UiTheme.Unit * 2f;

            var tiles = new GameObject("Tiles", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            tiles.transform.SetParent(left.transform, false);
            var th = tiles.GetComponent<HorizontalLayoutGroup>();
            th.spacing = UiTheme.Unit * 2f;
            th.childControlWidth = th.childControlHeight = true;
            th.childForceExpandWidth = th.childForceExpandHeight = true;
            tiles.AddComponent<LayoutElement>().preferredHeight = 168f;
            scoreValue = Tile(tiles.transform, "Score", UiTheme.Action, out scoreCaption);
            accuracyValue = Tile(tiles.transform, "Accuracy", UiTheme.Text, out Text accuracyCaption);
            accuracyCaption.text = "knowledge check";
            timeValue = Tile(tiles.transform, "Time", UiTheme.Text, out Text timeCaption);
            timeCaption.text = "minutes : seconds";

            noticeText = Line(left.transform, "Notice", UiTheme.TextRole.BodyStrong, UiTheme.Action);

            // Right column: what the level practiced.
            Image recap = UiKit.Panel(card.transform, "RecapCard", 1f);
            recapPanel = recap.gameObject;
            var rrt = (RectTransform)recapPanel.transform;
            rrt.anchorMin = new Vector2(1, 0); rrt.anchorMax = new Vector2(1, 1);
            rrt.pivot = new Vector2(1, 0.5f);
            float bottom = PadY + ButtonRow + ButtonGap;
            rrt.sizeDelta = new Vector2(RecapWidth, -(PadY + bottom));
            rrt.anchoredPosition = new Vector2(-PadX, (bottom - PadY) * 0.5f);
            var rv = recapPanel.AddComponent<VerticalLayoutGroup>();
            rv.padding = new RectOffset(36, 36, 36, 36);
            rv.spacing = UiTheme.Unit * 2f;
            rv.childControlWidth = rv.childControlHeight = true;
            rv.childForceExpandWidth = true;
            rv.childForceExpandHeight = false;
            Text title = Line(recapPanel.transform, "Header", UiTheme.TextRole.Label, UiTheme.Info);
            title.text = "WHAT YOU PRACTICED";
            var listGo = new GameObject("List", typeof(RectTransform), typeof(VerticalLayoutGroup));
            listGo.transform.SetParent(recapPanel.transform, false);
            recapList = (RectTransform)listGo.transform;
            var lv = listGo.GetComponent<VerticalLayoutGroup>();
            lv.spacing = UiTheme.Unit * 2f;
            lv.childControlWidth = lv.childControlHeight = true;
            lv.childForceExpandWidth = true;
            lv.childForceExpandHeight = false;

            // Bottom-right buttons. Only the certificate button takes mouse clicks
            // and the keys R / Enter / H; Replay / Continue / Hub also take clicks.
            var buttons = new GameObject("Buttons", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            buttons.transform.SetParent(card.transform, false);
            var brt = (RectTransform)buttons.transform;
            brt.anchorMin = brt.anchorMax = new Vector2(1, 0);
            brt.pivot = new Vector2(1, 0);
            brt.sizeDelta = new Vector2(1500f, ButtonRow);
            brt.anchoredPosition = new Vector2(-PadX, PadY);
            var bh = buttons.GetComponent<HorizontalLayoutGroup>();
            bh.spacing = UiTheme.Unit * 2f;
            bh.childAlignment = TextAnchor.MiddleRight;
            bh.childControlWidth = bh.childControlHeight = true;
            bh.childForceExpandWidth = bh.childForceExpandHeight = false;

            certButton = FooterButton(buttons.transform, "View certificate", "C", false, out _);
            certButton.name = "CertificateButton";
            SizeButton(certButton);
            Button cb = certButton.GetComponent<Button>();
            cb.onClick.AddListener(ShowCertificate);
            UiMotion.AddPress(cb);
            hubButton = FooterButton(buttons.transform, "Hub", "H", false, out _);
            SizeButton(hubButton);
            replayButton = FooterButton(buttons.transform, "Replay", "R", false, out replayLabel);
            continueButton = FooterButton(buttons.transform, "Back to the Hub", "Enter", true,
                out continueButtonLabel);
            hubButton.GetComponent<Button>().onClick.AddListener(OnHubClicked);
            replayButton.GetComponent<Button>().onClick.AddListener(OnReplayClicked);
            continueButton.GetComponent<Button>().onClick.AddListener(OnContinueClicked);
            ModalSession.EnsureEventSystem();

            card.SetActive(false);
        }
    }
}
