using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class GooGooPigeonLook
{
    private const string Demo = "Assets/GooGooMultiplayer/Demo";
    private const string Look = Demo + "/PigeonLook";

    private static readonly string[] PlaceholderParts =
    {
        "Pigeon body", "Pigeon head", "Beak", "Right wing hand", "Left wing hand"
    };

    private static readonly Color Slate = new(0.33f, 0.38f, 0.55f);
    private static readonly Color Pearl = new(0.78f, 0.82f, 0.88f);
    private static readonly Color Ink = new(0.10f, 0.13f, 0.19f);
    private static readonly Color Orange = new(0.95f, 0.47f, 0.23f);

    [MenuItem("GooGoo/Apply cartoon pigeon look")]
    public static void Apply()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new System.InvalidOperationException("Apply the pigeon model in Edit Mode.");

        if (!AssetDatabase.IsValidFolder(Look)) AssetDatabase.CreateFolder(Demo, "PigeonLook");
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(Look + "/CartoonPigeonVisual.prefab");
        if (!model) model = BuildModel();
        RefreshMaterialShaders();
        ApplyVertexPalette();
        ApplyToPlayer(model);
        ApplyToDecoy(model);
        ConfigureWingPose();
        ConfigureFootsteps();
        AssetDatabase.SaveAssets();
        Debug.Log("GOOGOO CARTOON PIGEON APPLIED");
    }

    public static void ConfigureFootsteps()
    {
        string path = Demo + "/Pigeon.prefab";
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (!prefab || prefab.GetComponent<PigeonFootsteps>()) return;
        var player = PrefabUtility.LoadPrefabContents(path);
        try
        {
            var model = player.transform.Find("Mobile visual/CartoonPigeonVisual");
            if (!model || !model.Find("Left foot") || !model.Find("Right foot"))
                throw new System.InvalidOperationException("Apply the cartoon pigeon look before configuring the feet.");
            var step = new SerializedObject(player.AddComponent<PigeonFootsteps>());
            step.FindProperty("model").objectReferenceValue = model;
            step.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(player, path);
        }
        finally { PrefabUtility.UnloadPrefabContents(player); }
        AssetDatabase.SaveAssets();
    }

    [MenuItem("GooGoo/Configure pigeon wing pose")]
    public static void ConfigureWingPose()
    {
        string path = Demo + "/Pigeon.prefab";
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (!prefab || prefab.GetComponent<PigeonWingPose>()) return;
        var player = PrefabUtility.LoadPrefabContents(path);
        try
        {
            var model = player.transform.Find("Mobile visual/CartoonPigeonVisual");
            if (!model || !model.Find("Left wing") || !model.Find("Right wing"))
                throw new System.InvalidOperationException("Apply the cartoon pigeon look before configuring the wings.");
            var pose = new SerializedObject(player.AddComponent<PigeonWingPose>());
            pose.FindProperty("leftWing").objectReferenceValue = model.Find("Left wing");
            pose.FindProperty("rightWing").objectReferenceValue = model.Find("Right wing");
            pose.ApplyModifiedPropertiesWithoutUndo();
            var hand = new SerializedObject(player.GetComponent<PigeonHandGrabber>());
            hand.FindProperty("overheadCarryAnchor").objectReferenceValue =
                Point(player.transform, "OverheadCarryAnchor", new(0, 1.14f, .04f));
            hand.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(player, path);
        }
        finally { PrefabUtility.UnloadPrefabContents(player); }
        AssetDatabase.SaveAssets();
    }

    [MenuItem("GooGoo/Rig pigeon jaw")]
    public static void RigJaw()
    {
        string path = Look + "/CartoonPigeonVisual.prefab";
        var model = PrefabUtility.LoadPrefabContents(path);
        try
        {
            var head = model.transform.Find("HeadPivot");
            if (!head) throw new System.InvalidOperationException("Missing pigeon head bone.");
            if (!head.Find("JawPivot"))
            {
                var lowerBeak = head.Find("Lower beak");
                if (!lowerBeak) throw new System.InvalidOperationException("Missing pigeon lower beak.");
                var pivot = Point(head, "JawPivot", new(0, -.055f, .183f));
                lowerBeak.SetParent(pivot, true);
                PrefabUtility.SaveAsPrefabAsset(model, path);
            }
        }
        finally { PrefabUtility.UnloadPrefabContents(model); }
        AssetDatabase.SaveAssets();
        Debug.Log("GOOGOO JAW RIG PASS");
    }

    private static GameObject BuildModel()
    {
        var root = new GameObject("CartoonPigeonVisual");
        try
        {
            var torso = Point(root.transform, "Torso", new(0, .39f, 0));
            var head = Point(root.transform, "HeadPivot", new(0, .80f, .09f));
            var skin = new GameObject("Continuous body").AddComponent<SkinnedMeshRenderer>();
            skin.transform.SetParent(root.transform, false);
            skin.sharedMesh = BuildBodyMesh(skin.transform, torso, head);
            skin.bones = new[] { torso, head };
            skin.rootBone = root.transform;
            skin.localBounds = new Bounds(new(0, .53f, 0), new(1.15f, 1.22f, 1.28f));
            var coat = Material("Body plumage", Color.white);
            coat.SetTexture("_BaseMap", MakeCoat());
            skin.sharedMaterial = coat;

            for (int side = -1; side <= 1; side += 2)
            {
                string label = side < 0 ? "Left" : "Right";
                Ellipsoid(head, label + " eyelid rim", new(side * .137f, .072f, .136f),
                    new(.248f, .266f, .193f), new Color(.30f, .34f, .51f), Quaternion.Euler(0, side * 23, 0));
                Ellipsoid(head, label + " eye", new(side * .145f, .084f, .162f),
                    new(.223f, .239f, .177f), new Color(.98f, .95f, .88f), Quaternion.Euler(0, side * 24, 0));
                Ellipsoid(head, label + " pupil", new(side * .184f, .071f, .231f),
                    new(.083f, .086f, .055f), Ink, Quaternion.Euler(0, side * 24, 0));
                Ellipsoid(head, label + " pupil highlight", new(side * .174f, .088f, .252f),
                    new(.025f, .025f, .019f), Color.white, Quaternion.identity);
            }
            Ellipsoid(head, "Cere above beak", new(0, .012f, .227f), new(.107f, .072f, .085f),
                new Color(.84f, .81f, .79f), Quaternion.identity);
            Ellipsoid(head, "Upper beak", new(0, -.023f, .252f), new(.144f, .08f, .163f),
                new Color(.29f, .31f, .39f), Quaternion.Euler(10, 0, 0));
            var jaw = Point(head, "JawPivot", new(0, -.055f, .183f));
            Ellipsoid(jaw, "Lower beak", new(0, -.009f, .05f), new(.119f, .054f, .115f),
                new Color(.45f, .45f, .51f), Quaternion.identity);

            for (int i = -1; i <= 1; i++)
                Ellipsoid(root.transform, "Tail feather " + (i + 2), new(i * .077f, .42f, -.324f),
                    new(.135f, .065f, .32f - Mathf.Abs(i) * .045f), i == 0 ? Slate : Ink,
                    Quaternion.Euler(23, i * 15, 0));

            for (int side = -1; side <= 1; side += 2)
            {
                string label = side < 0 ? "Left" : "Right";
                var wing = Point(root.transform, label + " wing", new(side * .257f, .43f, -.036f));
                wing.localRotation = Quaternion.Euler(-14, side * 15, side * -13);
                Ellipsoid(wing, "Folded wing", Vector3.zero, new(.162f, .33f, .46f), Slate, Quaternion.identity);
                Ellipsoid(wing, "Wing coverts", new(side * .063f, .026f, .006f), new(.094f, .251f, .387f),
                    Pearl, Quaternion.identity);
                for (int i = 0; i < 2; i++)
                    Ellipsoid(wing, "Dark feather bar " + (i + 1),
                        new(side * .099f, -.015f, -.032f - i * .108f),
                        new(.038f, .189f - i * .018f, .073f), Ink, Quaternion.Euler(-13, 0, 0));
                Ellipsoid(wing, "Wing hand", new(side * .018f, -.047f, .157f),
                    new(.133f, .122f, .151f), new Color(.58f, .62f, .75f), Quaternion.identity);
                for (int i = 0; i < 3; i++)
                    Ellipsoid(wing, "Rounded finger " + (i + 1), new(side * (i - 1) * .036f, -.061f, .218f),
                        new(.045f, .059f, .091f - Mathf.Abs(i - 1) * .015f), Slate,
                        Quaternion.Euler(-8, (i - 1) * 12, 0));

                float footX = side * .114f;
                Ellipsoid(root.transform, label + " leg", new(footX, .123f, .019f),
                    new(.067f, .16f, .071f), Orange, Quaternion.Euler(-8, 0, 0));
                Ellipsoid(root.transform, label + " foot", new(footX, .044f, .098f),
                    new(.126f, .079f, .148f), Orange, Quaternion.identity);
                for (int toe = -1; toe <= 1; toe++)
                    Ellipsoid(root.transform, label + " toe " + (toe + 2), new(footX + toe * .044f, .032f, .151f),
                        new(.045f, .05f, .115f - Mathf.Abs(toe) * .019f), Orange, Quaternion.Euler(0, toe * 17, 0));
            }
            return PrefabUtility.SaveAsPrefabAsset(root, Look + "/CartoonPigeonVisual.prefab");
        }
        finally { Object.DestroyImmediate(root); }
    }

    private static Mesh BuildBodyMesh(Transform skin, Transform torso, Transform head)
    {
        var rings = new[]
        {
            new Vector4(.081f, .0f, .0f, -.025f), new Vector4(.108f, .144f, .184f, -.030f),
            new Vector4(.16f, .215f, .281f, -.035f), new Vector4(.25f, .273f, .341f, -.041f),
            new Vector4(.36f, .291f, .357f, -.041f), new Vector4(.47f, .274f, .329f, -.020f),
            new Vector4(.56f, .228f, .265f, .020f), new Vector4(.63f, .193f, .204f, .060f),
            new Vector4(.70f, .183f, .173f, .081f), new Vector4(.76f, .192f, .172f, .092f),
            new Vector4(.83f, .205f, .174f, .090f), new Vector4(.90f, .193f, .163f, .076f),
            new Vector4(.965f, .146f, .126f, .052f), new Vector4(1.008f, .078f, .066f, .041f),
            new Vector4(1.024f, .0f, .0f, .036f)
        };
        const int segments = 48;
        int width = segments + 1;
        var vertices = new Vector3[rings.Length * width];
        var uv = new Vector2[vertices.Length];
        var weights = new BoneWeight[vertices.Length];
        var indices = new List<int>();
        for (int row = 0; row < rings.Length; row++)
        {
            Vector4 ring = rings[row];
            float headWeight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.54f, .80f, ring.x));
            for (int col = 0; col <= segments; col++)
            {
                int index = row * width + col;
                float u = (float)col / segments;
                float angle = u * Mathf.PI * 2f;
                vertices[index] = new Vector3(Mathf.Sin(angle) * ring.y, ring.x, ring.w + Mathf.Cos(angle) * ring.z);
                uv[index] = new Vector2(u, Mathf.InverseLerp(rings[0].x, rings[^1].x, ring.x));
                weights[index] = headWeight <= .5f
                    ? new BoneWeight { boneIndex0 = 0, weight0 = 1f - headWeight, boneIndex1 = 1, weight1 = headWeight }
                    : new BoneWeight { boneIndex0 = 1, weight0 = headWeight, boneIndex1 = 0, weight1 = 1f - headWeight };
                if (col == segments || row == rings.Length - 1) continue;
                if (row > 0) indices.AddRange(new[] { index, index + 1, index + width });
                if (row < rings.Length - 2) indices.AddRange(new[] { index + 1, index + width + 1, index + width });
            }
        }

        var mesh = new Mesh { name = "Cartoon pigeon continuous skinned form" };
        mesh.vertices = vertices;
        var palette = new Color32[vertices.Length];
        for (int i = 0; i < palette.Length; i++) palette[i] = new Color32(255, 255, 255, 255);
        mesh.colors32 = palette;
        mesh.uv = uv;
        mesh.SetTriangles(indices, 0);
        mesh.bindposes = new[] { torso.worldToLocalMatrix * skin.localToWorldMatrix, head.worldToLocalMatrix * skin.localToWorldMatrix };
        mesh.boneWeights = weights;
        mesh.RecalculateNormals();
        var normals = mesh.normals;
        for (int row = 0; row < rings.Length; row++)
        {
            int start = row * width;
            if (row == 0 || row == rings.Length - 1)
            {
                for (int col = 0; col <= segments; col++) normals[start + col] = row == 0 ? Vector3.down : Vector3.up;
            }
            else
            {
                var seam = (normals[start] + normals[start + segments]).normalized;
                normals[start] = normals[start + segments] = seam;
            }
        }
        mesh.normals = normals;
        mesh.RecalculateBounds();
        AssetDatabase.CreateAsset(mesh, Look + "/CartoonPigeonBody.asset");
        return mesh;
    }

    private static Texture2D MakeCoat()
    {
        const int width = 128, height = 128;
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, true);
        texture.name = "Soft slate teal plumage";
        texture.wrapModeU = TextureWrapMode.Repeat;
        texture.wrapModeV = TextureWrapMode.Clamp;
        for (int y = 0; y < height; y++)
        {
            float v = y / (float)(height - 1);
            Color baseColor = Color.Lerp(new Color(.49f, .54f, .65f), Slate, Mathf.SmoothStep(0, 1, v));
            float teal = Mathf.Exp(-Mathf.Pow((v - .61f) / .105f, 2f));
            float lilac = Mathf.Exp(-Mathf.Pow((v - .74f) / .077f, 2f));
            for (int x = 0; x < width; x++)
            {
                float front = Mathf.Max(0, Mathf.Cos(x / (float)(width - 1) * Mathf.PI * 2));
                float breast = Mathf.Pow(front, 1.7f) * (1f - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.38f, .65f, v)));
                Color pixel = Color.Lerp(baseColor, Pearl, breast * .91f);
                pixel = Color.Lerp(pixel, new Color(.25f, .61f, .62f), teal * (.48f + .32f * front));
                pixel = Color.Lerp(pixel, new Color(.49f, .40f, .66f), lilac * .49f);
                texture.SetPixel(x, y, pixel);
            }
        }
        texture.Apply(true);
        AssetDatabase.CreateAsset(texture, Look + "/PigeonCoat.asset");
        return texture;
    }

    private static void ApplyToPlayer(GameObject model)
    {
        string path = Demo + "/Pigeon.prefab";
        var player = PrefabUtility.LoadPrefabContents(path);
        try
        {
            var visual = player.transform.Find("Mobile visual");
            var bob = player.GetComponent<PigeonHeadBob>();
            if (!visual || !bob) throw new System.InvalidOperationException("The existing Pigeon visual and head bob are required.");
            var prior = visual.Find(model.name);
            if (prior) return;

            var replacement = (GameObject)PrefabUtility.InstantiatePrefab(model, visual);
            var head = replacement.transform.Find("HeadPivot");
            foreach (string part in PlaceholderParts)
            {
                var old = visual.Find(part);
                if (old) Object.DestroyImmediate(old.gameObject);
            }
            var hats = new GameObject("Hats following head").AddComponent<PigeonHeadAdornment>();
            hats.transform.SetParent(visual, false);
            foreach (string name in new[] { "Dash cap", "Quiet cap" })
            {
                Transform hat = visual.Find(name);
                if (!hat) continue;
                hat.SetParent(hats.transform, true);
                hat.localPosition = new Vector3(0, 1.025f, .052f);
            }
            var follow = new SerializedObject(hats);
            follow.FindProperty("headPivot").objectReferenceValue = head;
            follow.ApplyModifiedPropertiesWithoutUndo();
            var serialized = new SerializedObject(bob);
            serialized.FindProperty("head").objectReferenceValue = head;
            serialized.FindProperty("beak").objectReferenceValue = null;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(player, path);
        }
        finally { PrefabUtility.UnloadPrefabContents(player); }
    }

    private static void ApplyToDecoy(GameObject model)
    {
        string path = Demo + "/DecoyPigeon.prefab";
        var decoy = PrefabUtility.LoadPrefabContents(path);
        try
        {
            if (decoy.transform.Find(model.name)) return;
            foreach (string name in PlaceholderParts)
            {
                var old = decoy.transform.Find(name);
                if (old) Object.DestroyImmediate(old.gameObject);
            }
            PrefabUtility.InstantiatePrefab(model, decoy.transform);
            PrefabUtility.SaveAsPrefabAsset(decoy, path);
        }
        finally { PrefabUtility.UnloadPrefabContents(decoy); }
    }

    private static Transform Point(Transform parent, string name, Vector3 position)
    {
        var point = new GameObject(name).transform;
        point.SetParent(parent, false);
        point.localPosition = position;
        return point;
    }

    private static void Ellipsoid(Transform parent, string name, Vector3 position, Vector3 size, Color color, Quaternion rotation)
    {
        var item = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        item.name = name;
        item.transform.SetParent(parent, false);
        item.transform.localPosition = position;
        item.transform.localRotation = rotation;
        item.transform.localScale = size;
        Object.DestroyImmediate(item.GetComponent<Collider>());
        item.GetComponent<MeshRenderer>().sharedMaterial = Material("Tone " + ColorUtility.ToHtmlStringRGB(color), color);
    }

    private static Material Material(string name, Color color)
    {
        string path = Look + "/" + name + ".mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material) return material;
        material = new Material(Shader.Find("GooGoo/Pigeon Plumage")) { color = color };
        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    private static void RefreshMaterialShaders()
    {
        var shader = Shader.Find("GooGoo/Pigeon Plumage");
        if (!shader) throw new System.InvalidOperationException("GooGoo/Pigeon Plumage shader is missing.");
        foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { Look }))
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
            if (material.shader == shader) continue;
            var tint = material.GetColor("_BaseColor");
            var texture = material.GetTexture("_BaseMap");
            material.shader = shader;
            material.SetColor("_BaseColor", tint);
            material.SetTexture("_BaseMap", texture);
            EditorUtility.SetDirty(material);
        }
    }

    private static void ApplyVertexPalette()
    {
        string path = Look + "/CartoonPigeonVisual.prefab";
        var bodyMaterial = AssetDatabase.LoadAssetAtPath<Material>(Look + "/Body plumage.mat");
        var model = PrefabUtility.LoadPrefabContents(path);
        try
        {
            var skin = model.GetComponentInChildren<SkinnedMeshRenderer>();
            var body = skin.sharedMesh;
            if (body.colors32.Length != body.vertexCount)
            {
                var coat = new Color32[body.vertexCount];
                for (int i = 0; i < coat.Length; i++) coat[i] = new Color32(255, 255, 255, 255);
                body.colors32 = coat;
                EditorUtility.SetDirty(body);
            }
            foreach (var renderer in model.GetComponentsInChildren<MeshRenderer>())
            {
                if (renderer.sharedMaterial == bodyMaterial) continue;
                var filter = renderer.GetComponent<MeshFilter>();
                Color tone = renderer.sharedMaterial.GetColor("_BaseColor");
                string meshPath = Look + "/ToneMesh " + ColorUtility.ToHtmlStringRGB(tone) + ".asset";
                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
                if (!mesh)
                {
                    mesh = Object.Instantiate(filter.sharedMesh);
                    var tint = new Color32[mesh.vertexCount];
                    Color32 solid = QualitySettings.activeColorSpace == ColorSpace.Linear ? tone.linear : tone;
                    solid.a = 0;
                    for (int i = 0; i < tint.Length; i++) tint[i] = solid;
                    mesh.colors32 = tint;
                    AssetDatabase.CreateAsset(mesh, meshPath);
                }
                filter.sharedMesh = mesh;
                renderer.sharedMaterial = bodyMaterial;
            }
            PrefabUtility.SaveAsPrefabAsset(model, path);
        }
        finally { PrefabUtility.UnloadPrefabContents(model); }
    }
}
