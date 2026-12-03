using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Cyverse.Tests
{
    /// <summary>Survey item 16: background music with its own volume and
    /// on/off setting.</summary>
    public sealed class BackgroundMusicPlayModeTests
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
    }
}
