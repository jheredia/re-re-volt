using System;
using System.IO;
using Presentation;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>Reusable artist-authored garden props. Meshes and materials are saved separately for editing.</summary>
internal sealed class GardenDetailLibrary
{
    private const string Folder = "Assets/Prefabs/Track/GardenDetails";
    private readonly GameObject planter;
    private readonly GameObject crate;
    private readonly GameObject reel;
    private readonly GameObject fountain;
    private readonly GameObject wateringCan;
    private readonly Material foliage;
    private readonly Mesh broadLeaves;

    internal GardenDetailLibrary()
    {
        if (!AssetDatabase.IsValidFolder(Folder))
            AssetDatabase.CreateFolder("Assets/Prefabs/Track", "GardenDetails");

        Material clay = Material("Speckled terracotta", Color.white, .35f, Surface.Clay);
        foliage = Material("Veined leaves", Color.white, .31f, Surface.Leaf);
        foliage.SetFloat("_Cull", 0);
        EditorUtility.SetDirty(foliage);
        Material soil = Material("Dark potting mix", Color.white, .08f, Surface.Soil);
        Material deck = Material("Weathered crate timber", Color.white, .24f, Surface.Wood);
        Material charred = Material("Dark timber inside", new Color(.23f, .16f, .104f), .19f);
        Material steel = Material("Galvanized steel", new Color(.47f, .51f, .48f), .46f);
        steel.SetFloat("_Metallic", .44f);
        EditorUtility.SetDirty(steel);
        Material greenEnamel = Material("Sage enamel", new Color(.15f, .30f, .25f), .66f);
        Material blueEnamel = Material("Watering can enamel", new Color(.22f, .43f, .54f), .63f);
        Material rubber = Material("Dark garden hose rubber", new Color(.056f, .105f, .079f), .24f);
        Material brass = Material("Worn brass fittings", new Color(.53f, .36f, .16f), .55f);
        Material stone = Material("Aged limestone", Color.white, .29f, Surface.Stone);
        Material water = Material("Reflecting basin water", Color.white, .89f, Surface.Water);
        AssetDatabase.SaveAssets();

        Mesh bevel = MeshAsset("RoundedStock", GardenPropMeshes.RoundedBox);
        broadLeaves = MeshAsset("BroadLeafCluster", GardenPropMeshes.BroadLeaves);
        planter = Prefab("GardenPot", root =>
        {
            Model(root, "Thrown pot with rolled lip", MeshAsset("ThrownPot", () =>
                GardenPropMeshes.Lathe("Thrown pot", Profile(0,0,.26f,0,.295f,.024f,.31f,.09f,
                    .353f,.25f,.393f,.48f,.414f,.58f,.432f,.60f,.44f,.624f,.434f,.653f,
                    .412f,.669f,.383f,.664f,.362f,.646f,.355f,.615f,.347f,.54f,.31f,.17f,0,.17f))), clay, true);
            Model(root, "Inlaid potting mix", MeshAsset("SoilCap", () =>
                GardenPropMeshes.Lathe("Pot soil", Profile(.35f,.565f,.16f,.579f,0,.575f))), soil);
            var crown = Model(root, "Thirteen curled leaves", broadLeaves, foliage);
            crown.localPosition = Vector3.up * .57f;
            crown.localScale = new Vector3(.87f, 1.12f, .87f);
            var collision = root.gameObject.AddComponent<BoxCollider>();
            collision.center = Vector3.up * .34f;
            collision.size = new Vector3(.80f, .68f, .80f);
        }, true);

        crate = Prefab("TimberCrate", root =>
        {
            Stock(root, "Recessed interior", bevel, charred, new Vector3(0, .49f, 0), new Vector3(.88f, .92f, .88f));
            for (int side = 0; side < 4; side++)
            {
                float yaw = side * 90f;
                Quaternion turn = Quaternion.Euler(0, yaw, 0);
                var face = new GameObject("Framed slatted side").transform;
                face.SetParent(root, false);
                face.localRotation = turn;
                for (int board = 0; board < 4; board++)
                    Stock(face, "Horizontal board", bevel, deck, new Vector3(0, .19f + board * .205f, .465f),
                        new Vector3(.90f, .191f, .08f));
                for (int post = -1; post <= 1; post += 2)
                    Stock(face, "Corner brace", bevel, deck, new Vector3(.426f * post, .50f, .501f),
                        new Vector3(.092f, .96f, .065f));
            }
            for (int board = 0; board < 5; board++)
                Stock(root, "Top plank", bevel, deck, new Vector3(-.39f + board * .195f, .971f, 0),
                    new Vector3(.184f, .075f, .97f));
            var collider = root.gameObject.AddComponent<BoxCollider>();
            collider.center = Vector3.up * .5f;
            collider.size = Vector3.one;
        }, false);

        reel = Prefab("HoseReel", root =>
        {
            for (int stand = -1; stand <= 1; stand += 2)
            {
                Stock(root, "Enamel foot rail", bevel, greenEnamel, new Vector3(stand * .42f, .095f, 0),
                    new Vector3(.13f, .16f, .68f));
                Stock(root, "Axle pedestal", bevel, greenEnamel, new Vector3(stand * .42f, .47f, 0),
                    new Vector3(.14f, .83f, .19f));
                Transform cheek = Model(root, "Pressed reel flange", MeshAsset("ReelFlange", () =>
                    GardenPropMeshes.Lathe("Stamped reel flange", Profile(0,0,.28f,0,.32f,.018f,.35f,.05f,
                        .345f,.075f,.30f,.087f,.11f,.09f,0,.09f))), greenEnamel);
                cheek.SetLocalPositionAndRotation(new Vector3(stand * .327f, .84f, 0), Quaternion.Euler(0, 0, 90));
            }
            Model(root, "Six wraps of rubber hose", MeshAsset("HoseCoil", () =>
            {
                const int points = 145;
                var path = new Vector3[points];
                var width = new float[points];
                for (int i = 0; i < points; i++)
                {
                    float t = i / (points - 1f), angle = t * Mathf.PI * 12;
                    path[i] = new Vector3(Mathf.Lerp(-.29f, .29f, t), .84f + Mathf.Cos(angle) * .27f,
                        Mathf.Sin(angle) * .27f);
                    width[i] = .034f;
                }
                return GardenPropMeshes.Tube("Helical hose coil", path, width, 10);
            }), rubber, outline: true, outlineWidth: .008f);
            Stock(root, "Crank spindle", bevel, steel, new Vector3(.49f, .84f, 0), new Vector3(.18f, .07f, .07f));
            Stock(root, "Crank", bevel, steel, new Vector3(.59f, .94f, 0), new Vector3(.07f, .25f, .07f));
            Stock(root, "Rubber crank knob", bevel, rubber, new Vector3(.66f, 1.07f, 0), new Vector3(.21f, .095f, .095f));
        }, true);

        wateringCan = Prefab("WateringCan", root =>
        {
            Model(root, "Rounded enamel can", MeshAsset("CanBody", () => GardenPropMeshes.Lathe("Enamel can body",
                Profile(0,0,.20f,0,.24f,.045f,.255f,.10f,.257f,.32f,.24f,.39f,.20f,.43f,
                    .16f,.447f,.11f,.447f,.104f,.437f,.101f,.396f,0,.396f))), blueEnamel);
            Transform rose = Model(root, "Brass sprinkler rose", MeshAsset("SprinklerRose", () =>
                GardenPropMeshes.Lathe("Sprinkler rose", Profile(0,0,.052f,0,.078f,.037f,.094f,.061f,
                    .097f,.078f,.088f,.087f,0,.087f), 40)), brass);
            rose.SetLocalPositionAndRotation(new Vector3(.61f, .37f, 0), Quaternion.Euler(0, 0, -61));
            Model(root, "Tapered spout", MeshAsset("CanSpout", () =>
                GardenPropMeshes.Tube("Water spout", new[] { new Vector3(.20f,.12f,0), new Vector3(.30f,.15f,0),
                    new Vector3(.43f,.22f,0), new Vector3(.59f,.34f,0) },
                    new[] { .077f, .066f, .051f, .039f }, 18)), blueEnamel);
            Model(root, "Loop handle", MeshAsset("CanHandle", () =>
            {
                var path = new Vector3[29];
                var width = new float[path.Length];
                for (int i = 0; i < path.Length; i++)
                {
                    float t = Mathf.PI * i / (path.Length - 1f);
                    path[i] = new Vector3(-.19f - Mathf.Sin(t) * .255f, .205f - Mathf.Cos(t) * .139f, 0);
                    width[i] = .029f;
                }
                return GardenPropMeshes.Tube("Watering can handle", path, width, 12);
            }), greenEnamel);
        }, true);

        fountain = Prefab("CarvedStoneFountain", root =>
        {
            Vector2[] bowl = Profile(0,0,2.36f,0,2.50f,.08f,2.48f,.18f,2.32f,.24f,2.15f,.25f,2.16f,.38f,
                2.18f,.51f,2.23f,.63f,2.30f,.77f,2.39f,.82f,2.40f,.89f,2.35f,.97f,
                2.22f,1.02f,2.08f,.995f,2.02f,.94f,2.00f,.82f,1.83f,.56f,0,.48f);
            Mesh bowlMesh = MeshAsset("CarvedStoneBasin", () => GardenPropMeshes.Lathe("Carved stone bowl", bowl, 80));
            Model(root, "Rounded carved limestone basin", bowlMesh, stone, true)
                .gameObject.AddComponent<MeshCollider>().sharedMesh = bowlMesh;
            Model(root, "Turned pedestal and upper bowl", MeshAsset("FountainPedestal", () =>
                GardenPropMeshes.Lathe("Fountain pedestal", Profile(0,.48f,.64f,.48f,.67f,.56f,.59f,.66f,.46f,.71f,
                    .32f,.85f,.29f,1.12f,.34f,1.31f,.47f,1.38f,.69f,1.45f,.78f,1.54f,.77f,1.61f,
                    .68f,1.65f,.61f,1.60f,.50f,1.53f,0,1.50f))), stone);
            Model(root, "Basin water with concentric ripples", MeshAsset("FountainWater", () =>
                GardenPropMeshes.Lathe("Water surface", Profile(2.03f,.876f,1.8f,.888f,1.54f,.881f,1.33f,.892f,
                    1.09f,.883f,.85f,.889f,.61f,.88f,0,.884f), 80)), water);
            Model(root, "Small brass fountain nozzle", MeshAsset("FountainNozzle", () =>
                GardenPropMeshes.Lathe("Brass fountain nozzle", Profile(0,1.51f,.12f,1.51f,.13f,1.58f,
                    .10f,1.65f,.075f,1.77f,.085f,1.82f,.057f,1.85f,0,1.85f), 32)), brass);
        }, true);
    }

