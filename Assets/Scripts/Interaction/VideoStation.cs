using System;
using UnityEngine;
using UnityEngine.Video;
using TMPro;
using Cyverse.Audio;
using Cyverse.Level;
using Cyverse.Settings;
using Cyverse.UI;

namespace Cyverse.Interaction
{
    /// <summary>
    /// The in-game briefing TV for the level template:
    ///   - video: E plays/pauses (and replays after the end), and the
    ///     Left/Right arrows scrub while the player is near
    ///   - slides: the player sets the pace. E moves to the next slide and
    ///     finishes on the last one; nothing advances on a timer, so nobody
    ///     waits and nobody loses a slide mid-read
    ///   - a progress bar under the screen shows position
    ///   - <see cref="FirstCompleted"/> fires the first time playback reaches
    ///     the end — the level manager uses it to unlock the door
    ///   - fully repeatable afterwards
    /// Content: assign a VideoClip or URL (Unity VideoPlayer; for WebGL use a
    /// URL) and the screen shows the video. With neither assigned it falls
    /// back to timed text "slides" on the screen, so the whole flow is
    /// playable before any video files exist — drop the real video in later
    /// without touching level logic.
    /// </summary>
    public class VideoStation : MonoBehaviour, IInteractable, IGameplayActionTarget
    {
        [Serializable]
        public class Slide
        {
            public string title;
            [TextArea] public string body;
            public float duration = 9f;

            public Slide(string title, string body, float duration = 9f)
            {
                this.title = title;
                this.body = body;
                this.duration = duration;
            }
        }

        [Header("Content (video takes priority over slides)")]
        public VideoClip clip;
        public string videoUrl;
        public Slide[] slides;

        [Header("Controls")]
        public float scrubSecondsPerSecond = 8f;
        public float controlRange = 7f;

        private static int lookedAtFrame = -10;

        /// <summary>True while the player is looking at a briefing screen in
        /// range: the left/right arrows scrub it instead of moving the player,
        /// and the crosshair steps aside so it doesn't sit on the slides.</summary>
        public static bool BeingWatched => Time.frameCount - lookedAtFrame <= 1;

        /// <summary>Fires once, the first time playback reaches the end.</summary>
        public event Action FirstCompleted;
        public bool HasCompletedOnce { get; private set; }

        // Wired by Build().
        public Renderer screenRenderer;
        public TextMeshPro titleText;
        public TextMeshPro bodyText;
        public Transform barFill;
        private TextMeshPro controlsText;

        private VideoPlayer vp;
        private bool useVideo;
        private bool playing;
        private bool controlsRevealed;
        private float time;    // slides mode clock
        private int lastSlide = -1;
        private bool[] slideSpoken;   // slides already read aloud (first play only)

        void Awake()
        {
            ResolveVisualReferences();
            UpgradeLegacyText();
            NormalizeLayout();
            // Visual-pass briefing screens have a collider-free Quad. Keep a
            // broad, non-blocking target on the station root so the player
            // can aim at the screen instead of its thin frame.
            BuildKit.EnsureAimCollider(gameObject, height: 3.4f, width: 4.6f);
        }

        void OnValidate()
        {
            ResolveVisualReferences();
            NormalizeLayout();
        }

        private void ResolveVisualReferences()
        {
            if (screenRenderer == null)
            {
                Transform t = transform.Find("Screen");
                if (t != null) screenRenderer = t.GetComponent<Renderer>();
            }
            if (titleText == null)
            {
                Transform t = transform.Find("TitleText");
                if (t != null) titleText = t.GetComponent<TextMeshPro>();
                if (titleText == null)
                {
                    t = transform.Find("TitleText_TMP");
                    if (t != null) titleText = t.GetComponent<TextMeshPro>();
                }
            }
            if (bodyText == null)
            {
                Transform t = transform.Find("BodyText");
                if (t != null) bodyText = t.GetComponent<TextMeshPro>();
                if (bodyText == null)
                {
                    t = transform.Find("BodyText_TMP");
                    if (t != null) bodyText = t.GetComponent<TextMeshPro>();
                }
            }
            if (controlsText == null)
            {
                Transform t = transform.Find("ControlsText");
                if (t == null) t = transform.Find("ControlsText_TMP");
                if (t != null) controlsText = t.GetComponent<TextMeshPro>();
            }
            if (barFill == null) barFill = transform.Find("BarFillPivot");
        }

