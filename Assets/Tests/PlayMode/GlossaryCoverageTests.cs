using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;

namespace Cyverse.Tests
{
    /// <summary>
    /// Every acronym and key term players read in briefings, lessons and
    /// questions has a Glossary (G) entry whose title names it.
    /// </summary>
    public sealed class GlossaryCoverageTests
    {
        private static readonly string[] Required =
        {
            "I/AM", "MFA", "CIA", "NICE", "SIEM", "EDR", "SOC", "IR", "IP Address", "C2", "DNS", "DoS",
            "Chain of Custody", "Write Blocker", "Forensic Image", "SHA-256", "Metadata", "OCR",
            "Phishing", "Least Privilege", "Exfiltration",
        };

        [Test]
        public void Glossary_HasAnEntryForEveryTermPlayersRead()
        {
            Type content = FindType("Cyverse.Level.GlossaryContent");
            var entries = (IEnumerable)content.GetField("Entries").GetValue(null);
            var titles = new System.Collections.Generic.List<string>();
            foreach (object e in entries)
                titles.Add((string)e.GetType().GetField("Term").GetValue(e));

            foreach (string term in Required)
                Assert.That(titles.Exists(t => t.IndexOf(term, StringComparison.Ordinal) >= 0), Is.True,
                    $"The glossary has no entry for {term}.");
            Assert.That(titles.Count, Is.EqualTo(new System.Collections.Generic.HashSet<string>(titles).Count),
                "Two glossary entries share a title.");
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
