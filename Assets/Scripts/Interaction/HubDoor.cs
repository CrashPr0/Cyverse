using UnityEngine;
using UnityEngine.SceneManagement;
using Cyverse.Audio;
using Cyverse.Core;
using Cyverse.Level;
using Cyverse.UI;

namespace Cyverse.Interaction
{
    /// <summary>
    /// A level-select doorway. Two modes:
    ///  - LevelGate (hub): open/locked state comes from LevelProgress
    ///    (level N unlocks when N-1 is complete); completed levels show gold.
    ///  - Manual (inside a level, e.g. the "return to hub" exit): the level
    ///    manager calls SetUnlocked when its task is done.
    /// Interacting while open loads the target scene; while locked it explains
    /// what's required. An empty sceneName marks an in-development door.
    /// </summary>
    public class HubDoor : MonoBehaviour, IInteractable
    {
        public enum Mode { LevelGate, Manual }

        public Mode mode = Mode.LevelGate;
        public string sceneName;
        public string displayName = "Level";
        public int levelIndex;

        /// <summary>A door in the Hub's Hard wing: the Hard copy of this level
        /// (-1 for every other door). Hard doors keep levelIndex at -1 so code
        /// that looks a level's door up by index still finds the Normal one;
        /// they open once the level is complete on Normal.</summary>
        public int hardLevel = -1;

        /// <summary>Optional extra condition for Manual doors (runtime-only, like every
        /// delegate in a procedurally built door). While it returns false the door stays
        /// locked even if a level-wide "unlock every exit" pass calls SetUnlocked(true) —
        /// the SOC-to-DF transfer door relies on that.</summary>
        public System.Func<bool> unlockGate;
        /// <summary>Locked-door message for a gated door; null falls back to the generic text.</summary>
        public System.Func<string> lockedMessage;

        private bool manualUnlocked;
        private bool loading;
        private Renderer panelRenderer;
        private TextMesh statusText;

        private bool InDevelopment => string.IsNullOrEmpty(sceneName);
        private bool IsHard => hardLevel >= 0;
        private bool Unlocked => !InDevelopment &&
            (mode == Mode.Manual
                ? manualUnlocked && (unlockGate == null || unlockGate())
                : IsHard ? HardMode.IsUnlocked(hardLevel)
                : LevelProgress.IsUnlocked(levelIndex));

        /// <summary>True when interacting would actually load the target scene.</summary>
        public bool IsOpen => Unlocked;

        /// <summary>This is the Hub's normal (not Hard) door into a story level.</summary>
        public bool IsStoryDoorFor(int level) =>
            mode == Mode.LevelGate && !IsHard && !InDevelopment && levelIndex == level;
        private bool Completed => mode == Mode.LevelGate &&
            (IsHard ? HardMode.IsCleared(hardLevel) : LevelProgress.IsCompleted(levelIndex));

        public string Prompt
        {
            get
            {
                if (InDevelopment) return $"{displayName}  (in development)";
                if (!Unlocked) return $"{displayName}  (locked)";
                return Completed ? $"Enter {displayName}  (completed)" : $"Enter {displayName}";
            }
        }

        public bool CanInteract => true;

        void Start()
        {
            // Canonicalize legacy scene names at runtime so old saved Hub doors
            // cannot route players into outdated VisualPass scenes.
            sceneName = SceneCatalog.Preferred(sceneName);
            RefreshVisuals();
        }

        public void SetUnlocked(bool value)
        {
            manualUnlocked = value;
            RefreshVisuals();
        }

        public void Interact(GameObject interactor)
        {
            if (InDevelopment)
            {
                if (Sfx.Instance != null) Sfx.Instance.PlayDeny();
                if (HudUI.Instance != null)
                    HudUI.Instance.ShowToast($"{displayName} is still in development.", new Color(0.7f, 0.8f, 0.9f));
                return;
            }
            if (!Unlocked)
            {
                if (Sfx.Instance != null) Sfx.Instance.PlayDeny();
                if (HudUI.Instance != null)
                    HudUI.Instance.ShowToast(
                        mode == Mode.Manual
                            ? (lockedMessage != null ? lockedMessage() : "Complete this level's task first.")
                            : IsHard
                                ? $"Finish Level {hardLevel} to unlock its Hard copy."
                            : levelIndex == 3 && LevelProgress.IsCompleted(2) && !SocProgress.HasAllDfKeys
                                ? "Digital Forensics requires: " + SocProgress.MissingDfKeysText() + "."
                                : $"Complete the previous level to unlock {displayName}.",
                        new Color(1f, 0.55f, 0.4f));
                return;
            }

            if (loading) return;

            // Leaving a level for the Hub mid-way throws away its progress, and
            // the spawn-side exit sits right behind where players start — ask
            // first. Once the level is complete nothing is lost.
            if (LeavesUnfinishedLevel)
            {
                ConfirmDialog.Show("RETURN TO THE HUB?",
                    "This level's progress isn't saved until you finish it.\nIf you leave now, you'll start it over next time.",
                    "RETURN TO HUB", "KEEP PLAYING", Leave);
                return;
            }
            Leave();
        }

