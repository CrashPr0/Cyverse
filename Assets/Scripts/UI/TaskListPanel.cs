using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Cyverse.Core;

namespace Cyverse.UI
{
    /// <summary>
    /// A persistent objective checklist on the left of the HUD: the "what" to
    /// the ObjectiveBeacon's "where". Shows each task with [x] / [ ] (a
    /// shape, not colour alone) and highlights the one the player should do
    /// next. ASCII markers keep the checklist deterministic on WebGL even
    /// when the selected TMP font has no symbol fallback asset.
    ///
    /// Passive overlay: it hides itself whenever a modal owns the screen, per
    /// the one-menu-at-a-time standard.
    /// </summary>
    public class TaskListPanel : MonoBehaviour
    {
        public static TaskListPanel Instance { get; private set; }

        /// <summary>One checklist row.</summary>
        public struct Task
        {
            public string label;
            public bool done;
            public bool current;
            public Task(string label, bool done, bool current)
            { this.label = label; this.done = done; this.current = current; }
        }

        private const float PanelWidth = 420f;

        private GameObject panel;
        private TMP_Text bodyText;
        private string header = "TASKS";
        private List<bool> lastDone; // null until the first Show, which is only a baseline

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(this); return; }
            Instance = this;
        }

        public static TaskListPanel Ensure(GameObject host)
        {
            if (Instance != null) return Instance;
            var found = FindObjectOfType<TaskListPanel>();
            if (found != null) { Instance = found; return found; }
            return host.AddComponent<TaskListPanel>();
        }

        public void SetHeader(string text) => header = text;

        public void Show(List<Task> tasks)
        {
            if (panel == null) Build();
            if (panel == null) return; // no HUD in this scene

            DetectCompletions(tasks);

            var sb = new System.Text.StringBuilder();
            sb.Append($"<color=#{Hex(UiTheme.Info)}><b>{header}</b></color>\n");
            foreach (var t in tasks)
            {
                if (t.done)
                    sb.Append($"<color=#{Hex(UiTheme.Correct)}>  [x]  {t.label}</color>\n");
                else if (t.current)
                    sb.Append($"<color=#{Hex(UiTheme.Action)}>  >  <b>{t.label}</b></color>\n");
                else
                    sb.Append($"<color=#{Hex(UiTheme.TextSecondary)}>  [ ]  {t.label}</color>\n");
            }
            bodyText.text = sb.ToString();
            FitToContent(tasks.Count);
            panel.SetActive(!GameState.AnyMenuOpen);
        }

        /// <summary>The one place task completion is noticed: a row that was
        /// not done on the previous Show and is now. The first Show (and any
        /// change in list length) only sets the baseline, so restored
        /// progress never celebrates.</summary>
        private void DetectCompletions(List<Task> tasks)
        {
            if (lastDone != null && lastDone.Count == tasks.Count)
                for (int i = 0; i < tasks.Count; i++)
                    if (tasks[i].done && !lastDone[i]) TaskCelebration.Notify(tasks[i].label);

            lastDone = new List<bool>(tasks.Count);
            foreach (var t in tasks) lastDone.Add(t.done);
        }

        private static string Hex(Color c) => ColorUtility.ToHtmlStringRGB(c);

        public void HidePanel()
        {
            if (panel != null) panel.SetActive(false);
        }

        void LateUpdate()
        {
            // Never sit on top of a menu, and come back when the screen frees up.
            if (panel == null) return;
            bool shouldShow = !GameState.AnyMenuOpen && !string.IsNullOrEmpty(bodyText.text);
            if (panel.activeSelf != shouldShow) panel.SetActive(shouldShow);
            if (shouldShow) PlaceBelowObjective();
        }

        /// <summary>Top-left inside the safe margin, under the objective card
        /// when that is showing, so the two never overlap.</summary>
        private Transform objectiveCard;

        private void PlaceBelowObjective()
        {
            float top = UiTheme.SafeMargin;
            if (objectiveCard == null && HudUI.Instance != null)
                objectiveCard = HudUI.Instance.Canvas.transform.Find("NextTaskPanel");
            if (objectiveCard != null && objectiveCard.gameObject.activeSelf)
                top += ((RectTransform)objectiveCard).sizeDelta.y + UiTheme.Unit;
            var target = new Vector2(UiTheme.SafeMargin, -top);
            var prt = (RectTransform)panel.transform;
            if (prt.anchoredPosition != target) prt.anchoredPosition = target;
        }

        private void Build()
        {
            if (HudUI.Instance == null) return;

            panel = new GameObject("TaskList", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(HudUI.Instance.Canvas.transform, false);
            var rt = panel.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(UiTheme.SafeMargin, -UiTheme.SafeMargin);
            rt.sizeDelta = new Vector2(PanelWidth, 220f);
            HudUI.StylePanel(panel, Color.clear, HudUI.Accent); // Surface, hairline border
            panel.AddComponent<RectMask2D>();

            var textGo = new GameObject("Body", typeof(RectTransform));
            textGo.transform.SetParent(panel.transform, false);
            bodyText = textGo.AddComponent<TextMeshProUGUI>();
            bodyText.font = TMP_Settings.defaultFontAsset;
            bodyText.fontSize = UiTheme.Size(UiTheme.TextRole.Small);
            bodyText.alignment = TextAlignmentOptions.TopLeft;
            bodyText.color = UiTheme.Text;
            bodyText.richText = true;
            bodyText.enableWordWrapping = true;
            bodyText.overflowMode = TextOverflowModes.Ellipsis;
            bodyText.raycastTarget = false;
            // Positive leading keeps six-step lists readable at small WebGL
            // sizes; the old negative leading made adjacent rows collide.
            bodyText.lineSpacing = 4f;
            var brt = bodyText.rectTransform;
            brt.anchorMin = Vector2.zero;
            brt.anchorMax = Vector2.one;
            brt.offsetMin = new Vector2(14f, 12f);
            brt.offsetMax = new Vector2(-14f, -12f);

            panel.SetActive(false);
        }

        private void FitToContent(int taskCount)
        {
            if (panel == null || bodyText == null) return;

            // Long Level 4 task labels used to overflow the fixed 190 px
            // legacy-Text card. TMP gives us a preferred height, while the
            // mask provides a final safety net at narrow WebGL resolutions.
            RectTransform panelRect = panel.GetComponent<RectTransform>();
            float contentWidth = Mathf.Max(120f, panelRect.sizeDelta.x - 28f);
            float preferred = bodyText.GetPreferredValues(bodyText.text, contentWidth, 0f).y;
            float height = Mathf.Clamp(preferred + 24f, 190f, 480f);
            panelRect.sizeDelta = new Vector2(PanelWidth, height);
        }
    }
}
