using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace Cyverse.Tests
{
    /// <summary>
    /// Dr. Tonia's recordings (Hub welcome, I/AM kiosk, CIA Triad kiosk) are
    /// wired to their captions: every line has its clip except the employee
    /// ID line, which is text only because each player's ID differs.
    /// </summary>
    public sealed class RecordedNarrationTests
    {
        [TestCase("HubIntro", 2)]
        [TestCase("IAM", 9)]
        [TestCase("CIA", 4)]
        public void KioskLines_HaveTheirRecordings(string method, int expectedLines)
        {
            Type content = FindType("Cyverse.Level.Level0Content");
            var lines = (IList)content.GetMethod(method, BindingFlags.Public | BindingFlags.Static).Invoke(null, null);
            Assert.That(lines.Count, Is.EqualTo(expectedLines), method + " line count");

            int textOnly = 0;
            foreach (object line in lines)
            {
                Type lt = line.GetType();
                string text = (string)lt.GetField("text").GetValue(line);
                var clip = (AudioClip)lt.GetField("clip").GetValue(line);
                if (text.StartsWith("Your employee ID is"))
                {
                    Assert.That(clip, Is.Null, "The employee ID line has no recording.");
                    textOnly++;
                    continue;
                }
                Assert.That(clip, Is.Not.Null, method + ": no clip for \"" + text + "\"");
                Assert.That(clip.length, Is.InRange(3f, 20f), method + ": odd clip length for \"" + text + "\"");
            }
            Assert.That(textOnly, Is.EqualTo(method == "IAM" ? 1 : 0));
        }

        private static Type FindType(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType(name);
                if (t != null) return t;
            }
            Assert.Fail(name + " not found.");
            return null;
        }
    }
}