    internal void Planter(Transform parent, Vector3 position, float scale) =>
        Place(planter, parent, position, position.x * 27f, Vector3.one * scale);

    internal void Crate(Transform parent, Vector3 position, Vector3 size) =>
        Place(crate, parent, position, 0, size);

    internal void Fountain(Transform parent, Vector3 position) =>
        Place(fountain, parent, position, 0, Vector3.one);

    internal void HoseReel(Transform parent, Vector3 position, float yaw, float scale = 1f) =>
        Place(reel, parent, position, yaw, Vector3.one * scale);

    internal void Can(Transform parent, Vector3 position, float yaw, float scale = 1f) =>
        Place(wateringCan, parent, position, yaw, Vector3.one * scale);

    internal void Plants(Transform parent, Vector3 position, float scale, int seed)
    {
        Transform crown = Model(parent, "Curved foliage", broadLeaves, foliage);
        crown.SetLocalPositionAndRotation(position, Quaternion.Euler(0, seed * 31f, 0));
        crown.localScale = new Vector3(1.12f, 1.19f, 1.12f) * scale;
    }

    private static void Place(GameObject prefab, Transform parent, Vector3 position, float yaw, Vector3 scale)
    {
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        instance.transform.SetLocalPositionAndRotation(position, Quaternion.Euler(0, yaw, 0));
        instance.transform.localScale = scale;
    }

