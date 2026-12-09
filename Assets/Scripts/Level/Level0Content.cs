using System.Collections.Generic;
using Cyverse.Audio;
using Cyverse.Core;
using Cyverse.Dialogue;

namespace Cyverse.Level
{
    /// <summary>
    /// All of Level 0's narration text in one place, lifted from the "CyVerse
    /// Script" doc. Kept as plain data so writers can edit copy without touching
    /// gameplay code, and so it can later be moved into ScriptableObjects or a
    /// localization table. Attach AudioClips here once voiceover is recorded.
    /// </summary>
    public static class Level0Content
    {
        public static List<DialogueLine> Intro() => new List<DialogueLine>
        {
            new DialogueLine("Security Guard",
                "Welcome to CyberVerse! As a new employee, you'll go through the steps of Identification and Access Management."),
            new DialogueLine("Security Guard",
                "Every time you enter the building or log into a device, app, or website, security controls verify who you are and what you're allowed to access. This process is called Identification and Access Management, or I/AM."),
            new DialogueLine("Security Guard",
                "Walk up to a glowing station and press E to learn each concept. Press Esc at any time for accessibility settings."),
        };

        public static List<DialogueLine> IAM() => new List<DialogueLine>
        {
            new DialogueLine("I/AM",
                "Identity and Access Management (I/AM) is a framework of policies, processes, and technologies that ensures the right people have the right access to the right systems, applications, and data at the right time."),
            new DialogueLine("I/AM",
                "I/AM answers two important questions: 1) Who are you? (Identity) 2) What are you allowed to access? (Access Management)"),
            new DialogueLine("I/AM",
                "The I/AM framework consists of 4 core functions: Identification, Authentication, Authorization, and Accountability."),
            new DialogueLine("I/AM",
                $"Identification is the process of claiming an identity to a system. It involves providing an identifier such as a username, employee ID, or email, to tell the system who you are. Your employee ID is {PlayerIdentity.Callsign}."),
            new DialogueLine("I/AM",
                "Authentication is the process of verifying that the user is who they claim to be. There are three common authentication factors:"),
            new DialogueLine("I/AM",
                "1) Something you know, such as a password. 2) Something you have, such as a token, or SMS or email authentication code. 3) Something you are, such as a fingerprint or face scan. Multi-factor authentication is the strongest verification method."),
            new DialogueLine("I/AM",
                "Authorization determines what data, systems, applications, and networks a user is permitted to access based on their assigned roles and permissions."),
            new DialogueLine("I/AM",
                "Accountability involves tracking and monitoring user activity through access logs and audit trails so that actions can be traced to a specific user, a digital trail that supports investigations and compliance."),
        };

        public static List<DialogueLine> CIA() => new List<DialogueLine>
        {
            new DialogueLine("CIA Triad",
                "The CIA Triad represents the three pillars of cybersecurity: Confidentiality, Integrity and Availability."),
            new DialogueLine("CIA Triad",
                "Confidentiality means ensuring that only authorized people can access private information. If an unauthorized user tries to access personally identifiable information (PII), the system blocks the request instantly."),
            new DialogueLine("CIA Triad",
                "Integrity means to guard against the improper modification or destruction of information. For example, if an attacker attempts to alter financial records, security controls prevent unauthorized changes."),
            new DialogueLine("CIA Triad",
                "Availability means ensuring information and systems are accessible to authorized users when needed. System backups and redundancy are used to minimize disruption and maintain reliable access."),
        };

        // Recorded narration: captions must match the audio word for word
        // (the game promises captions on all narration).
        public static List<DialogueLine> Nice() => new List<DialogueLine>
        {
            new DialogueLine("NICE Workforce Roles",
                "The National Institute of Standards and Technology has identified five cybersecurity workforce roles. They are Oversight and Governance, Design and Development, Implementation and Operation, Protection and Defense, and Investigation.",
                Narration.Clip("nice_00_intro")),
            new DialogueLine("NICE Workforce Roles",
                "The first workforce role, Oversight and Governance, provides leadership, management, direction and advocacy so the organization may effectively manage cybersecurity-related risks to the enterprise and conduct cybersecurity work.",
                Narration.Clip("nice_01_oversight_governance")),
            new DialogueLine("NICE Workforce Roles",
                "The second workforce role, Design and Development, conducts research, conceptualizes, designs, develops, and tests secure technology systems, including on perimeter and cloud-based networks.",
                Narration.Clip("nice_02_design_development")),
            new DialogueLine("NICE Workforce Roles",
                "The third workforce role, Implementation and Operation, provides implementation, administration, configuration, operation and maintenance to ensure effective and efficient technology system performance and security.",
                Narration.Clip("nice_03_implementation_operation")),
            new DialogueLine("NICE Workforce Roles",
                "The fourth workforce role, Protection and Defense, protects against, identifies, and analyzes risks to technology systems or networks. It includes the investigation of cybersecurity events or crimes related to technology systems and networks.",
                Narration.Clip("nice_04_protection_defense")),
            new DialogueLine("NICE Workforce Roles",
                "The fifth workforce role, Investigation, conducts national cybersecurity and cybercrime investigations, including the collection, management, and analysis of digital evidence.",
                Narration.Clip("nice_05_investigation")),
        };

        public static List<DialogueLine> AllReviewed() => new List<DialogueLine>
        {
            new DialogueLine("Security Guard",
                "Excellent work — you've reviewed every station. Head to the Security Scanner and authenticate with a face scan to complete your onboarding.", null, 4f),
        };

        public static List<DialogueLine> Complete() => new List<DialogueLine>
        {
            new DialogueLine("System", "Scan successful.", null, 2.2f),
            new DialogueLine("System",
                $"Access Granted — Level: Employee. Welcome aboard, {PlayerIdentity.Callsign}.", null, 4f),
        };
    }
}
