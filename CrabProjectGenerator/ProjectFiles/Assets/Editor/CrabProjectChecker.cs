using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Looks through every scene, prefab and asset for scripts that are missing and references to things that aren't in the project.</summary>
public static class CrabProjectChecker
{
    private const string Title = "Checking the project";
    private const string SearchedFolder = "Assets";


    [MenuItem("Tools/Crab Game/Check project")]
    public static void Check()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;

        SceneSetup[] openScenes = EditorSceneManager.GetSceneManagerSetup();
        SortedSet<string> problems = new SortedSet<string>();
        try
        {
            string[] scenes = PathsOf("t:Scene");
            string[] others = AssetDatabase.GetAllAssetPaths().Where(path => path.StartsWith(SearchedFolder + "/") && !AssetDatabase.IsValidFolder(path)).Except(scenes).ToArray();
            for (int index = 0; index < others.Length; index++)
            {
                EditorUtility.DisplayProgressBar(Title, others[index], (float)index / others.Length);
                CheckAsset(others[index], problems);
            }

            for (int index = 0; index < scenes.Length; index++)
            {
                EditorUtility.DisplayProgressBar(Title, scenes[index], (float)index / scenes.Length);
                Scene scene = EditorSceneManager.OpenScene(scenes[index]);
                foreach (GameObject root in scene.GetRootGameObjects())
                    CheckGameObject(root, scenes[index], problems);
            }
        }
        finally
        {
            EditorUtility.ClearProgressBar();
            if (openScenes.Length > 0)
                EditorSceneManager.RestoreSceneManagerSetup(openScenes);
        }

        foreach (string problem in problems)
            Debug.LogError(problem);

        Debug.Log($"Project check finished with {problems.Count} problems");
    }


    private static string[] PathsOf(string filter)
        => AssetDatabase.FindAssets(filter, new[] { SearchedFolder }).Select(AssetDatabase.GUIDToAssetPath).ToArray();

    private static void CheckAsset(string path, SortedSet<string> problems)
    {
        Object main = AssetDatabase.LoadMainAssetAtPath(path);
        if (main == null)
        {
            problems.Add($"{path}: can't be loaded");
            return;
        }

        if (main is GameObject prefab)
        {
            CheckGameObject(prefab, path, problems);
            return;
        }

        if (main is Shader shader && ShaderUtil.ShaderHasError(shader))
            problems.Add($"{path}: the shader has errors");

        foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(path).Where(asset => asset is Material || asset is ScriptableObject))
            CheckReferences(asset, $"{path}: {asset.name}", problems);
    }

    private static void CheckGameObject(GameObject root, string path, SortedSet<string> problems)
    {
        foreach (Transform transform in root.GetComponentsInChildren<Transform>(true))
            foreach (Component component in transform.GetComponents<Component>())
            {
                if (component == null)
                    problems.Add($"{path}: {PathTo(transform)} has a missing script");
                else
                    CheckReferences(component, $"{path}: {PathTo(transform)}, {component.GetType().Name}", problems);
            }
    }

    private static void CheckReferences(Object asset, string description, SortedSet<string> problems)
    {
        SerializedProperty property = new SerializedObject(asset).GetIterator();
        while (property.Next(true))
            if (property.propertyType == SerializedPropertyType.ObjectReference && property.objectReferenceValue == null && property.objectReferenceInstanceIDValue != 0)
                problems.Add($"{description}: {property.propertyPath} refers to something that isn't in the project");
    }

    private static string PathTo(Transform transform)
        => transform.parent == null ? transform.name : $"{PathTo(transform.parent)}/{transform.name}";
}