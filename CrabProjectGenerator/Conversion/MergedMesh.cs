using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;

namespace CrabProjectGenerator.Conversion;

/// <summary>The static meshes of a scene as one, with their vertices in world space, which is how Unity stores them in a built game. Colliders keep the original meshes.</summary>
public sealed partial class MergedMesh
{
    private const string NameStart = "'Combined Mesh (root";
    private const string NameProperty = "m_Name";
    private const string IndexBufferProperty = "m_IndexBuffer";
    private const string IndexFormatProperty = "m_IndexFormat";
    private const string VertexBufferProperty = "_typelessdata";
    private const string VertexCountProperty = "m_VertexCount";
    private const string VertexBufferSizeProperty = "m_DataSize";
    private const string SubMeshesStart = "\n  m_SubMeshes:\n";
    private const string SubMeshesEnd = "\n  m_Shapes:\n";
    private const string BoundsStart = "\n  m_LocalAABB:\n";
    private const string BoundsEnd = "\n  m_MeshUsageFlags:";
    private const string SmallIndexFormat = "0";
    private const int PositionChannel = 0;
    private const int NormalChannel = 1;
    private const int TangentChannel = 2;

    [GeneratedRegex(@"- stream: (?<stream>\d+)\s+offset: (?<offset>\d+)\s+format: (?<format>\d+)\s+dimension: (?<dimension>\d+)")]
    private static partial Regex ChannelPattern { get; }

    [GeneratedRegex(@"firstByte: (?<firstByte>\d+)\s+indexCount: (?<indexCount>\d+)\s+topology: (?<topology>\d+)\s+baseVertex: (?<baseVertex>\d+)\s+firstVertex: (?<firstVertex>\d+)\s+vertexCount: (?<vertexCount>\d+)")]
    private static partial Regex SubMeshPattern { get; }


    private readonly string _template;
    private readonly byte[] _indices;
    private readonly byte[] _vertices;
    private readonly int _stride;
    private readonly IReadOnlyList<SubMesh> _subMeshes;
    private readonly IReadOnlyList<VertexChannel> _channels;


    public MergedMesh(YamlObject mesh)
    {
        _indices = Convert.FromHexString(ValueOf(mesh.Text, IndexBufferProperty));
        _vertices = Convert.FromHexString(ValueOf(mesh.Text, VertexBufferProperty));
        _stride = _vertices.Length / int.Parse(ValueOf(mesh.Text, VertexCountProperty), CultureInfo.InvariantCulture);
        _subMeshes = [.. SubMeshPattern.Matches(mesh.Text).Select(SubMesh.From)];
        _channels = [.. ChannelPattern.Matches(mesh.Text).Select(VertexChannel.From)];
        _template = WithValue(WithValue(mesh.Text, IndexBufferProperty, ""), VertexBufferProperty, "");

        if (ValueOf(mesh.Text, IndexFormatProperty) != SmallIndexFormat || _subMeshes.Any(subMesh => subMesh.BaseVertex != 0))
            throw new InvalidDataException($"The indices of {mesh.Property(NameProperty)} are stored in an unknown way");

        if (_channels.Any(channel => channel.Stream != 0) ||
            _channels[PositionChannel].Format != VertexFormat.Float ||
            _channels[NormalChannel] is { Exists: true, Format: not VertexFormat.Half } ||
            _channels[TangentChannel] is { Exists: true, Format: not VertexFormat.Half })
            throw new InvalidDataException($"The vertices of {mesh.Property(NameProperty)} are stored in an unknown way");
    }


    public static bool Is(YamlObject asset)
        => asset.Class == UnityClass.Mesh && asset.Property(NameProperty).StartsWith(NameStart, StringComparison.Ordinal);

