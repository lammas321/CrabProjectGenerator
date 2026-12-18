using CrabProjectGenerator.Sources;
using CrabProjectGenerator.Stubs;
using System;
using System.IO;
using System.Windows.Forms;

namespace CrabProjectGenerator;

public static class Program
{
    private const string NamesCommand = "names";
    private const string TableCommand = "table";
    private const string UnityOption = "--unity";
    private const string Usage =
        """
        CrabProjectGenerator
            Asks for the Crab Game folder and an empty folder for the project.

        CrabProjectGenerator <Crab Game folder> <empty folder for the project> [--unity <Unity Editor folder>]
            Does the same without asking.

        CrabProjectGenerator names <Crab Game folder> <unhollowed Assembly-CSharp.dll> <Intermediary.cs> <output .txt>
            For whoever maintains this tool: writes the name table for a new build of the game, which goes in the Names folder.

        CrabProjectGenerator table <Crab Game folder> <output .cs>
            For whoever maintains CrabDevKit: writes its BundleScriptTable.cs, the game's classes that the stubs stand in for.
        """;


    [STAThread]
    public static int Main(string[] arguments)
    {
        bool isInteractive = arguments.Length == 0;
        try
        {
            Run(arguments);
            return 0;
        }
        catch (UserException exception)
        {
            Console.Error.WriteLine(exception.Message);
            return 1;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception);
            return 1;
        }
        finally
        {
            if (isInteractive)
            {
                Console.WriteLine("Press Enter to close this window.");
                Console.ReadLine();
            }
        }
    }


    private static void Run(string[] arguments)
    {
        if (arguments is [NamesCommand, string gameFolder, string unhollowedPath, string intermediaryPath, string outputPath])
            TypeNames.WriteForBuild(new GameInstall(gameFolder).MetadataHash, unhollowedPath, intermediaryPath, outputPath);
        else if (arguments is [TableCommand, string tableGameFolder, string tablePath])
            BundleScriptTable.Write(new GameInstall(tableGameFolder), tablePath).GetAwaiter().GetResult();
        else if (arguments is [])
            Generate(PickFolder("Pick the folder that Crab Game.exe is in"), PickFolder("Pick an empty folder for the Unity project"), UnityInstall.Find());
        else if (arguments is [string game, string output])
            Generate(game, output, UnityInstall.Find());
        else if (arguments is [string gamePath, string projectPath, UnityOption, string editorFolder])
            Generate(gamePath, projectPath, UnityInstall.At(editorFolder));
        else
            throw new UserException(Usage);
    }

    private static void Generate(string gameFolder, string outputFolder, UnityInstall unity)
    {
        new ProjectGenerator(new GameInstall(gameFolder), unity, Path.GetFullPath(outputFolder)).Generate().GetAwaiter().GetResult();
    }

    private static string PickFolder(string description)
    {
        Console.WriteLine(description);
        using FolderBrowserDialog dialog = new() { Description = description, UseDescriptionForTitle = true };
        if (dialog.ShowDialog() != DialogResult.OK)
            throw new UserException("No folder picked.");

        return dialog.SelectedPath;
    }
}