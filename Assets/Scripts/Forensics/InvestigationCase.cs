using System;
using System.Collections.Generic;
using Cyverse.Core;
using Cyverse.Interaction;

namespace Cyverse.Forensics
{
    /// <summary>One investigation question, answered in the Evidence
    /// Explorer by tagging the artifact that proves it (<see cref="artifactId"/>).
    /// <see cref="finding"/> is the short result the evidence board shows; a
    /// hint halves the award.</summary>
    public class CaseQuestion
    {
        public readonly string prompt;
        public readonly string artifactId;
        public readonly string finding;
        public readonly string hint;
        public readonly int points;
        private readonly IReadOnlyDictionary<string, string> whyNot;

        public string WhyNot(string id) =>
            whyNot != null && whyNot.TryGetValue(id, out string note) ? note : null;

        public bool Answered;
        public bool HintUsed;
        /// <summary>Wrong items tagged for this question so far.</summary>
        public int WrongAttempts;
        public bool AttemptedWrong => WrongAttempts > 0;

        public CaseQuestion(string prompt, string artifactId, string finding, string hint, int points = 120)
            : this(prompt, artifactId, finding, hint, points, null) { }

        public CaseQuestion(string prompt, string artifactId, string finding, string hint, int points,
            IReadOnlyDictionary<string, string> whyNot)
        {
            this.prompt = prompt;
            this.artifactId = artifactId;
            this.finding = finding;
            this.hint = hint;
            this.points = points;
            this.whyNot = whyNot;
        }

        /// <summary>Mark answered and bank the score. Full points first try
        /// without hint; the hint halves it. Survey testers found the old
        /// rule (any wrong tag cut it to a third) unfair while still learning
        /// the tool, so one wrong tag now costs a quarter and two or more
        /// cost half. Returns the award.</summary>
        public int Award()
        {
            Answered = true;
            int award = points;
            if (HintUsed) award /= 2;
            if (WrongAttempts == 1) award = award * 3 / 4;
            else if (WrongAttempts >= 2) award /= 2;
            award = Math.Max(20, award);
            ScoreSystem.QuizTotal++;
            if (!AttemptedWrong)
            {
                ScoreSystem.QuizCorrect++;
                ScoreSystem.Streak++;
                if (ScoreSystem.Streak > ScoreSystem.BestStreak) ScoreSystem.BestStreak = ScoreSystem.Streak;
            }
            else
            {
                ScoreSystem.Streak = 0;
            }
            ScoreSystem.Add(award);
            return award;
        }
    }

    /// <summary>
    /// A Level 3 case file: questions worked in order on the seized phone in
    /// the Evidence Explorer. Progress lives here, so stepping away and
    /// reopening resumes.
    /// </summary>
    public class InvestigationCase
    {
        public readonly string title;
        public readonly CaseQuestion[] questions;

        public event Action QuestionAnswered;
        public event Action CaseCompleted;

        public InvestigationCase(string title, CaseQuestion[] questions)
        {
            this.title = title;
            this.questions = questions;
        }

        public int AnsweredCount
        {
            get { int n = 0; foreach (var q in questions) if (q.Answered) n++; return n; }
        }

        public bool IsComplete => AnsweredCount >= questions.Length;

        public CaseQuestion Current
        {
            get { foreach (var q in questions) if (!q.Answered) return q; return null; }
        }

        public int CurrentIndex
        {
            get { for (int i = 0; i < questions.Length; i++) if (!questions[i].Answered) return i; return questions.Length; }
        }

        public void NotifyAnswered()
        {
            QuestionAnswered?.Invoke();
            if (IsComplete) CaseCompleted?.Invoke();
        }

        // ---- Level 3 content --------------------------------------------------

        /// <summary>
        /// "Case: Spartan Gold" on the seized phone, worked in the Evidence
        /// Explorer: the first half of the one-device story (lure, click,
        /// payload, attacker infrastructure): the classic phishing kill chain
        /// and the pivot to the attacker's next domain. Artifact ids live in
        /// <see cref="PhoneImage.Build"/>.
        /// </summary>
        public static InvestigationCase SpartanGoldPhone()
        {
            return new InvestigationCase(
                "CASE 1: SPARTAN GOLD",
                new[]
                {
                new CaseQuestion(
                    "Users reported a \"Spartan Gold\" prize scam. Open TEXT MESSAGES on the left, find the text that delivered it to this phone, select it, and press TAG AS EVIDENCE.",
                    "msg_lure", "PRIZE TEXT",
                    "It is the message from a number that is not in the contacts, with a link in it. Type spartan in the filter box to narrow the list.",
                    120),
                new CaseQuestion(
                    "The same campaign also came by EMAIL. Tag the phishing email from prizes@spartan-rewards.com.",
                    "em_phish", "PHISH EMAIL",
                    "Two emails mention Spartan. Check the From field: only one comes from outside cyverse.edu.",
                    120),
                new CaseQuestion(
                    "Did the owner click? Tag the WEB HISTORY visit to the claim-now link.",
                    "web_claim", "CLAIM-NOW",
                    "Look for spartan-rewards.com/claim-now. The detail pane says what opened it.",
                    120),
                new CaseQuestion(
                    "A minute after the visit something new landed on the phone. Tag the INSTALLED APP that did not come from the app store.",
                    "app_goldclaim", "GOLD CLAIM APP",
                    "Read each app's \"Installed from\" field. Apps from a browser download skip the store's checks.",
                    120),
                new CaseQuestion(
                    "Infrastructure time. Tag the NETWORK record that shows the Gold Claim app sending data to the attacker's server.",
                    "net_goldclaim", PhoneImage.AttackerIp,
                    "Filter by gold claim. You want app traffic, not a DNS lookup.",
                    120, new Dictionary<string, string>
                    {
                        ["dns_spartan"] = "That's a DNS lookup: the phone asked where the site lives. Find the Gold Claim app sending data.",
                        ["net_mail"] = "That's normal traffic from a known app.",
                        ["net_chat"] = "That's normal traffic from a known app.",
                    }),
                new CaseQuestion(
                    "The pivot: tag the DNS lookup of a DIFFERENT domain that resolves to that same IP. That is the attacker's next campaign.",
                    "dns_goldupdates", "GOLD-UPDATES.NET",
                    "Filter by 45.133.7.22. spartan-rewards.com is the domain you already know; the other one is new.",
                    140, new Dictionary<string, string>
                    {
                        ["dns_spartan"] = "That's the domain you already know. Find a different domain on the same IP.",
                    }),
                });
        }

