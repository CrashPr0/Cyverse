using System;
using System.Collections.Generic;
using UnityEngine;
using Cyverse.Audio;
using Cyverse.Core;
using Cyverse.Dialogue;
using Cyverse.Interaction;
using Cyverse.Quiz;

namespace Cyverse.Level
{
    /// <summary>
    /// Configures a station from a serialized topic and drives its review loop:
    /// dialogue → knowledge-check question → points + completion feedback.
    /// Living on the station GameObject (instead of in the bootstrap) means
    /// hand-built / editor-authored scenes work the same as the runtime
    /// procedural scene: pick a topic in the Inspector and it loads its content.
    /// </summary>
    [RequireComponent(typeof(InteractableStation))]
    public class StationSetup : MonoBehaviour
    {
        // Shared across every level so Quiz/Glossary/Station plumbing needs no
        // per-level duplication — Level 0 uses IAM/CIA/NICE, Level 1 (Cyber
        // Defense) uses SIEM/EDR/INCIDENT. Extend here for future levels.
        public enum Topic { IAM, CIA, NICE, SIEM, EDR, INCIDENT }

        public Topic topic = Topic.IAM;
        public string prompt = "Inspect";

        [Tooltip("Points for completing this station's review (quiz points are separate).")]
        public int reviewPoints = 50;

        [Tooltip("Enabled when the station is reviewed (the green checkmark).")]
        public GameObject reviewedMark;

        [Tooltip("Dimmed to a calmer level once reviewed.")]
        public Light stationLight;
        public float completedLightIntensity = 1.2f;

        /// <summary>True once dialogue AND the knowledge check are done.</summary>
        public bool IsReviewed { get; private set; }

        // Optional runtime overrides. Delegates are intentionally not the only
        // source of level wiring because Unity cannot serialize them into an
        // editor-built scene; the topic-based fallbacks below keep saved scenes
        // functional after a domain reload and in player builds.
        [NonSerialized] public Func<List<DialogueLine>> contentProvider;
        [NonSerialized] public Func<QuizQuestion> quizProvider;
        [NonSerialized] public Action onReviewed;

        public const string NiceSignText = "NICE WORKFORCE ROLES";
        public const string NicePrompt = "Inspect the NICE Workforce Roles Board";

        void Awake()
        {
            if (topic == Topic.NICE) RelabelSavedNiceStation();
        }

        /// <summary>Saved Level 0 scenes still carry the old "NICE ROLES"
        /// sign and prompt. Relabel them at load (Awake, before the sign is
        /// mounted on its plate) without editing the scene; the GameObject
        /// name is left as it is.</summary>
        private void RelabelSavedNiceStation()
        {
            if (prompt == "Inspect the NICE Roles Board") prompt = NicePrompt;
            foreach (Transform child in GetComponentsInChildren<Transform>(true))
            {
                if (!child.name.StartsWith("Sign_")) continue;
                var tmp = child.GetComponent<TMPro.TMP_Text>();
                if (tmp != null && tmp.text == "NICE ROLES") tmp.text = NiceSignText;
                var mesh = child.GetComponent<TextMesh>();
                if (mesh != null && mesh.text == "NICE ROLES")
                {
                    mesh.text = NiceSignText;
                    // Twice the letters: keep the sign about as wide as its neighbours.
                    mesh.characterSize *= 0.7f;
                }
            }
        }

        void Start()
        {
            var station = GetComponent<InteractableStation>();
            station.Configure(topic.ToString().ToLower(), prompt, Content());
            station.Completed += OnDialogueDone;
            if (reviewedMark != null) reviewedMark.SetActive(false);
        }

        private void OnDialogueDone(InteractableStation station)
        {
            var question = quizProvider != null ? quizProvider() : QuizForTopic();
            if (QuizSystem.Instance != null)
                QuizSystem.Instance.Ask(question, OnQuizAnswered);
            else
                OnQuizAnswered(true); // no quiz system in scene — skip the check
        }

        private void OnQuizAnswered(bool correct)
        {
            if (IsReviewed) return;
            IsReviewed = true;

            ScoreSystem.Add(reviewPoints);
            if (reviewedMark != null) reviewedMark.SetActive(true);
            if (Sfx.Instance != null) Sfx.Instance.PlayConfirm();
            if (stationLight != null) stationLight.intensity = completedLightIntensity;
            BurstFX.SpawnAbove(transform, new Color(0.30f, 1f, 0.45f), 26, minimumHeight: 2.1f);

            int newTerms = GlossaryProgress.UnlockTopic(topic);
            if (newTerms > 0 && UI.HudUI.Instance != null)
            {
                string label = newTerms == 1 ? "entry" : "entries";
                UI.HudUI.Instance.ShowToast(
                    $"+{newTerms} Glossary {label} unlocked  [G]", new Color(0.90f, 0.66f, 0.14f));
            }

            if (onReviewed != null)
                onReviewed();
            else if (IsCyberDefenseTopic(topic) && Level1Manager.Instance != null)
                Level1Manager.Instance.NotifyStationReviewed();
            else if (Level0Manager.Instance != null)
                Level0Manager.Instance.NotifyStationReviewed();
        }

        private List<DialogueLine> Content()
        {
            if (contentProvider != null) return contentProvider();

            switch (topic)
            {
                case Topic.IAM: return Level0Content.IAM();
                case Topic.CIA: return Level0Content.CIA();
                case Topic.NICE: return Level0Content.Nice();
                case Topic.SIEM: return Level1Content.Siem();
                case Topic.EDR: return Level1Content.Edr();
                case Topic.INCIDENT: return Level1Content.Incident();
                default:
                    Debug.LogWarning($"StationSetup: no contentProvider set for topic {topic} " +
                                      "and it has no built-in fallback — showing no dialogue.");
                    return new List<DialogueLine>();
            }
        }

        private QuizQuestion QuizForTopic()
        {
            return IsCyberDefenseTopic(topic)
                ? Level1Quiz.For(topic)
                : Level0Quiz.For(topic);
        }

        private static bool IsCyberDefenseTopic(Topic value)
        {
            return value == Topic.SIEM || value == Topic.EDR || value == Topic.INCIDENT;
        }
    }
}
