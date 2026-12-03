using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Cyverse.Audio;
using Cyverse.Core;
using Cyverse.Level;
using Cyverse.Settings;

namespace Cyverse.UI
{
    /// <summary>
    /// "TASK COMPLETE" banner under the objective bar, with a rising chime and
    /// a small particle burst, played when TaskListPanel sees a task flip to
    /// done. Banners queue so two quick completions each get their moment.
    /// Under Reduce Motion the banner just appears and fades, with no slide
    /// and no particles; the sound stays. A banner waits while a work screen
    /// is open, so it never covers that screen's title.
    /// </summary>
    public class TaskCelebration : MonoBehaviour
    {
        private static TaskCelebration instance;

        private readonly Queue<string> pending = new Queue<string>();
        private bool playing;
        private CanvasGroup group;
        private RectTransform rect;
        private TMP_Text nameText;

        private const float SlideIn = 0.3f;
        private const float Hold = 2f;
        private const float FadeOut = 0.35f;
        private const float RestY = -116f; // top-centre, level with the first toast row
        private const float BannerWidth = 560f;
        private const float BannerHeight = 74f;

        /// <summary>Vertical space the banner takes from the top-centre toast
        /// slot while it is showing (0 when hidden). HudUI stacks toasts below it.</summary>
        public static float ReservedHeight =>
            instance != null && instance.group != null && instance.group.gameObject.activeSelf
                ? BannerHeight + 8f : 0f;

        /// <summary>Called by TaskListPanel when a task becomes done.</summary>
        public static void Notify(string taskName)
        {
            if (HudUI.Instance == null) return;
            if (instance == null)
            {
                var go = new GameObject("TaskCelebration");
                instance = go.AddComponent<TaskCelebration>();
            }
            instance.pending.Enqueue(Clean(taskName));
            if (!instance.playing) instance.StartCoroutine(instance.Run());
        }

        /// <summary>Drops any queued or showing banner. The results card calls
        /// this so a last "task complete" never lands on top of it.</summary>
        public static void Dismiss()
        {
            if (instance == null) return;
            instance.StopAllCoroutines();
            instance.pending.Clear();
            instance.playing = false;
            if (instance.group != null) instance.group.gameObject.SetActive(false);
            if (HudUI.Instance != null) HudUI.Instance.RelayoutToasts();
        }

        /// <summary>The task's name without the list's step number ("2. ") or
        /// progress count ("(3/3)"), which read oddly on a finished task.</summary>
        private static string Clean(string label)
        {
            if (string.IsNullOrEmpty(label)) return label;
            string s = System.Text.RegularExpressions.Regex.Replace(label, @"^\s*\d+\.\s*", "");
            s = System.Text.RegularExpressions.Regex.Replace(s, @"\s*\(\d+\s*/\s*\d+[^)]*\)\s*$", "");
            return s.Trim();
        }

        void OnDestroy() { if (instance == this) instance = null; }

        private IEnumerator Run()
        {
            playing = true;
            while (pending.Count > 0)
            {
                // Hold the banner while a work screen (Evidence Explorer,
                // custody form, quiz, SOC console) is up: it draws on the HUD
                // canvas and would sit across that screen's title line. It
                // plays as soon as the screen closes.
                while (GameState.QuizActive || GameState.SocInvestigationOpen) yield return null;
                if (group == null) Build();
                if (group == null) break; // HUD went away
                yield return Play(pending.Dequeue());
            }
            pending.Clear();
            playing = false;
        }

        private IEnumerator Play(string taskName)
        {
            nameText.text = taskName;
            bool still = AccessibilitySettings.ReduceMotion;

            if (Sfx.Instance != null) Sfx.Instance.PlayTaskComplete();
            if (!still)
            {
                var cam = Camera.main;
                if (cam != null)
                    BurstFX.Spawn(cam.transform.position + cam.transform.forward * 1.6f,
                        UiTheme.Correct, 18, 1.6f, 0.7f);
            }

            group.gameObject.SetActive(true);
            // Like the toasts, drop below the objective card when the canvas is
            // too narrow to fit both side by side.
            float restY = HudUI.Instance != null
                ? HudUI.Instance.ClearOfObjective(RestY, BannerWidth + UiTheme.Unit * 2f) : RestY;
            if (HudUI.Instance != null) HudUI.Instance.RelayoutToasts();
            float t = 0f;
            while (t < SlideIn)
            {
                t += Time.unscaledDeltaTime;
                float p = Mathf.Clamp01(t / SlideIn);
                group.alpha = UiMotion.OutCubic(p);
                rect.anchoredPosition = new Vector2(0f, restY + (still ? 0f : 30f * (1f - UiMotion.OutQuart(p))));
                yield return null;
            }
            group.alpha = 1f;
            rect.anchoredPosition = new Vector2(0f, restY);

            yield return new WaitForSecondsRealtime(Hold);

            t = 0f;
            while (t < FadeOut)
            {
                t += Time.unscaledDeltaTime;
                group.alpha = 1f - UiMotion.InOutCubic(Mathf.Clamp01(t / FadeOut));
                yield return null;
            }
            group.alpha = 0f;
            group.gameObject.SetActive(false);
            if (HudUI.Instance != null) HudUI.Instance.RelayoutToasts();
        }

        private void Build()
        {
            if (HudUI.Instance == null) return;

            var panelImage = UiKit.Panel(HudUI.Instance.Canvas.transform, "TaskCompleteBanner");
            var panel = panelImage.gameObject;
            UiKit.Border(panel, UiTheme.Correct); // the one coloured border: success
            rect = panel.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 1f);
            rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0f, RestY);
            rect.sizeDelta = new Vector2(BannerWidth, BannerHeight);
            panelImage.raycastTarget = false;
            group = panel.AddComponent<CanvasGroup>();
            group.interactable = false;
            group.blocksRaycasts = false;

            var title = MakeText("Title", panel.transform, UiTheme.Size(UiTheme.TextRole.Label),
                new Vector2(0f, -8f), 26f);
            title.text = "<b>TASK COMPLETE</b>";
            title.color = UiTheme.Correct;
            nameText = MakeText("Name", panel.transform, UiTheme.Size(UiTheme.TextRole.Small),
                new Vector2(0f, -36f), 32f);
            nameText.color = UiTheme.Text;
            nameText.overflowMode = TextOverflowModes.Ellipsis;

            panel.SetActive(false);
        }

        private static TMP_Text MakeText(string name, Transform parent, float size, Vector2 pos, float height)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<TextMeshProUGUI>();
            t.font = TMP_Settings.defaultFontAsset;
            t.fontSize = size;
            t.alignment = TextAlignmentOptions.Center;
            t.richText = true;
            t.enableWordWrapping = false;
            t.raycastTarget = false;
            var rt = t.rectTransform;
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = new Vector2(-24f, height);
            return t;
        }
    }
}
