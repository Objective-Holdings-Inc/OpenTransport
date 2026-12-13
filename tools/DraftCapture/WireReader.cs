// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace DraftCapture;

/// <summary>Buffered reader over a QUIC stream that knows varints and exact-length reads.</summary>
internal sealed class WireReader(Stream stream)
{
    private readonly byte[] _buffer = new byte[16 * 1024];
    private int _start;
    private int _end;

    public async ValueTask<bool> EnsureAsync(int count, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, _buffer.Length);

        while (_end - _start < count)
        {
            if (_buffer.Length - _end < count - (_end - _start))
            {
                Buffer.BlockCopy(_buffer, _start, _buffer, 0, _end - _start);
                _end -= _start;
                _start = 0;
            }

            var read = await stream
                .ReadAsync(_buffer.AsMemory(_end), cancellationToken)
                .ConfigureAwait(false);
            if (read == 0)
            {
                return false;
            }

            _end += read;
        }

        return true;
    }

    /// <summary>Reads one varint; null when the stream ended cleanly before its first byte.</summary>
    public async ValueTask<long?> ReadVarIntAsync(CancellationToken cancellationToken)
    {
        if (!await EnsureAsync(1, cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        var length = Varint.LengthFromFirstByte(_buffer[_start]);
        if (!await EnsureAsync(length, cancellationToken).ConfigureAwait(false))
        {
            throw new EndOfStreamException("Stream ended inside a variable-length integer.");
        }

        Varint.TryRead(_buffer.AsSpan(_start, length), out var value, out var consumed);
        _start += consumed;
        return value;
    }

    public async ValueTask<byte[]> ReadExactAsync(int count, CancellationToken cancellationToken)
    {
        var result = new byte[count];
        var filled = 0;
        while (filled < count)
        {
            if (_start == _end && !await EnsureAsync(1, cancellationToken).ConfigureAwait(false))
            {
                throw new EndOfStreamException($"Stream ended after {filled} of {count} bytes.");
            }

            var take = Math.Min(count - filled, _end - _start);
            Buffer.BlockCopy(_buffer, _start, result, filled, take);
            _start += take;
            filled += take;
        }

        return result;
    }

    /// <summary>Reads whatever is available up to <paramref name="max"/> bytes; empty at end of stream.</summary>
    public async ValueTask<byte[]> ReadSomeAsync(int max, CancellationToken cancellationToken)
    {
        if (_start == _end && !await EnsureAsync(1, cancellationToken).ConfigureAwait(false))
        {
            return [];
        }

        var take = Math.Min(max, _end - _start);
        var result = _buffer.AsSpan(_start, take).ToArray();
        _start += take;
        return result;
    }
}
