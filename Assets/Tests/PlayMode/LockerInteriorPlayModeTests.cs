using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Cyverse.Tests
{
    public sealed class LockerInteriorPlayModeTests
    {
        [UnityTest]
        public IEnumerator ForensicsLocker_LightsTheShelfAndLiners()
        {
            yield return SceneManager.LoadSceneAsync("Level3_Forensics");
            yield return null;

            var locker = GameObject.Find("EvidenceLocker_DF");
            Assert.That(locker, Is.Not.Null);
            var light = locker.transform.Find("ChamberLight").GetComponent<Light>();
            Assert.That(light.intensity, Is.GreaterThanOrEqualTo(1.5f));
            Assert.That(light.range, Is.EqualTo(2.4f));
            foreach (string part in new[] { "Shelf", "Liner_L", "Liner_R", "Liner_Top" })
            {
                var surface = locker.transform.Find(part).GetComponent<Renderer>();
                Assert.That(surface.sharedMaterial.color.grayscale, Is.GreaterThanOrEqualTo(0.15f), part);
            }
        }
    }
}
