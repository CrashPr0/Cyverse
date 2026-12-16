using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace Cyverse.Tests
{
    /// <summary>
    /// Settings → Erase All Data (shared lab computers) removes what Start
    /// Over keeps on purpose, the playtest log and the score rankings, as
    /// well as progress. Player settings stay, and the new log holds a single
    /// "data_erased" event. Running this in the editor also empties the
    /// editor's own playtest log.
    /// </summary>
    public sealed class EraseAllDataPlayModeTests
    {
        private static readonly string[] Wiped = { "cv_runs_Hub", "cv_runs_Level1_IAM_hard", "cv_runs_level", "cv_done_1", "cv_callsign" };

        [TearDown]
        public void Cleanup()
        {
            foreach (string key in Wiped) PlayerPrefs.DeleteKey(key);
            PlayerPrefs.DeleteKey("cv_master");
            PlayerPrefs.Save();
        }

        private static Type Find(string name) => Type.GetType(name + ", Assembly-CSharp");

        [Test]
        public void EraseAllLocalData_RemovesLogRankingsAndProgress_KeepsSettings()
        {
            Type metrics = Find("Cyverse.Core.PlaytestMetrics");
            Type reset = Find("Cyverse.Core.PlaythroughReset");
            Assert.That(metrics, Is.Not.Null);
            Assert.That(reset, Is.Not.Null);
            object instance = metrics.GetMethod("Ensure").Invoke(null, null);
            MethodInfo record = metrics.GetMethod("Record");
            record.Invoke(null, new object[] { "objective", "before the erase" });
            record.Invoke(null, new object[] { "playthrough_reset", "source=test" });

            PlayerPrefs.SetString("cv_runs_Hub", "500|60");
            PlayerPrefs.SetString("cv_runs_Level1_IAM_hard", "900|300");
            PlayerPrefs.SetString("cv_runs_level", "100|10");
            PlayerPrefs.SetInt("cv_done_1", 1);
            PlayerPrefs.SetString("cv_callsign", "TESTER");
            PlayerPrefs.SetFloat("cv_master", 0.4f);
            PlayerPrefs.Save();

            MethodInfo erase = reset.GetMethod("EraseAllLocalData", BindingFlags.Public | BindingFlags.Static);
            Assert.That(erase, Is.Not.Null, "PlaythroughReset.EraseAllLocalData should exist.");
            erase.Invoke(null, null);

            foreach (string key in Wiped)
                Assert.That(PlayerPrefs.HasKey(key), Is.False, key + " should be erased.");
            Assert.That(PlayerPrefs.GetFloat("cv_master", -1f), Is.EqualTo(0.4f).Within(0.001f),
                "Settings should be kept.");

            var all = (IList)metrics.GetMethod("AllStoredEvents").Invoke(instance, null);
            Assert.That(all.Count, Is.EqualTo(1), "Only the erase marker should be left in the log.");
            FieldInfo name = all[0].GetType().GetField("eventName");
            Assert.That(name.GetValue(all[0]), Is.EqualTo("data_erased"));
            Assert.That(metrics.GetProperty("Playthrough").GetValue(instance), Is.EqualTo(1),
                "The playthrough count starts again after an erase.");
            string saved = PlayerPrefs.GetString((string)metrics.GetField("PrefsKey").GetValue(null), "");
            Assert.That(saved, Does.Not.Contain("before the erase"), "The saved copy of the log should be gone too.");
        }

        [Test]
        public void SettingsRow_NeedsTwoPresses()
        {
            Type settingsType = Find("Cyverse.Settings.AccessibilitySettings");
            Assert.That(settingsType.GetMethod("EraseAllData"), Is.Not.Null,
                "Settings should expose Erase All Data for study staff tooling.");
            Assert.That(settingsType.GetField("eraseArmed", BindingFlags.Instance | BindingFlags.NonPublic), Is.Not.Null,
                "The row should arm on the first press and erase on the second.");
        }
    }
}
