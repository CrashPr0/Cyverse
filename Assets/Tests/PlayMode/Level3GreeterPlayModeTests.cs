using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Cyverse.Tests
{
    public sealed class Level3GreeterPlayModeTests
    {
        [UnityTest]
        public IEnumerator LabGuide_WelcomesOnceWithoutBlockingRetrieval()
        {
            yield return SceneManager.LoadSceneAsync("Level3_Forensics");
            yield return null;
            yield return null;
            var guide = Object.FindObjectsOfType<Transform>().Single(t => t.name == "ForensicsGreeter");
            var locker = Object.FindObjectOfType(System.Type.GetType("Cyverse.Interaction.EvidenceLocker, Assembly-CSharp", true));
            Assert.That(Vector3.Distance(guide.position, ((Component)locker).transform.position), Is.LessThan(2.2f));

            var caption = GameObject.Find("CaptionText").GetComponent<Text>();
            StringAssert.Contains("Welcome to the Digital Forensics Lab.", caption.text);
            var state = System.Type.GetType("Cyverse.Core.GameState, Assembly-CSharp", true);
            Assert.That(state.GetProperty("Busy").GetValue(null), Is.False);
            Assert.That(GameplayActionTestDriver.RunDeterministicAction("RetrieveEvidenceDevice", locker), Is.True);
            Assert.That(locker.GetType().GetProperty("DeviceRetrieved").GetValue(locker), Is.True);

            foreach (string line in new[] { "Take the seized device from the evidence locker.",
                         "Then head to the board for your security briefing.", "" })
            {
                float deadline = Time.realtimeSinceStartup + 8f;
                while (line.Length == 0 ? caption.text.Length > 0 : !caption.text.EndsWith(line))
                {
                    Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline), line);
                    yield return null;
                }
            }
            yield return new WaitForSeconds(0.5f);
            Assert.That(caption.text, Is.Empty);
        }
    }
}
