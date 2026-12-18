using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Builds every asset bundle named in the project, the way the game can load it.</summary>
public static class CrabBundleBuilder
{
    private const string Title = "Build bundles";
    private const string OutputFolder = "AssetBundles";


    [MenuItem("Tools/Crab Game/Build bundles")]
    public static void Build()
    {
        string[] bundles = AssetDatabase.GetAllAssetBundleNames();
        if (bundles.Length == 0)
        {
            EditorUtility.DisplayDialog(Title, "No asset is in a bundle yet.\n\nSelect a prefab, scene or other asset, then pick or type a bundle name under AssetBundle at the bottom of the Inspector. A bundle can hold either scenes or other assets, not both.", "OK");
            return;
        }

        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;

        AssetDatabase.SaveAssets();
        Directory.CreateDirectory(OutputFolder);
        if (BuildPipeline.BuildAssetBundles(OutputFolder, BuildAssetBundleOptions.ChunkBasedCompression, BuildTarget.StandaloneWindows64) == null)
            throw new InvalidOperationException("Unity couldn't build the bundles. The errors above say why.");

        Debug.Log($"Built {string.Join(", ", bundles)} in {Path.GetFullPath(OutputFolder)}");
        EditorUtility.RevealInFinder(Path.Combine(OutputFolder, bundles[0]));
    }
}