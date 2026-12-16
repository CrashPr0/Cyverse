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
        public void ForensicsBriefing_IsSixSlidesOrFewer()
        {
            Type caseType = FindType("Cyverse.Forensics.InvestigationCase");
            var slides = (Array)caseType.GetMethod("BriefingSlides").Invoke(null, null);
            Assert.That(slides.Length, Is.InRange(1, 6),
                "Playtesters found eleven briefing slides too many to read.");
        }
    }
}
