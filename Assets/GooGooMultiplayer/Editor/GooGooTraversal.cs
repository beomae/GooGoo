using Unity.AI.Navigation;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

public static partial class GooGooMultiplayerScene
{
    private const int LatchLayer = 11;
    private static readonly Color RouteAmber = new(0.84f, 0.45f, 0.12f);
    private static readonly Color RouteTeal = new(0.20f, 0.52f, 0.57f);
    private static readonly Color WarehouseWall = new(0.48f, 0.39f, 0.32f);

    private static void AddTraversalRoutes()
    {
        var environment = GameObject.Find("Environment");
        var district = GameObject.Find("GooGoo 45m district").transform;
        var routes = Point(district, "Pigeon traversal routes", Vector3.zero);
        var manager = Object.FindAnyObjectByType<NetworkManager>();
        ReworkBakehouseRoute(district);
        AddRoofGlide(routes);
        AddWindowShortcut(routes);
        AddNetShortcut(routes);
        ConfigureLatchMask(manager.NetworkConfig.PlayerPrefab);

        var surface = environment.GetComponent<NavMeshSurface>();
        surface.BuildNavMesh();
        if (!surface.navMeshData) throw new System.InvalidOperationException("Traversal NavMesh could not be baked.");
        AssetDatabase.CreateAsset(surface.navMeshData,
            AssetDatabase.GenerateUniqueAssetPath(Folder + "/TraversalNavMesh.asset"));
        EditorUtility.SetDirty(surface);
        EditorSceneManager.MarkSceneDirty(environment.scene);
        EditorSceneManager.SaveScene(environment.scene);
        AssetDatabase.SaveAssets();
    }

    private static void ReworkBakehouseRoute(Transform district)
    {
        var perches = district.Find("Pigeon-only perches");
        AdjustStep(perches, "Bakery crate step", new(-9.9f, .54f, -12f), new(1.6f, .18f, 1.5f));
        AdjustStep(perches, "Bakery sign ledge", new(-9.85f, 1.39f, -10.55f), new(1.35f, .18f, 1.5f));
        AdjustStep(perches, "Bakery roof eave", new(-10.25f, 2.24f, -9.15f), new(1.55f, .18f, 1.6f));
        Perch(perches, "Bakery roof landing stripe", new(-10.85f, 2.98f, -9.15f),
            new(0.7f, 0.04f, 1.15f), RouteAmber);
    }

