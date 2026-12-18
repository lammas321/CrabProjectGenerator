using System.Collections.Generic;
using System.Linq;

namespace CrabProjectGenerator.Stubs;

public static class Identifiers
{
    private const char FirstPrintable = ' ';
    private const char LastPrintable = '~';

    private static readonly HashSet<string> Keywords =
    [
        "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked", "class", "const", "continue",
        "decimal", "default", "delegate", "do", "double", "else", "enum", "event", "explicit", "extern", "false", "finally",
        "fixed", "float", "for", "foreach", "goto", "if", "implicit", "in", "int", "interface", "internal", "is", "lock",
        "long", "namespace", "new", "null", "object", "operator", "out", "override", "params", "private", "protected",
        "public", "readonly", "ref", "return", "sbyte", "sealed", "short", "sizeof", "stackalloc", "static", "string",
        "struct", "switch", "this", "throw", "true", "try", "typeof", "uint", "ulong", "unchecked", "unsafe", "ushort",
        "using", "virtual", "void", "volatile", "while"
    ];


    /// <summary>ASCII only: the obfuscated names are made of Myanmar and Georgian characters, some of which C# would accept.</summary>
    public static bool IsReadable(string name)
        => name.Length > 0 &&
            (char.IsAsciiLetter(name[0]) || name[0] == '_') &&
            name.All(character => char.IsAsciiLetterOrDigit(character) || character == '_');

    public static string InCode(string name)
        => Keywords.Contains(name) ? "@" + name : name;

    public static string Escape(string name)
        => string.Concat(name.Select(character => character >= FirstPrintable && character <= LastPrintable ? character.ToString() : $"\\u{(int)character:X4}"));
}