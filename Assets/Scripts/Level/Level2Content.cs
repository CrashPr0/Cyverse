using Cyverse.Interaction;
using Cyverse.Quiz;

namespace Cyverse.Level
{
    /// <summary>
    /// Level 2 — Cyber Defense (SOC Analyst / Protection &amp; Defense) content:
    /// the briefing, the SOC investigation scenarios, the incident-response
    /// playbook, and the certification exam. Data only — educators can
    /// edit copy here without touching gameplay code.
    /// </summary>
    public static class Level2Content
    {
        // ---- Briefing ---------------------------------------------------------

        // Monitor, detect, respond: one slide each, in Tonia's wording from
        // her beta analysis (Dec 2026). Her text is longer than the old
        // slides, so VideoStation lets a long body shrink to fit the screen
        // instead of cutting it off, and each slide stays up longer.
        // Digital Forensics repeats the custody form on purpose (and
        // explains why), so the custody line stays brief.
        public static VideoStation.Slide[] BriefingSlides() => new[]
        {
            new VideoStation.Slide("MONITOR  //  Security Information and Event Management (SIEM)",
                "Welcome to the Security Operations Center (SOC), the team responsible for defending the company's digital environment. A SOC continuously MONITORS for suspicious activity, DETECTS and investigates potential threats, and RESPONDS to security incidents to protect the organization. A SIEM (Security Information and Event Management) is a monitoring tool that collects and analyzes activity logs from across the organization's systems, looking for suspicious patterns and generating alerts. Not every alert is a real threat. With hundreds of alerts, analysts can miss the real threat, called alert fatigue.", 24f),
            new VideoStation.Slide("DETECT  //  Endpoint Detection and Response (EDR)",
                "Next, they DETECT suspicious activity on devices. EDR (Endpoint Detection and Response) monitors what actually runs on each computer, or endpoint, looking for signs of malicious activity. Malware can disguise itself with familiar names, such as a file that looks like a PDF but is actually an executable program (.exe), or hide in scripts that run suspicious commands. EDR looks beyond the file names to identify what programs are actually doing and spot potentially malicious behavior.", 21f),
            new VideoStation.Slide("RESPOND  //  INCIDENT RESPONSE",
                "Once a threat is confirmed, they must RESPOND by following a process: Preparation, Detection, Containment, Eradication, Recovery, and Lessons Learned. Skipping steps destroys evidence, leaves threats behind, or reinfects the network. A compromised device can become digital evidence. A chain-of-custody form logs who collected the evidence, when it was collected, where it is stored, and where it is handed to at every handoff.", 19f),
        };

        // ---- Task 1: SIEM alert queue ----------------------------------------

        public enum SocVerdict { MatchBenignPositive, NoMatchPossibleTruePositive }

        [System.Serializable]
        public class SocEventRow
        {
            public string time, computer, user, activity;
            public SocEventRow(string time, string computer, string user, string activity)
            { this.time = time; this.computer = computer; this.user = user; this.activity = activity; }
        }

        [System.Serializable]
        public class SocWorkstationView
        {
            public string computer;
            public string[] lines;
            public SocWorkstationView(string computer, string line1, string line2)
            { this.computer = computer; lines = new[] { line1, line2 }; }
        }

        [System.Serializable]
        public class SocScenario
        {
            public string title, description, resolution;
            public SocEventRow[] rows;
            public SocWorkstationView[] workstations;
            public int triggerRowIndex;
            public SocVerdict correctVerdict;

            public SocScenario(string title, string description, SocEventRow[] rows,
                int triggerRowIndex, SocWorkstationView[] workstations,
                SocVerdict correctVerdict, string resolution)
            {
                this.title = title;
                this.description = description;
                this.rows = rows;
                this.triggerRowIndex = triggerRowIndex;
                this.workstations = workstations;
                this.correctVerdict = correctVerdict;
                this.resolution = resolution;
            }

            public SocWorkstationView Workstation(string computer)
            {
                foreach (var view in workstations)
                    if (view.computer == computer) return view;
                return null;
            }
        }

