using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;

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
            string text = BriefingText("Cyverse.Level.Level2Content", 3);
            foreach (string c in new[] { "security operations center", "siem", "alert fatigue", "edr", "endpoint",
                         "isolate", "preparation", "detection", "containment", "eradication", "recovery",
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
    }
}
