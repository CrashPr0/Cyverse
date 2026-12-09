using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;

namespace Cyverse.Tests
{
    /// <summary>
    /// House rules for player-facing text, checked across the game's
    /// scripts (string literals with a space in them, so object and asset
    /// names are left alone; Debug tools are skipped):
    /// no real brand or trademark names, and none of the spelling mistakes
    /// already fixed once. Runs in the editor, where the scripts can be read.
    /// </summary>
    public sealed class ContentWordingTests
    {
        private static readonly Regex Literal = new Regex("\"((?:[^\"\\\\]|\\\\.)*)\"");

        // Real products and companies. Security+ / CompTIA (the Level 0 prep
        // terminal) and browser names in help text are owner decisions, not
        // listed here.
        private static readonly Regex Brands = new Regex(
            @"\b(Windows|Microsoft|Outlook|PowerShell|Google|Gmail|iPhone|Android|Facebook|Instagram|" +
            @"Slack|PayPal|Netflix|Excel|Splunk|Okta|Discord|WhatsApp|YouTube|TikTok|LinkedIn|Chrome and Edge)\b");

        private static readonly Regex Typos = new Regex(
            @"\b(continutity|Continutity|priciple|concealled|Avice|Analzye|Impersonization)\b");

        [Test]
        public void PlayerText_HasNoBrandNamesOrKnownTypos()
        {
            string root = Path.Combine(Application.dataPath, "Scripts");
            if (!Directory.Exists(root)) Assert.Ignore("Scripts folder not readable in this player.");

            var problems = new StringBuilder();
            foreach (string file in Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories))
            {
                string rel = file.Substring(root.Length + 1).Replace('\\', '/');
                if (rel.StartsWith("Debug/")) continue;
                string[] lines = File.ReadAllLines(file);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i].TrimStart();
                    if (line.StartsWith("//")) continue;
                    foreach (Match m in Literal.Matches(lines[i]))
                    {
                        string text = m.Groups[1].Value;
                        if (text.IndexOf(' ') < 0) continue;
                        Match hit = Brands.Match(text);
                        if (!hit.Success) hit = Typos.Match(text);
                        if (hit.Success) problems.AppendLine($"{rel}:{i + 1}  \"{hit.Value}\"");
                    }
                }
            }
            Assert.That(problems.Length, Is.EqualTo(0), "Player-facing text breaks the wording rules:\n" + problems);
        }
    }
}
