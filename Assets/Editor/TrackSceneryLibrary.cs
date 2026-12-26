using System;
using Presentation;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>Reusable physical props. Unit ramp noses start at the prefab origin.</summary>
internal sealed class TrackSceneryLibrary
{
    private const string Folder = "Assets/Prefabs/Track/ClubScenery";

    private readonly GameObject ramp;
    private readonly GameObject crate;
    private readonly GameObject bench;
    private readonly GameObject planter;

    internal TrackSceneryLibrary()
    {
        EnsureFolder();
        Material plywood = MaterialAsset("Plywood", new Color(.69f, .46f, .24f));
        Material slat = MaterialAsset("Crate slats", new Color(.47f, .28f, .14f));
        ApplyTimberFinish(plywood, "Ramp deck grain", true);
        ApplyTimberFinish(slat, "Crate board grain", false);
        Material frame = MaterialAsset("Painted green steel", new Color(.20f, .35f, .25f));
        Material leaf = MaterialAsset("Leaf green", new Color(.29f, .46f, .16f));
        Material terracotta = MaterialAsset("Terracotta", new Color(.67f, .30f, .20f));
        ramp = Prefab("PlywoodRamp", root => MakeRamp(root, plywood));
        crate = Prefab("SupportCrate", root =>
        {
            Part(root, "Crate", PrimitiveType.Cube, new Vector3(0, .5f, 0), Vector3.one, slat, true);
            for (int i = 0; i < 4; i++)
                Part(root, "Top slat", PrimitiveType.Cube, new Vector3(0, .985f, -.375f + i * .25f),
                    new Vector3(1.02f, .055f, .225f), plywood);
        });
        bench = Prefab("PottingBench", root =>
        {
            GameObject top = Part(root, "Bench deck", PrimitiveType.Cube,
                new Vector3(0, .66f, 0), new Vector3(2.1f, .16f, 5f), plywood, true);
            MakeDrivable(top);
            for (int x = -1; x <= 1; x += 2)
            for (int z = -1; z <= 1; z += 2)
                Part(root, "Steel leg", PrimitiveType.Cube,
                    new Vector3(.91f * x, .29f, 2.25f * z), new Vector3(.13f, .58f, .13f), frame, true);
        });
        planter = Prefab("TerracottaPlanter", root =>
        {
            Part(root, "Terracotta pot", PrimitiveType.Cylinder, new Vector3(0, .36f, 0),
                new Vector3(.85f, .36f, .85f), terracotta, true);
            Part(root, "Rim", PrimitiveType.Cylinder, new Vector3(0, .67f, 0),
                new Vector3(.98f, .08f, .98f), terracotta);
            for (int i = 0; i < 5; i++)
            {
                float a = i * Mathf.PI * .4f;
                Part(root, "Foliage", PrimitiveType.Sphere,
                    new Vector3(Mathf.Cos(a) * .29f, .84f + i % 2 * .17f, Mathf.Sin(a) * .29f),
                    new Vector3(.56f, .69f, .56f), leaf);
            }
            root.gameObject.AddComponent<NearCameraPresentationOccludable>()
                .Configure(NearCameraOcclusionKind.Decoration);
        });
    }

