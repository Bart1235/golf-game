using UnityEngine;

[ExecuteInEditMode] // 讓你在編輯器模式下就能直接看到效果
public class GolfHole : MonoBehaviour
{
    [Header("球洞設定")]
    public float holeRadius = 0.25f;    // 球洞的半徑
    public float outerRadius = 1.0f;   // 外圍草皮的半徑（用來遮住地形鋸齒）
    public int segments = 32;          // 圓形的平滑度（數字越高越圓，32~64就很完美了）
    public float depth = 0.5f;          // 球洞的深度
    public Material grassMaterial;     // 外圍草皮的材質球

    [ContextMenu("產生高爾夫球洞")]
    public void GenerateHole()
    {
        // 先確保有這些元件
        MeshFilter meshFilter = GetComponent<MeshFilter>();
        if (meshFilter == null) meshFilter = gameObject.AddComponent<MeshFilter>();

        MeshRenderer meshRenderer = GetComponent<MeshRenderer>();
        if (meshRenderer == null) meshRenderer = gameObject.AddComponent<MeshRenderer>();
        
        if (grassMaterial != null) meshRenderer.sharedMaterial = grassMaterial;

        Mesh mesh = new Mesh();
        mesh.name = "GolfHole";

        // 頂點數量：外圈 + 內圈邊緣 + 底部的圓心 + 底部邊緣
        int vCount = segments * 4 + 1;
        Vector3[] vertices = new Vector3[vCount];
        int v = 0;

        // 1. 生成外圈頂點 (草皮表面)
        for (int i = 0; i < segments; i++)
        {
            float angle = i * Mathf.PI * 2 / segments;
            vertices[v++] = new Vector3(Mathf.Cos(angle) * outerRadius, 0, Mathf.Sin(angle) * outerRadius);
        }

        // 2. 生成內圈邊緣頂點 (洞口表面)
        for (int i = 0; i < segments; i++)
        {
            float angle = i * Mathf.PI * 2 / segments;
            vertices[v++] = new Vector3(Mathf.Cos(angle) * holeRadius, 0, Mathf.Sin(angle) * holeRadius);
        }

        // 3. 生成洞底邊緣頂點
        for (int i = 0; i < segments; i++)
        {
            float angle = i * Mathf.PI * 2 / segments;
            vertices[v++] = new Vector3(Mathf.Cos(angle) * holeRadius, -depth, Mathf.Sin(angle) * holeRadius);
        }

        // 4. 洞底中心點
        int centerIndex = v;
        vertices[v++] = new Vector3(0, -depth, 0);

        // 建立三角面
        System.Collections.Generic.List<int> triangles = new System.Collections.Generic.List<int>();

        // 上方表面草皮 (外圈到內圈)
        for (int i = 0; i < segments; i++)
        {
            int next = (i + 1) % segments;
            triangles.Add(i);
            triangles.Add(next);
            triangles.Add(i + segments);

            triangles.Add(next);
            triangles.Add(next + segments);
            triangles.Add(i + segments);
        }

        // 洞的內壁 (往下深下去的管狀部分)
        int innerOffset = segments;
        int bottomOffset = segments * 2;
        for (int i = 0; i < segments; i++)
        {
            int next = (i + 1) % segments;
            triangles.Add(i + innerOffset);
            triangles.Add(next + innerOffset + segments);
            triangles.Add(next + innerOffset);

            triangles.Add(i + innerOffset);
            triangles.Add(i + innerOffset + segments);
            triangles.Add(next + innerOffset + segments);
        }

        // 洞的底部圓形
        for (int i = 0; i < segments; i++)
        {
            int next = (i + 1) % segments;
            triangles.Add(centerIndex);
            triangles.Add(next + bottomOffset);
            triangles.Add(i + bottomOffset);
        }

        mesh.vertices = vertices;
        mesh.triangles = triangles.ToArray();
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();

        meshFilter.mesh = mesh;

        // 自動加上碰撞器
        MeshCollider meshCollider = GetComponent<MeshCollider>();
        if (meshCollider == null) meshCollider = gameObject.AddComponent<MeshCollider>();
        meshCollider.sharedMesh = mesh;

        Debug.Log("球洞模型生成成功！");
    }

    [ContextMenu("撤回 / 清除球洞模型")]
    public void ClearHole()
    {
        // 清除網格
        MeshFilter meshFilter = GetComponent<MeshFilter>();
        if (meshFilter != null)
        {
            if (Application.isPlaying)
            {
                Destroy(meshFilter.mesh);
            }
            else
            {
                DestroyImmediate(meshFilter.sharedMesh);
            }
            meshFilter.mesh = null;
        }

        // 清除碰撞網格
        MeshCollider meshCollider = GetComponent<MeshCollider>();
        if (meshCollider != null)
        {
            meshCollider.sharedMesh = null;
        }

        Debug.Log("球洞模型已成功撤回與清除！");
    }
}
