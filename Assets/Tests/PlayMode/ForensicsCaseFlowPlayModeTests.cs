using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Cyverse.Tests
{
    /// <summary>Forensics: closing one case goes straight on to the next case
    /// file inside the Evidence Explorer, with no Tab out and back to the desk.</summary>
    public sealed class ForensicsCaseFlowPlayModeTests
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

        [UnityTest]
        public IEnumerator ExplorerTips_AppearOnlyOnFirstExamine()
        {
            yield return SceneManager.LoadSceneAsync("Level3_Forensics");
            yield return null;
            Type explorerType = FindType("Cyverse.Forensics.EvidenceExplorer");
            Object explorer = Object.FindObjectOfType(explorerType);
            Type phoneType = FindType("Cyverse.Forensics.PhoneImage");
            object phone = phoneType.GetMethod("Build").Invoke(null, null);
            phoneType.GetField("Processed").SetValue(phone, true);
            object first = FindType("Cyverse.Forensics.InvestigationCase").GetMethod("SpartanGoldPhone").Invoke(null, null);
            var open = explorerType.GetMethod("Open");
            open.Invoke(explorer, new[] { phone, first, null });
            yield return null;
            var detail = (TMPro.TMP_Text)explorerType.GetField("detailText", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(explorer);
            detail.ForceMeshUpdate();
            StringAssert.Contains("Type in the filter box to search.", detail.text);
            StringAssert.Contains("THE PIVOT", detail.text);
            StringAssert.Contains("the attacker’s IP address", detail.text);
            Assert.That(detail.isTextTruncated, Is.False);
            Assert.That(GameplayActionTestDriver.Cancel(explorer), Is.True);

            open.Invoke(explorer, new[] { phone, first, null });
            yield return null;
            StringAssert.DoesNotContain("filter box", detail.text);
            StringAssert.DoesNotContain("THE PIVOT", detail.text);
            Assert.That(GameplayActionTestDriver.Cancel(explorer), Is.True);
        }

        [UnityTest]
        [Timeout(60000)]
        public IEnumerator ClosingACase_OpensTheNextCase_WithoutLeavingTheExplorer()
        {
            SceneManager.LoadScene("Level3_Forensics", LoadSceneMode.Single);
            for (int i = 0; i < 6; i++) yield return null;

            Type explorerType = FindType("Cyverse.Forensics.EvidenceExplorer");
            Type consoleType = FindType("Cyverse.Interaction.ForensicsConsole");
            Type caseType = FindType("Cyverse.Forensics.InvestigationCase");
            Type phoneType = FindType("Cyverse.Forensics.PhoneImage");
            Object explorer = Object.FindObjectOfType(explorerType);
            Object console = Object.FindObjectOfType(consoleType);
            Assert.That(explorer, Is.Not.Null);
            Assert.That(console, Is.Not.Null);

            object phone = consoleType.GetProperty("Phone").GetValue(console);
            var cases = (Array)consoleType.GetProperty("Cases").GetValue(console);
            Assert.That(cases.Length, Is.GreaterThanOrEqualTo(2), "Forensics has more than one case.");
            object first = cases.GetValue(0), second = cases.GetValue(1);
            phoneType.GetField("Processed").SetValue(phone, true);

            // The desk hands the explorer its queue the same way Interact does.
            MethodInfo activeGetter = consoleType.GetProperty("ActiveCase").GetGetMethod();
            Delegate source = Delegate.CreateDelegate(typeof(Func<>).MakeGenericType(caseType), console, activeGetter);
            explorerType.GetMethod("SetNextCaseSource").Invoke(explorer, new object[] { source });
            explorerType.GetMethod("Open").Invoke(explorer, new[] { phone, first, null });
            yield return null;
            Assert.That((bool)explorerType.GetProperty("IsOpen").GetValue(explorer), Is.True);
            Assert.That(explorerType.GetProperty("PendingNextCase").GetValue(explorer), Is.Null,
                "Nothing to move on to while the case is open.");

            TagWholeCase(explorer, explorerType, phone, phoneType, first, caseType);
            Assert.That((bool)caseType.GetProperty("IsComplete").GetValue(first), Is.True);
            Assert.That((bool)explorerType.GetProperty("IsOpen").GetValue(explorer), Is.True,
                "Closing case 1 keeps the explorer open.");
            Assert.That(explorerType.GetProperty("PendingNextCase").GetValue(explorer), Is.SameAs(second));
            StringAssert.Contains("Next case file", (string)explorerType.GetProperty("Feedback").GetValue(explorer));
            StringAssert.DoesNotContain("Tab", (string)explorerType.GetProperty("Feedback").GetValue(explorer),
                "The player is not told to step away between cases.");

            // Enter (or the NEXT CASE button) loads case 2 on the same bench.
            Assert.That(GameplayActionTestDriver.Submit(explorer), Is.True);
            yield return null;
            Assert.That(explorerType.GetProperty("ActiveCase").GetValue(explorer), Is.SameAs(second));
            Assert.That((bool)explorerType.GetProperty("IsOpen").GetValue(explorer), Is.True);
            Assert.That((bool)explorerType.GetProperty("InProcess").GetValue(explorer), Is.False,
                "The phone is already processed, so case 2 lands on Examine.");
            Assert.That(explorerType.GetProperty("SelectedArtifact").GetValue(explorer), Is.Null,
                "Case 2 starts on a clean bench.");

            // The last case has nowhere to go: Enter does not move on, Tab still closes.
            TagWholeCase(explorer, explorerType, phone, phoneType, second, caseType);
            Assert.That(explorerType.GetProperty("PendingNextCase").GetValue(explorer), Is.Null);
            Assert.That(explorerType.GetProperty("ActiveCase").GetValue(explorer), Is.SameAs(second));
            Assert.That(GameplayActionTestDriver.Cancel(explorer), Is.True);
            Assert.That((bool)explorerType.GetProperty("IsOpen").GetValue(explorer), Is.False);
        }

        [UnityTest]
        [Timeout(60000)]
        public IEnumerator TaskCompleteBanner_WaitsUntilTheWorkScreenCloses()
        {
            SceneManager.LoadScene("Level3_Forensics", LoadSceneMode.Single);
            for (int i = 0; i < 6; i++) yield return null;

            Type state = FindType("Cyverse.Core.GameState");
            FieldInfo quiz = state.GetField("QuizActive");
            Type banner = FindType("Cyverse.UI.TaskCelebration");
            PropertyInfo reserved = banner.GetProperty("ReservedHeight");
            quiz.SetValue(null, true);
            try
            {
                banner.GetMethod("Notify").Invoke(null, new object[] { "Work both cases" });
                for (int i = 0; i < 25; i++) yield return null;
                Assert.That((float)reserved.GetValue(null), Is.EqualTo(0f),
                    "No TASK COMPLETE banner over an open Evidence Explorer.");
            }
            finally { quiz.SetValue(null, false); }
            for (int i = 0; i < 25; i++) yield return null;
            Assert.That((float)reserved.GetValue(null), Is.GreaterThan(0f),
                "The banner plays once the screen closes.");
            banner.GetMethod("Dismiss").Invoke(null, null);
        }

        private static void TagWholeCase(object explorer, Type explorerType, object phone, Type phoneType,
            object investigation, Type caseType)
        {
            var categories = (Array)phoneType.GetField("Categories").GetValue(null);
            for (int guard = 0; guard < 32 && !(bool)caseType.GetProperty("IsComplete").GetValue(investigation); guard++)
            {
                object question = caseType.GetProperty("Current").GetValue(investigation);
                string id = (string)question.GetType().GetField("artifactId").GetValue(question);
                object artifact = phoneType.GetMethod("Find").Invoke(phone, new object[] { id });
                Assert.That(artifact, Is.Not.Null, id);
                object category = artifact.GetType().GetField("category").GetValue(artifact);
                int categoryIndex = Array.IndexOf(categories, category);
                Assert.That(GameplayActionTestDriver.Choose(explorer, categoryIndex), Is.True);
                Assert.That(GameplayActionTestDriver.ClearText(explorer), Is.True);
                var visible = (IEnumerable)explorerType.GetProperty("VisibleArtifacts").GetValue(explorer);
                int row = -1, index = 0;
                foreach (object a in visible) { if (ReferenceEquals(a, artifact)) row = index; index++; }
                Assert.That(row, Is.GreaterThanOrEqualTo(0), "Proof row visible for " + id);
                Assert.That(GameplayActionTestDriver.Select(explorer, row, 0), Is.True);
                Assert.That(GameplayActionTestDriver.Submit(explorer), Is.True);
            }
        }
    }
}
