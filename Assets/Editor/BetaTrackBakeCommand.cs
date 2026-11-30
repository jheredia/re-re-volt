using System;
using System.Collections.Generic;
using System.IO;
using Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Bakes the scene sources for the public beta roster into empty track folders.</summary>
public static class BetaTrackBakeCommand
{
    [MenuItem("Tools/ReReVolt/Tracks/Bake Beta Track Scenes")]
    public static void BakeAll()
    {
        var courses = new (TrackDefinition Definition, TrackRuntimeBuilder Build)[]
        {
            (GlasshouseRooftopAuthoring.Definition, GlasshouseRooftopAuthoring.Build),
            (MarketAisleDashAuthoring.Definition, MarketAisleDashAuthoring.Build),
            (SunsetPatioSweepAuthoring.Definition, SunsetPatioSweepAuthoring.Build)
        };
        foreach (var course in courses)
            if (AssetDatabase.IsValidFolder(SceneTrackManifest.SceneFolder + "/" + course.Definition.Id))
                throw new InvalidOperationException("The destination already exists for " + course.Definition.Id +
                    ". Bake into a clean project copy to preserve editable scene assets.");

        foreach (var course in courses)
        {
            if (Application.isBatchMode)
                EditorSceneManager.OpenScene("Assets/Scenes/FrontEnd.unity", OpenSceneMode.Single);
            string path = Stage9CGeneratedTrackBakeCommand.Bake(course.Definition, course.Build);
            Debug.Log("[BetaTracks] Saved " + path);
        }

        SceneTrackManifest manifest = SceneTrackManifest.Parse(File.ReadAllText(SceneTrackManifest.AssetPath));
        var registeredIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (SceneTrackRecord record in manifest.Tracks) registeredIds.Add(record.Id);
        var buildScenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        foreach (var course in courses)
        {
            TrackDefinition definition = course.Definition;
            string path = SceneTrackManifest.ScenePathFor(definition.Id);
            var record = new SceneTrackRecord(definition.Id, definition.DisplayName, definition.FlowDescription,
                definition.PreviewMetadata, path, definition.ContentRevision, definition.LapCount,
                definition.OrderedCheckpointCount, SceneTrackManifest.IsBuiltInTrackId(definition.Id));
            manifest = registeredIds.Contains(definition.Id) ? manifest.WithReplaced(record) : manifest.WithAdded(record);
            int index = buildScenes.FindIndex(scene => string.Equals(scene.path, path, StringComparison.Ordinal));
            var buildScene = new EditorBuildSettingsScene(path, true);
            if (index < 0) buildScenes.Add(buildScene);
            else buildScenes[index] = buildScene;
        }
        string registration = manifest.ToJson();
        File.WriteAllText(SceneTrackManifest.AssetPath, registration);
        AssetDatabase.ImportAsset(SceneTrackManifest.AssetPath, ImportAssetOptions.ForceUpdate);
        TrackCatalog.ReloadSceneManifest(registration);
        EditorBuildSettings.scenes = buildScenes.ToArray();
    }
}
