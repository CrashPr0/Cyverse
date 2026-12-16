# CyVerse release checklist

Running list for the release pass. Each fix lands as its own small pull
request; the pull request ticks its line here.

How things were checked: the published build (`gh-pages`, built from
`a353e99`) was served locally and driven in headless Chromium; code and
scenes were read in the repository. Unity is not installed in the audit
environment, so Play Mode tests run in CI (`PR Checks` workflow).

Not checked yet, and needing a person with a real browser and speakers:
frame rate on real graphics hardware, how the audio actually sounds, pointer
lock and fullscreen behaviour, and a full hands-on playthrough of each level.

## Audit results

| Area | Result |
| --- | --- |
| Boot and first screen | Loads with no errors or failed requests. |
| Every level loads (0–4, Hub, password gate) | Yes, no exceptions in the browser console. |
| Level load time | 2.2–3.5 s from Hub door to level, software rendering. |
| Download size | 28.4 MB compressed (data 21.2, code 7.1). |
| Console | No errors or warnings; one expected warning when Level 3 is opened without Level 2 evidence. |
| Automated coverage | The Play Mode suite passes on `main` (run 92). |
| Text rendering | **Broken**: see blocker 1. |

## Release blockers

- [x] **1. Missing characters in the web build.** The built-in font ships as
      a 332-character subset with no em dash, arrows, bullet, ellipsis, curly
      double quotes or box/triangle shapes. Text drawn with it showed gaps:
      the Settings key hints for "Select" and "Change" were empty boxes, and
      "Onboarding — Level 0" on the title card read "Onboarding  Level 0".
      Fixed by shipping the game's own font (`Assets/Resources/Fonts`).
      Confirmed on the deployed build in headless Chromium: the em dash,
      arrows and bullets now draw.
- [x] **2. Play Mode tests did not run on pull requests**, only after merge
      to `main`. Fixed by the `PR Checks` workflow
      (`.github/workflows/pr-checks.yml`): every pull request that touches
      `Assets/`, `Packages/` or `ProjectSettings/` runs the Play Mode tests,
      then a WebGL build attached as the `webgl-build` artifact.
- [x] **3. Web page text was left over from an earlier version.** The loading
      screen said "Loading Level 0 — Onboarding" (the game opens on the
      access terminal) and the tab title was "CyVerse — Cyverse". The landing
      page listed Level 4 as "in development" and described an older Level 3.

## Owner decisions

- [x] **Access code gate: removed.** The game opens in the Hub. The
      access-code scene still ships and can be made the entry scene again
      in Build Settings to gate a private build.
- [x] **Progress reset: kept, plus Start Over.** Every page load starts a
      fresh run, which is what study sessions need between participants.
      Settings (Esc) → Start Over does the same without a reload: it erases
      progress, scores and the callsign, picks the next culprit profile,
      and returns to the title card. Settings are kept, and a
      `playthrough_reset` event is written to the playtest telemetry.
- [x] **Browser text-to-speech: off by default.** Recorded narration and
      captions still play; Settings → Voiceover turns the computer voice on.
      A browser that already saved the old setting keeps it until Restore
      Defaults is used.
- [x] **`CyverseVer1.0.zip` removed.** It was a 7.5 MB WebGL build from July
      in the repository root. It is still in git history.
- [x] **Company name: San Jose State University.** Product name is now
      "CyVerse".

## Polish

- [x] Progress ring and "STEP n OF m" disagreed in Level 3 (0/14 beside
      "STEP 1 OF 6") and Level 4 (0/4 beside "STEP 1 OF 5"). The ring now
      counts the same steps as the banner. Level 1's seven-line list beside
      six steps is unchanged: the MFA Specialist talk is a line but not a
      step.
- [x] Task list style differed by level: Level 2 numbered its lines, the
      others did not. Level 2 now matches.
- [x] Level 0's title card called it "Cybersecurity Onboarding — Level 0"
      while the Hub door calls it Orientation. The card now says Orientation.
      It no longer asks for the callsign again (see visual pass item 10).
