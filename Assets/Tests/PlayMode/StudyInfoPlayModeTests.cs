using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Cyverse.Tests
{
    /// <summary>
    /// Settings → Study Info shows the study notice (Core.StudyNotice) on the
    /// info card: all of it fits, it is readable and on screen, the draft
    /// banner shows while the wording is a placeholder, and Credits still
    /// works on the same card afterwards. The Hub title points to it.
    /// </summary>
    public sealed class StudyInfoPlayModeTests
    {
        [UnityTest]
        [Timeout(60000)]
        public IEnumerator StudyInfo_FitsTheCard_ThenCreditsStillOpen()
        {
            SceneManager.LoadScene("Level1_IAM", LoadSceneMode.Single);
            for (int i = 0; i < 6; i++) yield return null;

            Type settingsType = FindType("Cyverse.Settings.AccessibilitySettings");
            Type noticeType = FindType("Cyverse.Core.StudyNotice");
            object settings = settingsType.GetProperty("Instance").GetValue(null);
            Assert.That(settings, Is.Not.Null, "Level 1 should have a settings menu.");
            MethodInfo setOpen = settingsType.GetMethod("SetMenuOpen");
            string body = (string)noticeType.GetField("Body").GetValue(null);
            bool placeholder = (bool)noticeType.GetField("IsPlaceholder").GetValue(null);

            try
            {
                setOpen.Invoke(settings, new object[] { true });
                yield return null;
                settingsType.GetMethod("ShowStudyInfo").Invoke(settings, null);
                yield return null;
                Canvas.ForceUpdateCanvases();

                Assert.That((bool)settingsType.GetProperty("InfoCardOpen").GetValue(settings), Is.True,
                    "Study Info should open the info card.");
                string shown = (string)settingsType.GetProperty("InfoCardText").GetValue(settings);
                StringAssert.Contains(body, shown);
                if (placeholder) StringAssert.Contains("DRAFT", shown, "Draft wording must say so on screen.");

                GameObject card = GameObject.Find("CreditsCard");
                Assert.That(card, Is.Not.Null);
                Assert.That(GameObject.Find("SettingsCard"), Is.Null, "The info card replaces the settings card.");
                Text text = card.transform.Find("Body").GetComponent<Text>();
                Assert.That(text.alignment, Is.EqualTo(TextAnchor.UpperLeft), "Paragraphs read left-aligned.");
                Assert.That(text.preferredHeight, Is.LessThanOrEqualTo(text.rectTransform.rect.height + 1f),
                    "The study notice runs past the bottom of its card.");
                Assert.That(card.transform.Find("Title").GetComponent<Text>().text, Is.EqualTo("STUDY INFO"));

                Canvas canvas = card.GetComponentInParent<Canvas>().rootCanvas;
                UiReadability.AssertReadable(canvas, 0f, card.transform);

                // Back to settings, then Credits reuses the same card.
                settingsType.GetMethod("ShowCredits", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(settings, new object[] { false });
                yield return null;
                Assert.That((bool)settingsType.GetProperty("InfoCardOpen").GetValue(settings), Is.False);
                Assert.That(GameObject.Find("SettingsCard"), Is.Not.Null);

                settingsType.GetMethod("ShowCredits", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(settings, new object[] { true });
                yield return null;
                Canvas.ForceUpdateCanvases();
                Assert.That(card.transform.Find("Title").GetComponent<Text>().text, Is.EqualTo("CREDITS"));
                Assert.That(text.alignment, Is.EqualTo(TextAnchor.UpperCenter));
                string credits = (string)settingsType.GetProperty("InfoCardText").GetValue(settings);
                StringAssert.Contains("CyVerse was funded through a contribution from Honda USA Foundation.", credits);
                StringAssert.Contains("Christopher Anthony Velez", credits);
                StringAssert.DoesNotContain("San José State University", credits);
                StringAssert.DoesNotContain("being collected", credits);
            }
            finally
            {
                setOpen.Invoke(settings, new object[] { false });
            }
        }

        [Test]
        public void TitleLine_PointsToStudyInfo_OnTwoShortLines()
        {
            Type noticeType = FindType("Cyverse.Core.StudyNotice");
            string line = (string)noticeType.GetField("TitleLine").GetValue(null);
            StringAssert.Contains("Study Info", line);
            foreach (string part in line.Split('\n'))
                Assert.That(part.Length, Is.LessThanOrEqualTo(72), "Each title line must fit the 840-unit column: " + part);
        }

        private static Type FindType(string fullName)
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type type = assembly.GetType(fullName, false);
                if (type != null) return type;
            }
            Assert.Fail(fullName + " does not exist");
            return null;
        }
    }
}