    private static void ApplyTimberFinish(Material material, string name, bool deck)
    {
        string path = $"{Folder}/{name}.asset";
        Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if (texture == null)
        {
            const int size = 256;
            texture = new Texture2D(size, size, TextureFormat.RGB24, true)
                { name = name, wrapMode = TextureWrapMode.Repeat, anisoLevel = 8 };
            var pixels = new Color32[size * size];
            var random = new System.Random(deck ? 702 : 331);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float grain = Mathf.Sin(x * 1.2f + Mathf.Sin(y * .036f) * 2.1f) * .045f
                    + Mathf.Sin(x * .52f - y * .013f) * .068f + ((float)random.NextDouble() - .5f) * .09f;
                bool seam = (x + 2) % 64 < 3;
                Color wood = deck ? new Color(.68f, .49f, .31f) : new Color(.38f, .24f, .14f);
                wood *= 1 + grain - (seam ? .39f : 0f);
                if (deck && (x < 10 || x > 245))
                    wood = Color.Lerp(wood, new Color(.91f, .78f, .38f), .68f + grain);
                if (deck && y >= 13 && y <= 26)
                    wood = Color.Lerp(wood, ((x + y * 2) / 15) % 2 == 0
                        ? new Color(.91f, .69f, .22f) : new Color(.18f, .19f, .17f), .84f + grain);
                if (deck && (Mathf.Abs(x - 16) < 2 || Mathf.Abs(x - 238) < 2) && y % 49 < 3)
                    wood = new Color(.25f, .26f, .24f);
                wood.a = 1f;
                pixels[y * size + x] = wood;
            }
            texture.SetPixels32(pixels);
            texture.Apply(true, false);
            AssetDatabase.CreateAsset(texture, path);
        }
        if (material.mainTexture == texture) return;
        material.mainTexture = texture;
        material.color = Color.white;
        EditorUtility.SetDirty(material);
    }

    internal void Ramp(Transform parent, string name, Vector3 start, Vector3 end, float width)
    {
        Vector3 horizontal = Vector3.ProjectOnPlane(end - start, Vector3.up);
        if (horizontal.sqrMagnitude < .01f || Mathf.Abs(end.y - start.y) < .01f)
            throw new ArgumentException("Ramp requires a span and a height change.");
        bool descends = end.y < start.y;
        Vector3 nose = descends ? end : start;
        Quaternion facing = Quaternion.LookRotation(descends ? -horizontal : horizontal);
        Place(ramp, parent, name, nose, facing, new Vector3(width, Mathf.Abs(end.y - start.y), horizontal.magnitude));
    }

    internal void Crate(Transform parent, Vector3 position, Vector3 size) =>
        Place(crate, parent, "Support crate", position, Quaternion.identity, size);

    internal void Bench(Transform parent, Vector3 position, Quaternion facing) =>
        Place(bench, parent, "Potting bench", position, facing, Vector3.one);

    internal void Planter(Transform parent, Vector3 position, float size) =>
        Place(planter, parent, "Terracotta planter", position, Quaternion.identity, Vector3.one * size);

    private static void Place(GameObject asset, Transform parent, string name, Vector3 position,
        Quaternion facing, Vector3 scale)
    {
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
        instance.name = name;
        instance.transform.SetLocalPositionAndRotation(position, facing);
        instance.transform.localScale = scale;
    }

    private static void MakeRamp(Transform root, Material plywood)
    {
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(Folder + "/UnitRamp.asset");
        if (mesh == null)
        {
            mesh = new Mesh
            {
                name = "Unit ramp",
                vertices = new[]
                {
                    new Vector3(-.5f, 0, 0), new Vector3(.5f, 0, 0),
                    new Vector3(-.5f, 0, 1), new Vector3(.5f, 0, 1),
                    new Vector3(-.5f, 1, 1), new Vector3(.5f, 1, 1),
                },
                triangles = new[] { 0, 4, 1, 1, 4, 5, 0, 2, 4, 1, 5, 3, 2, 3, 4, 3, 5, 4, 0, 1, 2, 1, 3, 2 },
                uv = new[] { Vector2.zero, Vector2.right, Vector2.up, Vector2.one, Vector2.up, Vector2.one }
            };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, Folder + "/UnitRamp.asset");
        }
        root.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        root.gameObject.AddComponent<MeshRenderer>().sharedMaterial = plywood;
        root.gameObject.AddComponent<MeshCollider>().sharedMesh = mesh;
        root.gameObject.AddComponent<TrackAuthoringVisual>().Configure(false, false);
        MakeDrivable(root.gameObject);
    }

    private static void MakeDrivable(GameObject surface)
    {
        surface.layer = PrototypeCircuitBuilder.DrivableLayer;
        surface.AddComponent<TrackSurfaceMarker>().Configure(TrackSurfaceKind.WorkbenchWood);
    }

    private static GameObject Part(Transform parent, string name, PrimitiveType shape, Vector3 position,
        Vector3 scale, Material material, bool solid = false)
    {
        GameObject part = GameObject.CreatePrimitive(shape);
        part.name = name;
        part.transform.SetParent(parent, false);
        part.transform.localPosition = position;
        part.transform.localScale = scale;
        if (!solid) Object.DestroyImmediate(part.GetComponent<Collider>());
        part.GetComponent<Renderer>().sharedMaterial = material;
        part.AddComponent<TrackAuthoringVisual>().Configure(true, false);
        return part;
    }

    private static Material MaterialAsset(string name, Color color)
    {
        string path = $"{Folder}/{name}.mat";
        Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing != null) return existing;
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) throw new InvalidOperationException("Missing URP Lit shader");
        var material = new Material(shader) { name = name, color = color, enableInstancing = true };
        material.SetFloat("_Smoothness", .2f);
        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    private static GameObject Prefab(string name, Action<Transform> build)
    {
        string path = $"{Folder}/{name}.prefab";
        GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (existing != null) return existing;
        var root = new GameObject(name);
        try
        {
            build(root.transform);
            return PrefabUtility.SaveAsPrefabAsset(root, path) ??
                throw new InvalidOperationException("Could not save prop " + path);
        }
        finally { Object.DestroyImmediate(root); }
    }

    private static void EnsureFolder()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Prefabs/Track"))
            AssetDatabase.CreateFolder("Assets/Prefabs", "Track");
        if (!AssetDatabase.IsValidFolder(Folder))
            AssetDatabase.CreateFolder("Assets/Prefabs/Track", "ClubScenery");
    }
}
