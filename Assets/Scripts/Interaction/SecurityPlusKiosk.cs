using UnityEngine;
using Cyverse.Audio;
using Cyverse.Level;
using Cyverse.UI;

namespace Cyverse.Interaction
{
    /// <summary>
    /// The physical Cybersecurity Workforce Knowledge Hub kiosk (the class
    /// keeps its old Security+ name). Purely a portal to
    /// UI.SecurityPlusTerminal — an optional study kiosk, not part of the
    /// level's review/scanner flow, so it never blocks completion.
    /// </summary>
    public class SecurityPlusKiosk : MonoBehaviour, IInteractable
    {
        public bool CanInteract => true;
        public string Prompt => "Cybersecurity Workforce Knowledge Hub";

        public const string ScreenTitle = "CYBERSECURITY\nWORKFORCE\nKNOWLEDGE HUB";
        public const string ScreenSubtitle = "NICE WORKFORCE\nSTUDY BANK";
        public const string SignText = ScreenTitle;

        void Awake() => NormalizeScreen();
        void OnValidate() => NormalizeScreen();

        private void NormalizeScreen()
        {
            Transform body = BuildKit.AlignKioskScreen(transform, "ScreenBody", "Screen");
            TextMesh[] labels = GetComponentsInChildren<TextMesh>(true);
            foreach (TextMesh label in labels)
            {
                // The old "SECURITY+" title is still matched for kiosks
                // built before the rename.
                if (!string.IsNullOrEmpty(label.text) &&
                    (label.text == ScreenTitle || label.text.StartsWith("SECURITY+")))
                    BuildKit.PlaceOnKioskScreen(label.transform, body, new Vector2(0f, 0.12f), 0.024f);
                else if (label.text == ScreenSubtitle || label.text == "NICE WORKFORCE STUDY BANK" || label.text == "NICE ROLE STUDY BANK")
                    BuildKit.PlaceOnKioskScreen(label.transform, body, new Vector2(0f, -0.28f), 0.024f);
            }
        }

        public void Interact(GameObject interactor)
        {
            if (SecurityPlusTerminal.Instance == null)
            {
                if (HudUI.Instance != null)
                    HudUI.Instance.ShowToast("Terminal offline.", new Color(1f, 0.55f, 0.4f));
                return;
            }
            if (Sfx.Instance != null) Sfx.Instance.PlayClick();
            SecurityPlusTerminal.Instance.Open();
        }

        // ---- Construction ----------------------------------------------------

        public static SecurityPlusKiosk Build(Vector3 pos, float rotY, Color accent)
        {
            var root = new GameObject("SecurityPlusKiosk");
            root.transform.position = pos;
            root.transform.rotation = Quaternion.Euler(0f, rotY, 0f);

            var bodyMat = BuildKit.MakeStandard(new Color(0.10f, 0.11f, 0.16f), 0.55f, 0.4f);
            BuildKit.SpawnLocal(PrimitiveType.Cube, "Pillar", root.transform,
                new Vector3(0f, 0.65f, 0f), Vector3.zero, new Vector3(0.55f, 1.3f, 0.4f), bodyMat, collider: true);

            BuildKit.SpawnLocal(PrimitiveType.Cube, "ScreenBody", root.transform,
                new Vector3(0f, 1.55f, 0f), new Vector3(35f, 0f, 0f), new Vector3(0.95f, 0.85f, 0.06f), bodyMat, collider: true);
            BuildKit.SpawnLocal(PrimitiveType.Quad, "Screen", root.transform,
                new Vector3(0f, 1.526f, -0.034f), new Vector3(35f, 0f, 0f), new Vector3(0.85f, 0.74f, 1f),
                BuildKit.MakeHologram(accent), collider: false);

            BuildKit.MakeLabel(root.transform, new Vector3(0f, 1.62f, -0.04f),
                ScreenTitle, new Color(0.95f, 0.92f, 1f), 0.013f)
                .transform.localRotation = Quaternion.Euler(35f, 0f, 0f);
            BuildKit.MakeLabel(root.transform, new Vector3(0f, 1.15f, -0.03f),
                ScreenSubtitle, new Color(0.72f, 0.58f, 1f), 0.011f,
                billboard: false, anchor: TextAnchor.MiddleCenter, style: FontStyle.Normal)
                .transform.localRotation = Quaternion.Euler(35f, 0f, 0f);

            BuildKit.MakeSign(root.transform, pos + new Vector3(0f, 2.7f, 0f), SignText, accent, 0.032f);

            // Aim helper: same reasoning as the other kiosks — the interact
            // ray leaves the camera near eye height and travels level, so a
            // squat pillar needs a taller trigger volume to be reliably aimable.
            BuildKit.AddAimCollider(root, height: 2.2f, width: 1.1f);

            var glow = new GameObject("KioskLight");
            glow.transform.SetParent(root.transform, false);
            glow.transform.localPosition = new Vector3(0f, 2.1f, -0.8f);
            var l = glow.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = accent;
            l.range = 6f;
            l.intensity = 1.8f;

            var kiosk = root.AddComponent<SecurityPlusKiosk>();
            kiosk.NormalizeScreen();
            return kiosk;
        }
    }
}
