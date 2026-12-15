using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Cyverse.Audio;
using Cyverse.Core;
using Cyverse.Interaction;
using Cyverse.UI;

namespace Cyverse.Forensics
{
    /// <summary>
    /// The Evidence Explorer: a simplified forensic workbench for the seized
    /// phone, modeled on how examiners use tools like Magnet AXIOM (our own
    /// look, not theirs). Categories on the left, the items in one category
    /// in the middle, every field of the selected item and the file on the
    /// phone it came from on the right. The case question sits on top; the
    /// player answers it by tagging the artifact that proves it.
    ///
    /// Before any of that the phone has to be processed (EvidenceExplorer.Process.cs):
    /// a short setup on the same screen, like AXIOM's Process before Examine.
    ///
    /// A second source, the witness phone (EvidenceExplorer.Witness.cs), sits
    /// under the categories: its contacts and conversations, read only.
    ///
    /// Mouse-first so it works in WebGL: categories, rows and buttons are uGUI
    /// buttons on the HUD canvas. Keyboard too: type to filter, Up/Down to move
    /// through the list, Enter to tag, Tab to step away. Progress lives in the
    /// InvestigationCase and the PhoneImage, so reopening resumes.
    ///
    /// Actions: Choose(i) picks category i · Select(row, _) picks a row ·
    /// Navigate(±1) moves the selection · Append/Backspace/ClearText edit the
    /// filter · Submit tags the selection · Toggle shows the hint · Cancel.
    /// </summary>
    public sealed partial class EvidenceExplorer : MonoBehaviour, IGameplayActionTarget
    {
        public static EvidenceExplorer Instance { get; private set; }

        private const int MaxRows = 10;
        private const int MaxFilter = 32;

        private static readonly Color Green = new Color(0.30f, 1f, 0.45f);
        private static readonly Color Gold = new Color(0.90f, 0.66f, 0.14f);
        private static readonly Color Cyan = new Color(0.36f, 0.78f, 1f);
        private static readonly Color Ink = new Color(0.85f, 0.95f, 1f);
        private static readonly Color Muted = new Color(0.56f, 0.72f, 0.80f);
        // Workbench chrome: dark panes with a thin border and a header strip,
        // the way desktop forensic suites lay out their panes.
        private static readonly Color Pane = new Color(0.022f, 0.045f, 0.058f, 1f);
        private static readonly Color PaneHeader = new Color(0.045f, 0.09f, 0.11f, 1f);
        private static readonly Color Line = new Color(0.16f, 0.30f, 0.34f, 1f);
        private static readonly Color RowIdle = new Color(0.055f, 0.095f, 0.115f, 1f);
        private static readonly Color RowAlt = new Color(0.04f, 0.075f, 0.09f, 1f);
        private static readonly Color RowSelected = new Color(0.08f, 0.30f, 0.19f, 1f);
        private static readonly Color RowTagged = new Color(0.26f, 0.20f, 0.05f, 1f);
        private static readonly Color CategoryIdle = new Color(0.045f, 0.085f, 0.10f, 1f);
        private static readonly Color CategoryActive = new Color(0.08f, 0.27f, 0.17f, 1f);
        private static readonly Color Wrong = new Color(1f, 0.45f, 0.35f);

        private PhoneImage phone;
        private InvestigationCase activeCase;
        private string caseClosedNote;
        // Where the next case file comes from once this one closes. The desk
        // sets it, so a closed case rolls straight on to the next one on the
        // same bench instead of making the analyst Tab out and press E again.
        private System.Func<InvestigationCase> nextCaseSource;

        private const string TagLabel = "<b>TAG AS EVIDENCE</b>   <size=16><color=#9FD8B4>ENTER</color></size>";
        private const string NextCaseLabel = "<b>NEXT CASE  ></b>   <size=16><color=#9FD8B4>ENTER</color></size>";

        private ArtifactCategory category = ArtifactCategory.Messages;
        private string filter = "";
        private int selected = -1;
        private readonly List<PhoneArtifact> visible = new List<PhoneArtifact>();

        private GameObject card, examineRoot;
        private TMP_Text titleText, sourceText, questionText, questionMeta, filterText, detailText, feedbackText, listHeader;
        private Image feedbackEdge;
        private Button tagButton, hintButton;
        private TMP_Text tagLabel;
        private readonly List<Button> categoryButtons = new List<Button>();
        private readonly List<TMP_Text> categoryCounts = new List<TMP_Text>();
        private readonly List<Image> categoryMarks = new List<Image>();
        private readonly List<Button> rowButtons = new List<Button>();
        private readonly List<Image> rowMarks = new List<Image>();
        private bool open;
        private bool introShown;
        private ModalSession.Lease modal;
        // What is on screen, so a refresh animates only real changes.
        private PhoneArtifact detailShown;
        private CaseQuestion questionShown;
        private string filterShown;
        private bool filterCaretShown;

        public bool IsOpen => open;
        public ArtifactCategory ActiveCategory => category;
        public string Filter => filter;
        public IReadOnlyList<PhoneArtifact> VisibleArtifacts => visible;
        public PhoneArtifact SelectedArtifact =>
            selected >= 0 && selected < visible.Count ? visible[selected] : null;
        public string Feedback => feedbackText != null ? feedbackText.text : "";
        public InvestigationCase ActiveCase => activeCase;

        /// <summary>The case that opens when this one is closed, or null when
        /// it is the last (or there is no desk queue).</summary>
        public InvestigationCase PendingNextCase
        {
            get
            {
                if (activeCase == null || !activeCase.IsComplete || nextCaseSource == null) return null;
                InvestigationCase next = nextCaseSource();
                return next != null && next != activeCase && !next.IsComplete ? next : null;
            }
        }

