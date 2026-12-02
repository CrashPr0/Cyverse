using System;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.UI;
using Cyverse.Core;

namespace Cyverse.UI
{
    /// <summary>
    /// Certificate for finishing the whole game, offered only on the
    /// results card of the last story level once Levels 1-4 are all complete
    /// ([C] or the button). Names the player's callsign, the program, the
    /// final mission's score and rating, and today's date. Drawn on the HUD
    /// canvas like the results card. In the browser it can be saved as a PNG
    /// ([S] or the button); it is a training keepsake, not a credential.
    /// </summary>
    public sealed class CertificateCard
    {
        // The sheet is a printed keepsake (cream paper, navy and gold ink) that the
        // player can save as a picture, so it keeps its own document colours
        // instead of the screen theme's. Everything around it uses UiTheme.
        private static readonly Color Paper = new Color(0.97f, 0.95f, 0.89f, 1f);
        private static readonly Color InkDark = new Color(0.10f, 0.13f, 0.18f, 1f);
        private static readonly Color InkSoft = new Color(0.30f, 0.34f, 0.40f, 1f);
        private static readonly Color Gold = new Color(0.78f, 0.58f, 0.16f, 1f);
        private static readonly Color GoldInk = new Color(0.48f, 0.33f, 0.04f, 1f); // gold text, readable on paper
        private static readonly Color Navy = new Color(0.08f, 0.17f, 0.32f, 1f);

        private GameObject root;
        private RectTransform sheet;
        private Text recipient, scoreLine, dateLine;

        public bool IsOpen => root != null && root.activeSelf;

        /// <summary>Raised by the Save button; the owner captures the frame.</summary>
        public Action SaveRequested;

        /// <summary>File name for the saved picture, from the callsign.</summary>
        public static string FileName =>
            "cyverse-certificate-" + Regex.Replace(PlayerIdentity.Callsign ?? "", "[^A-Za-z0-9]", "") + ".png";

        public const string ProgramName = "the CyVerse Security Training Program";
        public const string ProgramLevels =
            "Identity & Access Management  ·  Cyber Defense  ·  Digital Forensics  ·  Cyber Attack";

        /// <summary>True when this results card ends the whole game: the
        /// final story level (Level 4, normal or Hard) with every story level
        /// complete. Earlier levels never offer a certificate.</summary>
        public static bool EarnedBy(string headerText, int completedStoryLevels) =>
            completedStoryLevels >= 4 && Regex.IsMatch(headerText ?? "", @"\bLEVEL\s+4\b");

        public void Show(Transform canvas, int score, int parScore, string grade, string rank)
        {
            if (root == null) Build(canvas);
            recipient.text = PlayerIdentity.Callsign;
            scoreLine.text = $"Final mission score  <b>{score:N0}</b>  /  {parScore:N0} par      Rating  <b>{grade}</b>  ·  {rank}";
            dateLine.text = DateTime.Now.ToString("MMMM d, yyyy");
            root.transform.SetAsLastSibling();
            root.SetActive(true);
            UiMotion.PanelIn(root, sheet, 0.95f);
        }

        public void Hide()
        {
            // The Esc that closes the certificate must not also open settings
            // later this frame.
            if (IsOpen) GameState.MenuTransitionFrame = Time.frameCount;
            if (root != null) root.SetActive(false);
        }

