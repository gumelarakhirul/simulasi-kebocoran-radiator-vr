using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

[DisallowMultipleComponent]
public class VehicleMirrorViews : MonoBehaviour
{
    [Serializable]
    private class Mirror
    {
        public string glassObjectName;
        public MeshRenderer glass;
        public Vector2Int resolution;
        public float outwardOffset;
        public float outwardAngle;
        public float rearOffset;
        public float verticalFieldOfView;

        [NonSerialized] public Camera camera;
        [NonSerialized] public Material originalMaterial;
        [NonSerialized] public Material displayMaterial;
        [NonSerialized] public UniversalRenderPipeline.SingleCameraRequest request;
    }

    [SerializeField] private Camera driverCamera;
    [SerializeField] private Shader mirrorShader;
    [SerializeField, Range(5f, 30f)] private float updatesPerSecond = 20f;
    [SerializeField, Min(10f)] private float viewDistance = 95f;
    [SerializeField] private LayerMask visibleLayers = 449;
    [SerializeField] private Mirror rear = new Mirror
    {
        glassObjectName = "Object156_chrome_only_0",
        resolution = new Vector2Int(384, 112),
        rearOffset = 4.25f,
        verticalFieldOfView = 18f
    };
    [SerializeField] private Mirror left = new Mirror
    {
        glassObjectName = "Object215_chrome_only_0",
        resolution = new Vector2Int(256, 160),
        rearOffset = 0.24f,
        outwardOffset = -0.18f,
        outwardAngle = -13f,
        verticalFieldOfView = 31f
    };
    [SerializeField] private Mirror right = new Mirror
    {
        glassObjectName = "Object208_chrome_only_0",
        resolution = new Vector2Int(256, 160),
        rearOffset = 0.24f,
        outwardOffset = 0.18f,
        outwardAngle = 13f,
        verticalFieldOfView = 31f
    };

    private Mirror[] mirrors;
    private int nextMirror;
    private float nextRenderTime;

    private static readonly int MirrorTexture = Shader.PropertyToID("_MirrorTexture");
    private static readonly int ProjectU = Shader.PropertyToID("_ProjectU");
    private static readonly int ProjectV = Shader.PropertyToID("_ProjectV");

    private void OnEnable()
    {
        if (mirrorShader == null || !(GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset))
        {
            Debug.LogWarning("Vehicle mirrors require their display shader and URP.", this);
            return;
        }

        Camera eye = driverCamera != null ? driverCamera : Camera.main;
        if (eye == null)
        {
            Debug.LogWarning("Vehicle mirrors could not find the driver camera.", this);
            return;
        }

        var movement = GetComponent<CarMovementController>();
        Vector3 forward = transform.TransformDirection(
            movement != null ? movement.localForwardAxis.normalized : Vector3.back);
        Vector3 lateral = Vector3.Cross(transform.up, forward).normalized;
        var renderers = GetComponentsInChildren<MeshRenderer>(true);
        mirrors = new[] { rear, left, right };
        SetupMirror(rear, "Rear Mirror", eye, renderers, forward, lateral);
        SetupMirror(left, "Left Mirror", eye, renderers, forward, lateral);
        SetupMirror(right, "Right Mirror", eye, renderers, forward, lateral);
        nextMirror = 0;
        nextRenderTime = 0f;
    }

