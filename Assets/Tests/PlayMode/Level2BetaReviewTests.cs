using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Cyverse.Tests
{
    /// <summary>Level 2 (Cyber Defense) edits from Tonia's beta analysis:
    /// MONITOR / DETECT / RESPOND briefing, a beacon to the SOC door after
    /// the briefing, step names on both sides of the playbook cards, her six
    /// step definitions, the reworded exam and the recap.</summary>
    public sealed class Level2BetaReviewTests
    {
        private const string Content = "Cyverse.Level.Level2Content";
        private object savedGuidance;

        [SetUp]
        public void Remember()
        {
            Type settings = FindType("Cyverse.Settings.AccessibilitySettings");
            savedGuidance = settings.GetField("Guidance").GetValue(null);
            FindType("Cyverse.Core.HardMode").GetMethod("End").Invoke(null, null);
        }

        [TearDown]
        public void Restore()
        {
            FindType("Cyverse.Settings.AccessibilitySettings").GetField("Guidance").SetValue(null, savedGuidance);
        }

        // ---- Content ------------------------------------------------------------------

        [Test]
        public void Briefing_IsMonitorDetectRespond()
        {
            Array slides = (Array)FindType(Content).GetMethod("BriefingSlides").Invoke(null, null);
            Assert.That(slides.Length, Is.EqualTo(3));
            FieldInfo title = slides.GetType().GetElementType().GetField("title");
            FieldInfo body = slides.GetType().GetElementType().GetField("body");
            string[] titles = slides.Cast<object>().Select(s => (string)title.GetValue(s)).ToArray();
            StringAssert.StartsWith("MONITOR", titles[0]);
            StringAssert.Contains("(SIEM)", titles[0]);
            StringAssert.StartsWith("DETECT", titles[1]);
            StringAssert.Contains("(EDR)", titles[1]);
            StringAssert.StartsWith("RESPOND", titles[2]);
            string all = string.Join(" ", slides.Cast<object>().Select(s => (string)body.GetValue(s)));
            Assert.That(all, Does.Not.Contain("WATCH").And.Not.Contain("CATCH"),
                "The old Watch / Catch wording is replaced.");
            StringAssert.Contains("MONITORS for suspicious activity", all);
            StringAssert.Contains("EDR looks beyond the file names", all);
        }

        [Test]
        public void Playbook_HasTheSixDefinitionsFromTheReview()
        {
            string[] steps = (string[])FindType(Content).GetMethod("PlaybookSteps").Invoke(null, null);
            string[] why = (string[])FindType(Content).GetMethod("PlaybookWhy").Invoke(null, null);
            Assert.That(why.Length, Is.EqualTo(steps.Length));
            Assert.That(why[0], Is.EqualTo("Have the tools, plans and procedures ready before an incident occurs."));
            Assert.That(why[1], Is.EqualTo("Identify suspicious activity and confirm whether a security incident has occurred."));
            Assert.That(why[2], Is.EqualTo("Isolate affected devices and systems to prevent the threat from spreading."));
            Assert.That(why[3], Is.EqualTo("Remove malware, malicious files, and the root cause of the incident."));
            Assert.That(why[4], Is.EqualTo("Restore affected systems and verify they are safe to use."));
            Assert.That(why[5], Is.EqualTo("Review what happened and improve security to prevent similar incidents."));
        }

        [Test]
        public void ExamOrderQuestion_WrongChoicesDropSteps()
        {
            Array bank = (Array)FindType(Content).GetMethod("ExamQuestions").Invoke(null, null);
            object q4 = bank.GetValue(3);
            Type qt = q4.GetType();
            Assert.That((string)qt.GetField("question").GetValue(q4),
                Is.EqualTo("Which is the correct order to respond to a security incident?"));
            string[] options = (string[])qt.GetField("options").GetValue(q4);
            int correct = (int)qt.GetField("correctIndex").GetValue(q4);
            Assert.That(options[correct],
                Is.EqualTo("Preparation, Detection, Containment, Eradication, Recovery, Lessons Learned"));
            for (int i = 0; i < options.Length; i++)
            {
                if (i == correct) continue;
                Assert.That(options[i], Does.Not.Contain("Preparation").And.Not.Contain("Lessons Learned"),
                    "The wrong choices leave steps out.");
            }
        }

        [Test]
        public void Recap_UsesMonitorDetectRespond()
        {
            string[] recap = (string[])FindType("Cyverse.UI.LevelRecap").GetMethod("For")
                .Invoke(null, new object[] { "LEVEL 2 COMPLETE" });
            Assert.That(recap.Length, Is.EqualTo(4));
            StringAssert.StartsWith("<b>Monitor with a SIEM.</b>", recap[0]);
            StringAssert.StartsWith("<b>Detect with EDR.</b>", recap[1]);
            StringAssert.StartsWith("<b>Respond in order.</b>", recap[2]);
            StringAssert.StartsWith("<b>Protect the evidence.</b>", recap[3]);
            foreach (string line in recap)
                Assert.That(line, Does.Not.Contain("  "), "Double spaces count as extra words in the recap check.");
        }

        // ---- In the scene ---------------------------------------------------------------

        [UnityTest]
        [Timeout(60000)]
        public IEnumerator BriefingSlides_FitTheScreenWithoutBeingCutOff()
        {
            yield return LoadLevel2();
            Type stationType = FindType("Cyverse.Interaction.VideoStation");
            Object station = Object.FindObjectOfType(stationType);
            Assert.That(station, Is.Not.Null);
            var title = (TextMeshPro)stationType.GetField("titleText").GetValue(station);
            var body = (TextMeshPro)stationType.GetField("bodyText").GetValue(station);
            Assert.That(title, Is.Not.Null);
            Assert.That(body, Is.Not.Null);

            Array slides = (Array)FindType(Content).GetMethod("BriefingSlides").Invoke(null, null);
            FieldInfo slideTitle = slides.GetType().GetElementType().GetField("title");
            FieldInfo slideBody = slides.GetType().GetElementType().GetField("body");
            foreach (object slide in slides)
            {
                title.text = (string)slideTitle.GetValue(slide);
                body.text = (string)slideBody.GetValue(slide);
                title.ForceMeshUpdate();
                body.ForceMeshUpdate();
                Assert.That(title.isTextTruncated, Is.False, "Title cut off: " + title.text);
                Assert.That(body.isTextTruncated, Is.False, "Body cut off: " + title.text);
                Assert.That(body.fontSize, Is.GreaterThanOrEqualTo(body.fontSizeMin - 0.01f));
            }
        }

        [UnityTest]
        [Timeout(60000)]
        public IEnumerator PlaybookCards_ShowTheirStepOnBothSides()
        {
            yield return LoadLevel2();
            yield return null;
            Type cardType = FindType("Cyverse.Interaction.Carryable");
            int cards = 0;
            foreach (Object c in Object.FindObjectsOfType(cardType))
            {
                string id = (string)cardType.GetField("id").GetValue(c);
                if (!id.StartsWith("ir_")) continue;
                Transform card = ((Component)c).transform;
                Transform back = card.Find("BackLabel");
                Assert.That(back, Is.Not.Null, id + " has no label on its back cover.");
                TextMesh front = null;
                foreach (TextMesh tm in card.GetComponentsInChildren<TextMesh>(true))
                    if (tm.transform.parent == card && tm.transform != back) { front = tm; break; }
                Assert.That(front, Is.Not.Null);
                TextMesh backText = back.GetComponent<TextMesh>();
                Assert.That(backText.text, Is.EqualTo(front.text));
                Assert.That(Vector3.Dot(front.transform.forward, back.forward), Is.LessThan(-0.99f),
                    id + ": the back label faces the other way.");
                Assert.That(Mathf.Sign(back.localPosition.z), Is.Not.EqualTo(Mathf.Sign(front.transform.localPosition.z)),
                    id + ": the back label sits on the other cover.");
                cards++;
            }
            Assert.That(cards, Is.EqualTo(6));
        }

        [UnityTest]
        [Timeout(60000)]
        public IEnumerator AfterTheBriefing_BeaconMarksTheSocDoor_UntilThePlayerIsThrough()
        {
            Type settings = FindType("Cyverse.Settings.AccessibilitySettings");
            settings.GetField("Guidance").SetValue(null,
                Enum.Parse(FindType("Cyverse.Settings.AccessibilitySettings+GuidanceLevel"), "Full"));
            yield return LoadLevel2();

            Type managerType = FindType("Cyverse.Level.Level2Manager");
            object manager = managerType.GetProperty("Instance").GetValue(null);
            Assert.That(manager, Is.Not.Null);
            MethodInfo guidance = managerType.GetMethod("UpdateGuidance", BindingFlags.Instance | BindingFlags.NonPublic);
            Type beaconType = FindType("Cyverse.Level.ObjectiveBeacon");
            Type doorType = FindType("Cyverse.Interaction.LockedDoor");
            var door = (Component)Object.FindObjectOfType(doorType);
            Assert.That(door, Is.Not.Null);

            managerType.GetMethod("OnBriefingCompleted", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(manager, null);
            yield return null;
            guidance.Invoke(manager, null);
            object beacon = beaconType.GetProperty("Instance").GetValue(null);
            Assert.That(beaconType.GetProperty("Target").GetValue(beacon), Is.SameAs(door.transform),
                "Right after the briefing the beacon marks the SOC FLOOR door.");
            Assert.That((bool)managerType.GetProperty("HasEnteredSoc").GetValue(manager), Is.False);

            // Walk the player through the door.
            Type playerType = FindType("Cyverse.Player.FirstPersonController");
            var player = (Component)Object.FindObjectOfType(playerType);
            Assert.That(player, Is.Not.Null);
            var controller = player.GetComponent<CharacterController>();
            if (controller != null) controller.enabled = false;
            player.transform.position = door.transform.position + door.transform.forward * 3f + Vector3.up * 1f;
            if (controller != null) controller.enabled = true;
            yield return null;
            guidance.Invoke(manager, null);

            Assert.That((bool)managerType.GetProperty("HasEnteredSoc").GetValue(manager), Is.True);
            Transform target = (Transform)beaconType.GetProperty("Target").GetValue(beacon);
            Assert.That(target, Is.Not.SameAs(door.transform), "Inside the SOC the beacon moves on to the alert board.");
            Object siem = Object.FindObjectOfType(FindType("Cyverse.Interaction.SiemConsole"));
            Assert.That(target, Is.SameAs(((Component)siem).transform));
        }

        private static IEnumerator LoadLevel2()
        {
            SceneManager.LoadScene("Level2_CyberDefense", LoadSceneMode.Single);
            yield return null;
            yield return null;
            yield return null;
        }

        private static Type FindType(string fullName)
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type type = assembly.GetType(fullName, false);
                if (type != null) return type;
            }
            Assert.Fail("Type not found: " + fullName);
            return null;
        }
    }
}