        private void Build(Transform canvas)
        {
            ModalSession.EnsureEventSystem();
            root = new GameObject("CertificateOverlay", typeof(RectTransform), typeof(Image));
            root.transform.SetParent(canvas, false);
            var rrt = (RectTransform)root.transform;
            rrt.anchorMin = Vector2.zero; rrt.anchorMax = Vector2.one;
            rrt.offsetMin = rrt.offsetMax = Vector2.zero;
            Color dim = UiTheme.Ground;
            dim.a = UiTheme.DimAlpha;
            root.GetComponent<Image>().color = dim;

            sheet = Box("Certificate", root.transform, Gold, Vector2.zero, new Vector2(1120f, 760f));
            sheet.anchoredPosition = new Vector2(0f, 20f);
            Box("Paper", sheet, Paper, Vector2.zero, new Vector2(1104f, 744f));
            Frame(sheet, new Vector2(1060f, 700f), Navy, 3f);
            Frame(sheet, new Vector2(1044f, 684f), Gold, 1.5f);

            Label(sheet, "Academy", "C Y V E R S E   S E C U R I T Y   A C A D E M Y", 20, GoldInk, 300f, UiTheme.TextRole.BodyStrong);
            Label(sheet, "Title", "Certificate of Completion", 62, Navy, 225f, UiTheme.TextRole.H1);
            Box("TitleRule", sheet, Gold, new Vector2(0f, 178f), new Vector2(420f, 3f));
            Label(sheet, "Certifies", "This certifies that", 24, InkSoft, 128f, UiTheme.TextRole.Body, true);
            recipient = Label(sheet, "Recipient", "", 54, InkDark, 66f, UiTheme.TextRole.H1);
            Box("NameRule", sheet, InkSoft, new Vector2(0f, 30f), new Vector2(560f, 1.5f));
            Label(sheet, "Completed", "has successfully completed", 24, InkSoft, -6f, UiTheme.TextRole.Body, true);
            Label(sheet, "Program", ProgramName, 38, Navy, -56f, UiTheme.TextRole.H1);
            Label(sheet, "Levels", ProgramLevels, 19, InkSoft, -100f, UiTheme.TextRole.Body);
            scoreLine = Label(sheet, "Score", "", 21, InkDark, -140f, UiTheme.TextRole.Body);

            // Date on the left, signature on the right, seal between them.
            dateLine = Signature(sheet, "Date", -300f, "Date");
            Signature(sheet, "Signed", 300f, "CyVerse Training Lead").text = "<i>CyVerse Training</i>";
            Image seal = PhoneScreenUi.RoundedImage("Seal", sheet, Gold, 60f); // a round wax seal, not a box
            seal.rectTransform.sizeDelta = new Vector2(120f, 120f);
            seal.rectTransform.anchoredPosition = new Vector2(0f, -240f);
            Image sealInner = PhoneScreenUi.RoundedImage("SealInner", seal.rectTransform, Navy, 52f);
            sealInner.rectTransform.sizeDelta = new Vector2(104f, 104f);
            Text sealText = Label(seal.rectTransform, "SealText", "CYVERSE\nTRAINING", 18, Gold, 0f, UiTheme.TextRole.BodyStrong);
            sealText.rectTransform.sizeDelta = new Vector2(104f, 60f);

            Label(sheet, "Prototype",
                "Training certificate  ·  not an official credential", 18, InkSoft, -322f, UiTheme.TextRole.Body, true);

            // Close is the main button when Save is not offered (desktop builds).
            bool canSave = CanvasImage.Supported;
            Button close = UiKit.MakeButton(root.transform, "Close", "C", !canSave);
            Place(close, new Vector2(canSave ? 180f : 0f, -420f));
            close.onClick.AddListener(Hide);
            UiMotion.AddPress(close);

            // Saving goes through the browser, so it is only offered there.
            if (canSave)
            {
                Button save = UiKit.MakeButton(root.transform, "Save image", "S", true);
                Place(save, new Vector2(-180f, -420f));
                save.onClick.AddListener(() => SaveRequested?.Invoke());
                UiMotion.AddPress(save);
            }

            root.SetActive(false);
        }

        private static RectTransform Box(string name, Transform parent, Color color, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = size;
            rt.anchoredPosition = pos;
            return rt;
        }

        /// <summary>A thin rectangular rule of the given size (four bars).</summary>
        private static void Frame(Transform parent, Vector2 size, Color color, float width)
        {
            float hx = size.x * 0.5f, hy = size.y * 0.5f;
            Box("FrameTop", parent, color, new Vector2(0f, hy), new Vector2(size.x, width));
            Box("FrameBottom", parent, color, new Vector2(0f, -hy), new Vector2(size.x, width));
            Box("FrameLeft", parent, color, new Vector2(-hx, 0f), new Vector2(width, size.y));
            Box("FrameRight", parent, color, new Vector2(hx, 0f), new Vector2(width, size.y));
        }

        private static Text Label(Transform parent, string name, string text, int size, Color color,
            float y, UiTheme.TextRole role, bool italic = false)
        {
            Text t = UiKit.Label(parent, name, text, role, TextAnchor.MiddleCenter);
            t.fontSize = size;
            t.color = color;
            if (italic) t.fontStyle = FontStyle.Italic;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            var rt = t.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(960f, size * 1.4f);
            rt.anchoredPosition = new Vector2(0f, y);
            return t;
        }

        /// <summary>A value over a rule with a caption under it.</summary>
        private static Text Signature(Transform parent, string name, float x, string caption)
        {
            Text value = Label(parent, name, "", 24, InkDark, -222f, UiTheme.TextRole.Body);
            value.rectTransform.sizeDelta = new Vector2(300f, 34f);
            value.rectTransform.anchoredPosition = new Vector2(x, -222f);
            Box(name + "Rule", parent, InkSoft, new Vector2(x, -244f), new Vector2(260f, 1.5f));
            Text cap = Label(parent, name + "Caption", caption, 18, InkSoft, -264f, UiTheme.TextRole.Body);
            cap.rectTransform.sizeDelta = new Vector2(300f, 26f);
            cap.rectTransform.anchoredPosition = new Vector2(x, -264f);
            return value;
        }

        private static void Place(Button button, Vector2 pos)
        {
            var rt = (RectTransform)button.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(340f, 66f);
            rt.anchoredPosition = pos;
        }
    }
}