        /// <summary>Hand the explorer the desk's case queue before Open, so a
        /// closed case goes straight on to the next one. Cleared on close.</summary>
        public void SetNextCaseSource(System.Func<InvestigationCase> source) => nextCaseSource = source;

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(this); return; }
            Instance = this;
        }

        private void OnDestroy()
        {
            modal?.Close();
            if (Instance == this) Instance = null;
        }

        public void Open(PhoneImage image, InvestigationCase investigation, string closedNote = null)
        {
            if (open) return;
            if (image == null || investigation == null)
            {
                Toast("Evidence Explorer unavailable — the phone image is missing.");
                return;
            }
            if (card == null) Build();
            if (card == null)
            {
                Toast("Evidence Explorer unavailable — the HUD is missing.");
                return;
            }
            if (!ModalSession.TryOpen(this, ModalSession.Channel.Quiz,
                out modal, releaseCursor: true)) return;

            phone = image;
            // A new case starts on a clean bench: case 1's last category,
            // filter and tagged item would otherwise greet case 2.
            if (investigation != activeCase) ResetBench();
            activeCase = investigation;
            caseClosedNote = closedNote;
            open = true;

            // Draw over the HUD's toasts and score: a case-closed toast fired as
            // the explorer reopens would otherwise sit across the source line.
            card.transform.SetAsLastSibling();
            card.SetActive(true);
            UiMotion.PanelIn(card, null, 0.985f);
            if (!phone.Processed) { BeginProcess(); return; }
            ShowExamine();
        }

        private void ResetBench()
        {
            category = PhoneImage.Categories[0];
            filter = "";
            selected = -1;
            witnessMode = false;
            witnessSelected = -1;
        }

        /// <summary>Load the next case file on the same bench: the phone is
        /// already processed, so it lands straight on Examine.</summary>
        private bool AdvanceToNextCase()
        {
            InvestigationCase next = PendingNextCase;
            if (next == null) return false;
            ResetBench();
            activeCase = next;
            // The desk's own close-out lines were for the case just finished.
            caseClosedNote = null;
            if (Sfx.Instance != null) Sfx.Instance.PlayConfirm();
            ShowExamine();
            SetFeedback($"<color=#E5A823><b>NEW CASE FILE.</b></color> {Escape(activeCase.title)} is on the same phone copy. " +
                "Read the question up top, then find and tag the proof.", Ink);
            return true;
        }

        private void ShowExamine()
        {
            processRoot.SetActive(false);
            examineRoot.SetActive(true);
            titleText.text = $"EVIDENCE EXPLORER  //  {activeCase.title}";
            sourceText.text = ExamineSourceLine();
            SetAccent(Cyan);
            SetFeedback(activeCase.IsComplete
                ? "<color=#E5A823>Case closed. Browse freely, or Tab to step away.</color>"
                : "Pick a category, select an item, and read its details. Tag only what proves the answer.",
                Ink);
            RefreshList(keepSelection: true);
            // Use the empty details card until the first interaction. Normal list
            // refreshes replace the tips, without blocking keyboard or mouse input.
            if (!introShown)
            {
                introShown = true;
                detailText.text = SectionLabel("THE EVIDENCE EXPLORER") +
                    "Pick a category on the left, then an item in the list. The right side shows every field and the file it came from. Type in the filter box to search. Most of a phone is ordinary life: tag only the items that prove what happened.\n\n" +
                    SectionLabel("THE PIVOT") +
                    "Take a fact from one record and chase it into another: a text gives you a link, the link a download, the app the attacker’s IP address. Photo and Wi-Fi metadata show when and where the phone was.";
            }
            RevealExamine();
        }

        /// <summary>Bring the workbench in pane by pane: the categories, then
        /// the rows a beat behind them.</summary>
        private void RevealExamine()
        {
            UiMotion.FadeIn(examineRoot, UiMotion.Base);
            UiMotion.Stagger(categoryButtons, 0.04f, UiMotion.Rise * 0.5f);
            UiMotion.Reveal(witnessButton.gameObject, 0.04f + categoryButtons.Count * 0.03f, UiMotion.Rise * 0.5f);
            RevealRows(0.1f);
            UiMotion.Reveal(detailText.gameObject, 0.12f, UiMotion.Rise * 0.5f);
        }

        private void RevealRows(float delay) =>
            UiMotion.Stagger(rowButtons, delay, UiMotion.Rise * 0.5f, UiMotion.Base, 0.025f);

        void Update()
        {
            if (!open) return;
            if (Time.frameCount == GameState.MenuTransitionFrame) return;

            if (GameInput.CancelDown)
            {
                GameplayActions.TryApply(this, GameplayAction.Cancel());
                return;
            }
            if (InProcess) { UpdateProcess(); return; }
            UpdateWitnessKeys();
            if (Input.GetKeyDown(KeyCode.UpArrow)) GameplayActions.TryApply(this, GameplayAction.Navigate(-1));
            else if (Input.GetKeyDown(KeyCode.DownArrow)) GameplayActions.TryApply(this, GameplayAction.Navigate(1));
            // Left/Right step through the categories, so the whole bench works
            // without a mouse (letters and digits go to the search box).
            else if (Input.GetKeyDown(KeyCode.LeftArrow)) GameplayActions.TryApply(this, GameplayAction.Choose(CategoryStep(-1)));
            else if (Input.GetKeyDown(KeyCode.RightArrow)) GameplayActions.TryApply(this, GameplayAction.Choose(CategoryStep(1)));

            bool submitted = false;
            foreach (char c in Input.inputString)
            {
                if (c == '\b') GameplayActions.TryApply(this, GameplayAction.Backspace());
                else if (c == '\n' || c == '\r')
                {
                    GameplayActions.TryApply(this, GameplayAction.Submit());
                    submitted = true;
                    break;
                }
                else if (GameInput.IsTypedChar(c)) GameplayActions.TryApply(this, GameplayAction.Append(c.ToString()));
            }
            // Some browsers report Return as a key transition without a newline
            // in Input.inputString; submit on the key too, without double-firing.
            if (!submitted && (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)))
                GameplayActions.TryApply(this, GameplayAction.Submit());
        }

        private int CategoryStep(int delta)
        {
            // The witness phone is one more stop after the last category.
            int count = PhoneImage.Categories.Length + 1;
            int current = witnessMode ? WitnessSourceIndex : System.Array.IndexOf(PhoneImage.Categories, category);
            return ((current + delta) % count + count) % count;
        }

        public bool TryApply(GameplayAction action, GameObject actor)
        {
            if (!open) return false;
            if (InProcess) return TryApplyProcess(action);
            if (action.Kind == GameplayActionKind.Submit && AdvanceToNextCase()) return true;
            if (witnessMode && TryApplyWitness(action)) return true;

            switch (action.Kind)
            {
                case GameplayActionKind.Choose:
                    if (action.Index == WitnessSourceIndex)
                    {
                        bool entering = !witnessMode;
                        witnessMode = true;
                        witnessSelected = -1;
                        RefreshList(keepSelection: false);
                        if (entering) RevealRows(0f);
                        if (Sfx.Instance != null) Sfx.Instance.PlayClick();
                        return true;
                    }
                    if (action.Index < 0 || action.Index >= PhoneImage.Categories.Length) return false;
                    bool switched = witnessMode || category != PhoneImage.Categories[action.Index];
                    witnessMode = false;
                    category = PhoneImage.Categories[action.Index];
                    selected = -1;
                    RefreshList(keepSelection: false);
                    if (switched) RevealRows(0f);
                    if (Sfx.Instance != null) Sfx.Instance.PlayClick();
                    return true;
                case GameplayActionKind.Select:
                    if (action.Index < 0 || action.Index >= visible.Count) return false;
                    selected = action.Index;
                    RefreshList(keepSelection: true);
                    return true;
                case GameplayActionKind.Navigate:
                    if (visible.Count == 0) return false;
                    selected = selected < 0
                        ? (action.Index > 0 ? 0 : visible.Count - 1)
                        : Mathf.Clamp(selected + action.Index, 0, visible.Count - 1);
                    RefreshList(keepSelection: true);
                    return true;
                case GameplayActionKind.AppendText:
                case GameplayActionKind.PasteText:
                    if (string.IsNullOrEmpty(action.Text)) return false;
                    foreach (char c in action.Text)
                        if (!char.IsControl(c) && filter.Length < MaxFilter) filter += c;
                    RefreshList(keepSelection: true);
                    return true;
                case GameplayActionKind.Backspace:
                    if (filter.Length > 0) filter = filter.Substring(0, filter.Length - 1);
                    RefreshList(keepSelection: true);
                    return true;
                case GameplayActionKind.ClearText:
                    filter = "";
                    RefreshList(keepSelection: true);
                    return true;
                case GameplayActionKind.Submit:
                    TagSelected();
                    return true;
                case GameplayActionKind.Toggle:
                    ShowHint();
                    return true;
                case GameplayActionKind.Cancel:
                    Close();
                    return true;
                default:
                    return false;
            }
        }

        private void Close()
        {
            open = false;
            nextCaseSource = null;
            if (card != null) card.SetActive(false);
            modal?.Close();
            modal = null;
        }

        // ---- Tagging -----------------------------------------------------------

        private void TagSelected()
        {
            PhoneArtifact artifact = SelectedArtifact;
            CaseQuestion q = activeCase.Current;
            if (artifact == null)
            {
                SetFeedback("Select an item in the list first, then tag it.", Gold);
                return;
            }
            if (q == null)
            {
                SetFeedback("Case closed — nothing left to tag.", Gold);
                return;
            }
            if (artifact.Tagged)
            {
                SetFeedback("Already tagged as evidence. The question above needs a different item.", Gold);
                return;
            }

            Core.PlaytestMetrics.RecordAnswer("evidence_tag", artifact.id == q.artifactId, 0f, q.prompt,
                artifact.category + ":" + artifact.id);
            if (artifact.id == q.artifactId)
            {
                artifact.Tagged = true;
                int award = q.Award();
                if (Sfx.Instance != null) Sfx.Instance.PlayConfirm();
                InvestigationCase nextCase = PendingNextCase;
                string next = !activeCase.IsComplete
                    ? "  Next question is up top."
                    : nextCase != null
                        ? $"\n<color=#E5A823><b>CASE CLOSED.</b> Next case file: {Escape(nextCase.title)}. " +
                          "Press Enter or NEXT CASE to open it.</color>"
                        : "\n<color=#E5A823>" + (caseClosedNote ??
                            "<b>CASE CLOSED.</b> Every finding is tagged. Tab to step away.") + "</color>";
                SetAccent(Green);
                SetFeedback($"<color=#4CE087><b>TAGGED AS EVIDENCE</b>  +{award} points</color>{next}", Ink);
                activeCase.NotifyAnswered();
                RefreshList(keepSelection: true);
                UiMotion.Pulse(tagButton.transform, 0.04f);
                return;
            }

            // A wrong tag costs a little and teaches: say where to look instead
            // of just "wrong", the way a lead examiner would. Survey testers
            // found the matching unfair when they were stuck, so the second
            // miss shows the hint for free.
            q.WrongAttempts++;
            if (Sfx.Instance != null) Sfx.Instance.PlayDeny();
            PhoneArtifact answer = phone.Find(q.artifactId);
            bool otherList = answer != null && answer.category != artifact.category;
            string where;
            string note = q.WhyNot(artifact.id);
            if (note != null)
                where = " " + Escape(note);
            else if (q.WrongAttempts >= 2)
                where = otherList ? $" Look in <b>{PhoneImage.Label(answer.category)}</b>." : " Right list.";
            else if (otherList)
                where = $" The proof is in <b>{PhoneImage.Label(answer.category)}</b>.";
            else
                where = " Right list, different item. Compare each item's fields on the right with the question.";
            if (q.WrongAttempts >= 2)
                where += $"\n<color=#E5A823>Free hint:</color> {Escape(q.hint)}";
            SetAccent(Wrong);
            SetFeedback($"<color=#FF8866><b>That item does not prove it.</b></color>{where}", Ink);
            UiMotion.Shake(tagButton.GetComponent<RectTransform>());
        }

        private void ShowHint()
        {
            CaseQuestion q = activeCase.Current;
            if (q == null) { SetFeedback("Case closed — no hints needed.", Gold); return; }
            q.HintUsed = true;
            if (Sfx.Instance != null) Sfx.Instance.PlayClick();
            RefreshQuestion();
            SetAccent(Gold);
            SetFeedback($"<color=#E5A823>HINT (halves this question's points):</color> {Escape(q.hint)}", Ink);
        }

        // ---- Rendering -------------------------------------------------------------

        private void RefreshList(bool keepSelection)
        {
            PhoneArtifact keep = keepSelection ? SelectedArtifact : null;
            visible.Clear();
            visible.AddRange(phone.List(category, filter));
            selected = keep != null ? visible.IndexOf(keep) : -1;

            for (int i = 0; i < categoryButtons.Count; i++)
            {
                ArtifactCategory c = PhoneImage.Categories[i];
                int total = phone.CountIn(c);
                int hits = phone.CountIn(c, filter);
                string count = string.IsNullOrWhiteSpace(filter) ? $"{total}" : $"{hits}/{total}";
                bool active = !witnessMode && c == category;
                categoryButtons[i].GetComponentInChildren<TMP_Text>().text = PhoneImage.Label(c);
                categoryCounts[i].text = count;
                categoryCounts[i].color = active ? Green : Muted;
                categoryMarks[i].enabled = active;
                UiMotion.ColorTo(categoryButtons[i].GetComponent<Image>(), active ? CategoryActive : CategoryIdle);
            }

            RefreshWitnessSource();
            SetWitnessView(witnessMode);
            if (witnessMode)
            {
                RefreshWitnessList();
                RefreshFilter();
                RefreshQuestion();
                return;
            }

            listHeader.text = $"{PhoneImage.Label(category)}  <color=#607585>·</color>  " +
                $"<color=#D8ECF5>{visible.Count} ITEM{(visible.Count == 1 ? "" : "S")}</color>";
            for (int i = 0; i < rowButtons.Count; i++)
            {
                Button row = rowButtons[i];
                bool used = i < visible.Count;
                row.gameObject.SetActive(used);
                if (!used) continue;
                PhoneArtifact a = visible[i];
                string tag = a.Tagged ? "<color=#E5A823>[EVIDENCE]</color> " : "";
                row.GetComponentInChildren<TMP_Text>().text =
                    $"<color=#8FB8CC>{a.timestamp}</color><pos=28%>{tag}{Badges(a)}{Escape(a.title)}";
                UiMotion.ColorTo(row.GetComponent<Image>(), i == selected ? RowSelected
                    : a.Tagged ? RowTagged : i % 2 == 0 ? RowIdle : RowAlt);
                rowMarks[i].enabled = i == selected;
                rowMarks[i].color = Green;
            }
            if (visible.Count > MaxRows)
                listHeader.text += $"  <color=#E5A823>· SHOWING {MaxRows}, FILTER TO NARROW</color>";

            RefreshFilter();

            RefreshDetail();
            RefreshQuestion();
        }

        private void RefreshDetail()
        {
            PhoneArtifact a = SelectedArtifact;
            if (a != detailShown)
            {
                // A new item: its fields fade up rather than snapping in.
                detailShown = a;
                UiMotion.FadeIn(detailText, UiMotion.Fast);
            }
            if (a == null)
            {
                detailText.text = "<color=#607585>Select an item to see every field the tool recovered, " +
                    "and the file on the phone it came from.</color>";
                tagButton.interactable = PendingNextCase != null;
                return;
            }
            var sb = new StringBuilder();
            sb.Append("<b><size=135%>").Append(Escape(a.title)).Append("</size></b>\n");
            sb.Append("<size=85%><color=#8FB8CC>").Append(PhoneImage.Label(a.category)).Append("   ·   ")
              .Append(a.timestamp).Append("</color>");
            if (a.Tagged) sb.Append("   <color=#E5A823><b>[TAGGED AS EVIDENCE]</b></color>");
            sb.Append("</size>\n\n");
            sb.Append(Escape(a.summary)).Append("\n\n");
            sb.Append(SectionLabel("RECOVERED FIELDS"));
            for (int i = 0; i < a.fieldNames.Length; i++)
            {
                // Fields with a tooltip are underlined dots; hovering explains
                // what the field means and what to check in it.
                string name = Escape(a.fieldNames[i]);
                if (FieldTip(a.category, a.fieldNames[i]) != null)
                    name = $"<link=\"{a.fieldNames[i]}\"><u>{name}</u></link>";
                sb.Append(FieldLine(name, Escape(a.fieldValues[i]), "#5BC8FF"));
            }
            var findings = new StringBuilder();
            AppendPassFindings(findings, a);
            if (findings.Length > 0)
                sb.Append('\n').Append(SectionLabel("PROCESSING FINDINGS")).Append(findings);
            // Evidence information, as an examiner's tool shows under every record.
            // A zero-width space after each '/' lets a long path wrap at a folder.
            sb.Append('\n').Append(SectionLabel("EVIDENCE INFORMATION"))
              .Append(FieldLine("Source", Escape(a.sourcePath).Replace("/", "/\u200B"), "#5BC8FF"))
              .Append(FieldLine("Recovery", Escape(a.Recovery), "#5BC8FF"))
              .Append(FieldLine("Evidence", "#1  work phone of " + Escape(phone.owner), "#5BC8FF"));
            detailText.text = sb.ToString();
            tagButton.interactable = (!a.Tagged && !activeCase.IsComplete) || PendingNextCase != null;
        }

        /// <summary>Hover tooltips for record fields on the email and chat
        /// screens (survey: players asked what the fields mean). Null when
        /// a field has none.</summary>
        public static string FieldTip(ArtifactCategory category, string field)
        {
            if (category != ArtifactCategory.Email && category != ArtifactCategory.Chats &&
                category != ArtifactCategory.Messages)
                return null;
            switch (field)
            {
                case "From":
                    return category == ArtifactCategory.Email
                        ? "<b>From</b>: the sender's address. Check the part after the @: real staff mail comes from cyverse.edu."
                        : "<b>From</b>: who sent it. A name is easy to fake; check whether the account is someone you know.";
                case "To": return "<b>To</b>: who received it. A message to everyone (all@) is less targeted than one sent only to this phone's owner.";
                case "Link": return "<b>Link</b>: the web address in the message. Compare the domain with the real organization's site before trusting it.";
                case "Direction": return "<b>Direction</b>: Received came in to this phone; Sent went out from it, so the owner wrote it.";
                case "App": return "<b>App</b>: which app stored the chat. The tool reads each app's own database on the phone copy.";
                case "Read": return "<b>Read</b>: whether the owner opened it. A read lure means they saw it.";
                case "Attachments": return "<b>Attachments</b>: files sent with the message. Match the names with records in PHOTOS.";
                case "Note": return "<b>Note</b>: something the tool noticed while recovering this record.";
                case "Display name": return "<b>Display name</b>: the name shown in chats. Anyone can pick any display name.";
                case "Account": return "<b>Account</b>: the real address behind the display name. A free outside account is not company IT.";
                case "In CyVerse directory": return "<b>In CyVerse directory</b>: whether the company's staff list knows this account. Real IT staff are listed.";
                case "Account created": return "<b>Account created</b>: when the account first appeared. A brand-new \"IT\" account is a warning sign.";
                case "Last seen from IP": return "<b>Last seen from IP</b>: the internet address the account last used. Match it with addresses in NETWORK.";
                default: return null;
            }
        }

        private static string SectionLabel(string label) =>
            $"<size=75%><color=#607585><b><cspace=3>{label}</cspace></b></color></size>\n";

        /// <summary>One "name  value" line with a hanging indent, so a long
        /// value wraps under itself instead of under the field name.</summary>
        private static string FieldLine(string name, string value, string nameColor) =>
            $"<color={nameColor}>{name}</color><indent=31%>{value}</indent>\n";

        private void RefreshQuestion()
        {
            CaseQuestion q = activeCase.Current;
            if (q != questionShown)
            {
                if (questionShown != null) UiMotion.Reveal(questionText.gameObject, 0.05f, UiMotion.Rise * 0.5f);
                questionShown = q;
            }
            questionText.text = q == null
                ? "<size=70%><color=#E5A823><b><cspace=3>CASE CLOSED</cspace></b></color></size>\n<b>All findings tagged.</b>"
                : $"<size=70%><color=#E5A823><b><cspace=3>QUESTION {activeCase.CurrentIndex + 1} OF {activeCase.questions.Length}</cspace></b></color></size>\n" +
                  $"<b>{Escape(q.prompt)}</b>";

            var meta = new StringBuilder("<color=#B8CCD6>");
            for (int i = 0; i < activeCase.questions.Length; i++)
                meta.Append(activeCase.questions[i].Answered ? "<color=#4CE087>■</color>" : "□").Append(' ');
            meta.Append($"</color>   <color=#E5A823><b>SCORE {ScoreSystem.Score}</b></color>");
            questionMeta.text = meta.ToString();
            hintButton.interactable = q != null;
            if (tagLabel != null) tagLabel.text = PendingNextCase != null ? NextCaseLabel : TagLabel;
        }

        private void LateUpdate()
        {
            // Keep the filter caret blinking without rebuilding the list.
            if (open) RefreshFilter();
        }

        private void RefreshFilter()
        {
            if (filterText == null) return;
            bool caretOn = Mathf.Sin(Time.unscaledTime * 6f) > 0f;
            // Called every frame for the caret: skip the TMP mesh rebuild
            // unless the caret flipped or the filter changed.
            if (caretOn == filterCaretShown && filter == filterShown) return;
            filterCaretShown = caretOn;
            filterShown = filter;
            filterText.text = $"<color=#8FB8CC><b>SEARCH</b></color>   {Escape(filter)}" +
                // The caret blinks by alpha so the placeholder never shifts.
                (caretOn ? "<color=#4CE087>_</color>" : "<color=#4CE08700>_</color>") +
                (filter.Length == 0 ? "<color=#607585>   type to search every field</color>" : "");
        }

        private void SetFeedback(string text, Color color)
        {
            if (feedbackText == null) return;
            if (feedbackText.text != text) UiMotion.FadeIn(feedbackText, UiMotion.Base);
            feedbackText.text = text;
            feedbackText.color = color;
        }

        private void SetAccent(Color color)
        {
            UiMotion.ColorTo(feedbackEdge, color, UiMotion.Base);
        }

        private static void Toast(string message)
        {
            if (HudUI.Instance != null) HudUI.Instance.ShowToast(message, new Color(1f, 0.55f, 0.4f));
        }

        private static string Escape(string s) => string.IsNullOrEmpty(s)
            ? ""
            : s.Replace("<", "‹").Replace(">", "›");

        // ---- Construction ----------------------------------------------------

        private void Build()
        {
            if (HudUI.Instance == null) return;
            ModalSession.EnsureEventSystem();

            card = new GameObject("EvidenceExplorer", typeof(RectTransform), typeof(Image));
            card.transform.SetParent(HudUI.Instance.Canvas.transform, false);
            // Stretch inside safe margins so it stays usable in a non-maximized
            // WebGL canvas instead of assuming a fixed pixel size.
            // Kept below the HUD score and clear of the HUD ring.
            Place(card.GetComponent<RectTransform>(), 0.05f, 0.035f, 0.95f, 0.905f, 0f);
            HudUI.StylePanel(card, new Color(0.008f, 0.022f, 0.032f, 0.985f), Green);
            Transform root = card.transform;

            // Title bar: app badge, what is open, close.
            Band(root, "TitleBar", new Color(0.03f, 0.065f, 0.08f, 1f), 0f, 0.935f, 1f, 0.994f, false);
            Image badge = Band(root, "AppBadge", new Color(0.08f, 0.30f, 0.17f, 1f), 0.012f, 0.945f, 0.118f, 0.985f, false);
            TMP_Text badgeText = MakeText(badge.transform, "Label", 15, TextAlignmentOptions.Center);
            badgeText.text = "<b><cspace=2>CY FORENSICS</cspace></b>";
            badgeText.color = Green;
            badgeText.enableWordWrapping = false;
            Place(badgeText.rectTransform, 0f, 0f, 1f, 1f, 0f);

            titleText = MakeText(root, "Title", 25, TextAlignmentOptions.MidlineLeft);
            titleText.fontStyle = FontStyles.Bold;
            titleText.color = Ink;
            titleText.characterSpacing = 1.5f;
            titleText.overflowMode = TextOverflowModes.Ellipsis;
            titleText.enableWordWrapping = false;
            Place(titleText.rectTransform, 0.128f, 0.937f, 0.86f, 0.992f, 4f);

            Button close = MakeButton("Close", root, "<b>TAB</b>   CLOSE", new Color(0.09f, 0.14f, 0.16f));
            Place(close.GetComponent<RectTransform>(), 0.88f, 0.944f, 0.988f, 0.986f, 0f);
            close.GetComponentInChildren<TMP_Text>().alignment = TextAlignmentOptions.Center;
            close.GetComponentInChildren<TMP_Text>().fontSize = 17;
            AddBorder(close.gameObject);
            UiMotion.AddPress(close);
            close.onClick.AddListener(() => GameplayActions.TryApply(this, GameplayAction.Cancel()));

            BuildProcess(root);

            examineRoot = new GameObject("Examine", typeof(RectTransform));
            examineRoot.transform.SetParent(root, false);
            Place(examineRoot.GetComponent<RectTransform>(), 0f, 0f, 1f, 1f, 0f);
            root = examineRoot.transform;

            // Evidence source strip.
            Image sourceBand = Band(root, "SourceBar", Pane, 0.012f, 0.893f, 0.988f, 0.93f, true);
            sourceText = MakeText(sourceBand.transform, "Source", 19, TextAlignmentOptions.MidlineLeft);
            sourceText.enableWordWrapping = false;
            sourceText.overflowMode = TextOverflowModes.Ellipsis;
            Place(sourceText.rectTransform, 0f, 0f, 1f, 1f, 0f);
            Inset(sourceText.rectTransform, 14f, 0f);

            // The case question, in a banner with a gold edge.
            Image questionBand = Band(root, "QuestionBar", new Color(0.06f, 0.055f, 0.025f, 1f),
                0.012f, ColumnsTop + 0.012f, 0.988f, 0.884f, true);
            Edge(questionBand.transform, Gold, 6f);
            questionText = MakeText(questionBand.transform, "Question", 24, TextAlignmentOptions.MidlineLeft);
            // A long two-line question shrinks a little rather than clipping.
            questionText.enableAutoSizing = true;
            questionText.fontSizeMin = 18;
            questionText.fontSizeMax = 24;
            questionText.lineSpacing = 4f;
            questionText.paragraphSpacing = 10f;
            Place(questionText.rectTransform, 0f, 0f, 1f, 1f, 0f);
            questionText.rectTransform.offsetMin = new Vector2(24f, 10f);
            questionText.rectTransform.offsetMax = new Vector2(-24f, -10f);
            // Answered pips and the score, on the label line at the right.
            questionMeta = MakeText(questionBand.transform, "Progress", 18, TextAlignmentOptions.TopRight);
            questionMeta.enableWordWrapping = false;
            Place(questionMeta.rectTransform, 0.6f, 0f, 1f, 1f, 0f);
            questionMeta.rectTransform.offsetMin = new Vector2(0f, 8f);
            questionMeta.rectTransform.offsetMax = new Vector2(-24f, -16f);

            // Left pane: one button per artifact category, with its count.
            Pane3(root, "CategoryPane", 0.012f, 0.205f, out _).text = "ARTIFACT CATEGORIES";
            float categoriesTop = ColumnsTop - PaneHeaderH - 0.008f;
            for (int i = 0; i < PhoneImage.Categories.Length; i++)
            {
                int captured = i;
                Button b = MakeButton("Category_" + i, root, PhoneImage.Label(PhoneImage.Categories[i]), CategoryIdle);
                float top = categoriesTop - i * CategoryStepY;
                Place(b.GetComponent<RectTransform>(), 0.018f, top - CategoryHeight, 0.199f, top, 0f);
                TMP_Text label = b.GetComponentInChildren<TMP_Text>();
                label.fontSize = 21;
                label.fontStyle = FontStyles.Bold;
                label.rectTransform.offsetMax = new Vector2(-54f, -2f);
                TMP_Text count = MakeText(b.transform, "Count", 20, TextAlignmentOptions.MidlineRight);
                count.enableWordWrapping = false;
                Place(count.rectTransform, 0.6f, 0f, 1f, 1f, 0f);
                Inset(count.rectTransform, 0f, 12f);
                categoryCounts.Add(count);
                categoryMarks.Add(Edge(b.transform, Green, 5f));
                b.onClick.AddListener(() => GameplayActions.TryApply(this, GameplayAction.Choose(captured)));
                UiMotion.AddPress(b, row: true);
                categoryButtons.Add(b);
            }
            BuildWitnessSource(root,
                categoriesTop - (PhoneImage.Categories.Length - 1) * CategoryStepY - CategoryHeight - 0.03f);

            // Middle pane: search box, column header, rows.
            listHeader = Pane3(root, "ListPane", 0.213f, 0.557f, out _);
            listHeader.richText = true;

            Image filterBox = Band(root, "FilterBox", new Color(0.012f, 0.03f, 0.04f, 1f),
                0.219f, ColumnsTop - PaneHeaderH - 0.068f, 0.551f, ColumnsTop - PaneHeaderH - 0.008f, true);
            filterText = MakeText(filterBox.transform, "Filter", 22, TextAlignmentOptions.MidlineLeft);
            filterText.enableWordWrapping = false;
            filterText.overflowMode = TextOverflowModes.Ellipsis;
            Place(filterText.rectTransform, 0f, 0f, 1f, 1f, 0f);
            Inset(filterText.rectTransform, 14f, 10f);

            float rowsTop = ColumnsTop - PaneHeaderH - 0.11f;
            TMP_Text columns = columnsText = MakeText(root, "Columns", 15, TextAlignmentOptions.MidlineLeft);
            columns.text = "<b><cspace=3><color=#607585>TIME<pos=28%>ITEM</color></cspace></b>";
            columns.enableWordWrapping = false;
            Place(columns.rectTransform, 0.219f, rowsTop + 0.002f, 0.551f, rowsTop + 0.034f, 0f);
            Inset(columns.rectTransform, 16f, 10f);

            for (int i = 0; i < MaxRows; i++)
            {
                int captured = i;
                Button row = MakeButton("Row_" + i, root, "", RowIdle);
                float top = rowsTop - i * 0.0485f;
                Place(row.GetComponent<RectTransform>(), 0.219f, top - 0.046f, 0.551f, top, 0f);
                TMP_Text label = row.GetComponentInChildren<TMP_Text>();
                label.fontSize = 22;
                label.enableAutoSizing = true;
                label.fontSizeMin = 15;
                label.fontSizeMax = 22;
                label.richText = true;
                rowMarks.Add(Edge(row.transform, Green, 4f));
                row.onClick.AddListener(() => GameplayActions.TryApply(this, GameplayAction.Select(captured, 0)));
                UiMotion.AddPress(row, row: true);
                rowButtons.Add(row);
            }

            // Right pane: every field of the selected artifact, then the actions.
            detailPaneTitle = Pane3(root, "DetailPane", 0.565f, 0.988f, out _);
            detailPaneTitle.text = "ARTIFACT DETAILS";
            // The key legend lives in the pane header so feedback never
            // pushes it off screen.
            TMP_Text keys = keyLegend = MakeText(root, "KeyLegend", 14, TextAlignmentOptions.MidlineRight);
            keys.text = "<color=#8FB8CC>←/→ CATEGORY · UP/DOWN ITEM · TYPE TO SEARCH · ENTER TAG</color>";
            keys.enableWordWrapping = false;
            Place(keys.rectTransform, 0.565f, ColumnsTop - PaneHeaderH, 0.988f, ColumnsTop, 0f);
            Inset(keys.rectTransform, 250f, 14f);
            detailText = MakeText(root, "Detail", 20, TextAlignmentOptions.TopLeft);
            // Long records (several fields plus findings) shrink to fit
            // instead of losing their last lines under the buttons.
            detailText.enableAutoSizing = true;
            detailText.fontSizeMin = 15;
            detailText.fontSizeMax = 23;
            detailText.lineSpacing = 6f;
            detailText.overflowMode = TextOverflowModes.Ellipsis;
            Place(detailText.rectTransform, 0.565f, ColumnsBottom + 0.1f, 0.988f, ColumnsTop - PaneHeaderH, 0f);
            Inset(detailText.rectTransform, 20f, 18f);
            detailText.rectTransform.offsetMax = new Vector2(-18f, -14f);
            HoverTip.AttachLinks(detailText, id =>
                detailShown != null ? FieldTip(detailShown.category, id) : null);

            tagButton = MakeButton("TagButton", root, TagLabel, new Color(0.10f, 0.40f, 0.22f));
            tagLabel = tagButton.GetComponentInChildren<TMP_Text>();
            Place(tagButton.GetComponent<RectTransform>(), 0.573f, ColumnsBottom + 0.012f, 0.80f, ColumnsBottom + 0.088f, 0f);
            tagButton.GetComponentInChildren<TMP_Text>().alignment = TextAlignmentOptions.Center;
            Edge(tagButton.transform, Green, 4f);

            tagButton.onClick.AddListener(() => GameplayActions.TryApply(this, GameplayAction.Submit()));
            UiMotion.AddPress(tagButton);

            hintButton = MakeButton("HintButton", root, "<b>HINT</b>   <size=16><color=#E8C878>HALF POINTS</color></size>",
                new Color(0.25f, 0.19f, 0.05f));
            Place(hintButton.GetComponent<RectTransform>(), 0.81f, ColumnsBottom + 0.012f, 0.98f, ColumnsBottom + 0.088f, 0f);
            hintButton.GetComponentInChildren<TMP_Text>().alignment = TextAlignmentOptions.Center;
            hintButton.onClick.AddListener(() => GameplayActions.TryApply(this, GameplayAction.Toggle()));
            UiMotion.AddPress(hintButton);

            BuildWitnessPane(root);

            feedbackText = MakeStatusBar(root, "Feedback", out feedbackEdge);

            card.SetActive(false);
        }

        // Top and bottom edges of the three columns, and the height of a pane's
        // header strip, as fractions of the card height.
        private const float ColumnsTop = 0.742f;
        private const float ColumnsBottom = 0.1f;
        private const float PaneHeaderH = 0.042f;
        // Category buttons, spaced so the OTHER SOURCES entry fits under them.
        private const float CategoryStepY = 0.062f;
        private const float CategoryHeight = 0.055f;

        /// <summary>A bordered pane from ColumnsTop to ColumnsBottom with a header
        /// strip; returns the header's label.</summary>
        private static TMP_Text Pane3(Transform root, string name, float xMin, float xMax, out Image pane)
        {
            pane = Band(root, name, Pane, xMin, ColumnsBottom, xMax, ColumnsTop, true);
            return PaneTitle(root, name + "Header", xMin, ColumnsTop - PaneHeaderH, xMax, ColumnsTop);
        }

        private static TMP_Text PaneTitle(Transform root, string name, float xMin, float yMin, float xMax, float yMax)
        {
            Image header = Band(root, name, PaneHeader, xMin, yMin, xMax, yMax, false);
            TMP_Text label = MakeText(header.transform, "Label", 16, TextAlignmentOptions.MidlineLeft);
            label.fontStyle = FontStyles.Bold;
            label.color = Muted;
            label.characterSpacing = 5f;
            label.enableWordWrapping = false;
            label.overflowMode = TextOverflowModes.Ellipsis;
            Place(label.rectTransform, 0f, 0f, 1f, 1f, 0f);
            Inset(label.rectTransform, 16f, 10f);
            return label;
        }

        /// <summary>The feedback line along the bottom of the card, shared by
        /// Process and Examine.</summary>
        private static TMP_Text MakeStatusBar(Transform root, string name, out Image accent)
        {
            Image bar = Band(root, name + "Bar", new Color(0.03f, 0.06f, 0.075f, 1f), 0.012f, 0.016f, 0.988f, 0.088f, true);
            accent = Edge(bar.transform, Cyan, 6f);
            TMP_Text text = MakeText(bar.transform, name, 22, TextAlignmentOptions.MidlineLeft);
            // Long feedback shrinks to fit the bar instead of losing a line.
            text.enableAutoSizing = true;
            text.fontSizeMin = 16;
            text.fontSizeMax = 22;
            Place(text.rectTransform, 0f, 0f, 1f, 1f, 0f);
            Inset(text.rectTransform, 24f, 16f);
            return text;
        }

        /// <summary>A plain coloured rect at a fraction of its parent, optionally
        /// with a thin border.</summary>
        private static Image Band(Transform parent, string name, Color color,
            float xMin, float yMin, float xMax, float yMax, bool border)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            Image image = go.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            Place(image.rectTransform, xMin, yMin, xMax, yMax, 0f);
            if (border) AddBorder(go);
            return image;
        }

        private static void AddBorder(GameObject go)
        {
            var outline = go.AddComponent<Outline>();
            outline.effectColor = Line;
            outline.effectDistance = new Vector2(1.5f, 1.5f);
        }

        /// <summary>An accent bar down the left edge of <paramref name="parent"/>.</summary>
        private static Image Edge(Transform parent, Color color, float width)
        {
            var go = new GameObject("Edge", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = new Vector2(width, 0f);
            Image image = go.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        /// <summary>Pad a stretched rect horizontally by <paramref name="left"/>
        /// and <paramref name="right"/> pixels.</summary>
        private static void Inset(RectTransform rt, float left, float right)
        {
            rt.offsetMin = new Vector2(left, rt.offsetMin.y);
            rt.offsetMax = new Vector2(-right, rt.offsetMax.y);
        }

        /// <summary>Anchor a rect to a fraction of its parent, inset by
        /// <paramref name="pad"/> pixels, so the layout scales with the canvas.</summary>
        private static void Place(RectTransform rt, float xMin, float yMin, float xMax, float yMax, float pad)
        {
            rt.anchorMin = new Vector2(xMin, yMin);
            rt.anchorMax = new Vector2(xMax, yMax);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(pad, pad);
            rt.offsetMax = new Vector2(-pad, -pad);
        }

        private static Button MakeButton(string name, Transform parent, string label, Color background)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = background;
            Button button = go.GetComponent<Button>();
            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(0.74f, 1f, 0.82f);
            colors.pressedColor = new Color(0.55f, 0.85f, 0.66f);
            colors.disabledColor = new Color(0.45f, 0.45f, 0.45f, 0.6f);
            button.colors = colors;

            TMP_Text text = MakeText(go.transform, "Label", 21, TextAlignmentOptions.MidlineLeft);
            text.text = label;
            text.color = Color.white;
            text.overflowMode = TextOverflowModes.Ellipsis;
            text.enableWordWrapping = false;
            Place(text.rectTransform, 0f, 0f, 1f, 1f, 0f);
            text.rectTransform.offsetMin = new Vector2(14f, 2f);
            text.rectTransform.offsetMax = new Vector2(-10f, -2f);
            return button;
        }

        private static TMP_Text MakeText(Transform parent, string name, int size, TextAlignmentOptions alignment)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<TextMeshProUGUI>();
            t.font = TMP_Settings.defaultFontAsset;
            t.fontSize = size;
            t.alignment = alignment;
            t.color = Ink;
            t.richText = true;
            t.enableWordWrapping = true;
            t.overflowMode = TextOverflowModes.Truncate;
            t.raycastTarget = false;
            return t;
        }
    }
}