        /// <summary>Visual-pass scenes serialize the former TextMesh objects.
        /// Convert them once at runtime so old scenes gain TMP without being
        /// rebuilt, while new scene factories create TMP directly.</summary>
        private void UpgradeLegacyText()
        {
            if (titleText == null)
                titleText = UpgradeText("TitleText", "TitleText_TMP", new Vector3(0f, 2.92f, -0.20f),
                    new Vector2(3.75f, 0.58f), 38f, 20f, true, new Color(0.25f, 0.65f, 1f));
            if (bodyText == null)
                bodyText = UpgradeText("BodyText", "BodyText_TMP", new Vector3(0f, 2.08f, -0.20f),
                    new Vector2(3.60f, 1.30f), 29f, 18f, false, new Color(0.92f, 0.96f, 1f));
            if (controlsText == null)
                controlsText = UpgradeText("PanelLabel", "ControlsText_TMP", new Vector3(0f, 0.28f, -0.30f),
                    new Vector2(3.8f, 0.34f), 24f, 16f, false, new Color(0.95f, 0.98f, 1f),
                    "E play/pause  ·  ←/→ scrub");
        }

        private TextMeshPro UpgradeText(string legacyName, string tmpName, Vector3 localPosition,
            Vector2 worldBounds, float maxSize, float minSize, bool bold, Color fallbackColor,
            string fallbackText = "")
        {
            Transform legacyTransform = transform.Find(legacyName);
            TextMesh legacy = legacyTransform != null ? legacyTransform.GetComponent<TextMesh>() : null;
            string content = legacy != null ? legacy.text : fallbackText;
            Color color = legacy != null ? legacy.color : fallbackColor;

            TextMeshPro tmp = MakeTmp(transform, tmpName, localPosition, worldBounds,
                maxSize, minSize, bold, color, content);
            if (legacyTransform != null) legacyTransform.gameObject.SetActive(false);
            return tmp;
        }

        private void NormalizeLayout()
        {
            Transform track = transform.Find("BarTrack");
            if (track != null)
            {
                // Forward of the frame and central stand, preventing the
                // tracker from disappearing into either surface.
                track.localPosition = new Vector3(0f, 0.86f, -0.24f);
                track.localScale = new Vector3(4f, 0.055f, 0.025f);
            }
            if (barFill != null)
            {
                barFill.localPosition = new Vector3(-2f, 0.86f, -0.27f);
                Transform fill = barFill.Find("BarFill");
                if (fill != null)
                {
                    fill.localPosition = new Vector3(2f, 0f, 0f);
                    fill.localRotation = Quaternion.identity;
                    fill.localScale = new Vector3(4f, 0.04f, 0.025f);
                }
            }
            Transform legacyControls = transform.Find("PanelLabel");
            if (legacyControls != null)
            {
                legacyControls.localPosition = new Vector3(0f, 0.55f, -0.30f);
                TextMesh tm = legacyControls.GetComponent<TextMesh>();
                if (tm != null) tm.characterSize = 0.020f;
            }
            if (controlsText != null)
            {
                controlsText.transform.localPosition = new Vector3(0f, 0.55f, -0.30f);
                ConfigureTextBand(controlsText, new Vector2(3.8f, 0.34f), 26f, 14f);
                // One line only: with wrapping on, the footer broke onto a
                // second line that the band then cut off ("TAB ski"). Without
                // it, auto-size shrinks the line until all of it fits.
                controlsText.enableWordWrapping = false;
                controlsText.color = new Color(0.95f, 0.98f, 1f);
                controlsText.richText = true;
                // The footer hangs below the frame, where the bright floor
                // shows through behind it. A dark plate gives it a backing.
                if (transform.Find("FooterPlate") == null)
                {
                    Child(transform, PrimitiveType.Cube, "FooterPlate",
                        new Vector3(0f, 0.55f, -0.255f), new Vector3(4.0f, 0.38f, 0.02f),
                        BuildKit.MakeStandard(new Color(0.02f, 0.03f, 0.05f), 0.2f, 0f), false);
                }
                // A dark outline keeps the footer readable over the floor glow.
                // The shader draws an outline only with its keyword on; setting
                // the width alone does nothing.
                controlsText.fontMaterial.EnableKeyword("OUTLINE_ON");
                controlsText.outlineColor = new Color32(4, 10, 18, 255);
                controlsText.outlineWidth = 0.22f;
            }
            if (titleText != null)
            {
                titleText.transform.localPosition = new Vector3(0f, 2.90f, -0.20f);
                ConfigureTextBand(titleText, new Vector2(3.78f, 0.66f), 34f, 18f);
            }
            if (bodyText != null)
            {
                bodyText.transform.localPosition = new Vector3(0f, 1.82f, -0.20f);
                ConfigureTextBand(bodyText, new Vector2(3.68f, 1.34f), 26f, BodyMinFontSize);
            }
        }

