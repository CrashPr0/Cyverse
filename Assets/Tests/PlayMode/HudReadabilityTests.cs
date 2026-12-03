using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Cyverse.Tests
{
    /// <summary>
    /// The Signal HUD: every piece of HUD text is at least 18 units and inside
    /// the 72-unit safe margin, a large caption stays on screen, and a long
    /// objective grows its card without leaving the margin. Game code is in
    /// Assembly-CSharp, so HudUI and friends are reached by reflection.
    /// </summary>
    public sealed class HudReadabilityTests
    {
        private const float Safe = 72f;
        private const string Sample = "Welcome to the Security Operations Center. Every badge, password and "
            + "device you protect starts with proving who is asking for access.";

        private static Type hudType, themeType, settingsType;
        private object hud;
        private Canvas canvas;

        [OneTimeSetUp]
        public void FindTypes()
        {
            hudType = FindType("Cyverse.UI.HudUI");
            themeType = FindType("Cyverse.UI.UiTheme");
            settingsType = FindType("Cyverse.Settings.AccessibilitySettings");
        }

        private static Type FindType(string fullName)
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type type = assembly.GetType(fullName);
                if (type != null) return type;
            }
            Assert.Fail(fullName + " does not exist");
            return null;
        }

        private IEnumerator LoadHub()
        {
            SceneManager.LoadScene("Hub", LoadSceneMode.Single);
            for (int i = 0; i < 30; i++)
            {
                yield return null;
                if (hudType.GetProperty("Instance").GetValue(null) != null) break;
            }
            hud = hudType.GetProperty("Instance").GetValue(null);
            Assert.That(hud, Is.Not.Null, "The Hub should build the HUD.");
            canvas = (Canvas)hudType.GetProperty("Canvas").GetValue(hud);
            for (int i = 0; i < 3; i++) yield return null;
        }

        private void Call(string method, params object[] args) =>
            hudType.GetMethod(method).Invoke(hud, args);

        private Transform Piece(string name)
        {
            Transform t = canvas.transform.Find(name);
            Assert.That(t, Is.Not.Null, name + " is missing from the HUD canvas");
            Assert.That(t.gameObject.activeInHierarchy, Is.True, name + " should be showing");
            return t;
        }

        private static Rect LocalRect(Canvas canvas, RectTransform rt)
        {
            var corners = new Vector3[4];
            rt.GetWorldCorners(corners);
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
            Vector2 max = new Vector2(float.MinValue, float.MinValue);
            foreach (Vector3 c in corners)
            {
                Vector3 l = canvas.transform.InverseTransformPoint(c);
                min = Vector2.Min(min, l);
                max = Vector2.Max(max, l);
            }
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        [UnityTest]
        [Timeout(90000)]
        public IEnumerator Hud_AllTextReadableAndInsideSafeMargin()
        {
            yield return LoadHub();
            Color correct = (Color)themeType.GetField("Correct").GetValue(null);

            Call("ShowStep", 1, 4, "Enroll your ID badge at the kiosk");
            Call("SetInteract", true, "Enroll badge", "E");
            Call("ShowCaption", Sample);
            Call("SetReplayHint", true);
            Call("ShowToast", "Security briefing complete", correct);
            float until = Time.realtimeSinceStartup + 3f;
            while (Time.realtimeSinceStartup < until
                && !canvas.transform.Find("InteractPrompt").gameObject.activeSelf)
                yield return null;
            for (int i = 0; i < 3; i++) yield return null;

            var toasts = new List<Transform>();
            foreach (Text t in canvas.GetComponentsInChildren<Text>(false))
                if (t.name == "Toast") toasts.Add(t.transform);
            Assert.That(toasts, Is.Not.Empty, "The toast should be showing");

            var roots = new List<Transform>
            {
                Piece("NextTaskPanel"), Piece("ScorePlate"), Piece("ProgressRing"),
                Piece("InteractPrompt"), Piece("CaptionPanel"), Piece("HelpHint"),
            };
            roots.AddRange(toasts);
            Transform score = canvas.transform.Find("Score");
            if (score != null) roots.Add(score);

            UiReadability.AssertReadable(canvas, Safe, roots.ToArray());
        }

        [UnityTest]
        [Timeout(90000)]
        public IEnumerator Caption_AtMaxCaptionScale_StaysOnScreen()
        {
            yield return LoadHub();
            object settings = settingsType.GetProperty("Instance").GetValue(null);
            Assert.That(settings, Is.Not.Null, "The Hub should have the settings object.");
            PropertyInfo scale = settingsType.GetProperty("CaptionScale");
            float was = (float)scale.GetValue(settings);
            try
            {
                scale.GetSetMethod(true).Invoke(settings, new object[] { 2f });
                string text = string.Empty;
                while (text.Length < 300) text += "Verify who is asking before you grant access. ";
                Call("ShowCaption", text.Substring(0, 300));
                for (int i = 0; i < 4; i++) yield return null;

                var rt = (RectTransform)Piece("CaptionPanel");
                var corners = new Vector3[4];
                rt.GetWorldCorners(corners);
                float bottom = corners[0].y, top = corners[1].y;
                float limit = Screen.height * 0.5f + 200f * canvas.scaleFactor;
                Assert.That(bottom, Is.GreaterThanOrEqualTo(0f), "The caption must not drop off the bottom");
                Assert.That(top, Is.LessThanOrEqualTo(limit),
                    "The caption must not climb past the middle of the screen");
            }
            finally
            {
                scale.GetSetMethod(true).Invoke(settings, new object[] { was });
                Call("HideCaption");
            }
        }

        [UnityTest]
        [Timeout(90000)]
        public IEnumerator Objective_TwoLines_StaysInsideSafeMargin()
        {
            yield return LoadHub();
            string text = "Walk to the glowing kiosk beside the east wall and enroll your ID badge "
                + "before the security briefing starts and the doors lock again.";
            text = text.Substring(0, 120);
            Call("ShowStep", 2, 4, text);
            for (int i = 0; i < 3; i++) yield return null;

            var card = (RectTransform)Piece("NextTaskPanel");
            Rect r = LocalRect(canvas, card);
            Rect c = ((RectTransform)canvas.transform).rect;
            Assert.That(r.xMin, Is.GreaterThanOrEqualTo(c.xMin + Safe - 0.01f), "card left");
            Assert.That(r.yMax, Is.LessThanOrEqualTo(c.yMax - Safe + 0.01f), "card top");
            Assert.That(r.yMin, Is.GreaterThanOrEqualTo(c.yMin + Safe), "card bottom");
            Assert.That(r.xMax, Is.LessThanOrEqualTo(c.xMax - Safe), "card right");

            Text body = card.Find("Objective").GetComponent<Text>();
            Assert.That(body.rectTransform.rect.height, Is.GreaterThanOrEqualTo(body.preferredHeight - 0.5f),
                "The card should grow with the wrapped objective text");
            UiReadability.AssertReadable(canvas, Safe, card);
        }
    }
}