- [x] Briefings: "E for the next slide" shows from the spawn point, but E
      only works once the player has walked up to the screen. The first
      objective in Levels 1, 2 and 4 now says "Walk up to the screen and
      press E to watch the ... briefing". Note for study analysis: this
      changes the objective text recorded in playtest telemetry.
- [x] Leftover "in development" wording in defaults (`ResultsScreen.Show`,
      legacy `Level1Manager`).
- [x] The legacy `Level1` scene no longer ships in the build.
- [x] Playtest telemetry printed a line to the browser console for every
      event in release builds. Now only the editor and development builds
      print them (`PlaytestMetrics.EchoToConsole`); the events are still
      stored in the browser.
- [x] `README.md` rewritten for the current game; stale lines in
      `TESTING.md` and `SETUP.md` corrected.
- [x] `SETUP.md` reviewed against the current game (2026-11-16). Fixed:
      Hub doors and unlocks, the fresh-run reset and Start Over, the
      visual-pass scenes (no longer shipped), scene order with Hub first,
      the Level 3 section (still described the removed KQL terminal; now
      the Evidence Lab, pointing at `Docs/Level3-Forensics-Guide.md`), a new
      Level 4 section, the Level 2 alert board, Level 1's MFA passcode,
      pars, controls and settings, results keys, the PR Checks workflow and
      the web font. Not rewritten: the Level 0 deep-dive and the shader and
      script-map sections, which still match the code.
- [ ] Audio: sound effects are already soft, low mallet tones with a
      low-pass and reverb, and the room tone is low brown noise. Needs a
      listen on real speakers before sign-off.

- [x] **Level 1 MFA phone seen running** (`DiegeticPhone`, never looked at
      before). Rendered in Unity on 2026-11-16 with the new
      `DiegeticPhonePlayModeTests` (`CYVERSE_PHONE_CAPTURE=1` writes the
      views): it stands upright on its dock left of the passcode terminal,
      faces the player, and the code is legible from the terminal, from the
      phone and close up. The always-on half of the test now guards its
      orientation, size and screen. Notes, not changed: the phone is about
      20 x 40 cm (large for a phone, chosen for legibility), and from the
      terminal the dock's "MY PHONE" plate is partly hidden by the dock edge.
- [x] **`HANDOFF_OPUS.md` brought up to date.** Its co-mingled refactor
      warning and the held Level 3 `QueryTerminal` up-arrow patch were
      stale: the refactor was committed on 2026-09-28 and the terminal was
      removed in PR #11. Placeholder-art notes kept and corrected.

