using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Cyverse.Audio;
using Cyverse.Core;
using Cyverse.Player;
using Cyverse.UI;

namespace Cyverse.Settings
{
    /// <summary>
    /// The settings / pause menu (Esc or Tab). Rows are grouped into Audio,
    /// Display, Controls and Accessibility, each drawn as a real control: a
    /// segmented bar for levels, an on/off switch, or a ‹ choice ›. A help line
    /// explains the selected row. It works from the keyboard (Up/Down select,
    /// Left/Right change, Enter toggles) or the mouse (hover to select, click
    /// to change, click along a bar to set it) without a UI event system.
    /// Opening it pauses the game; every change applies at once and persists
    /// via PlayerPrefs.
    /// </summary>
    public class AccessibilitySettings : MonoBehaviour
    {
        public static AccessibilitySettings Instance { get; private set; }

        // Read by shaders/HUD/rotators without needing an instance reference.
        public static bool ReduceMotion;

        /// <summary>The arrow keys move the player as well as WASD. While they
        /// do, the briefing screen scrubs with [ and ] instead.</summary>
        public static bool ArrowKeysMove = true;

        /// <summary>How much help finding the next objective the player gets.
        /// Full: marker, floor trail and guide drone. Light: just the marker.
        /// Off: none of them (the objective line and task list stay). Hard
        /// runs always play as Off. Read by the beacon, trail and drone.</summary>
        public enum GuidanceLevel { Full, Light, Off }

        public static GuidanceLevel Guidance = GuidanceLevel.Full;

        /// <summary>Narration on: recorded voice-over plays and, when Voiceover
        /// is set, the browser reads unvoiced lines. Off: captions only.</summary>
        public bool NarrationOn { get; private set; } = true;

        public float MasterVolume { get; private set; } = 1f;
        public float VoiceVolume { get; private set; } = 1f;
        public float SfxVolume { get; private set; } = 1f;

        /// <summary>Background music (BackgroundMusic): its own volume and an
        /// on/off switch, so players can keep effects and voice but drop the
        /// music, or the reverse.</summary>
        public const float DefaultMusicVolume = 0.6f;
        public float MusicVolume { get; private set; } = DefaultMusicVolume;
        public bool MusicOn { get; private set; } = true;
        public float CaptionScale { get; private set; } = 1f;
        public float MouseSensitivity { get; private set; } = 1f;
        public float FieldOfView { get; private set; } = 60f;

        /// <summary>Browser text-to-speech for unvoiced dialogue (WebGL builds).
        /// Off unless the player turns it on: it is the computer's synthetic
        /// voice, and recorded narration and captions cover the same text.</summary>
        public bool TtsEnabled { get; private set; } = false;
        /// <summary>Speed multiplier for browser text-to-speech (1 = normal).</summary>
        public float VoiceRate { get; private set; } = 1f;

        // ---- Rows -------------------------------------------------------------

        private enum Kind { Level, Switch, Choice, Action }

        private sealed class Row
        {
            public string Section, Label, Help;
            public Kind Kind;
            public Func<string> Value;
            public Func<float> Fraction;      // Level: 0..1 along the bar
            public Func<bool> On;             // Switch
            public Action<int> Step;          // Left/Right or a click
            public Action<float> SetFraction; // Level: a click along the bar
            public Action Activate;           // Choice: Enter or a click off the arrows (instead of Step)

            public RectTransform Rect, Bar, LeftArrow, RightArrow, Fill, Thumb;
            public Image Back;
            public Text LabelText, ValueText, HelpText;
            public GameObject[] Edges;        // the focus border
            public float Expanded;            // height of the row while focused (label + help)
        }

        private readonly List<Row> rows = new List<Row>();
        private int selected;
        private bool resetArmed;
        private bool startOverArmed;
        private bool eraseArmed;
        private PlaytestExport.Format exportFormat = PlaytestExport.Format.Csv;
        private string exportStatus = "";
        private GameObject creditsCard;
        private Text infoTitle, infoBody;
        private bool creditsOpen;

        /// <summary>True while the credits or study info card covers the
        /// settings card (public for tests).</summary>
        public bool InfoCardOpen => creditsOpen;

        /// <summary>The text on the open info card, or null (public for tests).</summary>
        public string InfoCardText => creditsOpen && infoBody != null ? infoBody.text : null;

        /// <summary>The credits shown from the settings menu. PLACEHOLDER:
        /// the full team list is still to come; edit this text to add it.</summary>
        public const string CreditsText =
            "<size=30><b>CyVerse</b></size>\n" +
            "A cybersecurity training game from San José State University\n\n" +
            "<color=#8FB8CC>DEVELOPMENT</color>\n" +
            "Christopher Anthony Velez\n\n" +
            "<color=#8FB8CC>WITH THANKS TO</color>\n" +
            "The CyVerse Project team at San José State University\n" +
            "Full team credits are being collected and will appear here.\n\n" +
            "<color=#8FB8CC>BUILT WITH</color>\n" +
            "Unity  ·  Liberation Sans, Inter, Space Grotesk and JetBrains Mono (SIL Open Font License)\n" +
            "Models by Brick Project Studio, Akduman, JustPlay and HQP Studios";
        private Vector3 lastMouse;

