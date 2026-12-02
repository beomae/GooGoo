using Unity.AI.Navigation;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static partial class GooGooMultiplayerScene
{
    private const int PigeonOnlyLayer = 9;
    private const int TrapLayer = 10;

    private static void AddDistrict()
    {
        var environment = GameObject.Find("Environment");
        var manager = Object.FindAnyObjectByType<NetworkManager>();
        var catcher = Object.FindAnyObjectByType<BirdCatcherAI>();
        if (!environment || !manager || !catcher) throw new System.InvalidOperationException("Missing GooGoo scene roots.");

        Transform floor = environment.transform.Find("Alley");
        floor.localScale = new Vector3(45, 1, 45);
        ResizeBoundary(environment.transform, "North wall", new(0, 1, 22.75f), new(46, 2, 0.5f));
        ResizeBoundary(environment.transform, "South wall", new(0, 1, -22.75f), new(46, 2, 0.5f));
        ResizeBoundary(environment.transform, "East wall", new(22.75f, 1, 0), new(0.5f, 2, 46));
        ResizeBoundary(environment.transform, "West wall", new(-22.75f, 1, 0), new(0.5f, 2, 46));

        var district = Point(environment.transform, "GooGoo 45m district", Vector3.zero);
        var wall = new Color(0.50f, 0.39f, 0.32f);
        var shops = new Color(0.31f, 0.44f, 0.48f);
        var metal = new Color(0.39f, 0.43f, 0.48f);
        Building(district, "Bakery", new(-14, 0, -9), new(7, 2.8f, 6), wall);
        Building(district, "Repair shop", new(13, 0, -8), new(8, 3.1f, 6), shops);
        Building(district, "Courtyard house", new(-15, 0, 6), new(7, 3.4f, 7), wall);
        Building(district, "Corner store", new(14, 0, 7), new(7, 3f, 7), shops);
        Building(district, "North apartments", new(0, 0, 16), new(13, 4.1f, 5), wall);
        Building(district, "Workshop", new(-15, 0, 16), new(8, 3f, 5), shops);
        Building(district, "Fish shop", new(15, 0, 16), new(7, 2.7f, 5), shops);

        var perches = Point(district, "Pigeon-only perches", Vector3.zero);
        Perch(perches, "Bakery crate step", new(-10, 0.56f, -11.7f), new(1.5f, 0.18f, 1.5f), wall);
        Perch(perches, "Bakery sign ledge", new(-10, 1.46f, -10.3f), new(1.15f, 0.18f, 1.65f), shops);
        Perch(perches, "Bakery roof eave", new(-10.6f, 2.36f, -9f), new(1.9f, 0.18f, 1.7f), wall);
        Perch(perches, "Bakery roof", new(-14, 2.88f, -9f), new(7.6f, 0.16f, 6.6f), wall);

        Perch(perches, "Balcony stair 1", new(10.1f, 0.59f, 3.1f), new(1.5f, 0.18f, 1.5f), metal);
        Perch(perches, "Balcony stair 2", new(10.1f, 1.49f, 4.55f), new(1.5f, 0.18f, 1.5f), metal);
        Perch(perches, "Second floor balcony rail", new(10.25f, 2.39f, 6.15f), new(1.3f, 0.16f, 2.5f), metal);
        Perch(perches, "Store roof", new(14, 3.08f, 7), new(7.5f, 0.16f, 7.5f), shops);

        Building(district, "Parked box truck", new(3.4f, 0, -13), new(2.6f, 1.95f, 5.3f), metal);
        Perch(perches, "Truck loading step", new(2, 0.64f, -16.2f), new(1.7f, 0.18f, 1.45f), metal);
        Perch(perches, "Truck bumper ledge", new(3.4f, 1.33f, -15.8f), new(2.1f, 0.18f, 1.2f), metal);
        Perch(perches, "Box truck roof", new(3.4f, 2.01f, -13), new(2.8f, 0.14f, 5.5f), metal);

        Building(district, "Utility pole", new(-3.5f, 0, 9.3f), new(0.26f, 3.7f, 0.26f), wall);
        for (int step = 0; step < 4; step++)
            Perch(perches, step == 3 ? "Utility pole crossarm" : "Utility pole step " + (step + 1),
                new(-3.5f + (step % 2 == 0 ? 0.65f : -0.65f), 0.64f + 0.88f * step, 9.3f),
                new(1.15f, 0.16f, 1.1f), metal);

        var drain = Point(district, "Pigeon-only drain 0.84m x 1.28m", new(-3.5f, 0, -5.35f));
        DistrictBlock(drain, "West wall section", new(-1.72f, 1.04f, 0), new(2.6f, 2.08f, 0.52f), wall);
        DistrictBlock(drain, "East wall section", new(1.72f, 1.04f, 0), new(2.6f, 2.08f, 0.52f), wall);
        DistrictBlock(drain, "Drain lintel", new(0, 1.68f, 0), new(0.84f, 0.8f, 0.52f), wall);
        var passage = drain.gameObject.AddComponent<NavMeshModifierVolume>();
        passage.center = new(0, 0.32f, 0);
        passage.size = new(0.95f, 0.75f, 0.85f);
        passage.area = 1;
        foreach (string name in new[] { "House A", "House B" })
            MarkNotWalkable(environment.transform.Find(name).gameObject);

        DistrictBlock(district, "West courtyard planter", new(-10.2f, 0.28f, 3.5f), new(2, 0.56f, 1.4f), wall);
        DistrictBlock(district, "East sidewalk bench", new(7.8f, 0.26f, -9.1f), new(2.25f, 0.52f, 0.66f), wall);
        DistrictBlock(district, "North planter", new(4.5f, 0.24f, 12), new(2.5f, 0.48f, 1.4f), wall);
        DistrictBlock(district, "East garden divider", new(10, 0.56f, 13), new(0.55f, 1.12f, 5), wall);

        var trapPrefab = CreateCatcherTrapPrefab();
        var networkLists = manager.NetworkConfig.Prefabs.NetworkPrefabsLists;
        var networkList = networkLists.Find(list => list);
        if (!networkList) throw new System.InvalidOperationException("The demo NetworkManager needs a Network Prefabs List.");
        if (!networkLists.Exists(list => list && list.Contains(trapPrefab)))
        {
            networkList.Add(new NetworkPrefab { Prefab = trapPrefab });
            EditorUtility.SetDirty(networkList);
        }
        Set(catcher, "trapPrefab", trapPrefab.GetComponent<CatcherTrap>());
        SetFloat(catcher, "sightDistance", 12f);
        SetInt(catcher, "obstructionMask", 1 | (1 << PigeonOnlyLayer));
        SetArray(catcher, "patrolPoints",
            Point(district, "Patrol west yard", new(-7, 0, 8)),
            Point(district, "Patrol north street", new(8.5f, 0, 12)),
            Point(district, "Patrol east yard", new(12, 0, -1)),
            Point(district, "Patrol south street", new(0, 0, -9.5f)),
            Point(district, "Patrol west street", new(-10, 0, -6)));

        ConfigureDisguiseAndDecoys(manager.NetworkConfig.PlayerPrefab, district);

        var surface = environment.GetComponent<NavMeshSurface>();
        surface.collectObjects = CollectObjects.Children;
        surface.layerMask = 1;
        surface.useGeometry = UnityEngine.AI.NavMeshCollectGeometry.PhysicsColliders;
        surface.BuildNavMesh();
        if (!surface.navMeshData) throw new System.InvalidOperationException("District NavMesh could not be baked.");
        AssetDatabase.CreateAsset(surface.navMeshData, AssetDatabase.GenerateUniqueAssetPath(Folder + "/DistrictNavMesh.asset"));
        EditorUtility.SetDirty(surface);
        EditorSceneManager.MarkSceneDirty(environment.scene);
        EditorSceneManager.SaveScene(environment.scene);
        AssetDatabase.SaveAssets();
    }

    private static void ResizeBoundary(Transform root, string name, Vector3 position, Vector3 size)
    {
        Transform wall = root.Find(name);
        wall.localPosition = position;
        wall.localScale = size;
        MarkNotWalkable(wall.gameObject);
    }

    private static void Building(Transform parent, string name, Vector3 basePosition, Vector3 size, Color color)
    {
        MarkNotWalkable(DistrictBlock(parent, name, basePosition + Vector3.up * size.y * 0.5f, size, color));
    }

    private static void MarkNotWalkable(GameObject item)
    {
        var modifier = item.GetComponent<NavMeshModifier>();
        if (!modifier) modifier = item.AddComponent<NavMeshModifier>();
        modifier.overrideArea = true;
        modifier.area = 1;
    }

    private static GameObject DistrictBlock(Transform parent, string name, Vector3 position, Vector3 size, Color color)
    {
        var item = GameObject.CreatePrimitive(PrimitiveType.Cube);
        item.name = name;
        item.transform.SetParent(parent, false);
        item.transform.localPosition = position;
        item.transform.localScale = size;
        string path = Folder + "/District " + ColorUtility.ToHtmlStringRGB(color) + ".mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!material)
        {
            material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = color };
            AssetDatabase.CreateAsset(material, path);
        }
        item.GetComponent<Renderer>().sharedMaterial = material;
        return item;
    }

    private static void Perch(Transform parent, string name, Vector3 position, Vector3 size, Color color)
    {
        DistrictBlock(parent, name, position, size, color).layer = PigeonOnlyLayer;
    }

    private static void SetFloat(Object target, string field, float value)
    {
        var serialized = new SerializedObject(target);
        serialized.FindProperty(field).floatValue = value;
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    private static GameObject CreateCatcherTrapPrefab()
    {
        string path = Folder + "/Catcher Trap.prefab";
        var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (existing) return existing;

        var trap = new GameObject("Catcher Trap");
        trap.layer = TrapLayer;
        trap.AddComponent<CatcherTrap>();
        var collider = trap.GetComponent<BoxCollider>();
        collider.center = new(0, 0.25f, 0);
        collider.size = new(1.1f, 0.5f, 1.1f);
        collider.isTrigger = true;
        var body = trap.GetComponent<Rigidbody>();
        body.useGravity = false;
        body.isKinematic = true;
        Block(trap.transform, "Trap plate", new(0, 0.045f, 0), new(1.1f, 0.09f, 1.1f), false,
            new Color(0.55f, 0.19f, 0.11f));
        var result = PrefabUtility.SaveAsPrefabAsset(trap, path);
        Object.DestroyImmediate(trap);
        return result;
    }

    private static void ConfigureDisguiseAndDecoys(GameObject prefab, Transform district)
    {
        string path = AssetDatabase.GetAssetPath(prefab);
        var player = PrefabUtility.LoadPrefabContents(path);
        GameObject decoyPrefab;
        try
        {
            var controller = player.GetComponent<PigeonPlayerController>();
            var hand = player.GetComponent<PigeonHandGrabber>();
            SetInt(hand, "trapMask", 1 << TrapLayer);
            SetInt(hand, "obstructionMask", 1 | (1 << PigeonOnlyLayer));
            SetInt(controller, "hazardGroundMask", 1 | (1 << PigeonOnlyLayer));
            SetFloat(controller, "jumpSpeed", 7f);
            var visual = Point(player.transform, "Mobile visual", Vector3.zero);
            string[] parts = { "Pigeon body", "Pigeon head", "Beak", "Right wing hand", "Left wing hand" };
            var model = new GameObject("DecoyPigeon");
            foreach (string part in parts)
            {
                Transform source = player.transform.Find(part);
                source.SetParent(visual, true);
                Object.Instantiate(source.gameObject, model.transform, false).name = part;
            }
            foreach (string hat in new[] { "Dash cap", "Quiet cap" })
            {
                Transform child = player.transform.Find(hat);
                if (child) child.SetParent(visual, true);
            }
            decoyPrefab = PrefabUtility.SaveAsPrefabAsset(model, Folder + "/DecoyPigeon.prefab");
            Object.DestroyImmediate(model);
            var decoy = (GameObject)PrefabUtility.InstantiatePrefab(decoyPrefab, player.transform);
            decoy.SetActive(false);
            var disguise = player.AddComponent<PigeonDisguise>();
            Set(disguise, "mobileVisual", visual.gameObject);
            Set(disguise, "standingDecoy", decoy);
            PrefabUtility.SaveAsPrefabAsset(player, path);
        }
        finally { PrefabUtility.UnloadPrefabContents(player); }

        var placement = Point(district, "DecoyPigeon props (18)", Vector3.zero);
        Vector3[] positions =
        {
            new(-14, 2.96f, -9), new(-10.6f, 2.45f, -9), new(-10, 1.55f, -10.3f),
            new(-8.5f, 0, -2.6f), new(-10.2f, 0.56f, 3.5f), new(7.8f, 0.52f, -9.1f),
            new(3.4f, 2.08f, -13), new(3.4f, 1.42f, -15.8f), new(10.25f, 2.47f, 6.15f),
            new(14, 3.16f, 7), new(-4.15f, 3.36f, 9.3f), new(4.5f, 0.48f, 12),
            new(-20, 0, 16), new(21, 0, 8), new(10.8f, 0, 12), new(-15, 3.4f, 6),
            new(15, 2.7f, 16), new(2, 0, -19)
        };
        for (int i = 0; i < positions.Length; i++)
        {
            var decoy = (GameObject)PrefabUtility.InstantiatePrefab(decoyPrefab, placement);
            decoy.name = "DecoyPigeon " + (i + 1).ToString("00");
            decoy.transform.SetPositionAndRotation(positions[i], Quaternion.Euler(0, i * 47 % 360, 0));
        }
    }
}
