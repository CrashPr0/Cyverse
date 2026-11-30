using System;
using NUnit.Framework;

namespace Cyverse.Tests
{
    /// <summary>The Spot the Phish message list stays a fair mix: both scams
    /// and real messages, every one with clues to learn from, and a pass mark
    /// that is reachable but not automatic.</summary>
    public sealed class SpotPhishContentTests
    {
        private static Type RoundType()
        {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = assembly.GetType("Cyverse.UI.SpotPhishRound");
                if (t != null) return t;
            }
            Assert.Fail("SpotPhishRound not found.");
            return null;
        }

        [Test]
        public void Messages_MixScamsAndRealOnes_WithClues()
        {
            Type type = RoundType();
            Array messages = (Array)type.GetField("Messages").GetValue(null);
            int scams = 0, real = 0;
            foreach (object message in messages)
            {
                Type mt = message.GetType();
                bool scam = (bool)mt.GetField("scam").GetValue(message);
                string[] clues = (string[])mt.GetField("clues").GetValue(message);
                string verdict = (string)mt.GetField("verdict").GetValue(message);
                if (scam) scams++; else real++;
                Assert.That(clues.Length, Is.InRange(3, 5), "Each message teaches three to five clues.");
                Assert.That(verdict, Is.Not.Empty, "Each message explains its call.");
            }
            Assert.That(scams, Is.GreaterThanOrEqualTo(3));
            Assert.That(real, Is.GreaterThanOrEqualTo(3));

            int pass = (int)type.GetField("CorrectToWin").GetValue(null);
            Assert.That(pass, Is.InRange(2, messages.Length - 1), "The pass mark is reachable but not automatic.");
        }
    }
}