        /// <summary>Going back to the Hub from a level that isn't finished.</summary>
        private bool LeavesUnfinishedLevel =>
            sceneName == "Hub" && SceneManager.GetActiveScene().name != "Hub" && !GameState.LevelComplete;

        private void Leave()
        {
            if (loading) return;
            if (Sfx.Instance != null) Sfx.Instance.PlayConfirm();
            if (Application.CanStreamedLevelBeLoaded(sceneName))
            {
                loading = true;
                // A Hard door starts a Hard run; any other door into a level
                // ends one (the Hub clears it on load as well).
                if (IsHard) HardMode.Begin(hardLevel);
                else if (sceneName != "Hub") HardMode.End();
                string target = sceneName; // capture: survives this object's death
                if (ScreenFader.Instance != null)
                    ScreenFader.Instance.FadeToBlackThen(() => SceneManager.LoadScene(target));
                else
                    SceneManager.LoadScene(target);
            }
            else if (HudUI.Instance != null)
            {
                // Scene exists but isn't registered — point at the fix.
                HudUI.Instance.ShowToast(
                    $"Scene '{sceneName}' is not in Build Settings — run CyVerse > Add Scenes To Build Settings.",
                    new Color(1f, 0.55f, 0.4f));
            }
        }

        private void RefreshVisuals()
        {
            ResolveReferences();

            if (panelRenderer != null && panelRenderer.material.HasProperty("_Color"))
            {
                Color c = InDevelopment ? new Color(0.35f, 0.40f, 0.48f)
                        : !Unlocked ? new Color(0.95f, 0.35f, 0.25f)
                        : Completed ? new Color(0.90f, 0.66f, 0.14f)
                        : new Color(0.30f, 1f, 0.45f);
                panelRenderer.material.SetColor("_Color", c);
            }
            if (statusText != null)
            {
                statusText.text = InDevelopment ? "IN DEVELOPMENT"
                    : !Unlocked ? "LOCKED"
                    : Completed ? "COMPLETE — REPLAY" : "READY";
            }
        }

        private void ResolveReferences()
        {
            if (panelRenderer == null)
            {
                var portal = transform.Find("Portal");
                if (portal != null) panelRenderer = portal.GetComponent<Renderer>();
            }

            if (statusText == null)
            {
                var status = transform.Find("Status");
                if (status != null) statusText = status.GetComponent<TextMesh>();
            }
        }

        // ---- Construction ----------------------------------------------------

        /// <summary>The door's GameObject name: "HubDoor_" and its display
        /// name, spaces and slashes as underscores. A "/" would make the door
        /// unreachable by GameObject.Find and the browser's SendMessage, which
        /// read it as a path.</summary>
        public static string ObjectName(string displayName) =>
            "HubDoor_" + (displayName ?? "").Replace(' ', '_').Replace('/', '_');

