using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CrabProjectGenerator;

/// <summary>What the project leaves out or changes compared to the game, written into the project so nothing goes missing quietly.</summary>
public sealed class Report
{
    public const string SkippedTypes = "Script types with no stub";
    public const string SkippedFields = "Script fields left out of their stubs";
    public const string RetypedFields = "Script fields typed as a base class";
    public const string RemovedComponents = "Components removed because their script isn't in the game";
    public const string RemovedAssets = "Assets removed because their script or shader isn't in the game";
    public const string SplitMeshes = "Objects whose mesh was merged with others when the game was built, with a mesh of their own again";
    public const string CroppedSprites = "Sprites cropped to their visible part, which can stretch them in UI";
    public const string CompiledShaders = "Shaders that only exist compiled: they show in the editor, but bundles that use them need CrabDevKit in game";


    private readonly SortedDictionary<string, List<string>> _entriesBySection = new(StringComparer.Ordinal);


    public string Summary => string.Join(Environment.NewLine, _entriesBySection.Select(section => $"  {section.Value.Count,4}  {section.Key}"));


    public void Add(string section, string entry)
    {
        if (!_entriesBySection.TryGetValue(section, out List<string> entries))
            _entriesBySection.Add(section, entries = []);

        entries.Add(entry);
    }

    public void Write(string path)
    {
        List<string> lines = [];
        foreach (var (section, entries) in _entriesBySection)
        {
            lines.Add($"{section}:");
            lines.AddRange(entries.Order(StringComparer.Ordinal).Select(entry => "  " + entry));
            lines.Add("");
        }

        File.WriteAllText(path, string.Join(Environment.NewLine, lines).TrimEnd());
    }
}