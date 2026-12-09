using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Cyverse.Tests
{
    /// <summary>
    /// The Signal title screen: all of its text is readable and inside the
    /// 48-unit safe margin, and Enter still closes it and starts the run.
    /// Game code is in Assembly-CSharp, so it is reached by reflection.
    /// </summary>
    public sealed class TitleScreenTests
    {
        private const string Key = "cv_callsign";
        private static Type menuType, hudType, identityType;
        private bool began;

        [OneTimeSetUp]
        public void FindTypes()
        {
            menuType = FindType("Cyverse.UI.MainMenu");
            hudType = FindType("Cyverse.UI.HudUI");
            identityType = FindType("Cyverse.Core.PlayerIdentity");
        }

        [TearDown]
        public void Cleanup()
        {
            PlayerPrefs.DeleteKey(Key);
            PlayerPrefs.Save();
            identityType.GetMethod("ForgetCached").Invoke(null, null);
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

        private static bool Active() => (bool)menuType.GetProperty("Active").GetValue(null);

        /// <summary>Loads the Hub and opens the title the way the Hub intro does.</summary>
        private IEnumerator OpenTitle()
        {
            PlayerPrefs.DeleteKey(Key);
            identityType.GetMethod("ForgetCached").Invoke(null, null);
            SceneManager.LoadScene("Hub", LoadSceneMode.Single);
            for (int i = 0; i < 30; i++)
            {
                yield return null;
                if (hudType.GetProperty("Instance").GetValue(null) != null) break;
            }
            object hud = hudType.GetProperty("Instance").GetValue(null);
            Assert.That(hud, Is.Not.Null, "The Hub should build the HUD.");
            for (int i = 0; i < 3; i++) yield return null;

            // The Hub may already carry a MainMenu; otherwise add one as the intro does.
            object menu = menuType.GetProperty("Instance").GetValue(null);
            if (menu == null)
                menu = new GameObject("TitleTestHost").AddComponent(menuType);
            began = false;
            Action begin = () => began = true;
            menuType.GetMethod("Show").Invoke(menu, new object[]
            {
                begin, "Cybersecurity Training Simulation",
                "Four hands-on levels: Identification and Access Management\n(I/AM), Cyber Defense, Digital Forensics, Cyber Attack.",
                "[ ENTER ]  Begin",
                // The Hub's real note (two lines, pointing to Study Info).
                (string)FindType("Cyverse.Core.StudyNotice").GetField("TitleLine").GetValue(null),
            });
            // Let the staggered reveal finish so rects are at rest.
            float until = Time.realtimeSinceStartup + 2f;
            while (Time.realtimeSinceStartup < until) yield return null;
        }

        [UnityTest]
        [Timeout(90000)]
        public IEnumerator Title_AllTextReadable()
        {
            yield return OpenTitle();
            Assert.That(Active(), Is.True, "The title should be showing");
            object hud = hudType.GetProperty("Instance").GetValue(null);
            var canvas = (Canvas)hudType.GetProperty("Canvas").GetValue(hud);
            Transform title = canvas.transform.Find("TitleScreen");
            Assert.That(title, Is.Not.Null, "TitleScreen is missing from the HUD canvas");
            Assert.That(title.gameObject.activeInHierarchy, Is.True);

            Transform startButton = title.Find("Column/CallsignRow/Button_Start");
            Assert.That(startButton, Is.Not.Null, "Start button is missing");
            Assert.That(startButton.GetComponentInChildren<UnityEngine.UI.Text>().text, Is.EqualTo("Begin"),
                "The Start label comes from the prompt without its [ KEY ] hint");

            UiReadability.AssertReadable(canvas, 48f, title);
        }

        [UnityTest]
        [Timeout(90000)]
        public IEnumerator Title_StartStillBeginsTheRun()
        {
            yield return OpenTitle();
            Assert.That(Active(), Is.True);

            object instance = menuType.GetProperty("Instance").GetValue(null);
            menuType.GetMethod("Dismiss", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(instance, null);
            yield return null;

            Assert.That(Active(), Is.False, "Enter should close the title");
            Assert.That(began, Is.True, "Enter should start the run");
        }

        [UnityTest]
        [Timeout(90000)]
        public IEnumerator Title_StartButtonClick_BeginsTheRun()
        {
            yield return OpenTitle();
            Assert.That(Active(), Is.True);
            object hud = hudType.GetProperty("Instance").GetValue(null);
            var canvas = (Canvas)hudType.GetProperty("Canvas").GetValue(hud);
            var start = canvas.transform.Find("TitleScreen/Column/CallsignRow/Button_Start")
                .GetComponent<UnityEngine.UI.Button>();
            start.onClick.Invoke();
            yield return null;

            Assert.That(Active(), Is.False, "Clicking Start should close the title like Enter");
            Assert.That(began, Is.True, "Clicking Start should start the run");
        }
        [UnityTest]
        [Timeout(90000)]
        public IEnumerator Title_PointerReachesStart_AndColumnIsBacked()
        {
            yield return OpenTitle();
            Assert.That(Active(), Is.True);
            // The player controller's Start() can lock the pointer after the title opened.
            Cursor.lockState = CursorLockMode.Locked;
            yield return null;
            yield return null;

            // A locked cursor turns the first browser click into a pointer-lock grab.
            Assert.That(Cursor.lockState, Is.EqualTo(CursorLockMode.None),
                "The title must release the pointer so a click can reach Start");
            Assert.That(Cursor.visible, Is.True);

            object hud = hudType.GetProperty("Instance").GetValue(null);
            var canvas = (Canvas)hudType.GetProperty("Canvas").GetValue(hud);
            var start = (RectTransform)canvas.transform.Find("TitleScreen/Column/CallsignRow/Button_Start");
            Camera cam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            Vector2 centre = RectTransformUtility.WorldToScreenPoint(cam, start.TransformPoint(start.rect.center));
            Assert.That(EventSystem.current, Is.Not.Null, "Clicks need an EventSystem");
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = centre }, hits);
            Assert.That(hits.Count, Is.GreaterThan(0), "Nothing under the Start button");
            Assert.That(hits[0].gameObject.GetComponentInParent<UnityEngine.UI.Button>(), Is.Not.Null,
                "The top hit at Start's centre is " + hits[0].gameObject.name + ", not the button");

            // The live scene must not read through the text column.
            Transform title = canvas.transform.Find("TitleScreen");
            float dim = title.GetComponent<UnityEngine.UI.Image>().color.a;
            Transform rail = title.Find("Rail");
            Assert.That(rail, Is.Not.Null, "The column needs a backing rail");
            float railA = rail.GetComponent<UnityEngine.UI.Image>().color.a;
            float coverage = 1f - (1f - dim) * (1f - railA);
            Assert.That(coverage, Is.GreaterThanOrEqualTo(0.9f),
                "Behind the column the scene should be at least 90% covered");
            var column = (RectTransform)title.Find("Column");
            var railRect = (RectTransform)rail;
            Vector3[] c = new Vector3[4], r = new Vector3[4];
            column.GetWorldCorners(c);
            railRect.GetWorldCorners(r);
            Assert.That(r[0].x, Is.LessThanOrEqualTo(c[0].x + 0.5f));
            Assert.That(r[2].x, Is.GreaterThanOrEqualTo(c[2].x - 0.5f), "The rail must reach past the column");
        }
    }
}
