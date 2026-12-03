using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace Cyverse.Tests
{
    /// <summary>
    /// The Signal theme's contract: text colours stay readable on the panel
    /// colours, no role renders below 18, and the shipped UI fonts carry the
    /// characters the game writes. Game code lives in Assembly-CSharp, which
    /// the test assembly cannot reference, so UiTheme is reached by reflection
    /// like the other play-mode tests do.
    /// </summary>
    public class UiThemeTests
    {
        private const string Glyphs = "—→•…“”←↑↓";

        private static Type themeType;
        private static Type roleType;
        private static Type hudType;

        [OneTimeSetUp]
        public void FindTypes()
        {
            themeType = FindType("Cyverse.UI.UiTheme");
            roleType = themeType.GetNestedType("TextRole");
            hudType = FindType("Cyverse.UI.HudUI");
            Assert.That(roleType, Is.Not.Null, "UiTheme.TextRole is missing");
        }

        private static Type FindType(string fullName)
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type type = assembly.GetType(fullName);
                if (type != null) return type;
            }
            Assert.Fail(fullName + " does not exist");
            return null;
        }

        private static Color Token(string name) => (Color)themeType.GetField(name).GetValue(null);
        private static float Contrast(Color a, Color b) =>
            (float)themeType.GetMethod("ContrastRatio").Invoke(null, new object[] { a, b });
        private static int Size(object role) => (int)themeType.GetMethod("Size").Invoke(null, new[] { role });
        private static Font FontFor(object role) => (Font)themeType.GetMethod("FontFor").Invoke(null, new[] { role });
        private static Font CyverseSans() => (Font)hudType.GetMethod("LoadFont").Invoke(null, null);

        [Test]
        public void TextTokens_MeetAAOnSurfaceAndRaised()
        {
            foreach (string bgName in new[] { "Surface", "Raised" })
            foreach (string fgName in new[] { "Text", "TextSecondary", "TextTertiary", "Info", "Correct", "Wrong" })
                Assert.That(Contrast(Token(fgName), Token(bgName)), Is.GreaterThanOrEqualTo(4.5f), fgName + " on " + bgName);
            Assert.That(Contrast(Token("OnAction"), Token("Action")), Is.GreaterThanOrEqualTo(4.5f), "OnAction on Action");
        }

        [Test]
        public void ContrastRatio_BlackOnWhite_Is21() =>
            Assert.That(Contrast(Color.black, Color.white), Is.EqualTo(21f).Within(0.01f));

        [Test]
        public void EveryRole_HasAShippedFont_AndNoSizeUnder18()
        {
            foreach (object r in Enum.GetValues(roleType))
            {
                Assert.That(Size(r), Is.GreaterThanOrEqualTo(18), r.ToString());
                Assert.That(FontFor(r), Is.Not.EqualTo(CyverseSans()), r + " fell back to Cyverse Sans");
            }
        }

        [Test]
        public void UiFonts_CarryTheGlyphsTheGameWrites()
        {
            foreach (string role in new[] { "Body", "H1", "Mono" })
            {
                Font f = FontFor(Enum.Parse(roleType, role));
                f.RequestCharactersInTexture(Glyphs);
                foreach (char c in Glyphs) Assert.That(f.HasCharacter(c), Is.True, role + " lacks U+" + ((int)c).ToString("X4"));
            }
        }
    }
}
