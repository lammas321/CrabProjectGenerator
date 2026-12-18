using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace CrabProjectGenerator.Conversion;

/// <summary>Copies an AssetRipper export into a new project, pointing its assets at the generated scripts and the real Unity packages.</summary>
/// <param name="knownScripts">Every generated script that ripped assets can refer to.</param>
public sealed partial class ProjectConverter(string exportFolder, string outputFolder, PackageAssets packages, IReadOnlySet<AssetReference> knownScripts, Report report)
{
    private const string AssetsFolderName = "Assets";
    private const string SettingsFolderName = "ProjectSettings";
    private const string ManifestPath = "Packages/manifest.json";
    private const string AssetExtension = ".asset";
    private const string MaterialExtension = ".mat";
    private const string BuiltInGuidPrefix = "0000000000000000";
    private const string NameProperty = "m_Name";
    private const string MeshProperty = "m_Mesh";
    private const string SplitMeshFolder = "Assets/Mesh";
    private const string FogStrippingProperty = "m_FogStripping";
    private const string CustomStripping = "1";
    private const string KeepVariant = "1";

    /// <summary>Marks the shaders CrabDevKit's BundleShaders swaps for the game's own when a bundle loads.</summary>
    private const string GameShaderPrefix = "Crab Game/";
    private const string MinimalMeta = "fileFormatVersion: 2\nguid: 00000000000000000000000000000000\n";

    /// <summary>What the stubs, the packages and <see cref="Stubs.DataOnlyAssembly"/> take the place of.</summary>
    private static readonly string[] ReplacedFolders = ["Assets/Scripts", "Assets/Plugins"];
    private static readonly string[] FogVariantProperties = ["m_FogKeepLinear", "m_FogKeepExp", "m_FogKeepExp2"];

    [GeneratedRegex("(?<=guid: )[0-9a-f]{32}", RegexOptions.IgnoreCase)]
    private static partial Regex GuidPattern { get; }

    private static readonly JsonSerializerOptions ManifestFormat = new() { WriteIndented = true };


    private readonly string _exportFolder = exportFolder;
    private readonly string _outputFolder = outputFolder;
    private readonly PackageAssets _packages = packages;
    private readonly IReadOnlySet<AssetReference> _knownScripts = knownScripts;
    private readonly Report _report = report;
    private readonly Dictionary<string, string> _newGuids = [];
    private readonly Dictionary<string, string> _exportPaths = [];
    private readonly Dictionary<string, int> _spriteCounts = [];
    private readonly Dictionary<string, AssetReference> _packageShaders = [];
    private readonly HashSet<string> _removedGuids = [];
    private readonly Dictionary<string, (string Path, MergedMesh Mesh)> _mergedMeshes = [];
    private readonly HashSet<string> _splitMeshPaths = new(StringComparer.OrdinalIgnoreCase);
    private readonly SortedSet<string> _unresolvedReferences = new(StringComparer.Ordinal);


    public void Convert()
    {
        List<string> keptAssets = [.. FilesIn(AssetsFolderName).Where(path => !ReplacedFolders.Any(folder => path.StartsWith(folder + "/", StringComparison.Ordinal)) && !IsMeta(path)).Where(ShouldKeep)];
        foreach (string path in keptAssets)
            CopyAsset(path);

        foreach (string path in FilesIn(SettingsFolderName))
            CopyContent(path);

        if (_unresolvedReferences.Count > 0)
            throw new InvalidOperationException("The exported project refers to assets it doesn't have:\n" + string.Join("\n", _unresolvedReferences));

        WriteManifest();
        foreach (var (path, content) in _packages.TextMeshProShaders)
            File.WriteAllBytes(OutputPathFor(path), content);
    }

    /// <summary>Folders get GUIDs of their own from Unity otherwise, which are different in every project.</summary>
    public static void WriteFolderMetas(string outputFolder)
    {
        string assetsFolder = Path.Combine(outputFolder, AssetsFolderName);
        foreach (string folder in Directory.EnumerateDirectories(assetsFolder, "*", SearchOption.AllDirectories))
            MetaFile.WriteForFolder(folder, StableGuidOf(Path.GetRelativePath(outputFolder, folder).Replace('\\', '/')));
    }



    private bool ShouldKeep(string path)
    {
        string metaPath = MetaFile.PathFor(ExportPathFor(path));
        string guid = File.Exists(metaPath) ? MetaFile.GuidIn(File.ReadAllText(metaPath)) : null;
        if (Path.GetExtension(path) is AssetExtension or MaterialExtension && YamlFile.Is(ExportPathFor(path)) && !ShouldKeep(path, guid))
            return false;

        if (guid == null)
            return true;

        _newGuids.Add(guid, StableGuidOf(path));
        _exportPaths.Add(guid, ExportPathFor(path));
        return true;
    }

