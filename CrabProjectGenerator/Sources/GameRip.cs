using System;
using System.IO;
using System.Threading.Tasks;

namespace CrabProjectGenerator.Sources;

/// <summary>A copy of the game ripped by AssetRipper, in a temporary folder. Left behind when something fails, for AssetRipper's log.</summary>
public sealed class GameRip(string workFolder)
{
    private const string ToolsFolderName = "Tools";
    private static readonly string AssembliesPath = Path.Combine("AuxiliaryFiles", "GameAssemblies");


    private readonly string _workFolder = workFolder;


    public string Folder => Path.Combine(_workFolder, "Rip");
    public string ExportFolder => Path.Combine(Folder, "ExportedProject");
    public string AssembliesFolder => Path.Combine(Folder, AssembliesPath);


    public static async Task<GameRip> Create(GameInstall game)
    {
        AssetRipper ripper = await AssetRipper.Get(Path.Combine(AppContext.BaseDirectory, ToolsFolderName));
        GameRip rip = new(Directory.CreateTempSubdirectory(nameof(CrabProjectGenerator)).FullName);

        Console.WriteLine("Copying the game's files");
        string gameCopy = Path.Combine(rip._workFolder, "Game");
        game.CopyTo(gameCopy);

        Console.WriteLine("Ripping the game's assets with AssetRipper, which takes a minute or so");
        await ripper.Export(gameCopy, rip.Folder, Path.Combine(rip._workFolder, "AssetRipper.log"));
        return rip;
    }

    public void Delete()
    {
        Directory.Delete(_workFolder, true);
    }
}