        /// <summary>Smallest the slide body may shrink to. Auto-size uses the
        /// largest size that fits, so short slides stay at their usual size;
        /// only long ones (Level 2's briefing, in Tonia's wording) go smaller,
        /// which beats the band cutting off the end of the slide. About 0.1 m
        /// letters, still clear from where the whole screen is in view.</summary>
        public const float BodyMinFontSize = 10f;

        private static void ConfigureTextBand(TextMeshPro text, Vector2 worldBounds,
            float maximumSize, float minimumSize)
        {
            if (text == null) return;
            text.enableWordWrapping = true;
            text.enableAutoSizing = true;
            text.fontSizeMin = minimumSize;
            text.fontSizeMax = maximumSize;
            text.overflowMode = TextOverflowModes.Truncate;
            text.extraPadding = true;
            text.rectTransform.sizeDelta = worldBounds * 10f;
        }

        public string Prompt
        {
            get
            {
                if (SlideMode)
                {
                    if (AtEnd) return "Replay briefing";
                    int idx = SlideIndexAt(time);
                    return idx >= slides.Length - 1
                        ? "Finish briefing"
                        : $"Next slide  ({idx + 1} of {slides.Length})";
                }
                return playing ? "Pause Briefing"
                    : AtEnd ? "Replay Briefing"
                    : HasCompletedOnce ? "Play Briefing" : "Play Security Briefing";
            }
        }

        /// <summary>Text slides rather than a video: paced by the player.</summary>
        private bool SlideMode => !useVideo && slides != null && slides.Length > 0;

        /// <summary>Index of the slide showing (0-based), or -1 for a video.</summary>
        public int CurrentSlide => SlideMode ? SlideIndexAt(time) : -1;

        private int SlideIndexAt(float t)
        {
            for (int i = 0; i < slides.Length; i++)
            {
                float d = Mathf.Max(0.5f, slides[i].duration);
                if (t < d || i == slides.Length - 1) return i;
                t -= d;
            }
            return 0;
        }

        private float SlideStart(int index)
        {
            float start = 0f;
            for (int i = 0; i < index && i < slides.Length; i++)
                start += Mathf.Max(0.5f, slides[i].duration);
            return start;
        }
        public bool CanInteract => true;

        private float Duration
        {
            get
            {
                if (useVideo) return vp != null && vp.length > 0.5 ? (float)vp.length : 1f;
                float total = 0f;
                if (slides != null) foreach (var s in slides) total += Mathf.Max(0.5f, s.duration);
                return Mathf.Max(1f, total);
            }
        }

        private float Position => useVideo ? (vp != null ? (float)vp.time : 0f) : time;
        private bool AtEnd => Position >= Duration - 0.05f;

        void Start()
        {
            useVideo = clip != null || !string.IsNullOrEmpty(videoUrl);
            if (useVideo) SetUpVideoPlayer();
            RefreshScreen();
        }

