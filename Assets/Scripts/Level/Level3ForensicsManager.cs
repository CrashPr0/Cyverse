using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Cyverse.Core;
using Cyverse.Forensics;
using Cyverse.Interaction;
using Cyverse.Player;
using Cyverse.UI;

namespace Cyverse.Level
{
    /// <summary>
    /// Level 3 (Digital Forensics) flow:
    ///   Retrieve    — take the seized device out of the evidence locker (south
    ///                 wall, the SOC handoff); needed before Evidence Intake
    ///   Watch       — analyst briefing (custody, the Evidence Explorer); unlocks the door
    ///   Investigate — dock the phone, then tag the evidence for two linked
    ///                 cases (11 findings) in the Evidence Explorer
    ///   Complete    — level persisted, results, exit celebrated.
    /// Same discovery/self-heal pattern as the other level managers.
    /// </summary>
    public class Level3ForensicsManager : MonoBehaviour
    {
        public enum Phase { Watch, Investigate, Report, Complete }

        public static Level3ForensicsManager Instance { get; private set; }

        public Phase CurrentPhase { get; private set; } = Phase.Watch;
        public bool ReportReady => custodyForm != null && custodyForm.IsComplete &&
            console != null && console.AllComplete;
        public bool ReportSubmitted { get; private set; }
        /// <summary>Index of the knowledge-check question on screen, or -1.</summary>
        public int KnowledgeCheckQuestion { get; private set; } = -1;
        public bool KnowledgeCheckDone { get; private set; }
        public bool InKnowledgeCheck => KnowledgeCheckQuestion >= 0 && !KnowledgeCheckDone;
        /// <summary>Raised once, when the final report is filed.</summary>
        public event System.Action ReportFiled;

        private ForensicsConsole console;
        private VideoStation briefing;
        private LockedDoor taskDoor;
        private HubDoor exitDoor;
        private ChainOfCustodyForm custodyForm;
        private ChainOfCustodyStation custodyStation;
        private EvidenceLocker locker;
        private float startTime;

        private static readonly Color GuideGold = new Color(0.90f, 0.66f, 0.14f);

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(this); return; }
            Instance = this;

