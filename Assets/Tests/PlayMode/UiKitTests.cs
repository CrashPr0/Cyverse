using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace Cyverse.Tests
{
    /// <summary>
    /// The shared Signal pieces: square hairline panels, keycaps, progress
    /// segments, and StylePanel's new look. Game code is in Assembly-CSharp, so
    /// UiKit, UiTheme and HudUI are reached by reflection.
    /// </summary>
    public class UiKitTests
    {
        private static Type kitType, themeType, roleType, hudType;
        private GameObject root;

        [OneTimeSetUp]
        public void FindTypes()
        {
            kitType = FindType("Cyverse.UI.UiKit");
            themeType = FindType("Cyverse.UI.UiTheme");
            roleType = themeType.GetNestedType("TextRole");
            hudType = FindType("Cyverse.UI.HudUI");
        }

        [SetUp]
        public void MakeRoot() => root = new GameObject("UiKitTestRoot", typeof(RectTransform));

        [TearDown]
        public void DropRoot() => UnityEngine.Object.DestroyImmediate(root);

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
        private static object Role(string name) => Enum.Parse(roleType, name);
        private static object Kit(string method, params object[] args) =>
            kitType.GetMethod(method).Invoke(null, args);

        [Test]
        public void Panel_IsSquareWithHairline()
        {
            var image = (Image)Kit("Panel", root.transform, "P", 0.92f);
            Assert.That(image.sprite, Is.Null);
            Transform top = image.transform.Find("Border_T");
            Assert.That(top, Is.Not.Null, "Border_T is missing");
            Assert.That(top.GetComponent<Image>().color, Is.EqualTo(Token("Hairline")));
            Assert.That(top.GetComponent<Image>().raycastTarget, Is.False);
        }

        [Test]
        public void Keycap_UsesMonoFontAndFitsLongKeys()
        {
            var e = (RectTransform)Kit("Keycap", root.transform, "E", false);
            var space = (RectTransform)Kit("Keycap", root.transform, "Space", false);
            Font mono = (Font)themeType.GetMethod("FontFor").Invoke(null, new[] { Role("Mono") });
            Assert.That(e.Find("Key").GetComponent<Text>().font, Is.EqualTo(mono));
            Assert.That(space.sizeDelta.x, Is.GreaterThan(e.sizeDelta.x));
            Assert.That(e.sizeDelta.y, Is.EqualTo(42f));
        }

        [Test]
        public void StylePanel_NoLongerAddsAccentBar()
        {
            var panel = new GameObject("Panel", typeof(RectTransform));
            panel.transform.SetParent(root.transform, false);
            panel.AddComponent<Outline>();
            hudType.GetMethod("StylePanel").Invoke(null,
                new object[] { panel, new Color(0, 0, 0, 0.8f), Color.cyan });
            Assert.That(panel.transform.Find("AccentBar"), Is.Null);
            Assert.That(panel.GetComponent<Outline>(), Is.Null);
            Assert.That(panel.transform.Find("Border_T"), Is.Not.Null);
        }

        [Test]
        public void StylePanel_TransparentBackgroundBecomesSurface()
        {
            var panel = new GameObject("Panel", typeof(RectTransform));
            panel.transform.SetParent(root.transform, false);
            hudType.GetMethod("StylePanel").Invoke(null,
                new object[] { panel, Color.clear, Color.cyan });
            Color c = panel.GetComponent<Image>().color;
            Color surface = Token("Surface");
            Assert.That(new Vector3(c.r, c.g, c.b), Is.EqualTo(new Vector3(surface.r, surface.g, surface.b)));
            Assert.That(c.a, Is.EqualTo((float)themeType.GetField("PanelAlpha").GetRawConstantValue()));
        }

        [Test]
        public void Segments_ColoursDoneCurrentAndRest()
        {
            var row = (RectTransform)Kit("Segments", root.transform, 2, 1, 4);
            Color[] expected =
            {
                Token("Correct"), Token("Action"), Token("Hairline"), Token("Hairline"),
            };
            Assert.That(row.childCount, Is.EqualTo(4));
            for (int i = 0; i < 4; i++)
                Assert.That(row.GetChild(i).GetComponent<Image>().color, Is.EqualTo(expected[i]), "bar " + i);
        }

        [Test]
        public void MakeButton_PrimaryUsesActionAndShowsKey()
        {
            var primary = (Button)Kit("MakeButton", root.transform, "Start", "Enter", true);
            var plain = (Button)Kit("MakeButton", root.transform, "Back", null, false);
            Assert.That(primary.GetComponent<Image>().color, Is.EqualTo(Token("Action")));
            Assert.That(primary.GetComponentInChildren<Text>().text, Is.EqualTo("Start"));
            Assert.That(primary.transform.Find("Keycap_Enter"), Is.Not.Null);
            Assert.That(plain.GetComponent<Image>().color, Is.EqualTo(Token("Raised")));
            Assert.That(plain.transform.Find("Border_T").GetComponent<Image>().color, Is.EqualTo(Token("KeyBorder")));
            Assert.That(((RectTransform)plain.transform).sizeDelta.y, Is.EqualTo(66f));
        }

        [Test]
        public void UiReadability_FlagsSmallAndOffscreenText()
        {
            var canvasGo = new GameObject("C", typeof(Canvas), typeof(CanvasScaler));
            canvasGo.transform.SetParent(root.transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var rt = (RectTransform)canvasGo.transform;
            rt.sizeDelta = new Vector2(1920, 1080);

            var ok = (Text)kitType.GetMethod("Label").Invoke(null,
                new object[] { canvasGo.transform, "Ok", "hi", Role("Body"), TextAnchor.MiddleCenter });
            ok.rectTransform.sizeDelta = new Vector2(200, 50);
            UiReadability.AssertReadable(canvas, 72f);

            ok.fontSize = 12;
            Assert.Throws<AssertionException>(() => UiReadability.AssertReadable(canvas, 72f));
            ok.fontSize = 28;
            ok.rectTransform.anchoredPosition = new Vector2(900, 0);
            Assert.Throws<AssertionException>(() => UiReadability.AssertReadable(canvas, 72f));
        }
    }
}