        private GameObject panel;
        private RectTransform card;
        private Camera cam;
        private ModalSession.Lease modal;

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(this); return; }
            Instance = this;
            Load();
            DefineRows();
        }

        void Start()
        {
            BuildMenu();
            Apply();
            SetMenuOpen(false);
        }

        private void DefineRows()
        {
            Volume("Audio", "Master Volume", "Overall loudness of the game.",
                () => MasterVolume, f => MasterVolume = f, Percent);
            Volume("Audio", "Voice Volume", "Narration and character voices.",
                () => VoiceVolume, f => VoiceVolume = f, Percent);
            Volume("Audio", "Sound Effects", "Footsteps, interface clicks and machine sounds.",
                () => SfxVolume, f => SfxVolume = f, Percent);
            Add(new Row
            {
                Section = "Audio", Label = "Music", Kind = Kind.Level,
                Help = "Soft background music. ← → sets its volume; Enter (or a click on the name) turns it on or off.",
                Value = () => MusicOn ? Percent(MusicVolume) : "Off",
                Fraction = () => MusicOn ? MusicVolume : 0f,
                Step = dir =>
                {
                    if (!MusicOn) { if (dir > 0) { MusicOn = true; if (MusicVolume <= 0f) MusicVolume = 0.1f; } return; }
                    MusicVolume = Mathf.Clamp01(Mathf.Round((MusicVolume + 0.1f * dir) * 10f) / 10f);
                    if (MusicVolume <= 0f) MusicOn = false;
                },
                SetFraction = f =>
                {
                    MusicVolume = Mathf.Clamp01(Mathf.Round(f * 10f) / 10f);
                    MusicOn = MusicVolume > 0f;
                },
                Activate = () => SetMusicOn(!MusicOn),
            });
            Switch("Audio", "Narration", () => "On plays recorded voice-over. Off shows captions only, with no spoken lines at all. " +
                    "Press R during a line to hear it again.",
                () => NarrationOn, () => { NarrationOn = !NarrationOn; if (!NarrationOn) Speech.Cancel(); });
            Add(new Row
            {
                Section = "Audio", Label = "Voiceover", Kind = Kind.Choice,
                Help = "Off by default. Turn on to have your browser's voice read dialogue that has no recorded voice, at the speed you pick. " +
                       "Recorded narration always plays at its own speed.",
                Value = () => TtsEnabled ? VoiceRateLabel(VoiceRate) : "Off",
                Step = CycleVoiceover,
            });

            Add(new Row
            {
                Section = "Display", Label = "Graphics", Kind = Kind.Choice,
                Help = "Auto starts on High and steps down by itself if the game runs slowly. " +
                       "High adds bloom and sharper reflections; Performance is lightest for older laptops.",
                Value = () => Level.LightingDirector.Chosen
                    ? Level.LightingDirector.Current.ToString()
                    : $"Auto ({Level.LightingDirector.Current})",
                Step = CycleGraphics,
            });
            Add(new Row
            {
                Section = "Display", Label = "Fullscreen", Kind = Kind.Choice,
                Help = "Fills your screen with the game. In some browsers a quick Esc press opens this menu and holding Esc leaves " +
                       "fullscreen; in others Esc leaves fullscreen.",
                Value = () => Screen.fullScreen ? "On" : "Off",
                Step = _ => Screen.fullScreen = !Screen.fullScreen,
            });
            Range("Display", "Field of View", "How wide you see. A wider view eases motion sickness for some players.",
                () => FieldOfView, v => FieldOfView = v, 50f, 100f, 5f, v => $"{Mathf.RoundToInt(v)}°");

            Range("Controls", "Look Sensitivity", "How fast the view turns when you move the mouse.",
                () => MouseSensitivity, v => MouseSensitivity = v, 0.2f, 3f, 0.1f, v => $"{v:0.0}x");
            Add(new Row
            {
                Section = "Controls", Label = "Guidance", Kind = Kind.Choice,
                Help = "Full shows the objective marker, a trail on the floor and a guide drone. " +
                       "Light keeps only the marker. Off hides all three; the objective line and task list stay.",
                Value = () => Guidance.ToString(),
                Step = dir => Guidance = (GuidanceLevel)(((int)Guidance + dir + 3) % 3),
            });
            Add(new Row
            {
                Section = "Controls", Label = "Move With", Kind = Kind.Choice,
                Help = "Whether the arrow keys move you as well as WASD.",
                Value = () => ArrowKeysMove ? "WASD + Arrows" : "WASD only",
                Step = _ => ArrowKeysMove = !ArrowKeysMove,
            });

            Range("Accessibility", "Caption Size", "Size of subtitles and dialogue text.",
                () => CaptionScale, v => CaptionScale = v, 0.6f, 2f, 0.1f, v => $"{v:0.0}x");
            Switch("Accessibility", "Reduce Motion", () => "Stops bobbing, spinning, scanning and flashing effects.",
                () => ReduceMotion, () => ReduceMotion = !ReduceMotion);
            Switch("Accessibility", "Invert Colors", () => "Swaps every color for its opposite, so dark rooms turn light. " +
                    "Some players with light sensitivity or low vision find it easier to read.",
                () => InvertColors.Enabled, () => InvertColors.Set(!InvertColors.Enabled));

            Add(new Row
            {
                Section = null, Label = "Help", Kind = Kind.Action,
                Help = "Closes this menu and shows the controls card (the H or F1 key shows it any time).",
                Value = () => "",
                Step = _ => { SetMenuOpen(false); ControlsOverlay.Summon(); },
            });
            Add(new Row
            {
                Section = null, Label = "Restore Defaults", Kind = Kind.Action,
                Help = "Puts every setting back to how the game started.",
                On = () => resetArmed,
                Value = () => resetArmed ? "Press again to confirm" : "",
                Step = _ => { if (resetArmed) RestoreDefaults(); resetArmed = !resetArmed; startOverArmed = false; eraseArmed = false; },
            });
            Add(new Row
            {
                Section = null, Label = "Start Over", Kind = Kind.Action,
                Help = "Erases all progress, scores and the callsign, and returns to the title screen for a new player. Settings are kept.",
                On = () => startOverArmed,
                Value = () => startOverArmed ? "Press again to confirm" : "",
                Step = _ =>
                {
                    if (startOverArmed) { startOverArmed = false; StartOver(); }
                    else { startOverArmed = true; resetArmed = false; eraseArmed = false; }
                },
            });
            Add(new Row
            {
                Section = null, Label = "Export Data", Kind = Kind.Choice,
                Help = "Saves your playtest data from this browser as a file. ← → pick CSV or JSON, Enter or click saves. Nothing is sent anywhere.",
                Value = () => exportStatus.Length > 0 ? exportStatus
                    : exportFormat == PlaytestExport.Format.Csv ? "Save as CSV" : "Save as JSON",
                Step = _ =>
                {
                    exportFormat = exportFormat == PlaytestExport.Format.Csv
                        ? PlaytestExport.Format.Json : PlaytestExport.Format.Csv;
                    exportStatus = "";
                },
                Activate = () => ExportData(),
            });
            Add(new Row
            {
                Section = null, Label = "Erase All Data", Kind = Kind.Action,
                Help = "For shared lab computers: deletes the playtest log, the score rankings and all progress " +
                       "from this browser, then returns to the title screen. Export Data first. Settings are kept.",
                On = () => eraseArmed,
                Value = () => eraseArmed ? "Press again to erase" : "",
                Step = _ =>
                {
                    if (eraseArmed) { eraseArmed = false; EraseAllData(); }
                    else { eraseArmed = true; resetArmed = false; startOverArmed = false; }
                },
            });
            Add(new Row
            {
                Section = null, Label = "Study Info", Kind = Kind.Action,
                Help = "About the research study: what the game records, and health and safety.",
                Value = () => "",
                Step = _ => ShowStudyInfo(),
            });
            Add(new Row
            {
                Section = null, Label = "Credits", Kind = Kind.Action,
                Help = "Who made CyVerse.",
                Value = () => "",
                Step = _ => ShowCredits(true),
            });
        }

        private void Add(Row row) => rows.Add(row);

        /// <summary>Settings → Audio → Music on or off (public for tests).</summary>
        public void SetMusicOn(bool on)
        {
            MusicOn = on;
            if (on && MusicVolume <= 0f) MusicVolume = DefaultMusicVolume;
            Save();
        }

        /// <summary>Settings → Export Data. Public so tests and study staff
        /// tooling can trigger the same save.</summary>
        public bool ExportData()
        {
            bool ok = PlaytestExport.Export(exportFormat);
            exportStatus = ok ? "Saved" : "Could not save";
            return ok;
        }

        private static readonly float[] VoiceRates = { 0.75f, 1f, 1.25f, 1.5f };

        private static string VoiceRateLabel(float r) => r + "x";

        // Off, then each speed; stepping past either end wraps around.
        private void CycleVoiceover(int dir)
        {
            int i = TtsEnabled ? Array.IndexOf(VoiceRates, VoiceRate) : -1;
            if (TtsEnabled && i < 0) i = 1;
            i = ((i + 1 + dir + VoiceRates.Length + 1) % (VoiceRates.Length + 1)) - 1;
            TtsEnabled = i >= 0;
            if (TtsEnabled) VoiceRate = VoiceRates[i];
            else Speech.Cancel();
        }

        private void Volume(string section, string label, string help, Func<float> get, Action<float> set,
            Func<float, string> format) =>
            Range(section, label, help, get, set, 0f, 1f, 0.1f, format);

        private void Range(string section, string label, string help, Func<float> get, Action<float> set,
            float min, float max, float step, Func<float, string> format)
        {
            float Snap(float v) => Mathf.Clamp(min + Mathf.Round((v - min) / step) * step, min, max);
            Add(new Row
            {
                Section = section, Label = label, Help = help, Kind = Kind.Level,
                Value = () => format(get()),
                Fraction = () => Mathf.InverseLerp(min, max, get()),
                Step = dir => set(Snap(get() + step * dir)),
                SetFraction = f => set(Snap(Mathf.Lerp(min, max, f))),
            });
        }

        private void Switch(string section, string label, Func<string> help, Func<bool> on, Action toggle)
        {
            var row = new Row { Section = section, Label = label, Kind = Kind.Switch, On = on, Step = _ => toggle() };
            row.Value = () => on() ? "ON" : "OFF";
            rows.Add(row);
            switchHelp[row] = help;
        }

        private readonly Dictionary<Row, Func<string>> switchHelp = new Dictionary<Row, Func<string>>();

        private string HelpFor(Row row) => switchHelp.TryGetValue(row, out var help) ? help() : row.Help;

        // ---- Input ------------------------------------------------------------

        void Update()
        {
            // Esc is the Settings key and Tab is the close key (GameInput).
            // Esc opens settings only when nothing owns the screen, or over a
            // screen that has no close key of its own (a quiz question, the
            // results card), which gets the screen back when settings closes.
            // Over any other screen Esc says how to close it instead.
            // Either key closes settings. The MenuTransitionFrame check stops
            // the key press that closed another screen from also acting here.
            bool transition = Time.frameCount == GameState.MenuTransitionFrame;
            if (!transition)
            {
                KeyRoute route = RouteKeys(GameInput.SettingsDown, GameInput.CancelDown,
                    GameState.MenuOpen, GameState.AnyMenuOpen && !GameState.MenuOpen,
                    ModalSession.SettingsOverlayAllowed,
                    UI.ResultsScreen.Instance != null && UI.ResultsScreen.Instance.CertificateOpen,
                    Time.unscaledTime - pausedByPointerAt < PointerPauseGuardSeconds);
                if (route == KeyRoute.OpenSettings) SetMenuOpen(true);
                else if (route == KeyRoute.CloseSettings) SetMenuOpen(false);
                else if (route == KeyRoute.ShowCloseHint && !GameState.TitleActive && UI.HudUI.Instance != null)
                    UI.HudUI.Instance.ShowToast(
                        $"Press {GameInput.CancelLabel} to close this screen. {GameInput.SettingsLabel} opens Settings.",
                        new Color(0.75f, 0.9f, 1f));
            }
            WatchPointerLock();

            if (!GameState.MenuOpen || panel == null) return;

            // The credits card replaces the settings card until dismissed.
            if (creditsOpen)
            {
                if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) ||
                    Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Backspace) ||
                    Input.GetMouseButtonDown(0))
                {
                    ShowCredits(false);
                    if (Sfx.Instance != null) Sfx.Instance.PlayClick();
                }
                lastMouse = Input.mousePosition;
                return;
            }

            if (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.W)) Select(selected - 1);
            else if (Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.S)) Select(selected + 1);
            else if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A)) Change(-1);
            else if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D)) Change(1);
            else if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) ||
                     Input.GetKeyDown(KeyCode.Space))
                Activate();

            HandleMouse();
        }

        // ---- Key routing ------------------------------------------------------

        public enum KeyRoute { None, OpenSettings, CloseSettings, ShowCloseHint }

        /// <summary>What the Settings key (Esc) and the close key (Tab) do this
        /// frame. Tab never opens settings; Esc never closes another screen.</summary>
        /// <param name="otherScreenOpen">A screen other than settings owns the view.</param>
        /// <param name="overlayAllowed">That screen lets settings open over it.</param>
        /// <param name="certificateOpen">The certificate is up (Tab or C close it).</param>
        /// <param name="justPausedByPointer">Settings opened from a lost mouse a moment ago,
        /// so the same Esc must not close it again.</param>
        public static KeyRoute RouteKeys(bool settingsKey, bool closeKey, bool settingsOpen,
            bool otherScreenOpen, bool overlayAllowed, bool certificateOpen, bool justPausedByPointer)
        {
            if (settingsOpen)
                return closeKey || (settingsKey && !justPausedByPointer) ? KeyRoute.CloseSettings : KeyRoute.None;
            if (!settingsKey) return KeyRoute.None;
            if (!certificateOpen && (!otherScreenOpen || overlayAllowed)) return KeyRoute.OpenSettings;
            return KeyRoute.ShowCloseHint;
        }

        // ---- Pointer lock -------------------------------------------------------

        // In a browser, the first Esc during play only lets go of the mouse:
        // the page never sees that key press. So losing the mouse in free
        // play counts as pressing Esc, and one press opens settings.
        private const float PointerPauseGuardSeconds = 0.35f;
        private float lockedSince = -1f;
        private float pausedByPointerAt = -10f;

        private void WatchPointerLock()
        {
            // Only a browser takes the mouse back on Esc without telling us.
            if (Application.platform != RuntimePlatform.WebGLPlayer) return;
            if (Cursor.lockState == CursorLockMode.Locked)
            {
                if (lockedSince < 0f) lockedSince = Time.unscaledTime;
                return;
            }
            // Held long enough to rule out a lock request the browser refused.
            bool wasPlaying = lockedSince >= 0f && Time.unscaledTime - lockedSince > 0.5f;
            lockedSince = -1f;
            if (!wasPlaying || !Application.isFocused) return;
            if (GameState.AnyMenuOpen || GameState.MenuOpen || !FirstPersonController.LockWanted) return;
            if (Time.frameCount == GameState.MenuTransitionFrame) return;
            SetMenuOpen(true);
            if (GameState.MenuOpen) pausedByPointerAt = Time.unscaledTime;
        }

        private void HandleMouse()
        {
            Vector3 mouse = Input.mousePosition;
            bool moved = (mouse - lastMouse).sqrMagnitude > 1f;
            lastMouse = mouse;
            bool click = Input.GetMouseButtonDown(0);
            if (!moved && !click) return;

            // Resume button: the same path as pressing Esc.
            if (click && resumeButton != null &&
                RectTransformUtility.RectangleContainsScreenPoint((RectTransform)resumeButton.transform, mouse, null))
            {
                SetMenuOpen(false);
                return;
            }

            for (int i = 0; i < rows.Count; i++)
            {
                Row row = rows[i];
                if (!row.Rect.gameObject.activeSelf) continue; // scrolled out of view
                if (!RectTransformUtility.RectangleContainsScreenPoint(row.Rect, mouse, null)) continue;
                if (i != selected)
                {
                    // Keep the hovered row's top edge under the cursor while
                    // the focus change expands/collapses the rows around it.
                    int item = items.FindIndex(it => it.Row == row);
                    if (item >= 0 && layoutTops != null && item < layoutTops.Length)
                    {
                        pinItem = item;
                        pinScreenTop = layoutTops[item] - scroll;
                    }
                    Select(i, sound: false);
                    pinItem = -1;
                }
                if (!click) return;

                if (row.Kind == Kind.Level &&
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(row.Bar, mouse, null, out Vector2 local) &&
                    row.Bar.rect.Contains(local))
                {
                    row.SetFraction(Mathf.Clamp01(Mathf.InverseLerp(row.Bar.rect.xMin, row.Bar.rect.xMax, local.x)));
                    Changed();
                }
                else if (row.LeftArrow != null &&
                         RectTransformUtility.RectangleContainsScreenPoint(row.LeftArrow, mouse, null))
                    Change(-1);
                else if (row.RightArrow != null && row.Activate != null &&
                         RectTransformUtility.RectangleContainsScreenPoint(row.RightArrow, mouse, null))
                    Change(1);
                else
                    Activate();
                return;
            }
        }

        public void SetMenuOpen(bool open)
        {
            if (open)
            {
                if (!ModalSession.TryOpen(this, ModalSession.Channel.Settings,
                    out modal, releaseCursor: true, pauseTime: true)) return;
            }
            else
            {
                modal?.Close();
                modal = null;
            }
            if (panel != null) panel.SetActive(open);
            if (open)
            {
                // Settings can open over a quiz question or the results card,
                // which share this canvas and were built after it. Draw last
                // so they do not cover it (and so clicks land here).
                if (panel != null) panel.transform.SetAsLastSibling();
                if (panel != null) UiMotion.PanelIn(panel, card);
                resetArmed = false;
                startOverArmed = false;
                eraseArmed = false;
                exportStatus = "";
                ShowCredits(false);
                lastMouse = Input.mousePosition;
                if (Sfx.Instance != null) Sfx.Instance.PlayClick();
                Refresh();
            }
        }

        private void OnDestroy()
        {
            modal?.Close();
        }

        private void Select(int index, bool sound = true)
        {
            int next = (index + rows.Count) % rows.Count;
            if (next == selected) return;
            selected = next;
            resetArmed = false;
            startOverArmed = false;
            eraseArmed = false;
            if (sound && Sfx.Instance != null) Sfx.Instance.PlayClick();
            Refresh();
        }

        /// <summary>Enter, Space or a click: a row with its own action runs it,
        /// every other row steps forward.</summary>
        private void Activate()
        {
            Row row = rows[selected];
            if (row.Activate == null) { Change(1); return; }
            row.Activate();
            Refresh();
            if (Sfx.Instance != null) Sfx.Instance.PlayClick();
        }

        private void Change(int dir)
        {
            rows[selected].Step(dir);
            Changed();
        }

        private void Changed()
        {
            Apply();
            Save();
            Refresh();
            if (Sfx.Instance != null) Sfx.Instance.PlayClick();
        }

        /// <summary>Auto → High → Balanced → Performance → Auto (Left/Right
        /// walk the same loop in opposite directions).</summary>
        private static void CycleGraphics(int dir)
        {
            // Positions on the loop: 0 Auto, 1 High, 2 Balanced, 3 Performance.
            int at = Level.LightingDirector.Chosen ? 3 - (int)Level.LightingDirector.Current : 0;
            at = (at + (dir >= 0 ? 1 : 3)) % 4;
            if (at == 0) Level.LightingDirector.ChooseAuto();
            else Level.LightingDirector.Choose((Level.LightingDirector.Tier)(3 - at));
        }

        /// <summary>Swaps the settings card for the credits card and back.</summary>
        private void ShowCredits(bool show)
        {
            if (show) ShowInfoCard("CREDITS", CreditsText, TextAnchor.UpperCenter);
            else ShowInfoCard(null, null, TextAnchor.UpperCenter);
        }

        /// <summary>Settings → Study Info: the study notice (StudyNotice) on the
        /// same card as the credits. Public for tests.</summary>
        public void ShowStudyInfo() =>
            ShowInfoCard(StudyNotice.Title, StudyNotice.CardText, TextAnchor.UpperLeft);

        /// <summary>Shows the info card with this title and text in place of the
        /// settings card; a null title hides it again.</summary>
        private void ShowInfoCard(string title, string body, TextAnchor align)
        {
            bool show = title != null;
            if (show && creditsCard == null) BuildInfoCard();
            if (show && infoTitle != null)
            {
                infoTitle.text = title;
                infoBody.text = body;
                infoBody.alignment = align;
            }
            creditsOpen = show && creditsCard != null;
            if (creditsCard != null) creditsCard.SetActive(creditsOpen);
            if (card != null) card.gameObject.SetActive(!creditsOpen);
        }

        private void BuildInfoCard()
        {
            if (panel == null) return;
            const float width = 1000f, height = 760f;
            creditsCard = UiKit.Panel(panel.transform, "CreditsCard", 1f).gameObject;
            var rt = creditsCard.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(width, height);
            rt.anchoredPosition = new Vector2(0f, -28f);

            infoTitle = UiKit.Label(rt, "Title", "CREDITS", UiTheme.TextRole.H2, TextAnchor.MiddleLeft);
            Place(infoTitle.rectTransform, 48f, -24f, 400f, 50f);
            var rule = NewImage("Rule", rt, UiTheme.Hairline);
            Place(rule.GetComponent<RectTransform>(), 48f, -80f, width - 96f, 1f);

            infoBody = UiKit.Label(rt, "Body", CreditsText, UiTheme.TextRole.Small, TextAnchor.UpperCenter);
            infoBody.horizontalOverflow = HorizontalWrapMode.Wrap;
            infoBody.verticalOverflow = VerticalWrapMode.Overflow;
            Place(infoBody.rectTransform, 48f, -104f, width - 96f, height - 190f);

            Text hint = UiKit.Label(rt, "Hint", "Enter or click to go back   ·   Esc or Tab to resume the game",
                UiTheme.TextRole.Label, TextAnchor.MiddleCenter);
            Place(hint.rectTransform, 48f, -(height - 58f), width - 96f, 36f);
        }

        /// <summary>Wipes the playthrough and reloads the Hub, which opens on
        /// the title card again. Same result as reloading the page, without
        /// leaving fullscreen or re-downloading the game.</summary>
        private void StartOver() => ReturnToTitle(PlaythroughReset.StartNewPlaythrough);

        /// <summary>Settings → Erase All Data, after the second press.
        /// Public so tests and study staff tooling can trigger it.</summary>
        public void EraseAllData() => ReturnToTitle(PlaythroughReset.EraseAllLocalData);

        private void ReturnToTitle(Action wipe)
        {
            SetMenuOpen(false);
            Speech.Cancel();
            wipe();
            Time.timeScale = 1f;
            string hub = SceneCatalog.Preferred("Hub");
            if (!Application.CanStreamedLevelBeLoaded(hub)) return;
            if (ScreenFader.Instance != null)
                ScreenFader.Instance.FadeToBlackThen(
                    () => UnityEngine.SceneManagement.SceneManager.LoadScene(hub));
            else
                UnityEngine.SceneManagement.SceneManager.LoadScene(hub);
        }

        private void RestoreDefaults()
        {
            MasterVolume = VoiceVolume = SfxVolume = 1f;
            MusicVolume = DefaultMusicVolume;
            MusicOn = true;
            CaptionScale = 1f;
            MouseSensitivity = 1f;
            FieldOfView = 60f;
            ReduceMotion = false;
            TtsEnabled = false;
            NarrationOn = true;
            VoiceRate = 1f;
            ArrowKeysMove = true;
            Guidance = GuidanceLevel.Full;
            InvertColors.Set(false);
            Level.LightingDirector.ChooseAuto();
        }

        private static string Percent(float v) => Mathf.RoundToInt(v * 100f) + "%";

        private void Apply()
        {
            AudioListener.volume = MasterVolume;
            if (cam == null) cam = Camera.main;
            if (cam != null) cam.fieldOfView = FieldOfView;
            Shader.SetGlobalFloat("_CyMotion", ReduceMotion ? 0f : 1f);
        }

        private void Load()
        {
            MasterVolume = PlayerPrefs.GetFloat("cv_master", 1f);
            VoiceVolume = PlayerPrefs.GetFloat("cv_voice", 1f);
            SfxVolume = PlayerPrefs.GetFloat("cv_sfx", 1f);
            MusicVolume = Mathf.Clamp01(PlayerPrefs.GetFloat("cv_music", DefaultMusicVolume));
            MusicOn = PlayerPrefs.GetInt("cv_music_on", 1) == 1;
            CaptionScale = PlayerPrefs.GetFloat("cv_caption", 1f);
            MouseSensitivity = PlayerPrefs.GetFloat("cv_mouse", 1f);
            FieldOfView = PlayerPrefs.GetFloat("cv_fov", 60f);
            ReduceMotion = PlayerPrefs.GetInt("cv_reducemotion", 0) == 1;
            TtsEnabled = PlayerPrefs.GetInt("cv_tts", 0) == 1;
            NarrationOn = PlayerPrefs.GetInt("cv_narration", 1) == 1;
            VoiceRate = PlayerPrefs.GetFloat("cv_voicerate", 1f);
            if (Array.IndexOf(VoiceRates, VoiceRate) < 0) VoiceRate = 1f;
            ArrowKeysMove = PlayerPrefs.GetInt("cv_arrowmove", 1) == 1;
            int guidance = PlayerPrefs.GetInt("cv_guidance", 0);
            Guidance = guidance >= 0 && guidance <= 2 ? (GuidanceLevel)guidance : GuidanceLevel.Full;
        }

        private void Save()
        {
            PlayerPrefs.SetFloat("cv_master", MasterVolume);
            PlayerPrefs.SetFloat("cv_voice", VoiceVolume);
            PlayerPrefs.SetFloat("cv_sfx", SfxVolume);
            PlayerPrefs.SetFloat("cv_music", MusicVolume);
            PlayerPrefs.SetInt("cv_music_on", MusicOn ? 1 : 0);
            PlayerPrefs.SetFloat("cv_caption", CaptionScale);
            PlayerPrefs.SetFloat("cv_mouse", MouseSensitivity);
            PlayerPrefs.SetFloat("cv_fov", FieldOfView);
            PlayerPrefs.SetInt("cv_reducemotion", ReduceMotion ? 1 : 0);
            PlayerPrefs.SetInt("cv_tts", TtsEnabled ? 1 : 0);
            PlayerPrefs.SetInt("cv_narration", NarrationOn ? 1 : 0);
            PlayerPrefs.SetFloat("cv_voicerate", VoiceRate);
            PlayerPrefs.SetInt("cv_arrowmove", ArrowKeysMove ? 1 : 0);
            PlayerPrefs.SetInt("cv_guidance", (int)Guidance);
            PlayerPrefs.Save();
        }

        // ---- Drawing ------------------------------------------------------------

        // The Signal modal: 1440 wide, 900 tall. The title bar and footer stay put;
        // the rows between them scroll to keep the focused row in view.
        private const float CardWidth = 1440f, CardHeight = 900f;
        private const float TitleBarHeight = 96f, FooterHeight = 72f;
        private const float ViewHeight = CardHeight - TitleBarHeight - FooterHeight;
        private const float Pad = 48f, RowsWidth = CardWidth - Pad * 2f;
        private const float RowBand = 60f, RowPitch = 64f, SectionHeight = 52f, DividerHeight = 36f;
        private const float ControlWidth = 520f, ArrowBox = 48f;

        private sealed class Item
        {
            public RectTransform Rt;
            public Row Row;      // null for a section header or divider
            public float Height;
        }

        private readonly List<Item> items = new List<Item>();
        private float scroll;
        private float[] layoutTops;
        private int pinItem = -1;
        private float pinScreenTop;
        private Button resumeButton;
        private RectTransform scrollTrack, scrollThumb;

        private void Refresh()
        {
            if (card == null) return;
            for (int i = 0; i < rows.Count; i++)
            {
                Row row = rows[i];
                bool sel = i == selected;
                row.Back.color = sel ? UiTheme.Raised : Color.clear;
                foreach (GameObject edge in row.Edges) edge.SetActive(sel);
                row.LabelText.color = UiTheme.Text;
                row.HelpText.gameObject.SetActive(sel);

                switch (row.Kind)
                {
                    case Kind.Level:
                        float f = Mathf.Clamp01(row.Fraction());
                        row.ValueText.text = row.Value();
                        row.Fill.sizeDelta = new Vector2(f * BarWidth, 6f);
                        row.Thumb.anchoredPosition = new Vector2(f * BarWidth, 0f);
                        break;
                    case Kind.Switch:
                    case Kind.Choice:
                        row.ValueText.text = row.Value();
                        row.ValueText.color = sel ? UiTheme.Text : UiTheme.TextSecondary;
                        break;
                    case Kind.Action:
                        row.ValueText.text = row.Value();
                        row.ValueText.color = UiTheme.Action;
                        row.LabelText.color = row.On != null && row.On() ? UiTheme.Action : UiTheme.Text;
                        break;
                }

                row.Expanded = RowPitch;
                if (sel)
                {
                    row.HelpText.text = HelpFor(row);
                    float helpHeight = row.HelpText.preferredHeight;
                    row.HelpText.rectTransform.sizeDelta = new Vector2(RowsWidth - 48f, helpHeight);
                    row.Expanded = Mathf.Max(RowPitch, 54f + helpHeight + 14f);
                }
            }
            Layout();
        }

        /// <summary>Stacks the headers and rows under the title bar, scrolls so the
        /// focused row (and its section header) is whole, and hides whatever
        /// would spill over the title bar or footer.</summary>
        private void Layout()
        {
            int n = items.Count;
            var tops = new float[n];
            var heights = new float[n];
            float y = 0f, selTop = 0f, selBottom = 0f;
            for (int i = 0; i < n; i++)
            {
                Item it = items[i];
                bool sel = it.Row != null && it.Row == rows[selected];
                heights[i] = sel ? it.Row.Expanded : it.Height;
                tops[i] = y;
                if (sel)
                {
                    selTop = i > 0 && items[i - 1].Row == null ? tops[i - 1] : y;
                    selBottom = y + heights[i];
                }
                y += heights[i];
            }
            layoutTops = tops;
            float maxScroll = Mathf.Max(0f, y - ViewHeight);
            if (pinItem >= 0 && pinItem < n)
                scroll = Mathf.Clamp(tops[pinItem] - pinScreenTop, 0f, maxScroll);
            if (selTop < scroll) scroll = selTop;
            if (selBottom > scroll + ViewHeight) scroll = selBottom - ViewHeight;
            scroll = Mathf.Clamp(scroll, 0f, maxScroll);

            for (int i = 0; i < n; i++)
            {
                Item it = items[i];
                bool visible = tops[i] - scroll >= -0.5f && tops[i] + heights[i] - scroll <= ViewHeight + 0.5f;
                it.Rt.gameObject.SetActive(visible);
                if (!visible) continue;
                float h = it.Row != null ? heights[i] - (RowPitch - RowBand) : heights[i];
                Place(it.Rt, Pad, -(TitleBarHeight + tops[i] - scroll), RowsWidth, h);
            }

            scrollTrack.gameObject.SetActive(maxScroll > 0f);
            if (maxScroll > 0f)
            {
                float trackHeight = ViewHeight - 16f;
                float thumbHeight = Mathf.Max(48f, trackHeight * ViewHeight / y);
                Place(scrollThumb, 0f, -(trackHeight - thumbHeight) * (scroll / maxScroll), 6f, thumbHeight);
            }
        }

        private void BuildMenu()
        {
            if (HudUI.Instance == null) return;

            // Dimmed backdrop behind the card.
            Color dim = UiTheme.Ground;
            dim.a = UiTheme.DimAlpha;
            panel = NewImage("SettingsBackdrop", HudUI.Instance.Canvas.transform, dim);
            Stretch(panel.GetComponent<RectTransform>());

            Image cardImage = UiKit.Panel(panel.transform, "SettingsCard", 1f);
            cardImage.raycastTarget = false;
            card = cardImage.rectTransform;
            card.anchorMin = card.anchorMax = new Vector2(0.5f, 0.5f);
            card.pivot = new Vector2(0.5f, 0.5f);
            card.sizeDelta = new Vector2(CardWidth, CardHeight);
            card.anchoredPosition = new Vector2(0f, -28f); // clear of the objective bar

            // Title bar.
            Text title = Txt(card, "Title", "Settings", UiTheme.TextRole.H1, TextAnchor.MiddleLeft);
            Place(title.rectTransform, Pad, -18f, title.preferredWidth + 8f, 60f);
            Text paused = Txt(card, "Paused", "Game paused", UiTheme.TextRole.Small, TextAnchor.MiddleLeft,
                UiTheme.TextSecondary);
            Place(paused.rectTransform, Pad + title.preferredWidth + 32f, -18f, 300f, 60f);
            resumeButton = UiKit.MakeButton(card, "Resume", "Esc", true);
            PlaceRight((RectTransform)resumeButton.transform, Pad - 12f, -15f, 270f, 66f);
            var titleRule = NewImage("TitleRule", card, UiTheme.Hairline);
            Place(titleRule.GetComponent<RectTransform>(), 0f, -TitleBarHeight, CardWidth, 1.5f);

            // Sections and rows.
            items.Clear();
            string last = null;
            foreach (Row row in rows)
            {
                if (row.Section != last)
                {
                    last = row.Section;
                    items.Add(BuildSectionHeader(row.Section));
                }
                items.Add(new Item { Row = row, Rt = BuildRow(row), Height = RowPitch });
            }

            // Scroll position marker, shown only when the list is longer than the view.
            var track = NewImage("ScrollTrack", card, UiTheme.Hairline);
            scrollTrack = track.GetComponent<RectTransform>();
            Place(scrollTrack, CardWidth - 24f, -(TitleBarHeight + 8f), 6f, ViewHeight - 16f);
            scrollThumb = NewImage("Thumb", scrollTrack, UiTheme.KeyBorder).GetComponent<RectTransform>();

            var footRule = NewImage("FooterRule", card, UiTheme.Hairline);
            Place(footRule.GetComponent<RectTransform>(), 0f, -(CardHeight - FooterHeight), CardWidth, 1.5f);
            BuildKeys();
        }

        private Item BuildSectionHeader(string section)
        {
            bool named = section != null;
            var go = new GameObject(named ? "Section_" + section : "Divider", typeof(RectTransform));
            go.transform.SetParent(card, false);
            var rt = (RectTransform)go.transform;
            if (named)
            {
                Text head = Txt(rt, "Label", section.ToUpperInvariant(), UiTheme.TextRole.Label,
                    TextAnchor.MiddleLeft);
                Place(head.rectTransform, 24f, -14f, 600f, 24f);
            }
            var rule = NewImage("Rule", rt, UiTheme.Hairline);
            Place(rule.GetComponent<RectTransform>(), 0f, named ? -(SectionHeight - 4f) : -(DividerHeight * 0.5f),
                RowsWidth, 1.5f);
            return new Item { Rt = rt, Height = named ? SectionHeight : DividerHeight };
        }

        private const float BarWidth = 340f;

        private RectTransform BuildRow(Row row)
        {
            var go = NewImage("Row_" + row.Label.Replace(' ', '_'), card, Color.clear);
            row.Rect = go.GetComponent<RectTransform>();
            row.Back = go.GetComponent<Image>();

            // The focus outline: a 3-unit Action border, shown on the focused row only.
            UiKit.Border(go, UiTheme.Action, 3f);
            row.Edges = new[]
            {
                go.transform.Find("Border_T").gameObject, go.transform.Find("Border_B").gameObject,
                go.transform.Find("Border_L").gameObject, go.transform.Find("Border_R").gameObject,
            };

            row.LabelText = Txt(row.Rect, "Label", row.Label, UiTheme.TextRole.Body, TextAnchor.MiddleLeft);
            Place(row.LabelText.rectTransform, 24f, 0f, 700f, RowBand);

            row.HelpText = Txt(row.Rect, "Help", "", UiTheme.TextRole.Small, TextAnchor.UpperLeft,
                UiTheme.TextSecondary);
            row.HelpText.horizontalOverflow = HorizontalWrapMode.Wrap;
            Place(row.HelpText.rectTransform, 24f, -54f, RowsWidth - 48f, 30f);

            switch (row.Kind)
            {
                case Kind.Level:
                {
                    const float valueWidth = 110f;
                    row.ValueText = Txt(row.Rect, "Value", "", UiTheme.TextRole.Mono, TextAnchor.MiddleRight);
                    PlaceRight(row.ValueText.rectTransform, 24f, 0f, valueWidth, RowBand);

                    // The Bar is the click target; the 6-tall track, fill and thumb sit inside it.
                    var bar = new GameObject("Bar", typeof(RectTransform)).GetComponent<RectTransform>();
                    bar.SetParent(row.Rect, false);
                    PlaceRight(bar, 24f + valueWidth + 16f, -10f, BarWidth, 40f);
                    row.Bar = bar;
                    SliderPart("Track", bar, UiTheme.KeyBorder, new Vector2(0f, 6f), true);
                    row.Fill = SliderPart("Fill", bar, UiTheme.Info, new Vector2(0f, 6f), false);
                    row.Thumb = SliderPart("Thumb", bar, UiTheme.Info, new Vector2(20f, 28f), false);
                    row.Thumb.pivot = new Vector2(0.5f, 0.5f);
                    break;
                }
                case Kind.Switch:
                case Kind.Choice:
                {
                    row.LeftArrow = ArrowButton(row.Rect, "Prev", "‹", ControlWidth - ArrowBox);
                    row.RightArrow = ArrowButton(row.Rect, "Next", "›", 0f);
                    row.ValueText = Txt(row.Rect, "Value", "", UiTheme.TextRole.BodyStrong, TextAnchor.MiddleCenter);
                    PlaceRight(row.ValueText.rectTransform, 24f + ArrowBox + 8f, 0f,
                        ControlWidth - (ArrowBox + 8f) * 2f, RowBand);
                    break;
                }
                case Kind.Action:
                {
                    row.ValueText = Txt(row.Rect, "Confirm", "", UiTheme.TextRole.Body, TextAnchor.MiddleRight);
                    PlaceRight(row.ValueText.rectTransform, 24f, 0f, ControlWidth, RowBand);
                    break;
                }
            }
            return row.Rect;
        }

        /// <summary>A square box holding a ‹ or › that the row's click handling targets.</summary>
        private static RectTransform ArrowButton(RectTransform row, string name, string glyph, float fromRight)
        {
            var box = NewImage(name, row, UiTheme.Raised);
            UiKit.Border(box, UiTheme.KeyBorder);
            var rt = box.GetComponent<RectTransform>();
            PlaceRight(rt, 24f + fromRight, -(RowBand - ArrowBox) * 0.5f, ArrowBox, ArrowBox);
            Text t = Txt(rt, "Glyph", glyph, UiTheme.TextRole.BodyStrong, TextAnchor.MiddleCenter);
            Stretch(t.rectTransform);
            return rt;
        }

        private static RectTransform SliderPart(string name, RectTransform bar, Color color, Vector2 size, bool full)
        {
            var go = NewImage(name, bar, color);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 0.5f);
            rt.anchorMax = new Vector2(full ? 1f : 0f, 0.5f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = size;
            return rt;
        }

        /// <summary>Key hints along the bottom of the card.</summary>
        private void BuildKeys()
        {
            var bar = new GameObject("Keys", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            bar.transform.SetParent(card, false);
            var brt = bar.GetComponent<RectTransform>();
            brt.anchorMin = new Vector2(0f, 0f);
            brt.anchorMax = new Vector2(1f, 0f);
            brt.pivot = new Vector2(0.5f, 0f);
            brt.anchoredPosition = new Vector2(0f, (FooterHeight - 42f) * 0.5f);
            brt.sizeDelta = new Vector2(-Pad * 2f, 42f);
            var layout = bar.GetComponent<HorizontalLayoutGroup>();
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.spacing = 12f;
            layout.childControlWidth = layout.childControlHeight = false;
            layout.childForceExpandWidth = layout.childForceExpandHeight = false;

            Hint(bar.transform, "↑ ↓", "Choose");
            Gap(bar.transform);
            Hint(bar.transform, "← →", "Change");
            Gap(bar.transform);
            Hint(bar.transform, "Esc", "Resume");
            Gap(bar.transform);
            Word(bar.transform, "or click any setting");
        }

        private static void Hint(Transform parent, string key, string word)
        {
            UiKit.Keycap(parent, key);
            Word(parent, word);
        }

        private static void Word(Transform parent, string word)
        {
            Text t = Txt(parent, "Word_" + word, word, UiTheme.TextRole.Small, TextAnchor.MiddleLeft,
                UiTheme.TextSecondary);
            t.rectTransform.sizeDelta = new Vector2(t.preferredWidth + 4f, 42f);
        }

        private static void Gap(Transform parent)
        {
            var go = new GameObject("Gap", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            ((RectTransform)go.transform).sizeDelta = new Vector2(24f, 42f);
        }

        /// <summary>A Signal-styled Text that never takes clicks or clips.</summary>
        private static Text Txt(Transform parent, string name, string text, UiTheme.TextRole role,
            TextAnchor anchor, Color? color = null)
        {
            Text t = UiKit.Label(parent, name, text, role, anchor);
            if (color.HasValue) t.color = color.Value;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        // ---- UI helpers ------------------------------------------------------------

        private static GameObject NewImage(string name, Transform parent, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var image = go.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return go;
        }

        private static Text NewText(string name, Transform parent, string text, int size, Color color,
            TextAnchor anchor, FontStyle style)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<Text>();
            t.font = HudUI.UIFont;
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = anchor;
            t.fontStyle = style;
            t.supportRichText = false;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        /// <summary>Top-left anchored: <paramref name="x"/> from the left,
        /// <paramref name="y"/> down from the top (negative).</summary>
        private static void Place(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
        }

        /// <summary>Top-right anchored: <paramref name="x"/> in from the right.</summary>
        private static void PlaceRight(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 1f);
            rt.anchoredPosition = new Vector2(-x, y);
            rt.sizeDelta = new Vector2(w, h);
        }
    }
}
