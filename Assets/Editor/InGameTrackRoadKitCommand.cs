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
    private const string BankMeshFolderName = "ClubBankMeshes";
    private const string BankMeshFolder = ParentFolder + "/" + BankMeshFolderName;
    private const string SnapMenu = "Tools/ReReVolt/Tracks/Snap Selected Road/";
    private const string SnapUndo = "Snap Road Piece";
    private static readonly int[] Widths = { 4, 7, 9, 12 };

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
                if (spec.Id is InGameTrackKit.CloseId or "merge-drop" or "merge-jump") continue;
                foreach (int width in Widths)
                {
                    if (InGameTrackKit.IsWideDeckTightTurn(spec.Id) &&
                            !spec.Id.EndsWith($"-{width}m", StringComparison.Ordinal) ||
                        InGameTrackKit.FitTightTurn(spec.Id, width) != spec.Id) continue;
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
        Undo.IncrementCurrentGroup();
        int undoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName(SnapUndo);
        try
        {
            Transform entry = movingPiece.Entry;
            Transform exit = fixedPiece.Exit;
            Transform moving = movingPiece.transform;
            Undo.RecordObject(moving, SnapUndo);
            moving.rotation = exit.rotation * Quaternion.Inverse(entry.rotation) * moving.rotation;
            float entryWidth = entry.TransformVector(Vector3.right * movingPiece.EntryWidth).magnitude;
            float exitWidth = exit.TransformVector(Vector3.right * fixedPiece.ExitWidth).magnitude;
            Vector3 target = exit.position + exit.right * (alignment * (entryWidth - exitWidth) * .5f);
            moving.position += target - entry.position;
            RecordPrefabOverride(moving);
            UpdateBankJoins(fixedPiece, movingPiece);
            Undo.CollapseUndoOperations(undoGroup);
        }
        catch (Exception exception)
        {
            Undo.FlushUndoRecordObjects();
            Undo.RevertAllDownToGroup(undoGroup);
            Debug.LogException(exception);
        }
    }

    private static void UpdateBankJoins(TrackAuthoringRoadPiece fixedPiece, TrackAuthoringRoadPiece movingPiece)
    {
        bool joinsBanks = fixedPiece.IsReusableBank && movingPiece.IsReusableBank;
        if (joinsBanks && !fixedPiece.CanJoinBankTo(movingPiece))
            throw new InvalidOperationException("Banked sockets must overlap and use the same vertical scale.");

        var changed = new HashSet<TrackAuthoringRoadPiece>();
        if (fixedPiece.IsReusableBank) changed.Add(fixedPiece);
        if (movingPiece.IsReusableBank) changed.Add(movingPiece);
        DetachExit(fixedPiece);
        DetachExit(movingPiece.BankBefore);
        if (movingPiece.BankAfter)
        {
            if (movingPiece.CanJoinBankTo(movingPiece.BankAfter)) changed.Add(movingPiece.BankAfter);
            else DetachExit(movingPiece);
        }
        if (joinsBanks)
        {
            SetNeighbors(fixedPiece, fixedPiece.BankBefore, movingPiece);
            SetNeighbors(movingPiece, fixedPiece, movingPiece.BankAfter);
        }

        foreach (TrackAuthoringRoadPiece road in changed)
            RefreshBankDeck(road);

        void DetachExit(TrackAuthoringRoadPiece before)
        {
            if (!before || !before.BankAfter) return;
            TrackAuthoringRoadPiece after = before.BankAfter;
            SetNeighbors(before, before.BankBefore, null);
            if (after.BankBefore == before) SetNeighbors(after, null, after.BankAfter);
        }

        void SetNeighbors(TrackAuthoringRoadPiece road, TrackAuthoringRoadPiece before, TrackAuthoringRoadPiece after)
        {
            Undo.RecordObject(road, SnapUndo);
            road.SetBankNeighbors(before, after);
            RecordPrefabOverride(road);
            changed.Add(road);
        }
    }

    private static void RefreshBankDeck(TrackAuthoringRoadPiece road)
    {
        Transform deck = road.transform.Find("Deck");
        if (!deck || !deck.TryGetComponent(out MeshFilter filter) || !deck.TryGetComponent(out MeshCollider collider))
            throw new InvalidOperationException($"{road.name} is missing its banked deck mesh or collider.");
        Mesh mesh = null;
        if (!road.BankBefore && !road.BankAfter)
            mesh = PrefabUtility.GetCorrespondingObjectFromOriginalSource(filter)?.sharedMesh;
        if (!mesh) mesh = GetBankMeshAsset(road);
        if (filter.sharedMesh == mesh && collider.sharedMesh == mesh) return;
        Undo.RecordObjects(new Object[] { filter, collider }, SnapUndo);
        filter.sharedMesh = mesh;
        collider.sharedMesh = mesh;
        RecordPrefabOverride(filter);
        RecordPrefabOverride(collider);
    }

    private static Mesh GetBankMeshAsset(TrackAuthoringRoadPiece road)
    {
        Mesh mesh = InGameTrackRuntimeBuilder.CreateReusableBankDeck(road, out Hash128 revision);
        try
        {
            string path = $"{BankMeshFolder}/{road.KitId}-{revision}.asset";
            Mesh cached = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (cached) return cached;
            if (!AssetDatabase.IsValidFolder(BankMeshFolder) &&
                string.IsNullOrEmpty(AssetDatabase.CreateFolder(ParentFolder, BankMeshFolderName)))
                throw new IOException("Could not create the snapped bank mesh folder.");
            if (File.Exists(path)) throw new IOException("The bank mesh asset path is occupied: " + path);
            mesh.name = road.KitId + " snapped deck";
            AssetDatabase.CreateAsset(mesh, path);
            if (AssetDatabase.LoadAssetAtPath<Mesh>(path) != mesh)
                throw new IOException("Could not save the snapped bank mesh: " + path);
            return mesh;
        }
        finally
        {
            if (mesh && !EditorUtility.IsPersistent(mesh)) Object.DestroyImmediate(mesh);
        }
    }

    private static void RecordPrefabOverride(Object target)
    {
        if (PrefabUtility.IsPartOfPrefabInstance(target))
            PrefabUtility.RecordPrefabInstancePropertyModifications(target);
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
