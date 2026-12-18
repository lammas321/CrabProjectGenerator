using System;
using System.IO;
using System.Text.RegularExpressions;

namespace CrabProjectGenerator.Conversion;

/// <summary>Makes Unity import textures and sounds the way the game has them, where AssetRipper leaves it to settings that don't.</summary>
public static partial class ImportSettings
{
    private const string TextureImporter = "\nTextureImporter:";
    private const string AudioImporter = "\nAudioImporter:";

    /// <summary>AssetRipper notes the game's format in a property that Unity ignores.</summary>
    [GeneratedRegex(@"(?<=\n  textureFormat: )\d+")]
    private static partial Regex GameFormatPattern { get; }

    [GeneratedRegex(@"(?=\n  spriteSheet:)")]
    private static partial Regex AfterPlatformsPattern { get; }

    [GeneratedRegex(@"(?<=\n  maxTextureSize: )\d+")]
    private static partial Regex MaxSizePattern { get; }

    /// <summary>Unity paints over the colours of invisible pixels when this is on, and solid materials show those.</summary>
    [GeneratedRegex(@"(?<=\n  alphaIsTransparency: )\d")]
    private static partial Regex AlphaIsTransparencyPattern { get; }

    [GeneratedRegex(@"(?<=\n  defaultSettings:\n(    .+\n)*?    quality: ).+")]
    private static partial Regex SoundQualityPattern { get; }


    public static string Restore(string meta)
    {
        if (meta.Contains(TextureImporter, StringComparison.Ordinal))
        {
            string settings = WindowsSettings(ValueOf(meta, GameFormatPattern), ValueOf(meta, MaxSizePattern));
            return Replace(Replace(meta, AfterPlatformsPattern, settings), AlphaIsTransparencyPattern, "0");
        }

        if (meta.Contains(AudioImporter, StringComparison.Ordinal))
            return Replace(meta, SoundQualityPattern, "1");

        return meta;
    }


    private static string WindowsSettings(string format, string maxSize)
        => $"""

              - serializedVersion: 3
                buildTarget: Standalone
                maxTextureSize: {maxSize}
                resizeAlgorithm: 0
                textureFormat: {format}
                textureCompression: 1
                compressionQuality: 100
                crunchedCompression: 0
                allowsAlphaSplitting: 0
                overridden: 1
                androidETC2FallbackOverride: 0
                forceMaximumCompressionQuality_BC6H_BC7: 0
            """.ReplaceLineEndings("\n");

    private static string ValueOf(string meta, Regex pattern)
        => Match(meta, pattern).Value;

    private static string Replace(string meta, Regex pattern, string value)
    {
        Match match = Match(meta, pattern);
        return meta[..match.Index] + value + meta[(match.Index + match.Length)..];
    }

    private static Match Match(string meta, Regex pattern)
    {
        Match match = pattern.Match(meta);
        if (!match.Success)
            throw new InvalidDataException($"A .meta file has nothing that matches {pattern}");

        return match;
    }
}