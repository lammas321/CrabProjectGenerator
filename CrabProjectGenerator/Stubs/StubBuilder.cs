using Mono.Cecil;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CrabProjectGenerator.Stubs;

/// <summary>Builds stubs for every script in the stub assemblies, plus the enums and serializable types their serialized fields use.</summary>
public sealed class StubBuilder(GameAssemblies assemblies, TypeNames names, Report report)
{
    private const string SystemObjectName = "System.Object";
    private const string VoidName = "System.Void";
    private const string EnumValueFieldName = "value__";
    private const string NestedAliasSeparator = "_";
    private const string UnreadableMemberPrefix = "Value";
    private const char NestedSeparator = '/';

    private static readonly Dictionary<string, string> Keywords = new()
    {
        ["System.Boolean"] = "bool",
        ["System.Byte"] = "byte",
        ["System.SByte"] = "sbyte",
        ["System.Char"] = "char",
        ["System.Int16"] = "short",
        ["System.UInt16"] = "ushort",
        ["System.Int32"] = "int",
        ["System.UInt32"] = "uint",
        ["System.Int64"] = "long",
        ["System.UInt64"] = "ulong",
        ["System.Single"] = "float",
        ["System.Double"] = "double",
        ["System.String"] = "string"
    };
    private static readonly string[] UnityAssemblyPrefixes = ["UnityEngine.", "Unity."];


    private readonly GameAssemblies _assemblies = assemblies;
    private readonly TypeNames _names = names;
    private readonly Report _report = report;
    private readonly Dictionary<TypeDefinition, Stub> _stubs = [];
    private readonly HashSet<TypeDefinition> _unstubbable = [];
    private readonly Queue<Stub> _unfilled = [];
    private readonly HashSet<string> _usedDllTypes = [];


    /// <summary>Full names of the types from <see cref="DataOnlyAssembly"/> DLLs that stubs are typed as or derive from.</summary>
    public IReadOnlySet<string> UsedDllTypes => _usedDllTypes;


    public IReadOnlyList<Stub> Build()
    {
        foreach (StubAssembly assembly in StubAssembly.All)
            foreach (TypeDefinition type in _assemblies.Load(assembly.Name).Types.Where(UnitySerialization.IsScript))
                StubOf(type);

        while (_unfilled.Count > 0)
            Fill(_unfilled.Dequeue());

        ThrowOnNameClashes();
        return [.. _stubs.Values.Where(stub => stub.Outer == null).OrderBy(stub => stub.QualifiedName, StringComparer.Ordinal)];
    }



    private Stub StubOf(TypeDefinition type)
    {
        if (_stubs.TryGetValue(type, out Stub existing))
            return existing;

        if (_unstubbable.Contains(type))
            return null;

        Stub stub;
        try
        {
            stub = CreateStub(type);
        }
        catch (UnsupportedException exception)
        {
            _unstubbable.Add(type);
            _report.Add(Report.SkippedTypes, $"{_names.DisplayNameOf(type)}: {exception.Message}");
            return null;
        }

        _stubs.Add(type, stub);
        stub.Outer?.Nested.Add(stub);
        _unfilled.Enqueue(stub);
        return stub;
    }

    private Stub CreateStub(TypeDefinition type)
    {
        if (type.HasGenericParameters)
            throw new UnsupportedException("It's generic");

        Stub outer = null;
        if (type.DeclaringType != null)
            outer = StubOf(type.DeclaringType) ?? throw new UnsupportedException($"Its declaring type {_names.DisplayNameOf(type.DeclaringType)} can't be stubbed");

        string name = NameOf(type, outer) ?? throw new UnsupportedException("It has no readable or Intermediary name");
        if (name == outer?.Name)
            throw new UnsupportedException($"Its name is the same as its declaring type's, {name}");

        StubKind kind = FieldKindOf(type) ?? StubKind.Container;
        return new Stub(StubAssembly.Of(type), type, name, kind, outer, BaseOf(type, kind), OverridesOf(type, kind));
    }

    private string NameOf(TypeDefinition type, Stub outer)
    {
        string alias = _names.AliasOf(type);
        if (outer == null)
            return alias ?? ReadableOrNull(type.Name);

        string aliasPrefix = (_names.AliasOf(outer.Definition) ?? outer.Name) + NestedAliasSeparator;
        if (alias != null && alias.StartsWith(aliasPrefix, StringComparison.Ordinal))
            return alias[aliasPrefix.Length..];

        return ReadableOrNull(type.Name) ?? alias;
    }

