using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Cyverse.Tests
{
    /// <summary>
    /// The playtest log records each answer (quiz, SOC verdict, evidence tag,
    /// attack step) with right/wrong, time, the question and the option text,
    /// and each arcade round's outcome, so study data shows what players got
    /// wrong, not only their totals.
    /// </summary>
    public sealed class PlaytestAnswerLogTests
    {
        private static Type Metrics => FindType("Cyverse.Core.PlaytestMetrics");

        /// <summary>The newest stored event with this name (a score event can
        /// follow an answer).</summary>
        private static (string name, string detail) LastEvent(string eventName)
        {
            object metrics = Metrics.GetMethod("Ensure").Invoke(null, null);
            var all = (IList)Metrics.GetMethod("AllStoredEvents").Invoke(metrics, null);
            for (int i = all.Count - 1; i >= 0; i--)
            {
                object e = all[i];
                Type t = e.GetType();
                string name = (string)t.GetField("eventName").GetValue(e);
                if (name == eventName) return (name, (string)t.GetField("detail").GetValue(e));
            }
            Assert.Fail("No " + eventName + " event was stored.");
            return (null, null);
        }

        [Test]
        public void RecordAnswer_And_ArcadeResult_WriteReadableDetails()
        {
            Metrics.GetMethod("RecordAnswer").Invoke(null, new object[] { "soc_verdict", false, 3.25f, "Odd login", "NoMatch" });
            var (name, detail) = LastEvent("answer");
            Assert.That(name, Is.EqualTo("answer"));
            Assert.That(detail, Is.EqualTo("kind=soc_verdict;correct=0;secs=3.3;q=Odd login;chose=NoMatch").Or.EqualTo("kind=soc_verdict;correct=0;secs=3.2;q=Odd login;chose=NoMatch"));

            Metrics.GetMethod("RecordArcadeResult").Invoke(null, new object[] { "MailRunRound", true, false, true, 12 });
            (name, detail) = LastEvent("arcade_result");
            Assert.That(name, Is.EqualTo("arcade_result"));
            Assert.That(detail, Is.EqualTo("round=MailRunRound;won=1;skipped=0;practice=1;tickets=12"));
        }

        [UnityTest]
        [Timeout(30000)]
        public IEnumerator QuizAnswer_IsLogged_WithTheOptionText()
        {
            SceneManager.LoadScene("Level1_IAM", LoadSceneMode.Single);
            for (int i = 0; i < 6; i++) yield return null;

            Type quizType = FindType("Cyverse.Quiz.QuizSystem");
            object quiz = quizType.GetProperty("Instance").GetValue(null);
            Assert.That(quiz, Is.Not.Null, "Level 1 should have a QuizSystem.");
            quizType.GetField("feedbackSeconds").SetValue(quiz, 30f);
            quizType.GetField("skipReadDelay").SetValue(quiz, true);

            Type questionType = FindType("Cyverse.Quiz.QuizQuestion");
            object question = Activator.CreateInstance(questionType, "Which factor is something you have?",
                new[] { "Password", "Phone", "Fingerprint" }, 1, "A phone is something you have.");
            quizType.GetMethod("Ask").Invoke(quiz, new object[] { question, (Action<bool>)(_ => { }), 0f, "KNOWLEDGE CHECK" });
            yield return null;

            Assert.That(GameplayActionTestDriver.Choose(quiz, 2), Is.True);
            yield return null;

            var (name, detail) = LastEvent("answer");
            Assert.That(name, Is.EqualTo("answer"));
            StringAssert.StartsWith("kind=quiz;correct=0;secs=", detail);
            StringAssert.EndsWith(";q=Which factor is something you have?;chose=Fingerprint", detail);

            quizType.GetMethod("FinishQuestion", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(quiz, null);
        }

        private static Type FindType(string fullName)
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type type = assembly.GetType(fullName, false);
                if (type != null) return type;
            }
            Assert.Fail(fullName + " does not exist");
            return null;
        }
    }
}
