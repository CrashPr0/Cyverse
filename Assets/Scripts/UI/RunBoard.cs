using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Cyverse.UI
{
    /// <summary>
    /// A score ranking for each level, kept in this browser (survey: players
    /// asked for a timed mode or a ranking). Every finished run is recorded
    /// with its score and time, and the results card says where the run
    /// placed ("#2 of 7 runs on this computer") and the fastest time here.
    /// On a shared lab computer that ranks students against each other with
    /// nothing sent anywhere and no names stored. Start Over keeps the board,
    /// since it belongs to the computer, not to one player; Hard runs have
    /// their own board. (The timed mode is Hard mode: a clock against par.)
    /// </summary>
    public static class RunBoard
    {
        public const string KeyPrefix = "cv_runs_";
        /// <summary>Most runs kept per board (oldest dropped first).</summary>
        public const int MaxRuns = 100;

        public struct Placing
        {
            public int Rank;          // 1 = best score on this board
            public int Runs;          // runs on the board, this one included
            public float FastestSeconds;
            public bool FastestIsThisRun;
        }

        /// <summary>Records a run and returns where it placed.</summary>
        public static Placing Record(string board, int score, float seconds)
        {
            List<KeyValuePair<int, float>> runs = Load(board);
            int better = 0;
            float fastest = float.MaxValue;
            foreach (var r in runs)
            {
                if (r.Key > score) better++;
                fastest = Mathf.Min(fastest, r.Value);
            }
            bool fastestNow = seconds < fastest;
            runs.Add(new KeyValuePair<int, float>(score, seconds));
            while (runs.Count > MaxRuns) runs.RemoveAt(0);
            Save(board, runs);
            return new Placing
            {
                Rank = better + 1,
                Runs = runs.Count,
                FastestSeconds = Mathf.Min(fastest, seconds),
                FastestIsThisRun = fastestNow,
            };
        }

        /// <summary>The results-card line for a placing.</summary>
        public static string Describe(Placing p)
        {
            string rank = p.Runs <= 1
                ? "First run on this computer"
                : $"Ranked <b>#{p.Rank}</b> of {p.Runs} runs on this computer";
            return rank;
        }

        public static string Clock(float seconds)
        {
            int t = Mathf.Max(0, Mathf.FloorToInt(seconds));
            return $"{t / 60}:{t % 60:00}";
        }

        /// <summary>Removes a board (tests).</summary>
        public static void Clear(string board)
        {
            PlayerPrefs.DeleteKey(KeyPrefix + board);
        }

        /// <summary>Removes every board on this computer: one per scene in
        /// the build, its Hard copy, and the "level" fallback board
        /// (Settings → Erase All Data).</summary>
        public static void ClearAll()
        {
            Clear("level");
            Clear("level_hard");
            int sceneCount = UnityEngine.SceneManagement.SceneManager.sceneCountInBuildSettings;
            for (int i = 0; i < sceneCount; i++)
            {
                string scene = System.IO.Path.GetFileNameWithoutExtension(
                    UnityEngine.SceneManagement.SceneUtility.GetScenePathByBuildIndex(i));
                Clear(scene);
                Clear(scene + "_hard");
            }
            PlayerPrefs.Save();
        }

        private static List<KeyValuePair<int, float>> Load(string board)
        {
            var list = new List<KeyValuePair<int, float>>();
            string raw = PlayerPrefs.GetString(KeyPrefix + board, string.Empty);
            foreach (string entry in raw.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] parts = entry.Split('|');
                if (parts.Length != 2) continue;
                if (int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int score) &&
                    float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float secs))
                    list.Add(new KeyValuePair<int, float>(score, secs));
            }
            return list;
        }

        private static void Save(string board, List<KeyValuePair<int, float>> runs)
        {
            var parts = new string[runs.Count];
            for (int i = 0; i < runs.Count; i++)
                parts[i] = runs[i].Key.ToString(CultureInfo.InvariantCulture) + "|" +
                           runs[i].Value.ToString("0.#", CultureInfo.InvariantCulture);
            PlayerPrefs.SetString(KeyPrefix + board, string.Join(";", parts));
            PlayerPrefs.Save();
        }
    }
}
