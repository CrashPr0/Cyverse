using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Cyverse.Tests
{
    /// <summary>
    /// The Hub's light floor glared white just ahead of the spawn: the floor
    /// kept the gloss of Levels 1-4 and the saved scene's broad overhead fill
    /// spots were still at full strength from the old dark floor. HubPolish
    /// now makes the floor matte and dims those fills, and leaves the door
    /// lights and the rest of the floor tone alone.
    /// </summary>
    public sealed class HubFloorGlarePlayModeTests
    {
        [UnityTest]
        [Timeout(60000)]
        public IEnumerator HubFloor_IsMatte_AndOverheadFillsAreDimmed()
        {
            SceneManager.LoadScene("Hub", LoadSceneMode.Single);
            for (int i = 0; i < 10; i++) yield return null;

            GameObject floor = GameObject.Find("Floor");
            Assert.That(floor, Is.Not.Null, "The Hub has no Floor.");
            Material material = floor.GetComponent<Renderer>().material;
            Assert.That(material.HasProperty("_Smoothness"), Is.True, "The Hub floor isn't using the grid floor shader.");
            Assert.That(material.GetFloat("_Smoothness"), Is.LessThanOrEqualTo(0.15f), "The Hub floor is still glossy.");
            Assert.That(material.GetFloat("_Metallic"), Is.LessThanOrEqualTo(0.01f));
            Assert.That(material.GetFloat("_PulseStrength"), Is.EqualTo(0f), "The pulsing ring is back.");
            Color baseColor = material.GetColor("_BaseColor");
            Assert.That(baseColor.r, Is.GreaterThan(0.5f), "The floor should keep its light gray base.");

            int fills = 0;
            foreach (Light l in Object.FindObjectsOfType<Light>())
            {
                if (l.type == LightType.Spot && l.spotAngle >= 120f)
                {
                    fills++;
                    Assert.That(l.intensity, Is.LessThanOrEqualTo(0.6f + 1e-4f), l.name + " is still a full-strength overhead fill.");
                }
                if (l.name.StartsWith("DoorLight_"))
                    Assert.That(l.intensity, Is.EqualTo(2.6f).Within(1e-4f), l.name + " should keep its pool of light.");
            }
            Assert.That(fills, Is.GreaterThan(0), "The saved Hub's overhead fill spots are missing.");
        }
    }
}
