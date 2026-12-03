using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Cyverse.Tests
{
    /// <summary>Survey review items 7 to 14: clearer I/AM, fairer Forensics
    /// tagging, easier-to-read Level 4 games, tuned movement, smaller rooms,
    /// tooltips on the email and chat screens, skippable tutorials and freer
    /// movement.</summary>
    public sealed class SurveyFixesPlayModeTests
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

        private static IEnumerator Load(string scene)
        {
            SceneManager.LoadScene(scene, LoadSceneMode.Single);
            for (int i = 0; i < 6; i++) yield return null;
        }

        private static object StaticProp(string type, string name) =>
            FindType(type).GetProperty(name, BindingFlags.Public | BindingFlags.Static).GetValue(null);

        // ---- 7: I/AM ---------------------------------------------------------------

        [Test]
        public void IamBriefing_NamesTheStationForEachStep()
        {
            var slides = (Array)FindType("Cyverse.Level.Level1IamContent").GetMethod("BriefingSlides").Invoke(null, null);
            FieldInfo body = slides.GetType().GetElementType().GetField("body");
            string text = "";
            foreach (object s in slides) text += " " + ((string)body.GetValue(s)).ToLowerInvariant();
            foreach (string station in new[] { "badge", "mfa vault", "data crate", "log" })
                StringAssert.Contains(station, text);
        }

        [Test]
        public void IamSteps_EachHaveAPlainMeaning()
        {
            Type content = FindType("Cyverse.Level.Level1IamContent");
            MethodInfo meaning = content.GetMethod("StepMeaning");
            foreach (string field in new[] { "StepIdentification", "StepAuthentication", "StepAuthorization", "StepAccountability" })
            {
                string step = (string)content.GetField(field).GetRawConstantValue();
                Assert.That((string)meaning.Invoke(null, new object[] { step }), Is.Not.Empty, step);
            }
        }

        // ---- 8: Forensics tagging ----------------------------------------------------

        [TestCase(0, false, 120)]
        [TestCase(1, false, 90)]
        [TestCase(2, false, 60)]
        [TestCase(0, true, 60)]
        [TestCase(1, true, 45)]
        public void ForensicsWrongTag_CostsLessThanBefore(int wrong, bool hint, int expected)
        {
            Type q = FindType("Cyverse.Forensics.CaseQuestion");
            object question = Activator.CreateInstance(q, "prompt", "id", "finding", "hint", 120);
            q.GetField("WrongAttempts").SetValue(question, wrong);
            q.GetField("HintUsed").SetValue(question, hint);
            Assert.That((int)q.GetMethod("Award").Invoke(question, null), Is.EqualTo(expected));
        }

        // ---- 9: Level 4 readability -------------------------------------------------------

        [Test]
        public void ArcadeCabinet_IsDrawnLarger()
        {
            float scale = (float)FindType("Cyverse.UI.ArcadeRound").GetField("ReadScale").GetRawConstantValue();
            Assert.That(scale, Is.GreaterThan(1.1f));
        }

        // ---- 11: room size -------------------------------------------------------------------

        [UnityTest]
        [Timeout(60000)]
        public IEnumerator ForensicsLab_AndBriefingRooms_AreNarrower_WithEveryStationInside()
        {
            yield return Load("Level3_Forensics");
            for (int i = 0; i < 4; i++) yield return null;
            float south = (float)StaticProp("Cyverse.Level.RoomFit", "SouthHalfWidth");
            float north = (float)StaticProp("Cyverse.Level.RoomFit", "NorthHalfWidth");
            Assert.That(south, Is.InRange(12f, 16.5f), "The Forensics briefing room should be narrowed.");
            Assert.That(north, Is.InRange(12f, 16.5f), "The Forensics lab should be narrowed.");
            Assert.That(GameObject.Find("RoomFit_Wall_E"), Is.Not.Null);
            AssertInteractablesInside(Mathf.Max(south, north));

            yield return Load("Level1_IAM");
            for (int i = 0; i < 4; i++) yield return null;
            Assert.That((float)StaticProp("Cyverse.Level.RoomFit", "SouthHalfWidth"), Is.GreaterThan(0f),
                "The Level 1 briefing room should be narrowed.");
            Assert.That((float)StaticProp("Cyverse.Level.RoomFit", "NorthHalfWidth"), Is.EqualTo(0f),
                "The Level 1 task room uses its full width and stays as it is.");
        }

        private static void AssertInteractablesInside(float half)
        {
            Type interactable = FindType("Cyverse.Interaction.IInteractable");
            foreach (MonoBehaviour b in Object.FindObjectsOfType<MonoBehaviour>())
            {
                if (!interactable.IsInstanceOfType(b)) continue;
                Vector3 p = b.transform.position;
                if (Mathf.Abs(p.z) > 20f) continue; // the room seen through the locker window
                Assert.That(Mathf.Abs(p.x), Is.LessThan(half), b.name + " is outside the narrowed room.");
            }
        }

        // ---- 12: tooltips ------------------------------------------------------------------------

        [Test]
        public void EmailAndChatFields_HaveTooltips()
        {
            Type explorer = FindType("Cyverse.Forensics.EvidenceExplorer");
            Type category = FindType("Cyverse.Forensics.ArtifactCategory");
            MethodInfo tip = explorer.GetMethod("FieldTip");
            object email = Enum.Parse(category, "Email"), chats = Enum.Parse(category, "Chats"),
                network = Enum.Parse(category, "Network");
            foreach (string f in new[] { "From", "To", "Link" })
                Assert.That(tip.Invoke(null, new[] { email, f }), Is.Not.Null, "Email field " + f);
            foreach (string f in new[] { "From", "Direction", "Account", "In CyVerse directory" })
                Assert.That(tip.Invoke(null, new[] { chats, f }), Is.Not.Null, "Chat field " + f);
            Assert.That(tip.Invoke(null, new[] { network, "From" }), Is.Null, "Tips are for the email and chat screens.");
        }

        [Test]
        public void SpotThePhishMessages_HaveTooltipsForEachPart()
        {
            Type round = FindType("Cyverse.UI.SpotPhishRound");
            var messages = (Array)round.GetField("Messages").GetValue(null);
            MethodInfo tip = round.GetMethod("TipFor");
            foreach (object m in messages)
                foreach (string part in new[] { "app", "sender", "body" })
                    Assert.That((string)tip.Invoke(null, new[] { m, part }), Is.Not.Empty);
        }

        // ---- 13 and 14: skipping and freer movement -------------------------------------------------

        [UnityTest]
        [Timeout(60000)]
        public IEnumerator LockedBriefingDoor_SecondPress_SkipsTheBriefing_AndOpens()
        {
            yield return Load("Level1_IAM");
            Type doorType = FindType("Cyverse.Interaction.LockedDoor");
            Type stationType = FindType("Cyverse.Interaction.VideoStation");
            Object door = Object.FindObjectOfType(doorType);
            Object station = Object.FindObjectOfType(stationType);
            Assert.That(door, Is.Not.Null);
            Assert.That(station, Is.Not.Null);
            Assert.That((bool)doorType.GetProperty("IsLocked").GetValue(door), Is.True);

            MethodInfo interact = doorType.GetMethod("Interact");
            interact.Invoke(door, new object[] { null });
            yield return null;
            Assert.That((bool)doorType.GetProperty("IsLocked").GetValue(door), Is.True, "One press only explains.");
            interact.Invoke(door, new object[] { null });
            yield return null;
            Assert.That((bool)stationType.GetProperty("HasCompletedOnce").GetValue(station), Is.True);
            Assert.That((bool)doorType.GetProperty("IsLocked").GetValue(door), Is.False, "A second press skips and opens.");
        }

        [Test]
        public void Conversations_DoNotFreezeWalking_ButScansDo()
        {
            Type state = FindType("Cyverse.Core.GameState");
            FieldInfo dialogue = state.GetField("DialogueActive");
            FieldInfo talking = state.GetField("ConversationPlaying");
            PropertyInfo locked = state.GetProperty("MovementLocked");
            PropertyInfo busy = state.GetProperty("Busy");
            try
            {
                dialogue.SetValue(null, true);
                talking.SetValue(null, true);
                Assert.That((bool)locked.GetValue(null), Is.False, "Walking continues while someone talks.");
                Assert.That((bool)busy.GetValue(null), Is.True, "Interacting still waits for the conversation.");
                talking.SetValue(null, false);
                Assert.That((bool)locked.GetValue(null), Is.True, "A scan still holds the player.");
            }
            finally
            {
                dialogue.SetValue(null, false);
                talking.SetValue(null, false);
            }
        }
    }
}
