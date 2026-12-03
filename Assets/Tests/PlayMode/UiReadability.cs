using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace Cyverse.Tests
{
    /// <summary>
    /// Test helper: every active Text on a canvas is at least 18 units tall and
    /// sits inside the canvas rect inset by the safe margin.
    /// </summary>
    public static class UiReadability
    {
        public const int MinFontSize = 18;

        public static void AssertReadable(Canvas canvas, float safeMargin) =>
            AssertReadable(canvas, safeMargin, canvas.transform);

        /// <summary>Checks only the Text under the given roots.</summary>
        public static void AssertReadable(Canvas canvas, float safeMargin, params Transform[] roots)
        {
            Rect inner = ((RectTransform)canvas.transform).rect;
            inner = Rect.MinMaxRect(inner.xMin + safeMargin, inner.yMin + safeMargin,
                inner.xMax - safeMargin, inner.yMax - safeMargin);

            var problems = new StringBuilder();
            var corners = new Vector3[4];
            foreach (Transform root in roots)
            {
                foreach (Text t in root.GetComponentsInChildren<Text>(false))
                {
                    int size = t.resizeTextForBestFit ? t.resizeTextMinSize : t.fontSize;
                    if (size < MinFontSize)
                        problems.AppendLine(PathOf(t.transform, canvas) + " font size " + size
                            + " is below " + MinFontSize);

                    t.rectTransform.GetWorldCorners(corners);
                    Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
                    Vector2 max = new Vector2(float.MinValue, float.MinValue);
                    foreach (Vector3 corner in corners)
                    {
                        Vector3 local = canvas.transform.InverseTransformPoint(corner);
                        min = Vector2.Min(min, local);
                        max = Vector2.Max(max, local);
                    }
                    const float eps = 0.01f;
                    if (min.x < inner.xMin - eps || min.y < inner.yMin - eps
                        || max.x > inner.xMax + eps || max.y > inner.yMax + eps)
                        problems.AppendLine(PathOf(t.transform, canvas) + " rect " + min + ".." + max
                            + " leaves the safe area " + inner);
                }
            }
            Assert.That(problems.Length, Is.EqualTo(0), problems.ToString());
        }

        private static string PathOf(Transform t, Canvas canvas)
        {
            string path = t.name;
            for (Transform p = t.parent; p != null; p = p.parent)
            {
                path = p.name + "/" + path;
                if (p == canvas.transform) break;
            }
            return path;
        }
    }
}
