using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;

namespace CrabProjectGenerator.Conversion;

/// <summary>One of Unity's text files, which holds a YAML document for each object in it.</summary>
public sealed class YamlFile
{
    public const string Header = "%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:";
    public const string DocumentSeparator = "\n--- ";

    private static readonly byte[] FileStart = "%YAML"u8.ToArray();


    private readonly string _header;
    private readonly List<YamlObject> _objects;


    private YamlFile(string header, List<YamlObject> objects)
    {
        _header = header;
        _objects = objects;
    }


    public IReadOnlyList<YamlObject> Objects => _objects;


    public static bool Is(string path)
    {
        using FileStream file = File.OpenRead(path);
        byte[] start = new byte[FileStart.Length];
        return file.ReadAtLeast(start, start.Length, false) == start.Length && start.AsSpan().SequenceEqual(FileStart);
    }

    public static YamlFile Read(string path)
    {
        string[] parts = File.ReadAllText(path).Split(DocumentSeparator);
        return new YamlFile(parts[0], [.. parts.Skip(1).Select(part => new YamlObject(part))]);
    }

    /// <summary>Takes a component out of the file, along with everything in the file that refers to it.</summary>
    public void Remove(YamlObject component)
    {
        string reference = $"{{fileID: {component.Id}}}";
        _objects.Remove(component);
        foreach (YamlObject other in _objects)
            other.Text = other.Text.Replace($"  - component: {reference}\n", "").Replace(reference, AssetReference.None);
    }

    public string NameOf(string objectId)
        => Find(objectId).Property("m_Name");

    public YamlObject ComponentOf(string gameObjectId, UnityClass componentClass)
        => _objects.Single(candidate => candidate.Class == componentClass && candidate.LocalReference(YamlObject.GameObjectProperty) == gameObjectId);

    public Matrix4x4 ObjectToWorldOf(YamlObject transform)
    {
        Vector4 rotation = transform.Vector("m_LocalRotation");
        Matrix4x4 toParent = Matrix4x4.CreateScale(transform.Vector("m_LocalScale").AsVector3()) *
            Matrix4x4.CreateFromQuaternion(new Quaternion(rotation.X, rotation.Y, rotation.Z, rotation.W)) *
            Matrix4x4.CreateTranslation(transform.Vector("m_LocalPosition").AsVector3());

        string parentId = transform.LocalReference("m_Father");
        if (parentId == YamlObject.NoId)
            return toParent;

        return toParent * ObjectToWorldOf(Find(parentId));
    }

    public override string ToString()
        => string.Join(DocumentSeparator, _objects.Select(content => content.Text).Prepend(_header));


    private YamlObject Find(string id)
        => _objects.Single(candidate => candidate.Id == id);
}



public sealed partial class YamlObject(string text)
{
    public const string ScriptProperty = "m_Script";
    public const string ShaderProperty = "m_Shader";
    public const string GameObjectProperty = "m_GameObject";
    public const string NoId = "0";

    [GeneratedRegex(@"^!u!(?<class>\d+) &(?<id>-?\d+)")]
    private static partial Regex HeaderPattern { get; }

    [GeneratedRegex(@"^\{fileID: (?<id>-?\d+)\}$")]
    private static partial Regex LocalReferencePattern { get; }

    [GeneratedRegex(@"^\{x: (?<x>[^,]+), y: (?<y>[^,]+), z: (?<z>[^,}]+)(, w: (?<w>[^}]+))?\}$")]
    private static partial Regex VectorPattern { get; }


    private readonly Match _header = HeaderPattern.Match(text);


    public UnityClass Class => (UnityClass)int.Parse(_header.Groups["class"].ValueSpan);
    public string Id => _header.Groups["id"].Value;

    public string Text { get; set; } = text;


    /// <summary>The id of the object in the same file that a property refers to.</summary>
    public string LocalReference(string property)
        => LocalReferencePattern.Match(Property(property)).Groups["id"].Value;

    /// <summary>A vector or quaternion, with a W of zero if it has none.</summary>
    public Vector4 Vector(string property)
    {
        Match match = VectorPattern.Match(Property(property));
        if (!match.Success)
            throw new InvalidDataException($"The {property} of the {Class} {Id} isn't a vector");

        return new Vector4(Component("x"), Component("y"), Component("z"), match.Groups["w"].Success ? Component("w") : 0);

        float Component(string name)
            => float.Parse(match.Groups[name].ValueSpan, CultureInfo.InvariantCulture);
    }

    public string Property(string name)
    {
        (int start, int end) = FindProperty(name);
        return Text[start..end].Trim();
    }

    public void SetProperty(string name, string value)
    {
        (int start, int end) = FindProperty(name);
        Text = $"{Text[..start]} {value}{Text[end..]}";
    }


    private (int Start, int End) FindProperty(string name)
    {
        string label = $"\n  {name}:";
        int index = Text.IndexOf(label, StringComparison.Ordinal);
        if (index < 0)
            throw new InvalidDataException($"The {Class} {Id} has no {name}");

        int start = index + label.Length;
        int end = Text.IndexOf('\n', start);
        return (start, end < 0 ? Text.Length : end);
    }
}



/// <summary>The classes this tool looks for, by the ids Unity writes them with.</summary>
public enum UnityClass
{
    Transform = 4,
    Material = 21,
    MeshRenderer = 23,
    GraphicsSettings = 30,
    MeshFilter = 33,
    Mesh = 43,
    Shader = 48,
    ComputeShader = 72,
    MonoBehaviour = 114,
    Sprite = 213
}