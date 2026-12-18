using CrabProjectGenerator.Sources;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace CrabProjectGenerator.Conversion;

/// <summary>The scripts and shaders of the Unity packages the game was built with, which take the place of their ripped copies.</summary>
public sealed partial class PackageAssets
{
    public static readonly UnityPackage[] Packages =
    [
        new("com.unity.ugui", "1.0.0", "UnityEngine.UI"),
        new("com.unity.textmeshpro", "3.0.6", "Unity.TextMeshPro"),
        new("com.unity.postprocessing", "3.1.1", "Unity.Postprocessing.Runtime"),
        new("com.unity.probuilder", "4.5.2", "Unity.ProBuilder")
    ];

    private const string ScriptExtension = ".cs";
    private const string ShaderExtension = ".shader";
    private const string ComputeShaderExtension = ".compute";
    private const string EssentialsPath = "Package Resources/TMP Essential Resources.unitypackage";
    private const string EssentialsShaderFolder = "/Shaders/";
    private static readonly string[] SkippedFolders = ["Editor", "Tests"];

    [GeneratedRegex(@"^\s*namespace\s+(?<name>[\w.]+)", RegexOptions.Multiline)]
    private static partial Regex NamespacePattern { get; }

    [GeneratedRegex(@"Shader\s+""(?<name>[^""]+)""")]
    private static partial Regex ShaderNamePattern { get; }


    private readonly Dictionary<(long FileId, string Guid), string> _scriptGuids = [];
    private readonly Dictionary<string, string> _shaderGuids = [];
    private readonly Dictionary<string, string> _computeShaderGuids = [];
    private readonly Dictionary<string, byte[]> _textMeshProShaders = [];


    public PackageAssets(UnityInstall unity)
    {
        foreach (UnityPackage package in Packages)
        {
            IReadOnlyDictionary<string, byte[]> files = unity.ReadPackage(package.Name, package.Version);
            AddAssets(files, package.AssemblyName);
            if (files.TryGetValue(EssentialsPath, out byte[] essentials))
                AddTextMeshProShaders(essentials);
        }
    }


    /// <summary>The files TextMesh Pro's "Import TMP Essentials" would add to the project's Assets folder, by their path in the project.</summary>
    public IReadOnlyDictionary<string, byte[]> TextMeshProShaders => _textMeshProShaders;


    public bool TryGetScript(AssetReference ripped, out AssetReference script)
    {
        bool found = _scriptGuids.TryGetValue((ripped.FileId, ripped.Guid), out string guid);
        script = found ? AssetReference.ToScript(guid) : default;
        return found;
    }

    public string ShaderGuidOf(string name)
        => _shaderGuids.GetValueOrDefault(name);

    public string ComputeShaderGuidOf(string name)
        => _computeShaderGuids.GetValueOrDefault(name);


    private void AddAssets(IReadOnlyDictionary<string, byte[]> files, string assemblyName)
    {
        string assemblyGuid = UnityIds.DllGuidOf(assemblyName);
        foreach (var (path, content) in files)
        {
            if (!files.TryGetValue(MetaFile.PathFor(path), out byte[] meta))
                continue;

            string name = Path.GetFileNameWithoutExtension(path);
            string guid = MetaFile.GuidIn(TextOf(meta));
            string extension = Path.GetExtension(path);
            if (extension == ShaderExtension)
                _shaderGuids[ShaderNameIn(content)] = guid;
            else if (extension == ComputeShaderExtension)
                _computeShaderGuids[name] = guid;
            else if (extension == ScriptExtension && !path.Split('/').Intersect(SkippedFolders).Any())
                _scriptGuids[(UnityIds.DllScriptFileIdOf(NamespacePattern.Match(TextOf(content)).Groups["name"].Value, name), assemblyGuid)] = guid;
        }
    }

    /// <summary>A .unitypackage holds a folder per asset, named after its GUID, with the asset, its meta and its path as separate files.</summary>
    private void AddTextMeshProShaders(byte[] essentials)
    {
        Dictionary<string, byte[]> files = UnityInstall.ReadArchive(new MemoryStream(essentials));
        foreach (var (pathFile, pathContent) in files.Where(file => file.Key.EndsWith("/pathname", StringComparison.Ordinal)))
        {
            string path = TextOf(pathContent).Split('\n')[0].Trim();
            if (!path.Contains(EssentialsShaderFolder))
                continue;

            string folder = Path.GetDirectoryName(pathFile).Replace('\\', '/');
            byte[] asset = files[folder + "/asset"];
            byte[] meta = files[folder + "/asset.meta"];
            _textMeshProShaders.Add(path, asset);
            _textMeshProShaders.Add(MetaFile.PathFor(path), meta);
            if (Path.GetExtension(path) == ShaderExtension)
                _shaderGuids[ShaderNameIn(asset)] = MetaFile.GuidIn(TextOf(meta));
        }
    }

    private static string ShaderNameIn(byte[] content)
        => ShaderNamePattern.Match(TextOf(content)).Groups["name"].Value;

    private static string TextOf(byte[] content)
        => Encoding.UTF8.GetString(content);
}



public sealed record UnityPackage(string Name, string Version, string AssemblyName);