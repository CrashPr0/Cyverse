namespace Cyverse.UI
{
    /// <summary>
    /// End-of-level recap: three or four plain-language takeaways shown beside
    /// the results card, so players leave each level with what it taught.
    /// Playtesters asked for a summary of what they learned. Keyed by the
    /// results header ("LEVEL 2 COMPLETE"), so Hard copies share it. Edit copy
    /// here; acronyms are spelled out, as elsewhere in the game.
    /// </summary>
    public static class LevelRecap
    {
        public const string Title = "WHAT YOU LEARNED";

        /// <summary>The takeaways for a results header, or null if none.</summary>
        public static string[] For(string headerText)
        {
            switch (headerText)
            {
                case "LEVEL 0 COMPLETE": return Orientation;
                case "LEVEL 1 COMPLETE": return Iam;
                case "LEVEL 2 COMPLETE": return CyberDefense;
                case "LEVEL 3 COMPLETE": return Forensics;
                case "LEVEL 4 COMPLETE": return CyberAttack;
                default: return null;
            }
        }

        // Each entry: a short bold term, then one plain sentence or two.
        public static readonly string[] Orientation =
        {
            "<b>I/AM has four steps.</b> Identification claims who you are, Authentication proves it, Authorization decides what you may do, and Accountability logs it.",
            "<b>The CIA Triad.</b> Confidentiality: only the right people see it. Integrity: nobody changes it improperly. Availability: it's there when needed.",
            "<b>Five NICE workforce roles.</b> Oversight and Governance, Design and Development, Implementation and Operation, Protection and Defense, and Investigation.",
        };

        public static readonly string[] Iam =
        {
            "<b>Identification: Identify yourself.</b> A username or employee ID tells the system who you claim to be. It does not prove your identity on its own.",
            "<b>Authentication: Prove it.</b> Prove your identity with something you know, have, or are. Multi-factor authentication (MFA) combines two or more different types of factors.",
            "<b>Authorization: Limit access.</b> Apply least privilege. Give each role only the access it needs: payroll for HR, server access for authorized admins.",
            "<b>Accountability: Track it.</b> Audit logs record who did what, when, and from where. They help investigators trace activities and spot anything unusual.",
        };

        public static readonly string[] CyberDefense =
        {
            "<b>Watch with a SIEM.</b> Security Information and Event Management collects alerts from every system. Most are noise; the skill is finding the real one.",
            "<b>Catch with EDR.</b> Endpoint Detection and Response shows what runs on each computer. Malware hides behind normal names: find it, then isolate the computer.",
            "<b>Respond in order.</b> Incident Response (IR): Preparation, Detection, Containment, Eradication, Recovery, Lessons Learned.",
            "<b>Chain of custody.</b> Log who collected the evidence, when, and where it went, at every handoff.",
        };

        public static readonly string[] Forensics =
        {
            "<b>Every handoff gets a new custody entry,</b> sealed and signed by both sides.",
            "<b>Matching hashes prove nothing changed.</b> A hash (like SHA-256) taken at collection must match the one taken on receipt.",
            "<b>Work on a verified copy,</b> never the original. The tool sorts it into artifacts: messages, email, apps, network records.",
            "<b>Pivot from record to record.</b> A text leads to a link, a download, then the attacker's IP address. Tag only what proves what happened.",
        };

        public static readonly string[] CyberAttack =
        {
            "<b>Attacks start with people.</b> Slow down and check the sender another way before you click, sign in or pay.",
            "<b>A password alone isn't enough.</b> A stolen password plus an MFA approval you didn't expect opens accounts. Never approve a prompt you didn't start.",
            "<b>Least privilege limits the damage.</b> An account with too many permissions lets one stolen login reach much more.",
            "<b>Attacks land in three places:</b> endpoints (laptops and phones), the router, and cloud services. Each needs its own defense.",
        };

        /// <summary>The recap as rich text for the panel body.</summary>
        public static string Format(string[] points)
        {
            if (points == null || points.Length == 0) return string.Empty;
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < points.Length; i++)
            {
                if (i > 0) sb.Append("\n\n");
                sb.Append("<color=#4CE087>•</color>  ").Append(points[i]);
            }
            return sb.ToString();
        }
    }
}