        public static HubDoor Build(Vector3 position, float rotY, string displayName,
            string sceneName, int levelIndex, Color accent, Mode mode = Mode.LevelGate)
        {
            var root = new GameObject(ObjectName(displayName));
            root.transform.position = position;
            root.transform.rotation = Quaternion.Euler(0f, rotY, 0f);

            Material frameMat = BuildKit.MakeStandard(new Color(0.08f, 0.09f, 0.13f), 0.55f, 0.35f);
            Material recessMat = BuildKit.MakeStandard(new Color(0.025f, 0.035f, 0.055f), 0.62f, 0.28f);
            Material trimMat = BuildKit.MakeEmissive(Color.Lerp(accent, Color.white, 0.12f), 0.62f);

            Frame(root.transform, new Vector3(-1.5f, 2f, 0f), new Vector3(0.4f, 4f, 0.5f), frameMat);
            Frame(root.transform, new Vector3(1.5f, 2f, 0f), new Vector3(0.4f, 4f, 0.5f), frameMat);
            Frame(root.transform, new Vector3(0f, 4.1f, 0f), new Vector3(3.4f, 0.35f, 0.5f), frameMat);

            // The old portal was transparent directly onto the room wall, so
            // wall-light strips visibly crossed through the doorway. A dark
            // recess establishes a real opening; the hologram is now a thin
            // status layer in front of it rather than the door itself.
            BuildKit.SpawnLocal(PrimitiveType.Cube, "PortalBacking", root.transform,
                new Vector3(0f, 2f, -0.17f), Vector3.zero, new Vector3(2.72f, 3.88f, 0.12f),
                recessMat, collider: false);

            InnerTrim(root.transform, "InnerTrim_Left", new Vector3(-1.37f, 2f, -0.285f),
                new Vector3(0.055f, 3.9f, 0.035f), trimMat);
            InnerTrim(root.transform, "InnerTrim_Right", new Vector3(1.37f, 2f, -0.285f),
                new Vector3(0.055f, 3.9f, 0.035f), trimMat);
            InnerTrim(root.transform, "InnerTrim_Top", new Vector3(0f, 3.93f, -0.285f),
                new Vector3(2.78f, 0.055f, 0.035f), trimMat);
            InnerTrim(root.transform, "InnerTrim_Bottom", new Vector3(0f, 0.07f, -0.285f),
                new Vector3(2.78f, 0.055f, 0.035f), trimMat);

            var panel = GameObject.CreatePrimitive(PrimitiveType.Quad);
            panel.name = "Portal";
            panel.transform.SetParent(root.transform, false);
            panel.transform.localPosition = new Vector3(0f, 2f, -0.305f);
            panel.transform.localScale = new Vector3(2.62f, 3.72f, 1f);
            panel.GetComponent<Renderer>().sharedMaterial = BuildKit.MakeHologram(accent);
            // Keep the quad's collider: it's what the interact raycast hits.

            var door = root.AddComponent<HubDoor>();
            door.displayName = displayName;
            door.sceneName = sceneName;
            door.levelIndex = levelIndex;
            door.mode = mode;
            door.panelRenderer = panel.GetComponent<Renderer>();

            BuildKit.MakeSign(root.transform, position + new Vector3(0f, 4.8f, 0f),
                displayName.ToUpperInvariant(), accent, 0.032f);

            var statusGo = new GameObject("Status");
            statusGo.transform.SetParent(root.transform, false);
            statusGo.transform.localPosition = new Vector3(0f, 0.35f, -0.325f);
            var font = HudUI.LoadFont();
            var tm = statusGo.AddComponent<TextMesh>();
            tm.font = font;
            tm.fontSize = 64;
            tm.characterSize = 0.028f;
            tm.fontStyle = FontStyle.Bold;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = new Color(1f, 1f, 1f, 0.9f);
            statusGo.GetComponent<MeshRenderer>().sharedMaterial = BuildKit.TextMaterial();
            WorldTextLayoutIntent.Configure(statusGo, WorldTextLayoutIntent.Mode.Mounted);
            door.statusText = tm;

            return door;
        }

        /// <summary>
        /// Guarantees a way back to the Hub from the room the player STARTS in.
        ///
        /// The two-room levels spawn the player in the briefing room and put
        /// the return door in the task room — which sits behind a door that
        /// only unlocks after the briefing. That traps anyone who wants to
        /// leave early. This adds a return door on the south wall (the wall
        /// the player entered through) whenever every existing one is on the
        /// far side of the divider, and unlocks all of them.
        /// </summary>
        public static void EnsureReachableExit(float dividerZ, Color accent)
        {
            var doors = Object.FindObjectsOfType<HubDoor>();
            bool reachable = false;
            foreach (var d in doors)
            {
                if (d.mode == Mode.Manual) d.SetUnlocked(true); // never trap the player
                if (d.transform.position.z < dividerZ) reachable = true;
            }
            if (reachable) return;

            // x=4 clears the wall columns (every 8m) and the south-wall lockers.
            // rotY 180 turns the readable face back into the room.
            var exit = Build(new Vector3(4f, 0f, -19.2f), 180f, "Return to Hub",
                "Hub", 0, accent, Mode.Manual);
            exit.SetUnlocked(true);
        }

        private static void Frame(Transform parent, Vector3 localPos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "Frame";
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
        }

        private static void InnerTrim(Transform parent, string name, Vector3 localPos,
            Vector3 scale, Material mat)
        {
            BuildKit.SpawnLocal(PrimitiveType.Cube, name, parent, localPos, Vector3.zero,
                scale, mat, collider: false);
        }
    }
}
