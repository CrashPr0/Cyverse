using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Cyverse.UI
{
    /// <summary>
    /// Hover tooltips for full-screen panels where the mouse is free (the
    /// Evidence Explorer's email and chat records, Spot the Phish messages).
    /// Survey testers asked for tooltips on the email and chat screens, so a
    /// short note explains what a part of the message means while the pointer
    /// rests on it.
    ///
    /// Two kinds of target:
    ///   - a whole rect (<see cref="Attach"/>): the tip shows while the
    ///     pointer is inside it
    ///   - TextMeshPro link tags (<see cref="AttachLinks"/>): text written as
    ///     &lt;link="id"&gt;word&lt;/link&gt; shows the tip the resolver gives
    ///     for that id
    /// Hit-testing is done here each frame, not through the EventSystem, so
    /// it works on any panel without raycast targets. Nothing shows while the
    /// cursor is locked to the view.
    /// </summary>
    public sealed class HoverTip : MonoBehaviour
    {
        private string text;
        private TMP_Text linkText;
        private Func<string, string> linkResolver;
        private RectTransform rect;

        /// <summary>Optional: the tip shows only while this returns true
        /// (for example, not while a start screen covers the panel).</summary>
        public Func<bool> ActiveWhen;

        private static HoverTip owner;
        private static GameObject view;
        private static RectTransform viewRect;
        private static TMP_Text viewText;

        /// <summary>The tip text showing now, or null (for tests).</summary>
        public static string Showing => view != null && view.activeSelf ? viewText.text : null;

        /// <summary>Shows <paramref name="tip"/> while the pointer is over
        /// <paramref name="target"/>. Calling again replaces the text.</summary>
        public static HoverTip Attach(Component target, string tip)
        {
            if (target == null) return null;
            HoverTip h = target.GetComponent<HoverTip>();
            if (h == null) h = target.gameObject.AddComponent<HoverTip>();
            h.text = tip;
            return h;
        }

        /// <summary>Shows the tip for whichever link tag is under the pointer
        /// in <paramref name="target"/>; the resolver maps a link id to its
        /// tip (null for none).</summary>
        public static HoverTip AttachLinks(TMP_Text target, Func<string, string> resolver)
        {
            if (target == null) return null;
            HoverTip h = target.GetComponent<HoverTip>();
            if (h == null) h = target.gameObject.AddComponent<HoverTip>();
            h.linkText = target;
            h.linkResolver = resolver;
            return h;
        }

        /// <summary>The tip this target would show for a pointer at
        /// <paramref name="screenPoint"/>, or null. Public for tests.</summary>
        public string TipAt(Vector2 screenPoint)
        {
            if (rect == null) rect = transform as RectTransform;
            if (rect == null || !isActiveAndEnabled) return null;
            if (ActiveWhen != null && !ActiveWhen()) return null;
            Camera cam = EventCamera();
            if (!RectTransformUtility.RectangleContainsScreenPoint(rect, screenPoint, cam)) return null;

            if (linkText != null && linkResolver != null)
            {
                int link = TMP_TextUtilities.FindIntersectingLink(linkText, screenPoint, cam);
                if (link < 0 || link >= linkText.textInfo.linkCount) return null;
                return linkResolver(linkText.textInfo.linkInfo[link].GetLinkID());
            }
            return string.IsNullOrEmpty(text) ? null : text;
        }

        private Camera EventCamera()
        {
            Canvas canvas = GetComponentInParent<Canvas>();
            if (canvas == null) return null;
            canvas = canvas.rootCanvas;
            return canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        }

        private void Update()
        {
            string tip = Cursor.lockState == CursorLockMode.Locked ? null : TipAt(Input.mousePosition);
            if (tip != null)
            {
                owner = this;
                Show(tip, Input.mousePosition);
            }
            else if (owner == this)
            {
                owner = null;
                Hide();
            }
        }

        private void OnDisable()
        {
            if (owner != this) return;
            owner = null;
            Hide();
        }

        private void Show(string tip, Vector2 screenPoint)
        {
            Canvas canvas = GetComponentInParent<Canvas>();
            if (canvas == null) return;
            canvas = canvas.rootCanvas;
            EnsureView(canvas);
            if (view.transform.parent != canvas.transform) view.transform.SetParent(canvas.transform, false);
            view.transform.SetAsLastSibling();
            if (!view.activeSelf) view.SetActive(true);
            if (viewText.text != tip)
            {
                viewText.text = tip;
                viewText.ForceMeshUpdate();
            }

            // Size to the text (up to a set width), then sit beside the
            // pointer, flipped to stay on screen.
            Vector2 pref = viewText.GetPreferredValues(tip, MaxWidth - 2f * Pad, 0f);
            float width = Mathf.Min(MaxWidth, pref.x + 2f * Pad);
            float height = viewText.GetPreferredValues(tip, width - 2f * Pad, 0f).y + 2f * Pad;
            viewRect.sizeDelta = new Vector2(width, height);

            var canvasRect = (RectTransform)canvas.transform;
            Camera cam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screenPoint, cam, out Vector2 local);
            Vector2 half = canvasRect.rect.size * 0.5f;
            Vector2 pos = local + new Vector2(18f, -18f);
            if (pos.x + width > half.x) pos.x = local.x - 18f - width;
            if (pos.y - height < -half.y) pos.y = local.y + 18f + height;
            viewRect.anchoredPosition = pos;
        }

        private static void Hide()
        {
            if (view != null) view.SetActive(false);
        }

        private const float MaxWidth = 420f;
        private const float Pad = 12f;

        private static void EnsureView(Canvas canvas)
        {
            if (view != null) return;
            view = new GameObject("HoverTip", typeof(RectTransform), typeof(Image));
            view.transform.SetParent(canvas.transform, false);
            viewRect = view.GetComponent<RectTransform>();
            viewRect.anchorMin = viewRect.anchorMax = new Vector2(0.5f, 0.5f);
            viewRect.pivot = new Vector2(0f, 1f);
            var bg = view.GetComponent<Image>();
            bg.color = new Color(0.04f, 0.07f, 0.10f, 0.97f);
            bg.raycastTarget = false;
            var edge = view.AddComponent<Outline>();
            edge.effectColor = new Color(0.36f, 0.78f, 1f, 0.75f);
            edge.effectDistance = new Vector2(1.5f, 1.5f);

            var go = new GameObject("Text", typeof(RectTransform));
            go.transform.SetParent(view.transform, false);
            viewText = go.AddComponent<TextMeshProUGUI>();
            viewText.font = TMP_Settings.defaultFontAsset;
            viewText.fontSize = 18f;
            viewText.color = new Color(0.90f, 0.95f, 1f);
            viewText.richText = true;
            viewText.enableWordWrapping = true;
            viewText.raycastTarget = false;
            viewText.alignment = TextAlignmentOptions.TopLeft;
            var rt = viewText.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(Pad, Pad);
            rt.offsetMax = new Vector2(-Pad, -Pad);
            view.SetActive(false);
        }
    }
}
