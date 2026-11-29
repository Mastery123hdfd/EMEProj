using UnityEngine;

/// <summary>
/// Shrinks this camera into a chosen area of the screen and zooms it so the WHOLE map quad
/// fits inside that area (no cropping, no stretching).
///
/// Setup:
///   1. Put this on the camera that renders the map.
///   2. EITHER assign "Ui Slot" - a bare RectTransform (no Image) placed in the free area of your
///      UI - and the camera follows it automatically, even when the window is resized,
///      OR leave it empty and use "Manual Viewport" (fractions of the screen, 0,0 = bottom-left).
///   3. The quad is found by name ("Empty") unless you drag it into "Quad".
///
/// Works with orthographic and perspective cameras. It assumes the camera looks straight at the
/// quad; it keeps the camera's rotation and only moves it along its view direction.
/// </summary>
[RequireComponent(typeof(Camera))]
public class FitCameraToQuad : MonoBehaviour
{
    [Header("What to show")]
    [Tooltip("The map quad. If empty, the GameObject named below is used.")]
    public Transform quad;
    public string quadName = "Empty";

    [Header("Where to show it")]
    [Tooltip("Optional. A UI RectTransform marking the free area. If set, the camera viewport follows it.")]
    public RectTransform uiSlot;
    [Tooltip("Used only when Ui Slot is empty. Fractions of the screen; (0,0) is bottom-left.")]
    public Rect manualViewport = new Rect(0f, 0.37f, 0.73f, 0.63f);

    [Tooltip("1 = the map touches the edges of the area. 1.05 = 5% empty margin.")]
    public float margin = 1f;

    Camera cam;
    readonly Vector3[] corners = new Vector3[4];

    void Awake()
    {
        cam = GetComponent<Camera>();
    }

    void LateUpdate()
    {
        if (quad == null)
        {
            GameObject go = GameObject.Find(quadName);
            if (go == null) return;
            quad = go.transform;
        }

        cam.rect = GetViewport();
        Fit();
    }

    Rect GetViewport()
    {
        if (uiSlot == null) return manualViewport;

        uiSlot.GetWorldCorners(corners);

        // Overlay canvases are already in screen pixels; other modes need their canvas camera.
        Camera uiCam = null;
        Canvas canvas = uiSlot.GetComponentInParent<Canvas>();
        if (canvas != null)
        {
            canvas = canvas.rootCanvas;
            if (canvas.renderMode != RenderMode.ScreenSpaceOverlay) uiCam = canvas.worldCamera;
        }

        Vector2 bottomLeft = RectTransformUtility.WorldToScreenPoint(uiCam, corners[0]);
        Vector2 topRight = RectTransformUtility.WorldToScreenPoint(uiCam, corners[2]);

        Rect r = new Rect(
            bottomLeft.x / Screen.width,
            bottomLeft.y / Screen.height,
            (topRight.x - bottomLeft.x) / Screen.width,
            (topRight.y - bottomLeft.y) / Screen.height);

        return (r.width > 0f && r.height > 0f) ? r : manualViewport;
    }

    void Fit()
    {
        // A Unity Quad is 1x1, so its scale is its world size.
        float mapW = Mathf.Abs(quad.lossyScale.x) * margin;
        float mapH = Mathf.Abs(quad.lossyScale.y) * margin;

        Rect r = cam.rect;
        float aspect = (r.width * Screen.width) / (r.height * Screen.height);

        Vector3 fwd = transform.forward;
        float dist = Vector3.Dot(quad.position - transform.position, fwd);

        if (cam.orthographic)
        {
            // Whichever of height or width is the tighter fit decides the zoom.
            cam.orthographicSize = Mathf.Max(mapH / 2f, mapW / 2f / aspect);
            if (dist < 0.1f) dist = 10f; // keep the quad in front of the camera
        }
        else
        {
            float tan = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            dist = Mathf.Max(mapH / 2f / tan, mapW / 2f / (tan * aspect));
        }

        // Center the camera on the quad without changing where it looks.
        transform.position = quad.position - fwd * dist;
    }
}
