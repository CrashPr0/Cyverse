namespace Cyverse.Core
{
    /// <summary>
    /// The study information shown from Settings → Study Info, and the one
    /// line on the title screen that points to it.
    ///
    /// PLACEHOLDER: this is draft wording, not IRB-approved text. Before a
    /// study session, replace <see cref="Body"/> with the approved wording and
    /// fill in the research team contact, then set <see cref="IsPlaceholder"/>
    /// to false so the draft banner goes away.
    /// </summary>
    public static class StudyNotice
    {
        /// <summary>True while <see cref="Body"/> is still the draft. The card
        /// shows a "draft" banner so nobody mistakes it for approved text.</summary>
        public static readonly bool IsPlaceholder = true;

        public const string Title = "STUDY INFO";

        /// <summary>The line under the callsign on the title screen.</summary>
        public const string TitleLine =
            "Play in one sitting: reloading the page starts over.\n" +
            "Part of a research study: details in Esc → Study Info once you start.";

        public const string DraftBanner =
            "<color=#F2B84B><b>DRAFT</b> · placeholder wording, not yet approved by the IRB</color>";

        public const string Body =
            "CyVerse is part of a San José State University research study on teaching " +
            "cybersecurity with games. Taking part is voluntary, and you can stop playing " +
            "at any time without penalty.\n\n" +
            "<color=#8FB8CC>WHAT IS RECORDED</color>\n" +
            "The game keeps a log of your progress (steps, answers, times and scores) in " +
            "this browser only. Nothing is sent over the internet. Study staff may ask you " +
            "to save it with Settings → Export Data. The log does not include your callsign.\n\n" +
            "<color=#8FB8CC>QUESTIONS</color>\n" +
            "Research team contact: [to be added]\n\n" +
            "<color=#8FB8CC>HEALTH AND SAFETY</color>\n" +
            "Some screens have blinking lights and moving effects. Settings → Reduce Motion " +
            "turns them off. Take a break if you feel unwell.";

        /// <summary>What the card shows: the body, with the draft banner on top
        /// while the wording is still a placeholder.</summary>
        public static string CardText =>
            IsPlaceholder ? DraftBanner + "\n\n" + Body : Body;
    }
}
