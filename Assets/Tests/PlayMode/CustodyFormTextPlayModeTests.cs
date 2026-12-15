using System.Collections;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Cyverse.Tests
{
    public sealed class CustodyFormTextPlayModeTests
    {
        [UnityTest]
        public IEnumerator Intro_ExplainsHandoffAndFitsAboveItem()
        {
            yield return SceneManager.LoadSceneAsync("Level3_Forensics");
            yield return null;

            var type = System.Type.GetType("Cyverse.Forensics.ChainOfCustodyForm, Assembly-CSharp", true);
            var form = Object.FindObjectOfType(type);
            Assert.That(form, Is.Not.Null);
            type.GetMethod("Open").Invoke(form, null);
            yield return null;

            var card = GameObject.Find("ChainOfCustodyForm").transform;
            var intro = card.Find("Instructions").GetComponent<TMP_Text>();
            var item = card.Find("ItemBlock").GetComponent<RectTransform>();
            Assert.That(intro.text, Is.EqualTo(
                "<color=#E5A823><b>WHY A SECOND ENTRY?</b></color> This is the original record started by the SOC. The device has now changed hands again, from the SOC to Digital Forensics. Every transfer must be documented in its own entry, even when the transfer happens within the same department.\n" +
                "<color=#E5A823><b>YOUR TASK:</b></color> Complete Entry 2 to document the handoff.\n" +
                "Remember: A missing entry creates a gap in the chain-of-custody and can make the evidence vulnerable to challenges in court."));

            intro.ForceMeshUpdate();
            var rect = intro.rectTransform;
            Assert.That(intro.preferredHeight, Is.LessThanOrEqualTo(rect.rect.height));
            Assert.That(rect.localPosition.y + rect.rect.yMin,
                Is.GreaterThanOrEqualTo(item.localPosition.y + item.rect.yMax));
            Assert.That(GameplayActionTestDriver.Cancel(form), Is.True);
        }
    }
}