- [x] **CI actions moved off Node 20** (GitHub is retiring it):
      `actions/checkout` v5, `actions/cache` v5, `actions/upload-artifact`
      v6, `game-ci/unity-builder` v5 (v5 only dropped the cloud-runner
      inputs, which these workflows don't use). `game-ci/unity-test-runner@v4`
      and `peaceiris/actions-gh-pages@v4` already run on Node 24. Left on
      Node 20: `game-ci/unity-request-activation-file@v2` in the single-use
      activation workflow (no newer release). **Not yet run**: the first pull
      request that touches `Assets/` proves the PR Checks half; the deploy
      half runs on the next merge.

- [x] **UI remaster ("Signal").** One theme (`UiTheme`, `UiKit`) for the
      title, HUD, knowledge check, settings, level recap, glossary, controls
      card, dialogs, task list, certificate and study terminals: square
      panels, Space Grotesk / Inter / JetBrains Mono, nothing under 18
      canvas units, 72-unit safe margin. Gameplay is unchanged.
      `UiSweepReadabilityTests` guards the last group of panels.

## Visual pass (2026-11-16)

Sources: the deployed web build (`0111162`) in headless Chromium, entering
Hub, Orientation and Levels 2–4 from their doors; and Unity runtime
captures of every scene and station (`VisualQaRuntimeCaptureTests`).
Mouse look does not register in headless Chromium, so the web pass saw
each level from its spawn and the briefing screen; station close-ups come
from the Unity captures. Level 1 was not entered in the browser (its door
name contains "/", so it cannot be reached by script).

- [x] **1. The game is taller than the window on common laptops.** The
      page sizes the canvas by width only (1280 x 720 under a header), so
      at a 1366 x 768 screen 144 px (20%) of the game is below the fold, and
      71 px at 1536 x 864. Captions, the E prompt and the Settings footer
      sit at the bottom. Fix is page-only: cap the canvas by viewport
      height. **Fixed**: the canvas now fits the window height too (checked
      at 1366 x 657, 1536 x 730, 1280 x 600 and 800 x 500: nothing hidden).
- [x] **2. Briefing slide footer is unreadable** ("SLIDE 1 OF N · E for
      the next slide"): pale grey over the bright floor, and it is the
      instruction to progress (Levels 1, 2 and 4). **Fixed**: dark plate
      behind it, white text, gold E.
- [x] **3. Patrol drones fly through the briefing reading spot** in
      Levels 2 and 4 and cover the slide text while the player reads.
      It was the guide drone: standing at the board, the objective marker
      sits above the view, so after 30 s the drone flew in to point the
      way. **Fixed**: it stays away within 4.5 m of the objective.
- [x] **4. Hub and Orientation are very dark**, and from the Hub spawn the
      door banner captions and mission board rows are too small to read;
      the mission board is cut off at the left of the spawn view.
      **Fixed**: ambient raised to the other levels' level
      (`LightingDirector.RaiseAmbient`), banner words 50% bigger. The
      mission board was not moved (baked Hub scene).
- [x] **5. Level 1 MFA wording disagrees with itself.** The phone says
      "MY PASSCODE · SECRET PASSCODE, MEMORIZE IT", the wall board says
      "DAILY OTP · CHECK YOUR PHONE · code rotates every 24h", and the
      terminal says "CODE FROM YOUR PHONE". The factor is "something you
      know", but the signs describe a one-time code (something you have).
      **Fixed** (owner let us decide): wall board "YOUR PASSCODE · ONLY YOU
      KNOW IT · new here? your starter passcode is on your phone",
      terminal "ENTER YOUR PASSCODE", card "TYPE YOUR SECRET PASSCODE",
      phone status "STARTER PASSCODE".
- [ ] **6. Hanging signs collide with door headers.** Level 2:
      CERTIFICATION over the FORENSICS LAB door header (two frames
      overlap). Level 3: "03 FORENSIC REPORT" covers "RETURN TO HUB";
      RECEPTION hangs in front of the Evidence Locker; the station heading
      underlines cut through the letters. **Not changed**: these line up
      only from some spots (the signs are metres in front of the doors).
      Lowering CERTIFICATION breaks its wall-light clearance test, and
      Level 3's layout stays as is by owner decision.
- [x] **7. Level 1 station labels.** Data Triage crate labels pass through
      the podium and box lids, and the DATA TRIAGE table plate is
      unreadable; the vault's KNOW / HAVE / ARE captions and
      "LOCKED · 0 OF 3" are tiny. **Fixed**: vault captions about 40%
      bigger and brighter. Crate labels unchanged (the shared carry label
      also sits on the Level 2 card rack).
- [x] **8. Level 2 small text.** The IR playbook step list and card
      captions are too small, and the Unity capture shows gaps in
      "CONTAINMENT" and "ERADICATION" and em dashes drawn as "– –" on the
      workstation monitors. The web build draws em dashes correctly on the
      briefing board, so this may be editor-only; check at a workstation in
      a browser. **Fixed**: step list and rack caption bigger.
- [x] **9. HUD task list** (top left) is small, and unticked lines are grey
      on teal, low contrast at 1280 px wide. **Fixed**: brighter unticked
      lines on a darker backing.
- [x] **10. Orientation asked for the callsign again**, so a player who
      started walking typed "WWWEEE" into it. **Fixed**: Orientation skips
      its title card when the Hub title already took a callsign this
      playthrough (`Level0CallsignPlayModeTests`).
- [x] **11. MFA phone** "MY PHONE" plate looked cut off from the terminal:
      the text was wider than the dock's flat front and its ends hung over
      the bright floor. **Fixed**: smaller text on a dark plate that fits
      the front (`DiegeticPhonePlayModeTests.Nameplate_FitsTheDockFront_OnADarkPlate`).
- [x] **12. PasswordLock** renders from inside a black slab in the Unity
      capture. Doesn't ship as the entry scene; matters only if the gate
      returns. **Not changed** (2026-12-16): no player path loads it.

Not checked: whether ← / → in the Level 3 Evidence Explorer type a stray
character into its search box in the browser (the old `QueryTerminal`
bug); audio; frame rate on real hardware.

## Added for release

- [x] **Credits** in Settings (Esc) → Credits. PLACEHOLDER text with the
      developer's name; the full team list goes in
      `AccessibilitySettings.CreditsText`.
- [ ] **Study Info** in Settings (Esc) → Study Info, and a title-screen
      line pointing to it: voluntary participation, what the game records
      (local only, Export Data, no callsign), a contact line and a
      flashing-lights / Reduce Motion note. **DRAFT wording**: the card shows
      a "DRAFT" banner until the IRB-approved text and the research team
      contact go into `Core/StudyNotice.cs` and `IsPlaceholder` is set to
      false. Covered by `StudyInfoPlayModeTests`.
- [x] **Certificate can be saved** as a PNG from the browser ([S] or the
      Save Image button). Its "prototype" labels now read "training"; it
      still says it is not an official credential.
- [x] **Game page notice**: no WebGL 2 gets an explanation instead of a
      stuck loading bar; a touch-only device is told the game needs a
      keyboard and mouse and asked before the download starts. Tested
      locally on desktop, an emulated phone and with WebGL 2 disabled.

- [x] **Export Data** in Settings (Esc): saves the playtest log kept in
      this browser as CSV or JSON for the study. Nothing is uploaded. Events
      now carry a `playthrough` number (Start Over starts the next one) and
      a UTC time. Covered by `PlaytestExportPlayModeTests`.

- [x] **Look input is clamped per frame** (30 degrees), so a pointer-lock
      jump or a long frame can no longer snap the view to the ceiling.

**Seen running** on the deployed build (headless Chromium): the game
starts in the Hub, Credits opens, Start Over resets the run, no console
errors. **Not seen running**: the certificate save and the ring change.

## Done

- PR #53 (squash `0111162`) merged the release pass above and is deployed.

## Next pass (2026-12-08)

Plan for the rest of the production pass. Each item lands in a small pull
request with tests, merged once CI is green and it has been checked.

- [x] Study Info card (draft wording), arrow keys in text boxes, landing
      page text, favicon: PR #76.
- [x] Check PR #76 on the deployed build: title line, Study Info card,
      favicon. Seen in headless Chromium on `09fe1ae`: the two-line note
      fits, Study Info opens with the DRAFT banner, Enter goes back and
      Credits still opens.
- [x] Network diagram bake left a released render texture active
      (console warning in the web build). Fixed, with a test.
- [x] Phish Frenzy photosensitivity check: hit flashes are single fades and
      the cabinet shake already stops under Reduce Motion. Under Reduce
      Motion, also stop the formation's decorative bob.
- [x] Console sweep on the deployed build (`09fe1ae`): Hub, Orientation and
      Levels 2–4 (Level 1's door can't be reached by script). No errors.
      Warnings: the browser's autoplay notice before the first click, a
      SwiftShader "GPU stall due to ReadPixels" at boot, the expected Level 3
      "loaded without structured SOC evidence" when it is opened directly,
      and Level 4's render-texture warning (fixed above).
- [x] Docs: README and SETUP mention the Phish Frenzy shooter, Study Info and
      the Level 3 case roll-over (already in the Level 3 guide).

Needs Chris: the IRB-approved Study Info text and team contact
(`Core/StudyNotice.cs`), credits names, a listen on real speakers, and
hands-on tuning of Phish Frenzy (dive speed, alert rate, 90 s cap), Level 2
Hard par (7:00) and the Forensics case roll-over.

## Overnight pass (2026-12-09, about 8 hours)

Worked while Chris sleeps. Each item is a small pull request with tests,
merged once CI is green and checked. Nothing here changes level design;
anything that needs Chris goes into the morning questions.

- [x] 1. Text audit of player-facing strings: real brand or trademark
      names (house rule) and spelling mistakes. Fix what is found.
      Done in #78: six Security+ typos, two wording fixes; new
      ContentWordingTests guards brands and those typos. Open: "CompTIA
      Security+" naming in the Security+ terminal (Chris to decide).
- [x] 2. Glossary coverage: every acronym players read in briefings,
      lessons and questions has a Glossary (G) entry.
      Done in #79: 10 new entries (SOC, IP, C2, forensics terms, OCR);
      GlossaryCoverageTests.
- [x] 3. Make Level 1's Hub door reachable by script (its name has a "/"),
      then sweep Level 1's console on the deployed build like the others.
      Done in #80: doors renamed after their labels at load
      (HubDoor.ObjectName). Swept on the deployed build (7f453ae):
      Orientation and Level 1 both open by script; no console errors or
      warnings beyond the browser autoplay notice and SwiftShader stalls.
- [x] 4. Study session runbook (`Docs/STUDY_SESSION_RUNBOOK.md`): how staff
      run a session, reset between players and collect Export Data files.
      Done in #83.
- [x] 5. Playtest log coverage: check every level records start, each step,
      answers and completion, so the study data can be analysed. Add any
      missing events, with tests.
      Done in #81: new "answer" (quiz, attack step, evidence tag, SOC
      verdict) and "arcade_result" events; PlaytestAnswerLogTests.
- [x] 6. Download size audit: what makes up the 28 MB build and whether
      anything unused ships. Report; remove only what is clearly unused.
      Done in #82: WebGL-only size caps on the JustPlay prop textures.
      Textures 80.7 -> 16.9 MB, build report 28.7 -> 20.1 MB. Files the
      player downloads (data + wasm + framework) 28.6 -> 19.6 MB; the data
      file alone 21.3 -> 12.3 MB. Left: Unity splash logo (2.7 MB, Player
      Settings).
- [x] 7. Stale docs: mark or update docs under `Docs/` that describe
      removed features.
      Done in #83: Forensics rework plan and Level 4 spec marked historical.
- [ ] 8. Morning summary: what merged, what is open, questions for Chris.

## Wrap-up pass (2026-12-16)

Open work that needs no input from Chris. Same rules: small pull requests
with tests, merged once PR Checks are green and the change has been checked.
The Codex pull requests (#96–#104) are left alone.

- [x] Erase All Data in Settings (Esc), for shared lab computers: deletes
      the playtest log and the score rankings as well as progress, keeps
      Settings. The runbook says when to use it. Done in #106
      (`EraseAllDataPlayModeTests`).
- [x] Level 4 props that are still plain: hoop shot bases, the ticket
      dispenser and the lounge sofas. Done in #107: a modelled sofa in the
      console lounge, hoop shooter cabinet fronts (coin door, ticket mouth,
      PLAY button), a red ticket dispenser with a TICKETS plate
      (`Level4LoungePropsTests`; checked in Unity renders).
- [x] Visual pass item 12 (PasswordLock seen from inside a black slab):
      not changed. No player path loads the scene (only the debug playback
      does), so it stays as is unless the access gate returns.

Still needs Chris: the IRB-approved Study Info text and team contact,
credits names, a listen on real speakers, hands-on tuning (Phish Frenzy,
Level 2 Hard par, Forensics case roll-over), and Tonia's open questions
(vault "Protected Data" label, CMMC wording, the Concepts spreadsheet).