        private void SetUpVideoPlayer()
        {
            vp = gameObject.AddComponent<VideoPlayer>();
            vp.playOnAwake = false;
            vp.isLooping = false;
            vp.audioOutputMode = VideoAudioOutputMode.Direct;
            if (clip != null) vp.clip = clip;
            else { vp.source = VideoSource.Url; vp.url = videoUrl; }

            var rt = new RenderTexture(1024, 576, 0);
            vp.renderMode = VideoRenderMode.RenderTexture;
            vp.targetTexture = rt;
            if (screenRenderer != null)
            {
                screenRenderer.material.SetTexture("_MainTex", rt);
                screenRenderer.material.color = Color.white;
            }
            if (titleText != null) titleText.gameObject.SetActive(false);
            if (bodyText != null) bodyText.gameObject.SetActive(false);
            vp.loopPointReached += _ => OnReachedEnd();
            vp.Prepare();
        }

        public void Interact(GameObject interactor)
        {
            if (Sfx.Instance != null) Sfx.Instance.PlayClick();
            controlsRevealed = true;

            if (SlideMode)
            {
                Speech.Cancel();
                if (AtEnd)
                {
                    Seek(0f);
                }
                else
                {
                    int next = SlideIndexAt(time) + 1;
                    if (next >= slides.Length)
                    {
                        time = Duration;
                        OnReachedEnd();
                        RefreshScreen();
                        return;
                    }
                    Seek(SlideStart(next));
                }
                RefreshScreen();
                SpeakSlide(SlideIndexAt(time));
                return;
            }

            if (playing) { SetPlaying(false); return; }
            if (AtEnd) Seek(0f);
            SetPlaying(true);
        }

        private void SetPlaying(bool value)
        {
            playing = value;
            if (!value) Speech.Cancel();
            if (useVideo && vp != null)
            {
                if (value) vp.Play();
                else vp.Pause();
            }
        }

        void Update()
        {
            // Scrubbing: hold the scrub keys near the screen (menus block via
            // Busy elsewhere; scrub keys are harmless during dialogue). They
            // are the arrows, or [ and ] while the arrows move the player.
            var cam = Camera.main;
            bool near = cam != null &&
                (cam.transform.position - transform.position).sqrMagnitude < controlRange * controlRange;
            bool watching = near && !Core.GameState.AnyMenuOpen && LookedAt(cam);
            if (watching)
            {
                // Only a video claims the arrow keys for scrubbing; with
                // slides they keep moving the player.
                if (!SlideMode) lookedAtFrame = Time.frameCount;
                if (HudUI.Instance != null) HudUI.Instance.SuppressCrosshair();
                // The first slide is read aloud once the player looks at it.
                if (SlideMode && !AtEnd) SpeakSlide(SlideIndexAt(time));
                // R reads the slide on screen again (browser voice, when it is on).
                if (SlideMode && Input.GetKeyDown(KeyCode.R)) SpeakSlide(SlideIndexAt(time), replay: true);
                // Tab skips the rest of the briefing (survey testers who
                // already knew the material asked to skip tutorials). It
                // counts as finished, so the level's door opens; E replays.
                if (!AtEnd && Core.GameInput.CancelDown) SkipToEnd();
            }
            if (near && !Core.GameState.AnyMenuOpen && !SlideMode)
            {
                float scrub = Core.GameInput.ScrubAxis(watching);
                if (scrub != 0f)
                    GameplayActions.TryApply(this,
                        GameplayAction.Scrub(scrub * scrubSecondsPerSecond * Time.deltaTime));
            }

            if (!useVideo && playing)
            {
                time += Time.deltaTime;
                if (time >= Duration)
                {
                    time = Duration;
                    SetPlaying(false);
                    OnReachedEnd();
                }
            }

            RefreshScreen();
        }

        /// <summary>The view ray lands on this station (its screen or the aim
        /// volume around it).</summary>
        private bool LookedAt(Camera cam)
        {
            if (!Physics.Raycast(cam.transform.position, cam.transform.forward, out RaycastHit hit, controlRange))
                return false;
            return hit.collider.transform.IsChildOf(transform);
        }

        /// <summary>Jumps to the end of the briefing and counts it as
        /// watched (Tab while looking at the screen).</summary>
        public void SkipToEnd()
        {
            Speech.Cancel();
            if (playing) SetPlaying(false);
            Seek(Duration);
            OnReachedEnd();
            RefreshScreen();
        }

        private void Seek(float to)
        {
            to = Mathf.Clamp(to, 0f, Duration);
            if (useVideo && vp != null) vp.time = to;
            else time = to;
        }