    private static Transform Model(Transform root, string name, Mesh mesh, Material material, bool outline = false,
        float outlineWidth = 0f)
    {
        var part = new GameObject(name).transform;
        part.SetParent(root, false);
        part.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        part.gameObject.AddComponent<MeshRenderer>().sharedMaterial = material;
        part.gameObject.AddComponent<TrackAuthoringVisual>().Configure(outline, width: outlineWidth);
        return part;
    }

    private static void Stock(Transform root, string name, Mesh mesh, Material material,
        Vector3 position, Vector3 scale)
    {
        Transform part = Model(root, name, mesh, material);
        part.localPosition = position;
        part.localScale = scale;
    }

    private static Vector2[] Profile(params float[] values)
    {
        if (values.Length % 2 != 0) throw new ArgumentException("Profile uses radius / height pairs.");
        var result = new Vector2[values.Length / 2];
        for (int i = 0; i < result.Length; i++) result[i] = new Vector2(values[i * 2], values[i * 2 + 1]);
        return result;
    }

    private static Mesh MeshAsset(string key, Func<Mesh> build)
    {
        string path = $"{Folder}/{key}.asset";
        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing != null) return existing;
        Mesh mesh = build();
        if (mesh.normals.Length == mesh.vertexCount) mesh.RecalculateTangents();
        AssetDatabase.CreateAsset(mesh, path);
        return mesh;
    }

    private static GameObject Prefab(string key, Action<Transform> build, bool occludable)
    {
        string path = $"{Folder}/{key}.prefab";
        GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (existing != null) return existing;
        var root = new GameObject(key);
        try
        {
            build(root.transform);
            if (occludable)
                root.AddComponent<NearCameraPresentationOccludable>().Configure(NearCameraOcclusionKind.Decoration);
            return PrefabUtility.SaveAsPrefabAsset(root, path) ??
                throw new IOException("Unity could not save " + path);
        }
        finally { Object.DestroyImmediate(root); }
    }

    private enum Surface { None, Clay, Leaf, Soil, Wood, Stone, Water }

    private static Material Material(string name, Color tint, float roughHighlight, Surface surface = Surface.None)
    {
        string path = $"{Folder}/{name}.mat";
        Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing != null) return existing;
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) throw new InvalidOperationException("URP Lit is required.");
        var material = new Material(shader)
            { name = name, color = tint, enableInstancing = true };
        material.SetFloat("_Smoothness", roughHighlight);
        if (surface != Surface.None)
        {
            material.mainTexture = Texture(surface, false);
            material.SetTexture("_BumpMap", Texture(surface, true));
            material.SetFloat("_BumpScale", surface == Surface.Water ? .32f : .62f);
            material.EnableKeyword("_NORMALMAP");
        }
        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    private static Texture2D Texture(Surface surface, bool normalMap)
    {
        string key = surface + (normalMap ? " relief" : " albedo");
        string path = $"{Folder}/{key}.asset";
        Texture2D existing = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if (existing != null) return existing;
        const int size = 128;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, true, normalMap)
            { name = key, wrapMode = TextureWrapMode.Repeat, anisoLevel = 8 };
        var pixels = new Color32[size * size];
        Color tint = surface switch
        {
            Surface.Clay => new Color(.64f, .33f, .216f),
            Surface.Leaf => new Color(.275f, .435f, .159f),
            Surface.Soil => new Color(.23f, .17f, .115f),
            Surface.Wood => new Color(.47f, .315f, .198f),
            Surface.Stone => new Color(.69f, .655f, .55f),
            _ => new Color(.24f, .50f, .49f)
        };
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float h = Relief(surface, x, y);
            if (!normalMap)
            {
                pixels[y * size + x] = new Color(tint.r * (1 + h), tint.g * (1 + h), tint.b * (1 + h), 1);
                continue;
            }
            float dx = Relief(surface, x - 1, y) - Relief(surface, x + 1, y);
            float dy = Relief(surface, x, y - 1) - Relief(surface, x, y + 1);
            Vector3 normal = new Vector3(dx * .72f, dy * .72f, 1).normalized;
            pixels[y * size + x] = new Color(normal.x * .5f + .5f, normal.y * .5f + .5f,
                normal.z * .5f + .5f, 1);
        }
        texture.SetPixels32(pixels);
        texture.Apply(true, false);
        AssetDatabase.CreateAsset(texture, path);
        return texture;
    }

    private static float Relief(Surface surface, int x, int y)
    {
        float speckle = Mathf.Sin(x * 7.116f + y * 3.756f) * Mathf.Cos(y * 5.326f - x * .873f) * .037f;
        float variation = Mathf.Sin(x * .148f + Mathf.Sin(y * .119f) * 2) * Mathf.Cos(y * .102f) * .048f;
        switch (surface)
        {
            case Surface.Leaf:
                float distance = Mathf.Abs(x - 63.5f);
                float vein = Mathf.Max(0, 1 - distance * .25f) * .31f;
                float ribs = Mathf.Pow(.5f + Mathf.Sin(y * .41f + distance * .28f) * .5f, 12) * .16f;
                return vein + ribs + variation - distance * .0017f;
            case Surface.Clay:
                return speckle * 1.35f + variation + .055f * Mathf.Sin(y * .65f) - y * .00045f;
            case Surface.Soil:
                return speckle * 3.6f + variation * 2.5f;
            case Surface.Wood:
                return Mathf.Sin(y * .48f + Mathf.Sin(x * .049f) * 1.8f) * .105f + speckle;
            case Surface.Stone:
                return variation * 1.6f + speckle * 1.7f;
            case Surface.Water:
                return .045f * Mathf.Sin(y * .92f + Mathf.Cos(x * .15f) * 1.7f) + variation * .51f;
            default:
                return 0f;
        }
    }
}
