using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using Vehicle;

public static class ClubCarArtImport
{
    private const string ResourceFolder = "Assets/Resources/VehicleArt";

    [Serializable]
    private sealed class MeshLibrary
    {
        public string folder;
        public MeshData[] meshes;
    }

    [Serializable]
    private sealed class MeshData
    {
        public string name;
        public float[] positions;
        public float[] normals;
        public int[] triangles;
        public Color color;
        public bool tintWithDriver;
    }

    [MenuItem("Tools/RC Club/Import Club Car Meshes")]
    private static void SelectFile()
    {
        string path = EditorUtility.OpenFilePanel("Import Club car meshes", "", "json");
        if (!string.IsNullOrEmpty(path)) Import(path);
    }

    public static void ImportBatch()
    {
        string[] args = Environment.GetCommandLineArgs();
        int fileIndex = Array.IndexOf(args, "-clubCarMeshFile");
        if (fileIndex >= 0)
        {
            if (fileIndex + 1 >= args.Length)
                throw new ArgumentException("Pass the Blender export path using -clubCarMeshFile.");
            Import(args[fileIndex + 1]);
            return;
        }

        int index = Array.IndexOf(args, "-clubCarMeshDirectory");
        if (index < 0 || index + 1 >= args.Length)
            throw new ArgumentException("Pass the Blender export directory using -clubCarMeshDirectory.");
        foreach (VehicleFamilyDefinition family in VehicleFamilyCatalog.Definitions)
            Import(Path.Combine(args[index + 1], "Club" + family.Id + ".json"));
    }

    private static void Import(string path)
    {
        MeshLibrary library = JsonUtility.FromJson<MeshLibrary>(File.ReadAllText(path));
        if (library?.meshes == null || library.meshes.Length == 0)
            throw new InvalidDataException("Blender did not export any mesh groups.");
        if (!IsFamilyFolder(library.folder))
            throw new InvalidDataException("Unknown vehicle art folder: " + library.folder);

        if (!AssetDatabase.IsValidFolder(ResourceFolder))
            AssetDatabase.CreateFolder("Assets/Resources", "VehicleArt");
        string folder = ResourceFolder + "/" + library.folder;
        if (!AssetDatabase.IsValidFolder(folder))
            AssetDatabase.CreateFolder(ResourceFolder, library.folder);

        var parts = new List<VehicleArtDefinition.Part>(library.meshes.Length);
        foreach (MeshData entry in library.meshes)
        {
            if (string.IsNullOrWhiteSpace(entry.name) || entry.name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                entry.positions == null || entry.positions.Length % 3 != 0 ||
                entry.normals == null || entry.normals.Length != entry.positions.Length ||
                entry.triangles == null || entry.triangles.Length % 3 != 0)
                throw new InvalidDataException("Malformed Blender mesh group.");
            string assetPath = folder + "/" + entry.name + ".asset";
            Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            if (mesh == null)
            {
                mesh = new Mesh { name = entry.name };
                AssetDatabase.CreateAsset(mesh, assetPath);
            }
            mesh.Clear();
            Vector3[] positions = AsVectors(entry.positions);
            Vector3[] normals = AsVectors(entry.normals);
            mesh.vertices = positions;
            mesh.normals = normals;
            mesh.triangles = entry.triangles;
            mesh.SetUVs(3, WeldedOutlineNormals(positions, normals));
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
            if (entry.name is not ("Tire" or "WheelHub"))
                parts.Add(new VehicleArtDefinition.Part
                {
                    Mesh = mesh,
                    Color = entry.color,
                    TintWithDriver = entry.tintWithDriver
                });
        }
        string partsPath = folder + "/Parts.asset";
        VehicleArtDefinition definition = AssetDatabase.LoadAssetAtPath<VehicleArtDefinition>(partsPath);
        if (definition == null)
        {
            definition = ScriptableObject.CreateInstance<VehicleArtDefinition>();
            AssetDatabase.CreateAsset(definition, partsPath);
        }
        definition.Configure(parts.ToArray());
        EditorUtility.SetDirty(definition);
        AssetDatabase.SaveAssets();
        Debug.Log($"[Club Cars] Imported {library.folder} with {parts.Count} body mesh groups.");
    }

    private static bool IsFamilyFolder(string folder)
    {
        foreach (VehicleFamilyDefinition family in VehicleFamilyCatalog.Definitions)
            if (folder == "Club" + family.Id) return true;
        return false;
    }

    private static Vector3[] AsVectors(float[] values)
    {
        var result = new Vector3[values.Length / 3];
        for (int i = 0; i < result.Length; i++)
            result[i] = new Vector3(values[i * 3], values[i * 3 + 1], values[i * 3 + 2]);
        return result;
    }

    private static List<Vector4> WeldedOutlineNormals(Vector3[] positions, Vector3[] normals)
    {
        var sums = new Dictionary<Vector3, Vector3>(positions.Length);
        for (int i = 0; i < positions.Length; i++)
        {
            sums.TryGetValue(positions[i], out Vector3 sum);
            sums[positions[i]] = sum + normals[i];
        }
        var directions = new List<Vector4>(positions.Length);
        for (int i = 0; i < positions.Length; i++)
        {
            Vector3 sum = sums[positions[i]];
            Vector3 direction = sum.sqrMagnitude > .001f ? sum.normalized : normals[i];
            directions.Add(new Vector4(direction.x, direction.y, direction.z, 0f));
        }
        return directions;
    }
}