    /// <summary>The text of a mesh asset with one object's part of this mesh, moved back to where it is before the object's transform.</summary>
    /// <param name="name">The mesh's name, quoted if YAML needs it.</param>
    public string Split(StaticBatch batch, Matrix4x4 objectToWorld, string name)
    {
        IReadOnlyList<SubMesh> subMeshes = [.. _subMeshes.Skip(batch.FirstSubMesh).Take(batch.SubMeshCount)];
        IReadOnlyList<SubMesh> filled = [.. subMeshes.Where(subMesh => subMesh.IndexCount > 0)];
        if (subMeshes.Count != batch.SubMeshCount || filled.Count == 0)
            throw new InvalidDataException($"{name} isn't in its merged mesh");

        int firstVertex = filled.Min(subMesh => subMesh.FirstVertex);
        int vertexCount = filled.Max(subMesh => subMesh.FirstVertex + subMesh.VertexCount) - firstVertex;
        byte[] vertices = _vertices[(firstVertex * _stride)..((firstVertex + vertexCount) * _stride)];
        MoveToObject(vertices, objectToWorld, name);

        List<byte> indices = [];
        StringBuilder subMeshText = new();
        foreach (SubMesh subMesh in subMeshes)
        {
            int indexStart = indices.Count;
            for (int index = 0; index < subMesh.IndexCount; index++)
                AddIndex(indices, ReadIndex(subMesh, index) - firstVertex);

            Bounds bounds = subMesh.IndexCount == 0 ? default : BoundsOf(vertices, subMesh.FirstVertex - firstVertex, subMesh.VertexCount);
            subMeshText.Append(CultureInfo.InvariantCulture, $"""

                  - serializedVersion: 2
                    firstByte: {indexStart}
                    indexCount: {subMesh.IndexCount}
                    topology: {subMesh.Topology}
                    baseVertex: 0
                    firstVertex: {(subMesh.IndexCount == 0 ? 0 : subMesh.FirstVertex - firstVertex)}
                    vertexCount: {subMesh.VertexCount}
                    localAABB:
                      m_Center: {bounds.CenterText}
                      m_Extent: {bounds.ExtentText}
                """);
        }

        Bounds meshBounds = BoundsOf(vertices, 0, vertexCount);
        string text = WithBlock(_template, SubMeshesStart, SubMeshesEnd, subMeshText.ToString().Replace("\r", "").TrimStart('\n'));
        text = WithBlock(text, BoundsStart, BoundsEnd, $"    m_Center: {meshBounds.CenterText}\n    m_Extent: {meshBounds.ExtentText}");
        text = WithValue(text, NameProperty, name);
        text = WithValue(text, VertexCountProperty, vertexCount.ToString(CultureInfo.InvariantCulture));
        text = WithValue(text, VertexBufferSizeProperty, vertices.Length.ToString(CultureInfo.InvariantCulture));
        text = WithValue(text, IndexBufferProperty, Convert.ToHexStringLower([.. indices]));
        return WithValue(text, VertexBufferProperty, Convert.ToHexStringLower(vertices));
    }


    private void MoveToObject(byte[] vertices, Matrix4x4 objectToWorld, string name)
    {
        if (objectToWorld.GetDeterminant() <= 0 || !Matrix4x4.Invert(objectToWorld, out Matrix4x4 worldToObject))
            throw new InvalidDataException($"{name} is mirrored or flat, which splitting merged meshes doesn't cover");

        Matrix4x4 normalsToObject = Matrix4x4.Transpose(objectToWorld);
        for (int start = 0; start < vertices.Length; start += _stride)
        {
            Span<byte> vertex = vertices.AsSpan(start, _stride);
            Span<byte> position = vertex[_channels[PositionChannel].Offset..];
            WritePosition(position, Vector3.Transform(ReadPosition(position), worldToObject));
            TurnDirection(vertex, _channels[NormalChannel], normalsToObject);
            TurnDirection(vertex, _channels[TangentChannel], worldToObject);
        }
    }

    private static void TurnDirection(Span<byte> vertex, VertexChannel channel, Matrix4x4 turn)
    {
        if (!channel.Exists)
            return;

        Span<byte> x = vertex[channel.Offset..];
        Span<byte> y = x[2..];
        Span<byte> z = y[2..];
        Vector3 direction = new((float)BinaryPrimitives.ReadHalfLittleEndian(x), (float)BinaryPrimitives.ReadHalfLittleEndian(y), (float)BinaryPrimitives.ReadHalfLittleEndian(z));
        if (direction == Vector3.Zero)
            return;

        Vector3 turned = Vector3.Normalize(Vector3.TransformNormal(direction, turn));
        BinaryPrimitives.WriteHalfLittleEndian(x, (Half)turned.X);
        BinaryPrimitives.WriteHalfLittleEndian(y, (Half)turned.Y);
        BinaryPrimitives.WriteHalfLittleEndian(z, (Half)turned.Z);
    }

    private Bounds BoundsOf(byte[] vertices, int firstVertex, int vertexCount)
    {
        Vector3 lowest = new(float.PositiveInfinity);
        Vector3 highest = new(float.NegativeInfinity);
        for (int vertex = firstVertex; vertex < firstVertex + vertexCount; vertex++)
        {
            Vector3 position = ReadPosition(vertices.AsSpan(vertex * _stride + _channels[PositionChannel].Offset));
            lowest = Vector3.Min(lowest, position);
            highest = Vector3.Max(highest, position);
        }

        return new Bounds((lowest + highest) / 2, (highest - lowest) / 2);
    }

    private int ReadIndex(SubMesh subMesh, int index)
        => BinaryPrimitives.ReadUInt16LittleEndian(_indices.AsSpan(subMesh.FirstByte + index * sizeof(ushort)));

