using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace CrabProjectGenerator.Sources;

public sealed class GameInstall(string folder)
{
    private const string DataFolderName = "Crab Game_Data";
    private static readonly string[] PlayerFiles = ["Crab Game.exe", "GameAssembly.dll", "UnityPlayer.dll", "baselib.dll"];
    private static readonly string MetadataPath = Path.Combine(DataFolderName, "il2cpp_data", "Metadata", "global-metadata.dat");


    private readonly string _folder = folder;


    /// <summary>Identifies the build: the obfuscated names in this file are different in every one.</summary>
    public string MetadataHash => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Path.Combine(_folder, MetadataPath))));


    public void ThrowIfIncomplete()
    {
        string missing = PlayerFiles.Append(MetadataPath).FirstOrDefault(file => !File.Exists(Path.Combine(_folder, file)));
        if (missing != null)
            throw new UserException($"{_folder} isn't a Windows Crab Game install: it has no {missing}. Pick the folder that Crab Game.exe is in.");
    }

    /// <summary>Copies only what the game shipped with, as AssetRipper misreads a folder that also holds BepInEx.</summary>
    public void CopyTo(string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (string file in PlayerFiles)
            File.Copy(Path.Combine(_folder, file), Path.Combine(destination, file));

        string dataFolder = Path.Combine(_folder, DataFolderName);
        foreach (string file in Directory.EnumerateFiles(dataFolder, "*", SearchOption.AllDirectories))
        {
            string copy = Path.Combine(destination, Path.GetRelativePath(_folder, file));
            Directory.CreateDirectory(Path.GetDirectoryName(copy));
            File.Copy(file, copy);
        }
    }
}