    private StubBase BaseOf(TypeDefinition type, StubKind kind)
    {
        List<TypeDefinition> flattened = [];
        if (kind is StubKind.Enum or StubKind.Container || type.IsValueType)
            return new StubBase(null, flattened);

        foreach (TypeDefinition baseType in UnitySerialization.BaseTypesOf(type))
        {
            if (baseType.FullName == SystemObjectName)
                break;

            if (NameAsBase(baseType, kind) is string name)
                return new StubBase(name, flattened);

            flattened.Add(baseType);
        }

        return new StubBase(null, flattened);
    }

    private string NameAsBase(TypeDefinition baseType, StubKind kind)
    {
        if (baseType.HasGenericParameters)
            return null;

        if (StubAssembly.Of(baseType) == null)
            return IsNameable(baseType) ? ExternalNameOf(baseType) : null;

        Stub stub = StubOf(baseType);
        return stub?.Kind == kind ? stub.FullName : null;
    }



    private void Fill(Stub stub)
    {
        if (stub.Kind == StubKind.Enum)
            FillEnum(stub);
        else if (stub.Kind != StubKind.Container)
            foreach (TypeDefinition type in stub.BaseType.Flattened.Reverse().Append(stub.Definition))
                foreach (FieldDefinition field in type.Fields.Where(UnitySerialization.IsSerialized))
                    AddField(stub, field);
    }

    private static void FillEnum(Stub stub)
    {
        foreach (var (index, field) in stub.Definition.Fields.Index())
        {
            if (field.Name == EnumValueFieldName)
                stub.EnumUnderlyingType = Keywords[field.FieldType.FullName];
            else
                stub.Members.Add(new StubEnumMember(ReadableOrNull(field.Name) ?? UnreadableMemberPrefix + index, Convert.ToString(field.Constant, CultureInfo.InvariantCulture)));
        }
    }

    private void AddField(Stub stub, FieldDefinition field)
    {
        try
        {
            if (!Identifiers.IsReadable(field.Name))
                throw new UnsupportedException("Its name is obfuscated");

            MappedType type = MapType(field.FieldType);
            if (type.Note != null)
                _report.Add(Report.RetypedFields, $"{stub.QualifiedName}.{field.Name}: {type.Note}");

            stub.Fields.Add(new StubField(type.Name, field.Name, field.IsPublic, UnitySerialization.IsSerializedByReference(field)));
        }
        catch (UnsupportedException exception)
        {
            _report.Add(Report.SkippedFields, $"{stub.QualifiedName}.{Identifiers.Escape(field.Name)}: {exception.Message}");
        }
    }



    /// <summary>Empty overrides of the abstract members a stub's external base classes would otherwise leave unimplemented.</summary>
    private List<StubMethod> OverridesOf(TypeDefinition type, StubKind kind)
    {
        if (kind is StubKind.Enum or StubKind.Container || type.IsAbstract)
            return [];

        List<MethodDefinition> implemented = [];
        List<StubMethod> overrides = [];
        foreach (TypeDefinition baseType in UnitySerialization.BaseTypesOf(type).Where(IsFromUnity))
        {
            foreach (MethodDefinition method in baseType.Methods)
                if (method.IsAbstract && !implemented.Any(implementation => Overrides(implementation, method)))
                    overrides.Add(OverrideOf(method));

            implemented.AddRange(baseType.Methods);
        }

        return overrides;
    }

    private StubMethod OverrideOf(MethodDefinition method)
    {
        string access = method.IsPublic ? "public" : "protected";
        string returnType = method.ReturnType.FullName == VoidName ? "void" : MapType(method.ReturnType).Name;
        List<StubParameter> parameters = [.. method.Parameters.Select(parameter => new StubParameter(ModifierOf(parameter), MapType(WithoutReference(parameter.ParameterType)).Name, parameter.Name))];
        return new StubMethod(access, returnType, method.Name, parameters);
    }



    private MappedType MapType(TypeReference type)
    {
        if (type is GenericParameter)
            throw new UnsupportedException($"It's typed as the generic parameter {type.Name}");

        if (UnitySerialization.ElementTypeOf(type) is TypeReference elementType)
            return MapCollection(type, elementType);

        if (type is GenericInstanceType)
            throw new UnsupportedException($"Stubs don't cover the generic type {_names.DisplayNameOf(type.GetElementType())}");

        if (Keywords.TryGetValue(type.FullName, out string keyword))
            return new MappedType(keyword, null);

        return MapDefinition(type.Resolve());
    }

