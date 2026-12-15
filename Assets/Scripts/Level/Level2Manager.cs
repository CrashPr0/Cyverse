using System.Collections.Generic;
using UnityEngine;
using Cyverse.Core;
using Cyverse.Interaction;
using Cyverse.Player;
using Cyverse.UI;

namespace Cyverse.Level
{
    /// <summary>
    /// Level 2 (Cyber Defense) flow:
    ///   Watch    — defense briefing; unlocks the SOC floor door
    ///   Tasks    — three SOC investigations, the IR playbook, and sealing the
    ///              seized device in the evidence locker (the SOC-to-DF handoff)
    ///   Exam     — certification terminal unlocks once all of them are done
    ///   Complete — persisted (unlocks Level 3), results, exits open — including
    ///              the direct door to the Forensics Lab.
    /// Drives the same guidance stack as Level 1 (beacon + task checklist +
    /// an actionable objective line).
    /// </summary>
    public class Level2Manager : MonoBehaviour
    {
        public enum Phase { Watch, Tasks, Exam, Complete }

        public static Level2Manager Instance { get; private set; }

        public Phase CurrentPhase { get; private set; } = Phase.Watch;

        private SiemConsole siem;
        private PlaybookStation playbook;
        private CertExamStation exam;
        private EvidenceLocker locker;
        private HubDoor forensicsDoor;
        private Carryable seizedDevice;
        private bool deviceIssued;

        private VideoStation briefing;
        private LockedDoor taskDoor;
        // After the briefing the beacon first marks the SOC FLOOR door, until
        // the player is through it (Tonia's beta review: players finished the
        // briefing and didn't know where to go next).
        private bool enteredSoc;

        /// <summary>True once the player has walked through the SOC FLOOR door.</summary>
        public bool HasEnteredSoc => enteredSoc;
        private HubDoor exitDoor;
        private float startTime;

        private static readonly Color GuideGold = new Color(0.90f, 0.66f, 0.14f);

        // Hard copy (entered from the Hub's Hard wing): see HardMode. On top of
        // the shared Hard rules (no beacon, x1.5 score, no sprint while
        // carrying), the SIEM alerts run on a response clock, the last alert
        // ends in the ContainSpread mini-game, wrong playbook steps cost
        // points, and the run is timed against par.
        private bool hard;
        public const float HardParSeconds = 420f;
        public const int HardParBonus = 300;
        private float completedAt;

        public bool IsHard => hard;

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(this); return; }
            Instance = this;

