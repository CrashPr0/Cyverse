using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Cyverse.Core;
using Cyverse.Settings;
using Cyverse.UI;

namespace Cyverse.Dialogue
{
    /// <summary>
    /// One spoken / captioned beat. The audio clip is optional so the game is
    /// fully playable with captions only until real voiceover is recorded.
    /// </summary>
    [Serializable]
    public class DialogueLine
    {
        public string speaker;
        [TextArea] public string text;
        public AudioClip clip;
        public float minDuration = 3f;

        public DialogueLine(string speaker, string text, AudioClip clip = null, float minDuration = 3f)
        {
            this.speaker = speaker;
            this.text = text;
            this.clip = clip;
            this.minDuration = minDuration;
        }
    }

    /// <summary>
    /// Plays an ordered list of <see cref="DialogueLine"/>s: shows the caption,
    /// plays optional voiceover, and waits for the line's minimum time (or until
    /// the player presses the advance key) before moving on.
    /// </summary>
    public class DialogueManager : MonoBehaviour
    {
        public static DialogueManager Instance { get; private set; }

        public KeyCode advanceKey = KeyCode.Space;

        [Tooltip("Typewriter reveal speed; 0 disables (instant text).")]
        public float charsPerSecond = 45f;

        // Browser TTS state: set true when a line is handed to the Web Speech
        // API, cleared by OnTtsEnd (SendMessage from the .jslib) or a skip.
        private bool ttsPending;

        /// <summary>Called from WebSpeech.jslib when the browser finishes speaking.</summary>
        public void OnTtsEnd(string _)
        {
            ttsPending = false;
        }

        private static float PitchFor(string speaker)
        {
            switch (speaker)
            {
                case "Security Guard": return 0.85f; // lower, authoritative
                case "System": return 1.05f;         // a touch brighter, not shrill
                default: return 1.0f;
            }
        }

        /// <summary>Short breath after a recorded line before the next one.</summary>
        public const float ClipTailPause = 0.35f;

        /// <summary>Seconds a fully shown caption with no recorded clip stays
        /// up before advancing on its own: about 18 characters a second plus a
        /// moment to look up. Rich-text tags are not counted.</summary>
        public static float ReadingHold(string body)
        {
            if (string.IsNullOrEmpty(body)) return 1.5f;
            int visible = 0;
            bool inTag = false;
            foreach (char c in body)
            {
                if (c == '<') inTag = true;
                else if (c == '>' && inTag) inTag = false;
                else if (!inTag) visible++;
            }
            return 1.5f + visible / 18f;
        }

        private AudioSource voice;
        private Coroutine running;

        /// <summary>Raised as each line begins, before its audio starts — lets a
        /// speaker on screen animate the line that is actually playing.</summary>
        public event Action<DialogueLine> LineStarted;

        /// <summary>The recorded clip being voiced right now, or null.</summary>
        public AudioClip SpeakingClip => voice != null && voice.isPlaying ? voice.clip : null;

        /// <summary>A sequence is on screen.</summary>
        public bool IsPlaying => running != null;

        /// <summary>End the current sequence immediately, without its
        /// completion callback (used by automated playthroughs).</summary>
        public void Stop()
        {
            if (running != null) StopCoroutine(running);
            running = null;
            if (voice != null) voice.Stop();
            Cyverse.Audio.Speech.Cancel();
            ttsPending = false;
            if (HudUI.Instance != null) HudUI.Instance.HideCaption();
            GameState.DialogueActive = false;
            GameState.ConversationPlaying = false;
            GameState.DialogueAllowsLook = false;
        }

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(this); return; }
            Instance = this;

