using CrabProjectGenerator.Conversion;
using CrabProjectGenerator.Sources;
using CrabProjectGenerator.Stubs;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;

namespace CrabProjectGenerator;

/// <summary>Turns a Crab Game install into a Unity project with the game's assets and script definitions.</summary>
public sealed class ProjectGenerator(GameInstall game, UnityInstall unity, string outputFolder)
{
    private const string ProjectFilePrefix = "ProjectFiles/";
    private const string ReportFileName = "Report.txt";
    private const string AssetsFolderName = "Assets";
    private const string PluginsFolderName = "Plugins";


    private readonly GameInstall _game = game;
    private readonly UnityInstall _unity = unity;
    private readonly string _outputFolder = outputFolder;
    private readonly Report _report = new();


    public async Task Generate()
    {
        _game.ThrowIfIncomplete();
        TypeNames names = TypeNames.ForBuild(_game.MetadataHash);
        if (Directory.Exists(_outputFolder) && Directory.EnumerateFileSystemEntries(_outputFolder).Any())
            throw new UserException($"{_outputFolder} isn't empty. Pick an empty folder, so nothing you've made gets overwritten.");

        GameRip rip = await GameRip.Create(_game);

        Console.WriteLine("Writing the script definitions");
        HashSet<AssetReference> scripts = WriteScripts(names, rip.AssembliesFolder, Path.Combine(rip.ExportFolder, AssetsFolderName, PluginsFolderName));

        Console.WriteLine("Converting the assets");
        new ProjectConverter(rip.ExportFolder, _outputFolder, new PackageAssets(_unity), scripts, _report).Convert();
        WriteProjectFiles();
        ProjectConverter.WriteFolderMetas(_outputFolder);
        _report.Write(Path.Combine(_outputFolder, ReportFileName));
        rip.Delete();

        Console.WriteLine();
        Console.WriteLine($"Done: {_outputFolder}");
        Console.WriteLine($"Add that folder in Unity Hub and open it with Unity {UnityInstall.Version}. The first time takes a few minutes.");
        Console.WriteLine($"{ReportFileName} in the project lists what it leaves out or changes:");
        Console.WriteLine(_report.Summary);
    }


    private HashSet<AssetReference> WriteScripts(TypeNames names, string assembliesFolder, string exportedPluginsFolder)
    {
        using GameAssemblies assemblies = new(assembliesFolder);
        StubBuilder builder = new(assemblies, names, _report);
        IReadOnlyList<Stub> stubs = builder.Build();
        StubWriter.Write(stubs, Path.Combine(_outputFolder, AssetsFolderName));

        HashSet<AssetReference> scripts = [.. stubs.Where(stub => stub.Kind == StubKind.Script).Select(stub => AssetReference.ToScript(StubWriter.GuidOf(stub)))];
        string pluginsFolder = Path.Combine(_outputFolder, AssetsFolderName, PluginsFolderName);
        foreach (string name in DataOnlyAssembly.Names)
        {
            DataOnlyAssembly assembly = new(assemblies.LoadCopy(name));
            assembly.Reduce(builder.UsedDllTypes);
            string fileName = name + ".dll";
            assembly.Write(Path.Combine(pluginsFolder, fileName));

            string meta = File.ReadAllText(MetaFile.PathFor(Path.Combine(exportedPluginsFolder, fileName)));
            string guid = UnityIds.DllGuidOf(name);
            File.WriteAllText(MetaFile.PathFor(Path.Combine(pluginsFolder, fileName)), MetaFile.WithGuid(meta, guid));
            scripts.UnionWith(assembly.Scripts.Select(script => AssetReference.ToDllScript(script.Namespace, script.Name, guid)));
        }

        return scripts;
    }

    private void WriteProjectFiles()
    {
        Assembly assembly = typeof(ProjectGenerator).Assembly;
        foreach (string resource in assembly.GetManifestResourceNames().Where(resource => resource.StartsWith(ProjectFilePrefix, StringComparison.Ordinal)))
        {
            string path = Path.Combine(_outputFolder, resource[ProjectFilePrefix.Length..]);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using Stream content = assembly.GetManifestResourceStream(resource);
            using FileStream file = File.Create(path);
            content.CopyTo(file);
        }
    }
}