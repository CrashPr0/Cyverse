using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Cyverse.Tests
{
    /// <summary>
    /// Every Hub door object is named after the label it shows, with no "/"
    /// in it, so GameObject.Find and the browser's SendMessage reach it (the
    /// saved Level 1 door used to be "HubDoor_Level_1_—_I/AM").
    /// </summary>
    public sealed class HubDoorNamesPlayModeTests
    {
        [UnityTest]
        [Timeout(60000)]
        public IEnumerator HubDoors_AreNamedAfterTheirLabels_AndFindable()
        {
            SceneManager.LoadScene("Hub", LoadSceneMode.Single);
            for (int i = 0; i < 10; i++) yield return null;

            Type doorType = FindType("Cyverse.Interaction.HubDoor");
            FieldInfo label = doorType.GetField("displayName");
            MethodInfo objectName = doorType.GetMethod("ObjectName", BindingFlags.Public | BindingFlags.Static);
            Assert.That(objectName, Is.Not.Null);

            int doors = 0;
            foreach (UnityEngine.Object o in UnityEngine.Object.FindObjectsOfType(doorType))
            {
                var door = (Component)o;
                if (!door.gameObject.name.StartsWith("HubDoor_", StringComparison.Ordinal)) continue;
                doors++;
                string expected = (string)objectName.Invoke(null, new object[] { (string)label.GetValue(door) });
                Assert.That(door.gameObject.name, Is.EqualTo(expected));
                StringAssert.DoesNotContain("/", door.gameObject.name);
                Assert.That(GameObject.Find(door.gameObject.name), Is.Not.Null, door.gameObject.name + " can't be found by name.");
            }
            Assert.That(doors, Is.GreaterThanOrEqualTo(5), "The Hub should have the Orientation door and four level doors.");
            Assert.That(GameObject.Find("HubDoor_Level_1_—_Identity_&_Access"), Is.Not.Null);
            Assert.That(GameObject.Find("HubDoor_Orientation_(optional)"), Is.Not.Null);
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
