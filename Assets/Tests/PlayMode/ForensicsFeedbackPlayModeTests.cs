using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Cyverse.Tests
{
    public sealed class ForensicsFeedbackPlayModeTests
    {
        private Object explorer;
        private object phone, investigation;

        private object Current => investigation.GetType().GetProperty("Current").GetValue(investigation);

        private IEnumerator OpenQuestion(int caseIndex, int questionIndex)
        {
            yield return SceneManager.LoadSceneAsync("Level3_Forensics");
            yield return null;
            var consoleType = Type.GetType("Cyverse.Interaction.ForensicsConsole, Assembly-CSharp", true);
            var console = Object.FindObjectOfType(consoleType);
            phone = consoleType.GetProperty("Phone").GetValue(console);
            phone.GetType().GetField("Processed").SetValue(phone, true);
            investigation = ((Array)consoleType.GetProperty("Cases").GetValue(console)).GetValue(caseIndex);
            for (int i = 0; i < questionIndex; i++)
                Current.GetType().GetField("Answered").SetValue(Current, true);

            explorer = Object.FindObjectOfType(Type.GetType("Cyverse.Forensics.EvidenceExplorer, Assembly-CSharp", true));
            explorer.GetType().GetMethod("Open").Invoke(explorer, new[] { phone, investigation, null });
            yield return null;
        }

        private string Tag(string id)
        {
            var artifact = phone.GetType().GetMethod("Find").Invoke(phone, new object[] { id });
            var category = artifact.GetType().GetField("category").GetValue(artifact);
            var categories = (Array)phone.GetType().GetField("Categories").GetValue(null);
            Assert.That(GameplayActionTestDriver.Choose(explorer, Array.IndexOf(categories, category)), Is.True);
            var visible = (IList)explorer.GetType().GetProperty("VisibleArtifacts").GetValue(explorer);
            Assert.That(GameplayActionTestDriver.Select(explorer, visible.IndexOf(artifact), 0), Is.True, id);
            Assert.That(GameplayActionTestDriver.Submit(explorer), Is.True);
            return (string)explorer.GetType().GetProperty("Feedback").GetValue(explorer);
        }

        [UnityTest]
        public IEnumerator ConfidentialPhotos_OnlyTheEarliestAnswersTheQuestion()
        {
            yield return OpenQuestion(1, 2);
            object question = Current;
            foreach (string id in new[] { "img_clients", "img_salaries", "img_mna" })
            {
                StringAssert.Contains("Yes, that's confidential too, but it isn't the first one. Check when each was taken.",
                    Tag(id));
                Assert.That(Current, Is.SameAs(question));
            }
            Assert.That(question.GetType().GetField("WrongAttempts").GetValue(question), Is.EqualTo(3));
            StringAssert.Contains("TAGGED AS EVIDENCE", Tag("img_payroll"));
            Assert.That(Current, Is.Not.SameAs(question));
            Assert.That(GameplayActionTestDriver.Cancel(explorer), Is.True);
        }

        [UnityTest]
        public IEnumerator NetworkNotes_DistinguishLookupFromTrafficAndPivot()
        {
            yield return OpenQuestion(0, 4);
            StringAssert.Contains("That's a DNS lookup: the phone asked where the site lives. Find the Gold Claim app sending data.",
                Tag("dns_spartan"));
            Assert.That(Current.GetType().GetField("WrongAttempts").GetValue(Current), Is.EqualTo(1));
            foreach (string id in new[] { "net_mail", "net_chat" })
            {
                string feedback = Tag(id);
                StringAssert.Contains("That's normal traffic from a known app.", feedback);
                StringAssert.Contains("Free hint:", feedback);
            }
            StringAssert.Contains("TAGGED AS EVIDENCE", Tag("net_goldclaim"));
            StringAssert.Contains("Right list, different item.", Tag("dns_news"));
            StringAssert.Contains("That's the domain you already know. Find a different domain on the same IP.",
                Tag("dns_spartan"));
            Assert.That(GameplayActionTestDriver.Cancel(explorer), Is.True);
        }
    }
}
