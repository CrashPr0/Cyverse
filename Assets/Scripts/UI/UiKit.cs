using UnityEngine;
using UnityEngine.UI;

namespace Cyverse.UI
{
    /// <summary>
    /// The shared building blocks of the Signal look: square hairline panels,
    /// keycaps, buttons and progress segments. Screens build from these instead
    /// of drawing their own, so every panel and key hint matches.
    /// </summary>
    public static class UiKit
    {
        private const float KeycapHeight = 42f;
        private const float ButtonHeight = 66f;
        private const float SegmentHeight = 6f;
        private const float SegmentGap = 6f;

        /// <summary>A square Surface panel with a hairline border.</summary>
        public static Image Panel(Transform parent, string name, float alpha = UiTheme.PanelAlpha)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.sprite = null;
            Color c = UiTheme.Surface;
            c.a = alpha;
            img.color = c;
            Border(go, UiTheme.Hairline);
            return img;
        }

        /// <summary>A crisp square border: four thin child images along the edges.
        /// Calling it again on the same object recolours the existing border.</summary>
        public static void Border(GameObject go, Color c, float width = 1.5f)
        {
            Edge(go, "Border_T", c, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, width));
            Edge(go, "Border_B", c, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, width));
            Edge(go, "Border_L", c, new Vector2(0, 0), new Vector2(0, 1), new Vector2(width, 0));
            Edge(go, "Border_R", c, new Vector2(1, 0), new Vector2(1, 1), new Vector2(width, 0));
        }

        private static void Edge(GameObject go, string name, Color c, Vector2 anchorMin,
            Vector2 anchorMax, Vector2 size)
        {
            Transform existing = go.transform.Find(name);
            GameObject edge = existing != null
                ? existing.gameObject
                : new GameObject(name, typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            if (existing == null) edge.transform.SetParent(go.transform, false);
            edge.GetComponent<LayoutElement>().ignoreLayout = true;
            var rt = (RectTransform)edge.transform;
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = new Vector2(anchorMin.x == 1 ? 1 : 0, anchorMin.y == 1 ? 1 : 0);
            rt.sizeDelta = size;
            rt.anchoredPosition = Vector2.zero;
            var img = edge.GetComponent<Image>();
            img.color = c;
            img.raycastTarget = false;
        }

        /// <summary>A key hint: a square cap with a darker bottom strip and the
        /// key name in the mono font.</summary>
        public static RectTransform Keycap(Transform parent, string key, bool action = false)
        {
            var go = new GameObject("Keycap_" + key, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var face = go.GetComponent<Image>();
            face.color = action ? UiTheme.Action : UiTheme.Raised;
            face.raycastTarget = false;

            var strip = new GameObject("Edge", typeof(RectTransform), typeof(Image));
            strip.transform.SetParent(go.transform, false);
            var srt = (RectTransform)strip.transform;
            srt.anchorMin = Vector2.zero;
            srt.anchorMax = new Vector2(1, 0);
            srt.pivot = new Vector2(0.5f, 0);
            srt.sizeDelta = new Vector2(0, 3);
            srt.anchoredPosition = Vector2.zero;
            var simg = strip.GetComponent<Image>();
            Color baseColor = face.color;
            simg.color = new Color(baseColor.r * 0.6f, baseColor.g * 0.6f, baseColor.b * 0.6f, 1f);
            simg.raycastTarget = false;

            var text = Label(go.transform, "Key", key, UiTheme.TextRole.Mono, TextAnchor.MiddleCenter);
            text.color = action ? UiTheme.OnAction : UiTheme.Text;
            text.raycastTarget = false;
            Stretch((RectTransform)text.transform);

            var rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(Mathf.Max(42f, text.preferredWidth + 18f), KeycapHeight);
            return rt;
        }

        /// <summary>A 66-tall button. Primary is amber; otherwise a raised key-bordered
        /// button. A non-null key adds a keycap at the right.</summary>
        public static Button MakeButton(Transform parent, string label, string key, bool primary)
        {
            var go = new GameObject("Button_" + label, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(rt.sizeDelta.x, ButtonHeight);
            var img = go.GetComponent<Image>();
            img.color = primary ? UiTheme.Action : UiTheme.Raised;
            if (!primary) Border(go, UiTheme.KeyBorder);

            var btn = go.GetComponent<Button>();
            btn.targetGraphic = img;

            var text = Label(go.transform, "Label", label, UiTheme.TextRole.BodyStrong,
                TextAnchor.MiddleLeft);
            text.color = primary ? UiTheme.OnAction : UiTheme.Text;
            text.raycastTarget = false;
            var trt = (RectTransform)text.transform;
            Stretch(trt);
            trt.offsetMin = new Vector2(UiTheme.Unit * 2f, 0);

            if (key != null)
            {
                RectTransform cap = Keycap(go.transform, key, primary);
                cap.anchorMin = cap.anchorMax = new Vector2(1, 0.5f);
                cap.pivot = new Vector2(1, 0.5f);
                cap.anchoredPosition = new Vector2(-UiTheme.Unit, 0);
                trt.offsetMax = new Vector2(-(cap.sizeDelta.x + UiTheme.Unit * 2f), 0);
            }
            return btn;
        }

        /// <summary>A row of progress bars. Bar index <paramref name="current"/> is Action,
        /// the other bars before <paramref name="done"/> are Correct, the rest Hairline.</summary>
        public static RectTransform Segments(Transform parent, int done, int current, int total)
        {
            var go = new GameObject("Segments", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            go.transform.SetParent(parent, false);
            var row = go.GetComponent<HorizontalLayoutGroup>();
            row.spacing = SegmentGap;
            row.childControlWidth = true;
            row.childControlHeight = true;
            row.childForceExpandWidth = true;
            row.childForceExpandHeight = true;
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(rt.sizeDelta.x, SegmentHeight);

            for (int i = 0; i < total; i++)
            {
                var bar = new GameObject("Segment_" + i, typeof(RectTransform), typeof(Image),
                    typeof(LayoutElement));
                bar.transform.SetParent(go.transform, false);
                var img = bar.GetComponent<Image>();
                img.color = i == current ? UiTheme.Action
                    : i < done ? UiTheme.Correct
                    : UiTheme.Hairline;
                img.raycastTarget = false;
                var le = bar.GetComponent<LayoutElement>();
                le.preferredHeight = SegmentHeight;
                le.flexibleWidth = 1;
            }
            return rt;
        }

        /// <summary>A Text with a role's font, size and colour.</summary>
        public static Text Label(Transform parent, string name, string text,
            UiTheme.TextRole role, TextAnchor anchor)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<Text>();
            UiTheme.Style(t, role);
            t.text = text;
            t.alignment = anchor;
            return t;
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }
    }
}