            // This level now has a carried item (the device from the locker).
            LevelMissionRuntime.ResetScene(clearCarried: true);
        }

        void Start()
        {
            startTime = Time.time;

            LevelMissionRuntime.EnsureSharedRuntime(gameObject, showEvidenceInventory: true);

            if (!SocProgress.TryGetEvidence(out var receivedEvidence))
                Debug.LogWarning("[DF HANDOFF] Level 3 loaded without structured SOC evidence; using the training image.");
            else
                Debug.Log($"[DF HANDOFF] Received {receivedEvidence.inventoryItem} from {receivedEvidence.computer}.");

            Level3ForensicsSceneRealization.Bindings scene =
                Level3ForensicsSceneRealization.Realize(gameObject);
            console = scene.console;
            briefing = scene.briefing;
            taskDoor = scene.taskDoor;
            exitDoor = scene.exitDoor;
            custodyForm = scene.custodyForm;
            custodyStation = scene.custodyStation;
            // Procedural builds already have the locker; this covers any other way the
            // scene was assembled.
            locker = Level3ForensicsSceneFactory.BuildEvidenceLocker();
            StartCoroutine(GreetOnApproach(Level3ForensicsSceneFactory.BuildGreeter()));
            if (locker != null) locker.Retrieved += OnDeviceRetrieved;

            if (console != null && console.Cases != null)
            {
                foreach (var c in console.Cases)
                {
                    c.QuestionAnswered += UpdateObjective;
                    // Don't complete while the terminal modal is open (results
                    // would stack over it) — flag when the LAST case closes and
                    // finish once the screen is free. Case 1 closing instead
                    // celebrates; the explorer itself offers the next case.
                    c.CaseCompleted += OnCaseCompleted;
                }
            }

            if (briefing != null) briefing.FirstCompleted += OnBriefingCompleted;
            else OnBriefingCompleted();
            custodyForm.Changed += UpdateObjective;
            custodyForm.Completed += OnCustodyCompleted;

            if (ScreenFader.Instance != null) ScreenFader.Instance.FadeFromBlack();
            if (receivedEvidence != null && HudUI.Instance != null)
                HudUI.Instance.ShowToast("SOC EVIDENCE RECEIVED — the " + receivedEvidence.computer +
                    " device is waiting in the evidence locker.", new Color(0.30f, 1f, 0.55f));
            UpdateObjective();
        }

        // Ordinary dialogue sets GameState.Busy and disables the locker. Use
        // the caption panel directly so the player can act during the welcome.
        private IEnumerator GreetOnApproach(Transform guide)
        {
            while (true)
            {
                yield return null;
                Camera cam = Camera.main;
                if (cam == null || HudUI.Instance == null || GameState.Busy) continue;
                Vector3 toPlayer = cam.transform.position - guide.position;
                toPlayer.y = 0f;
                if (toPlayer.sqrMagnitude > 6f * 6f) continue;
                if (toPlayer.sqrMagnitude > 0.01f) guide.rotation = Quaternion.LookRotation(toPlayer);
                break;
            }

            string[] lines =
            {
                "Welcome to the Digital Forensics Lab.",
                "Take the seized device from the evidence locker.",
                "Then head to the board for your security briefing."
            };
            foreach (string line in lines)
            {
                HudUI.Instance.ShowCaption("<b><color=#5BC8FF>Lab Guide</color></b>\n" + line);
                float end = Time.time + Mathf.Max(3f, Dialogue.DialogueManager.ReadingHold(line));
                do
                {
                    yield return null;
                    if (GameState.DialogueActive) yield break;
                    if (GameInput.CancelDown || GameState.AnyMenuOpen)
                    {
                        HudUI.Instance.HideCaption();
                        yield break;
                    }
                } while (Time.time < end && !Input.GetKeyDown(KeyCode.Space));
            }
            HudUI.Instance.HideCaption();
        }

        private void OnDestroy()
        {
            if (console != null && console.Cases != null)
            {
                foreach (InvestigationCase investigation in console.Cases)
                {
                    if (investigation == null) continue;
                    investigation.QuestionAnswered -= UpdateObjective;
                    investigation.CaseCompleted -= OnCaseCompleted;
                }
            }
            if (custodyForm != null)
            {
                custodyForm.Changed -= UpdateObjective;
                custodyForm.Completed -= OnCustodyCompleted;
            }
            if (locker != null) locker.Retrieved -= OnDeviceRetrieved;
            if (Instance == this) Instance = null;
        }

        private bool DeviceRetrieved => locker == null || locker.DeviceRetrieved;

        private void OnDeviceRetrieved()
        {
            if (HudUI.Instance != null)
                HudUI.Instance.ShowToast(
                    CurrentPhase == Phase.Watch
                        ? "DEVICE RETRIEVED"
                        : "DEVICE RETRIEVED — next stop: EVIDENCE INTAKE",
                    new Color(0.30f, 1f, 0.55f));
            UpdateObjective();
        }

        private void OnCustodyCompleted()
        {
            Announce("Custody accepted — dock the device at the ANALYZE EVIDENCE desk",
                new Color(0.30f, 1f, 0.55f));
            // The desk's score line would otherwise lag the custody points.
            if (console != null) console.RefreshReadout();
            if (custodyStation != null)
                BurstFX.SpawnAbove(custodyStation.transform, new Color(0.30f, 1f, 0.55f),
                    28, minimumHeight: 2.0f);
            UpdateObjective();
        }

        private bool pendingComplete;
        private float completeAt;
        private string pendingToast;
        private Color pendingToastColor;

        // Toasts draw on the HUD canvas, and these fire while the custody form
        // or the Explorer is still open, landing on its title line. Hold them
        // until the screen closes.
        private void Announce(string message, Color color)
        {
            if (HudUI.Instance == null) return;
            if (GameState.AnyMenuOpen)
            {
                pendingToast = message;
                pendingToastColor = color;
                return;
            }
            HudUI.Instance.ShowToast(message, color);
        }

        private void OnCaseCompleted()
        {
            if (ReportReady)
            {
                CurrentPhase = Phase.Report;
                Announce("CASEWORK COMPLETE — submit the final report at the FORENSIC REPORT desk",
                    new Color(0.90f, 0.66f, 0.14f));
            }
            else
            {
                // The open explorer already offers the next case on the same
                // bench; a held toast would only pop up stale on close.
                bool explorerOpen = EvidenceExplorer.Instance != null && EvidenceExplorer.Instance.IsOpen;
                if (!explorerOpen)
                    Announce("CASE CLOSED — a new case file hit your desk",
                        new Color(0.90f, 0.66f, 0.14f));
                if (console != null)
                    BurstFX.SpawnAbove(console.transform, new Color(0.90f, 0.66f, 0.14f),
                        40, minimumHeight: 2.2f);
            }
            UpdateObjective();
        }

        public void SubmitReport()
        {
            if (ReportSubmitted || !ReportReady) return;
            ReportSubmitted = true;
            pendingComplete = true;
            // Let the report monitor show SUBMITTED before the knowledge check
            // covers it. Batch runs (CI) go straight on.
            completeAt = Time.time + (Application.isBatchMode ? 0f : 1.6f);
            ReportFiled?.Invoke();
            if (HudUI.Instance != null)
                HudUI.Instance.ShowToast(
                    $"FORENSIC REPORT SUBMITTED — last step: {Level3KnowledgeCheck.Questions.Length} quick questions",
                    new Color(0.30f, 1f, 0.55f));
            UpdateObjective();
        }

        /// <summary>The end-of-level knowledge check: one question at a time
        /// on the shared quiz card, then the results.</summary>
        private void AskKnowledgeCheck(int index)
        {
            Quiz.QuizSystem quiz = Quiz.QuizSystem.Instance;
            if (quiz == null || index >= Level3KnowledgeCheck.Questions.Length)
            {
                KnowledgeCheckQuestion = -1;
                KnowledgeCheckDone = true;
                CompleteLevel();
                return;
            }
            KnowledgeCheckQuestion = index;
            UpdateObjective();
            quiz.Ask(Level3KnowledgeCheck.Questions[index].Shuffled(),
                _ => AskKnowledgeCheck(index + 1), readDelay: 0.6f,
                header: $"KNOWLEDGE CHECK  {index + 1} / {Level3KnowledgeCheck.Questions.Length}");
        }

        private float guidanceTimer;

        void Update()
        {
            if (pendingToast != null && !GameState.AnyMenuOpen && HudUI.Instance != null)
            {
                HudUI.Instance.ShowToast(pendingToast, pendingToastColor);
                pendingToast = null;
            }
            if (pendingComplete && !GameState.AnyMenuOpen && Time.time >= completeAt)
            {
                pendingComplete = false;
                AskKnowledgeCheck(0);
            }

            guidanceTimer += Time.deltaTime;
            if (guidanceTimer < 0.4f) return;
            guidanceTimer = 0f;
            UpdateGuidance();
        }

        // Alpha2 players lost the thread after the locker: nothing pointed at the
        // next station, and the objectives named desks the room signs don't. The
        // beacon now walks every step, using the names on the station signs.
        private void UpdateGuidance()
        {
            Transform t = null;
            string action = "";
            bool custodyComplete = custodyForm == null || custodyForm.IsComplete;

            switch (CurrentPhase)
            {
                case Phase.Watch:
                    if (!DeviceRetrieved) { t = locker.transform; action = "RETRIEVE THE DEVICE"; }
                    else if (briefing != null) { t = briefing.transform; action = "WATCH THE BRIEFING"; }
                    break;
                case Phase.Investigate:
                    if (!DeviceRetrieved) { t = locker.transform; action = "RETRIEVE THE DEVICE"; }
                    else if (!custodyComplete && custodyStation != null)
                    {
                        t = custodyStation.transform; action = "LOG IT AT EVIDENCE INTAKE";
                    }
                    else if (console != null)
                    {
                        t = console.transform;
                        action = AcquisitionPending ? "DOCK THE DEVICE" : "ANALYZE THE EVIDENCE";
                    }
                    break;
                case Phase.Report:
                    if (ReportStation != null) { t = ReportStation.transform; action = "SUBMIT THE REPORT"; }
                    break;
                case Phase.Complete:
                    break; // the results card owns the screen; nowhere to walk
            }

            // Re-point only on a change; the docking prompt flips mid-step.
            if (t == beaconTarget && action == beaconAction) return;
            beaconTarget = t;
            beaconAction = action;
            if (t != null) ObjectiveBeacon.Ensure().PointAt(t, action, GuideGold);
            else ObjectiveBeacon.Ensure().Hide();
            UpdateObjective();
        }

        private Transform beaconTarget;
        private string beaconAction;

        // The lab has a Hub door at each end; the bound exit is the entrance by the
        // locker, across the room from the report desk where the case closes.
        private HubDoor NearestHubDoor()
        {
            Camera cam = Camera.main;
            if (cam == null) return exitDoor;
            HubDoor best = exitDoor;
            float bestDist = float.MaxValue;
            foreach (HubDoor door in FindObjectsOfType<HubDoor>())
            {
                float dist = (door.transform.position - cam.transform.position).sqrMagnitude;
                if (dist < bestDist) { best = door; bestDist = dist; }
            }
            return best;
        }

        private static bool AcquisitionPending =>
            PlugInStation.Instance != null && !PlugInStation.Instance.UploadStarted;

        // Built by Level3ForensicsPolish after this manager starts, so look it up late.
        private ForensicsReportStation reportStation;
        private ForensicsReportStation ReportStation =>
            reportStation != null ? reportStation : (reportStation = FindObjectOfType<ForensicsReportStation>());

        private void OnBriefingCompleted()
        {
            if (CurrentPhase != Phase.Watch) return;
            CurrentPhase = Phase.Investigate;

            if (taskDoor != null) taskDoor.Unlock();
            if (HudUI.Instance != null)
                HudUI.Instance.ShowToast("Briefing complete — the Forensics Lab is open", new Color(0.30f, 1f, 0.45f));
            if (taskDoor != null) BurstFX.SpawnAbove(taskDoor.transform,
                new Color(0.30f, 1f, 0.45f), 30, minimumHeight: 2.5f);
            else BurstFX.Spawn(Vector3.up * 2f, new Color(0.30f, 1f, 0.45f), 30);
            UpdateObjective();
        }

        // locker, briefing, custody form, analysis, report, knowledge check
        private const int StepTotal = 6;

        private void UpdateObjective()
        {
            if (HudUI.Instance == null) return;
            int total = console != null ? console.TotalQuestions : 11;
            int done = console != null ? console.TotalAnswered : 0;
            string caseName = console != null && console.ActiveCase != null ? console.ActiveCase.title : "the case";
            bool custodyComplete = custodyForm == null || custodyForm.IsComplete;
            bool retrieved = DeviceRetrieved;

            switch (CurrentPhase)
            {
                case Phase.Watch:
                    if (!retrieved)
                        HudUI.Instance.ShowStep(1, StepTotal,
                            "Take the seized device from the EVIDENCE LOCKER by the entrance");
                    else
                        HudUI.Instance.ShowStep(2, StepTotal, "Watch the analyst briefing");
                    // The ring counts the same steps as the banner.
                    HudUI.Instance.SetProgress(Mathf.Max(0, HudUI.Instance.CurrentStep - 1), StepTotal);
                    break;
                case Phase.Investigate:
                    if (!retrieved)
                        HudUI.Instance.ShowStep(1, StepTotal,
                            "Take the seized device from the EVIDENCE LOCKER by the entrance");
                    else if (!custodyComplete)
                        HudUI.Instance.ShowStep(3, StepTotal,
                            $"Fill in the custody form at EVIDENCE INTAKE  ({custodyForm.SelectedCount}/{custodyForm.FieldCount})");
                    else if (AcquisitionPending)
                        HudUI.Instance.ShowStep(4, StepTotal,
                            "Dock the device at the ANALYZE EVIDENCE desk");
                    else
                        HudUI.Instance.ShowStep(4, StepTotal,
                            $"Work {caseName} at the ANALYZE EVIDENCE desk  ({done}/{total})");
                    // The ring counts the same steps as the banner.
                    HudUI.Instance.SetProgress(Mathf.Max(0, HudUI.Instance.CurrentStep - 1), StepTotal);
                    break;
                case Phase.Report:
                    if (InKnowledgeCheck)
                        HudUI.Instance.ShowStep(6, StepTotal,
                            $"Answer the knowledge check  ({KnowledgeCheckQuestion + 1}/{Level3KnowledgeCheck.Questions.Length})");
                    else if (ReportSubmitted)
                        // The short pause before the first question.
                        HudUI.Instance.ShowStep(6, StepTotal, "Answer the knowledge check");
                    else
                        HudUI.Instance.ShowStep(5, StepTotal, "Submit the report at the FORENSIC REPORT desk");
                    // The ring counts the same steps as the banner.
                    HudUI.Instance.SetProgress(Mathf.Max(0, HudUI.Instance.CurrentStep - 1), StepTotal);
                    break;
                case Phase.Complete:
                    HudUI.Instance.ShowObjective("LEVEL 3 COMPLETE");
                    HudUI.Instance.SetProgress(StepTotal, StepTotal);
                    break;
            }
            UpdateTaskList(done, total, custodyComplete, retrieved);
        }

        private void UpdateTaskList(int answered, int total, bool custodyComplete, bool retrieved)
        {
            TaskListPanel list = TaskListPanel.Ensure(gameObject);
            list.SetHeader("DIGITAL FORENSICS");
            bool watched = CurrentPhase != Phase.Watch;
            list.Show(new List<TaskListPanel.Task>
            {
                new TaskListPanel.Task("Retrieve device from evidence locker", retrieved, !retrieved),
                new TaskListPanel.Task("Watch analyst briefing", watched, retrieved && !watched),
                new TaskListPanel.Task("Log device at evidence intake", custodyComplete,
                    watched && retrieved && !custodyComplete),
                new TaskListPanel.Task($"Analyze evidence  ({answered}/{total})",
                    answered >= total, watched && custodyComplete && answered < total),
                new TaskListPanel.Task("Submit forensic report", ReportSubmitted,
                    CurrentPhase == Phase.Report && !ReportSubmitted),
                new TaskListPanel.Task(
                    $"Knowledge check  ({Level3KnowledgeCheck.Questions.Length} questions)",
                    KnowledgeCheckDone, ReportSubmitted && !KnowledgeCheckDone),
            });
        }

        private void CompleteLevel()
        {
            if (CurrentPhase == Phase.Complete) return;
            if (custodyForm != null && !custodyForm.IsComplete)
            {
                if (HudUI.Instance != null)
                    HudUI.Instance.ShowToast("Complete the chain-of-custody record before closing the case.",
                        new Color(1f, 0.55f, 0.4f));
                return;
            }
            if (!ReportSubmitted)
            {
                if (HudUI.Instance != null)
                    HudUI.Instance.ShowToast("Submit the final report at the FORENSIC REPORT desk before closing the case.",
                        new Color(1f, 0.55f, 0.4f));
                return;
            }
            CurrentPhase = Phase.Complete;

            UpdateObjective();
            LevelMissionRuntime.Complete(new LevelMissionRuntime.Completion
            {
                levelNumber = 3,
                exitDoor = exitDoor,
                accent = new Color(0.90f, 0.66f, 0.14f),
                elapsedSeconds = Time.time - startTime,
                headerText = "LEVEL 3 COMPLETE",
                grantedLine = "Case Closed — Digital Forensics Certified",
                nextMissionText = "Level 4 — Cyber Attack is now unlocked in the Hub.",
                replaySuffix = "Level 3",
                // 1800 for the casework plus 5 x 100 for the knowledge check.
                parScore = 1800 + Level3KnowledgeCheck.Questions.Length * 100,
            });
        }
    }
}
