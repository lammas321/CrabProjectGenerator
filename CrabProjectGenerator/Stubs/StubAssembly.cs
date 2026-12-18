using Mono.Cecil;
using System;

namespace CrabProjectGenerator.Stubs;

/// <summary>A game assembly whose scripts the project replaces with source stubs, which Unity compiles back into an assembly of the same name.</summary>
public sealed record StubAssembly(string Name, string Folder, string SharedNamespace)
{
    /// <summary>Obfuscated, so its stubs get their Intermediary names in one namespace, which CrabDevKit's BundleScripts maps back to the real classes.</summary>
    public static readonly StubAssembly Main = new("Assembly-CSharp", "Scripts/CrabGame", "CrabGame");

    /// <summary>Not obfuscated, so its stubs keep the names the game has, and bundles find the real classes by themselves.</summary>
    public static readonly StubAssembly FirstPass = new("Assembly-CSharp-firstpass", "Plugins/Assembly-CSharp-firstpass", null);

    public static readonly StubAssembly[] All = [Main, FirstPass];


    public string NamespaceOf(TypeDefinition type)
        => SharedNamespace ?? type.Namespace;

    public static StubAssembly Of(TypeDefinition type)
        => Array.Find(All, assembly => assembly.Name == type.Module.Assembly.Name.Name);
}