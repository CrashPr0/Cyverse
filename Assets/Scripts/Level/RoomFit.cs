using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Cyverse.Interaction;

namespace Cyverse.Level
{
    /// <summary>
    /// Shrinks rooms that are bigger than what they hold. Every level is
    /// built in the same 40 x 40 m shell split by a divider at z = 2, so a
    /// briefing room with one screen and an exit door was 40 m wide, and the
    /// Forensics lab was a 40 m hall around one desk. Survey testers said
    /// some rooms were too big, with long empty walks.
    ///
    /// After the level and its polish passes are built, this adds inner side
    /// walls to each half of the shell, a few metres outside the furthest
    /// thing the player uses there. Decor mounted on the old side walls
    /// (wall screens, signs) slides in with them; lights left outside are
    /// switched off. A half whose tasks already use most of the width (the
    /// Level 1 and Level 2 task rooms) is left alone. Runtime only: scene
    /// files and factories keep their layout, so this can be turned off by
    /// removing it from <see cref="Scenes"/>.
    /// </summary>
    public class RoomFit : MonoBehaviour
    {
        /// <summary>Scenes this applies to. The Hub and the Level 4 game room
        /// are designed around their full width.</summary>
        public static readonly string[] Scenes = { "Level1_IAM", "Level2_CyberDefense", "Level3_Forensics" };

        /// <summary>Narrowest a half may get, in metres from the centre line.
        /// 12.5 keeps the ceiling light rows (x = ±12) inside.</summary>
        public const float MinHalfWidth = 12.5f;
        /// <summary>Clear floor kept beyond the furthest station.</summary>
        public const float Margin = 3f;
        /// <summary>A half wider than this after fitting is left as it is.</summary>
        public const float MaxFittedHalfWidth = 16.5f;

        private const float OldInnerFace = 19.5f;
        private const float DividerZ = 2f;
        private const float ShellZ = 19.5f;

        /// <summary>Half-widths applied in this scene, south (briefing) half
        /// and north (task) half; 0 where nothing changed. For tests.</summary>
        public static float SouthHalfWidth { get; private set; }
        public static float NorthHalfWidth { get; private set; }

        public static void Ensure(GameObject host)
        {
            SouthHalfWidth = NorthHalfWidth = 0f;
            if (host == null || host.GetComponent<RoomFit>() != null) return;
            string scene = SceneManager.GetActiveScene().name;
            if (System.Array.IndexOf(Scenes, scene) < 0) return;
            host.AddComponent<RoomFit>();
        }

        private IEnumerator Start()
        {
            // Polish passes build in their own Start; let them finish first.
            yield return null;
            yield return null;
            Apply();
        }

        /// <summary>Fits both halves now. Idempotent.</summary>
        public static void Apply()
        {
            if (GameObject.Find("RoomFit_Walls") != null) return;
            GameObject east = FindShellWall("Wall_East");
            GameObject west = FindShellWall("Wall_West");
            if (east == null || west == null) return;

            var root = new GameObject("RoomFit_Walls");
            SouthHalfWidth = FitHalf(root.transform, east, -ShellZ, DividerZ);
            NorthHalfWidth = FitHalf(root.transform, east, DividerZ, ShellZ);
        }

        /// <summary>The shell's own side wall (not a copy built for a room
        /// seen through a window, which sits far from z = 0).</summary>
        private static GameObject FindShellWall(string name)
        {
            foreach (Transform t in FindObjectsOfType<Transform>())
                if (t.name == name && Mathf.Abs(t.position.z) < 1f && Mathf.Abs(Mathf.Abs(t.position.x) - 20f) < 1f)
                    return t.gameObject;
            return null;
        }

        private static float FitHalf(Transform root, GameObject shellWall, float zMin, float zMax)
        {
            float furthest = 0f;
            foreach (MonoBehaviour b in FindObjectsOfType<MonoBehaviour>())
            {
                if (!(b is IInteractable) && !(b is HubDoor) && !(b is LockedDoor)) continue;
                Vector3 p = b.transform.position;
                if (p.z < zMin - 0.5f || p.z > zMax + 0.5f) continue;
                furthest = Mathf.Max(furthest, Mathf.Abs(p.x));
            }
            float half = Mathf.Max(MinHalfWidth, Mathf.Ceil(furthest + Margin));
            // Furniture standing across the new wall line (a reception desk,
            // a planter) pushes the wall out past it rather than poking through.
            half = Mathf.Max(half, FurthestStraddler(half, zMin, zMax) + 0.3f);
            if (half > MaxFittedHalfWidth) return 0f;

            float length = zMax - zMin;
            float zCentre = (zMin + zMax) * 0.5f;
            float height = shellWall.transform.localScale.y;
            Material wallMat = shellWall.GetComponent<Renderer>() != null
                ? shellWall.GetComponent<Renderer>().sharedMaterial : null;

            foreach (int side in new[] { -1, 1 })
            {
                var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                wall.name = side > 0 ? "RoomFit_Wall_E" : "RoomFit_Wall_W";
                wall.transform.SetParent(root, false);
                wall.transform.position = new Vector3(side * (half + 0.5f), height * 0.5f, zCentre);
                wall.transform.localScale = new Vector3(1f, height, length);
                if (wallMat != null) wall.GetComponent<Renderer>().sharedMaterial = wallMat;
                wall.isStatic = true;

                // Repeat the shell's skirting and light strip on the new face.
                string s = side > 0 ? "E" : "W";
                CloneTrim("Strip_" + s, root, side * (half - 0.05f), zCentre, length);
                CloneTrim("Trim_" + s, root, side * (half + 0.1f), zCentre, length);
            }

            SlideWallDecor(half, zMin, zMax);
            DarkenOutside(half, zMin, zMax);
            return half;
        }

