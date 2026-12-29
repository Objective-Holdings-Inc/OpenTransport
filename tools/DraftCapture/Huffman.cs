// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.IO;

namespace DraftCapture;

/// <summary>The HPACK/QPACK Huffman code (RFC 7541 Appendix B), decode only.</summary>
internal static class Huffman
{
    private const int END_OF_STRING = 256;

    private sealed class Node
    {
        internal Node? Zero { get; set; }
        internal Node? One { get; set; }
        internal int Symbol { get; set; } = -1;
    }

    private static readonly Node Root = BuildTree();

    private static Node BuildTree()
    {
        var root = new Node();
        for (var symbol = 0; symbol <= END_OF_STRING; symbol++)
        {
            var code = QpackTables.HuffmanCodes[symbol];
            var length = QpackTables.HuffmanLengths[symbol];
            var node = root;
            for (var bit = length - 1; bit >= 0; bit--)
            {
                var isOne = ((code >> bit) & 1) == 1;
                if (isOne)
                {
                    node = node.One ??= new Node();
                }
                else
                {
                    node = node.Zero ??= new Node();
                }
            }

            node.Symbol = symbol;
        }

        return root;
    }

    public static byte[] Decode(ReadOnlySpan<byte> input)
    {
        var output = new List<byte>(input.Length * 2);
        var node = Root;
        var bitsSinceSymbol = 0;
        var allOnes = true;
        foreach (var value in input)
        {
            for (var bit = 7; bit >= 0; bit--)
            {
                var isOne = ((value >> bit) & 1) == 1;
                node =
                    (isOne ? node.One : node.Zero)
                    ?? throw new InvalidDataException("Huffman input does not match any code.");
                bitsSinceSymbol++;
                allOnes &= isOne;
                if (node.Symbol < 0)
                {
                    continue;
                }

                if (node.Symbol == END_OF_STRING)
                {
                    throw new InvalidDataException("Huffman input contains the EOS symbol.");
                }

                output.Add((byte)node.Symbol);
                node = Root;
                bitsSinceSymbol = 0;
                allOnes = true;
            }
        }

        if (bitsSinceSymbol > 7 || !allOnes)
        {
            throw new InvalidDataException("Huffman input has invalid padding.");
        }

        return [.. output];
    }
}
