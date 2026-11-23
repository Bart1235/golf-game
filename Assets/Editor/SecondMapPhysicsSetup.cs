#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Restore ONLY the SecondMap collider/material setup that was confirmed in the
/// Unity Inspector screenshots. Designed for Unity 2022.3 and scene instances.
/// Does not modify the first map, UI, prefabs, ball scripts or cup mechanics.
/// </summary>
internal static class SecondMapPhysicsSetup
{
    private const string MapRootName = "SecondMap";
    private const string MaterialFolder = "Assets/PhysicsMaterial/NewMapPhysicsMaterial/";
    private const string GreenAsset = MaterialFolder + "PM_Green.physicMaterial";
    private const string BoundaryAsset = MaterialFolder + "PM_Boundary.physicMaterial";

    private enum Surface { Green, Boundary }

    // Names verified from the user's SecondMap hierarchy and previous setup.
    // Unity's duplicate suffixes (e.g. block (4)) are stripped automatically.
    private static readonly Dictionary<string, Surface> Rules =
        new Dictionary<string, Surface>(StringComparer.Ordinal)
    {
        { "block", Surface.Green },
        { "open", Surface.Green },
        { "end", Surface.Green },
        { "corner", Surface.Green },
        { "round-corner-c", Surface.Green },
        { "skew-corner", Surface.Green },
        { "spline-concave-straight-bend", Surface.Green },
        { "spline-concave-corner-small", Surface.Green },
        { "narrow-round", Surface.Green },
        { "narrow-block", Surface.Green },
        { "hill-round", Surface.Green },
        { "tunnel-double", Surface.Green },
        { "hole-open", Surface.Green },

        { "castle", Surface.Boundary },
        { "obstacle-triangle", Surface.Boundary },
        { "obstacle-diamond", Surface.Boundary },
        { "bump-down-walls", Surface.Boundary }
    };

    private sealed class Target
    {
        public GameObject GameObject;
        public Surface Surface;
        public string Path;
    }

    private sealed class Scan
    {
        public readonly List<Target> Targets = new List<Target>();
        public readonly List<string> UnmappedMeshObjects = new List<string>();
    }

    [MenuItem("Tools/SecondMap Physics/1 - Preview (no changes)")]
    private static void Preview()
    {
        Transform root = FindMapRoot();
        if (root == null) return;

        Scan scan = ScanChildren(root);
        StringBuilder sb = new StringBuilder();
        sb.AppendLine("=== SecondMap Physics / PREVIEW ===");
        sb.AppendLine("Active Scene: " + root.gameObject.scene.path);
        sb.AppendLine("Configured targets: " + scan.Targets.Count);
        foreach (Target target in scan.Targets)
        {
            MeshFilter filter = target.GameObject.GetComponent<MeshFilter>();
            MeshCollider collider = target.GameObject.GetComponent<MeshCollider>();
            string status = filter == null || filter.sharedMesh == null
                ? "WARNING: missing MeshFilter/mesh"
                : collider == null ? "ADD MeshCollider" : "CHECK/UPDATE MeshCollider";
            sb.AppendLine("  " + target.Path + " : " + target.Surface + " : " + status);
        }

        AppendUnmapped(sb, scan);
        AppendCupStatus(sb, root);
        sb.AppendLine("No files or scene objects were changed.");
        Debug.Log(sb.ToString());
        EditorUtility.DisplayDialog("SecondMap Physics - Preview",
            "Found " + scan.Targets.Count + " mapped objects.\n" +
            "Preview details are in Window > General > Console.\n" +
            "The scene has NOT been modified.", "OK");
    }

