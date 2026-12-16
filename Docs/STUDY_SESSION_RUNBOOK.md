# CyVerse study session runbook

For study staff running a CyVerse session. It covers setting up the
computers, resetting the game between participants and collecting the
playtest data. It doesn't replace the IRB protocol: consent, participant
IDs and data handling follow the approved protocol.

Game: <https://crashpr0.github.io/Cyverse/play/>

## Before the session

1. **Computer.** A desktop or laptop with a keyboard and mouse. A current
   Chrome, Edge or Firefox with WebGL 2. The page explains the problem if
   WebGL 2 is missing, and it asks before loading on a touch-only device.
   Turn the sound on and have headphones ready. The game has narration and
   soft music.
2. **Load the game once** on every computer before participants arrive. The
   first load downloads about 28 MB. Later loads come from the browser cache.
3. **Click Fullscreen** at the bottom right of the page. A quick Esc opens
   the game's Settings. In Chrome and Edge, holding Esc leaves fullscreen.
4. **Settings worth knowing** (Esc): Guidance (how much help finding the
   next objective), Reduce Motion, Caption Size, Music, Narration and
   Graphics. Settings stay on that computer and survive Start Over.
5. **Study Info** (Esc → Study Info) shows the study notice. Until the
   IRB-approved text is in, the card says **DRAFT**.

## During the session

- The game opens on the title screen. The participant types any callsign
  (a nickname, not their name) and presses Enter. The callsign is not saved
  in the data export.
- The Hub leads to Levels 1–4 in order. Orientation is optional. A level's
  Hard copy unlocks in the Hub's west wing once that level is finished.
- Press **H** at any time for the controls card and **G** for the glossary.
- If a participant gets stuck, Guidance → Full turns on the marker, the
  floor trail and the guide drone. The Level 3 walkthrough is in
  `Docs/Level3-Forensics-Guide.md`.
- Finishing Levels 1–4 offers a certificate on the Level 4 results card.
  It can be saved as a PNG. It is a training certificate, not an
  official credential.

## Between participants

1. **Export the data first** (see below).
2. Then use **Esc → Start Over**, or reload the page. Either one erases
   progress, scores and the callsign. Settings are kept, and so is the
   playtest log.
3. On a shared lab computer, once the data is exported and checked, use
   **Esc → Erase All Data** (press it twice). It also deletes the playtest
   log and the score rankings ("#2 of 7 runs on this computer") from the
   browser, so the next participant starts with an empty log. Settings are
   kept.

## Collecting the data

Use **Esc → Export Data**. ← / → picks CSV or JSON, and Enter saves. The
browser downloads `cyverse-playtest-YYYYMMDD-HHMMSS.csv` (or `.json`).
Nothing is uploaded anywhere.

- **Rename the file** to the participant ID right away, for example
  `P014-cyverse.csv`. The file has no names and no callsign.
- **The log holds every session on that browser**, not only the last
  participant's. Each page load gets a new `sessionId`, and each Start Over
  adds one to `playthrough`. Filter on those two columns to separate
  participants. Note the time of each export, because the `utc` column
  matches it.
- To start a computer with an empty log, use **Esc → Erase All Data**
  (it keeps Settings), or clear the site data for `crashpr0.github.io` in
  the browser's settings (this also clears Settings).

### What the log contains

CSV columns: `sessionId, playthrough, utc, seconds, scene, eventName, detail`.
`seconds` counts from the page load.

| eventName | When | detail |
| --- | --- | --- |
| `session_start` | Page load | build |
| `scene_loaded` | Every level or Hub load | scene name |
| `objective` | The task line changes | objective text |
| `interaction` | E on an object | target and prompt |
| `score` | Points change | delta and total |
| `answer` | Each knowledge check or exam answer, Level 2 SOC verdict, Level 3 evidence tag, Level 4 attack-step choice | `kind`, `correct` (0/1), `secs` to answer (quizzes), `q` question, `chose` option text |
| `arcade_result` | A Level 4 arcade round ends | round, won, skipped, practice, tickets |
| `level_result` | Results card | score, quiz right/total, duration |
| `playthrough_reset` | Start Over | — |
| `data_erased` | Erase All Data (the first event of the emptied log) | — |
| `data_exported` | Export Data | format, event count |
| `runtime_error` | The game logged an error | message (please report these) |

## If something goes wrong

- **Stuck loading bar:** reload. If it stays stuck, check WebGL 2 in the
  browser (<https://get.webgl.org/webgl2/>).
- **Mouse won't turn the view:** click the game once to capture the mouse.
- **Something on screen won't close:** Tab closes the current screen. Esc
  only opens or closes Settings.
- **Lost progress after a reload:** this is by design. Every page load
  starts a fresh run. Export before reloading.
