# Survey items 15–24: proposals and checks

This covers survey review items 15 to 24 from the beta and alpha surveys. The items that were a reasonable size were built in the same pull request: a score ranking (17), real-world attack examples (19), harder exams (20) and the photosensitivity fixes (21). Background music (16) was built too, but it is in a separate pull request (branch `claude/background-music`) so it can be listened to before it ships. This document covers the rest:

* proposals for the big or unclear items (15, 18, 23 and 24)
* the photosensitivity check (21)
* the key-guide check (22)

None of the proposals below has been built. Each ends with a recommendation and what it would take.

---

## 15. Art direction

**Where it stands.** Almost every prop and room is built in C# when the level loads (BlockKit, CharacterMesh, the `*Props` files and the polish passes). That gives a consistent blocky, low-poly look with one accent colour per level (I/AM blue, SOC red, Forensics green, Game Room orange). The palette materials in `Assets/Resources/Palette` are shared and kept by Kyle. Earlier art passes left a few things plain: the Level 4 hoop-shot bases, the dark ticket dispenser and the lounge sofas. Characters are simple block figures.

**What testers likely meant.** "Art direction" in a survey usually means the game feels unfinished or inconsistent rather than "make it realistic". The rooms are large and plain, the lighting is flat in places, and the characters don't match the detail of the machines.

**Options**

| Option | What it is | Effort | Risk |
| --- | --- | --- | --- |
| A. Polish the current style | Write a one-page style guide (shape language, the 4 accent colours, materials, lighting per room). Then do one pass per level against it: lighting, wall detail, signage, plain props. | 1–2 weeks | Low. It stays procedural, so tests and layouts hold. |
| B. Hero assets in Blender | Model a few things players look at most, such as the guide characters, the MFA specialist, the Level 4 sofas and the investigation desk, as real meshes in the same style. Load them in place of the block versions. | 2–4 weeks | Medium. Needs import settings, WebGL size budgets and a check that tests still find the objects. |
| C. Asset-store kit | Buy a stylised office kit and reskin the rooms. | 2–3 weeks | High. It clashes with the procedural props, makes the WebGL download much bigger, and licences need checking. |

**Recommendation:** A now, then B for the characters only. A style guide gives Kyle and anyone else a reference to work to. The characters are where the gap shows most.

**Decisions needed from Chris:** which levels or objects testers singled out (the spreadsheet comments would tell), and whether Kyle owns the style guide.

---

## 18. Multiplayer

**What it would take.** A live multiplayer version of a WebGL game needs:

* a networking library (Unity Netcode for GameObjects, or similar) running over WebSockets, since browsers can't open raw UDP
* a relay or game server that someone hosts and pays for
* a way for players to find each other (room codes, a lobby)
* syncing every station, quiz and carried object between players
* moderation and an updated consent form, because students would be talking to each other

It also breaks the current study rule that nothing leaves the player's browser. The total is several months of work and an ongoing server cost.

**Cheaper ways to get the social benefit**

1. **Pair mode (no code).** Two students share one computer: one drives, one is the "analyst" with a printed checklist of questions to ask at each station. This works today and suits a classroom.
2. **Challenge codes (small).** At the end of a level the results card shows a short code that encodes the score, time and grade, signed so it can't easily be faked. Students compare codes, or an instructor collects them in a form. No server is needed.
3. **Shared-computer ranking (built).** Item 17 added a per-level ranking on the results card: "#2 of 7 runs on this computer". In a lab where students take turns at the same machines, that already ranks them against each other.

**Recommendation:** don't build live multiplayer for this study. Try pair mode in the next session, and build challenge codes if instructors want to compare results across computers.

---

## 23. What the "share a secret" intro comment likely means

Without the exact comment, these are the likely readings, most likely first:

1. **The old password lock at the start.** Until mid-November the game opened on a terminal asking for an access code "you received from the CyVerse team" (the closed-beta gate). An alpha tester would meet that before anything else, and a shared access code is a shared secret. The comment was probably "it asked me for a secret / code I didn't have". **That gate has since been removed**: the game opens in the Hub (PR #53). If the comment came from the alpha survey, it is probably already resolved.
2. **The MFA passcode in Level 1.** The phone shows "SECRET PASSCODE · MEMORIZE IT" and the vault asks for it. A player could read "type your secret" as being asked to share a real personal secret. That would be confusing in a game that also teaches "never share a code" in Level 4. If this is it, the fix is wording: say "the practice passcode shown on your phone", and add one line explaining it is made up for the game.
3. **The callsign prompt on the title screen.** Players are asked for a name. Someone may have worried they had to give personal information. A one-line note under the field ("any nickname, it stays on this computer") would settle it.

**Recommendation:** check which survey (alpha or beta) the comment came from. If it was the alpha survey, it is reading 1, already fixed. If it was the beta survey, make the two small wording changes for readings 2 and 3, about an hour of work. Send me the exact comment and I'll make the right change.

---

## 24. A Google Form version of the survey

This is not a game change. The goal is a form students fill in right after playing, with answers landing in one Google Sheet for analysis.

**Proposed structure**

1. **Consent and ID page.** Short consent text (the IRB-approved wording), plus a participant ID handed out by study staff. The **Settings → Export Data** file deliberately holds no callsign or name, only a random session ID. To join form answers with gameplay data, have students rename the exported file to their participant ID before uploading or emailing it. Don't ask for names or emails unless the IRB protocol needs them.
2. **About you.** Year, major, prior security coursework and gaming experience, each as multiple choice.
3. **One section per level** (Orientation, I/AM, Cyber Defense, Digital Forensics, Cyber Attack). The same Likert grid in each: clarity, difficulty, enjoyment and "I learned something", rated 1–5. Add one optional "What confused you?" paragraph question. Use branching so a student who skipped a level skips its section.
4. **Overall.** The current survey's overall questions as Likert items, the System Usability Scale if the protocol allows it, and two open questions: "What would you change?" and "What should stay?".
5. **Upload (optional).** A file-upload question for the Export Data file. That needs signed-in Google accounts, so the alternative is a note telling the student to email it.

**Settings:** collect answers in a linked Sheet, limit to one response only if students sign in, turn off "edit after submit", and show a progress bar.

**How to build it fast.** Put the survey questions in a sheet with columns `section | question | type (scale/choice/text) | options`. A short Google Apps Script (Extensions → Apps Script in that sheet) can then create the whole form in one run, with sections and grids:

```javascript
function buildSurveyForm() {
  const rows = SpreadsheetApp.getActive().getSheetByName('Questions').getDataRange().getValues().slice(1);
  const form = FormApp.create('CyVerse Playtest Survey');
  form.setProgressBar(true).setCollectEmail(false);
  let section = null;
  rows.forEach(([sec, question, type, options]) => {
    if (sec && sec !== section) { form.addPageBreakItem().setTitle(sec); section = sec; }
    if (type === 'scale') form.addScaleItem().setTitle(question).setBounds(1, 5).setLabels('Strongly disagree', 'Strongly agree');
    else if (type === 'choice') form.addMultipleChoiceItem().setTitle(question).setChoiceValues(String(options).split(';'));
    else form.addParagraphTextItem().setTitle(question);
  });
  form.setDestination(FormApp.DestinationType.SPREADSHEET, SpreadsheetApp.getActive().getId());
  Logger.log(form.getEditUrl());
}
```

**What I need:** the two survey spreadsheets ("CyVerse Beta Prototype Post Survey Questions 41-55.xlsx" and "Alpha2_Prototype_Results_TS.xlsx"). They aren't in the repo or the project files. With them I can fill in the Questions sheet exactly, and either run the script with a Google connector or hand the sheet over ready to run.

---

## 21. Photosensitivity check (flashing and strobing)

Guidance for avoiding photosensitive seizures (WCAG 2.3.1) is no more than **3 flashes in any one second**, for anything large or bright enough to matter. I searched every timed brightness change in the game's scripts and shaders.

| Effect | Rate before | Verdict | Change |
| --- | --- | --- | --- |
| Server-rack activity LEDs (RackLights) | up to about 8 on/off blinks a second (off as short as 0.04 s) | **Over the limit** | Now at least 0.4 s on and 0.25 s off, so at most about 1.5 a second. They already held steady under Reduce Motion. |
| Hologram shimmer (Hologram shader; MFA specialist, gate panels) | about 6.4 pulses a second at ±8% brightness | Over the rate, low contrast | Slowed to about 1.9 a second at ±5%. |
| Scan lights (MFA factors, face scanner, Level 1 gate) | about 1.4 pulses a second | OK | none |
| Blinking cursors and "press" prompts | about 1 a second | OK, small | none |
| Guide drone pulse, beacon bob, locker glow | 0.3–1.1 a second, gentle | OK | none |
| CRT grain on the password terminal | per-pixel noise at 24 steps a second | OK: fine grain, overall brightness doesn't change. The terminal is no longer on the normal path. | none |
| Level-complete bursts, toasts, screen fades | single events | OK | none |

The game also has **Settings → Accessibility → Reduce Motion**, which stops bobbing, spinning, scanning and flashing effects, and **Invert Colors**. The only open recommendation is a one-line photosensitivity notice on the title screen, which many games carry. That is Chris's call, since it adds text to the first screen.

---

## 22. Key guide

This was already done. Pressing **H** or **F1** opens the controls card at any time, and **Settings → Help** opens it too. A quiet "H Help" reminder sits in the bottom-left corner of the HUD. The card lists WASD, Shift, Mouse, E, Space, G, R, Tab, Esc and H. This pull request changes the Tab row to "Close a screen or skip", because Tab now also skips briefings, conversations and the Hub tutorial.
