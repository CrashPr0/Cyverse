using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Cyverse.Tests
{
    /// <summary>
    /// Tonia's beta review: players reached the MFA vault without knowing what
    /// to do. After the briefing, walking up to the vault plays its
    /// instructions once, and the player can still look around meanwhile.
    /// </summary>
    public class MfaVaultGuideTests
    {
        [UnityTest]
        [Timeout(20000)]
        public IEnumerator Vault_ExplainsItsFactorsOnceWhenThePlayerArrives()
        {
            SceneManager.LoadScene("Level1_IAM", LoadSceneMode.Single);
            yield return null;
            yield return null;

            Type specialistType = FindType("Cyverse.Interaction.MfaSpecialist");
            Type gauntletType = FindType("Cyverse.Interaction.MfaGauntlet");
            Type dialogueType = FindType("Cyverse.Dialogue.DialogueManager");
            Type contentType = FindType("Cyverse.Level.Level1IamContent");
            var specialist = (Component)UnityEngine.Object.FindObjectOfType(specialistType);
            var gauntlet = (Component)UnityEngine.Object.FindObjectOfType(gauntletType);
            Assert.That(specialist, Is.Not.Null);
            Assert.That(gauntlet, Is.Not.Null);

            var lines = (IList)contentType.GetMethod("VaultGuide").Invoke(null, null);
            Assert.That(lines.Count, Is.EqualTo(2));
            PropertyInfo guidePlayed = gauntletType.GetProperty("GuidePlayed");
            object dialogue = dialogueType.GetProperty("Instance").GetValue(null);
            PropertyInfo isPlaying = dialogueType.GetProperty("IsPlaying");
            Camera cam = Camera.main;
            Assert.That(cam, Is.Not.Null);

            // Before the briefing the vault stays quiet, even up close.
            cam.transform.position = gauntlet.transform.position - gauntlet.transform.forward * 2.5f + Vector3.up * 1.6f;
            yield return null;
            yield return null;
            Assert.That((bool)guidePlayed.GetValue(gauntlet), Is.False, "The specialist explains MFA first.");

            Assert.That(GameplayActionTestDriver.Interact(specialist), Is.True);
            yield return null;
            dialogueType.GetMethod("Stop").Invoke(dialogue, null);
            yield return null;

            yield return null;
            yield return null;
            Assert.That((bool)guidePlayed.GetValue(gauntlet), Is.True, "Arriving at the vault plays its instructions.");
            Assert.That((bool)isPlaying.GetValue(dialogue), Is.True);
            Type gameState = FindType("Cyverse.Core.GameState");
            Assert.That((bool)gameState.GetProperty("CanLook").GetValue(null), Is.True,
                "The player can look around at the stations while the vault talks.");

            // Once only.
            dialogueType.GetMethod("Stop").Invoke(dialogue, null);
            yield return null;
            yield return null;
            Assert.That((bool)isPlaying.GetValue(dialogue), Is.False, "The instructions play only once.");
        }

        private static Type FindType(string fullName)
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type type = assembly.GetType(fullName, false);
                if (type != null) return type;
            }
            return null;
        }
    }
}