        private void OnReachedEnd()
        {
            playing = false;
            if (HasCompletedOnce) return;
            HasCompletedOnce = true;
            if (Sfx.Instance != null) Sfx.Instance.PlayConfirm();
            FirstCompleted?.Invoke();
        }

        public bool TryApply(GameplayAction action, GameObject actor)
        {
            if (action.Kind != GameplayActionKind.Scrub || float.IsNaN(action.Amount))
                return false;

            controlsRevealed = true;
            Seek(Position + action.Amount);
            if (AtEnd)
            {
                SetPlaying(false);
                OnReachedEnd();
            }
            RefreshScreen();
            return true;
        }

        private void RefreshScreen()
        {
            if (controlsText != null)
            {
                // The HUD already tells a first-time player how to start. Keep
                // the detailed playback controls hidden until playback has
                // actually been used, avoiding two prompts in the same lane.
                bool showControls = SlideMode || controlsRevealed || playing || HasCompletedOnce;
                if (controlsText.gameObject.activeSelf != showControls)
                    controlsText.gameObject.SetActive(showControls);
                // The scrub keys follow the movement-keys setting.
                string controls = SlideMode
                    ? (AtEnd ? "BRIEFING COMPLETE  ·  <color=#E5A823><b>E</b></color> to replay"
                        : $"SLIDE {SlideIndexAt(time) + 1} OF {slides.Length}  ·  <color=#E5A823><b>E</b></color> " +
                          (SlideIndexAt(time) >= slides.Length - 1 ? "to finish" : "next slide") +
                          $"  ·  <color=#E5A823><b>{Core.GameInput.CancelLabel}</b></color> skip")
                    : $"E play/pause  ·  {Core.GameInput.ScrubLabel} scrub  ·  {Core.GameInput.CancelLabel} skip";
                if (showControls && controlsText.text != controls) controlsText.text = controls;
            }

            if (barFill != null)
            {
                var s = barFill.localScale;
                s.x = Mathf.Clamp01(Position / Duration);
                barFill.localScale = s;
            }

            if (useVideo || slides == null || slides.Length == 0) return;

            // Which slide is the clock inside?
            int idx = SlideIndexAt(time);
            if (idx == lastSlide) return;
            lastSlide = idx;

            if (titleText != null) titleText.text = slides[idx].title;
            if (bodyText != null) bodyText.text = slides[idx].body;
        }

        // Slides have no recorded voice, so the browser reads each body aloud the
        // first time it plays, as other unvoiced text is.
        private void SpeakSlide(int idx, bool replay = false)
        {
            if ((HasCompletedOnce && !replay) || !Speech.Available) return;
            var settings = AccessibilitySettings.Instance;
            if (settings == null || !settings.TtsEnabled || !settings.NarrationOn) return;
            if (slideSpoken == null || slideSpoken.Length != slides.Length) slideSpoken = new bool[slides.Length];
            if ((slideSpoken[idx] && !replay) || string.IsNullOrEmpty(slides[idx].body)) return;
            slideSpoken[idx] = true;
            if (replay) Speech.Cancel();
            Speech.Speak(slides[idx].body, settings != null ? settings.VoiceRate : 1f, 1f,
                settings != null ? settings.VoiceVolume : 1f);
        }

        // ---- Construction ----------------------------------------------------