    private MappedType MapCollection(TypeReference type, TypeReference elementType)
    {
        if (UnitySerialization.ElementTypeOf(elementType) != null || type is ArrayType { Rank: > 1 })
            throw new UnsupportedException("Unity doesn't serialize nested or multidimensional collections");

        MappedType element = MapType(elementType);
        return element with { Name = type.IsArray ? element.Name + "[]" : $"global::System.Collections.Generic.List<{element.Name}>" };
    }

    private MappedType MapDefinition(TypeDefinition type)
    {
        if (UnitySerialization.IsUnityObject(type))
            return ObjectReferenceTo(type);

        if (StubAssembly.Of(type) == null)
        {
            if (!IsNameable(type))
                throw new UnsupportedException($"{_names.DisplayNameOf(type)} from {type.Module.Assembly.Name.Name} can't be named in C#, or isn't serializable");

            return new MappedType(ExternalNameOf(type), null);
        }

        if (FieldKindOf(type) == null)
            throw new UnsupportedException($"Unity doesn't serialize {_names.DisplayNameOf(type)}");

        Stub stub = StubOf(type) ?? throw new UnsupportedException($"{_names.DisplayNameOf(type)} can't be stubbed");
        return new MappedType(stub.FullName, null);
    }

    private MappedType ObjectReferenceTo(TypeDefinition type)
    {
        TypeDefinition target = type;
        string name = NameAsBase(target, StubKind.Script);
        while (name == null)
        {
            target = target.BaseType.Resolve();
            name = NameAsBase(target, StubKind.Script);
        }

        return new MappedType(name, target == type ? null : $"{_names.DisplayNameOf(type)} can't be named in C#, so it's typed as {_names.DisplayNameOf(target)}");
    }

    private string ExternalNameOf(TypeDefinition type)
    {
        if (DataOnlyAssembly.Names.Contains(type.Module.Assembly.Name.Name))
            _usedDllTypes.Add(type.FullName);

        return "global::" + type.FullName.Replace(NestedSeparator, '.');
    }



    private void ThrowOnNameClashes()
    {
        List<string> clashes = [];
        foreach (Stub stub in _stubs.Values)
            foreach (IGrouping<string, string> clash in stub.Fields.Select(field => field.Name).Concat(stub.Nested.Select(nested => nested.Name)).Append(stub.Name).GroupBy(name => name).Where(group => group.Count() > 1))
                clashes.Add($"{stub.QualifiedName} has more than one member named {clash.Key}");

        if (clashes.Count > 0)
            throw new InvalidOperationException("Stub names clash, which C# doesn't allow:\n" + string.Join("\n", clashes));
    }

    private static bool IsNameable(TypeDefinition type)
        => IsFromUnity(type) ||
            (DataOnlyAssembly.Names.Contains(type.Module.Assembly.Name.Name) &&
                type.FullName.Split('.', NestedSeparator).All(Identifiers.IsReadable) &&
                (UnitySerialization.IsScript(type) || type.IsEnum || UnitySerialization.IsSerializableData(type)));

    private static bool IsFromUnity(TypeDefinition type)
        => UnityAssemblyPrefixes.Any(prefix => type.Module.Name.StartsWith(prefix, StringComparison.Ordinal));

    private static string ReadableOrNull(string name)
        => Identifiers.IsReadable(name) ? name : null;

    private static StubKind? FieldKindOf(TypeDefinition type)
    {
        if (type.IsEnum)
            return StubKind.Enum;

        if (UnitySerialization.IsScript(type))
            return StubKind.Script;

        if (UnitySerialization.IsSerializableData(type))
            return StubKind.Serializable;

        return null;
    }

    private static bool Overrides(MethodDefinition implementation, MethodDefinition method)
        => implementation.Name == method.Name &&
            implementation.IsVirtual &&
            implementation.Parameters.Select(parameter => parameter.ParameterType.FullName).SequenceEqual(method.Parameters.Select(parameter => parameter.ParameterType.FullName));

    private static string ModifierOf(ParameterDefinition parameter)
    {
        if (!parameter.ParameterType.IsByReference)
            return null;

        return parameter.IsOut ? "out" : "ref";
    }

    private static TypeReference WithoutReference(TypeReference type)
        => type is ByReferenceType reference ? reference.ElementType : type;



    private sealed record MappedType(string Name, string Note);

    private sealed class UnsupportedException(string reason) : Exception(reason);
}