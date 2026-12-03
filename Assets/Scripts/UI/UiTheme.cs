using UnityEngine;
using UnityEngine.UI;

namespace Cyverse.UI
{
    /// <summary>
    /// The Signal look in one place: colour tokens, the type scale, the UI
    /// fonts and the layout grid. Screens take colours, sizes and fonts from
    /// here instead of writing their own, so the whole game stays consistent
    /// and every text and background pair keeps its contrast.
    /// </summary>
    public static class UiTheme
    {
        // Colours. Hex values come from the Signal design spec.
        public static readonly Color Ground = Hex(0x070B14);
        public static readonly Color Surface = Hex(0x0E1626);
        public static readonly Color Raised = Hex(0x152036);
        public static readonly Color Hairline = Hex(0x24324D);
        public static readonly Color KeyBorder = Hex(0x3A4B6B);
        public static readonly Color Text = Hex(0xEEF2F8);
        public static readonly Color TextSecondary = Hex(0xA9B6CA);
        public static readonly Color TextTertiary = Hex(0x8391A8);
        public static readonly Color Action = Hex(0xF5B841);
        public static readonly Color OnAction = Hex(0x1A1205);
        public static readonly Color Info = Hex(0x59C3FF);
        public static readonly Color Correct = Hex(0x45D48F);
        public static readonly Color Wrong = Hex(0xFF8A7A);

        private static readonly string CorrectHex = "#" + ColorUtility.ToHtmlStringRGB(Correct);
        private static readonly string WrongHex = "#" + ColorUtility.ToHtmlStringRGB(Wrong);

        public static string OutcomeText(string text, bool correct) =>
            $"<color={(correct ? CorrectHex : WrongHex)}>{text}</color>";

        private static readonly Color[] LevelTags =
        {
            Hex(0x9CC5FF), Hex(0xFFB4A1), Hex(0x8BE8B9), Hex(0xFFC58F),
        };

        /// <summary>Opacity of a panel over the 3D scene.</summary>
        public const float PanelAlpha = 0.92f;

        /// <summary>Opacity of the dimmer behind a modal.</summary>
        public const float DimAlpha = 0.72f;

        /// <summary>Space kept clear at the screen edge, in canvas units.</summary>
        public const float SafeMargin = 72f;

        /// <summary>One grid step, in canvas units.</summary>
        public const float Unit = 12f;

        /// <summary>The colour of a level's label (levels 1 to 4). Labels only,
        /// never body text. Any other level gets the secondary text colour.</summary>
        public static Color LevelTag(int level) =>
            level >= 1 && level <= LevelTags.Length ? LevelTags[level - 1] : TextSecondary;

        public enum TextRole { Display, H1, H2, Body, BodyStrong, Small, Label, Mono }

        /// <summary>Font size of a role, in canvas units at 1080p.</summary>
        public static int Size(TextRole role)
        {
            switch (role)
            {
                case TextRole.Display: return 72;
                case TextRole.H1: return 48;
                case TextRole.H2: return 36;
                case TextRole.Small: return 22;
                case TextRole.Label: return 18;
                case TextRole.Mono: return 22;
                default: return 28; // Body, BodyStrong
            }
        }

        private static Font heading, body, bodyStrong, mono;

        /// <summary>The font of a role. Falls back to the HUD font if a UI font
        /// file is ever missing, so text still draws.</summary>
        public static Font FontFor(TextRole role)
        {
            switch (role)
            {
                case TextRole.Display:
                case TextRole.H1:
                case TextRole.H2:
                    return Load(ref heading, "CyverseUI-Heading");
                case TextRole.BodyStrong:
                case TextRole.Label:
                    return Load(ref bodyStrong, "CyverseUI-BodyStrong");
                case TextRole.Mono:
                    return Load(ref mono, "CyverseUI-Mono");
                default:
                    return Load(ref body, "CyverseUI-Body");
            }
        }

        private static Font Load(ref Font cache, string file)
        {
            if (cache == null) cache = Resources.Load<Font>("Fonts/" + file);
            return cache != null ? cache : HudUI.LoadFont();
        }

        /// <summary>Apply a role's font, size and colour to a Text. The colour
        /// defaults to Text (TextSecondary for Label).</summary>
        public static void Style(Text t, TextRole role, Color? color = null)
        {
            t.font = FontFor(role);
            t.fontSize = Size(role);
            t.color = color ?? (role == TextRole.Label ? TextSecondary : Text);
            t.lineSpacing = 1.1f;
            t.supportRichText = true;
        }

        /// <summary>WCAG 2 contrast ratio between two colours, 1 to 21.</summary>
        public static float ContrastRatio(Color a, Color b)
        {
            float la = Luminance(a), lb = Luminance(b);
            float hi = Mathf.Max(la, lb), lo = Mathf.Min(la, lb);
            return (hi + 0.05f) / (lo + 0.05f);
        }

        private static float Luminance(Color c) =>
            0.2126f * Linear(c.r) + 0.7152f * Linear(c.g) + 0.0722f * Linear(c.b);

        private static float Linear(float v) =>
            v <= 0.03928f ? v / 12.92f : Mathf.Pow((v + 0.055f) / 1.055f, 2.4f);

        private static Color Hex(int rgb) =>
            new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
    }
}
