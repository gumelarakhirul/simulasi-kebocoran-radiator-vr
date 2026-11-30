using UnityEngine;

[RequireComponent(typeof(MeshFilter))]
public class WindshieldUVMapper : MonoBehaviour
{
    [Header("Referensi Mobil")]
    public Transform carRoot;

    [Header("Pengaturan Tekstur")]
    public bool flipHorizontal;
    public bool flipVertical;

    [Header("Status UV")]
    [SerializeField] private bool meshReadable;
    [SerializeField] private bool uvGenerated;

    private Mesh runtimeMesh;

    void Awake()
    {
        GenerateUV();
    }

    private void GenerateUV()
    {
        MeshFilter meshFilter =
            GetComponent<MeshFilter>();

        Mesh sourceMesh = meshFilter.sharedMesh;

        if (sourceMesh == null || carRoot == null)
            return;

        meshReadable = sourceMesh.isReadable;

        if (!meshReadable)
            return;

        runtimeMesh = Instantiate(sourceMesh);

        runtimeMesh.name = "WindshieldCrackMesh";

        Vector3[] vertices = runtimeMesh.vertices;

        if (vertices.Length == 0)
            return;

        Vector3[] carLocalVertices =
            new Vector3[vertices.Length];

        Vector2[] newUV =
            new Vector2[vertices.Length];

        Bounds bounds = new Bounds(
            carRoot.InverseTransformPoint(
                transform.TransformPoint(vertices[0])
            ),
            Vector3.zero
        );

        for (int i = 0; i < vertices.Length; i++)
        {
            carLocalVertices[i] =
                carRoot.InverseTransformPoint(
                    transform.TransformPoint(vertices[i])
                );

            bounds.Encapsulate(carLocalVertices[i]);
        }

        for (int i = 0; i < vertices.Length; i++)
        {
            float u = Mathf.InverseLerp(
                bounds.min.x,
                bounds.max.x,
                carLocalVertices[i].x
            );

            float v = Mathf.InverseLerp(
                bounds.min.y,
                bounds.max.y,
                carLocalVertices[i].y
            );

            if (flipHorizontal)
                u = 1f - u;

            if (flipVertical)
                v = 1f - v;

            newUV[i] = new Vector2(u, v);
        }

        runtimeMesh.uv = newUV;

        meshFilter.sharedMesh = runtimeMesh;

        uvGenerated = true;
    }

    void OnDestroy()
    {
        if (runtimeMesh != null)
            Destroy(runtimeMesh);
    }
}