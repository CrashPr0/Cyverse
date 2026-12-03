using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Cyverse.Tests
{
    /// <summary>Survey review items 15 to 24 that were built: background
    /// music with its own setting, a score ranking, real-world attack cases,
    /// harder exams and the photosensitivity limits.</summary>
    public sealed class SurveyItems15To24PlayModeTests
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

        // ---- 16: music -------------------------------------------------------------

        [UnityTest]
        [Timeout(60000)]
        public IEnumerator Music_Plays_AndTheSettingTurnsItOff()
        {
            SceneManager.LoadScene("Level1_IAM", LoadSceneMode.Single);
            for (int i = 0; i < 6; i++) yield return null;

            Type musicType = FindType("Cyverse.Audio.BackgroundMusic");
            object music = musicType.GetProperty("Instance").GetValue(null);
            Assert.That(music, Is.Not.Null, "A level should start the background music.");

            Type settingsType = FindType("Cyverse.Settings.AccessibilitySettings");
            object settings = settingsType.GetProperty("Instance").GetValue(null);
            Assert.That(settings, Is.Not.Null);
            MethodInfo setOn = settingsType.GetMethod("SetMusicOn");
            bool wasOn = (bool)settingsType.GetProperty("MusicOn").GetValue(settings);
            try
            {
                setOn.Invoke(settings, new object[] { true });
                yield return new WaitForSecondsRealtime(1.2f);
                Assert.That((float)musicType.GetProperty("CurrentVolume").GetValue(music), Is.GreaterThan(0f));

                setOn.Invoke(settings, new object[] { false });
                yield return new WaitForSecondsRealtime(1.2f);
                Assert.That((float)musicType.GetProperty("CurrentVolume").GetValue(music), Is.EqualTo(0f).Within(0.001f),
                    "Music Off should fade the music out.");
            }
            finally
            {
                setOn.Invoke(settings, new object[] { wasOn });
            }
        }

        // ---- 17: ranking -------------------------------------------------------------

        [Test]
        public void RunBoard_RanksRunsByScore_AndTracksTheFastestTime()
        {
            Type board = FindType("Cyverse.UI.RunBoard");
            MethodInfo record = board.GetMethod("Record");
            MethodInfo clear = board.GetMethod("Clear");
            const string key = "test_board_survey";
            clear.Invoke(null, new object[] { key });
            try
            {
                object first = record.Invoke(null, new object[] { key, 100, 60f });
                Assert.That(Field<int>(first, "Rank"), Is.EqualTo(1));
                Assert.That(Field<int>(first, "Runs"), Is.EqualTo(1));

                object second = record.Invoke(null, new object[] { key, 200, 50f });
                Assert.That(Field<int>(second, "Rank"), Is.EqualTo(1));
                Assert.That(Field<bool>(second, "FastestIsThisRun"), Is.True);

                object third = record.Invoke(null, new object[] { key, 150, 70f });
                Assert.That(Field<int>(third, "Rank"), Is.EqualTo(2));
                Assert.That(Field<int>(third, "Runs"), Is.EqualTo(3));
                Assert.That(Field<float>(third, "FastestSeconds"), Is.EqualTo(50f).Within(0.01f));
                Assert.That(Field<bool>(third, "FastestIsThisRun"), Is.False);
            }
            finally
            {
                clear.Invoke(null, new object[] { key });
            }
        }

        private static T Field<T>(object o, string name) => (T)o.GetType().GetField(name).GetValue(o);

        // ---- 19: real-world cases -------------------------------------------------------

        [Test]
        public void EveryLevel4Machine_HasARealWorldCase_WithoutBrandNames()
        {
            Type content = FindType("Cyverse.Level.Level4CyberAttackContent");
            Type kind = content.GetNestedType("StationKind");
            MethodInfo realCase = content.GetMethod("RealWorldCase");
            string[] brands = { "Uber", "Target", "Axie", "Sky Mavis", "Ronin", "LinkedIn", "Dyn", "Mirai" };
            foreach (object k in Enum.GetValues(kind))
            {
                string text = (string)realCase.Invoke(null, new[] { k });
                Assert.That(text, Is.Not.Empty, "No real-world case for " + k);
                foreach (string b in brands)
                    Assert.That(text, Does.Not.Contain(b), $"{k}: no real company or product names in game text.");
            }
        }

        // ---- 20: exams -------------------------------------------------------------------------

        [TestCase("Cyverse.Level.Level1IamContent")]
        [TestCase("Cyverse.Level.Level2Content")]
        public void CertificationExams_HaveSixQuestions(string typeName)
        {
            var bank = (Array)FindType(typeName).GetMethod("ExamQuestions").Invoke(null, null);
            Assert.That(bank.Length, Is.EqualTo(6));
            foreach (object q in bank)
            {
                var options = (string[])q.GetType().GetField("options").GetValue(q);
                Assert.That(options.Length, Is.EqualTo(3));
                Assert.That((string)q.GetType().GetField("explanation").GetValue(q), Is.Not.Empty);
            }
        }

        [Test]
        public void IamExam_DoesNotRepeatTheStationQuestions()
        {
            Type content = FindType("Cyverse.Level.Level1IamContent");
            var bank = (Array)content.GetMethod("ExamQuestions").Invoke(null, null);
            foreach (string station in new[] { "IdentificationQuiz", "AuthenticationQuiz", "AuthorizationQuiz", "AccountabilityQuiz" })
            {
                object q = content.GetMethod(station).Invoke(null, null);
                string text = (string)q.GetType().GetField("question").GetValue(q);
                foreach (object e in bank)
                    Assert.That((string)e.GetType().GetField("question").GetValue(e), Is.Not.EqualTo(text));
            }
        }

        // ---- 21: photosensitivity -----------------------------------------------------------------

        [Test]
        public void RackLights_BlinkNoFasterThanThreeTimesASecond()
        {
            Type lights = FindType("Cyverse.Level.RackLights");
            float on = (float)lights.GetField("MinOnSeconds").GetRawConstantValue();
            float off = (float)lights.GetField("MinOffSeconds").GetRawConstantValue();
            Assert.That(1f / (on + off), Is.LessThanOrEqualTo(3f));
        }
    }
}
