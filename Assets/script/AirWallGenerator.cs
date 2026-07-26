using UnityEngine;

[ExecuteInEditMode]
public class AirWallGenerator : MonoBehaviour
{
    public Terrain targetTerrain;
    public float wallHeight = 50f;
    public float wallThickness = 2f;

    [ContextMenu("Generate Air Walls")]
    void GenerateWalls()
    {
        if (targetTerrain == null) targetTerrain = Terrain.activeTerrain;
        Vector3 size = targetTerrain.terrainData.size;
        Vector3 pos = targetTerrain.transform.position;

        CreateWall("AirWall_North", 
            new Vector3(pos.x + size.x / 2, wallHeight / 2, pos.z + size.z),
            new Vector3(size.x, wallHeight, wallThickness));

        CreateWall("AirWall_South",
            new Vector3(pos.x + size.x / 2, wallHeight / 2, pos.z),
            new Vector3(size.x, wallHeight, wallThickness));

        CreateWall("AirWall_East",
            new Vector3(pos.x + size.x, wallHeight / 2, pos.z + size.z / 2),
            new Vector3(wallThickness, wallHeight, size.z));

        CreateWall("AirWall_West",
            new Vector3(pos.x, wallHeight / 2, pos.z + size.z / 2),
            new Vector3(wallThickness, wallHeight, size.z));
    }

    void CreateWall(string name, Vector3 position, Vector3 scale)
    {
        GameObject wall = new GameObject(name);
        wall.transform.position = position;
        wall.transform.localScale = scale;
        BoxCollider col = wall.AddComponent<BoxCollider>();
        col.isTrigger = false;
        wall.transform.parent = this.transform;
    }
}