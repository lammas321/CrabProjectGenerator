using Mono.Cecil;
using System.Collections.Generic;
using System.Linq;

namespace CrabProjectGenerator.Stubs;

/// <summary>Unity's rules for which fields and types it serializes.</summary>
public static class UnitySerialization
{
    public const string SerializeFieldName = "UnityEngine.SerializeField";
    public const string SerializeReferenceName = "UnityEngine.SerializeReference";

    private const string MonoBehaviourName = "UnityEngine.MonoBehaviour";
    private const string ScriptableObjectName = "UnityEngine.ScriptableObject";
    private const string UnityObjectName = "UnityEngine.Object";
    private const string ListName = "System.Collections.Generic.List`1";


    public static bool IsSerialized(FieldDefinition field)
        => !field.IsStatic &&
            !field.IsInitOnly &&
            !field.IsLiteral &&
            !field.IsNotSerialized &&
            !field.Name.Contains('.') &&
            (field.IsPublic || Has(field, SerializeFieldName) || IsSerializedByReference(field));

    public static bool IsSerializedByReference(FieldDefinition field)
        => Has(field, SerializeReferenceName);

    public static bool IsScript(TypeDefinition type)
        => DerivesFrom(type, MonoBehaviourName) || DerivesFrom(type, ScriptableObjectName);

    public static bool IsUnityObject(TypeDefinition type)
        => type.FullName == UnityObjectName || DerivesFrom(type, UnityObjectName);

    public static bool IsSerializableData(TypeDefinition type)
        => type.IsSerializable && !type.IsAbstract && !type.IsInterface;

    /// <summary>The element type of an array or List, or null for anything else.</summary>
    public static TypeReference ElementTypeOf(TypeReference type)
    {
        if (type is ArrayType array)
            return array.ElementType;

        if (type is GenericInstanceType generic && generic.ElementType.FullName == ListName)
            return generic.GenericArguments[0];

        return null;
    }

    public static IEnumerable<TypeDefinition> BaseTypesOf(TypeDefinition type)
    {
        for (TypeDefinition baseType = type.BaseType?.Resolve(); baseType != null; baseType = baseType.BaseType?.Resolve())
            yield return baseType;
    }


    private static bool DerivesFrom(TypeDefinition type, string baseTypeName)
        => BaseTypesOf(type).Any(baseType => baseType.FullName == baseTypeName);

    private static bool Has(FieldDefinition field, string attributeName)
        => field.CustomAttributes.Any(attribute => attribute.AttributeType.FullName == attributeName);
}