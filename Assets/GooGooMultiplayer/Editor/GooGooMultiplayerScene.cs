using Unity.AI.Navigation;
using Unity.Netcode;
using Unity.Netcode.Components;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

public static partial class GooGooMultiplayerScene
{
    private const string Folder = "Assets/GooGooMultiplayer/Demo";
    public const string ScenePath = Folder + "/GooGoo_Coop.unity";

    [MenuItem("GooGoo/Open Co-op Scene")]
    public static void Open()
    {
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath))
        {
            EditorSceneManager.OpenScene(ScenePath);
            if (!Object.FindAnyObjectByType<NetworkDumpster>()) AddGameplayObjects();
            if (!GameObject.Find("GooGoo 45m district")) AddDistrict();
            if (!GameObject.Find("Pigeon traversal routes")) AddTraversalRoutes();
            ConfigurePigeonHeadBob();
            return;
        }

        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/GooGooMultiplayer", "Demo");
        EnsureTag();
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var environment = new GameObject("Environment");
        Block(environment.transform, "Alley", new(0, -0.5f, 0), new(24, 1, 24), true);
        Block(environment.transform, "House A", new(-5, 1.5f, 2), new(4, 3, 4), true);
        Block(environment.transform, "House B", new(5, 1.5f, 3), new(4, 3, 5), true);
        Block(environment.transform, "North wall", new(0, 1, 12), new(24, 2, 1), true);
        Block(environment.transform, "South wall", new(0, 1, -12), new(24, 2, 1), true);
        Block(environment.transform, "West wall", new(-12, 1, 0), new(1, 2, 24), true);
        Block(environment.transform, "East wall", new(12, 1, 0), new(1, 2, 24), true);
        var surface = environment.AddComponent<NavMeshSurface>();
        surface.collectObjects = CollectObjects.Children;
        surface.BuildNavMesh();
        if (surface.navMeshData && !AssetDatabase.Contains(surface.navMeshData))
            AssetDatabase.CreateAsset(surface.navMeshData, Folder + "/AlleyNavMesh.asset");

        var light = new GameObject("Sun").AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 1.35f;
        light.transform.rotation = Quaternion.Euler(48, -25, 0);

        var player = CreatePlayer();
        var nest = new GameObject("Shared nest").AddComponent<SharedNestZone>();
        nest.transform.position = new(-5, 0, -8);
        var trigger = nest.GetComponent<BoxCollider>();
        trigger.center = Vector3.up;
        trigger.size = new(4, 2, 3);
        trigger.isTrigger = true;
        Block(nest.transform, "Nest marker", new(0, 0.02f, 0), new(4, 0.05f, 3), false, new Color(0.55f, 0.35f, 0.13f));

        var cage = new GameObject("Bird cage").AddComponent<NetworkBirdCage>();
        cage.transform.position = new(7, 0, -5);
        cage.gameObject.layer = 7;
        var cageTrigger = cage.gameObject.AddComponent<BoxCollider>();
        cageTrigger.center = Vector3.up;
        cageTrigger.size = new(2, 2, 2);
        cageTrigger.isTrigger = true;
        Set(cage, "capturePoint", Point(cage.transform, "Capture point", Vector3.zero));
        Set(cage, "releasePoint", Point(cage.transform, "Release point", new(0, 0, -2)));
        Set(cage, "handle", Point(cage.transform, "Latch", new(0, 0.8f, -1)));
        for (int i = -2; i <= 2; i++)
            Block(cage.transform, "Bar", new(i * 0.4f, 0.9f, 0.9f), new(0.08f, 1.8f, 0.08f), false, Color.gray);
        var door = Block(cage.transform, "Door bars", new(0, 0.9f, -0.9f), new(1.6f, 1.8f, 0.1f), false, Color.gray);
        Set(cage, "closedDoorVisual", door);

        var catcher = new GameObject("Bird catcher").AddComponent<BirdCatcherAI>();
        catcher.transform.position = new(0, 0, 7);
        catcher.GetComponent<NavMeshAgent>().speed = 3.4f;
        Block(catcher.transform, "Uniform", Vector3.up, new(0.75f, 1.7f, 0.65f), false, new Color(0.6f, 0.18f, 0.12f));
        SetArray(catcher, "cages", cage);
        SetArray(catcher, "patrolPoints",
            Point(null, "West patrol", new(-7, 0, 7)), Point(null, "East patrol", new(7, 0, 7)),
            Point(null, "Alley patrol", new(0, 0, 1)));
        SetInt(catcher, "obstructionMask", 1);
        SpawnLoot("Tin can", new(-2, 0.6f, -2), false);
        SpawnLoot("Lunch box", new(3, 0.6f, 0), false);
        SpawnLoot("Heavy crate", new(0, 0.6f, -3), true);

        var session = new GameObject("GooGoo network session").AddComponent<GooGooSession>();
        var manager = session.GetComponent<NetworkManager>();
        manager.NetworkConfig ??= new NetworkConfig();
        manager.NetworkConfig.NetworkTransport = session.GetComponent<UnityTransport>();
        manager.NetworkConfig.PlayerPrefab = player;
        manager.NetworkConfig.ConnectionApproval = true;
        Set(session, "nest", nest);
        Set(session, "cage", cage);

        EditorSceneManager.SaveScene(scene, ScenePath);
        AddGameplayObjects();
        AddDistrict();
        AddTraversalRoutes();
        ConfigurePigeonHeadBob();
        AssetDatabase.SaveAssets();
    }

    public static void ConfigurePigeonHeadBob()
    {
        string path = Folder + "/Pigeon.prefab";
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (!asset || asset.GetComponent<PigeonHeadBob>()) return;
        var player = PrefabUtility.LoadPrefabContents(path);
        try
        {
            var head = player.transform.Find("Mobile visual/Pigeon head");
            var beak = player.transform.Find("Mobile visual/Beak");
            if (!head || !beak) throw new System.InvalidOperationException("Pigeon head and beak are required.");
            var bob = player.AddComponent<PigeonHeadBob>();
            Set(bob, "head", head);
            Set(bob, "beak", beak);
            PrefabUtility.SaveAsPrefabAsset(player, path);
        }
        finally { PrefabUtility.UnloadPrefabContents(player); }
        AssetDatabase.SaveAssets();
    }

    private static void AddGameplayObjects()
    {
        var manager = Object.FindAnyObjectByType<NetworkManager>();
        var catcher = Object.FindAnyObjectByType<BirdCatcherAI>();
        if (!manager || !catcher || !manager.NetworkConfig.PlayerPrefab)
            throw new System.InvalidOperationException("The GooGoo demo requires its network session, catcher, and player prefab.");

        var peel = CreateDynamicPrefab("Slip Hazard", true, new Color(1f, 0.72f, 0.08f), PrimitiveType.Sphere);
        var can = CreateDynamicPrefab("Dumpster Can", false, new Color(0.20f, 0.58f, 0.70f), PrimitiveType.Cylinder);
        var carton = CreateDynamicPrefab("Dumpster Carton", false, new Color(0.83f, 0.42f, 0.21f), PrimitiveType.Cube);
        var listPath = Folder + "/CoopNetworkPrefabs.asset";
        var lists = manager.NetworkConfig.Prefabs.NetworkPrefabsLists;
        var prefabs = lists.Find(list => list);
        if (!prefabs) prefabs = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>(listPath);
        if (!prefabs)
        {
            prefabs = ScriptableObject.CreateInstance<NetworkPrefabsList>();
            AssetDatabase.CreateAsset(prefabs, listPath);
        }
        if (!lists.Contains(prefabs)) lists.Add(prefabs);
        foreach (var prefab in new[] { peel, can, carton })
            if (!lists.Exists(list => list && list.Contains(prefab))) prefabs.Add(new NetworkPrefab { Prefab = prefab });
        EditorUtility.SetDirty(prefabs);
        EditorUtility.SetDirty(manager);

        string playerPath = AssetDatabase.GetAssetPath(manager.NetworkConfig.PlayerPrefab);
        var player = PrefabUtility.LoadPrefabContents(playerPath);
        try
        {
            var controller = player.GetComponent<PigeonPlayerController>();
            Set(controller, "slipHazardPrefab", peel.GetComponent<SlipHazard>());
            SetInt(player.GetComponent<PigeonHandGrabber>(), "dumpsterMask", 1 << 1);
            if (!player.transform.Find("Coo effect"))
            {
                var effect = Point(player.transform, "Coo effect", new(0, 0.95f, 0)).gameObject.AddComponent<ParticleSystem>();
                var settings = effect.main;
                settings.loop = false;
                settings.playOnAwake = false;
                settings.duration = 0.5f;
                settings.startLifetime = 0.5f;
                settings.startSpeed = 2.8f;
                settings.startSize = 0.23f;
                settings.startColor = new Color(1f, 0.79f, 0.26f);
                var emission = effect.emission;
                emission.rateOverTime = 0;
                emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)18) });
                var material = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
                AssetDatabase.CreateAsset(material, AssetDatabase.GenerateUniqueAssetPath(Folder + "/Coo particles.mat"));
                effect.GetComponent<ParticleSystemRenderer>().sharedMaterial = material;
                Set(controller, "cooEffect", effect);
            }
            PrefabUtility.SaveAsPrefabAsset(player, playerPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(player); }

        var uniform = catcher.transform.Find("Uniform");
        if (uniform && uniform.parent == catcher.transform)
        {
            var pivot = Point(catcher.transform, "Slip visual pivot", Vector3.zero);
            uniform.SetParent(pivot, true);
            Set(catcher, "stunVisual", pivot);
        }
        if (!catcher.TryGetComponent<Collider>(out _))
        {
            var collider = catcher.gameObject.AddComponent<CapsuleCollider>();
            collider.center = Vector3.up * 0.85f;
            collider.height = 1.7f;
            collider.radius = 0.35f;
            collider.isTrigger = true;
        }

        var dumpster = new GameObject("Dumpster").AddComponent<NetworkDumpster>();
        dumpster.transform.position = new(-7.8f, 0, -3.5f);
        dumpster.transform.rotation = Quaternion.Euler(0, 90, 0);
        dumpster.gameObject.layer = 1;
        var reach = dumpster.GetComponent<BoxCollider>();
        reach.isTrigger = true;
        reach.center = new(0, 0.65f, 0);
        reach.size = new(2.1f, 1.3f, 1.35f);
        var shell = Block(dumpster.transform, "Bin body", new(0, 0.57f, 0), new(2, 1.12f, 1.25f), true, new Color(0.17f, 0.34f, 0.27f));
        shell.layer = 1;
        var hinge = Point(dumpster.transform, "Lid hinge", new(0, 1.15f, -0.61f));
        Block(hinge, "Lid", new(0, 0.04f, 0.62f), new(2.1f, 0.12f, 1.35f), false, new Color(0.25f, 0.43f, 0.34f));
        Set(dumpster, "lid", hinge);
        Set(dumpster, "handle", Point(dumpster.transform, "Handle", new(0, 0.88f, 0.72f)));
        Set(dumpster, "lootExit", Point(dumpster.transform, "Loot exit", new(0, 1.45f, 0.64f)));
        SetArray(dumpster, "lootPrefabs", can, carton);
        EditorSceneManager.MarkSceneDirty(dumpster.gameObject.scene);
        EditorSceneManager.SaveScene(dumpster.gameObject.scene);
        AssetDatabase.SaveAssets();
    }

    private static GameObject CreateDynamicPrefab(string name, bool hazard, Color color, PrimitiveType shape)
    {
        string path = Folder + "/" + name + ".prefab";
        var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (existing) return existing;

        var root = new GameObject(name);
        if (hazard)
        {
            root.layer = 1;
            root.AddComponent<SlipHazard>();
            var body = root.GetComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            var trigger = root.GetComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.center = new(0, 0.23f, 0);
            trigger.size = new(0.95f, 0.46f, 0.95f);
            Block(root.transform, "Peel", new(0, 0.06f, 0), new(0.68f, 0.13f, 0.55f), false, color, shape);
        }
        else
        {
            root.tag = "LootItem";
            root.layer = 6;
            root.AddComponent<NetworkLootItem>();
            root.AddComponent<BoxCollider>().size = new(0.32f, 0.36f, 0.32f);
            root.GetComponent<Rigidbody>().collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            Block(root.transform, "Loot visual", Vector3.zero, new(0.32f, 0.26f, 0.32f), false, color, shape);
        }

        var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
        return prefab;
    }

    private static GameObject CreatePlayer()
    {
        var root = new GameObject("Network pigeon");
        root.AddComponent<NetworkObject>();
        var player = root.AddComponent<PigeonPlayerController>();
        var motor = root.GetComponent<CharacterController>();
        motor.center = new(0, 0.55f, 0);
        motor.height = 1.1f;
        motor.radius = 0.29f;
        root.layer = 8;
        var hand = root.AddComponent<PigeonHandGrabber>();
        Block(root.transform, "Pigeon body", new(0, 0.4f, 0), new(0.58f, 0.55f, 0.72f), false, new Color(0.40f, 0.45f, 0.58f), PrimitiveType.Sphere);
        Block(root.transform, "Pigeon head", new(0, 0.76f, 0.24f), new(0.36f, 0.36f, 0.36f), false, new Color(0.36f, 0.43f, 0.58f), PrimitiveType.Sphere);
        Block(root.transform, "Beak", new(0, 0.74f, 0.44f), new(0.15f, 0.1f, 0.16f), false, new Color(0.89f, 0.57f, 0.18f));
        Block(root.transform, "Right wing hand", new(0.37f, 0.53f, 0.24f), new(0.22f, 0.17f, 0.42f), false, new Color(0.33f, 0.37f, 0.49f), PrimitiveType.Sphere);
        Block(root.transform, "Left wing hand", new(-0.37f, 0.53f, 0.24f), new(0.22f, 0.17f, 0.42f), false, new Color(0.33f, 0.37f, 0.49f), PrimitiveType.Sphere);
        var speedHat = Block(root.transform, "Dash cap", new(0, 0.96f, 0.25f), new(0.37f, 0.11f, 0.38f), false, Color.red, PrimitiveType.Cylinder);
        var quietHat = Block(root.transform, "Quiet cap", new(0, 0.96f, 0.25f), new(0.38f, 0.11f, 0.38f), false, new Color(0.20f, 0.43f, 0.25f), PrimitiveType.Cylinder);
        ConfigureHats(player, speedHat, quietHat);
        Set(hand, "handSocket", Point(root.transform, "HandSocket", new(0.37f, 0.53f, 0.64f)));
        SetInt(hand, "lootMask", 1 << 6);
        SetInt(hand, "cageMask", 1 << 7);
        SetInt(hand, "obstructionMask", 1);
        var cameraPivot = Point(root.transform, "Owner camera anchor", Vector3.zero);
        var camera = Point(cameraPivot, "Camera", new(0, 7, -8));
        camera.localRotation = Quaternion.Euler(37, 0, 0);
        camera.gameObject.AddComponent<Camera>();
        camera.gameObject.AddComponent<AudioListener>();
        cameraPivot.gameObject.AddComponent<GooGooCameraAnchor>();
        cameraPivot.gameObject.SetActive(false);
        Set(player, "ownerCamera", cameraPivot.gameObject);

        var prefab = PrefabUtility.SaveAsPrefabAsset(root, Folder + "/Pigeon.prefab");
        Object.DestroyImmediate(root);
        return prefab;
    }

    private static void SpawnLoot(string name, Vector3 position, bool heavy)
    {
        var root = GameObject.CreatePrimitive(heavy ? PrimitiveType.Cube : PrimitiveType.Cylinder);
        root.name = name;
        root.tag = "LootItem";
        root.layer = 6;
        root.transform.position = position;
        root.transform.localScale = Vector3.one * (heavy ? 0.8f : 0.42f);
        var item = root.AddComponent<NetworkLootItem>();
        SetBool(item, "requiresPartner", heavy);
        SetInt(item, "score", heavy ? 250 : 100);
        var body = root.GetComponent<Rigidbody>();
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        Paint(root, heavy ? new Color(0.53f, 0.30f, 0.14f) : new Color(0.8f, 0.72f, 0.28f));
    }

    private static void ConfigureHats(PigeonPlayerController player, GameObject speedHat, GameObject quietHat)
    {
        var settings = new SerializedObject(player);
        var hats = settings.FindProperty("hats");
        hats.arraySize = 2;
        var speed = hats.GetArrayElementAtIndex(0);
        speed.FindPropertyRelative("visual").objectReferenceValue = speedHat;
        speed.FindPropertyRelative("moveMultiplier").floatValue = 1.2f;
        speed.FindPropertyRelative("glideMultiplier").floatValue = 1.35f;
        speed.FindPropertyRelative("noiseMultiplier").floatValue = 1;
        var quiet = hats.GetArrayElementAtIndex(1);
        quiet.FindPropertyRelative("visual").objectReferenceValue = quietHat;
        quiet.FindPropertyRelative("moveMultiplier").floatValue = 1;
        quiet.FindPropertyRelative("glideMultiplier").floatValue = 1;
        quiet.FindPropertyRelative("noiseMultiplier").floatValue = 0.35f;
        settings.ApplyModifiedPropertiesWithoutUndo();
        speedHat.SetActive(false);
        quietHat.SetActive(false);
    }

    private static GameObject Block(Transform parent, string name, Vector3 position, Vector3 size,
        bool solid, Color? color = null, PrimitiveType shape = PrimitiveType.Cube)
    {
        var block = GameObject.CreatePrimitive(shape);
        block.name = name;
        block.transform.SetParent(parent, false);
        block.transform.localPosition = position;
        block.transform.localScale = size;
        if (!solid) Object.DestroyImmediate(block.GetComponent<Collider>());
        Paint(block, color ?? new Color(0.49f, 0.51f, 0.48f));
        return block;
    }

    private static void Paint(GameObject target, Color color)
    {
        var material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = color };
        AssetDatabase.CreateAsset(material, AssetDatabase.GenerateUniqueAssetPath(Folder + "/" + target.name + ".mat"));
        target.GetComponent<Renderer>().sharedMaterial = material;
    }

    private static Transform Point(Transform parent, string name, Vector3 position)
    {
        var point = new GameObject(name).transform;
        point.SetParent(parent, false);
        point.localPosition = position;
        return point;
    }

    private static void EnsureTag()
    {
        var settings = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        var tags = settings.FindProperty("tags");
        for (int i = 0; i < tags.arraySize; i++)
            if (tags.GetArrayElementAtIndex(i).stringValue == "LootItem") return;
        tags.InsertArrayElementAtIndex(tags.arraySize);
        tags.GetArrayElementAtIndex(tags.arraySize - 1).stringValue = "LootItem";
        settings.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void Set(Object target, string field, Object value)
    {
        var serialized = new SerializedObject(target);
        serialized.FindProperty(field).objectReferenceValue = value;
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetInt(Object target, string field, int value)
    {
        var serialized = new SerializedObject(target);
        serialized.FindProperty(field).intValue = value;
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetBool(Object target, string field, bool value)
    {
        var serialized = new SerializedObject(target);
        serialized.FindProperty(field).boolValue = value;
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetArray(Object target, string field, params Object[] values)
    {
        var serialized = new SerializedObject(target);
        var array = serialized.FindProperty(field);
        array.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++) array.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }
}