    private bool ShouldKeep(string path, string guid)
    {
        YamlFile file = YamlFile.Read(ExportPathFor(path));
        YamlObject first = file.Objects[0];
        if (first.Class is UnityClass.Shader or UnityClass.ComputeShader)
            return ShouldKeepShader(path, guid, first);

        if (MergedMesh.Is(first))
        {
            _mergedMeshes.Add(guid, (path, new MergedMesh(first)));
            return false;
        }

        if (first.Class == UnityClass.Sprite)
        {
            string textureGuid = CroppedSprite.TextureGuidOf(first);
            _spriteCounts[textureGuid] = _spriteCounts.GetValueOrDefault(textureGuid) + 1;
            return true;
        }

        bool isUnusable = first.Class == UnityClass.Material && first.Property(YamlObject.ShaderProperty) == AssetReference.None;
        if (file.Objects.Any(content => content.Class == UnityClass.MonoBehaviour && !HasKnownScript(content)))
        {
            if (file.Objects.Count > 1)
                throw new InvalidOperationException($"{path} holds several objects, and not all of their scripts are in the game");

            isUnusable = true;
        }

        if (!isUnusable)
            return true;

        _removedGuids.Add(guid);
        _report.Add(Report.RemovedAssets, path);
        return false;
    }

    private bool ShouldKeepShader(string path, string guid, YamlObject shader)
    {
        string name = shader.Property(NameProperty);
        bool isCompute = shader.Class == UnityClass.ComputeShader;
        string packageGuid = isCompute ? _packages.ComputeShaderGuidOf(name) : _packages.ShaderGuidOf(name);
        if (packageGuid == null)
        {
            _report.Add(Report.CompiledShaders, $"{GameShaderPrefix}{name}: {path}");
            return true;
        }

        _packageShaders.Add(guid, isCompute ? AssetReference.ToComputeShader(packageGuid) : AssetReference.ToShader(packageGuid));
        return false;
    }



    private void CopyAsset(string path)
    {
        CopyContent(path);
        string exportedMeta = MetaFile.PathFor(ExportPathFor(path));
        string meta = File.Exists(exportedMeta) ? ImportSettings.Restore(File.ReadAllText(exportedMeta)) : MinimalMeta;
        File.WriteAllText(MetaFile.PathFor(OutputPathFor(path)), MetaFile.WithGuid(meta, StableGuidOf(path)));
    }

    private void CopyContent(string path)
    {
        string exportPath = ExportPathFor(path);
        if (!YamlFile.Is(exportPath))
        {
            File.Copy(exportPath, OutputPathFor(path));
            return;
        }

        YamlFile file = YamlFile.Read(exportPath);
        RemoveDeadComponents(file, path);
        foreach (YamlObject shader in file.Objects.Where(content => content.Class == UnityClass.Shader))
            MarkAsGameShader(shader);

        foreach (YamlObject settings in file.Objects.Where(content => content.Class == UnityClass.GraphicsSettings))
            KeepFogVariants(settings);

        foreach (YamlObject renderer in file.Objects.Where(content => content.Class == UnityClass.MeshRenderer))
            SplitMergedMesh(file, renderer, path);

        foreach (YamlObject sprite in file.Objects.Where(content => content.Class == UnityClass.Sprite))
            RestoreSprite(sprite, path);

        string text = AssetReference.Pattern.Replace(file.ToString(), match => NewReferenceTo(AssetReference.From(match), path));
        File.WriteAllText(OutputPathFor(path), GuidPattern.Replace(text, match => _newGuids.GetValueOrDefault(match.Value, match.Value)));
    }

    private void RemoveDeadComponents(YamlFile file, string path)
    {
        foreach (YamlObject component in file.Objects.Where(content => content.Class == UnityClass.MonoBehaviour && !HasKnownScript(content)).ToList())
        {
            _report.Add(Report.RemovedComponents, $"{path}: {file.NameOf(component.LocalReference(YamlObject.GameObjectProperty))}");
            file.Remove(component);
        }
    }

    /// <summary>The name is written twice: once for the asset, and once for the shader in it.</summary>
    private static void MarkAsGameShader(YamlObject shader)
    {
        string name = shader.Property(NameProperty);
        shader.Text = shader.Text.Replace($"{NameProperty}: {name}\n", $"{NameProperty}: {GameShaderPrefix}{name}\n");
    }

    /// <summary>Unity only looks at the scenes in a bundle to decide whether its shaders need fog, so prefabs wouldn't have any.</summary>
    private static void KeepFogVariants(YamlObject settings)
    {
        settings.SetProperty(FogStrippingProperty, CustomStripping);
        foreach (string property in FogVariantProperties)
            settings.SetProperty(property, KeepVariant);
    }

