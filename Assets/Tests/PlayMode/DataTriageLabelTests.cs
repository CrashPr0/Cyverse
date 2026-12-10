using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;

namespace Cyverse.Tests
{
    /// <summary>Level 1 Data Triage crate labels use Tonia's beta-review
    /// wording: three confidential crates and one public one.</summary>
    public class DataTriageLabelTests
    {
        [Test]
        public void Crates_UseTheClassificationLabelsFromTheReview()
        {
            Type content = FindType("Cyverse.Level.Level1IamContent");
            Type crateType = FindType("Cyverse.Level.Level1IamContent+CrateDef");
            var crates = (IList)content.GetMethod("SortingCrates").Invoke(null, null);
            FieldInfo id = crateType.GetField("id");
            FieldInfo label = crateType.GetField("label");

            string LabelOf(string crateId)
            {
                foreach (object crate in crates)
                    if ((string)id.GetValue(crate) == crateId) return (string)label.GetValue(crate);
                return null;
            }

            Assert.That(crates.Count, Is.EqualTo(4));
            Assert.That(LabelOf("faq"), Is.EqualTo("MARKETING BROCHURE (PUBLIC)"));
            Assert.That(LabelOf("payroll"), Is.EqualTo("PAYROLL DATA (CONFIDENTIAL)"));
            Assert.That(LabelOf("rootkeys"), Is.EqualTo("ROOT KEYS (CONFIDENTIAL)"));
            Assert.That(LabelOf("medical"), Is.EqualTo("HEALTH INFORMATION (CONFIDENTIAL)"));
            foreach (object crate in crates)
                Assert.That((string)label.GetValue(crate), Does.Not.Contain("\n"),
                    "Labels also appear in one-line prompts (\"Pick up ...\").");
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