    private static void AdjustStep(Transform parent, string name, Vector3 position, Vector3 scale)
    {
        Transform step = parent.Find(name);
        if (!step) throw new System.InvalidOperationException("Missing traversal step: " + name);
        step.localPosition = position;
        step.localScale = scale;
        string path = Folder + "/District " + ColorUtility.ToHtmlStringRGB(RouteAmber) + ".mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!material)
        {
            material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = RouteAmber };
            AssetDatabase.CreateAsset(material, path);
        }
        step.GetComponent<MeshRenderer>().sharedMaterial = material;
    }

    private static void AddRoofGlide(Transform routes)
    {
        var route = Point(routes, "Truck glide to loading balcony", Vector3.zero);
        Perch(route, "Truck takeoff stripe", new(4.3f, 2.105f, -13.35f), new(.65f, .04f, 1.65f), RouteAmber);
        Perch(route, "Loading balcony", new(7.42f, 1.21f, -13.35f), new(1.7f, .18f, 2.35f), RouteTeal);
        Perch(route, "Balcony north rail", new(7.45f, 1.82f, -12.23f), new(1.7f, 1.02f, .1f), RouteTeal);
        Perch(route, "Balcony south rail", new(7.45f, 1.82f, -14.47f), new(1.7f, 1.02f, .1f), RouteTeal);
    }

    private static void AddWindowShortcut(Transform routes)
    {
        var room = Point(routes, "Loading room and inside latch", Vector3.zero);
        const float west = 8.3f, east = 15.55f, south = -16.2f, north = -11.2f;
        const float windowZ = -13.35f;
        const float windowWidth = .92f;
        const float sill = 1.30f, header = 2.80f, roof = 3.45f;
        Building(room, "Loading room east wall", new(east, 0, (south + north) / 2), new(.22f, roof, north - south), WarehouseWall);
        Building(room, "Loading room north wall", new((west + east) / 2, 0, north), new(east - west, roof, .22f), WarehouseWall);
        Building(room, "Window sill wall", new(west, 0, windowZ), new(.22f, sill, windowWidth), WarehouseWall);
        Building(room, "Window header", new(west, header, windowZ), new(.22f, roof - header, windowWidth), WarehouseWall);
        float westLeft = windowZ - windowWidth / 2;
        float westRight = windowZ + windowWidth / 2;
        Building(room, "Window south jamb wall", new(west, 0, (south + westLeft) / 2), new(.22f, roof, westLeft - south), WarehouseWall);
        Building(room, "Window north jamb wall", new(west, 0, (westRight + north) / 2), new(.22f, roof, north - westRight), WarehouseWall);
        Perch(room, "Sill landing shelf", new(8.95f, 1.21f, windowZ), new(1.32f, .18f, 1.14f), RouteTeal);
        Perch(room, "Loading room roof", new((west + east) / 2, roof, (south + north) / 2),
            new(east - west + .2f, .18f, north - south + .2f), WarehouseWall);
        AddGap(room, "Window narrow slot", new(west, (sill + header) / 2, windowZ),
            Quaternion.Euler(0, 90, 0), new(windowWidth, header - sill, .35f));

        const float hingeX = 11.1f, doorWidth = 2.45f;
        float doorEnd = hingeX + doorWidth;
        Building(room, "Door west jamb wall", new((west + hingeX) / 2, 0, south),
            new(hingeX - west, roof, .22f), WarehouseWall);
        Building(room, "Door east jamb wall", new((doorEnd + east) / 2, 0, south),
            new(east - doorEnd, roof, .22f), WarehouseWall);
        Building(room, "Door lintel", new((hingeX + doorEnd) / 2, 2.55f, south),
            new(doorWidth, roof - 2.55f, .22f), WarehouseWall);

        var latch = Point(room, "Inside window latch", new(hingeX, 0, south)).gameObject.AddComponent<NetworkWindowLatch>();
        var hinge = Point(latch.transform, "Ground door hinge", Vector3.zero);
        var panel = DistrictBlock(hinge, "Ground access door", new(doorWidth / 2, 1.25f, 0),
            new(doorWidth, 2.5f, .15f), RouteTeal);
        panel.layer = PigeonOnlyLayer;
        var obstacle = hinge.gameObject.AddComponent<NavMeshObstacle>();
        obstacle.center = new Vector3(doorWidth / 2, 1.25f, 0);
        obstacle.size = new Vector3(doorWidth, 2.5f, .22f);
        obstacle.carving = true;
        Transform handle = Point(hinge, "Inside latch handle", new(doorWidth - .33f, .82f, .30f));
        handle.gameObject.layer = LatchLayer;
        var interaction = handle.gameObject.AddComponent<SphereCollider>();
        interaction.radius = .28f;
        interaction.isTrigger = true;
        var knob = DistrictBlock(handle, "Latch marker", new Vector3(0, 0, -.16f), new(.19f, .14f, .14f), RouteAmber);
        Object.DestroyImmediate(knob.GetComponent<Collider>());
        Set(latch, "handle", handle);
        Set(latch, "door", hinge);
        Set(latch, "doorCollider", panel.GetComponent<Collider>());
        Set(latch, "doorObstacle", obstacle);

        var existingCrate = GameObject.Find("Heavy crate");
        var crate = Object.Instantiate(existingCrate, room);
        crate.name = "Loading room heavy crate";
        crate.transform.position = new(13.9f, .53f, -13.6f);
    }

    private static void AddNetShortcut(Transform routes)
    {
        var net = Point(routes, "Torn bird net and wide exit", new(-15, 0, -17));
        const float aperture = .86f, openingHeight = 1.44f, netWidth = 6.48f;
        float wingWidth = (netWidth - aperture) / 2;
        float wingCenter = (wingWidth + aperture) / 2;
        NetPanel(net, "Left mesh wing", new(-wingCenter, 1.22f, 0), new(wingWidth, 2.44f, .15f));
        NetPanel(net, "Right mesh wing", new(wingCenter, 1.22f, 0), new(wingWidth, 2.44f, .15f));
        NetPanel(net, "Mesh above torn opening", new(0, (2.44f + openingHeight) / 2, 0),
            new(aperture, 2.44f - openingHeight, .15f));
        Building(net, "Net enclosure left wall", new(-3.22f, 0, -1.6f), new(.2f, 2.44f, 3.2f), WarehouseWall);
        Building(net, "Net enclosure back wall", new(0, 0, -3.2f), new(6.5f, 2.44f, .2f), WarehouseWall);
        AddGap(net, "Torn mesh narrow slot", new(0, openingHeight / 2, 0),
            Quaternion.identity, new(aperture, openingHeight, .35f));
        var noWalk = Point(net, "Net opening off NavMesh", Vector3.zero).gameObject.AddComponent<NavMeshModifierVolume>();
        noWalk.center = Vector3.up * .35f;
        noWalk.size = new Vector3(.95f, .8f, .65f);
        noWalk.area = 1;
        var cargo = GameObject.Find("Lunch box");
        if (cargo)
        {
            var parcel = Object.Instantiate(cargo, net);
            parcel.name = "Net courtyard parcel";
            parcel.transform.position = net.position + new Vector3(-1.8f, .45f, -1.55f);
        }
    }

    private static void NetPanel(Transform parent, string name, Vector3 center, Vector3 size)
    {
        var root = Point(parent, name, center);
        var blocker = root.gameObject.AddComponent<BoxCollider>();
        blocker.size = size;
        MarkNotWalkable(root.gameObject);
        var color = new Color(.34f, .46f, .38f);
        int columns = Mathf.CeilToInt(size.x / .31f);
        int rows = Mathf.CeilToInt(size.y / .31f);
        for (int x = 0; x <= columns; x++)
        {
            float position = Mathf.Lerp(-size.x / 2, size.x / 2, x / (float)columns);
            var slat = DistrictBlock(root, "Vertical net strand", new(position, 0, 0), new(.025f, size.y, .03f), color);
            Object.DestroyImmediate(slat.GetComponent<Collider>());
        }
        for (int y = 0; y <= rows; y++)
        {
            float height = Mathf.Lerp(-size.y / 2, size.y / 2, y / (float)rows);
            var slat = DistrictBlock(root, "Horizontal net strand", new(0, height, 0), new(size.x, .025f, .03f), color);
            Object.DestroyImmediate(slat.GetComponent<Collider>());
        }
    }

    private static void AddGap(Transform parent, string name, Vector3 position, Quaternion rotation, Vector3 size)
    {
        var gap = Point(parent, name, position).gameObject.AddComponent<PigeonOnlyGap>();
        gap.transform.localRotation = rotation;
        var volume = gap.GetComponent<BoxCollider>();
        volume.isTrigger = true;
        volume.size = size;
    }

    private static void ConfigureLatchMask(GameObject prefab)
    {
        string path = AssetDatabase.GetAssetPath(prefab);
        var player = PrefabUtility.LoadPrefabContents(path);
        try
        {
            SetInt(player.GetComponent<PigeonHandGrabber>(), "latchMask", 1 << LatchLayer);
            PrefabUtility.SaveAsPrefabAsset(player, path);
        }
        finally { PrefabUtility.UnloadPrefabContents(player); }
    }
}
