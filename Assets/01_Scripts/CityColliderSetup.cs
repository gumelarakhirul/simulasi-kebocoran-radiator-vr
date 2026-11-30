
using UnityEngine;

#if UNITY_EDITOR
using UnityEditor;
#endif

public class CityColliderSetup : MonoBehaviour
{
    [Header("Objek Yang Diproses")]
    public bool includeRoads = true;
    public bool includeBuildings = true;

    [Header("Pengaturan")]
    public bool assignGroundLayer = true;
    public int maxNewCollidersPerRun = 200;

    private readonly string[] roadKeywords =
    {
        "road", "street", "ground",
        "parking", "cross", "sidewalk",
        "pavement", "asphalt", "bridge"
    };

    private readonly string[] buildingKeywords =
    {
        "building", "wall", "collision",
        "barrier", "fence", "curb"
    };

    [ContextMenu("Generate City Colliders")]
    public void GenerateColliders()
    {
#if UNITY_EDITOR
        if (Application.isPlaying)
        {
            Debug.LogWarning(
                "Hentikan Play Mode terlebih dahulu.");
            return;
        }

        MeshFilter[] meshes =
            GetComponentsInChildren<MeshFilter>(true);

        int groundLayer =
            LayerMask.NameToLayer("Ground");

        int added = 0;
        int roads = 0;
        int buildings = 0;

        // Dahulukan jalan, lalu bangunan
        for (int pass = 0; pass < 2; pass++)
        {
            foreach (MeshFilter filter in meshes)
            {
                if (added >= maxNewCollidersPerRun)
                    break;

                if (filter.sharedMesh == null)
                    continue;

                if (!filter.gameObject.activeInHierarchy)
                    continue;

                string hierarchyName =
                    GetHierarchyName(filter.transform)
                    .ToLowerInvariant();

                bool isRoad = Matches(
                    hierarchyName, roadKeywords);

                bool isBuilding = Matches(
                    hierarchyName, buildingKeywords);

                // Pass 0: jalan
                // Pass 1: bangunan
                if (pass == 0 && (!includeRoads || !isRoad))
                    continue;

                if (pass == 1 &&
                    (!includeBuildings || isRoad || !isBuilding))
                    continue;

                Collider existing =
                    filter.GetComponent<Collider>();

                if (existing != null)
                {
                    if (isRoad &&
                        assignGroundLayer &&
                        groundLayer >= 0)
                    {
                        Undo.RecordObject(
                            filter.gameObject,
                            "Set Ground Layer");

                        filter.gameObject.layer =
                            groundLayer;
                    }

                    continue;
                }

                MeshCollider collider =
                    Undo.AddComponent<MeshCollider>(
                        filter.gameObject);

                collider.sharedMesh = filter.sharedMesh;
                collider.convex = false;
                collider.isTrigger = false;

                if (isRoad)
                {
                    roads++;

                    if (assignGroundLayer &&
                        groundLayer >= 0)
                    {
                        Undo.RecordObject(
                            filter.gameObject,
                            "Set Ground Layer");

                        filter.gameObject.layer =
                            groundLayer;
                    }
                }
                else
                {
                    buildings++;
                }

                added++;
            }
        }

        if (assignGroundLayer && groundLayer < 0)
        {
            Debug.LogWarning(
                "Layer Ground belum dibuat!");
        }

        Debug.Log(
            "City Collider selesai. " +
            "Jalan: " + roads +
            ", Bangunan: " + buildings +
            ", Total baru: " + added);
#endif
    }

    private bool Matches(
        string text, string[] keywords)
    {
        foreach (string keyword in keywords)
        {
            if (text.Contains(keyword))
                return true;
        }

        return false;
    }

    private string GetHierarchyName(Transform item)
    {
        string result = item.name;

        Transform current = item.parent;

        while (current != null &&
               current != transform)
        {
            result += "/" + current.name;
            current = current.parent;
        }

        return result;
    }
}
