using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace GooGoo.Editor
{
    public static class PrototypeScene
    {
        public const string Path = "Assets/GooGooPrototype/Scenes/GooGoo_Prototype.unity";

        [MenuItem("GooGoo/Open Prototype Scene")]
        public static void Open()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(Path) != null)
            {
                EditorSceneManager.OpenScene(Path, OpenSceneMode.Single);
                return;
            }
            if (!AssetDatabase.IsValidFolder("Assets/GooGooPrototype/Scenes"))
                AssetDatabase.CreateFolder("Assets/GooGooPrototype", "Scenes");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.58f,.61f,.67f);
            new GameObject("GooGoo prototype").AddComponent<GooGooPrototype>();
            if (!EditorSceneManager.SaveScene(scene, Path))
                throw new System.InvalidOperationException($"Unable to save {Path}");
            AssetDatabase.SaveAssets();
            Debug.Log($"GooGoo prototype scene ready at {Path}");
        }
    }
}