    [MenuItem("Tools/SecondMap Physics/2 - Apply Colliders + Materials")]
    private static void Apply()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            EditorUtility.DisplayDialog("SecondMap Physics", "Stop Play Mode before applying.", "OK");
            return;
        }

        Transform root = FindMapRoot();
        if (root == null) return;

        PhysicMaterial green = AssetDatabase.LoadAssetAtPath<PhysicMaterial>(GreenAsset);
        PhysicMaterial boundary = AssetDatabase.LoadAssetAtPath<PhysicMaterial>(BoundaryAsset);
        if (green == null || boundary == null)
        {
            EditorUtility.DisplayDialog("SecondMap Physics - Missing Assets",
                "Required Physic Materials not found:\n" + GreenAsset + "\n" + BoundaryAsset +
                "\n\nNo changes made. Verify this project's material paths.", "OK");
            return;
        }

        Scan scan = ScanChildren(root);
        if (scan.Targets.Count == 0)
        {
            EditorUtility.DisplayDialog("SecondMap Physics", "No matching terrain objects found. No changes made.", "OK");
            return;
        }

        if (!EditorUtility.DisplayDialog("Apply SecondMap Physics?",
            "This updates ONLY recognized children of the root 'SecondMap' in the active scene.\n\n" +
            "Targets: " + scan.Targets.Count + "\n" +
            "Green: PM_Green; obstacles: PM_Boundary.\n" +
            "cup / cupbottom / Flag / UI / first map stay untouched.\n\n" +
            "This can be undone with Ctrl+Z before saving.\n" +
            "Make a scene backup if you need a persistent rollback.",
            "Apply", "Cancel"))
        {
            return;
        }

        Undo.IncrementCurrentGroup();
        int undoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Restore SecondMap physics colliders");

        int added = 0, updated = 0, unchanged = 0, skipped = 0;
        List<string> warnings = new List<string>();

        foreach (Target target in scan.Targets)
        {
            GameObject go = target.GameObject;
            MeshFilter filter = go.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null)
            {
                ++skipped;
                warnings.Add(target.Path + ": missing MeshFilter or mesh");
                continue;
            }

            Rigidbody rb = go.GetComponent<Rigidbody>();
            if (rb != null && !rb.isKinematic)
            {
                ++skipped;
                warnings.Add(target.Path + ": dynamic Rigidbody - refusing a non-convex MeshCollider");
                continue;
            }

            MeshCollider collider = go.GetComponent<MeshCollider>();
            if (collider == null)
            {
                Collider[] existing = go.GetComponents<Collider>();
                bool hasSolidCollider = false;
                foreach (Collider other in existing)
                {
                    if (other != null && !other.isTrigger) hasSolidCollider = true;
                }
                if (hasSolidCollider)
                {
                    ++skipped;
                    warnings.Add(target.Path + ": an existing solid non-MeshCollider was found; not adding an overlapping Collider");
                    continue;
                }
                collider = Undo.AddComponent<MeshCollider>(go);
                ++added;
            }

            PhysicMaterial material = target.Surface == Surface.Green ? green : boundary;
            bool needsUpdate = collider.sharedMesh != filter.sharedMesh ||
                               collider.sharedMaterial != material ||
                               collider.convex || collider.isTrigger || !collider.enabled;
            if (needsUpdate)
            {
                Undo.RecordObject(collider, "Configure SecondMap MeshCollider");
                collider.convex = false;
                collider.isTrigger = false;
                collider.sharedMesh = filter.sharedMesh;
                collider.sharedMaterial = material;
                collider.enabled = true;
                EditorUtility.SetDirty(collider);
                if (PrefabUtility.IsPartOfPrefabInstance(collider))
                    PrefabUtility.RecordPrefabInstancePropertyModifications(collider);
                ++updated;
            }
            else
            {
                ++unchanged;
            }
        }

        Undo.CollapseUndoOperations(undoGroup);
        if (added + updated > 0)
            EditorSceneManager.MarkSceneDirty(root.gameObject.scene);

        StringBuilder log = new StringBuilder();
        log.AppendLine("=== SecondMap Physics / APPLY ===");
        log.AppendLine("Found " + scan.Targets.Count + " targets; new MeshColliders: " + added +
                       "; configured: " + updated + "; already correct: " + unchanged +
                       "; skipped: " + skipped + ".");
        foreach (string warning in warnings) log.AppendLine("WARNING: " + warning);
        AppendUnmapped(log, scan);
        AppendCupStatus(log, root);
        log.AppendLine("No scene UI, first-map objects, ball prefabs or source Physic Material assets were edited.");
        log.AppendLine("Please inspect the scene and press Ctrl+S when satisfied.");
        Debug.Log(log.ToString());

        EditorUtility.DisplayDialog("SecondMap Physics - Applied",
            "Added MeshColliders: " + added + "\n" +
            "Configured/updated: " + updated + "\n" +
            "Already correct: " + unchanged + "\n" +
            "Skipped: " + skipped + "\n\n" +
            "See Console for details, then save Scene with Ctrl+S.", "OK");
    }

    [MenuItem("Tools/SecondMap Physics/3 - Validate Setup")]
    private static void Validate()
    {
        Transform root = FindMapRoot();
        if (root == null) return;
        PhysicMaterial green = AssetDatabase.LoadAssetAtPath<PhysicMaterial>(GreenAsset);
        PhysicMaterial boundary = AssetDatabase.LoadAssetAtPath<PhysicMaterial>(BoundaryAsset);
        Scan scan = ScanChildren(root);
        List<string> errors = new List<string>();
        int good = 0;

        if (green == null) errors.Add("Material asset missing: " + GreenAsset);
        if (boundary == null) errors.Add("Material asset missing: " + BoundaryAsset);

        foreach (Target target in scan.Targets)
        {
            GameObject go = target.GameObject;
            MeshFilter filter = go.GetComponent<MeshFilter>();
            MeshCollider collider = go.GetComponent<MeshCollider>();
            PhysicMaterial material = target.Surface == Surface.Green ? green : boundary;
            if (filter == null || filter.sharedMesh == null)
                errors.Add(target.Path + ": MeshFilter/mesh missing");
            else if (collider == null)
                errors.Add(target.Path + ": MeshCollider missing");
            else if (!collider.enabled || collider.convex || collider.isTrigger ||
                     collider.sharedMesh != filter.sharedMesh || collider.sharedMaterial != material)
                errors.Add(target.Path + ": MeshCollider properties or material do not match");
            else
                ++good;
        }

        StringBuilder sb = new StringBuilder();
        sb.AppendLine("=== SecondMap Physics / VALIDATION ===");
        sb.AppendLine("Validated " + good + "/" + scan.Targets.Count + " recognized objects.");
        foreach (string error in errors) sb.AppendLine("ISSUE: " + error);
        AppendUnmapped(sb, scan);
        AppendCupStatus(sb, root);
        sb.AppendLine("This checks serialized settings; actual collision and hole capture still need Play Mode tests.");
        Debug.Log(sb.ToString());
        EditorUtility.DisplayDialog("SecondMap Physics - Validation",
            "Recognized objects: " + scan.Targets.Count + "\n" +
            "Matching settings: " + good + "\n" +
            "Issues: " + errors.Count + "\n\n" +
            "See Console for individual items and untouched cup status.", "OK");
    }

    private static Transform FindMapRoot()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || !scene.isLoaded)
        {
            EditorUtility.DisplayDialog("SecondMap Physics", "No loaded active Scene.", "OK");
            return null;
        }

        Transform found = null;
        foreach (GameObject go in scene.GetRootGameObjects())
        {
            if (go.name != MapRootName) continue;
            if (found != null)
            {
                EditorUtility.DisplayDialog("SecondMap Physics",
                    "Multiple root objects named 'SecondMap' exist. Resolve duplicates first.", "OK");
                return null;
            }
            found = go.transform;
        }

        if (found == null)
            EditorUtility.DisplayDialog("SecondMap Physics",
                "Root GameObject 'SecondMap' not found in the ACTIVE scene.\n" +
                "Open Assets/Scenes/Golf_Club_Scene.unity, then retry.", "OK");
        return found;
    }

    private static Scan ScanChildren(Transform root)
    {
        Scan scan = new Scan();
        Walk(root, "SecondMap", scan);
        return scan;
    }

    private static void Walk(Transform parent, string prefix, Scan scan)
    {
        foreach (Transform child in parent)
        {
            string path = prefix + "/" + child.name;
            string name = Regex.Replace(child.name, @" \(\d+\)$", "");
            Surface surface;
            if (Rules.TryGetValue(name, out surface))
            {
                scan.Targets.Add(new Target
                {
                    GameObject = child.gameObject,
                    Surface = surface,
                    Path = path
                });
            }
            else if (child.GetComponent<MeshFilter>() != null &&
                     name != "cup" && name != "cupbottom" && name != "default")
            {
                // Inform the user instead of guessing a collision setup for an unknown mesh.
                scan.UnmappedMeshObjects.Add(path);
            }
            Walk(child, path, scan);
        }
    }

    private static void AppendUnmapped(StringBuilder sb, Scan scan)
    {
        if (scan.UnmappedMeshObjects.Count == 0) return;
        sb.AppendLine("Unmapped mesh objects (NOT modified; inspect manually if needed):");
        foreach (string name in scan.UnmappedMeshObjects) sb.AppendLine("  " + name);
    }

    private static void AppendCupStatus(StringBuilder sb, Transform root)
    {
        Transform cup = root.Find("cup");
        if (cup == null)
        {
            sb.AppendLine("NOTE: SecondMap/cup not found. Tool intentionally does not create or modify cups.");
            return;
        }

        MeshCollider solid = cup.GetComponent<MeshCollider>();
        SphereCollider trigger = cup.GetComponent<SphereCollider>();
        Component magnet = cup.GetComponent("HoleMagnet");
        Transform bottom = cup.Find("cupbottom");
        BoxCollider bottomCollider = bottom != null ? bottom.GetComponent<BoxCollider>() : null;
        sb.AppendLine("Untouched cup check: mesh=" + (solid != null) +
                      ", sphereTrigger=" + (trigger != null && trigger.isTrigger) +
                      ", HoleMagnet=" + (magnet != null) +
                      ", cupbottom BoxCollider=" + (bottomCollider != null) + ".");
    }
}
#endif
