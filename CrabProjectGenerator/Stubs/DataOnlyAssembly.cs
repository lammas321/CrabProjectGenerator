using Mono.Cecil;
using Mono.Cecil.Cil;
using Mono.Cecil.Rocks;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrabProjectGenerator.Stubs;

/// <summary>
/// A third-party DLL cut down to its scripts and the fields Unity saves. It stays a DLL because its obfuscated names can't be written in C#,
/// and it loses its methods and interfaces because Unity can't load some of its classes with them.
/// </summary>
public sealed class DataOnlyAssembly(ModuleDefinition module)
{
    public static readonly string[] Names = ["ACTk.Runtime", "DissonanceVoip"];

    private const string GlobalTypeName = "<Module>";
    private const string StringName = "System.String";
    private const string UnityNamespace = "UnityEngine";
    private static readonly string[] KeptFieldAttributes = [UnitySerialization.SerializeFieldName, UnitySerialization.SerializeReferenceName];


    private readonly ModuleDefinition _module = module;
    private readonly HashSet<TypeDefinition> _kept = [];


    public IReadOnlyList<TypeDefinition> Scripts => [.. _kept.Where(UnitySerialization.IsScript)];


    /// <param name="usedTypeNames">Types to keep that aren't scripts, because stubs have fields of them.</param>
    public void Reduce(IReadOnlySet<string> usedTypeNames)
    {
        foreach (TypeDefinition type in _module.GetAllTypes().Where(type => UnitySerialization.IsScript(type) || usedTypeNames.Contains(type.FullName)))
            Keep(type);

        foreach (TypeDefinition type in _module.Types.Where(type => type.Name != GlobalTypeName && !_kept.Contains(type)).ToList())
            _module.Types.Remove(type);

        foreach (TypeDefinition type in _kept)
            RemoveCode(type);

        _module.Assembly.CustomAttributes.Clear();
        _module.CustomAttributes.Clear();
        _module.Resources.Clear();
    }

    public void Write(string path)
    {
        _module.Write(path, new WriterParameters { DeterministicMvid = true });
    }


    private void Keep(TypeReference reference)
    {
        if (reference is GenericInstanceType generic)
            foreach (TypeReference argument in generic.GenericArguments)
                Keep(argument);

        if (reference is null or GenericParameter || reference.GetElementType().Scope != _module)
            return;

        TypeDefinition type = reference.Resolve();
        if (!_kept.Add(type))
            return;

        Keep(type.DeclaringType);
        Keep(type.BaseType);
        foreach (FieldDefinition field in type.Fields.Where(field => IsKept(type, field)))
            Keep(UnitySerialization.ElementTypeOf(field.FieldType) ?? field.FieldType);
    }

    private void RemoveCode(TypeDefinition type)
    {
        foreach (FieldDefinition field in type.Fields.Where(field => !IsKept(type, field)).ToList())
            type.Fields.Remove(field);

        foreach (FieldDefinition field in type.Fields)
            foreach (CustomAttribute attribute in field.CustomAttributes.Where(attribute => !KeptFieldAttributes.Contains(attribute.AttributeType.FullName)).ToList())
                field.CustomAttributes.Remove(attribute);

        foreach (TypeDefinition nested in type.NestedTypes.Where(nested => !_kept.Contains(nested)).ToList())
            type.NestedTypes.Remove(nested);

        foreach (GenericParameter parameter in type.GenericParameters)
            parameter.Constraints.Clear();

        type.Properties.Clear();
        type.Events.Clear();
        type.Methods.Clear();
        type.Interfaces.Clear();
        type.CustomAttributes.Clear();
        if (type.IsClass && !type.IsValueType)
            type.Methods.Add(ConstructorFor(type));
    }

    private MethodDefinition ConstructorFor(TypeDefinition type)
    {
        const string ConstructorName = ".ctor";
        const MethodAttributes ConstructorAttributes = MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.SpecialName | MethodAttributes.RTSpecialName;

        MethodDefinition constructor = new(ConstructorName, ConstructorAttributes, _module.TypeSystem.Void);
        ILProcessor body = constructor.Body.GetILProcessor();
        body.Emit(OpCodes.Ldarg_0);
        body.Emit(OpCodes.Call, new MethodReference(ConstructorName, _module.TypeSystem.Void, type.BaseType) { HasThis = true });
        body.Emit(OpCodes.Ret);
        return constructor;
    }

    private static bool IsKept(TypeDefinition type, FieldDefinition field)
        => type.IsEnum ||
            (UnitySerialization.IsSerialized(field) && IsSerializableType(UnitySerialization.ElementTypeOf(field.FieldType) ?? field.FieldType));

    private static bool IsSerializableType(TypeReference type)
    {
        if (type is GenericParameter or GenericInstanceType or ArrayType)
            return false;

        if (type.IsPrimitive || type.FullName == StringName || type.Namespace == UnityNamespace)
            return true;

        TypeDefinition definition = type.Resolve();
        return definition.IsEnum || UnitySerialization.IsUnityObject(definition) || UnitySerialization.IsSerializableData(definition);
    }
}