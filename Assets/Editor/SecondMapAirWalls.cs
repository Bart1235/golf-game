#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

internal static class SecondMapAirWalls
{
    private const string GroupName = "SecondMap_ContourAirWalls";
    private const string OldGroupName = "SecondMap_AirWalls";
    private const string GreenGuid = "c4e7b3c44a421e94ea85f4b2c61b0715";
    private const string BoundaryGuid = "5fdec1c89c13b51409f9f5c56693f582";
    private const float HeightAboveCourse = 50f;
    private const float Thickness = 0.6f;
    private const float Step = 0.25f;
    private static readonly Vector2Int[] Neighbors =
        { Vector2Int.right, Vector2Int.left, Vector2Int.up, Vector2Int.down };
    private static readonly List<Vector3> PreviewLines = new List<Vector3>();
    private static Scene previewScene;

    [MenuItem("Tools/SecondMap Air Walls/Clear Preview")]
    private static void ClearPreview()
    {
        SceneView.duringSceneGui -= DrawPreview;
        PreviewLines.Clear();
        SceneView.RepaintAll();
    }

    private static void DrawPreview(SceneView view)
    {
        if (SceneManager.GetActiveScene() != previewScene || PreviewLines.Count == 0) return;
        using (new Handles.DrawingScope(Color.cyan))
            Handles.DrawLines(PreviewLines.ToArray());
    }

    [MenuItem("Tools/SecondMap Air Walls/1 - Preview")]
    private static void Preview() => Run(false);

    [MenuItem("Tools/SecondMap Air Walls/2 - Apply")]
    private static void Apply() => Run(true);

    private static void Run(bool apply)
    {
        Scene scene = SceneManager.GetActiveScene();
        if (EditorApplication.isPlayingOrWillChangePlaymode || !scene.isLoaded)
            return;

        var roots = scene.GetRootGameObjects().Where(go => go.name == "SecondMap").ToArray();
        if (roots.Length != 1 || !roots[0].activeInHierarchy)
        {
            EditorUtility.DisplayDialog("SecondMap Air Walls",
                "Open a scene with exactly one active root named SecondMap.", "OK");
            return;
        }

        var map = roots[0];
        var green = AssetDatabase.LoadAssetAtPath<PhysicMaterial>(AssetDatabase.GUIDToAssetPath(GreenGuid));
        var boundary = AssetDatabase.LoadAssetAtPath<PhysicMaterial>(AssetDatabase.GUIDToAssetPath(BoundaryGuid));
        if (green == null || boundary == null)
        {
            EditorUtility.DisplayDialog("SecondMap Air Walls", "Missing PM_Green or PM_Boundary.", "OK");
            return;
        }

        var surfaces = map.GetComponentsInChildren<MeshCollider>()
            .Where(c => c.enabled && !c.isTrigger && c.sharedMesh != null && c.attachedRigidbody == null &&
                (c.sharedMaterial == green || c.sharedMaterial == boundary)).ToArray();
        if (surfaces.Length == 0)
        {
            EditorUtility.DisplayDialog("SecondMap Air Walls", "No configured course colliders found.", "OK");
            return;
        }

        Physics.SyncTransforms();
        Bounds course = surfaces[0].bounds;
        foreach (MeshCollider surface in surfaces)
            course.Encapsulate(surface.bounds);

        var edges = TraceEdges(surfaces, course);
        if (edges.Count == 0)
        {
            EditorUtility.DisplayDialog("SecondMap Air Walls", "No perimeter could be sampled.", "OK");
            return;
        }

        float bottom = course.min.y - 5f;
        float top = course.max.y + HeightAboveCourse;
        string summary = $"{scene.name}\nCourse colliders: {surfaces.Length}\n" +
            $"Perimeter segments: {edges.Count}\nWall Y: {bottom:F2} to {top:F2}";
        if (!apply)
        {
            ClearPreview();
            previewScene = scene;
            foreach (var edge in edges)
            {
                PreviewLines.Add(new Vector3(edge.a.x, course.max.y + 0.5f, edge.a.y));
                PreviewLines.Add(new Vector3(edge.b.x, course.max.y + 0.5f, edge.b.y));
            }
            SceneView.duringSceneGui += DrawPreview;
            SceneView.RepaintAll();
            EditorUtility.DisplayDialog("SecondMap Air Walls - Preview", summary, "OK");
            return;
        }

        if (scene.GetRootGameObjects().Any(go => go.name == GroupName))
        {
            EditorUtility.DisplayDialog("SecondMap Air Walls",
                "The wall group already exists. Adjust its BoxColliders in the Inspector.", "OK");
            return;
        }

        Undo.IncrementCurrentGroup();
        int undoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Add SecondMap air walls");
        // Keep world-axis alignment even if the imported map root was rotated or scaled.
        var group = new GameObject(GroupName);
        SceneManager.MoveGameObjectToScene(group, scene);
        Undo.RegisterCreatedObjectUndo(group, "Create SecondMap wall group");
        for (int i = 0; i < edges.Count; i++)
        {
            var edge = edges[i];
            Vector2 center = (edge.a + edge.b) * 0.5f;
            var size = new Vector3(Mathf.Abs(edge.b.x - edge.a.x) + Thickness, top - bottom,
                Mathf.Abs(edge.b.y - edge.a.y) + Thickness);
            AddWall(group.transform, $"AirWall_{i + 1:D3}",
                new Vector3(center.x, (top + bottom) * 0.5f, center.y), size);
        }
        var oldGroup = scene.GetRootGameObjects().FirstOrDefault(go => go.name == OldGroupName);
        if (oldGroup != null)
        {
            Undo.RecordObject(oldGroup, "Disable rectangular SecondMap walls");
            oldGroup.SetActive(false);
        }
        ClearPreview();
        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(scene);
        Selection.activeGameObject = group;
        Debug.Log("SecondMap air walls created. Inspect and save the scene.\n" + summary, group);
    }

