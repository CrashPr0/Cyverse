using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Cyverse.Core
{
    /// <summary>
    /// Small, serverless playtest flight recorder. It deliberately stores only
    /// gameplay telemetry (not the player's callsign or form answers): scene
    /// transitions, objectives, interaction attempts, score changes, results,
    /// and runtime errors. Editor and development builds also print every
    /// event as a JSON log line; release builds keep them in local storage.
    /// </summary>
    public sealed class PlaytestMetrics : MonoBehaviour
    {
        public const string PrefsKey = "cv_playtest_metrics_json";
        public const string FileName = "cyverse-playtest-metrics.jsonl";
        private const int MaxEvents = 256;

        [Serializable]
        public sealed class MetricEvent
        {
            public string sessionId;
            /// <summary>Which playthrough of this page session the event
            /// belongs to: 1 at load, +1 at each Settings → Start Over, so
            /// participants who share one browser tab stay separable.</summary>
            public int playthrough;
            /// <summary>Wall-clock time of the event (UTC, ISO 8601).</summary>
            public string utc;
            public string eventName;
            public string scene;
            public float seconds;
            public string detail;
        }

        [Serializable]
        private sealed class MetricEnvelope
        {
            public string sessionId;
            public string build;
            public MetricEvent[] events;
        }

        public static PlaytestMetrics Instance { get; private set; }
        public string SessionId { get; private set; }
        /// <summary>1 at load; Start Over moves to the next playthrough.</summary>
        public int Playthrough { get; private set; } = 1;
        public int EventCount => events.Count;

        /// <summary>Whether each event is also printed to the console: in the
        /// editor and development builds only, not in release builds.</summary>
        public static bool EchoToConsole => Debug.isDebugBuild;
        public string StoragePath => Path.Combine(Application.persistentDataPath, FileName);

        private readonly List<MetricEvent> events = new List<MetricEvent>(MaxEvents);
        private float sessionStart;
        private bool shuttingDown;
        private bool persistenceWarningShown;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Bootstrap()
        {
            Ensure();
        }

        public static PlaytestMetrics Ensure()
        {
            if (Instance != null) return Instance;

            var go = new GameObject("PlaytestMetrics");
            Instance = go.AddComponent<PlaytestMetrics>();
            DontDestroyOnLoad(go);
            return Instance;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);
            sessionStart = Time.realtimeSinceStartup;
            SessionId = BuildSessionId();

            SceneManager.sceneLoaded += OnSceneLoaded;
            Application.logMessageReceived += OnLogMessage;
            Application.quitting += OnQuitting;

            RecordInternal("session_start", "build=" + Application.version);
        }

        private void OnDestroy()
        {
            if (Instance != this) return;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            Application.logMessageReceived -= OnLogMessage;
            Application.quitting -= OnQuitting;
            FlushPrefs();
            Instance = null;
        }

        private void OnQuitting()
        {
            if (shuttingDown) return;
            shuttingDown = true;
            RecordInternal("session_end", "events=" + events.Count);
            FlushPrefs();
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            RecordInternal("scene_loaded", scene.name + "|mode=" + mode);
        }

        private void OnLogMessage(string message, string stackTrace, LogType type)
        {
            if (shuttingDown || message.StartsWith("[PLAYTEST_METRIC]", StringComparison.Ordinal))
                return;
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert)
                return;

            string detail = type + ": " + Compact(message, 360);
            if (!string.IsNullOrEmpty(stackTrace))
                detail += " | " + Compact(stackTrace, 360);
            RecordInternal("runtime_error", detail);
        }

        public static void Record(string eventName, string detail = null)
        {
            Ensure().RecordInternal(eventName, detail);
        }

        public static void RecordInteraction(string targetType, string prompt)
        {
            Record("interaction", "target=" + Compact(targetType, 80) +
                ";prompt=" + Compact(prompt, 180));
        }

        public static void RecordObjective(string objective)
        {
            Record("objective", Compact(objective, 240));
        }

        /// <summary>One answer to a question or choice, for the study's
        /// learning analysis: what kind of question, whether it was right,
        /// how long the player took, the question and the option picked
        /// (its text, since options are shuffled).</summary>
        public static void RecordAnswer(string kind, bool correct, float seconds, string question, string chosen)
        {
            Record("answer", "kind=" + Compact(kind, 40) + ";correct=" + (correct ? 1 : 0) +
                ";secs=" + Mathf.Max(0f, seconds).ToString("F1", System.Globalization.CultureInfo.InvariantCulture) +
                ";q=" + Compact(question, 160) + ";chose=" + Compact(chosen, 120));
        }

        /// <summary>How an arcade round ended (Level 4).</summary>
        public static void RecordArcadeResult(string round, bool won, bool skipped, bool practice, int tickets)
        {
            Record("arcade_result", "round=" + Compact(round, 40) + ";won=" + (won ? 1 : 0) +
                ";skipped=" + (skipped ? 1 : 0) + ";practice=" + (practice ? 1 : 0) + ";tickets=" + tickets);
        }

        public static void RecordScore(int delta, int total)
        {
            Record("score", "delta=" + delta + ";total=" + total);
        }

        public static void RecordResult(string header, int score, int quizCorrect,
            int quizTotal, float seconds)
        {
            Record("level_result", "header=" + Compact(header, 100) +
                ";score=" + score + ";quiz=" + quizCorrect + "/" + quizTotal +
                ";duration=" + seconds.ToString("F1", System.Globalization.CultureInfo.InvariantCulture));
        }

        public string ExportJson()
        {
            return JsonUtility.ToJson(new MetricEnvelope
            {
                sessionId = SessionId,
                build = Application.version,
                events = events.ToArray()
            });
        }

        /// <summary>
        /// Every event this browser has kept, oldest first: the full log
        /// file (all sessions, not capped) when it can be read, otherwise
        /// this session's in-memory trail. Nothing here leaves the device.
        /// </summary>
        public List<MetricEvent> AllStoredEvents()
        {
            var all = new List<MetricEvent>();
            try
            {
                if (File.Exists(StoragePath))
                {
                    foreach (string line in File.ReadAllLines(StoragePath))
                    {
                        if (string.IsNullOrWhiteSpace(line)) continue;
                        MetricEvent parsed = null;
                        try { parsed = JsonUtility.FromJson<MetricEvent>(line); }
                        catch (Exception) { /* skip a torn line from a crashed tab */ }
                        if (parsed != null && !string.IsNullOrEmpty(parsed.eventName)) all.Add(parsed);
                    }
                }
            }
            catch (Exception)
            {
                all.Clear();
            }
            if (all.Count == 0) all.AddRange(events);
            return all;
        }

        public static string ReadStoredJson()
        {
            return PlayerPrefs.GetString(PrefsKey, "");
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public static void ClearStored()
        {
            PlayerPrefs.DeleteKey(PrefsKey);
            PlayerPrefs.Save();

            if (Instance != null)
                Instance.events.Clear();
        }
#endif

        /// <summary>
        /// Settings → Erase All Data (shared lab computers): deletes every
        /// stored event from this browser, the log file and the saved copy,
        /// and the events held in memory. The session id is kept; the
        /// playthrough count starts again at 1. Works in release builds.
        /// </summary>
        public static void EraseAll()
        {
            try
            {
                string path = Path.Combine(Application.persistentDataPath, FileName);
                if (File.Exists(path)) File.Delete(path);
            }
            catch (Exception)
            {
                // Storage may be unavailable; the saved copy below still goes.
            }

            PlayerPrefs.DeleteKey(PrefsKey);
            PlayerPrefs.Save();

            if (Instance != null)
            {
                Instance.events.Clear();
                Instance.Playthrough = 1;
            }
        }

        private void RecordInternal(string eventName, string detail)
        {
            if (shuttingDown && eventName != "session_end") return;
            if (string.IsNullOrEmpty(eventName)) return;
            if (eventName == "playthrough_reset") Playthrough++;

            var metric = new MetricEvent
            {
                sessionId = SessionId,
                playthrough = Playthrough,
                utc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture),
                eventName = eventName,
                scene = SceneManager.GetActiveScene().name,
                seconds = Mathf.Max(0f, Time.realtimeSinceStartup - sessionStart),
                detail = Compact(detail, 520)
            };

            if (events.Count >= MaxEvents) events.RemoveAt(0);
            events.Add(metric);
            Persist(metric);

            // Editor and development builds echo each event to the console
            // (the prefix keeps CI log scraping trivial). Release builds stay
            // quiet: the events are still stored and can be exported.
            if (EchoToConsole)
                Debug.Log("[PLAYTEST_METRIC] " + JsonUtility.ToJson(metric));
        }

        private void Persist(MetricEvent metric)
        {
            string line = JsonUtility.ToJson(metric) + "\n";
            try
            {
                File.AppendAllText(StoragePath, line);
            }
            catch (Exception ex)
            {
                if (!persistenceWarningShown)
                {
                    persistenceWarningShown = true;
                    Debug.LogWarning("[PLAYTEST_METRIC] File persistence unavailable: " + ex.GetType().Name);
                }
            }

            try
            {
                PlayerPrefs.SetString(PrefsKey, ExportJson());
                // WebGL has no reliable process-shutdown callback when a tab
                // is closed or the browser crashes. Save each bounded update
                // so the latest useful trail is still available after reload.
                PlayerPrefs.Save();
            }
            catch (Exception ex)
            {
                if (!persistenceWarningShown)
                {
                    persistenceWarningShown = true;
                    Debug.LogWarning("[PLAYTEST_METRIC] PlayerPrefs persistence unavailable: " + ex.GetType().Name);
                }
            }
        }

        private void FlushPrefs()
        {
            try
            {
                PlayerPrefs.SetString(PrefsKey, ExportJson());
                PlayerPrefs.Save();
            }
            catch (Exception)
            {
                // Shutdown should never turn a successful playtest into an
                // application error just because storage is unavailable.
            }
        }

        private static string BuildSessionId()
        {
            return DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" +
                Mathf.Abs(Environment.TickCount).ToString("X");
        }

        private static string Compact(string value, int maxLength)
        {
            if (string.IsNullOrEmpty(value)) return "";
            string compact = value.Replace('\r', ' ').Replace('\n', ' ').Trim();
            return compact.Length <= maxLength ? compact : compact.Substring(0, maxLength);
        }
    }
}
