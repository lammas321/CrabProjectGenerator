using Mono.Cecil;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;

namespace CrabProjectGenerator.Stubs;

/// <summary>CrabDevKit's Intermediary names for one build's obfuscated Assembly-CSharp types, shipped with the tool.</summary>
public sealed partial class TypeNames(IReadOnlyDictionary<string, string> aliasesByRealName)
{
    private const string ResourcePrefix = "Names/";
    private const string ObfuscatedNameAttributeName = "ObfuscatedNameAttribute";
    private const char NestedSeparator = '/';

    [GeneratedRegex(@"^global using (?<alias>\w+) = (?<target>[\w.]+);", RegexOptions.Multiline)]
    private static partial Regex AliasPattern { get; }


    private readonly IReadOnlyDictionary<string, string> _aliasesByRealName = aliasesByRealName;


    public string AliasOf(TypeReference type)
        => _aliasesByRealName.GetValueOrDefault(type.FullName);

    public string DisplayNameOf(TypeReference type)
        => AliasOf(type) ?? Identifiers.Escape(type.FullName);


    public static TypeNames ForBuild(string metadataHash)
    {
        Assembly assembly = typeof(TypeNames).Assembly;
        foreach (string resource in assembly.GetManifestResourceNames().Where(resource => resource.StartsWith(ResourcePrefix, StringComparison.Ordinal)))
        {
            using StreamReader reader = new(assembly.GetManifestResourceStream(resource));
            if (reader.ReadLine() == metadataHash)
                return new TypeNames(reader.ReadToEnd().Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                    .Select(line => line.Split('\t'))
                    .ToDictionary(names => Regex.Unescape(names[0]), names => names[1]));
        }

        throw new UserException("This tool doesn't know this build of Crab Game: its obfuscated names are different in every build. Update the game through Steam, or get a version of the tool made for this build.");
    }

    public static void WriteForBuild(string metadataHash, string unhollowedPath, string intermediaryPath, string outputPath)
    {
        Dictionary<string, string> realNamesByUnhollowedName = RealNamesOf(unhollowedPath);
        IEnumerable<string> lines = AliasPattern.Matches(File.ReadAllText(intermediaryPath))
            .Where(match => realNamesByUnhollowedName.ContainsKey(match.Groups["target"].Value))
            .Select(match => $"{Identifiers.Escape(realNamesByUnhollowedName[match.Groups["target"].Value])}\t{match.Groups["alias"].Value}")
            .Order(StringComparer.Ordinal);
        File.WriteAllText(outputPath, string.Join(Environment.NewLine, lines.Prepend(metadataHash)));
    }


    private static Dictionary<string, string> RealNamesOf(string unhollowedPath)
    {
        using AssemblyDefinition assembly = AssemblyDefinition.ReadAssembly(unhollowedPath);
        return assembly.MainModule.GetTypes().ToDictionary(type => type.FullName.Replace(NestedSeparator, '.'), RealNameOf);
    }

    private static string RealNameOf(TypeDefinition type)
    {
        CustomAttribute obfuscatedName = type.CustomAttributes.SingleOrDefault(attribute => attribute.AttributeType.Name == ObfuscatedNameAttributeName);
        string fullName = obfuscatedName == null ? type.FullName : (string)obfuscatedName.ConstructorArguments[0].Value;
        if (type.DeclaringType == null)
            return fullName;

        return $"{RealNameOf(type.DeclaringType)}{NestedSeparator}{fullName[(fullName.LastIndexOf(NestedSeparator) + 1)..]}";
    }
}