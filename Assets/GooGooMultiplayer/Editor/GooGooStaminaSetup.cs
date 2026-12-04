using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static partial class GooGooMultiplayerScene
{
    [MenuItem("GooGoo/Set up stamina items")]
    public static void SetUpStaminaItems()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().path != ScenePath)
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(ScenePath);
        }

        var manager = Object.FindAnyObjectByType<NetworkManager>();
        var dumpster = Object.FindAnyObjectByType<NetworkDumpster>();
        if (!manager || !dumpster) throw new System.InvalidOperationException("Missing GooGoo demo session or dumpster.");
        var list = manager.NetworkConfig.Prefabs.NetworkPrefabsLists.Find(item => item);
        if (!list) throw new System.InvalidOperationException("Missing GooGoo network prefab list.");

        var food = MakeStaminaProp("Apple snack", new Color(.86f, .19f, .12f), new Vector3(.30f, .27f, .30f), 20f);
        var bowl = MakeStaminaProp("Ceramic dish", new Color(.28f, .68f, .82f), new Vector3(.48f, .16f, .48f), 0f);
        if (!list.Contains(food))
        {
            list.Add(new NetworkPrefab { Prefab = food });
            EditorUtility.SetDirty(list);
        }
        Set(dumpster, "foodPrefab", food.GetComponent<NetworkLootItem>());

        var group = GameObject.Find("Stamina and throwable pickups");
        if (!group)
        {
            group = new GameObject("Stamina and throwable pickups");
            PlaceStaminaProp(food, group.transform, "Snack in west garden", new Vector3(-10.2f, .73f, 3.5f));
            PlaceStaminaProp(food, group.transform, "Snack in north garden", new Vector3(4.5f, .65f, 12f));
            PlaceStaminaProp(food, group.transform, "Snack in loading room", new Vector3(10.35f, .2f, -13.35f));
            PlaceStaminaProp(bowl, group.transform, "Dish in loading room", new Vector3(11.15f, .2f, -13.15f));
            PlaceStaminaProp(bowl, group.transform, "Dish by the bench", new Vector3(7.8f, .64f, -9.1f));
        }
        EditorSceneManager.MarkSceneDirty(dumpster.gameObject.scene);
        EditorSceneManager.SaveScene(dumpster.gameObject.scene);
        AssetDatabase.SaveAssets();
        Debug.Log("GOOGOO STAMINA SETUP PASS");
    }

    private static GameObject MakeStaminaProp(string name, Color color, Vector3 size, float foodBonus)
    {
        string path = Folder + "/" + name + ".prefab";
        var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (existing) return existing;

        var root = new GameObject(name);
        try
        {
            root.layer = 6;
            root.tag = "LootItem";
            var loot = root.AddComponent<NetworkLootItem>();
            root.AddComponent<BoxCollider>().size = size;
            root.GetComponent<Rigidbody>().collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            SetFloat(loot, "foodStaminaBonus", foodBonus);
            Block(root.transform, "Pickup visual", Vector3.zero, size, false, color, PrimitiveType.Sphere);
            if (foodBonus > 0f)
                Block(root.transform, "Stem", Vector3.up * .14f, new Vector3(.045f, .075f, .045f),
                    false, new Color(.29f, .43f, .16f));
            return PrefabUtility.SaveAsPrefabAsset(root, path);
        }
        finally { Object.DestroyImmediate(root); }
    }

    private static void PlaceStaminaProp(GameObject prefab, Transform group, string name, Vector3 position)
    {
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, group);
        instance.name = name;
        instance.transform.position = position;
    }
}