    private void SetupMirror(Mirror mirror, string label, Camera eye, MeshRenderer[] renderers,
        Vector3 forward, Vector3 lateral)
    {
        if (mirror.glass == null)
            mirror.glass = Array.Find(renderers, renderer => renderer.name == mirror.glassObjectName);

        MeshFilter filter = mirror.glass != null ? mirror.glass.GetComponent<MeshFilter>() : null;
        Mesh mesh = filter != null ? filter.sharedMesh : null;
        if (mesh == null)
        {
            Debug.LogWarning($"Vehicle mirror glass was not found: {mirror.glassObjectName}.", this);
            return;
        }

        var texture = new RenderTexture(mirror.resolution.x, mirror.resolution.y, 16, RenderTextureFormat.ARGB32)
        {
            name = label + " RT",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };
        var cameraObject = new GameObject(label + " Camera");
        cameraObject.transform.SetParent(transform, false);
        Vector3 origin = mirror.glass.bounds.center - forward * mirror.rearOffset + lateral * mirror.outwardOffset;
        Vector3 look = (-forward + lateral * Mathf.Tan(mirror.outwardAngle * Mathf.Deg2Rad)).normalized;
        cameraObject.transform.SetPositionAndRotation(origin, Quaternion.LookRotation(look, transform.up));

        Camera view = cameraObject.AddComponent<Camera>();
        view.enabled = false;
        view.targetTexture = texture;
        view.orthographic = false;
        view.fieldOfView = mirror.verticalFieldOfView;
        view.nearClipPlane = 0.22f;
        view.farClipPlane = viewDistance;
        view.cullingMask = visibleLayers;
        view.allowHDR = false;
        view.allowMSAA = false;
        var cameraData = view.GetUniversalAdditionalCameraData();
        cameraData.allowXRRendering = false;
        cameraData.renderShadows = false;
        cameraData.renderPostProcessing = false;
        cameraData.requiresDepthOption = CameraOverrideOption.Off;
        cameraData.requiresColorOption = CameraOverrideOption.Off;
        cameraData.antialiasing = AntialiasingMode.None;

        var request = new UniversalRenderPipeline.SingleCameraRequest { destination = texture };
        if (!RenderPipeline.SupportsRenderRequest(view, request))
        {
            Debug.LogWarning($"URP could not render {label}.", this);
            Destroy(cameraObject);
            Destroy(texture);
            return;
        }

        mirror.camera = view;
        mirror.request = request;
        mirror.originalMaterial = mirror.glass.sharedMaterial;
        mirror.displayMaterial = new Material(mirrorShader) { name = label + " Display" };
        mirror.displayMaterial.SetTexture(MirrorTexture, texture);

        Vector3 sight = (mirror.glass.bounds.center - eye.transform.position).normalized;
        Vector3 horizontal = Vector3.Cross(transform.up, sight).normalized;
        Vector3 vertical = Vector3.Cross(sight, horizontal).normalized;
        Matrix4x4 projection = filter.transform.localToWorldMatrix.transpose;
        Vector3[] vertices = mesh.isReadable ? mesh.vertices : Array.Empty<Vector3>();
        mirror.displayMaterial.SetVector(ProjectU, GetProjection(projection.MultiplyVector(horizontal), mesh.bounds, vertices));
        mirror.displayMaterial.SetVector(ProjectV, GetProjection(projection.MultiplyVector(vertical), mesh.bounds, vertices));
    }

    private static Vector4 GetProjection(Vector3 axis, Bounds bounds, Vector3[] vertices)
    {
        float center = Vector3.Dot(bounds.center, axis);
        float extent = Vector3.Dot(bounds.extents, new Vector3(Mathf.Abs(axis.x), Mathf.Abs(axis.y), Mathf.Abs(axis.z)));
        float minimum = center - extent;
        float maximum = center + extent;
        if (vertices.Length > 0)
        {
            minimum = maximum = Vector3.Dot(vertices[0], axis);
            foreach (Vector3 vertex in vertices)
            {
                float value = Vector3.Dot(vertex, axis);
                minimum = Mathf.Min(minimum, value);
                maximum = Mathf.Max(maximum, value);
            }
        }

        float scale = 1f / Mathf.Max(0.00001f, maximum - minimum);
        return new Vector4(axis.x * scale, axis.y * scale, axis.z * scale, -minimum * scale);
    }

    private void LateUpdate()
    {
        if (mirrors == null || Time.unscaledTime < nextRenderTime)
            return;

        nextRenderTime = Time.unscaledTime + 1f / (updatesPerSecond * mirrors.Length);
        for (int attempt = 0; attempt < mirrors.Length; attempt++)
        {
            Mirror mirror = mirrors[nextMirror];
            nextMirror = (nextMirror + 1) % mirrors.Length;
            if (mirror.camera == null)
                continue;

            RenderPipeline.SubmitRenderRequest(mirror.camera, mirror.request);
            if (mirror.glass != null && mirror.glass.sharedMaterial == mirror.originalMaterial)
                mirror.glass.sharedMaterial = mirror.displayMaterial;
            break;
        }
    }

    private void OnDisable()
    {
        if (mirrors == null)
            return;

        foreach (Mirror mirror in mirrors)
        {
            if (mirror.glass != null && mirror.glass.sharedMaterial == mirror.displayMaterial)
                mirror.glass.sharedMaterial = mirror.originalMaterial;
            if (mirror.camera != null)
                Destroy(mirror.camera.gameObject);
            if (mirror.request != null)
            {
                mirror.request.destination.Release();
                Destroy(mirror.request.destination);
            }
            if (mirror.displayMaterial != null)
                Destroy(mirror.displayMaterial);

            mirror.camera = null;
            mirror.request = null;
            mirror.displayMaterial = null;
        }

        mirrors = null;
    }
}
