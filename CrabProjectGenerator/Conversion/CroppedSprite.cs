using System;
using System.Buffers.Binary;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Text.RegularExpressions;

namespace CrabProjectGenerator.Conversion;

/// <summary>A sprite that AssetRipper cropped to its visible part, which makes UI images stretch it.</summary>
public static partial class CroppedSprite
{
    private const int PngSizeOffset = 16;
    private const int PngSizeLength = 8;
    private const string NoBorder = "{x: 0, y: 0, z: 0, w: 0}";

    [GeneratedRegex(@"(?<=\n  m_RD:\n(    .+\n)*?    texture: )\{.+\}")]
    private static partial Regex TexturePattern { get; }

    [GeneratedRegex(@"(?<=\n  m_Rect:\n    serializedVersion: 2)\n    x: .+\n    y: .+\n    width: .+\n    height: .+")]
    private static partial Regex RectPattern { get; }

    /// <summary>Holds where the pivot is in the texture, in pixels, as Y and W.</summary>
    [GeneratedRegex(@"\n    uvTransform: \{x: [^,]+, y: (?<x>[^,]+), z: [^,]+, w: (?<y>[^}]+)\}")]
    private static partial Regex PivotPattern { get; }


    public static string TextureGuidOf(YamlObject sprite)
        => AssetReference.From(AssetReference.Pattern.Match(TexturePattern.Match(sprite.Text).Value)).Guid;

    /// <summary>Borders are cropped too, in a way that can't be undone from what's left.</summary>
    public static bool CanRestore(YamlObject sprite)
        => sprite.Property("m_Border") == NoBorder;

    /// <summary>Makes a sprite cover its whole texture again, which holds for any texture with a single sprite.</summary>
    public static void Restore(YamlObject sprite, string texturePath)
    {
        Vector2 size = SizeOf(texturePath);
        Match position = PivotPattern.Match(sprite.Text);
        if (!position.Success)
            throw new InvalidDataException($"The sprite for {texturePath} has no pivot");

        Vector2 pivot = new(Number(position.Groups["x"]), Number(position.Groups["y"]));
        sprite.Text = RectPattern.Replace(sprite.Text, FormattableString.Invariant($"\n    x: 0\n    y: 0\n    width: {size.X}\n    height: {size.Y}"), 1);
        sprite.SetProperty("m_Offset", Format(pivot - size / 2));
        sprite.SetProperty("m_Pivot", Format(pivot / size));
    }


    private static Vector2 SizeOf(string pngPath)
    {
        using FileStream file = File.OpenRead(pngPath);
        file.Position = PngSizeOffset;
        Span<byte> size = stackalloc byte[PngSizeLength];
        file.ReadExactly(size);
        return new Vector2(BinaryPrimitives.ReadInt32BigEndian(size), BinaryPrimitives.ReadInt32BigEndian(size[sizeof(int)..]));
    }

    private static float Number(Group group)
        => float.Parse(group.ValueSpan, CultureInfo.InvariantCulture);

    private static string Format(Vector2 vector)
        => FormattableString.Invariant($"{{x: {vector.X}, y: {vector.Y}}}");
}