        /// <summary>Builds the TV (stand, frame, screen, progress bar, signage)
        /// facing local -Z, and returns the wired VideoStation.</summary>
        public static VideoStation Build(Vector3 position, float rotY, Slide[] slides, Color accent)
        {
            var root = new GameObject("BriefingScreen");
            root.transform.position = position;
            root.transform.rotation = Quaternion.Euler(0f, rotY, 0f);

            Material dark = BuildKit.MakeStandard(new Color(0.06f, 0.07f, 0.10f), 0.5f, 0.4f);

            Child(root.transform, PrimitiveType.Cube, "Stand",
                new Vector3(0f, 0.55f, 0f), new Vector3(0.5f, 1.1f, 0.4f), dark, true);
            Child(root.transform, PrimitiveType.Cube, "Frame",
                new Vector3(0f, 2.15f, 0f), new Vector3(4.3f, 2.5f, 0.18f), dark, true);

            // Unity's Quad renders on its LOCAL -Z face, so identity rotation
            // already faces the viewer standing on -Z. (It was flipped 180°
            // before, which backface-culled the display surface — invisible
            // screen, and a real video would never have shown.)
            var screen = Child(root.transform, PrimitiveType.Quad, "Screen",
                new Vector3(0f, 2.15f, -0.11f), new Vector3(4.0f, 2.2f, 1f),
                BuildKit.MakeStandard(new Color(0.02f, 0.03f, 0.05f), 0.2f, 0f), false);

            var title = MakeTmp(root.transform, "TitleText", new Vector3(0f, 2.90f, -0.20f),
                new Vector2(3.78f, 0.66f), 34f, 18f, true, accent, "");
            var body = MakeTmp(root.transform, "BodyText", new Vector3(0f, 1.82f, -0.20f),
                new Vector2(3.68f, 1.34f), 26f, BodyMinFontSize, false, new Color(0.92f, 0.96f, 1f), "");

            Child(root.transform, PrimitiveType.Cube, "BarTrack",
                new Vector3(0f, 0.86f, -0.24f), new Vector3(4.0f, 0.055f, 0.025f),
                BuildKit.MakeStandard(new Color(0.15f, 0.17f, 0.22f), 0.3f, 0f), false);

            var fill = Child(root.transform, PrimitiveType.Cube, "BarFill",
                new Vector3(-2.0f, 0.86f, -0.27f), new Vector3(4.0f, 0.04f, 0.025f),
                BuildKit.MakeEmissive(accent, 2f), false);
            // Pivot the fill from the left edge so localScale.x = progress.
            var pivot = new GameObject("BarFillPivot").transform;
            pivot.SetParent(root.transform, false);
            pivot.localPosition = new Vector3(-2.0f, 0.86f, -0.27f);
            fill.transform.SetParent(pivot, true);
            fill.transform.localPosition = new Vector3(2.0f, 0f, 0f);
            var fs = pivot.localScale; fs.x = 0f; pivot.localScale = fs;

            // The screen is the room's light source — without this the video
            // room is lit by ambient alone.
            var glow = new GameObject("ScreenLight");
            glow.transform.SetParent(root.transform, false);
            glow.transform.localPosition = new Vector3(0f, 2.15f, -1.6f);
            var sl = glow.AddComponent<Light>();
            sl.type = LightType.Point;
            sl.color = accent;
            sl.range = 12f;
            sl.intensity = 2.2f;

            BuildKit.MakeSign(root.transform, position + new Vector3(0f, 3.9f, 0f),
                "SECURITY BRIEFING", accent, 0.035f);
            var controls = MakeTmp(root.transform, "ControlsText", new Vector3(0f, 0.55f, -0.30f),
                new Vector2(3.8f, 0.34f), 24f, 16f, false, new Color(0.95f, 0.98f, 1f),
                "E play/pause  ·  ←/→ scrub");

            var station = root.AddComponent<VideoStation>();
            station.slides = slides;
            station.screenRenderer = screen.GetComponent<Renderer>();
            station.titleText = title;
            station.bodyText = body;
            station.controlsText = controls;
            station.barFill = pivot;
            station.NormalizeLayout();
            return station;
        }

        private static GameObject Child(Transform parent, PrimitiveType type, string name,
            Vector3 localPos, Vector3 localScale, Material mat, bool collider)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            if (!collider) BuildKit.StripCollider(go);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        private static TextMeshPro MakeTmp(Transform parent, string name, Vector3 localPos,
            Vector2 worldBounds, float maxSize, float minSize, bool bold, Color color, string text)
        {
            var go = new GameObject(name, typeof(TextMeshPro));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one * 0.1f;

            var tmp = go.GetComponent<TextMeshPro>();
            tmp.text = text;
            tmp.color = color;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
            tmp.enableWordWrapping = true;
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = minSize;
            tmp.fontSizeMax = maxSize;
            tmp.overflowMode = TextOverflowModes.Truncate;
            tmp.rectTransform.sizeDelta = worldBounds * 10f;
            WorldTextLayoutIntent.Configure(go, WorldTextLayoutIntent.Mode.Mounted);
            return tmp;
        }
    }
}
