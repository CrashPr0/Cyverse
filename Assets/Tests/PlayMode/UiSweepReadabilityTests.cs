using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Cyverse.Tests
{
    /// <summary>
    /// The Signal sweep: each remaining screen-space panel is opened the way
    /// gameplay opens it and its text must be at least 18 units, inside the
    /// canvas, set in a UiTheme font and coloured from the theme tokens.
    /// Game types live in Assembly-CSharp, so they are reached by reflection.
    /// Where a panel is opened by a key press (Glossary: G) the test calls the
    /// same private show method the key handler calls, because the input
    /// system cannot be driven from a test.
    /// </summary>
    public class UiSweepReadabilityTests
    {
        private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic
            | BindingFlags.Instance | BindingFlags.Static;

        [TearDown]
        public void ResetTime() => Time.timeScale = 1f;

        private static Type FindType(string fullName)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType(fullName);
                if (t != null) return t;
            }
            Assert.Fail("Type not found: " + fullName);
            return null;
        }

        private static object Static(Type t, string prop) =>
            t.GetProperty(prop, Any).GetValue(null);

        /// <summary>Loads the Hub and returns its HUD canvas through the callback.</summary>
        private static IEnumerator LoadHub(Action<Canvas> done)
        {
            Type hudType = FindType("Cyverse.UI.HudUI");
            SceneManager.LoadScene("Hub", LoadSceneMode.Single);
            for (int i = 0; i < 30; i++)
            {
                yield return null;
                if (Static(hudType, "Instance") != null) break;
            }
            object hud = Static(hudType, "Instance");
            Assert.That(hud, Is.Not.Null, "The Hub should build the HUD.");
            for (int i = 0; i < 3; i++) yield return null;
            done((Canvas)hudType.GetProperty("Canvas").GetValue(hud));
        }

        private static GameObject HudObject() =>
            ((MonoBehaviour)Static(FindType("Cyverse.UI.HudUI"), "Instance")).gameObject;

        // UiTheme lives in Assembly-CSharp, so it is reached by reflection.
        private static readonly Type Theme = FindType("Cyverse.UI.UiTheme");

        private static float SafeMargin => (float)Theme.GetField("SafeMargin").GetRawConstantValue();

        private static Color ThemeColor(string name) => (Color)Theme.GetField(name).GetValue(null);

        private static HashSet<Font> ThemeFonts()
        {
            var fonts = new HashSet<Font>();
            Type roleType = Theme.GetNestedType("TextRole");
            MethodInfo fontFor = Theme.GetMethod("FontFor");
            foreach (object role in Enum.GetValues(roleType))
                fonts.Add((Font)fontFor.Invoke(null, new[] { role }));
            return fonts;
        }

        private static bool IsToken(Color c)
        {
            var tokens = new List<Color>();
            foreach (string name in new[] { "Text", "TextSecondary", "TextTertiary", "Action",
                "OnAction", "Info", "Correct", "Wrong" })
                tokens.Add(ThemeColor(name));
            MethodInfo tag = Theme.GetMethod("LevelTag");
            for (int level = 1; level <= 4; level++)
                tokens.Add((Color)tag.Invoke(null, new object[] { level }));
            foreach (Color t in tokens)
                if (Mathf.Abs(t.r - c.r) < 0.004f && Mathf.Abs(t.g - c.g) < 0.004f
                    && Mathf.Abs(t.b - c.b) < 0.004f) return true;
            return false;
        }

        /// <summary>Size, safe area (legacy Text), theme font and token colour.</summary>
        private static void AssertSignal(Canvas canvas, float margin, Transform root,
            bool checkColours = true)
        {
            UiReadability.AssertReadable(canvas, margin, root);

            HashSet<Font> fonts = ThemeFonts();
            var problems = new StringBuilder();
            foreach (Text t in root.GetComponentsInChildren<Text>(false))
            {
                if (!fonts.Contains(t.font))
                    problems.AppendLine(t.name + " uses font " + (t.font != null ? t.font.name : "none")
                        + ", not a UiTheme font");
                if (checkColours && !IsToken(t.color))
                    problems.AppendLine(t.name + " colour " + t.color + " is not a theme token");
            }
            AssertTmp(canvas, margin, root, problems, checkColours);
            Assert.That(problems.Length, Is.EqualTo(0), problems.ToString());
        }

        private static void AssertTmp(Canvas canvas, float margin, Transform root,
            StringBuilder problems, bool checkColours)
        {
            Rect inner = ((RectTransform)canvas.transform).rect;
            inner = Rect.MinMaxRect(inner.xMin + margin, inner.yMin + margin,
                inner.xMax - margin, inner.yMax - margin);
            var corners = new Vector3[4];
            foreach (TMP_Text t in root.GetComponentsInChildren<TMP_Text>(false))
            {
                float size = t.enableAutoSizing ? t.fontSizeMin : t.fontSize;
                if (size < UiReadability.MinFontSize)
                    problems.AppendLine(t.name + " (TMP) font size " + size + " is below 18");
                if (checkColours && !IsToken(t.color))
                    problems.AppendLine(t.name + " (TMP) colour " + t.color + " is not a theme token");
                t.rectTransform.GetWorldCorners(corners);
                foreach (Vector3 corner in corners)
                {
                    Vector3 p = canvas.transform.InverseTransformPoint(corner);
                    if (p.x < inner.xMin - 0.01f || p.x > inner.xMax + 0.01f
                        || p.y < inner.yMin - 0.01f || p.y > inner.yMax + 0.01f)
                    {
                        problems.AppendLine(t.name + " (TMP) leaves the safe area " + inner);
                        break;
                    }
                }
            }
        }

        private static Transform Child(Canvas canvas, string name)
        {
            Transform t = canvas.transform.Find(name);
            Assert.That(t, Is.Not.Null, name + " is missing from the HUD canvas");
            Assert.That(t.gameObject.activeInHierarchy, Is.True, name + " should be showing");
            return t;
        }

        // ---- Modals (safe margin 0) -------------------------------------------

        [UnityTest, Timeout(90000)]
        public IEnumerator Glossary_AllTextReadable()
        {
            Canvas canvas = null;
            yield return LoadHub(c => canvas = c);
            Type type = FindType("Cyverse.UI.GlossaryPanel");
            object panel = Static(type, "Instance");
            Assert.That(panel, Is.Not.Null, "The Hub should have a glossary panel.");
            // The G key handler calls SetOpen(true).
            type.GetMethod("SetOpen", Any).Invoke(panel, new object[] { true });
            for (int i = 0; i < 4; i++) yield return null;
            AssertSignal(canvas, 0f, Child(canvas, "GlossaryBackdrop"));
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator Controls_AllTextReadable()
        {
            Canvas canvas = null;
            yield return LoadHub(c => canvas = c);
            Type type = FindType("Cyverse.UI.ControlsOverlay");
            // The H key and the Help row in Settings both go through Summon.
            type.GetMethod("Summon", Any).Invoke(null, null);
            for (int i = 0; i < 6; i++) yield return null;
            AssertSignal(canvas, 0f, Child(canvas, "ControlsOverlay"));
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator ConfirmDialog_AllTextReadable()
        {
            Canvas canvas = null;
            yield return LoadHub(c => canvas = c);
            Type type = FindType("Cyverse.UI.ConfirmDialog");
            object shown = type.GetMethod("Show", Any).Invoke(null, new object[]
            {
                "Start over?", "This clears your saved progress and starts the training again.",
                "Start over", "Keep playing", (Action)(() => { }), null,
            });
            Assert.That(shown, Is.EqualTo(true), "The dialog should open");
            for (int i = 0; i < 4; i++) yield return null;
            AssertSignal(canvas, 0f, Child(canvas, "ConfirmDialog"));
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator Certificate_AllTextReadable()
        {
            Canvas canvas = null;
            yield return LoadHub(c => canvas = c);
            Type type = FindType("Cyverse.UI.CertificateCard");
            object card = Activator.CreateInstance(type);
            type.GetMethod("Show").Invoke(card, new object[] { canvas.transform, 1850, 2000, "A", "Analyst" });
            for (int i = 0; i < 4; i++) yield return null;
            // The sheet is printed paper (dark ink on cream), so it keeps its
            // own ink colours; sizes, safe area and fonts still apply.
            AssertSignal(canvas, 0f, Child(canvas, "CertificateOverlay"), checkColours: false);
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator SecurityPlusTerminal_AllTextReadable()
        {
            Canvas canvas = null;
            yield return LoadHub(c => canvas = c);
            Type type = FindType("Cyverse.UI.SecurityPlusTerminal");
            object term = HudObject().AddComponent(type);
            type.GetMethod("Open").Invoke(term, null);
            for (int i = 0; i < 4; i++) yield return null;
            AssertSignal(canvas, 0f, Child(canvas, "SecurityPlusCard"));

            // The question screen: choose the first category.
            Type roleType = FindType("Cyverse.Level.SecurityPlusContent");
            Array roles = (Array)roleType.GetField("AllRoles", Any)?.GetValue(null)
                ?? (Array)roleType.GetProperty("AllRoles", Any).GetValue(null);
            type.GetMethod("SelectRole", Any).Invoke(term, new[] { roles.GetValue(0) });
            for (int i = 0; i < 3; i++) yield return null;
            AssertSignal(canvas, 0f, Child(canvas, "SecurityPlusCard"));
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator TypingChallenge_AllTextReadable()
        {
            Canvas canvas = null;
            yield return LoadHub(c => canvas = c);
            Type type = FindType("Cyverse.UI.TypingChallenge");
            object challenge = HudObject().AddComponent(type);
            type.GetMethod("Show").Invoke(challenge, new object[]
            {
                "ENTER THE PASSCODE", "Type the passcode exactly as shown on the sticky note.",
                "Spartan#1", (Action<bool>)(ok => { }),
            });
            for (int i = 0; i < 4; i++) yield return null;
            AssertSignal(canvas, 0f, Child(canvas, "TypingCard"));
        }

        // ---- HUD pieces (inside the 72-unit safe margin) -----------------------

        [UnityTest, Timeout(90000)]
        public IEnumerator TaskList_AllTextReadable()
        {
            Canvas canvas = null;
            yield return LoadHub(c => canvas = c);
            Type type = FindType("Cyverse.UI.TaskListPanel");
            Type taskType = type.GetNestedType("Task");
            Type listType = typeof(List<>).MakeGenericType(taskType);
            object tasks = Activator.CreateInstance(listType);
            string[] labels =
            {
                "Watch the briefing", "Enroll your ID badge", "Talk to the MFA Specialist",
                "Clear the data triage crates", "Solve every audit hunt round", "Certification Exam",
            };
            for (int i = 0; i < labels.Length; i++)
                listType.GetMethod("Add").Invoke(tasks, new[]
                {
                    Activator.CreateInstance(taskType, labels[i], i < 2, i == 2),
                });
            // The objective card must be showing so the "below it" branch runs.
            Type hudType = FindType("Cyverse.UI.HudUI");
            object hud = hudType.GetProperty("Instance").GetValue(null);
            hudType.GetMethod("ShowStep").Invoke(hud, new object[] { 1, 3, "Talk to the MFA Specialist" });
            object panel = type.GetMethod("Ensure").Invoke(null, new object[] { HudObject() });
            type.GetMethod("Show").Invoke(panel, new[] { tasks });
            for (int i = 0; i < 4; i++) yield return null;

            Transform list = Child(canvas, "TaskList");
            AssertSignal(canvas, SafeMargin, list);

            // It sits below the objective card, never on top of it.
            Transform objective = canvas.transform.Find("NextTaskPanel");
            Assert.That(objective, Is.Not.Null, "ShowStep should have built the objective card.");
            Assert.That(objective.gameObject.activeInHierarchy, Is.True, "The objective card should be showing.");
            var a = new Vector3[4];
            var b = new Vector3[4];
            ((RectTransform)objective).GetWorldCorners(a);
            ((RectTransform)list).GetWorldCorners(b);
            Assert.That(b[1].y, Is.LessThanOrEqualTo(a[0].y + 0.01f),
                "The task list should start below the objective card");
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator TaskCelebration_AllTextReadable()
        {
            Canvas canvas = null;
            yield return LoadHub(c => canvas = c);
            Type type = FindType("Cyverse.UI.TaskCelebration");
            type.GetMethod("Notify").Invoke(null, new object[] { "Enroll your ID badge" });
            for (int i = 0; i < 25; i++) yield return null; // past the slide-in
            AssertSignal(canvas, SafeMargin, Child(canvas, "TaskCompleteBanner"));
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator EvidenceInventory_AllTextReadable()
        {
            Canvas canvas = null;
            yield return LoadHub(c => canvas = c);
            Type type = FindType("Cyverse.UI.EvidenceInventoryPanel");
            // The real panel only appears in Levels 2 and 3 once evidence is
            // collected; the test builds it directly (private Build) and gives
            // it the same kind of text RefreshNow writes.
            object panel = HudObject().AddComponent(type);
            type.GetMethod("Build", Any).Invoke(panel, null);
            var body = (TMP_Text)type.GetField("body", Any).GetValue(panel);
            body.text = "EVIDENCE INVENTORY\nDisk image\nWORKSTATION-07 collected 2026-12-02";
            // No frame may pass: LateUpdate hides the panel outside Levels 2 and 3.
            ((GameObject)type.GetField("panel", Any).GetValue(panel)).SetActive(true);
            AssertSignal(canvas, SafeMargin, Child(canvas, "EvidenceInventory"));
        }
    }
}