            LevelMissionRuntime.ResetScene(clearCarried: true);
        }

        void Start()
        {
            startTime = Time.time;
            hard = HardMode.IsActiveFor(2);

            LevelMissionRuntime.EnsureSharedRuntime(gameObject, showEvidenceInventory: true);

            // The shipped Level 2 is a saved scene (BuildAll never runs on it), so the
            // locker and the Forensics door are added here. Idempotent for procedural
            // builds, which already made them.
            forensicsDoor = Level2SceneFactory.BuildEvidenceHandoff();
            locker = EvidenceLocker.Instance;

            Level2SceneRealization.Bindings scene =
                Level2SceneRealization.Realize(gameObject);
            siem = scene.siem;
            playbook = scene.playbook;
            exam = scene.exam;

            GatePlaybookCards();

            if (siem != null) siem.Completed += OnSiemCompleted;
            if (playbook != null) playbook.Completed += OnTaskCompleted;
            if (locker != null) locker.Sealed += OnEvidenceSealed;
            if (exam != null)
            {
                exam.Completed += CompleteLevel;
                exam.lockedMessage = () =>
                    "Finish the SOC investigations, evidence locker and incident response playbook first.";
            }

            briefing = scene.briefing;
            // The shipped Level 2 is a saved scene with its slides serialized in
            // the file; refresh them from code so content edits reach it.
            if (briefing != null && briefing.clip == null && string.IsNullOrEmpty(briefing.videoUrl))
                briefing.slides = Level2Content.BriefingSlides();
            taskDoor = scene.taskDoor;
            exitDoor = scene.exitDoor;
            // "Nearest exit" can be the Forensics door standing beside the Hub door; the
            // completion burst and the Hub guidance belong to the Hub exit.
            if (exitDoor == null || exitDoor == forensicsDoor) exitDoor = NearestHubExit();

            if (briefing != null) briefing.FirstCompleted += OnBriefingCompleted;
            else OnBriefingCompleted();

            if (ScreenFader.Instance != null) ScreenFader.Instance.FadeFromBlack();
            UpdateObjective();
        }

        /// <summary>The Hub exit only. The nearest-HubDoor lookup would also pick the
        /// Forensics Lab door standing next to it.</summary>
        private static HubDoor NearestHubExit()
        {
            Camera camera = Camera.main;
            Vector3 origin = camera != null ? camera.transform.position : Vector3.zero;
            HubDoor nearest = null;
            float nearestSqr = float.MaxValue;
            foreach (HubDoor door in FindObjectsOfType<HubDoor>())
            {
                if (SceneCatalog.Preferred(door.sceneName) != "Hub") continue;
                float sqr = (door.transform.position - origin).sqrMagnitude;
                if (sqr >= nearestSqr) continue;
                nearestSqr = sqr;
                nearest = door;
            }
            return nearest;
        }

        // ---- SOC -> DF direct door ---------------------------------------------

        /// <summary>The direct door to the Forensics Lab opens once the device is sealed
        /// in the locker AND the mission is complete. The second condition keeps it from
        /// being a shortcut around the playbook and the exam: the Hub gate for Level 3
        /// needs them too, and the lab must never be reachable by a path that skips it.</summary>
        public static bool ForensicsTransferOpen =>
            EvidenceLocker.Instance != null && EvidenceLocker.Instance.side == EvidenceLocker.Side.Soc &&
            EvidenceLocker.Instance.IsSealed &&
            Instance != null && Instance.CurrentPhase == Phase.Complete;

        public static string ForensicsTransferLockedMessage()
        {
            EvidenceLocker evidence = EvidenceLocker.Instance;
            if (evidence == null || !evidence.IsSealed)
                return "Lock the seized device in the evidence locker first — it is handed to the lab from there.";
            return "Finish the remaining SOC tasks (incident response playbook, certification exam) before heading to the lab.";
        }

        // ---- Step order ----------------------------------------------------------
        // 1 briefing, 2 SOC investigations, 3 evidence locker, 4 IR playbook, 5 exam.
        // The briefing gates the SOC floor door, the locker has nothing to take until
        // the alert resolves, and the exam only unlocks after every task; the playbook
        // cards are the one station that needs an explicit gate.

        private bool SocDone => siem == null || siem.IsComplete;
        private bool EvidenceDone => locker == null || locker.IsSealed;

        private bool PlaybookUnlocked() => SocDone && EvidenceDone;

        private string PlaybookLockedMessage() =>
            !SocDone ? "Finish the SOC investigations first — the incident response playbook is step 4."
                     : "Lock the seized device in the evidence locker first — the incident response playbook is step 4.";

        private void GatePlaybookCards()
        {
            if (playbook == null) return;
            foreach (Carryable card in FindObjectsOfType<Carryable>())
            {
                if (!card.id.StartsWith("ir_")) continue;
                card.gate = PlaybookUnlocked;
                card.gateMessageProvider = PlaybookLockedMessage;
            }
        }

        private int CurrentStep
        {
            get
            {
                if (CurrentPhase == Phase.Watch) return 1;
                int step = 2;
                if (siem != null) { if (!siem.IsComplete) return step; step++; }
                if (locker != null) { if (!locker.IsSealed) return step; step++; }
                if (playbook != null) { if (!playbook.IsComplete) return step; step++; }
                return step;
            }
        }

        private bool IsCarryingSeizedDevice =>
            Carryable.Carried != null && Carryable.Carried.id == EvidenceLocker.SeizedDeviceId;

        private bool EvidencePending => locker != null && deviceIssued && !locker.IsSealed;

        private int TotalTasks =>
            (siem != null ? 1 : 0) + (playbook != null ? 1 : 0) + (locker != null ? 1 : 0);

        private int TasksDone =>
            (siem != null && siem.IsComplete ? 1 : 0) +
            (playbook != null && playbook.IsComplete ? 1 : 0) +
            (locker != null && locker.IsSealed ? 1 : 0);

        private int TotalSteps => TotalTasks + (exam != null ? 1 : 0);

        private void OnBriefingCompleted()
        {
            if (CurrentPhase != Phase.Watch) return;
            CurrentPhase = Phase.Tasks;

            if (taskDoor != null) taskDoor.Unlock();
            if (hard && siem != null) siem.StartAlertClock();
            if (HudUI.Instance != null)
                HudUI.Instance.ShowToast("Briefing complete — the SOC floor is open",
                    new Color(0.30f, 1f, 0.45f));
            if (taskDoor != null) BurstFX.SpawnAbove(taskDoor.transform,
                new Color(0.30f, 1f, 0.45f), 30, minimumHeight: 2.5f);
            else BurstFX.Spawn(Vector3.up * 2f, new Color(0.30f, 1f, 0.45f), 30);
            UpdateObjective();
        }

        private void OnSiemCompleted()
        {
            IssueSeizedDevice();
            OnTaskCompleted();
        }

        /// <summary>The seized device appears on WS-03's desk once the SOC alert is
        /// resolved. It is a Carryable, so it is picked up and put down like every other
        /// task item, and delivered to the locker on the north wall.</summary>
        private void IssueSeizedDevice()
        {
            if (locker == null || deviceIssued) return;
            deviceIssued = true;

            seizedDevice = EvidenceLocker.BuildSeizedDevice(SeizedDeviceSpot());
            BurstFX.Spawn(seizedDevice.transform.position + Vector3.up * 0.5f,
                new Color(0.90f, 0.66f, 0.14f), 24);
            if (HudUI.Instance != null)
                HudUI.Instance.ShowToast(
                    "EVIDENCE SEIZED",
                    GuideGold);
        }

        private Vector3 SeizedDeviceSpot()
        {
            // Right of the keyboard on the WS-03 desk (desk top 0.74, local -Z is the
            // side the analyst stands on).
            foreach (EndpointStation station in FindObjectsOfType<EndpointStation>())
                if (station.def != null && station.def.hostname == "WS-03")
                    return station.transform.TransformPoint(new Vector3(0.42f, 0.74f, -0.12f));
            return siem != null
                ? siem.transform.TransformPoint(new Vector3(1.0f, 1.0f, -0.1f))
                : new Vector3(-16.88f, 0.74f, 10.92f);
        }

        private void OnEvidenceSealed()
        {
            if (forensicsDoor != null) forensicsDoor.SetUnlocked(true); // re-evaluates the gate
            if (HudUI.Instance != null)
                HudUI.Instance.ShowToast(
                    "EVIDENCE LOCKED — it goes to the Forensics Lab next",
                    new Color(0.30f, 1f, 0.45f));
            OnTaskCompleted();
        }

        private void OnTaskCompleted()
        {
            UpdateObjective();
            if (CurrentPhase != Phase.Tasks) return;
            if (TasksDone < TotalTasks || TotalTasks == 0) return;

            if (exam != null)
            {
                CurrentPhase = Phase.Exam;
                exam.Activate();
                if (HudUI.Instance != null)
                    HudUI.Instance.ShowToast("All tasks complete — the Certification Exam is unlocked", GuideGold);
                UpdateObjective();
            }
            else CompleteLevel();
        }

        // ---- Guidance (mirrors Level 1) ---------------------------------------

        private float guidanceTimer;
        private bool examPassed;
        void Update()
        {
            guidanceTimer += Time.deltaTime;
            if (guidanceTimer < 0.4f) return;
            guidanceTimer = 0f;
            // The exam cannot be retaken, so a completion that was refused
            // goes through as soon as the missing handoff step is done.
            if (examPassed && CurrentPhase != Phase.Complete && SocProgress.HasAllDfKeys
                && (locker == null || locker.IsSealed))
                CompleteLevel();
            UpdateGuidance();
        }

        private void UpdateGuidance()
        {
            var beacon = ObjectiveBeacon.Ensure();
            Transform t = null;
            string action = "";

            switch (CurrentPhase)
            {
                case Phase.Watch:
                    if (briefing != null) { t = briefing.transform; action = "WATCH THE BRIEFING"; }
                    break;
                case Phase.Tasks:
                    if (!CheckEnteredSoc())
                    {
                        t = taskDoor.transform; action = "ENTER THE SOC";
                    }
                    else if (IsCarryingSeizedDevice && locker != null)
                    {
                        t = locker.transform; action = "LOCK IT IN THE EVIDENCE LOCKER";
                    }
                    else if (Carryable.Carried != null && playbook != null && !playbook.IsComplete)
                    {
                        // Point at the board, never at the correct slot — the
                        // ordering is the puzzle.
                        t = playbook.transform; action = "PLACE IT IN ORDER";
                    }
                    else t = NearestUnfinished(out action);
                    break;
                case Phase.Exam:
                    if (exam != null) { t = exam.transform; action = "TAKE THE CERTIFICATION EXAM"; }
                    break;
                case Phase.Complete:
                    break; // the results card owns the screen; nowhere to walk
            }

            if (t != null) beacon.PointAt(t, action, GuideGold);
            else beacon.Hide();

            UpdateObjective();
            UpdateTaskList();
        }

        /// <summary>Latches once the player is on the far side of the SOC FLOOR
        /// door from the briefing screen. With no door or screen to compare,
        /// there is nothing to walk through, so it counts as entered.</summary>
        private bool CheckEnteredSoc()
        {
            if (enteredSoc) return true;
            Camera cam = Camera.main;
            if (taskDoor == null || briefing == null || cam == null) return enteredSoc = true;
            Transform door = taskDoor.transform;
            float briefingSide = Vector3.Dot(briefing.transform.position - door.position, door.forward);
            float playerSide = Vector3.Dot(cam.transform.position - door.position, door.forward);
            if (Mathf.Abs(briefingSide) < 0.01f) return enteredSoc = true;
            if (Mathf.Sign(playerSide) != Mathf.Sign(briefingSide) && Mathf.Abs(playerSide) > 0.5f)
                enteredSoc = true;
            return enteredSoc;
        }

        private Transform NearestUnfinished(out string action)
        {
            var cam = Camera.main;
            Vector3 from = cam != null ? cam.transform.position : Vector3.zero;
            Transform best = null;
            string bestLabel = "";
            float bestSqr = float.MaxValue;

            // NOTE: this must write to a plain local, not to `action` — C#
            // forbids a local function capturing a ref/out/in parameter.
            void Consider(Component c, string label)
            {
                if (c == null) return;
                float d = (c.transform.position - from).sqrMagnitude;
                if (d >= bestSqr) return;
                bestSqr = d; best = c.transform; bestLabel = label;
            }

            // Only the current step, so the beacon never points at a gated station.
            if (siem != null && !siem.IsComplete) Consider(siem, "WORK THE ALERT QUEUE");
            else if (EvidencePending)
                Consider(seizedDevice != null ? (Component)seizedDevice : locker, "PICK UP THE SEIZED DEVICE");
            else if (playbook != null && !playbook.IsComplete) Consider(playbook, "ORDER THE PLAYBOOK");

            action = bestLabel;
            return best;
        }

        private void UpdateTaskList()
        {
            var list = TaskListPanel.Ensure(gameObject);
            list.SetHeader(hard ? HardHeader() : "CYBER DEFENSE");

            var tasks = new List<TaskListPanel.Task>();
            bool watched = CurrentPhase != Phase.Watch;
            tasks.Add(new TaskListPanel.Task("Watch the briefing", watched, !watched));

            if (siem != null)
                tasks.Add(new TaskListPanel.Task(
                    $"SOC investigations  ({siem.CompletedScenarios}/{siem.ScenarioCount})" + AlertClockText(),
                    siem.IsComplete, watched && !siem.IsComplete));
            if (locker != null)
                tasks.Add(new TaskListPanel.Task("Lock the seized device in the evidence locker",
                    locker.IsSealed, SocDone && watched && !locker.IsSealed));
            if (playbook != null)
                tasks.Add(new TaskListPanel.Task(
                    $"Incident response playbook  ({playbook.Placed}/{playbook.Total} steps)",
                    playbook.IsComplete, watched && PlaybookUnlocked() && !playbook.IsComplete));
            if (exam != null)
                tasks.Add(new TaskListPanel.Task("Certification Exam",
                    exam.IsComplete, CurrentPhase == Phase.Exam));

            list.Show(tasks);
        }

        /// <summary>The Hard run's clock against par, in the checklist header.</summary>
        private string HardHeader()
        {
            float t = (CurrentPhase == Phase.Complete ? completedAt : Time.time) - startTime;
            string clock = $"{(int)t / 60}:{(int)t % 60:00}";
            string colour = t <= HardParSeconds ? "#FFFFFF" : "#FF8866";
            return $"CYBER DEFENSE HARD  ·  <color={colour}>{clock}</color> / par {(int)HardParSeconds / 60}:{(int)HardParSeconds % 60:00}";
        }

        /// <summary>Hard: time left to answer the current alert.</summary>
        private string AlertClockText()
        {
            if (siem == null || !siem.AlertClockRunning) return "";
            int left = Mathf.CeilToInt(Mathf.Max(0f, siem.AlertSecondsLeft));
            string colour = left > 15 ? "#FFFFFF" : "#FF8866";
            return $"  <color={colour}>{left / 60}:{left % 60:00}</color>";
        }

        private string NextActionText()
        {
            // Verb + place, short. The step count is shown by the HUD, and
            // how to do it (which key) is on the prompt at the object.
            if (!enteredSoc && taskDoor != null)
                return "Go through the open SOC FLOOR door to reach the SOC";
            if (IsCarryingSeizedDevice)
                return "Lock the SEIZED DEVICE in the EVIDENCE LOCKER on the north wall";
            if (Carryable.Carried != null)
            {
                if (playbook != null && !playbook.IsComplete)
                    return playbook.IsExpectedCard(Carryable.Carried)
                        ? $"Place {Carryable.Carried.itemName} on STEP {playbook.NextSlot}"
                        : $"Put this card down: {playbook.NextStep} comes next";
                return $"Carrying {Carryable.Carried.itemName}";
            }
            if (EvidencePending)
                return "Pick up the SEIZED DEVICE at WS-03, then lock it in the EVIDENCE LOCKER";
            if (siem != null && !siem.IsComplete)
                return $"Flag an alert on the ALERT BOARD, then check its workstation  ({siem.ScenarioIndex}/{siem.ScenarioCount})";
            if (playbook != null && !playbook.IsComplete)
                return $"Take {playbook.NextStep} from the rack to STEP {playbook.NextSlot}  ({playbook.Placed}/{playbook.Total})";
            return $"Complete the defense tasks  ({TasksDone}/{TotalTasks})";
        }

        private string lastObjective;

        private void SetObjective(string text)
        {
            if (HudUI.Instance == null || text == lastObjective) return;
            lastObjective = text;
            HudUI.Instance.ShowObjective(text);
        }

        private void SetStep(int step, string text)
        {
            string key = step + "|" + text;
            if (HudUI.Instance == null || key == lastObjective) return;
            lastObjective = key;
            HudUI.Instance.ShowStep(step, TotalSteps + 1, text);
        }

        private void UpdateObjective()
        {
            if (HudUI.Instance == null) return;
            switch (CurrentPhase)
            {
                case Phase.Watch:
                    SetStep(1, "Walk up to the screen and press E to watch the defense briefing");
                    HudUI.Instance.SetProgress(0, TotalSteps + 1);
                    break;
                case Phase.Tasks:
                    SetStep(CurrentStep, NextActionText());
                    HudUI.Instance.SetProgress(TasksDone + 1, TotalSteps + 1);
                    break;
                case Phase.Exam:
                    SetStep(CurrentStep, "Pass the Certification Exam");
                    HudUI.Instance.SetProgress(TotalTasks + 1, TotalSteps + 1);
                    break;
                case Phase.Complete:
                    SetObjective("LEVEL 2 COMPLETE");
                    HudUI.Instance.SetProgress(1, 1);
                    break;
            }
        }

        private void CompleteLevel()
        {
            if (CurrentPhase == Phase.Complete) return;
            examPassed = true;
            if (!SocProgress.HasAllDfKeys)
            {
                if (HudUI.Instance != null)
                    HudUI.Instance.ShowToast("Digital Forensics handoff incomplete: " +
                        SocProgress.MissingDfKeysText(), new Color(1f, 0.55f, 0.4f));
                return;
            }
            if (locker != null && !locker.IsSealed)
            {
                if (HudUI.Instance != null)
                    HudUI.Instance.ShowToast("Lock the seized device in the evidence locker before leaving the SOC.",
                        new Color(1f, 0.55f, 0.4f));
                return;
            }
            completedAt = Time.time;
            if (hard && completedAt - startTime <= HardParSeconds)
            {
                ScoreSystem.Add(HardParBonus);
                if (HudUI.Instance != null)
                    HudUI.Instance.ShowToast($"UNDER PAR  ·  +{Mathf.RoundToInt(HardParBonus * HardMode.ScoreMultiplier)}",
                        GuideGold);
            }
            CurrentPhase = Phase.Complete;
            if (forensicsDoor != null)
            {
                forensicsDoor.SetUnlocked(true); // gate is now satisfied
                BurstFX.SpawnAbove(forensicsDoor.transform, Level3ForensicsSceneFactory.ForensicGreen,
                    40, minimumHeight: 3.2f);
            }

            UpdateObjective();
            HubDoor labDoor = forensicsDoor;
            // A Hard run ends on its results card; the lab is a Normal-campaign step.
            bool toLab = !hard && labDoor != null && ForensicsTransferOpen;
            LevelMissionRuntime.Complete(new LevelMissionRuntime.Completion
            {
                levelNumber = 2,
                exitDoor = exitDoor,
                accent = GuideGold,
                elapsedSeconds = Time.time - startTime,
                headerText = "LEVEL 2 COMPLETE",
                grantedLine = "Certification Confirmed — SOC Analyst",
                nextMissionText = toLab
                    ? "Level 3 — Digital Forensics is unlocked. Continue to hand the device to the lab."
                    : "Level 3 — Digital Forensics is now unlocked in the Hub.",
                replaySuffix = "Level 2",
                parScore = Level2Content.ParScore,
                // The frozen player can't walk through the lab door, so the
                // card takes them through it.
                continueLabel = toLab ? "Continue to the Forensics Lab" : null,
                continueAction = toLab ? (System.Action)(() => labDoor.Interact(null)) : null,
            });
        }
    }
}
