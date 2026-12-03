using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using Cyverse.Core;
using Cyverse.Level;

namespace Cyverse.UI
{
    /// <summary>HUD inventory card for the SOC-to-forensics evidence handoff.
    /// It is intentionally scoped to Levels 2 and 3: seeing a forensic disk
    /// image in the hub or the red-team simulation is both distracting and
    /// narratively misleading.</summary>
    public sealed class EvidenceInventoryPanel : MonoBehaviour
    {
        public static EvidenceInventoryPanel Instance { get; private set; }

        private GameObject panel;
        private TextMeshProUGUI body;
        private string lastJson;

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(this); return; }
            Instance = this;
        }

        public static EvidenceInventoryPanel Ensure(GameObject host)
        {
            if (!IsEvidenceLevel()) return null;
            if (Instance != null) return Instance;
            var found = FindObjectOfType<EvidenceInventoryPanel>();
            return found != null ? found : host.AddComponent<EvidenceInventoryPanel>();
        }

        public void RefreshNow()
        {
            if (!IsEvidenceLevel())
            {
                if (panel != null) panel.SetActive(false);
                return;
            }

            string json = PlayerPrefs.GetString(SocProgress.EvidenceJsonKey, "");
            lastJson = json;
            if (string.IsNullOrEmpty(json) || !SocProgress.TryGetEvidence(out var evidence))
            {
                if (panel != null) panel.SetActive(false);
                return;
            }

            if (panel == null) Build();
            body.text = $"<color=#{Hex(UiTheme.Info)}><b>EVIDENCE INVENTORY</b></color>\n" +
                        $"<color=#{Hex(UiTheme.Action)}>■</color>  " + evidence.inventoryItem + "\n" +
                        $"<size=18><color=#{Hex(UiTheme.TextSecondary)}>{evidence.computer} · collected {evidence.collectedAtUtc}</color></size>";
            panel.SetActive(!GameState.AnyMenuOpen);
        }

        void LateUpdate()
        {
            if (!IsEvidenceLevel())
            {
                if (panel != null) panel.SetActive(false);
                return;
            }

            string json = PlayerPrefs.GetString(SocProgress.EvidenceJsonKey, "");
            if (json != lastJson) RefreshNow();
            if (panel != null && !string.IsNullOrEmpty(json))
                panel.SetActive(!GameState.AnyMenuOpen);
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private static string Hex(Color c) => ColorUtility.ToHtmlStringRGB(c);

        private static bool IsEvidenceLevel()
        {
            string sceneName = SceneManager.GetActiveScene().name;
            return sceneName.IndexOf("Level2", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                   sceneName.IndexOf("Level3", System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void Build()
        {
            if (HudUI.Instance == null) return;
            panel = new GameObject("EvidenceInventory", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(HudUI.Instance.Canvas.transform, false);
            var rt = panel.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(1f, 0f);
            rt.anchoredPosition = new Vector2(-UiTheme.SafeMargin, UiTheme.SafeMargin);
            rt.sizeDelta = new Vector2(560f, 140f);
            HudUI.StylePanel(panel, Color.clear, HudUI.Accent); // Surface, hairline border

            var textGo = new GameObject("Body", typeof(RectTransform), typeof(TextMeshProUGUI));
            textGo.transform.SetParent(panel.transform, false);
            body = textGo.GetComponent<TextMeshProUGUI>();
            body.fontSize = UiTheme.Size(UiTheme.TextRole.Small);
            body.color = UiTheme.Text;
            body.alignment = TextAlignmentOptions.TopLeft;
            body.enableWordWrapping = true;
            var trt = body.rectTransform;
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(14f, 8f);
            trt.offsetMax = new Vector2(-12f, -12f);
        }
    }
}
