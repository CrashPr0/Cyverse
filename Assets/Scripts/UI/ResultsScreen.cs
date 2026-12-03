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
        private Text bodyText;
        private GameObject recapPanel;
        private Text recapText;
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
        public string RecapText => recapPanel != null && recapPanel.activeSelf ? recapText.text : string.Empty;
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

            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"<color=#4CE087><b>{grantedLine}</b></color>");
            sb.AppendLine($"Employee ID:  <b>{PlayerIdentity.Callsign}</b>");
            sb.AppendLine();
            sb.AppendLine($"Security Clearance Rating:  <color=#E5A823><b>{grade}</b></color>   Rank:  <color=#E5A823><b>{rank}</b></color>");
            sb.AppendLine();
            sb.AppendLine($"Final Score:  <b><color=#5BC8FF>{score}</color></b>  <size=20><color=#8FB8CC>/ {parScore} par</color></size>");
            if (previousBest > 0)
                sb.AppendLine($"Best for this level:  {best}" + (newBest ? "  <color=#E5A823><b>NEW BEST!</b></color>" : ""));
            sb.AppendLine($"Best Streak:  {ScoreSystem.BestStreak} correct in a row");
            sb.AppendLine();
            sb.AppendLine($"Knowledge Check:  {quizCorrect} / {quizTotal} correct");
            // Score ranking on this computer (RunBoard), with the fastest time.
            string board = (canReload ? scene.name : "level") + (Core.HardMode.Active ? "_hard" : string.Empty);
            RunBoard.Placing placing = RunBoard.Record(board, score, seconds);
            LastPlacing = placing;
            string fastest = placing.Runs <= 1 ? string.Empty
                : placing.FastestIsThisRun ? "   <color=#E5A823><b>FASTEST HERE!</b></color>"
                : $"   <size=20><color=#8FB8CC>fastest here {RunBoard.Clock(placing.FastestSeconds)}</color></size>";
            sb.AppendLine($"Time:  {m}:{s:00}{fastest}");
            sb.AppendLine(RunBoard.Describe(placing));
            if (!string.IsNullOrEmpty(nextMissionText))
            {
                sb.AppendLine();
                sb.AppendLine($"<size=20><color=#5BC8FF>NEXT MISSION:</color> <color=#8FB8CC>{nextMissionText}</color></size>");
            }
            if (certAvailable)
            {
                sb.AppendLine();
                sb.AppendLine("<size=22><color=#E5A823><b>ALL MISSIONS COMPLETE — your certificate is ready.</b></color></size>");
            }
            var keys = new System.Collections.Generic.List<string>();
            if (ContinueLabel != null) keys.Add($"<color=#FFFFFF><b>[Enter]  {ContinueLabel}</b></color>");
            if (certAvailable) keys.Add("[C]  Certificate");
            if (canReload) keys.Add($"[R]  Replay {replaySuffix}");
            // [H] is only listed when Continue goes somewhere else.
            if (canHub && continueAction != null) keys.Add("[H]  Hub");
            if (keys.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine($"<size=20><color=#8FB8CC>{string.Join("      ", keys)}</color></size>");
            }
            bodyText.text = sb.ToString();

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

        // Card and recap side by side: 780 + 24 + 500 = 1304 px, centred, inside
        // the 1920-wide reference canvas (and a 4:3 window's ~1660).
        private const float RecapWidth = 500f, RecapGap = 24f, CardWidth = 780f;

        /// <summary>Puts the level's recap beside the card, or centres the card
        /// alone when the level has none.</summary>
        private void ShowRecap(string headerText)
        {
            string[] points = LevelRecap.For(headerText);
            bool has = points != null && points.Length > 0;
            float shift = has ? (RecapWidth + RecapGap) * 0.5f : 0f;
            card.GetComponent<RectTransform>().anchoredPosition = new Vector2(-shift, 30f);
            if (recapPanel == null) return;
            recapText.text = has ? LevelRecap.Format(points) : string.Empty;
            recapPanel.GetComponent<RectTransform>().anchoredPosition =
                new Vector2((CardWidth + RecapGap) * 0.5f, 30f);
            recapPanel.SetActive(has);
            if (has) UiMotion.PanelIn(recapPanel, null, 0.96f);
        }

        private void BuildRecap(Transform canvas)
        {
            recapPanel = new GameObject("RecapCard", typeof(RectTransform), typeof(Image));
            recapPanel.transform.SetParent(canvas, false);
            var rt = recapPanel.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(RecapWidth, 740f);
            HudUI.StylePanel(recapPanel, new Color(0.02f, 0.04f, 0.07f, 0.95f), HudUI.Accent);

            var header = new GameObject("Header", typeof(RectTransform)).AddComponent<Text>();
            header.transform.SetParent(recapPanel.transform, false);
            header.font = HudUI.UIFont;
            header.fontSize = 30;
            header.fontStyle = FontStyle.Bold;
            header.alignment = TextAnchor.UpperCenter;
            header.color = HudUI.Accent;
            header.text = LevelRecap.Title;
            header.raycastTarget = false;
            var hrt = header.rectTransform;
            hrt.anchorMin = new Vector2(0, 1); hrt.anchorMax = new Vector2(1, 1); hrt.pivot = new Vector2(0.5f, 1);
            hrt.sizeDelta = new Vector2(0, 48); hrt.anchoredPosition = new Vector2(0, -34);

            recapText = new GameObject("Body", typeof(RectTransform)).AddComponent<Text>();
            recapText.transform.SetParent(recapPanel.transform, false);
            recapText.font = HudUI.UIFont;
            recapText.fontSize = 22;
            recapText.lineSpacing = 1.1f;
            recapText.alignment = TextAnchor.UpperLeft;
            recapText.color = new Color(0.92f, 0.96f, 1f);
            recapText.supportRichText = true;
            recapText.horizontalOverflow = HorizontalWrapMode.Wrap;
            recapText.verticalOverflow = VerticalWrapMode.Truncate;
            // Shrinks the text if a long recap would not fit the card.
            recapText.resizeTextForBestFit = true;
            recapText.resizeTextMinSize = 16;
            recapText.resizeTextMaxSize = 22;
            recapText.raycastTarget = false;
            var brt = recapText.rectTransform;
            brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one;
            brt.offsetMin = new Vector2(34, 40); brt.offsetMax = new Vector2(-34, -100);

            recapPanel.SetActive(false);
        }

        /// <summary>Best-score keys: this prefix plus the scene name, plus
        /// "_hard" for a Hard copy.</summary>
        public const string BestKeyPrefix = "cv_best_";

        /// <summary>Where the last shown run placed on this computer's board.</summary>
        public static RunBoard.Placing LastPlacing { get; private set; }

        private void Build(string headerText)
        {
            var canvas = HudUI.Instance != null ? HudUI.Instance.Canvas.transform : null;
            card = new GameObject("ResultsCard", typeof(RectTransform), typeof(Image));
            card.transform.SetParent(canvas, false);
            var rt = card.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(0, 30);
            rt.sizeDelta = new Vector2(780, 740);
            HudUI.StylePanel(card, new Color(0.02f, 0.04f, 0.07f, 0.95f), HudUI.Accent);

            var header = new GameObject("Header", typeof(RectTransform));
            header.transform.SetParent(card.transform, false);
            var ht = header.AddComponent<Text>();
            ht.font = HudUI.UIFont;
            ht.fontSize = 40;
            ht.fontStyle = FontStyle.Bold;
            ht.alignment = TextAnchor.UpperCenter;
            ht.color = HudUI.Accent;
            ht.text = headerText;
            var hrt = header.GetComponent<RectTransform>();
            hrt.anchorMin = new Vector2(0, 1); hrt.anchorMax = new Vector2(1, 1); hrt.pivot = new Vector2(0.5f, 1);
            hrt.sizeDelta = new Vector2(0, 60); hrt.anchoredPosition = new Vector2(0, -28);

            var body = new GameObject("Body", typeof(RectTransform));
            body.transform.SetParent(card.transform, false);
            bodyText = body.AddComponent<Text>();
            bodyText.font = HudUI.UIFont;
            bodyText.fontSize = 24;
            bodyText.alignment = TextAnchor.MiddleCenter;
            bodyText.color = Color.white;
            bodyText.supportRichText = true;
            bodyText.horizontalOverflow = HorizontalWrapMode.Wrap;
            // The ranking line adds a row; shrink a little rather than spill
            // past the card on the longest (certificate) version.
            bodyText.verticalOverflow = VerticalWrapMode.Truncate;
            bodyText.resizeTextForBestFit = true;
            bodyText.resizeTextMinSize = 17;
            bodyText.resizeTextMaxSize = 24;
            var brt = body.GetComponent<RectTransform>();
            brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one;
            brt.offsetMin = new Vector2(40, 80); brt.offsetMax = new Vector2(-40, -90);

            certButton = new GameObject("CertificateButton", typeof(RectTransform), typeof(Image), typeof(Button));
            certButton.transform.SetParent(card.transform, false);
            certButton.GetComponent<Image>().color = new Color(0.78f, 0.58f, 0.16f, 1f);
            var cbt = certButton.GetComponent<RectTransform>();
            cbt.anchorMin = cbt.anchorMax = new Vector2(0.5f, 0f);
            cbt.pivot = new Vector2(0.5f, 0f);
            cbt.sizeDelta = new Vector2(300f, 46f);
            cbt.anchoredPosition = new Vector2(0f, 22f);
            var cbl = new GameObject("Label", typeof(RectTransform)).AddComponent<Text>();
            cbl.transform.SetParent(certButton.transform, false);
            cbl.font = HudUI.UIFont;
            cbl.fontSize = 20;
            cbl.fontStyle = FontStyle.Bold;
            cbl.alignment = TextAnchor.MiddleCenter;
            cbl.color = new Color(0.05f, 0.06f, 0.08f);
            cbl.text = "VIEW CERTIFICATE   [C]";
            cbl.raycastTarget = false;
            var cblr = cbl.rectTransform;
            cblr.anchorMin = Vector2.zero; cblr.anchorMax = Vector2.one;
            cblr.offsetMin = cblr.offsetMax = Vector2.zero;
            Button cb = certButton.GetComponent<Button>();
            cb.onClick.AddListener(ShowCertificate);
            UiMotion.AddPress(cb);
            ModalSession.EnsureEventSystem();

            card.SetActive(false);
            BuildRecap(canvas);
        }
    }
}
