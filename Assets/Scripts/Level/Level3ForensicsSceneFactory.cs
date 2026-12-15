using UnityEngine;
using Cyverse.Forensics;
using Cyverse.Interaction;

namespace Cyverse.Level
{
    /// <summary>
    /// Level 3 — Digital Forensics (a seized phone, two cases): the standard
    /// two-room template. The task room is a forensic lab with three stations
    /// (01 Evidence Intake, 02 Analyze Evidence with the Evidence Explorer,
    /// 03 Forensic Report; Level3ForensicsPolish builds and labels them) plus
    /// ambient dressing (wall TVs here; server racks and plants come from the
    /// shared furnishings). Palette: analyst green.
    /// </summary>
    public static class Level3ForensicsSceneFactory
    {
        public static Color ForensicGreen => Palette.Accent("Level3");

        public static void BuildAll()
        {
            BuildKit.BuildLighting();
            BuildKit.BuildFloor(ForensicGreen, new Color(0.05f, 0.08f, 0.06f));
            BuildKit.BuildWalls(BuildKit.WallColor);
            BuildKit.BuildCeilingPanels();
            BuildKit.BuildWallDetail(ForensicGreen);
            BuildKit.BuildNeonTrim(ForensicGreen);
            PropFactory.BuildFurnishings();
            BuildDivider();
            BuildVideoRoom();
            BuildTaskRoom();
            var player = BuildKit.BuildPlayer();
            player.transform.position = new Vector3(0f, 2f, -16f);
            // Arrive facing the evidence locker in the wall just come through: it is
            // the first thing to do here.
            player.transform.rotation = Quaternion.LookRotation(
                new Vector3(LockerX, 0f, -19.5f - (-16f)));
            BuildSystems();
        }

        public static GameObject BuildSystems()
        {
            var sys = BuildKit.BuildCommonSystems();
            sys.AddComponent<EvidenceExplorer>();
            sys.AddComponent<Level3ForensicsManager>();
            sys.AddComponent<Level3ForensicsPolish>();
            return sys;
        }

        public static void BuildDivider()
        {
            var mat = BuildKit.MakeStandard(BuildKit.WallColor, 0.45f, 0.25f);
            BuildKit.Spawn(PrimitiveType.Cube, "Divider_W", null,
                new Vector3(-10.8f, 2.5f, 2f), new Vector3(18.4f, 5f, 0.6f), mat, collider: true).isStatic = true;
            BuildKit.Spawn(PrimitiveType.Cube, "Divider_E", null,
                new Vector3(10.8f, 2.5f, 2f), new Vector3(18.4f, 5f, 0.6f), mat, collider: true).isStatic = true;
        }

        public static void BuildVideoRoom()
        {
            VideoStation.Build(new Vector3(0f, 0f, -6f), 0f,
                InvestigationCase.BriefingSlides(), ForensicGreen);

            LockedDoor.Build(new Vector3(0f, 0f, 2f), 0f, 3f,
                "FORENSICS LAB", "Watch the analyst briefing to unlock this door.", ForensicGreen);

            // Return to the Hub from the room the player spawns in. The task
            // room has its own exit; without this one, leaving early means
            // being stuck behind the briefing-locked divider door.
            var spawnExit = HubDoor.Build(new Vector3(4f, 0f, -19.2f), 180f, "Return to Hub",
                "Hub", 0, new Color(0.90f, 0.66f, 0.14f), HubDoor.Mode.Manual);
            spawnExit.SetUnlocked(true);

            BuildEvidenceLocker();
        }

        /// <summary>Same x as the SOC copy on Level 2's north wall (east of the Hub
        /// door, clear of the x=8 column and the south-wall locker banks at x -7..-2.7).</summary>
        public const float LockerX = 6.85f;

        public static Transform BuildGreeter()
        {
            // Between the return door and locker, outside the approach to either.
            var guide = new GameObject("ForensicsGreeter").transform;
            guide.SetPositionAndRotation(new Vector3(LockerX - 1.4f, 0f, -18.05f),
                Quaternion.Euler(0f, -65f, 0f));
            ProceduralRobot.Build(guide, ForensicGreen);
            return guide;
        }

        /// <summary>The Forensics half of the two-way evidence locker, in the south wall
        /// the player arrives through. Idempotent.</summary>
        public static EvidenceLocker BuildEvidenceLocker()
        {
            EvidenceLocker existing = Object.FindObjectOfType<EvidenceLocker>();
            if (existing != null) return existing;
            return EvidenceLocker.Build(new Vector3(LockerX, 0f, -19.48f), 180f,
                EvidenceLocker.Side.Forensics);
        }

        public static void BuildTaskRoom()
        {
            // The investigation desk, front and centre.
            var console = ForensicsConsole.Build(new Vector3(0f, 0f, 10f), 0f, ForensicGreen);

            // Case-flavoured newsroom on the walls.
            string[] caseNews =
            {
                "ALERT: PHISHING WAVE HITS CYVERSE",
                "6 LURES SENT · SUBJECT: GOLD REWARD",
                "SOC: FOLLOW THE EVIDENCE",
                "TIP: PIVOT TEXT → APP → IP → DOMAIN",
            };
            PropFactory.BuildWallTV(null, new Vector3(-19.41f, 2.9f, 12f), -90f, ForensicGreen, caseNews);
            PropFactory.BuildWallTV(null, new Vector3(19.41f, 2.9f, 12f), 90f, ForensicGreen, caseNews, 2);

            // Exit back to the Hub (always unlocked; completion is separate).
            HubDoor.Build(new Vector3(4f, 0f, 19.2f), 0f, "Return to Hub",
                "Hub", 0, new Color(0.90f, 0.66f, 0.14f), HubDoor.Mode.Manual);
        }
    }
}