        private static void CloneTrim(string name, Transform root, float x, float zCentre, float length)
        {
            GameObject source = GameObject.Find(name);
            if (source == null) return;
            GameObject copy = Instantiate(source, root);
            copy.name = "RoomFit_" + name;
            Vector3 p = source.transform.position;
            copy.transform.position = new Vector3(x, p.y, zCentre);
            Vector3 s = source.transform.lossyScale;
            copy.transform.localScale = new Vector3(s.x, s.y, length - 0.4f);
        }

        private static bool IsShell(string name) =>
            name.StartsWith("Wall_") || name.StartsWith("Strip_") || name.StartsWith("Trim_") ||
            name.StartsWith("Divider") || name.StartsWith("Floor") || name.StartsWith("Ceiling") ||
            name.StartsWith("RoomFit_") || name == "Player";

        /// <summary>Moves things mounted on the old side walls in to the new
        /// ones: the smallest whole objects whose centre sits against the old
        /// wall, within this half.</summary>
        private static void SlideWallDecor(float half, float zMin, float zMax)
        {
            var moves = new List<Transform>();
            foreach (GameObject go in SceneManager.GetActiveScene().GetRootGameObjects())
                Collect(go.transform, half, zMin, zMax, moves);
            float shift = OldInnerFace - half;
            foreach (Transform t in moves)
                t.position += new Vector3(t.position.x > 0f ? -shift : shift, 0f, 0f);
        }

        private static void Collect(Transform t, float half, float zMin, float zMax, List<Transform> moves)
        {
            if (IsShell(t.name) || t.GetComponent<IInteractable>() != null) return;
            if (!Bounds(t, out Bounds b)) return;
            bool compact = b.size.x <= 3f && b.size.z <= 12f;
            if (compact)
            {
                float ax = Mathf.Abs(b.center.x);
                if (ax >= 17.5f && ax <= 20.4f && b.center.z > zMin && b.center.z < zMax)
                    moves.Add(t);
                return;
            }
            for (int i = 0; i < t.childCount; i++) Collect(t.GetChild(i), half, zMin, zMax, moves);
        }

        /// <summary>The far edge of the widest compact object that crosses the
        /// line |x| = half in this half (not decor on the old side walls,
        /// which moves in), or 0.</summary>
        private static float FurthestStraddler(float half, float zMin, float zMax)
        {
            float edge = 0f;
            var compact = new List<Transform>();
            foreach (GameObject go in SceneManager.GetActiveScene().GetRootGameObjects())
                CollectCompact(go.transform, compact);
            foreach (Transform t in compact)
            {
                if (!Bounds(t, out Bounds b)) continue;
                if (b.center.z <= zMin || b.center.z >= zMax) continue;
                float near = Mathf.Min(Mathf.Abs(b.min.x), Mathf.Abs(b.max.x));
                float far = Mathf.Max(Mathf.Abs(b.min.x), Mathf.Abs(b.max.x));
                if (Mathf.Sign(b.min.x) != Mathf.Sign(b.max.x)) continue; // spans the centre line
                if (far >= 17.5f) continue;                                // on the old wall: moves in
                if (near < half && far > half) edge = Mathf.Max(edge, far);
            }
            return edge;
        }

        private static void CollectCompact(Transform t, List<Transform> into)
        {
            if (IsShell(t.name)) return;
            if (!Bounds(t, out Bounds b)) return;
            if (b.size.x <= 6f && b.size.z <= 12f) { into.Add(t); return; }
            for (int i = 0; i < t.childCount; i++) CollectCompact(t.GetChild(i), into);
        }

        private static bool Bounds(Transform t, out Bounds bounds)
        {
            bounds = default;
            bool any = false;
            foreach (Renderer r in t.GetComponentsInChildren<Renderer>())
            {
                if (!any) { bounds = r.bounds; any = true; }
                else bounds.Encapsulate(r.bounds);
            }
            return any;
        }

        /// <summary>Lights left behind the new walls would only waste time.</summary>
        private static void DarkenOutside(float half, float zMin, float zMax)
        {
            foreach (Light l in FindObjectsOfType<Light>())
            {
                if (l.type == LightType.Directional) continue;
                Vector3 p = l.transform.position;
                if (p.z <= zMin || p.z >= zMax) continue;
                if (Mathf.Abs(p.x) > half + 1f) l.enabled = false;
            }
        }
    }
}