    private void RestoreSprite(YamlObject sprite, string path)
    {
        string textureGuid = CroppedSprite.TextureGuidOf(sprite);
        if (_spriteCounts[textureGuid] == 1 && CroppedSprite.CanRestore(sprite))
            CroppedSprite.Restore(sprite, _exportPaths[textureGuid]);
        else
            _report.Add(Report.CroppedSprites, path);
    }

    private void SplitMergedMesh(YamlFile file, YamlObject renderer, string path)
    {
        if (StaticBatch.TakeFrom(renderer) is not StaticBatch batch)
            return;

        string objectId = renderer.LocalReference(YamlObject.GameObjectProperty);
        string objectName = file.NameOf(objectId);
        YamlObject filter = file.ComponentOf(objectId, UnityClass.MeshFilter);
        AssetReference merged = AssetReference.From(AssetReference.Pattern.Match(filter.Property(MeshProperty)));
        if (!_mergedMeshes.TryGetValue(merged.Guid, out (string Path, MergedMesh Mesh) source))
            throw new InvalidOperationException($"{path}: {objectName} is drawn from a merged mesh that wasn't exported");

        string meshPath = SplitMeshPathFor(path, objectName);
        string guid = StableGuidOf(meshPath);
        string mesh = source.Mesh.Split(batch, file.ObjectToWorldOf(file.ComponentOf(objectId, UnityClass.Transform)), objectName);
        File.WriteAllText(OutputPathFor(meshPath), $"{YamlFile.Header}{YamlFile.DocumentSeparator}{mesh}");
        File.WriteAllText(MetaFile.PathFor(OutputPathFor(meshPath)), MetaFile.WithGuid(File.ReadAllText(MetaFile.PathFor(ExportPathFor(source.Path))), guid));

        _newGuids.Add(guid, guid);
        filter.SetProperty(MeshProperty, (merged with { Guid = guid }).ToString());
        _report.Add(Report.SplitMeshes, $"{path}: {objectName}");
    }

    private string SplitMeshPathFor(string scenePath, string objectName)
    {
        string fileName = string.Join("_", objectName.Trim('\'', '"').Split(Path.GetInvalidFileNameChars()));
        string start = $"{SplitMeshFolder}/{Path.GetFileNameWithoutExtension(scenePath)}/{fileName}";
        string path = start + AssetExtension;
        for (int copy = 0; !_splitMeshPaths.Add(path); copy++)
            path = $"{start}_{copy}{AssetExtension}";

        return path;
    }

    private bool HasKnownScript(YamlObject component)
    {
        Match match = AssetReference.Pattern.Match(component.Property(YamlObject.ScriptProperty));
        return match.Success && (_knownScripts.Contains(AssetReference.From(match)) || _packages.TryGetScript(AssetReference.From(match), out _));
    }

    private string NewReferenceTo(AssetReference exported, string path)
    {
        if (exported.Guid.StartsWith(BuiltInGuidPrefix, StringComparison.Ordinal) || _knownScripts.Contains(exported))
            return exported.ToString();

        if (_removedGuids.Contains(exported.Guid))
            return AssetReference.None;

        if (_packages.TryGetScript(exported, out AssetReference script))
            return script.ToString();

        if (_packageShaders.TryGetValue(exported.Guid, out AssetReference shader))
            return shader.ToString();

        if (!_newGuids.ContainsKey(exported.Guid))
            _unresolvedReferences.Add($"{path}: {exported}");

        return exported.ToString();
    }

    private void WriteManifest()
    {
        JsonNode manifest = JsonNode.Parse(File.ReadAllText(ExportPathFor(ManifestPath)));
        foreach (UnityPackage package in PackageAssets.Packages)
            manifest["dependencies"][package.Name] = package.Version;

        File.WriteAllText(OutputPathFor(ManifestPath), manifest.ToJsonString(ManifestFormat));
    }



    private IEnumerable<string> FilesIn(string folder)
        => Directory.EnumerateFiles(ExportPathFor(folder), "*", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(_exportFolder, file).Replace('\\', '/'));

    private string ExportPathFor(string path)
        => Path.Combine(_exportFolder, path);

    private string OutputPathFor(string path)
    {
        string outputPath = Path.Combine(_outputFolder, path);
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath));
        return outputPath;
    }

    private static bool IsMeta(string path)
        => path.EndsWith(MetaFile.Extension, StringComparison.Ordinal);

    /// <summary>AssetRipper gives most assets a new GUID on every run, so anything made in one generated project would break in the next.</summary>
    private static string StableGuidOf(string path)
        => UnityIds.GuidOf($"{nameof(CrabProjectGenerator)}/{path}");
}