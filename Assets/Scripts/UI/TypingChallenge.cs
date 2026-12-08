using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using Cyverse.Audio;
using Cyverse.Core;
using Cyverse.Interaction;
using Cyverse.Settings;

namespace Cyverse.UI
{
    /// <summary>
    /// A modal typed-answer card ("enter the passcode"), styled like the quiz
    /// card and following the one-menu-at-a-time standard: it owns the screen
    /// via ModalSession, refuses to open over another menu, and suppresses the
    /// transition frame so its Esc cannot leak into settings.
    /// Case-insensitive comparison; Enter submits, Esc steps away (failure).
    /// The phone OTP variant shows today's code on the authenticator phone and
    /// the player types it in: digits only, up to the code's length.
    /// </summary>
    public class TypingChallenge : MonoBehaviour, IGameplayActionTarget
    {
        public static TypingChallenge Instance { get; private set; }

        public int maxLength = 32;

        private GameObject card;
        private Text headerText, bodyText, inputLine, feedbackText;
        private Text phoneCodeText, phoneStatusText;
        private PhoneScreenUi phoneUi;
        private RectTransform bodyRect, feedbackRect, phoneRect;
        private GameObject phonePanel;
        private Cyverse.Interaction.DiegeticPhone diegetic;
        private string answer, typed = "";
        private Action<bool> onDone;
        private bool open, closing;
        private bool phoneMode;
        private Coroutine phoneSlideRoutine;
        private static readonly Vector2 PhoneShown = new Vector2(28f, 0f);
        private static readonly Vector2 PhoneHidden = new Vector2(28f, -620f);
        private ModalSession.Lease modal;

