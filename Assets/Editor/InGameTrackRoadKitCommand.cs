using System;
using System.Collections.Generic;
using System.IO;
using Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

/// <summary>Builds reusable Unity road prefabs from the same geometry as the in-game editor.</summary>
public static class InGameTrackRoadKitCommand
{
    private const string ParentFolder = "Assets/Prefabs/Track";
    private const string KitFolderName = "ClubRoadKit";
    private const string KitFolder = ParentFolder + "/" + KitFolderName;
    private const string SnapMenu = "Tools/ReReVolt/Tracks/Snap Selected Road/";
    private static readonly int[] Widths = { 4, 7, 9 };

    [MenuItem("Tools/ReReVolt/Tracks/Generate Reusable Road Prefabs")]
    private static void GenerateFromMenu()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        try
        {
            if (!AssetDatabase.IsValidFolder(KitFolder)) GenerateKit();
            Selection.activeObject = AssetDatabase.LoadAssetAtPath<DefaultAsset>(KitFolder);
            EditorGUIUtility.PingObject(Selection.activeObject);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            EditorUtility.DisplayDialog("Road prefab generation failed", exception.Message, "OK");
        }
    }

    private static void GenerateKit()
    {
        if (Directory.Exists(KitFolder) || File.Exists(KitFolder))
            throw new IOException("The road prefab path already exists. Refresh the Project window before generating.");
        Scene preview = EditorSceneManager.NewPreviewScene();
        bool folderCreated = false;
        var transientMeshes = new HashSet<Mesh>();
        try
        {
            if (string.IsNullOrEmpty(AssetDatabase.CreateFolder(ParentFolder, KitFolderName)))
                throw new IOException("Could not create the road prefab folder.");
            folderCreated = true;

            var root = new GameObject(KitFolderName);
            SceneManager.MoveGameObjectToScene(root, preview);
            TrackAuthoringRoot authoring = root.AddComponent<TrackAuthoringRoot>();
            foreach (TrackPieceSpec spec in InGameTrackKit.All)
            {
                if (spec.Id == InGameTrackKit.CloseId) continue;
                foreach (int width in Widths)
                {
                    if (spec.Id != InGameTrackKit.TaperId) AddPrefabSource(root.transform, spec.Id, width, width);
                    else
                    {
                        foreach (int exitWidth in Widths)
                            if (exitWidth != width)
                                AddPrefabSource(root.transform, spec.Id, width, exitWidth);
                    }
                }
            }

            Stage9CGeneratedTrackBakeCommand.ConfigureVisuals(authoring, null);
            foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>(true))
                RememberMesh(filter.sharedMesh, transientMeshes);
            foreach (MeshCollider collider in root.GetComponentsInChildren<MeshCollider>(true))
                RememberMesh(collider.sharedMesh, transientMeshes);
            Stage9CGeneratedTrackBakeCommand.PersistRuntimeAssets(authoring, KitFolder);
            foreach (Transform piece in root.transform)
            {
                string path = $"{KitFolder}/{piece.name}.prefab";
                if (PrefabUtility.SaveAsPrefabAsset(piece.gameObject, path) == null)
                    throw new IOException("Could not save road prefab: " + path);
            }
            AssetDatabase.SaveAssets();
        }
        catch
        {
            if (folderCreated && !AssetDatabase.DeleteAsset(KitFolder))
                Debug.LogError("Could not remove the incomplete road prefab folder: " + KitFolder);
            throw;
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(preview);
            foreach (Mesh mesh in transientMeshes) Object.DestroyImmediate(mesh);
        }
    }

    private static void RememberMesh(Mesh mesh, HashSet<Mesh> transientMeshes)
    {
        if (mesh != null && string.IsNullOrEmpty(AssetDatabase.GetAssetPath(mesh)))
            transientMeshes.Add(mesh);
    }

    private static void AddPrefabSource(Transform parent, string kitId, int entryWidth, int exitWidth)
    {
        GameObject piece = InGameTrackRuntimeBuilder.CreateKitPiece(parent, kitId, entryWidth, exitWidth);
        piece.name = entryWidth == exitWidth ? $"{kitId} {entryWidth}m" : $"{kitId} {entryWidth}m to {exitWidth}m";
        AttachPiece(piece.transform, 0, string.Empty, kitId, entryWidth, exitWidth);
    }

    internal static TrackAuthoringRoadPiece AttachPiece(Transform piece, int id, string branch, string kit,
        float entryWidth, float exitWidth)
    {
        Transform entry = piece.Find("Entry");
        Transform exit = piece.Find("Exit");
        if (entry == null || exit == null)
            throw new InvalidOperationException("Road piece has no entry or exit socket: " + piece.name);
        TrackAuthoringRoadPiece road = piece.gameObject.AddComponent<TrackAuthoringRoadPiece>();
        road.Configure(id, branch, kit, entry, exit, entryWidth, exitWidth);
        return road;
    }

    [MenuItem(SnapMenu + "Centerline")]
    private static void SnapCenterline() => Snap(0f);

    [MenuItem(SnapMenu + "Left Edge")]
    private static void SnapLeftEdge() => Snap(1f);

    [MenuItem(SnapMenu + "Right Edge")]
    private static void SnapRightEdge() => Snap(-1f);

    [MenuItem(SnapMenu + "Centerline", true)]
    [MenuItem(SnapMenu + "Left Edge", true)]
    [MenuItem(SnapMenu + "Right Edge", true)]
    private static bool CanSnap() => TryGetSnapPair(out _, out _);

    private static void Snap(float alignment)
    {
        if (!TryGetSnapPair(out TrackAuthoringRoadPiece fixedPiece, out TrackAuthoringRoadPiece movingPiece))
            return;
        Transform entry = movingPiece.Entry;
        Transform exit = fixedPiece.Exit;
        Transform moving = movingPiece.transform;
        Undo.RecordObject(moving, "Snap Road Piece");
        moving.rotation = exit.rotation * Quaternion.Inverse(entry.rotation) * moving.rotation;
        float entryWidth = entry.TransformVector(Vector3.right * movingPiece.EntryWidth).magnitude;
        float exitWidth = exit.TransformVector(Vector3.right * fixedPiece.ExitWidth).magnitude;
        Vector3 target = exit.position + exit.right * (alignment * (entryWidth - exitWidth) * .5f);
        moving.position += target - entry.position;
        if (PrefabUtility.IsPartOfPrefabInstance(moving))
            PrefabUtility.RecordPrefabInstancePropertyModifications(moving);
    }

    private static bool TryGetSnapPair(out TrackAuthoringRoadPiece fixedPiece, out TrackAuthoringRoadPiece movingPiece)
    {
        fixedPiece = null;
        movingPiece = null;
        GameObject active = Selection.activeGameObject;
        GameObject[] selected = Selection.gameObjects;
        if (EditorApplication.isPlayingOrWillChangePlaymode || active == null || selected.Length != 2 ||
            (selected[0] != active && selected[1] != active))
            return false;
        fixedPiece = active.GetComponentInParent<TrackAuthoringRoadPiece>();
        GameObject other = selected[0] == active ? selected[1] : selected[0];
        movingPiece = other.GetComponentInParent<TrackAuthoringRoadPiece>();
        return fixedPiece != null && movingPiece != null && fixedPiece != movingPiece &&
            !EditorUtility.IsPersistent(fixedPiece) && !EditorUtility.IsPersistent(movingPiece) &&
            fixedPiece.gameObject.scene == movingPiece.gameObject.scene &&
            !fixedPiece.transform.IsChildOf(movingPiece.transform) &&
            fixedPiece.Exit != null && movingPiece.Entry != null;
    }
}
