using System;
using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;

namespace CrabProjectGenerator;

/// <summary>The ids AssetRipper and Unity derive from names, so generated scripts can take the place of ripped ones.</summary>
public static class UnityIds
{
    public const long SourceScriptFileId = 11500000;

    private const string DllScriptPrefix = "s\0\0\0";


    public static string GuidOf(string text)
        => new Guid(MD5.HashData(Encoding.UTF8.GetBytes(text))).ToString("N");

    public static string SourceScriptGuidOf(string assemblyName, string typeNamespace, string typeName)
        => GuidOf(assemblyName + typeNamespace + typeName);

    public static string DllGuidOf(string assemblyName)
        => GuidOf(assemblyName);

    public static long DllScriptFileIdOf(string typeNamespace, string typeName)
        => BinaryPrimitives.ReadInt32LittleEndian(Md4HashOf(Encoding.UTF8.GetBytes(DllScriptPrefix + typeNamespace + typeName)));


    private static byte[] Md4HashOf(byte[] message)
    {
        const int BlockSize = 64;
        const int LengthSize = sizeof(ulong);
        const byte PaddingStart = 0x80;

        int paddedLength = (message.Length + 1 + LengthSize + BlockSize - 1) / BlockSize * BlockSize;
        byte[] padded = new byte[paddedLength];
        message.CopyTo(padded, 0);
        padded[message.Length] = PaddingStart;
        BinaryPrimitives.WriteUInt64LittleEndian(padded.AsSpan(paddedLength - LengthSize), (ulong)message.Length * 8);

        uint[] state = [0x67452301, 0xEFCDAB89, 0x98BADCFE, 0x10325476];
        for (int offset = 0; offset < paddedLength; offset += BlockSize)
            AddMd4Block(state, padded.AsSpan(offset, BlockSize));

        byte[] hash = new byte[state.Length * sizeof(uint)];
        for (int index = 0; index < state.Length; index++)
            BinaryPrimitives.WriteUInt32LittleEndian(hash.AsSpan(index * sizeof(uint)), state[index]);

        return hash;
    }

    private static void AddMd4Block(uint[] state, ReadOnlySpan<byte> block)
    {
        uint[] words = new uint[16];
        for (int index = 0; index < words.Length; index++)
            words[index] = BinaryPrimitives.ReadUInt32LittleEndian(block[(index * sizeof(uint))..]);

        (uint a, uint b, uint c, uint d) = (state[0], state[1], state[2], state[3]);
        AddRound([0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15], [3, 7, 11, 19], 0, (x, y, z) => (x & y) | (~x & z));
        AddRound([0, 4, 8, 12, 1, 5, 9, 13, 2, 6, 10, 14, 3, 7, 11, 15], [3, 5, 9, 13], 0x5A827999, (x, y, z) => (x & y) | (x & z) | (y & z));
        AddRound([0, 8, 4, 12, 2, 10, 6, 14, 1, 9, 5, 13, 3, 11, 7, 15], [3, 9, 11, 15], 0x6ED9EBA1, (x, y, z) => x ^ y ^ z);
        state[0] += a;
        state[1] += b;
        state[2] += c;
        state[3] += d;

        void AddRound(int[] wordOrder, int[] rotations, uint constant, Func<uint, uint, uint, uint> mix)
        {
            for (int step = 0; step < wordOrder.Length; step++)
            {
                uint mixed = BitOperations.RotateLeft(a + mix(b, c, d) + words[wordOrder[step]] + constant, rotations[step % rotations.Length]);
                (a, b, c, d) = (d, mixed, b, c);
            }
        }
    }
}