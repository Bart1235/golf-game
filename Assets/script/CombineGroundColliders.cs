using UnityEngine;
using UnityEngine.Rendering;
using System.Collections.Generic;

public class CombineGroundColliders : MonoBehaviour
{
    [Header("只合併這個 Tag 的物件（若留空則合併所有子物件）")]
    public string groundTag = "Ground";

    void Awake()
    {
        // 取得所有子物件的 MeshFilter
        MeshFilter[] allMeshFilters = GetComponentsInChildren<MeshFilter>();
        
        List<CombineInstance> combineList = new List<CombineInstance>();
        PhysicMaterial sharedMat = null;

        foreach (var mf in allMeshFilters)
        {
            // 如果沒設定 Tag，或是 Tag 匹配才進行合併
            if (string.IsNullOrEmpty(groundTag) || mf.CompareTag(groundTag))
            {
                CombineInstance ci = new CombineInstance();
                ci.mesh = mf.sharedMesh;
                
                // 💡 關鍵修正：計算相對於父物件（this.transform）的世界轉換矩陣，避免碰撞體位置跑偏
                ci.transform = transform.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                combineList.Add(ci);

                // 抓取第一個地面的物理材質
                if (mf.TryGetComponent<Collider>(out var col))
                {
                    if (sharedMat == null && col.sharedMaterial != null)
                    {
                        sharedMat = col.sharedMaterial;
                    }
                    col.enabled = false; // 關閉舊碰撞體
                }
            }
        }

        if (combineList.Count == 0)
        {
            Debug.LogError($"[合併失敗] 在 {gameObject.name} 底下找不到 Tag 為 '{groundTag}' 的物件！請檢查 Tag 設定。");
            return;
        }

        // 建立合併 Mesh
        Mesh combinedMesh = new Mesh();
        combinedMesh.indexFormat = IndexFormat.UInt32;
        combinedMesh.CombineMeshes(combineList.ToArray());

        // 新增 MeshCollider
        MeshCollider combinedCollider = gameObject.AddComponent<MeshCollider>();
        combinedCollider.sharedMesh = combinedMesh;

        if (sharedMat != null)
        {
            combinedCollider.sharedMaterial = sharedMat;
        }

        Debug.Log($"[合併成功] 成功合併了 {combineList.Count} 個地面碰撞體！");
    }
}