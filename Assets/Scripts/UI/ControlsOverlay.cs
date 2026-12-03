using UnityEngine;
using UnityEngine.UI;
using Cyverse.Core;
using Cyverse.Settings;

namespace Cyverse.UI
{
    /// <summary>
    /// A styled "controls" card shown at the start of the level. Fades out once
    /// the player presses a movement key or after a short timeout. By default it
    /// only appears the first time (PlayerPrefs); set onlyFirstTime = false to
    /// show it every session (useful for classroom / kiosk play). H / F1 bring
    /// it back at any time (H, F1, Esc or Tab close it again).
    /// </summary>
    public class ControlsOverlay : MonoBehaviour
    {
        // Show the controls card every session by default (good for classroom /
        // kiosk play). Set true to only show it the first time on a machine.
        public bool onlyFirstTime = false;
        /// <summary>Show the card unasked when a scene starts. Off: the Hub
        /// teaches the controls by doing on first arrival, and a card over
        /// the view at the start of every room taught keys before the player
        /// had a use for them. H / F1 still open it at any time.</summary>
        public bool showAtStart = false;
        public float minDisplaySeconds = 3f;  // stays at least this long
        public float autoHideSeconds = 6f;

        private CanvasGroup group;
        private Text dismissHint;
        private bool dismissing;
        private bool open;       // card is up (hidden only while a menu owns the screen)
        private bool summoned;   // opened by H / F1 rather than the level-start show
        private float elapsed;
        private Vector3 lastMouse;

        private static ControlsOverlay instance;
        private bool summonPending;

        /// <summary>Shows the controls card, as the H key does. Used by the Help
        /// row in Settings; waits until no menu owns the screen.</summary>
        public static void Summon()
        {
            if (instance == null) instance = FindObjectOfType<ControlsOverlay>();
            if (instance != null) instance.summonPending = true;
        }

        void Start()
        {
            instance = this;
            bool seen = onlyFirstTime && PlayerPrefs.GetInt("cv_seen_controls", 0) == 1;
            PlayerPrefs.SetInt("cv_seen_controls", 1);
            PlayerPrefs.Save();

            Build();
            lastMouse = Input.mousePosition;
            if ((seen || !showAtStart) && group != null) Close(); // still reachable with H / F1
        }