        public bool IsOpen => open;

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(this); return; }
            Instance = this;
        }

        /// <summary>Show the card. done(true) on a correct entry, done(false)
        /// if the player steps away (Esc) — wrong entries just retry.</summary>
        public void Show(string header, string body, string expectedAnswer, Action<bool> done)
        {
            ShowInternal(header, body, expectedAnswer, done, phone: false);
        }

        /// <summary>Show a phone-delivered OTP: the authenticator phone
        /// displays the generated code and the player types it into the
        /// terminal, so "something you have" becomes a short-lived code they
        /// know.</summary>
        public void ShowPhoneOtp(string header, string body, string expectedAnswer,
            Action<bool> done)
        {
            ShowInternal(header, body, expectedAnswer, done, phone: true);
        }

        private void ShowInternal(string header, string body, string expectedAnswer,
            Action<bool> done, bool phone)
        {
            if (open) { done?.Invoke(false); return; }
            if (card == null) Build();
            if (!ModalSession.TryOpen(this, ModalSession.Channel.Quiz, out modal))
            {
                done?.Invoke(false);
                return;
            }

            answer = expectedAnswer;
            onDone = done;
            typed = "";
            open = true;
            closing = false;
            phoneMode = phone;

            headerText.text = header;
            bodyText.text = body;
            feedbackText.text = $"<color=#{Hex(UiTheme.TextSecondary)}>ENTER submit   ·   TAB step away</color>";
            card.SetActive(true);
            UiMotion.PanelIn(card);
            if (phone)
            {
                feedbackText.text = $"<color=#{Hex(UiTheme.TextSecondary)}>TYPE YOUR SECRET PASSCODE\nENTER submit   ·   TAB step away</color>";
                // The card can cover the in-world phone, so its own phone
                // panel always shows the code too; the in-world phone lights up
                // with it as well.
                phonePanel.SetActive(true);
                phoneCodeText.text = expectedAnswer;
                phoneStatusText.text = $"<color=#{Hex(UiTheme.TextSecondary)}>STARTER PASSCODE  ·  SPARTAN</color>";
                phoneUi.RefreshClock();
                phoneRect.anchoredPosition = PhoneHidden;
                phoneSlideRoutine = StartCoroutine(SlideInPhone());
                diegetic = Cyverse.Interaction.DiegeticPhone.Active;
                if (diegetic != null)
                {
                    diegetic.ShowCode(expectedAnswer);
                    diegetic.SetStatus($"<color=#{Hex(UiTheme.TextSecondary)}>STARTER PASSCODE  ·  SPARTAN</color>");
                }
            }
            else
            {
                phonePanel.SetActive(false);
            }
        }

        void Update()
        {
            if (!open || closing) return;
            if (Time.frameCount == GameState.MenuTransitionFrame) return;

            if (GameInput.CancelDown)
            {
                GameplayActions.TryApply(this, GameplayAction.Cancel(), gameObject);
                return;
            }

            foreach (char c in Input.inputString)
            {
                if (c == '\b')
                {
                    GameplayActions.TryApply(this, GameplayAction.Backspace(), gameObject);
                }
                else if (c == '\n' || c == '\r')
                {
                    GameplayActions.TryApply(this, GameplayAction.Submit(), gameObject);
                    return;
                }
                else if (GameInput.IsTypedChar(c))
                {
                    GameplayActions.TryApply(this, GameplayAction.Append(c.ToString()), gameObject);
                }
            }
            RefreshInput();
        }

        public bool TryApply(GameplayAction action, GameObject actor)
        {
            if (!open || closing) return false;

            switch (action.Kind)
            {
                case GameplayActionKind.AppendText:
                case GameplayActionKind.PasteText:
                    Append(action.Text);
                    return true;
                case GameplayActionKind.Backspace:
                    if (typed.Length > 0) typed = typed.Substring(0, typed.Length - 1);
                    RefreshInput();
                    return true;
                case GameplayActionKind.ClearText:
                    typed = string.Empty;
                    RefreshInput();
                    return true;
                case GameplayActionKind.Submit:
                    Submit();
                    return true;
                case GameplayActionKind.Cancel:
                    Close(false);
                    return true;
                default:
                    return false;
            }
        }

        private void Append(string value)
        {
            if (string.IsNullOrEmpty(value)) return;
            // An OTP is digits only, and no longer than the code itself.
            int limit = phoneMode ? answer.Trim().Length : maxLength;
            foreach (char c in value)
            {
                if (char.IsControl(c) || typed.Length >= limit) continue;
                if (phoneMode && !char.IsDigit(c)) continue;
                typed += c;
            }
            RefreshInput();
        }

        private void Submit()
        {
            bool correct = string.Equals(typed.Trim(), answer.Trim(), StringComparison.OrdinalIgnoreCase);
            if (correct)
            {
                feedbackText.text = $"<color=#{Hex(UiTheme.Correct)}><b>VERIFIED</b></color>";
                if (phoneMode) SetPhoneStatus($"<color=#{Hex(UiTheme.Correct)}>CODE ACCEPTED</color>");
                if (Sfx.Instance != null) Sfx.Instance.PlayConfirm();
                closing = true;
                StartCoroutine(CloseSoon());
            }
            else
            {
                typed = "";
                RefreshInput();
                feedbackText.text = phoneMode
                    ? $"<color=#{Hex(UiTheme.Wrong)}><b>CODE DOESN'T MATCH</b></color>   Check the code on your phone and type it again."
                    : $"<color=#{Hex(UiTheme.Wrong)}><b>NOT RECOGNIZED</b></color>   Copy it exactly, including symbols.";
                if (Sfx.Instance != null) Sfx.Instance.PlayDeny();
            }
        }

        private IEnumerator CloseSoon()
        {
            yield return new WaitForSecondsRealtime(1.0f);
            Close(true);
        }

        private void Close(bool success)
        {
            if (phoneSlideRoutine != null)
            {
                StopCoroutine(phoneSlideRoutine);
                phoneSlideRoutine = null;
            }
            phoneMode = false;
            open = false;
            closing = false;
            card.SetActive(false);
            phonePanel.SetActive(false);
            if (diegetic != null) { diegetic.Hide(); diegetic = null; }
            modal?.Close();
            modal = null;
            var cb = onDone;
            onDone = null;
            cb?.Invoke(success);
        }

        private void OnDestroy()
        {
            modal?.Close();
        }

        private static readonly string InfoHex = Hex(UiTheme.Info);

        private void RefreshInput()
        {
            bool blink = Mathf.Sin(Time.unscaledTime * 6f) > 0f;
            inputLine.text = $">  <color=#{InfoHex}>{typed}{(blink ? "_" : " ")}</color>";
        }

        // The phone slides up into place beside the card.
        private IEnumerator SlideInPhone()
        {
            Vector2 hidden = phoneRect.anchoredPosition;
            Vector2 shown = PhoneShown;
            float duration = AccessibilitySettings.ReduceMotion ? 0f : 0.45f;
            for (float elapsed = 0f; elapsed < duration; elapsed += Time.unscaledDeltaTime)
            {
                phoneRect.anchoredPosition = Vector2.Lerp(hidden, shown,
                    Mathf.SmoothStep(0f, 1f, elapsed / duration));
                yield return null;
            }
            phoneRect.anchoredPosition = shown;
            phoneSlideRoutine = null;
        }

        private void SetPhoneStatus(string richText)
        {
            phoneStatusText.text = richText;
            if (diegetic != null) diegetic.SetStatus(richText);
        }

        void LateUpdate()
        {
            if (open && !closing) RefreshInput(); // keep the cursor blinking
        }

        // ---- Construction ----------------------------------------------------

        private static string Hex(Color c) => ColorUtility.ToHtmlStringRGB(c);

        private void Build()
        {
            var canvas = HudUI.Instance != null ? HudUI.Instance.Canvas.transform : null;
            card = UiKit.Panel(canvas, "TypingCard", 1f).gameObject;
            var rt = card.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(0, 40);
            rt.sizeDelta = new Vector2(960, 460);

            headerText = MakeText(card.transform, "Header", UiTheme.TextRole.H2, TextAnchor.UpperCenter);
            var hrt = headerText.rectTransform;
            hrt.anchorMin = new Vector2(0, 1); hrt.anchorMax = new Vector2(1, 1); hrt.pivot = new Vector2(0.5f, 1);
            hrt.sizeDelta = new Vector2(0, 50); hrt.anchoredPosition = new Vector2(0, -22);

            bodyText = MakeText(card.transform, "Body", UiTheme.TextRole.Body, TextAnchor.UpperLeft);
            bodyText.color = UiTheme.TextSecondary;
            bodyRect = bodyText.rectTransform;
            bodyRect.anchorMin = new Vector2(0, 0); bodyRect.anchorMax = new Vector2(1, 1);
            bodyRect.offsetMin = new Vector2(46, 190); bodyRect.offsetMax = new Vector2(-46, -84);

            // The typed answer sits in a Raised field with the 2 px Action focus outline.
            var field = new GameObject("InputField", typeof(RectTransform), typeof(Image));
            field.transform.SetParent(card.transform, false);
            field.GetComponent<Image>().color = UiTheme.Raised;
            field.GetComponent<Image>().raycastTarget = false;
            UiKit.Border(field, UiTheme.Action, 3f);
            var frt0 = (RectTransform)field.transform;
            frt0.anchorMin = new Vector2(0, 0); frt0.anchorMax = new Vector2(1, 0); frt0.pivot = new Vector2(0.5f, 0);
            frt0.sizeDelta = new Vector2(-92, 62); frt0.anchoredPosition = new Vector2(0, 118);

            inputLine = MakeText(field.transform, "Input", UiTheme.TextRole.Mono, TextAnchor.MiddleLeft);
            inputLine.fontSize = UiTheme.Size(UiTheme.TextRole.Body);
            var irt = inputLine.rectTransform;
            irt.anchorMin = Vector2.zero; irt.anchorMax = Vector2.one;
            irt.offsetMin = new Vector2(UiTheme.Unit * 1.5f, 0); irt.offsetMax = new Vector2(-UiTheme.Unit, 0);

            feedbackText = MakeText(card.transform, "Feedback", UiTheme.TextRole.Small, TextAnchor.MiddleCenter);
            feedbackRect = feedbackText.rectTransform;
            feedbackRect.anchorMin = new Vector2(0, 0); feedbackRect.anchorMax = new Vector2(1, 0); feedbackRect.pivot = new Vector2(0.5f, 0);
            feedbackRect.sizeDelta = new Vector2(-60, 92); feedbackRect.anchoredPosition = new Vector2(0, 14);

            BuildPhonePanel();

            card.SetActive(false);
        }

        private void BuildPhonePanel()
        {
            // The same device the in-world authenticator shows, standing just
            // off the card's right edge so it never covers the card.
            phoneRect = PhoneScreenUi.BuildDevice(card.transform, out phoneUi);
            phonePanel = phoneRect.gameObject;
            phonePanel.name = "SpartanAuthenticatorPhone";
            phoneRect.anchorMin = new Vector2(1f, 0.5f);
            phoneRect.anchorMax = new Vector2(1f, 0.5f);
            phoneRect.pivot = new Vector2(0f, 0.5f);
            phoneRect.anchoredPosition = PhoneShown;
            phoneCodeText = phoneUi.Code;
            phoneStatusText = phoneUi.Status;

            phonePanel.SetActive(false);
        }

        private static Text MakeText(Transform parent, string name, UiTheme.TextRole role, TextAnchor anchor)
        {
            Text t = UiKit.Label(parent, name, string.Empty, role, anchor);
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }
    }
}