        /// <summary>
        /// "Case 2: Midnight Exfil" on the same phone: the second half of the
        /// story. A fake "IT Support" chat contact talks the owner into
        /// photographing confidential files after hours. Teaches chat
        /// artifacts, Wi-Fi history as location evidence, photo metadata, and
        /// tying an account back to known attacker infrastructure.
        /// </summary>
        public static InvestigationCase MidnightExfilPhone()
        {
            const string laterPhoto = "Yes, that's confidential too, but it isn't the first one. Check when each was taken.";
            return new InvestigationCase(
                "CASE 2: MIDNIGHT EXFIL",
                new[]
                {
                new CaseQuestion(
                    "New case, same phone. The day after the phish, someone posing as IT contacted the owner. Tag the CHAT message that asks for confidential files.",
                    "chat_ask", "FAKE IT REQUEST",
                    "Filter by IT Support and read each message. One of them names the files it wants.",
                    140),
                new CaseQuestion(
                    "Office hours end at 19:00. Tag the WI-FI & LOCATION record that puts the phone back in the office after hours.",
                    "wifi_office_night", "23:40 OFFICE",
                    "The phone joins CyVerse-Staff more than once. Look at the times.",
                    140),
                new CaseQuestion(
                    "Tag the FIRST photo of a confidential document. Payroll, client lists, board salaries and merger drafts all count. Check the photo timestamps.",
                    "img_payroll", "07-15 23:52",
                    "Most photos are personal. Check the Location field, then pick the earliest one taken in the office.",
                    140, new Dictionary<string, string>
                    {
                        ["img_clients"] = laterPhoto,
                        ["img_salaries"] = laterPhoto,
                        ["img_mna"] = laterPhoto,
                    }),
                new CaseQuestion(
                    "Where did the photos go? Tag the CHAT message that sent them out.",
                    "chat_sent", "4 PHOTOS SENT",
                    "Look for a sent message with attachments.",
                    140),
                new CaseQuestion(
                    "Tie it together: tag the record that proves \"CyVerse IT Support\" is not CyVerse at all, and links it to the attacker from case 1.",
                    "chat_contact", "ATTACKER ACCOUNT",
                    "Chat contacts are listed in CHATS too. Check the account's directory status and the IP it was last seen from.",
                    160),
                });
        }

        /// <summary>The lab briefing covers custody and imaging. Explorer guidance
        /// appears at the bench when the player can use it.</summary>
        public static VideoStation.Slide[] BriefingSlides() => new[]
        {
            new VideoStation.Slide("DIGITAL FORENSICS",
                "A phishing campaign targeted CyVerse this morning and the SOC seized the work phone that was placed in the security locker. Now that you have the phone, your mission is to: complete a chain-of-custody form, examine the device, uncover the evidence, and trace the attacker’s infrastructure.", 16f),
            // Chain-of-custody explainer (placeholder for a recorded video). The
            // custody form shows up twice on purpose: once in the SOC, again at
            // evidence intake here, because every handoff needs its own entry.
            new VideoStation.Slide("CHAIN OF CUSTODY",
                "Evidence is only reliable if its handling is properly documented. A chain-of-custody record tracks: WHO handled the device, WHAT was transferred, WHEN it happened, WHERE it happened, and WHY it was transferred. Because the phone transferred from the SOC to you, record the transfer in the lab, seal the evidence, and have both parties sign.", 19f),
            new VideoStation.Slide("HASH VALUES",
                "A hash, such as SHA-256, is a digital fingerprint of a device image. Calculate the hash when the image is created. Calculate it again when the image is received. Compare the two values. Matching hashes confirm that the two images are identical. Missing records or signatures can make evidence harder to defend in court, even when the evidence itself is authentic.", 21f),
            new VideoStation.Slide("FROM IMAGE TO ARTIFACTS",
                "Digital forensics analysts never work directly on the original device. They work from a verified forensic copy. Before processing the image, configure the forensic tool: select the case type, identify the device, and choose what data to extract. The tool then processes the forensic copy and organizes the results into artifacts, such as messages, email, apps, network activity, and system records.", 21f),
        };
    }
}