        void Update()
        {
            if (group == null) return;

            // One-menu-at-a-time standard: this card is a passive overlay, so
            // it fully HIDES whenever any modal (title, settings, glossary,
            // quiz, results) owns the screen — it must never stack on top of
            // one — and all its timers freeze until the screen is free again.
            bool blocked = GameState.AnyMenuOpen;
            bool show = open && !blocked;
            if (group.gameObject.activeSelf != show)
                group.gameObject.SetActive(show);
            if (blocked)
            {
                lastMouse = Input.mousePosition; // menu mouse motion must not dismiss it
                return;
            }

            // Help key: bring the card back (not over another menu, nor on the
            // frame a menu just closed) or close it again.
            bool toggle = Input.GetKeyDown(KeyCode.H) || Input.GetKeyDown(KeyCode.F1);
            if (Time.frameCount != GameState.MenuTransitionFrame)
            {
                if (summonPending) { summonPending = false; if (!open) { Open(); return; } }
                if (!open && toggle) { Open(); return; }
                if (open && summoned && (toggle || GameInput.CancelDown))
                {
                    // Claim the frame so the same key press does nothing else.
                    GameState.MenuTransitionFrame = Time.frameCount;
                    Close();
                    return;
                }
                if (open && !summoned && toggle) { Close(); return; }
            }
            if (!open) return;

            if (summoned) return; // stays up until the player closes it

            if (!dismissing)
            {
                elapsed += Time.unscaledDeltaTime;

                // Do not advertise a dismissal input while it is deliberately
                // being ignored. Reveal the hint on the exact frame the card
                // becomes dismissible.
                bool canDismiss = elapsed >= minDisplaySeconds;
                if (dismissHint != null && dismissHint.gameObject.activeSelf != canDismiss)
                    dismissHint.gameObject.SetActive(canDismiss);

                // Keep it up for a guaranteed minimum so it's actually readable;
                // ignore (and re-baseline) input until then.
                if (!canDismiss)
                {
                    lastMouse = Input.mousePosition;
                    return;
                }

                bool move = Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.A) ||
                            Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.D);
                if (AccessibilitySettings.ArrowKeysMove)
                    move |= Input.GetKey(KeyCode.UpArrow) || Input.GetKey(KeyCode.DownArrow) ||
                            Input.GetKey(KeyCode.LeftArrow) || Input.GetKey(KeyCode.RightArrow);
                bool mouse = (Input.mousePosition - lastMouse).sqrMagnitude > 25f;
                if (move || mouse || elapsed >= autoHideSeconds) dismissing = true;
            }
            else
            {
                float speed = AccessibilitySettings.ReduceMotion ? 100f : 2.5f;
                group.alpha = Mathf.MoveTowards(group.alpha, 0f, speed * Time.unscaledDeltaTime);
                if (group.alpha <= 0.001f) Close();
            }
        }

        private void Open()
        {
            open = true;
            summoned = true;
            dismissing = false;
            group.alpha = 1f;
            if (dismissHint != null)
            {
                dismissHint.text = "Press H, F1 or Tab to close";
                dismissHint.gameObject.SetActive(true);
            }
            group.gameObject.SetActive(true);
        }

        private void Close()
        {
            open = false;
            summoned = false;
            dismissing = false;
            group.gameObject.SetActive(false);
        }

        private void Build()
        {
            if (HudUI.Instance == null) return;

            var card = UiKit.Panel(HudUI.Instance.Canvas.transform, "ControlsOverlay").gameObject;
            var rt = card.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(0, 60);
            rt.sizeDelta = new Vector2(600, 620);
            group = card.AddComponent<CanvasGroup>();
            open = true;

            // Header
            var header = MakeText(card.transform, "Header", "CONTROLS", UiTheme.TextRole.H2,
                TextAnchor.UpperCenter);
            var hrt = header.rectTransform;
            hrt.anchorMin = new Vector2(0, 1); hrt.anchorMax = new Vector2(1, 1); hrt.pivot = new Vector2(0.5f, 1);
            hrt.sizeDelta = new Vector2(0, 50); hrt.anchoredPosition = new Vector2(0, -22);

            float y = 170f;
            AddRow(card.transform, y, "WASD", "Move"); y -= 46f;
            AddRow(card.transform, y, "Shift", "Sprint"); y -= 46f;
            AddRow(card.transform, y, "Mouse", "Look around"); y -= 46f;
            AddRow(card.transform, y, "E", "Interact"); y -= 46f;
            AddRow(card.transform, y, "Space", "Advance dialogue"); y -= 46f;
            AddRow(card.transform, y, "G", "Glossary"); y -= 46f;
            AddRow(card.transform, y, "R", "Hear a line again"); y -= 46f;
            AddRow(card.transform, y, "Tab", "Close a screen or skip"); y -= 46f;
            AddRow(card.transform, y, "Esc", "Settings"); y -= 46f;
            AddRow(card.transform, y, "H", "This help");

            dismissHint = MakeText(card.transform, "Footer", "Press a movement key to begin",
                UiTheme.TextRole.Small, TextAnchor.LowerCenter);
            dismissHint.color = UiTheme.TextSecondary;
            var frt = dismissHint.rectTransform;
            frt.anchorMin = new Vector2(0, 0); frt.anchorMax = new Vector2(1, 0); frt.pivot = new Vector2(0.5f, 0);
            frt.sizeDelta = new Vector2(0, 36); frt.anchoredPosition = new Vector2(0, 14);
            dismissHint.gameObject.SetActive(minDisplaySeconds <= 0f);

            // If a modal (usually the title screen) is already up when we're
            // built, start hidden — Update re-shows the card once the screen
            // is free. Prevents any first-frame overlap regardless of the
            // Start-order between this and the menu that opens the modal.
            if (GameState.AnyMenuOpen) card.SetActive(false);
        }

        private void AddRow(Transform parent, float y, string key, string label)
        {
            // Keycaps share one left edge; the action text starts to their right.
            RectTransform cap = UiKit.Keycap(parent, key);
            cap.anchorMin = cap.anchorMax = new Vector2(0.5f, 0.5f);
            cap.pivot = new Vector2(0f, 0.5f);
            cap.anchoredPosition = new Vector2(-250, y);

            var lbl = MakeText(parent, "lbl_" + key, label, UiTheme.TextRole.Body, TextAnchor.MiddleLeft);
            var lrt = lbl.rectTransform;
            lrt.anchorMin = new Vector2(0.5f, 0.5f);
            lrt.anchorMax = new Vector2(0.5f, 0.5f);
            lrt.pivot = new Vector2(0f, 0.5f);
            lrt.anchoredPosition = new Vector2(-90, y);
            lrt.sizeDelta = new Vector2(360, 40);
        }

        private static Text MakeText(Transform parent, string name, string text,
            UiTheme.TextRole role, TextAnchor anchor) =>
            UiKit.Label(parent, name, text, role, anchor);
    }
}
