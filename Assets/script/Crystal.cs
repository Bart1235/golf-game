using UnityEngine;

/// <summary>
/// 玩家 3D 懸浮標記水晶。
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class PlayerPointer : MonoBehaviour
{
    [Header("水晶形狀")]
    [Tooltip("水晶寬度")]
    public float width = 5f;

    [Tooltip("水晶高度")]
    public float height = 10f;

    [Header("懸浮動畫")]
    [Tooltip("旋轉速度")]
    public float spinSpeed = 90f;

    [Tooltip("上下浮動的速度")]
    public float floatSpeed = 3f;

    [Tooltip("上下浮動的幅度")]
    public float floatAmount = 0.05f;

    private float startY;

    private void Start()
    {
        GenerateCrystalMesh();
        startY = transform.localPosition.y;
    }

    private void Update()
    {
        // 1. 水平自轉
        transform.Rotate(Vector3.up, spinSpeed * Time.deltaTime, Space.Self);

        // 2. 上下平滑浮動
        float newY = startY + Mathf.Sin(Time.time * floatSpeed) * floatAmount;
        transform.localPosition = new Vector3(transform.localPosition.x, newY, transform.localPosition.z);
    }

    /// <summary>
    /// 動態產生 3D 八面體水晶網格。
    /// </summary>
    private void GenerateCrystalMesh()
    {
        Mesh mesh = new Mesh();
        mesh.name = "PlayerPointer_Mesh";

        // 6 個頂點：上下各 1 個，中間 4 個
        Vector3[] vertices = {
            new Vector3(0, height, 0),   // 0: 上頂點
            new Vector3(0, -height, 0),  // 1: 下頂點
            new Vector3(width, 0, 0),    // 2: 右
            new Vector3(-width, 0, 0),   // 3: 左
            new Vector3(0, 0, width),    // 4: 前
            new Vector3(0, 0, -width)    // 5: 後
        };

        // 構成 8 個三角形面
        int[] triangles = {
            0, 2, 4, // 上半部
            0, 4, 3,
            0, 3, 5,
            0, 5, 2,
            1, 4, 2, // 下半部
            1, 3, 4,
            1, 5, 3,
            1, 2, 5
        };

        mesh.vertices = vertices;
        mesh.triangles = triangles;
        mesh.RecalculateNormals();

        GetComponent<MeshFilter>().mesh = mesh;
    }
}
