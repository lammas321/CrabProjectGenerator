using Mono.Cecil;
using System;
using System.IO;

namespace CrabProjectGenerator.Stubs;

/// <summary>The assemblies AssetRipper rebuilds from the il2cpp binary: every type and field, with empty methods.</summary>
public sealed class GameAssemblies(string folder) : IDisposable
{
    private readonly string _folder = folder;
    private readonly DefaultAssemblyResolver _resolver = ResolverFor(folder);


    public ModuleDefinition Load(string assemblyName)
        => _resolver.Resolve(new AssemblyNameReference(assemblyName, null)).MainModule;

    /// <summary>A copy that can be changed without affecting the types other assemblies resolve to.</summary>
    public ModuleDefinition LoadCopy(string assemblyName)
        => ModuleDefinition.ReadModule(Path.Combine(_folder, assemblyName + ".dll"), new ReaderParameters { AssemblyResolver = _resolver });

    public void Dispose()
    {
        _resolver.Dispose();
    }


    private static DefaultAssemblyResolver ResolverFor(string folder)
    {
        DefaultAssemblyResolver resolver = new();
        foreach (string searched in resolver.GetSearchDirectories())
            resolver.RemoveSearchDirectory(searched);

        resolver.AddSearchDirectory(folder);
        return resolver;
    }
}