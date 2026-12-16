using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Cyverse.Tests
{
    /// <summary>
    /// The last plain props in the Level 4 game room are modelled: the
    /// console lounge has a sofa (not the box couch) that still blocks the
    /// player, each hoop shooter's cabinet has a coin door and PLAY button,
    /// and the ticket dispenser has its TICKETS plate.
    /// </summary>
    public sealed class Level4LoungePropsTests
    {
        [UnityTest]
        [Timeout(60000)]
        public IEnumerator GameRoom_PlainPropsAreModelled()
        {
            SceneManager.LoadScene("Level4_CyberAttack", LoadSceneMode.Single);
            for (int i = 0; i < 6; i++) yield return null;

            GameObject lounge = GameObject.Find("ConsoleLounge");
            Assert.That(lounge, Is.Not.Null, "Level 4 should build the console lounge.");
            Transform sofa = lounge.transform.Find("Sofa");
            Assert.That(sofa, Is.Not.Null, "The console lounge should have the modelled sofa.");
            Assert.That(lounge.transform.Find("Couch"), Is.Null, "The plain box couch should be gone.");
            Assert.That(sofa.GetComponentsInChildren<BoxCollider>().Length, Is.GreaterThanOrEqualTo(4),
                "The sofa should still block the player (deck, back and both arms).");
            foreach (string part in new[] { "Feet", "SeatCushions", "BackCushions", "Arms", "PillowA", "PillowB" })
                Assert.That(sofa.Find(part), Is.Not.Null, "The sofa is missing " + part + ".");

            int hoops = 0;
            foreach (Transform t in Object.FindObjectsOfType<Transform>())
            {
                if (t.name != "HoopShooter") continue;
                hoops++;
                foreach (string part in new[] { "KickPlate", "CoinDoor", "CoinSlots", "TicketMouth", "PlayButton", "SideStripes" })
                    Assert.That(t.Find(part), Is.Not.Null, "A hoop shooter cabinet is missing " + part + ".");
            }
            Assert.That(hoops, Is.EqualTo(2), "Level 4 has two hoop shooters.");

            GameObject counter = GameObject.Find("PrizeCounter");
            Assert.That(counter, Is.Not.Null);
            Assert.That(counter.transform.Find("TicketMachine"), Is.Not.Null);
            Assert.That(counter.transform.Find("Ticket_Text"), Is.Not.Null, "The ticket dispenser should carry a TICKETS plate.");
        }
    }
}
