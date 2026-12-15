using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Cyverse.Tests
{
    /// <summary>Playtesters asked for a recap of what each level taught and
    /// found the front-loaded briefings too long. Every level has a short
    /// recap, and the briefings stay short without losing a key concept.</summary>
    public sealed class LevelRecapPlayModeTests
    {
        private static Type FindType(string name)
        {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = assembly.GetType(name);
                if (t != null) return t;
            }
            Assert.Fail("Type not found: " + name);
            return null;
        }

        private static string[] Recap(string header) =>
            (string[])FindType("Cyverse.UI.LevelRecap").GetMethod("For").Invoke(null, new object[] { header });

        [TestCase("LEVEL 0 COMPLETE", "CIA Triad")]
        [TestCase("LEVEL 1 COMPLETE", "least privilege")]
        [TestCase("LEVEL 2 COMPLETE", "Containment")]
        [TestCase("LEVEL 3 COMPLETE", "hash")]
        [TestCase("LEVEL 4 COMPLETE", "router")]
        public void EveryLevel_HasAShortRecap(string header, string mustMention)
        {
            string[] points = Recap(header);
            Assert.That(points, Is.Not.Null, header + " has no recap.");
            Assert.That(points.Length, Is.InRange(3, 4), "A recap is three or four takeaways.");
            foreach (string p in points)
                Assert.That(p.Split(' ').Length, Is.LessThanOrEqualTo(32), "Keep each takeaway short: " + p);
            StringAssert.Contains(mustMention.ToLowerInvariant(), string.Join(" ", points).ToLowerInvariant());
        }

        [Test]
        public void UnknownHeader_HasNoRecap()
        {
            Assert.That(Recap("SOMETHING ELSE"), Is.Null);
        }

        private static string BriefingText(string typeName, int maxSlides)
        {
            var slides = (Array)FindType(typeName).GetMethod("BriefingSlides").Invoke(null, null);
            Assert.That(slides.Length, Is.InRange(1, maxSlides), typeName + " briefing is too long to read up front.");
            Type slideType = slides.GetType().GetElementType();
            FieldInfo title = slideType.GetField("title"), body = slideType.GetField("body");
            return string.Join(" ", slides.Cast<object>()
                .Select(s => title.GetValue(s) + " " + body.GetValue(s))).ToLowerInvariant();
        }

        [Test]
        public void IamBriefing_IsShort_AndKeepsAllFourSteps()
        {
            string text = BriefingText("Cyverse.Level.Level1IamContent", 3);
            foreach (string c in new[] { "identification", "authentication", "authorization", "accountability",
                         "something you know", "something you have", "something you are" })
                StringAssert.Contains(c, text);
        }

        [Test]
        public void CyberDefenseBriefing_IsShort_AndKeepsEveryConcept()
        {
            // Tonia's DETECT slide (Dec 2026) no longer says "isolate";
            // isolating an endpoint is taught by the Containment step and
            // exam question 3 instead.
            string text = BriefingText("Cyverse.Level.Level2Content", 3);
            foreach (string c in new[] { "security operations center", "siem", "alert fatigue", "edr", "endpoint",
                         "preparation", "detection", "containment", "eradication", "recovery",
                         "lessons learned", "chain-of-custody" })
                StringAssert.Contains(c, text);
        }

        [Test]
        public void CyberAttackBriefing_IsShort_AndKeepsEveryConcept()
        {
            string text = BriefingText("Cyverse.Level.Level4CyberAttackContent", 3);
            foreach (string c in new[] { "red team", "social engineering", "pivoting", "multi-factor authentication",
                         "least privilege", "endpoints", "router", "cloud" })
                StringAssert.Contains(c, text);
        }

        /// <summary>The Signal level recap: every piece of text on the results
        /// card is at least 18 units and inside the 72-unit safe margin.</summary>
        [UnityTest]
        [Timeout(90000)]
        public IEnumerator Results_AllTextReadable()
        {
            Type hudType = FindType("Cyverse.UI.HudUI");
            Type resultsType = FindType("Cyverse.UI.ResultsScreen");
            SceneManager.LoadScene("Hub", LoadSceneMode.Single);
            for (int i = 0; i < 30; i++)
            {
                yield return null;
                if (hudType.GetProperty("Instance").GetValue(null) != null
                    && resultsType.GetProperty("Instance").GetValue(null) != null) break;
            }
            object hud = hudType.GetProperty("Instance").GetValue(null);
            object results = resultsType.GetProperty("Instance").GetValue(null);
            Assert.That(hud, Is.Not.Null, "The Hub should build the HUD.");
            Assert.That(results, Is.Not.Null, "The Hub should have a results screen.");
            Canvas canvas = (Canvas)hudType.GetProperty("Canvas").GetValue(hud);
            for (int i = 0; i < 3; i++) yield return null;

            try
            {
                Action next = () => { };
                resultsType.GetMethod("Show").Invoke(results, new object[]
                {
                    420, 3, 4, 125f, "LEVEL 2 COMPLETE", "Certification Confirmed — SOC Analyst",
                    "Level 3 — Digital Forensics is now unlocked in the Hub.", "Level 2", 550,
                    "Continue to the Forensics Lab", next,
                });
                for (int i = 0; i < 4; i++) yield return null;

                Transform card = canvas.transform.Find("ResultsCard");
                Assert.That(card, Is.Not.Null, "ResultsCard is missing from the HUD canvas");
                Assert.That(card.gameObject.activeInHierarchy, Is.True, "The results card should be showing");
                Assert.That(card.GetComponentsInChildren<Text>(false).Length, Is.GreaterThan(8),
                    "The card should show its title, tiles, recap and buttons");
                UiReadability.AssertReadable(canvas, 72f, card);
            }
            finally
            {
                PlayerPrefs.DeleteKey("cv_best_Hub");
            }
        }

        /// <summary>The Continue button takes the same action as Enter.</summary>
        [UnityTest]
        [Timeout(90000)]
        public IEnumerator Results_ContinueButtonClick_RunsTheContinueAction()
        {
            Type hudType = FindType("Cyverse.UI.HudUI");
            Type resultsType = FindType("Cyverse.UI.ResultsScreen");
            SceneManager.LoadScene("Hub", LoadSceneMode.Single);
            for (int i = 0; i < 30; i++)
            {
                yield return null;
                if (hudType.GetProperty("Instance").GetValue(null) != null
                    && resultsType.GetProperty("Instance").GetValue(null) != null) break;
            }
            object results = resultsType.GetProperty("Instance").GetValue(null);
            Assert.That(results, Is.Not.Null, "The Hub should have a results screen.");
            for (int i = 0; i < 3; i++) yield return null;

            try
            {
                int continued = 0;
                Action next = () => continued++;
                resultsType.GetMethod("Show").Invoke(results, new object[]
                {
                    420, 3, 4, 125f, "LEVEL 2 COMPLETE", "Certification Confirmed — SOC Analyst",
                    "Level 3 — Digital Forensics is now unlocked in the Hub.", "Level 2", 550,
                    "Continue to the Forensics Lab", next,
                });
                for (int i = 0; i < 4; i++) yield return null;

                var button = (GameObject)resultsType.GetField("continueButton",
                    BindingFlags.Instance | BindingFlags.NonPublic).GetValue(results);
                Assert.That(button.activeInHierarchy, Is.True, "The continue button should be showing");
                // Past the accidental-click guard, as Enter is.
                resultsType.GetField("shownAt", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(results, Time.unscaledTime - 5f);
                button.GetComponent<Button>().onClick.Invoke();
                Assert.That(continued, Is.EqualTo(1), "Clicking Continue should run the continue action once");
            }
            finally
            {
                PlayerPrefs.DeleteKey("cv_best_Hub");
            }
        }
    }
}
