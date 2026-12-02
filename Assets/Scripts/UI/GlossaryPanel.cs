using System.Text;
using UnityEngine;
using UnityEngine.UI;
using Cyverse.Audio;
using Cyverse.Core;
using Cyverse.Level;
using Cyverse.Player;

namespace Cyverse.UI
{
    /// <summary>
    /// In-game glossary (G to toggle): a keyboard-driven card listing the
    /// CyVerse cybersecurity terms with the selected term's definition below.
    /// Up/Down select (the list window scrolls), Esc or G closes. Pauses the
    /// game while open, like the settings menu.
    /// </summary>
    public class GlossaryPanel : MonoBehaviour
    {
        public static GlossaryPanel Instance { get; private set; }

        public KeyCode toggleKey = KeyCode.G;
        private const int WindowSize = 7;

        private GameObject panel;
        private Text listText;
        private Text defText;
        private Text headerCounter;
        private int selected;
        private int windowStart;
        private ModalSession.Lease modal;

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(this); return; }
            Instance = this;
        }

        void Update()
        {
            if (GameState.GlossaryOpen)
            {
                if (Input.GetKeyDown(toggleKey) || GameInput.CancelDown)
                {
                    SetOpen(false);
                    return;
                }
                if (Input.GetKeyDown(KeyCode.UpArrow)) Move(-1);
                else if (Input.GetKeyDown(KeyCode.DownArrow)) Move(1);
            }
            else if (Input.GetKeyDown(toggleKey) && !GameState.Busy)
            {
                SetOpen(true);
            }
        }

        private void Move(int dir)
        {
            int n = GlossaryContent.Entries.Length;
            selected = (selected + dir + n) % n;
            if (selected < windowStart) windowStart = selected;
            if (selected >= windowStart + WindowSize) windowStart = selected - WindowSize + 1;
            if (Sfx.Instance != null) Sfx.Instance.PlayClick();
            Refresh();
        }

        private void SetOpen(bool open)
        {
            if (open && panel == null) Build();
            if (panel == null) return;

            if (open)
            {
                if (!ModalSession.TryOpen(this, ModalSession.Channel.Glossary,
                    out modal, releaseCursor: true, pauseTime: true)) return;
            }
            else
            {
                modal?.Close();
                modal = null;
            }

            panel.SetActive(open);
            if (open) UiMotion.PanelIn(panel, panel.transform.Find("GlossaryCard"));
            if (Sfx.Instance != null) Sfx.Instance.PlayClick();
            if (open) Refresh();
        }

        private void OnDestroy()
        {
            modal?.Close();
        }

        private void Refresh()
        {
            var entries = GlossaryContent.Entries;
            var sb = new StringBuilder();
            int end = Mathf.Min(windowStart + WindowSize, entries.Length);
            string quiet = Hex(UiTheme.TextTertiary);
            string info = Hex(UiTheme.Info);

            if (windowStart > 0) sb.AppendLine($"<color=#{quiet}>▲ more</color>");
            else sb.AppendLine();

            for (int i = windowStart; i < end; i++)
            {
                bool unlocked = GlossaryProgress.IsUnlocked(i);
                string label = unlocked ? entries[i].Term : $"<color=#{quiet}>??? (locked)</color>";
                if (i == selected)
                    sb.AppendLine($"<color=#{info}>> <b>{label}</b></color>");
                else
                    sb.AppendLine($"   {label}");
            }

            if (end < entries.Length) sb.AppendLine($"<color=#{quiet}>▼ more</color>");
            listText.text = sb.ToString();

            if (GlossaryProgress.IsUnlocked(selected))
            {
                defText.text =
                    $"<b><color=#{info}>{entries[selected].Term}</color></b>\n{entries[selected].Definition}";
            }
            else
            {
                string station = entries[selected].Topic.HasValue
                    ? GlossaryContent.StationName(entries[selected].Topic.Value)
                    : "another station";
                defText.text =
                    $"<b><color=#{quiet}>??? LOCKED</color></b>\nVisit {station} to decrypt this entry.";
            }

            headerCounter.text = $"({GlossaryProgress.UnlockedCount}/{GlossaryProgress.TotalCount} discovered)";
        }

        private static string Hex(Color c) => ColorUtility.ToHtmlStringRGB(c);

        private void Build()
        {
            if (HudUI.Instance == null) return;

            // Dimmed backdrop + a square Surface card, matching the settings menu.
            panel = new GameObject("GlossaryBackdrop", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(HudUI.Instance.Canvas.transform, false);
            var prt = panel.GetComponent<RectTransform>();
            prt.anchorMin = Vector2.zero;
            prt.anchorMax = Vector2.one;
            prt.offsetMin = Vector2.zero;
            prt.offsetMax = Vector2.zero;
            Color dim = UiTheme.Ground;
            dim.a = UiTheme.DimAlpha;
            panel.GetComponent<Image>().color = dim;

            var card = UiKit.Panel(panel.transform, "GlossaryCard", 1f).gameObject;
            var crt = card.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(0.5f, 0.5f);
            crt.anchorMax = new Vector2(0.5f, 0.5f);
            crt.pivot = new Vector2(0.5f, 0.5f);
            crt.sizeDelta = new Vector2(920, 780);

            var header = MakeText(card.transform, "Header", UiTheme.TextRole.H2, TextAnchor.UpperCenter);
            header.text = "GLOSSARY";
            var hrt = header.rectTransform;
            hrt.anchorMin = new Vector2(0, 1); hrt.anchorMax = new Vector2(1, 1); hrt.pivot = new Vector2(0.5f, 1);
            hrt.sizeDelta = new Vector2(0, 52); hrt.anchoredPosition = new Vector2(0, -24);

            headerCounter = MakeText(card.transform, "HeaderCounter", UiTheme.TextRole.Small, TextAnchor.UpperCenter);
            headerCounter.color = UiTheme.TextSecondary;
            var hcrt = headerCounter.rectTransform;
            hcrt.anchorMin = new Vector2(0, 1); hcrt.anchorMax = new Vector2(1, 1); hcrt.pivot = new Vector2(0.5f, 1);
            hcrt.sizeDelta = new Vector2(0, 30); hcrt.anchoredPosition = new Vector2(0, -76);

            listText = MakeText(card.transform, "TermList", UiTheme.TextRole.Body, TextAnchor.UpperLeft);
            var lrt = listText.rectTransform;
            lrt.anchorMin = new Vector2(0, 1); lrt.anchorMax = new Vector2(1, 1); lrt.pivot = new Vector2(0.5f, 1);
            lrt.sizeDelta = new Vector2(-120, 340); lrt.anchoredPosition = new Vector2(0, -108);

            var divider = new GameObject("Divider", typeof(RectTransform), typeof(Image));
            divider.transform.SetParent(card.transform, false);
            var drt = divider.GetComponent<RectTransform>();
            drt.anchorMin = new Vector2(0, 1); drt.anchorMax = new Vector2(1, 1); drt.pivot = new Vector2(0.5f, 1);
            drt.sizeDelta = new Vector2(-80, 2); drt.anchoredPosition = new Vector2(0, -456);
            divider.GetComponent<Image>().color = UiTheme.Hairline;

            defText = MakeText(card.transform, "Definition", UiTheme.TextRole.Body, TextAnchor.UpperLeft);
            var frt = defText.rectTransform;
            frt.anchorMin = new Vector2(0, 0); frt.anchorMax = new Vector2(1, 1);
            frt.offsetMin = new Vector2(60, 72); frt.offsetMax = new Vector2(-60, -470);

            var hint = MakeText(card.transform, "Hint", UiTheme.TextRole.Small, TextAnchor.LowerCenter);
            hint.color = UiTheme.TextSecondary;
            hint.text = "Up/Down: select    G or Tab: close";
            var nrt = hint.rectTransform;
            nrt.anchorMin = new Vector2(0, 0); nrt.anchorMax = new Vector2(1, 0); nrt.pivot = new Vector2(0.5f, 0);
            nrt.sizeDelta = new Vector2(0, 36); nrt.anchoredPosition = new Vector2(0, 16);

            panel.SetActive(false);
        }

        private static Text MakeText(Transform parent, string name, UiTheme.TextRole role, TextAnchor anchor)
        {
            Text t = UiKit.Label(parent, name, string.Empty, role, anchor);
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }
    }
}