    private static void AddIndex(List<byte> indices, int index)
    {
        Span<byte> bytes = stackalloc byte[sizeof(ushort)];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, checked((ushort)index));
        indices.AddRange(bytes);
    }

    private static Vector3 ReadPosition(ReadOnlySpan<byte> bytes)
        => new(BinaryPrimitives.ReadSingleLittleEndian(bytes), BinaryPrimitives.ReadSingleLittleEndian(bytes[sizeof(float)..]), BinaryPrimitives.ReadSingleLittleEndian(bytes[(2 * sizeof(float))..]));

    private static void WritePosition(Span<byte> bytes, Vector3 position)
    {
        BinaryPrimitives.WriteSingleLittleEndian(bytes, position.X);
        BinaryPrimitives.WriteSingleLittleEndian(bytes[sizeof(float)..], position.Y);
        BinaryPrimitives.WriteSingleLittleEndian(bytes[(2 * sizeof(float))..], position.Z);
    }


    private static string ValueOf(string text, string property)
    {
        (int start, int end) = FindValue(text, property);
        return text[start..end].Trim();
    }

    private static string WithValue(string text, string property, string value)
    {
        (int start, int end) = FindValue(text, property);
        return $"{text[..start]} {value}{text[end..]}";
    }

    private static (int Start, int End) FindValue(string text, string property)
    {
        int start = IndexOf(text, $" {property}:") + property.Length + 2;
        return (start, text.IndexOf('\n', start));
    }

    private static string WithBlock(string text, string start, string end, string content)
    {
        int contentStart = IndexOf(text, start) + start.Length;
        return text[..contentStart] + content + text[text.IndexOf(end, contentStart, StringComparison.Ordinal)..];
    }

    private static int IndexOf(string text, string searched)
    {
        int index = text.IndexOf(searched, StringComparison.Ordinal);
        if (index < 0 || text.IndexOf(searched, index + 1, StringComparison.Ordinal) >= 0)
            throw new InvalidDataException($"A merged mesh should have one \"{searched.Trim()}\"");

        return index;
    }


    private readonly record struct Bounds(Vector3 Center, Vector3 Extent)
    {
        public string CenterText => TextOf(Center);
        public string ExtentText => TextOf(Extent);

        private static string TextOf(Vector3 vector)
            => string.Create(CultureInfo.InvariantCulture, $"{{x: {vector.X}, y: {vector.Y}, z: {vector.Z}}}");
    }

    private sealed record SubMesh(int FirstByte, int IndexCount, int Topology, int BaseVertex, int FirstVertex, int VertexCount)
    {
        public static SubMesh From(Match match)
            => new(Number(match, "firstByte"), Number(match, "indexCount"), Number(match, "topology"), Number(match, "baseVertex"), Number(match, "firstVertex"), Number(match, "vertexCount"));
    }

    private sealed record VertexChannel(int Stream, int Offset, VertexFormat Format, bool Exists)
    {
        public static VertexChannel From(Match match)
            => new(Number(match, "stream"), Number(match, "offset"), (VertexFormat)Number(match, "format"), Number(match, "dimension") != 0);
    }

    private enum VertexFormat
    {
        Float,
        Half
    }

    private static int Number(Match match, string group)
        => int.Parse(match.Groups[group].ValueSpan, CultureInfo.InvariantCulture);
}



/// <summary>Which submeshes of a merged mesh a renderer draws.</summary>
public readonly partial record struct StaticBatch(int FirstSubMesh, int SubMeshCount)
{
    private const string None = "  m_StaticBatchInfo:\n    firstSubMesh: 0\n    subMeshCount: 0\n  m_StaticBatchRoot: {fileID: 0}\n";

    [GeneratedRegex(@"  m_StaticBatchInfo:\n    firstSubMesh: (?<first>\d+)\n    subMeshCount: (?<count>\d+)\n  m_StaticBatchRoot: (?<root>.*)\n")]
    private static partial Regex Pattern { get; }


    /// <summary>Takes a renderer out of its batch, and returns null if it wasn't in one.</summary>
    public static StaticBatch? TakeFrom(YamlObject renderer)
    {
        Match match = Pattern.Match(renderer.Text);
        if (!match.Success)
            throw new InvalidDataException($"The {renderer.Class} {renderer.Id} has no static batch properties");

        StaticBatch batch = new(int.Parse(match.Groups["first"].ValueSpan, CultureInfo.InvariantCulture), int.Parse(match.Groups["count"].ValueSpan, CultureInfo.InvariantCulture));
        if (batch.SubMeshCount == 0)
            return null;

        if (match.Groups["root"].Value != AssetReference.None)
            throw new InvalidDataException($"The {renderer.Class} {renderer.Id} is merged relative to another object, which splitting merged meshes doesn't cover");

        renderer.Text = Pattern.Replace(renderer.Text, None);
        return batch;
    }
}