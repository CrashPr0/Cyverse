# UI Remaster "Signal": design spec

Mockups: https://claude.ai/artifact/9FBjakpeS4kGrmtVcMshnz (private to the
owner): boards 0 Design system, 1 Title, 2 HUD + dialogue, 3 Settings,
4 Knowledge check, 5 Level recap.

## Goal

Restyle the screen-space UI so it reads clearly and looks like one system.
Gameplay, level flow, scoring, saving and the public methods other systems call
on UI classes stay exactly as they are.

## Problems it fixes (seen in the live build, 2026-12-02)

- Text down to about 10 px at a normal window size (title card, HUD kicker,
  Settings rows and section labels).
- About 400 hand-picked `new Color(...)` literals in `UI/` and `Settings/`
  with no shared theme, so cyan, gold, orange and purple compete.
- Panels use a 2.5 px accent `Outline` plus a 5 px accent bar on every card,
  which is loud and inconsistent.

## Measurements

The mockups are drawn at 1280×720. **Canvas units = mockup px × 1.5** on
the game's `CanvasScaler` (1920×1080 reference, match 0.5).

## Colour tokens

| Token | Hex | Use |
| --- | --- | --- |
| Ground | `#070B14` | full-screen backgrounds, dimmer behind modals (72% opaque) |
| Surface | `#0E1626` | panels; 92% opaque over the 3D scene, 100% for modals |
| Raised | `#152036` | focused rows, secondary buttons, keycaps, chips |
| Hairline | `#24324D` | 1 px panel borders, dividers, empty progress |
| KeyBorder | `#3A4B6B` | keycap and secondary-button borders |
| Text | `#EEF2F8` | primary text |
| TextSecondary | `#A9B6CA` | helper text, labels |
| TextTertiary | `#8391A8` | counters, footnotes |
| Action | `#F5B841` | primary buttons, focus outline, "next task" kicker, filled progress |
| OnAction | `#1A1205` | text on Action |
| Info | `#59C3FF` | score, sliders, speaker name, explanations |
| Correct | `#45D48F` | right answer, done; always with an icon or the word "Correct" |
| Wrong | `#FF8A7A` | wrong answer; always with an icon or a word |
| Level 1 / 2 / 3 / 4 tag | `#9CC5FF` / `#FFB4A1` / `#8BE8B9` / `#FFC58F` | level labels only, never body text |

## Type (canvas units at 1080p)

| Role | Size | Font |
| --- | --- | --- |
| Display | 72 | Space Grotesk Bold |
| H1 | 48 | Space Grotesk Bold |
| H2 | 36 | Space Grotesk Bold |
| Body | 28 | Inter Regular (captions × the Caption Size setting) |
| BodyStrong | 28 | Inter SemiBold |
| Small | 22 | Inter Regular |
| Label | 18 | Inter SemiBold, upper case, letter-spaced where the component allows it |
| Mono | 22 | JetBrains Mono SemiBold (keys, callsign, scores, codes) |

Nothing on a screen-space canvas renders below 18.

## Shape and layout

- **Square corners on every box** (panels, buttons, fields, cards, chips,
  progress bars, toasts). Keycaps only: 3 px look, a 2 px darker bottom edge.
  The diegetic phone (`PhoneScreenUi`) is a physical object and keeps its
  rounded case.
- Panel border: 1 px Hairline. No accent bars, no 2.5 px outlines.
- Focus: 2 px Action outline (modal focus rows, the callsign field).
- Spacing on an 8 px grid (12 px canvas units = 8 mockup px).
- HUD safe margin: 72 units from every edge. Anchors: objective top-left,
  level and score top-right, toast top-centre, interact prompt under the
  crosshair, dialogue bottom-centre (1290 wide), help hint bottom-left.

## Screens

1. **Title** (`MainMenu`): left column at x = 120: kicker, "CyVerse" Display
   with "Verse" in Action, one-line description, callsign field (Mono, Action
   border) with a Start button and an Enter keycap, the four level cards,
   key hints along the bottom.
2. **HUD** (`HudUI`): objective card (kicker "NEXT TASK", "Step n of m", H2
   text, segmented progress); score chip; interact prompt (Action keycap +
   action + target name); toast (square, check icon for success); dialogue
   panel with Replay / Continue keycap hints.
3. **Settings** (`AccessibilitySettings`): one centred modal, title bar with
   "Game paused" and a Resume button; the focused row is Raised with a 2 px
   Action outline and shows its help text; footer key hints. (Moving sections
   into a left-hand tab list is deferred.)
4. **Knowledge check** (`QuizSystem`): kicker + "Question n of m" + segments,
   question H1, three answer rows with number keycaps; after answering, the
   right row turns Correct with "Correct answer", the picked wrong row turns
   Wrong with "Your answer", and an Info explanation box appears.
5. **Level recap** (`ResultsScreen` + `LevelRecap`): "Level n complete"
   kicker, level name H1, unlock line, three stat tiles (Score, Accuracy,
   Time), "What you practiced" list, Replay (secondary, R) and Back to the Hub
   (primary, Enter).

## Out of scope

Gameplay scripts, scene files, 3D signs and world-space text, the Level 4
arcade mini-game art, the speaker name on dialogue (`ShowCaption` has no
speaker today), and a Settings tab layout.
