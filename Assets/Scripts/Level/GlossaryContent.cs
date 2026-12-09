namespace Cyverse.Level
{
    /// <summary>
    /// One glossary entry. Topic ties it to a station for the unlock-on-discovery
    /// codex mechanic; null Topic means "general knowledge," always visible.
    /// </summary>
    public class GlossaryEntry
    {
        public readonly string Term;
        public readonly string Definition;
        public readonly StationSetup.Topic? Topic;

        public GlossaryEntry(string term, string definition, StationSetup.Topic? topic)
        {
            Term = term;
            Definition = definition;
            Topic = topic;
        }
    }

    /// <summary>
    /// In-game glossary, curated from the CyVerse concepts list (NICCS / NIST
    /// derived definitions, condensed for gameplay). Data only — edit copy here
    /// without touching UI code. Entries tagged with a station Topic unlock
    /// (become readable) once that station is reviewed; untagged entries are
    /// general knowledge, always unlocked.
    /// </summary>
    public static class GlossaryContent
    {
        public static readonly GlossaryEntry[] Entries =
        {
            new GlossaryEntry("Access",
                "The ability to communicate with a system, use its resources, or gain knowledge of the information it contains.",
                StationSetup.Topic.IAM),
            new GlossaryEntry("Access Control",
                "Granting or denying specific requests to obtain and use information, services, or entry to physical facilities.",
                StationSetup.Topic.IAM),
            new GlossaryEntry("Accountability",
                "Users are answerable for their actions. Activity is logged and audited so actions can be traced to a specific person.",
                StationSetup.Topic.IAM),
            new GlossaryEntry("Authentication",
                "Proving you are who you claim to be: something you know (password), something you have (token or device), or something you are (biometric).",
                StationSetup.Topic.IAM),
            new GlossaryEntry("Authorization",
                "Once identity is verified, the system decides what you're allowed to do. Being inside a system doesn't mean you can access everything in it.",
                StationSetup.Topic.IAM),
            new GlossaryEntry("I/AM",
                "Identification and Access Management: the controls that verify who you are and determine what you may access — identification, authentication, authorization, and accountability.",
                StationSetup.Topic.IAM),
            new GlossaryEntry("Identification",
                "Claiming an identity — how you tell a system who you are. A username, employee ID, or email address can all serve as identifiers.",
                StationSetup.Topic.IAM),
            new GlossaryEntry("Multi-Factor Authentication (MFA)",
                "Verifying identity with two or more different kinds of evidence, such as a password plus a code from your phone.",
                StationSetup.Topic.IAM),

            new GlossaryEntry("CIA Triad",
                "The three pillars of information security: Confidentiality, Integrity, and Availability.",
                StationSetup.Topic.CIA),
            new GlossaryEntry("Confidentiality",
                "Only authorized people can access information. Unauthorized requests for sensitive data are blocked.",
                StationSetup.Topic.CIA),
            new GlossaryEntry("Integrity",
                "Guarding against improper modification or destruction of information — for example, an attacker altering financial records.",
                StationSetup.Topic.CIA),
            new GlossaryEntry("Availability",
                "Information and resources are accessible to authorized users when needed, reliably and without disruption.",
                StationSetup.Topic.CIA),

            new GlossaryEntry("NICE Framework",
                "The National Initiative for Cybersecurity Education's map of cybersecurity work: the roles, knowledge, and skills of the workforce.",
                StationSetup.Topic.NICE),
            new GlossaryEntry("NICE: Oversight & Governance",
                "Provides leadership, management, and direction so an organization can manage cybersecurity risk effectively.",
                StationSetup.Topic.NICE),
            new GlossaryEntry("NICE: Design & Development",
                "Researches, designs, develops, and tests secure technology systems, including cloud and perimeter networks.",
                StationSetup.Topic.NICE),
            new GlossaryEntry("NICE: Implementation & Operation",
                "Implements, administers, configures, and maintains systems for effective, secure performance.",
                StationSetup.Topic.NICE),
            new GlossaryEntry("NICE: Protection & Defense",
                "Protects against, identifies, and analyzes risks and threats to technology systems and networks.",
                StationSetup.Topic.NICE),
            new GlossaryEntry("NICE: Investigation",
                "Conducts cybersecurity and cybercrime investigations, including collecting and analyzing digital evidence.",
                StationSetup.Topic.NICE),

            // General knowledge — not taught at any single station, so these
            // start unlocked rather than dead-ending the collection.
            new GlossaryEntry("Active Attack",
                "An actual assault by an intentional threat source that attempts to alter a system, its resources, its data, or its operations.",
                null),
            new GlossaryEntry("Advanced Persistent Threat (APT)",
                "A sophisticated, well-resourced adversary that uses multiple attack vectors and adapts over a long period to achieve its goals.",
                null),
            new GlossaryEntry("Adversary",
                "An individual, group, organization, or government that conducts — or intends to conduct — detrimental activities.",
                null),

            // --- Level 1: Cyber Defense (SOC Analyst / Protection & Defense) ---
            // IMPORTANT: always APPEND new entries here, never insert earlier in
            // the array — GlossaryProgress persists unlocked entries by raw
            // array index, so reordering would corrupt returning players' saved
            // progress (silently unlocking the wrong terms).
            new GlossaryEntry("SIEM",
                "Security Information and Event Management: a platform that collects and correlates log data from across an organization to spot suspicious activity in real time.",
                StationSetup.Topic.SIEM),
            new GlossaryEntry("Log Correlation",
                "Connecting related log entries from different systems to reveal a pattern (like a single attack) that no single log would show alone.",
                StationSetup.Topic.SIEM),
            new GlossaryEntry("Security Event",
                "An observable occurrence in a system or network — not every event is an incident, but every incident starts as one or more events.",
                StationSetup.Topic.SIEM),
            new GlossaryEntry("Alert Triage",
                "Reviewing and prioritizing security alerts to separate real threats from false positives before they're escalated.",
                StationSetup.Topic.SIEM),

            new GlossaryEntry("EDR",
                "Endpoint Detection and Response: software that continuously monitors laptops, servers, and other endpoints for malicious activity and can isolate a compromised device.",
                StationSetup.Topic.EDR),
            new GlossaryEntry("Endpoint",
                "Any device — laptop, phone, server, workstation — that connects to a network and can be a target or entry point for an attack.",
                StationSetup.Topic.EDR),
            new GlossaryEntry("Containment",
                "Isolating an affected system so an attack can't spread further while it's investigated and cleaned up.",
                StationSetup.Topic.EDR),
            new GlossaryEntry("AI-Driven Detection",
                "Using machine learning to recognize attack patterns and anomalies faster and at greater scale than manual review alone.",
                StationSetup.Topic.EDR),

            new GlossaryEntry("Incident Response (IR)",
                "The organized process of detecting, containing, eradicating, and recovering from a cybersecurity incident.",
                StationSetup.Topic.INCIDENT),
            new GlossaryEntry("Mitigation",
                "Action taken to reduce the severity or likelihood of a threat — patching a vulnerability, blocking an IP, or revoking stolen credentials.",
                StationSetup.Topic.INCIDENT),
            new GlossaryEntry("Eradication",
                "Removing the root cause of an incident — malware, a backdoor, a compromised account — not just its visible symptoms.",
                StationSetup.Topic.INCIDENT),
            new GlossaryEntry("Recovery",
                "Restoring affected systems to normal operation and verifying the threat is fully gone before returning to business as usual.",
                StationSetup.Topic.INCIDENT),

            // Shared and Level 2-3 terms players read in briefings, the SOC
            // and the Evidence Lab. Untagged: no station review unlocks them.
            new GlossaryEntry("Security Operations Center (SOC)",
                "The team and room that watch an organization's alerts around the clock and respond when something looks wrong.",
                null),
            new GlossaryEntry("IP Address",
                "The number that identifies a device on a network, like a street address for internet traffic.",
                null),
            new GlossaryEntry("Command and Control (C2)",
                "The server an attacker uses to send orders to hacked computers and collect what they steal.",
                null),
            new GlossaryEntry("Digital Forensics",
                "Collecting and examining evidence from computers and phones in a way that holds up in court.",
                null),
            new GlossaryEntry("Chain of Custody",
                "The signed record of who held a piece of evidence, when and why, from seizure to court. A gap can get evidence thrown out.",
                null),
            new GlossaryEntry("Write Blocker",
                "A device between the evidence and the lab computer that lets data be read but never changed.",
                null),
            new GlossaryEntry("Forensic Image",
                "An exact copy of a device's storage. Examiners work on the copy and keep the original untouched.",
                null),
            new GlossaryEntry("Hash (SHA-256)",
                "A fingerprint calculated from data. If even one bit changes, the hash changes, so matching hashes prove a copy is exact.",
                null),
            new GlossaryEntry("Metadata",
                "Data about data, such as when a photo was taken and where. It often tells an examiner more than the file itself.",
                null),
            new GlossaryEntry("Optical Character Recognition (OCR)",
                "Software that reads the words in a picture, such as a screenshot, so they can be searched.",
                null),

            // Level 4 (Cyber Attack) terms. Untagged so they read before the
            // stations, which have no review step to unlock them.
            new GlossaryEntry("Red Team",
                "Security staff who play the attacker, with permission, to find weak spots before real attackers do.",
                null),
            new GlossaryEntry("Reconnaissance (Recon)",
                "The first step of an attack: gathering public details about a target, such as staff names or exposed services.",
                null),
            new GlossaryEntry("Phishing",
                "A trick message, usually email, that gets someone to click a link, open a file, or hand over a password.",
                null),
            new GlossaryEntry("Social Engineering",
                "Tricking a person into helping an attacker, for example with a fake job offer, an urgent email or a message from a friend's hacked account.",
                null),
            new GlossaryEntry("Account Takeover",
                "When an attacker gets into someone's account and uses it, often to message that person's friends and trick them too.",
                null),
            new GlossaryEntry("DNS Hijacking",
                "Changing the address book a network uses to find websites, so a real web address opens the attacker's fake copy.",
                null),
            new GlossaryEntry("Denial of Service (DoS)",
                "Flooding a service or connection with junk traffic until real users can't get through.",
                null),
            new GlossaryEntry("Third-Party Breach",
                "An attack on a vendor a company relies on, such as a cloud service, that exposes the company's data too.",
                null),
            new GlossaryEntry("Least Privilege",
                "Giving each account only the access it needs for its job, so one stolen account can't reach everything.",
                null),
            new GlossaryEntry("Lateral Movement (Pivot)",
                "Hopping from one hacked computer or account to others inside the same network.",
                null),
            new GlossaryEntry("Exfiltration",
                "Copying stolen data out of an organization to a place the attacker controls.",
                null),
            new GlossaryEntry("Covering Tracks",
                "Hiding or deleting signs of an attack. Logs nobody can edit make this much harder.",
                null),
            new GlossaryEntry("Rules of Engagement",
                "The written limits on what a red team may test, so the exercise stays safe and approved.",
                null),
        };

        public static string StationName(StationSetup.Topic topic)
        {
            switch (topic)
            {
                case StationSetup.Topic.IAM: return "the I/AM Kiosk";
                case StationSetup.Topic.CIA: return "the CIA Triad Hologram";
                case StationSetup.Topic.NICE: return "the NICE Workforce Roles Board";
                case StationSetup.Topic.SIEM: return "the SIEM Console";
                case StationSetup.Topic.EDR: return "the EDR Terminal";
                case StationSetup.Topic.INCIDENT: return "the Incident Response Board";
                default: return "another station";
            }
        }
    }
}
