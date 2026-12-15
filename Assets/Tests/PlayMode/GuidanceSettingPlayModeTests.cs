using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Cyverse.Tests
{
    /// <summary>Settings → Guidance lets experienced players turn the objective
    /// marker, floor trail and guide drone down or off. The Forensics briefing
    /// stays short enough to read in one sitting.</summary>
    public sealed class GuidanceSettingPlayModeTests
    {
        private const string SettingsType = "Cyverse.Settings.AccessibilitySettings";
        private GameObject target;
        private object savedGuidance;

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

        private static void SetGuidance(string level)
        {
            Type settings = FindType(SettingsType);
            Type levels = FindType(SettingsType + "+GuidanceLevel");
            settings.GetField("Guidance").SetValue(null, Enum.Parse(levels, level));
        }

        [SetUp]
        public void Remember()
        {
            savedGuidance = FindType(SettingsType).GetField("Guidance").GetValue(null);
            FindType("Cyverse.Core.HardMode").GetMethod("End").Invoke(null, null);
        }

        [TearDown]
        public void Restore()
        {
            FindType(SettingsType).GetField("Guidance").SetValue(null, savedGuidance);
            if (target != null) Object.Destroy(target);
            Type beaconType = FindType("Cyverse.Level.ObjectiveBeacon");
            var beacon = beaconType.GetProperty("Instance").GetValue(null) as Component;
            if (beacon != null) beaconType.GetMethod("Hide").Invoke(beacon, null);
        }

        private Transform Point()
        {
            target = new GameObject("GuidanceTestTarget");
            target.transform.position = new Vector3(0f, 600f, 0f);
            Type beaconType = FindType("Cyverse.Level.ObjectiveBeacon");
            var beacon = (Component)beaconType.GetMethod("Ensure").Invoke(null, null);
            beaconType.GetMethod("PointAt").Invoke(beacon,
                new object[] { target.transform, "TEST", Color.yellow, 2.9f });
            return beaconType.GetProperty("Target").GetValue(beacon) as Transform;
        }

        [UnityTest]
        public IEnumerator Full_And_Light_KeepTheMarker()
        {
            foreach (string level in new[] { "Full", "Light" })
            {
                SetGuidance(level);
                Assert.That(Point(), Is.Not.Null, level + " guidance keeps the objective marker.");
                Object.Destroy(target);
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator Off_HidesTheMarker()
        {
            SetGuidance("Off");
            Assert.That(Point(), Is.Null, "Off hides the marker; the trail and drone follow it.");
            yield return null;
        }

        [Test]
        public void ForensicsBriefing_UsesReviewedTextAndAllowsReadingTime()
        {
            Type caseType = FindType("Cyverse.Forensics.InvestigationCase");
            var slides = (Array)caseType.GetMethod("BriefingSlides").Invoke(null, null);
            Assert.That(slides.Length, Is.EqualTo(6));
            string[] reviewed =
            {
                "A phishing campaign targeted CyVerse this morning and the SOC seized the work phone that was placed in the security locker. Now that you have the phone, your mission is to: complete a chain-of-custody form, examine the device, uncover the evidence, and trace the attacker’s infrastructure.",
                "Evidence is only reliable if its handling is properly documented. A chain-of-custody record tracks: WHO handled the device, WHAT was transferred, WHEN it happened, WHERE it happened, and WHY it was transferred. Because the phone transferred from the SOC to you, record the transfer in the lab, seal the evidence, and have both parties sign.",
                "A hash, such as SHA-256, is a digital fingerprint of a device image. Calculate the hash when the image is created. Calculate it again when the image is received. Compare the two values. Matching hashes confirm that the two images are identical. Missing records or signatures can make evidence harder to defend in court, even when the evidence itself is authentic.",
                "Digital forensics analysts never work directly on the original device. They work from a verified forensic copy. Before processing the image, configure the forensic tool: select the case type, identify the device, and choose what data to extract. The tool then processes the forensic copy and organizes the results into artifacts, such as messages, email, apps, network activity, and system records.",
            };
            Type slideType = slides.GetType().GetElementType();
            for (int i = 0; i < slides.Length; i++)
            {
                object slide = slides.GetValue(i);
                string body = (string)slideType.GetField("body").GetValue(slide);
                if (i < reviewed.Length) Assert.That(body, Is.EqualTo(reviewed[i]));
                int words = body.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).Length;
                float duration = (float)slideType.GetField("duration").GetValue(slide);
                Assert.That(duration, Is.GreaterThanOrEqualTo(words / 3f), $"Slide {i + 1}");
            }
        }
    }
}
