using System;
using System.Collections.Generic;
using System.Formats.Tar;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;

namespace CrabProjectGenerator.Sources;

/// <summary>The Unity editor the game was made with, which carries every package the project needs.</summary>
public sealed class UnityInstall(string editorFolder)
{
    public const string Version = "2020.3.21f1";

    private const string EditorFileName = "Unity.exe";
    private const string PackageFolderPrefix = "package/";
    private static readonly string PackageManagerFolder = Path.Combine("Data", "Resources", "PackageManager");


    private readonly string _packageManagerFolder = Path.Combine(editorFolder, PackageManagerFolder);


    public static UnityInstall Find()
    {
        string editorFolder = InstallFolders().Select(folder => Path.Combine(folder, Version, "Editor")).FirstOrDefault(folder => File.Exists(Path.Combine(folder, EditorFileName))) ??
            throw new UserException($"Unity {Version} isn't installed. Install it from Unity Hub (Installs > Install Editor > Archive), then run this again. If it's somewhere Unity Hub doesn't know about, pass --unity <its Editor folder>.");

        return new UnityInstall(editorFolder);
    }

    public static UnityInstall At(string editorFolder)
    {
        if (!File.Exists(Path.Combine(editorFolder, EditorFileName)))
            throw new UserException($"{editorFolder} has no {EditorFileName}. Pass the Editor folder of Unity {Version}.");

        return new UnityInstall(editorFolder);
    }


    /// <summary>The files of a package that comes with the editor, by their path inside it.</summary>
    public IReadOnlyDictionary<string, byte[]> ReadPackage(string name, string version)
    {
        string builtInFolder = Path.Combine(_packageManagerFolder, "BuiltInPackages", name);
        if (Directory.Exists(builtInFolder))
            return Directory.EnumerateFiles(builtInFolder, "*", SearchOption.AllDirectories)
                .ToDictionary(file => Path.GetRelativePath(builtInFolder, file).Replace('\\', '/'), File.ReadAllBytes);

        using FileStream archive = File.OpenRead(Path.Combine(_packageManagerFolder, "Editor", $"{name}-{version}.tgz"));
        return ReadArchive(archive).ToDictionary(file => PathInPackage(file.Key), file => file.Value);
    }

    public static Dictionary<string, byte[]> ReadArchive(Stream archive)
    {
        Dictionary<string, byte[]> files = [];
        using GZipStream unzipped = new(archive, CompressionMode.Decompress);
        using TarReader reader = new(unzipped);
        while (reader.GetNextEntry() is TarEntry entry)
        {
            if (entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile))
                continue;

            using MemoryStream content = new();
            entry.DataStream?.CopyTo(content);
            files[entry.Name] = content.ToArray();
        }

        return files;
    }

    /// <summary>On .NET 9, the timestamps npm leaves in an archive's headers come before the path.</summary>
    private static string PathInPackage(string entryName)
        => entryName[(entryName.IndexOf(PackageFolderPrefix, StringComparison.Ordinal) + PackageFolderPrefix.Length)..];


    private static IEnumerable<string> InstallFolders()
    {
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Unity", "Hub", "Editor");

        string customFolderSetting = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "UnityHub", "secondaryInstallPath.json");
        if (!File.Exists(customFolderSetting))
            yield break;

        string customFolder = JsonSerializer.Deserialize<string>(File.ReadAllText(customFolderSetting));
        if (!string.IsNullOrEmpty(customFolder))
            yield return customFolder;
    }
}