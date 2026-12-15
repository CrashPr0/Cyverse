using System.Collections;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Cyverse.Tests
{
    public sealed class CustodyAcceptancePlayModeTests
    {
        [UnityTest]
        public IEnumerator SignedEntry_EmphasizesAcceptanceOnSubmitAndReopen()
        {
            yield return SceneManager.LoadSceneAsync("Level3_Forensics");
            yield return null;

            var type = System.Type.GetType("Cyverse.Forensics.ChainOfCustodyForm, Assembly-CSharp", true);
            var form = Object.FindObjectOfType(type);
            Assert.That(form, Is.Not.Null);
            type.GetMethod("Open").Invoke(form, null);
            yield return null;

            var card = GameObject.Find("ChainOfCustodyForm").transform;
            var feedback = card.Find("Feedback").GetComponent<TMP_Text>();
            for (int field = 0; field < 4; field++)
                Assert.That(GameplayActionTestDriver.Select(form, field, GameplayActionTestDriver.CustodyAnswer(field)), Is.True);
            Assert.That(feedback.text, Is.EqualTo("4/4 blanks completed"));
            Assert.That(feedback.fontSize, Is.EqualTo(19f));
            Assert.That(feedback.fontStyle, Is.EqualTo(FontStyles.Normal));

            Assert.That(GameplayActionTestDriver.Submit(form), Is.True);
            AssertAccepted(feedback);
            Assert.That(GameplayActionTestDriver.Cancel(form), Is.True);
            type.GetMethod("Open").Invoke(form, null);
            AssertAccepted(feedback);
            Assert.That(GameplayActionTestDriver.Cancel(form), Is.True);
        }

        private static void AssertAccepted(TMP_Text feedback)
        {
            Assert.That(feedback.text, Is.EqualTo(
                "[OK] CUSTODY ACCEPTED - entry 2 signed and logged. Evidence cleared for analysis."));
            Assert.That(feedback.fontSize, Is.EqualTo(24f));
            Assert.That(feedback.fontStyle, Is.EqualTo(FontStyles.Bold));
        }
    }
}
