using Presentation;
using UnityEditor;
using UnityEngine;

// Scene-only overlay. A translucent collision surface in empty space or an untinted
// solid prop indicates where to check with a car. No changes to the saved scene.
internal static class TrackBoundaryOverlay
{
    private const string MenuPath = "Tools/ReReVolt/Tracks/Show barrier collision";
    private static bool visible;

    [MenuItem(MenuPath)]
    private static void Toggle()
    {
        visible = !visible;
        UnityEditor.Menu.SetChecked(MenuPath, visible);
        SceneView.RepaintAll();
    }

    [DrawGizmo(GizmoType.Selected | GizmoType.NonSelected)]
    private static void Draw(TrackAuthoringRoot track, GizmoType type)
    {
        if (!visible || !Camera.current || Camera.current.cameraType != CameraType.SceneView) return;
        var originalColor = Gizmos.color;
        var originalMatrix = Gizmos.matrix;
        var planes = GeometryUtility.CalculateFrustumPlanes(Camera.current);
        int barrier = LayerMask.NameToLayer("TrackBarrier");
        foreach (var hit in track.GetComponentsInChildren<Collider>())
        {
            if (hit.gameObject.layer != barrier || !hit.enabled || hit.isTrigger ||
                !GeometryUtility.TestPlanesAABB(planes, hit.bounds)) continue;
            Gizmos.matrix = hit.transform.localToWorldMatrix;
            Gizmos.color = new Color(.05f, .95f, .92f, .36f);
            if (hit is MeshCollider mesh && mesh.sharedMesh)
                Gizmos.DrawMesh(mesh.sharedMesh);
            else if (hit is BoxCollider box)
                Gizmos.DrawCube(box.center, box.size);
            else if (hit is SphereCollider sphere)
                Gizmos.DrawSphere(sphere.center, sphere.radius);
        }
        Gizmos.color = originalColor;
        Gizmos.matrix = originalMatrix;
    }
}