    private static List<(Vector2 a, Vector2 b)> TraceEdges(MeshCollider[] surfaces, Bounds course)
    {
        var edges = new List<(Vector2 a, Vector2 b)>();
        int width = Mathf.CeilToInt(course.size.x / Step) + 4;
        int depth = Mathf.CeilToInt(course.size.z / Step) + 4;
        if ((long)width * depth > 12000000) return edges;
        var origin = new Vector2(course.min.x - 2 * Step, course.min.z - 2 * Step);
        var covered = new bool[width, depth];
        foreach (var surface in surfaces)
        {
            Bounds b = surface.bounds;
            int firstX = Mathf.Max(1, Mathf.FloorToInt((b.min.x - origin.x) / Step));
            int lastX = Mathf.Min(width - 2, Mathf.CeilToInt((b.max.x - origin.x) / Step));
            int firstZ = Mathf.Max(1, Mathf.FloorToInt((b.min.z - origin.y) / Step));
            int lastZ = Mathf.Min(depth - 2, Mathf.CeilToInt((b.max.z - origin.y) / Step));
            for (int x = firstX; x <= lastX; x++)
                for (int z = firstZ; z <= lastZ; z++)
                {
                    if (covered[x, z]) continue;
                    var start = new Vector3(origin.x + (x + 0.5f) * Step, b.max.y + 1f,
                        origin.y + (z + 0.5f) * Step);
                    covered[x, z] = surface.Raycast(new Ray(start, Vector3.down), out _, b.size.y + 2f);
                }
        }

        // Bridge one-cell seams between adjacent tiles before tracing the outside.
        var solid = (bool[,])covered.Clone();
        for (int x = 1; x < width - 1; x++)
            for (int z = 1; z < depth - 1; z++)
                solid[x, z] |= (covered[x - 1, z] && covered[x + 1, z]) ||
                    (covered[x, z - 1] && covered[x, z + 1]);

        // Flood only the outside so enclosed features such as the cup stay playable.
        var outside = new bool[width, depth];
        var queue = new Queue<Vector2Int>();
        outside[0, 0] = true;
        queue.Enqueue(Vector2Int.zero);
        while (queue.Count > 0)
        {
            var cell = queue.Dequeue();
            foreach (var offset in Neighbors)
            {
                var next = cell + offset;
                if (next.x < 0 || next.x >= width || next.y < 0 || next.y >= depth ||
                    solid[next.x, next.y] || outside[next.x, next.y]) continue;
                outside[next.x, next.y] = true;
                queue.Enqueue(next);
            }
        }

        // Merge consecutive edges in the same direction into one BoxCollider.
        for (int x = 1; x < width; x++)
            for (int z = 1; z < depth;)
            {
                bool left = outside[x - 1, z];
                if (left == outside[x, z]) { z++; continue; }
                int start = z++;
                while (z < depth && outside[x - 1, z] == left && outside[x, z] != left) z++;
                edges.Add((origin + new Vector2(x, start) * Step, origin + new Vector2(x, z) * Step));
            }
        for (int z = 1; z < depth; z++)
            for (int x = 1; x < width;)
            {
                bool below = outside[x, z - 1];
                if (below == outside[x, z]) { x++; continue; }
                int start = x++;
                while (x < width && outside[x, z - 1] == below && outside[x, z] != below) x++;
                edges.Add((origin + new Vector2(start, z) * Step, origin + new Vector2(x, z) * Step));
            }
        return edges;
    }

    private static void AddWall(Transform parent, string name, Vector3 position, Vector3 size)
    {
        var wall = new GameObject(name);
        SceneManager.MoveGameObjectToScene(wall, parent.gameObject.scene);
        wall.transform.SetParent(parent, false);
        wall.transform.position = position;
        wall.AddComponent<BoxCollider>().size = size;
        Undo.RegisterCreatedObjectUndo(wall, "Create SecondMap air wall");
    }
}
#endif
