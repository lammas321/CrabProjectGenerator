using Mono.Cecil;
using System.Collections.Generic;

namespace CrabProjectGenerator.Stubs;

public enum StubKind
{
    Script,
    Serializable,
    Enum,
    Container
}



public sealed class Stub(StubAssembly assembly, TypeDefinition definition, string name, StubKind kind, Stub outer, StubBase baseType, IReadOnlyList<StubMethod> overrides)
{
    private readonly StubAssembly _assembly = assembly;
    private readonly TypeDefinition _definition = definition;
    private readonly string _name = name;
    private readonly StubKind _kind = kind;
    private readonly Stub _outer = outer;
    private readonly StubBase _baseType = baseType;
    private readonly IReadOnlyList<StubMethod> _overrides = overrides;
    private readonly List<Stub> _nested = [];
    private readonly List<StubField> _fields = [];
    private readonly List<StubEnumMember> _members = [];


    public StubAssembly Assembly => _assembly;
    public TypeDefinition Definition => _definition;
    public string Name => _name;
    public StubKind Kind => _kind;
    public Stub Outer => _outer;
    public StubBase BaseType => _baseType;
    public IReadOnlyList<StubMethod> Overrides => _overrides;
    public List<Stub> Nested => _nested;
    public List<StubField> Fields => _fields;
    public List<StubEnumMember> Members => _members;

    public string EnumUnderlyingType { get; set; }

    public string Namespace => _assembly.NamespaceOf(_definition);
    public string QualifiedName => _outer == null ? $"{Namespace}.{_name}" : $"{_outer.QualifiedName}.{_name}";
    public string FullName => "global::" + QualifiedName;
}



/// <param name="TypeName">Null when the stub has no base class of its own.</param>
/// <param name="Flattened">Base classes C# can't name, nearest first, whose fields the stub declares itself.</param>
public sealed record StubBase(string TypeName, IReadOnlyList<TypeDefinition> Flattened);

public sealed record StubField(string TypeName, string Name, bool IsPublic, bool IsSerializeReference);

public sealed record StubMethod(string Access, string ReturnType, string Name, IReadOnlyList<StubParameter> Parameters);

public sealed record StubParameter(string Modifier, string TypeName, string Name);

public sealed record StubEnumMember(string Name, string Value);