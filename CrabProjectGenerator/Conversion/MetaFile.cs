using System.IO;
using System.Text.RegularExpressions;

namespace CrabProjectGenerator.Conversion;

/// <summary>The .meta file beside every asset, which holds the GUID other files refer to it by.</summary>
public static partial class MetaFile
{
    public const string Extension = ".meta";

    [GeneratedRegex("^guid: (?<guid>[0-9a-f]{32})", RegexOptions.Multiline)]
    private static partial Regex GuidPattern { get; }

    [GeneratedRegex(@"^timeCreated: \d+\r?\n", RegexOptions.Multiline)]
    private static partial Regex TimePattern { get; }


    public static string PathFor(string assetPath)
        => assetPath + Extension;

    public static string GuidIn(string content)
    {
        Match match = GuidPattern.Match(content);
        if (!match.Success)
            throw new InvalidDataException("A .meta file has no GUID");

        return match.Groups["guid"].Value;
    }

    /// <summary>The meta with another GUID and without its creation time, which would make every generated project different.</summary>
    public static string WithGuid(string content, string guid)
        => TimePattern.Replace(GuidPattern.Replace(content, "guid: " + guid), "");

    public static void WriteForFolder(string folder, string guid)
    {
        File.WriteAllText(PathFor(folder), $"fileFormatVersion: 2\nguid: {guid}\nfolderAsset: yes\nDefaultImporter:\n  externalObjects: {{}}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n");
    }
}