        /// <summary>The SOC room's reusable three-case investigation sequence.
        /// Every case has four distinct computers and exactly one trigger row.</summary>
        public static SocScenario[] SocScenarios()
        {
            string culprit = ScenarioRoster.Current.socUser;
            return new[]
            {
            new SocScenario(
                "Unusual Script Execution Detected",
                "A script bypassed normal safety settings on WS-02. Verify whether an employee ran this on purpose.",
                new[]
                {
                    new SocEventRow("09:02", "WS-01", "j.smith",  "mail app — reading email"),
                    new SocEventRow("09:04", "WS-02", "m.garcia", "script tool running printer_fix.ps1 with safety checks bypassed"),
                    new SocEventRow("09:05", "WS-03", culprit,     "web browser — browsing intranet"),
                    new SocEventRow("09:07", "WS-04", "a.patel",  "spreadsheet app — editing Q3_budget.xlsx"),
                },
                1,
                new[]
                {
                    new SocWorkstationView("WS-01", "Mail app — Inbox", "Mail sync complete"),
                    new SocWorkstationView("WS-02", "Script tool — printer_fix.ps1 — Repairing print spooler... 78%", "IT Helpdesk #4412 — Run printer_fix.ps1 to resolve your issue"),
                    new SocWorkstationView("WS-03", "Web browser — Company Intranet", "No alerts on this workstation"),
                    new SocWorkstationView("WS-04", "Spreadsheet — Q3_budget.xlsx", "AutoSave complete"),
                },
                SocVerdict.MatchBenignPositive,
                "FALSE ALARM (benign positive) — the employee is visibly running the helpdesk-approved printer repair."),

            new SocScenario(
                "Mass File Copy Detected",
                "A large number of files were copied off WS-04 after hours. Verify whether this was authorized.",
                new[]
                {
                    new SocEventRow("18:21", "WS-01", "j.smith",  "video call app — in a call"),
                    new SocEventRow("18:25", "WS-03", culprit,     "music app — playing audio"),
                    new SocEventRow("18:30", "WS-04", "a.patel",  "backup tool copying 2,300 files to the file server backups"),
                    new SocEventRow("18:32", "WS-02", "m.garcia", "mail app — sending email"),
                },
                2,
                new[]
                {
                    new SocWorkstationView("WS-01", "Video call — active call", "Microphone connected"),
                    new SocWorkstationView("WS-02", "Mail app — composing message", "Connected to mail server"),
                    new SocWorkstationView("WS-03", "Music app — playing audio", "No file activity"),
                    new SocWorkstationView("WS-04", "Backup tool — 2,300 files → file server backups (62%)", "Calendar — Friday 6:30 PM weekly backup runs automatically"),
                },
                SocVerdict.MatchBenignPositive,
                "FALSE ALARM (benign positive) — the visible activity and calendar confirm the scheduled backup."),

            new SocScenario(
                "Suspicious Account Discovery Commands",
                "Commands used to secretly map user accounts ran on WS-03 overnight. Verify whether the employee ran them.",
                new[]
                {
                    new SocEventRow("02:09", "WS-01", "j.smith",  "mail app — background mail sync"),
                    new SocEventRow("02:11", "WS-02", "m.garcia", "file sync app — background file sync"),
                    new SocEventRow("02:13", "WS-03", culprit,     "command window running net user /domain — a command that lists every employee account"),
                    new SocEventRow("02:15", "WS-04", "a.patel",  "video call app — background sync"),
                },
                2,
                new[]
                {
                    new SocWorkstationView("WS-01", "Mail app background sync", "Screen unlocked — user active"),
                    new SocWorkstationView("WS-02", "File sync app running in the background", "Screen unlocked — user active"),
                    new SocWorkstationView("WS-03", $"Screen locked — {culprit} last active 17:42 yesterday", "No user programs running — machine idle since 17:45"),
                    new SocWorkstationView("WS-04", "Video call app background sync", "No command prompt activity"),
                },
                SocVerdict.NoMatchPossibleTruePositive,
                "POSSIBLY REAL (true positive) — WS-03 was locked and idle, so nobody at the desk ran that command."),
            };
        }

        /// <summary>One alert in the SIEM queue.</summary>
        public class Alert
        {
            public readonly string source, text, why;
            public readonly bool escalate; // true = a real incident
            public Alert(string source, string text, bool escalate, string why)
            { this.source = source; this.text = text; this.escalate = escalate; this.why = why; }
        }

        /// <summary>Deliberately noise-heavy: 4 real incidents buried in 5
        /// benign events, so triage — not spotting — is the skill.</summary>
        public static Alert[] Alerts() => new[]
        {
            new Alert("auth-svc", "Scheduled antivirus scan completed on WS-11", false,
                "Routine maintenance. Escalating noise is how teams burn out."),
            new Alert("auth-svc", "47 failed logins then ONE success — account svc_backup", true,
                "Many failed attempts ending in one success means someone guessed the password (password spraying)."),
            new Alert("print-svc", "Printer PR-02 reported offline", false,
                "An IT nuisance, not a security incident."),
            new Alert("net-flow", "Sustained outbound traffic to 45.133.7.22 (known C2)", true,
                "Traffic to a known command-and-control (C2) address, a server that remotely directs malware, means an active foothold."),
            new Alert("hr-portal", "User updated their profile photo", false,
                "Normal user activity."),
            new Alert("edr-agent", "A script tool launched with a scrambled (encoded) command on WS-14", true,
                "A scrambled command hides what is being run — a hallmark of intrusions."),
            new Alert("backup-svc", "Nightly backup job started on schedule", false,
                "Expected automation."),
            new Alert("file-svc", "1,400 files renamed with .locked extension in /finance", true,
                "Mass renaming to a new extension is ransomware (malware that locks files for a ransom) encrypting files."),
            new Alert("wifi-ap", "Guest Wi-Fi access point rebooted", false,
                "Infrastructure noise."),
        };

        // ---- Task 2: EDR endpoint fleet ---------------------------------------