            voice = gameObject.AddComponent<AudioSource>();
            voice.playOnAwake = false;
            voice.spatialBlend = 0f; // 2D narration
        }

        /// <summary>Play a sequence; <paramref name="onComplete"/> fires when it ends.</summary>
        public void Play(List<DialogueLine> lines, Action onComplete = null, bool allowLook = false)
        {
            if (running != null) StopCoroutine(running);
            Cyverse.Audio.Speech.Cancel(); // a restarted sequence must not talk over itself
            ttsPending = false;
            GameState.DialogueAllowsLook = allowLook;
            running = StartCoroutine(Run(lines, onComplete));
        }

        private bool skipRequested;

        /// <summary>Tab skips the rest of the conversation. The sequence still
        /// ends normally (its completion callback runs), so skipping never
        /// strands a level step; the objective line and task list keep the
        /// instructions. Survey testers asked for skippable tutorials.</summary>
        private bool SkipPressed()
        {
            if (skipRequested) return true;
            if (GameState.MenuOpen || !GameInput.CancelDown) return false;
            skipRequested = true;
            return true;
        }

        private IEnumerator Run(List<DialogueLine> lines, Action onComplete)
        {
            GameState.DialogueActive = true;
            GameState.ConversationPlaying = true;
            skipRequested = false;

            if (lines != null)
            {
                foreach (DialogueLine line in lines)
                {
                    if (skipRequested) break;
                    // The speaker header is always shown whole; only the body is
                    // typed out, so rich-text tags are never cut mid-tag.
                    string header = string.IsNullOrEmpty(line.speaker)
                        ? string.Empty
                        : $"<b><color=#5BC8FF>{line.speaker}</color></b>\n";
                    string body = line.text ?? string.Empty;

                    LineStarted?.Invoke(line);

                    float voiceVol = AccessibilitySettings.Instance != null
                        ? AccessibilitySettings.Instance.VoiceVolume
                        : 1f;

                    bool usedTts = false;
                    bool narrate = AccessibilitySettings.Instance == null || AccessibilitySettings.Instance.NarrationOn;
                    bool canReplay = narrate && (line.clip != null ||
                        (Cyverse.Audio.Speech.Available && AccessibilitySettings.Instance != null &&
                         AccessibilitySettings.Instance.TtsEnabled));
                    if (HudUI.Instance != null) HudUI.Instance.SetReplayHint(canReplay);
                    if (!narrate)
                    {
                        // Narration is off: captions only.
                    }
                    else if (line.clip != null)
                    {
                        voice.volume = voiceVol;
                        voice.clip = line.clip;
                        voice.Play();
                    }
                    else if (Cyverse.Audio.Speech.Available &&
                             AccessibilitySettings.Instance != null && AccessibilitySettings.Instance.TtsEnabled)
                    {
                        // No recorded clip — let the browser read the line aloud.
                        Cyverse.Audio.Speech.Speak(body, AccessibilitySettings.Instance != null ? AccessibilitySettings.Instance.VoiceRate : 1f, PitchFor(line.speaker), voiceVol);
                        ttsPending = true;
                        usedTts = true;
                    }

                    // If the browser's end event never arrives, stop waiting on
                    // TTS after a generous reading-speed estimate.
                    float ttsBudget = 1.5f + body.Length / 11f;

                    float totalElapsed = 0f;

                    // Typewriter reveal; the advance key completes it instantly.
                    if (!AccessibilitySettings.ReduceMotion && charsPerSecond > 0f)
                    {
                        float shown = 0f;
                        while (shown < body.Length)
                        {
                            shown += charsPerSecond * Time.deltaTime;
                            totalElapsed += Time.deltaTime;
                            if (HudUI.Instance != null)
                                HudUI.Instance.ShowCaption(
                                    header + body.Substring(0, Mathf.Min((int)shown, body.Length)));
                            if (Input.GetKeyDown(advanceKey)) break;
                            if (SkipPressed()) break;
                            yield return null;
                        }
                    }

                    if (skipRequested) { voice.Stop(); Cyverse.Audio.Speech.Cancel(); ttsPending = false; break; }
                    if (HudUI.Instance != null) HudUI.Instance.ShowCaption(header + body);
                    yield return null; // the reveal-completing press must not also advance

                    // minDuration is how long the FULLY REVEALED text should hold
                    // before advancing. It must not share a clock with the
                    // typewriter above — a long line could take longer to type
                    // out than minDuration, which previously meant the wait-loop's
                    // elapsed check was already satisfied the instant the last
                    // character appeared, advancing with zero time to actually
                    // read it. totalElapsed keeps running (for the TTS timeout,
                    // which is measured from when speech started); holdElapsed is
                    // a fresh clock for the reading pause.
                    float holdElapsed = 0f;
                    bool voiced = narrate && line.clip != null;
                    // A recorded line holds until its clip has finished,
                    // timed from when the clip started (with the typewriter),
                    // not from the end of typing: timing it from the end of
                    // typing left a silent gap as long as the typing after
                    // every recorded line. A caption with no recording holds
                    // long enough to read it: long kiosk lines used to leave
                    // after the 3 s minimum. Space still advances and Tab
                    // still skips.
                    float minWait = voiced
                        ? line.minDuration
                        : Mathf.Max(line.minDuration, ReadingHold(body));
                    float clipEnd = voiced ? line.clip.length + ClipTailPause : 0f;
                    while (true)
                    {
                        // R plays the line's voice again (recorded clip or browser voice).
                        if (canReplay && Input.GetKeyDown(KeyCode.R))
                        {
                            Cyverse.Audio.Speech.Cancel();
                            if (line.clip != null) { voice.Stop(); voice.volume = voiceVol; voice.clip = line.clip; voice.Play(); }
                            else
                            {
                                Cyverse.Audio.Speech.Speak(body, AccessibilitySettings.Instance.VoiceRate,
                                    PitchFor(line.speaker), voiceVol);
                                ttsPending = true; usedTts = true; totalElapsed = 0f;
                            }
                        }
                        holdElapsed += Time.deltaTime;
                        totalElapsed += Time.deltaTime;
                        bool audioDone = !narrate || line.clip == null || !voice.isPlaying;
                        bool ttsDone = !usedTts || !ttsPending || totalElapsed >= ttsBudget;

                        if (Input.GetKeyDown(advanceKey) || SkipPressed())
                        {
                            voice.Stop();
                            Cyverse.Audio.Speech.Cancel();
                            ttsPending = false;
                            break;
                        }
                        bool clipTimeDone = !voiced || totalElapsed >= clipEnd;
                        if (holdElapsed >= minWait && audioDone && clipTimeDone && ttsDone) break;
                        yield return null;
                    }
                    Cyverse.Audio.Speech.Cancel(); // budget-exceeded stragglers
                    ttsPending = false;

                    yield return null; // tiny gap so the advance press isn't double-counted
                }
            }

            if (HudUI.Instance != null) { HudUI.Instance.HideCaption(); HudUI.Instance.SetReplayHint(false); }
            GameState.DialogueActive = false;
            GameState.ConversationPlaying = false;
            GameState.DialogueAllowsLook = false;
            running = null;
            onComplete?.Invoke();
        }
    }
}
