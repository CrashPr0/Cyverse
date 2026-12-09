using System;
using UnityEngine;
using UnityEngine.UI;
using Cyverse.Audio;
using Cyverse.Core;
using Cyverse.Settings;

namespace Cyverse.UI
{
    /// <summary>
    /// Title screen shown before the level begins, in the Signal look: a left
    /// column with the title, callsign field and Start button, the four level
    /// cards and key hints, over a dimmed scene. Movement and
    /// interaction are held by a title modal until dismissed, then the
    /// provided callback starts the intro. Esc still opens Settings on top.
    /// </summary>
    public class MainMenu : MonoBehaviour
    {
        public static MainMenu Instance { get; private set; }

        /// <summary>True while the title screen is up (read by ControlsOverlay).</summary>
        public static bool Active { get; private set; }

        private GameObject panel;
        private Text callsignText;
        // The rail runs from the left edge past the 840-wide column at x = 120.
        private const float RailWidth = 1080f;
        private const float RailAlpha = 0.82f;
        private const string DefaultHelper =
            "Type to change it. Progress resets when the page reloads, so play in one sitting.";
        private Text subtitleText, blurbText, noteText, startLabel;
        private Action onBegin;

        private string callsignBuffer;
        private bool callsignTouched;
        private ModalSession.Lease modal;

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(this); return; }
            Instance = this;
            Active = false;
        }

        /// <summary>Shows the title screen. The optional strings let the Hub
        /// use it as the game's opening screen; omitted, it keeps Level 0's
        /// original onboarding wording.</summary>
        public void Show(Action begin, string subtitle = null, string blurb = null,
            string prompt = null, string note = null)
        {
            if (panel == null) Build();
            if (panel != null)
            {
                if (subtitle != null && subtitleText != null) subtitleText.text = subtitle;
                if (blurb != null && blurbText != null) blurbText.text = blurb;
                if (noteText != null)
                    noteText.text = string.IsNullOrEmpty(note) ? DefaultHelper : note;
                if (startLabel != null) startLabel.text = StartLabelFrom(prompt);
            }
            if (panel == null)
            {
                // A HUD-less diagnostic scene cannot display the title. It
                // should continue its flow instead of retaining a dead modal.
                begin?.Invoke();
                return;
            }
            // Release the pointer while the title is up: a locked (or lock-pending)
            // cursor turns the first browser click into a pointer-lock grab, so the
            // Start button would never see it. Closing the lease restores the lock.
            if (!ModalSession.TryOpen(this, ModalSession.Channel.Title, out modal,
                    releaseCursor: true)) return;
            onBegin = begin;

            // Pre-fill from the last session (or the script's default), but
            // typing anything replaces it entirely rather than editing in place.
            callsignBuffer = string.IsNullOrEmpty(PlayerIdentity.SavedRaw)
                ? PlayerIdentity.DefaultCallsign
                : PlayerIdentity.SavedRaw;
            callsignTouched = false;
            RefreshCallsignLabel();

            panel.transform.SetAsLastSibling(); // above the rest of the HUD
            panel.SetActive(true);
            Active = true;

            // The backdrop fades up, then the lines arrive top to bottom.
            UiMotion.FadeIn(panel, UiMotion.Slow);
            float delay = 0.08f;
            foreach (Transform line in panel.transform)
            {
                if (line.name == "Rail") continue; // the backing fades with the panel
                UiMotion.Reveal(line.gameObject, delay, UiMotion.Rise, UiMotion.Slow);
                delay += UiMotion.Step * 1.5f;
            }
        }

        /// <summary>The prompt without a leading "[ KEY ]" hint ("[ ENTER ]  Start" is
        /// "Start"); "Start" when nothing is left.</summary>
        private static string StartLabelFrom(string prompt)
        {
            string text = prompt == null ? "" : prompt.Trim();
            if (text.StartsWith("["))
            {
                int close = text.IndexOf(']');
                if (close >= 0) text = text.Substring(close + 1).Trim();
            }
            return text.Length == 0 ? "Start" : text;
        }

        void Update()
        {
            if (!Active || GameState.MenuOpen) return;

            // The player controller's Start() locks the pointer, and it can run
            // after the title opened. Unity UI ignores a locked pointer, so keep
            // it free while the title shows; the controller re-locks on the
            // first click once play begins.
            if (Cursor.lockState != CursorLockMode.None || !Cursor.visible)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }

            HandleCallsignInput();

            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
                Dismiss();
        }

        /// <summary>Simple keyboard line-editor (no InputField/EventSystem needed,
        /// consistent with the rest of the game's keyboard-only UI). The first
        /// keystroke clears the pre-filled default rather than appending to it.</summary>
        private void HandleCallsignInput()
        {
            bool changed = false;
            foreach (char c in Input.inputString)
            {
                if (c == '\b')
                {
                    if (!callsignTouched) { callsignBuffer = ""; callsignTouched = true; }
                    else if (callsignBuffer.Length > 0)
                        callsignBuffer = callsignBuffer.Substring(0, callsignBuffer.Length - 1);
                    changed = true;
                }
                else if (char.IsLetterOrDigit(c) || c == '-' || c == '_')
                {
                    if (!callsignTouched) { callsignBuffer = ""; callsignTouched = true; }
                    if (callsignBuffer.Length < 12) callsignBuffer += char.ToUpperInvariant(c);
                    changed = true;
                }
            }
            if (changed && Sfx.Instance != null) Sfx.Instance.PlayClick();
            RefreshCallsignLabel();
        }

        private void RefreshCallsignLabel()
        {
            if (callsignText == null) return;
            string shown = string.IsNullOrEmpty(callsignBuffer) ? "" : callsignBuffer;
            bool blinkOn = AccessibilitySettings.ReduceMotion || Mathf.Sin(Time.unscaledTime * 6f) > 0f;
            callsignText.text = shown + (blinkOn ? "_" : " ");
        }

        private void Dismiss()
        {
            string chosen = callsignTouched ? callsignBuffer : PlayerIdentity.SavedRaw;
            PlayerIdentity.Callsign = string.IsNullOrEmpty(chosen)
                ? PlayerIdentity.DefaultCallsign
                : chosen;

            Active = false;
            modal?.Close();
            modal = null;
            panel.SetActive(false);
            if (Sfx.Instance != null) Sfx.Instance.PlayConfirm();
            var cb = onBegin;
            onBegin = null;
            cb?.Invoke();
        }

        private void OnDestroy()
        {
            modal?.Close();
            modal = null;
            Active = false;
            if (Instance == this) Instance = null;
        }

        private void Build()
        {
            if (HudUI.Instance == null) return;

            panel = new GameObject("TitleScreen", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(HudUI.Instance.Canvas.transform, false);
            var prt = panel.GetComponent<RectTransform>();
            prt.anchorMin = Vector2.zero;
            prt.anchorMax = Vector2.one;
            prt.offsetMin = Vector2.zero;
            prt.offsetMax = Vector2.zero;
            // The live 3D scene sits behind the title, so dim it at the modal
            // strength and back the text column with a near-opaque rail; at 55%
            // the hub's status-board text read through the column.
            Color ground = UiTheme.Ground;
            ground.a = UiTheme.DimAlpha;
            panel.GetComponent<Image>().color = ground;

            var rail = new GameObject("Rail", typeof(RectTransform), typeof(Image));
            rail.transform.SetParent(panel.transform, false);
            var rrt = (RectTransform)rail.transform;
            rrt.anchorMin = Vector2.zero;
            rrt.anchorMax = new Vector2(0f, 1f);
            rrt.pivot = new Vector2(0f, 0.5f);
            rrt.sizeDelta = new Vector2(RailWidth, 0f);
            Color railColor = UiTheme.Ground;
            railColor.a = RailAlpha;
            var railImage = rail.GetComponent<Image>();
            railImage.color = railColor;
            railImage.raycastTarget = false;
            var edge = new GameObject("Border_R", typeof(RectTransform), typeof(Image));
            edge.transform.SetParent(rail.transform, false);
            var ert = (RectTransform)edge.transform;
            ert.anchorMin = new Vector2(1f, 0f);
            ert.anchorMax = Vector2.one;
            ert.pivot = new Vector2(1f, 0.5f);
            ert.sizeDelta = new Vector2(1.5f, 0f);
            var edgeImage = edge.GetComponent<Image>();
            edgeImage.color = UiTheme.Hairline;
            edgeImage.raycastTarget = false;

            // Left column, vertically centred; the layout sizes it to its content.
            var column = new GameObject("Column", typeof(RectTransform), typeof(VerticalLayoutGroup),
                typeof(ContentSizeFitter));
            column.transform.SetParent(panel.transform, false);
            var crt = (RectTransform)column.transform;
            crt.anchorMin = crt.anchorMax = new Vector2(0f, 0.5f);
            crt.pivot = new Vector2(0f, 0.5f);
            crt.anchoredPosition = new Vector2(120f, 0f);
            crt.sizeDelta = new Vector2(840f, 0f);
            var vlg = column.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = UiTheme.Unit;
            vlg.childControlWidth = vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            column.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            Transform col = column.transform;
            // The logo is the one place above the type scale: Display x1.5.
            var title = UiKit.Label(col, "Title", "Cy<color=#" + ColorUtility.ToHtmlStringRGB(UiTheme.Action) + ">Verse</color>",
                UiTheme.TextRole.Display, TextAnchor.MiddleLeft);
            title.fontSize = Mathf.RoundToInt(UiTheme.Size(UiTheme.TextRole.Display) * 1.5f);

            subtitleText = ColumnLabel(col, "Subtitle", "Orientation",
                UiTheme.TextRole.BodyStrong, UiTheme.Info);
            blurbText = ColumnLabel(col, "Blurb",
                "Learn Identification & Access Management, the CIA Triad,\nand the NICE workforce roles — then authenticate to join CyVerse.",
                UiTheme.TextRole.Body, new Color32(0xC5, 0xD0, 0xE0, 0xFF));

            Spacer(col, UiTheme.Unit);
            ColumnLabel(col, "CallsignLabel", "YOUR CALLSIGN", UiTheme.TextRole.Label, UiTheme.TextSecondary);

            // Callsign field (Action border, the focused look) beside the Start button.
            var row = new GameObject("CallsignRow", typeof(RectTransform), typeof(HorizontalLayoutGroup),
                typeof(LayoutElement));
            row.transform.SetParent(col, false);
            var hlg = row.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = UiTheme.Unit;
            hlg.childControlWidth = hlg.childControlHeight = true;
            hlg.childForceExpandWidth = hlg.childForceExpandHeight = false;
            row.GetComponent<LayoutElement>().preferredHeight = 78f;

            Image box = UiKit.Panel(row.transform, "CallsignBox", 1f);
            UiKit.Border(box.gameObject, UiTheme.Action, 3f);
            var boxLe = box.gameObject.AddComponent<LayoutElement>();
            boxLe.flexibleWidth = 1f;
            boxLe.preferredHeight = 78f;
            callsignText = UiKit.Label(box.transform, "Callsign", "CY95192",
                UiTheme.TextRole.Mono, TextAnchor.MiddleLeft);
            callsignText.fontSize = 30;
            var cr = callsignText.rectTransform;
            cr.anchorMin = Vector2.zero;
            cr.anchorMax = Vector2.one;
            cr.offsetMin = new Vector2(UiTheme.Unit * 2f, 0f);
            cr.offsetMax = new Vector2(-UiTheme.Unit * 2f, 0f);

            // Enter or a click starts the run (same guard as Update()).
            Button start = UiKit.MakeButton(row.transform, "Start", "Enter", primary: true);
            var startLe = start.gameObject.AddComponent<LayoutElement>();
            startLe.preferredWidth = 280f;
            startLe.preferredHeight = 78f;
            startLabel = start.transform.Find("Label").GetComponent<Text>();
            start.onClick.AddListener(() => { if (Active && !GameState.MenuOpen) Dismiss(); });
            ModalSession.EnsureEventSystem();

            noteText = ColumnLabel(col, "CallsignHint", DefaultHelper,
                UiTheme.TextRole.Small, UiTheme.TextSecondary);

            Spacer(col, UiTheme.Unit);
            BuildLevelCards(col);
            BuildKeyHints();

            panel.SetActive(false);
        }

        private static Text ColumnLabel(Transform parent, string name, string text,
            UiTheme.TextRole role, Color color)
        {
            var t = UiKit.Label(parent, name, text, role, TextAnchor.MiddleLeft);
            t.color = color;
            return t;
        }

        private static LayoutElement Spacer(Transform parent, float size)
        {
            var go = new GameObject("Spacer", typeof(RectTransform), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var le = go.GetComponent<LayoutElement>();
            le.preferredHeight = size;
            le.preferredWidth = size;
            return le;
        }

        private static void BuildLevelCards(Transform parent)
        {
            string[] names = { "Identity & Access", "Cyber Defense", "Digital Forensics", "Cyber Attack" };
            var row = new GameObject("LevelCards", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            row.transform.SetParent(parent, false);
            var hlg = row.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = UiTheme.Unit;
            hlg.childControlWidth = hlg.childControlHeight = true;
            hlg.childForceExpandWidth = hlg.childForceExpandHeight = true;

            for (int i = 0; i < names.Length; i++)
            {
                Image card = UiKit.Panel(row.transform, "LevelCard_" + (i + 1));
                var v = card.gameObject.AddComponent<VerticalLayoutGroup>();
                v.padding = new RectOffset(18, 18, 14, 14);
                v.spacing = 4f;
                v.childControlWidth = v.childControlHeight = true;
                v.childForceExpandWidth = true;
                v.childForceExpandHeight = false;
                ColumnLabel(card.transform, "Tag", "LEVEL " + (i + 1), UiTheme.TextRole.Label,
                    UiTheme.LevelTag(i + 1));
                ColumnLabel(card.transform, "Name", names[i], UiTheme.TextRole.Small, UiTheme.Text);
            }
        }

        // Plain-language controls for players who have not used WASD before.
        // Two rows so the hints stay on the rail at 1080p.
        private static readonly string[][,] HintRows =
        {
            new[,] { { "WASD", "Walk (forward, left, back, right)" }, { "Mouse", "Look around" } },
            new[,] { { "E", "Interact" }, { "G", "Glossary" }, { "H", "Show/hide controls" }, { "Esc", "Settings" } },
        };

        private void BuildKeyHints()
        {
            var block = new GameObject("KeyHints", typeof(RectTransform), typeof(VerticalLayoutGroup),
                typeof(ContentSizeFitter));
            block.transform.SetParent(panel.transform, false);
            var rt = (RectTransform)block.transform;
            rt.anchorMin = rt.anchorMax = Vector2.zero;
            rt.pivot = Vector2.zero;
            rt.anchoredPosition = new Vector2(120f, 72f);
            var vlg = block.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = UiTheme.Unit;
            vlg.childAlignment = TextAnchor.LowerLeft;
            vlg.childControlWidth = vlg.childControlHeight = true;
            vlg.childForceExpandWidth = vlg.childForceExpandHeight = false;
            var fit = block.GetComponent<ContentSizeFitter>();
            fit.horizontalFit = fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            for (int r = 0; r < HintRows.Length; r++)
            {
                string[,] hints = HintRows[r];
                var row = new GameObject("KeyHintRow_" + (r + 1), typeof(RectTransform),
                    typeof(HorizontalLayoutGroup));
                row.transform.SetParent(block.transform, false);
                var hlg = row.GetComponent<HorizontalLayoutGroup>();
                hlg.spacing = UiTheme.Unit;
                hlg.childAlignment = TextAnchor.MiddleLeft;
                hlg.childControlWidth = hlg.childControlHeight = true;
                hlg.childForceExpandWidth = hlg.childForceExpandHeight = false;

                for (int i = 0; i < hints.GetLength(0); i++)
                {
                    RectTransform cap = UiKit.Keycap(row.transform, hints[i, 0]);
                    var le = cap.gameObject.AddComponent<LayoutElement>();
                    le.preferredWidth = cap.sizeDelta.x;
                    le.preferredHeight = cap.sizeDelta.y;
                    ColumnLabel(row.transform, "HintLabel_" + hints[i, 0], hints[i, 1],
                        UiTheme.TextRole.Small, UiTheme.TextSecondary);
                    if (i < hints.GetLength(0) - 1) Spacer(row.transform, UiTheme.Unit * 2f);
                }
            }
        }
    }
}