        /// <summary>One workstation on the floor.</summary>
        public class EndpointDef
        {
            public readonly string hostname, why;
            public readonly string[] processes;
            public readonly bool compromised;
            public EndpointDef(string hostname, string[] processes, bool compromised, string why)
            { this.hostname = hostname; this.processes = processes; this.compromised = compromised; this.why = why; }
        }

        public static EndpointDef[] Endpoints() => new[]
        {
            new EndpointDef("WS-01", new[] { "Mail app — Inbox", "Mail sync complete" }, false,
                "SOC verification workstation"),
            new EndpointDef("WS-02", new[] { "Script tool — printer_fix.ps1", "IT Helpdesk ticket #4412" }, false,
                "SOC verification workstation"),
            new EndpointDef("WS-03", new[] { "Screen locked", "Machine idle" }, true,
                "Possible compromised computer"),
            new EndpointDef("WS-04", new[] { "Backup Utility", "Weekly backup scheduled" }, false,
                "SOC verification workstation"),
        };

        // ---- Task 3: Incident Response playbook -------------------------------

        /// <summary>The NIST-style IR lifecycle, in order. Slot i expects
        /// step i — placing them out of order is the failure mode the task
        /// is built to teach.</summary>
        public static string[] PlaybookSteps() => new[]
        {
            "PREPARATION",
            "DETECTION",
            "CONTAINMENT",
            "ERADICATION",
            "RECOVERY",
            "LESSONS LEARNED",
        };

        /// <summary>What each step is for, in Tonia's words. Shown when a
        /// card is placed on its step.</summary>
        public static string[] PlaybookWhy() => new[]
        {
            "Have the tools, plans and procedures ready before an incident occurs.",
            "Identify suspicious activity and confirm whether a security incident has occurred.",
            "Isolate affected devices and systems to prevent the threat from spreading.",
            "Remove malware, malicious files, and the root cause of the incident.",
            "Restore affected systems and verify they are safe to use.",
            "Review what happened and improve security to prevent similar incidents.",
        };

        // ---- Certification exam ------------------------------------------------

        // Survey testers found the exam too easy: the wrong options were
        // jokes ("assign blame", "PDFs can't be emailed"). Six questions,
        // with wrong answers a new analyst could believe, at the same 80% pass
        // mark (5 of 6). Wording is Tonia's from her beta analysis (Dec 2026).
        public static QuizQuestion[] ExamQuestions() => new[]
        {
            new QuizQuestion(
                "On a typical day, most alerts generated by a SIEM (Security Information and Event Management) turn out to be:",
                new[] { "Real attacks that were stopped automatically", "Harmless activity that still has to be checked", "Signs the SIEM is set up wrong" },
                1,
                "Most SIEM alerts are noise, not actual threats. The challenge is reviewing alerts quickly, filtering out harmless activity, and spotting the real threats without becoming overwhelmed. This is known as alert fatigue."),
            new QuizQuestion(
                "You receive an email attachment named invoice_2026.pdf.exe. Why should you be suspicious?",
                new[] { "Double extensions mean the file is damaged", "It is a program pretending to be a document", "Invoices should always be sent as spreadsheets" },
                1,
                "The computer uses the final file extension to identify the file type. In this case, .exe indicates an executable program, while .pdf is added to make the file look like a harmless document."),
            new QuizQuestion(
                "EDR (Endpoint Detection and Response) detects malware actively running on a laptop. What should you do first?",
                new[] { "Isolate the laptop from the network", "Delete the malware file", "Restore the laptop from last night's backup" },
                0,
                "Contain the threat first. Isolating the laptop helps prevent the malware from spreading to other systems. Deleting or restoring while it is still connected lets it spread or come back."),
            new QuizQuestion(
                "Which is the correct order to respond to a security incident?",
                new[] { "Detection, Eradication, Containment, Recovery", "Preparation, Detection, Containment, Eradication, Recovery, Lessons Learned", "Containment, Detection, Recovery, Eradication" },
                1,
                "First, identify the threat. Next, contain it to prevent further spread. Then remove the threat and restore affected systems. Removing malware or another threat before containing it allows it to spread to other systems."),
            new QuizQuestion(
                "Why is the Lessons Learned phase important in incident response?",
                new[] { "To find out which employee caused the incident", "To feed what happened back into better defenses", "To write the report required by law" },
                1,
                "Lessons Learned is about improving defenses, not assigning blame. The team reviews what happened, identifies security gaps, and makes improvements to prevent the same attack from happening again. Those improvements feed back into the Preparation phase."),
            new QuizQuestion(
                "You hand a seized laptop to the forensics team. What must the chain-of-custody record include?",
                new[] { "Who handed it over, who received it, and when", "Only the laptop's serial number", "The analyst's opinion of what happened" },
                0,
                "Every evidence handoff must be documented, including names and times. This protects the evidence and ensures it can be trusted during an investigation."),
        };

        /// <summary>Par score: SIEM 9x40=360, EDR 2x70+80=220, playbook
        /// 6x50=300, exam 6x100=600. Grades the results screen on this
        /// level's own scale rather than Level 0's.</summary>
        public const int ParScore = 1480;
    }
}
