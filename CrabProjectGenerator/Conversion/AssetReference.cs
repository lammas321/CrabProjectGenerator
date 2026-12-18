using System.Globalization;
using System.Text.RegularExpressions;

namespace CrabProjectGenerator.Conversion;

/// <summary>A reference to an object in another file, the way Unity writes it.</summary>
public readonly partial record struct AssetReference(long FileId, string Guid, int Type)
{
    public const string None = "{fileID: 0}";

    private const long ShaderFileId = 4800000;
    private const long ComputeShaderFileId = 7200000;
    private const int ImportedAssetType = 3;


    [GeneratedRegex(@"\{fileID: (?<file>-?\d+), guid: (?<guid>[0-9a-f]{32}), type: (?<type>\d)\}")]
    public static partial Regex Pattern { get; }


    public static AssetReference ToScript(string guid)
        => new(UnityIds.SourceScriptFileId, guid, ImportedAssetType);

    public static AssetReference ToDllScript(string typeNamespace, string typeName, string dllGuid)
        => new(UnityIds.DllScriptFileIdOf(typeNamespace, typeName), dllGuid, ImportedAssetType);

    public static AssetReference ToShader(string guid)
        => new(ShaderFileId, guid, ImportedAssetType);

    public static AssetReference ToComputeShader(string guid)
        => new(ComputeShaderFileId, guid, ImportedAssetType);

    public static AssetReference From(Match match)
        => new(long.Parse(match.Groups["file"].ValueSpan, CultureInfo.InvariantCulture), match.Groups["guid"].Value, int.Parse(match.Groups["type"].ValueSpan, CultureInfo.InvariantCulture));


    public override string ToString()
        => $"{{fileID: {FileId}, guid: {Guid}, type: {Type}}}";
}