// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;

namespace VectorGen;

/// <summary>Builds cases and proves each one against the reference codec as it is built.</summary>
internal sealed class Builder
{
    private readonly Codec _codec;

    public Builder(Codec codec)
    {
        _codec = codec;
    }

    public Codec Codec => _codec;

    public static VInt Int(BigInteger value) => new(value);

    public static VInt Int(string value) => new(Big.Parse(value));

    public static VBits Bits(string hex) => new(Hex.Decode(hex));

    public static VDec Dec(int sign, string coefficient, int exponent) =>
        new(sign, Big.Parse(coefficient), exponent);

    public static VText Text(string text) => new(text);

    public static VMembers Members(params (string Name, V Value)[] members) =>
        new([.. members.Select(m => new KeyValuePair<string, V>(m.Name, m.Value))]);

    public static VItems Items(params V[] items) => new(items);

    public static string[] R(params string[] rules) => rules;

    /// <summary>A golden case: both wires (or one), each proved to write and read back.</summary>
    public Case Golden(
        string kind,
        string name,
        V value,
        string[] rules,
        string[]? groups = null,
        string? slot = null,
        bool msgpack = true,
        bool json = true,
        string? status = null,
        string? openPoint = null
    )
    {
        var id = $"{kind}.golden.{name}";
        var type = TypeRef.Parse(slot ?? kind);
        var expected = ValueJson.Canonical(value);
        string? mp = null;
        string? js = null;
        if (msgpack)
        {
            var bytes = _codec.WriteMsgPack(type, value);
            Expect(
                id,
                "msgpack read-back",
                expected,
                ValueJson.Canonical(_codec.ReadMsgPack(type, bytes))
            );
            mp = Hex.Encode(bytes);
        }

        if (json)
        {
            var text = _codec.WriteJson(type, value);
            Expect(
                id,
                "json read-back",
                expected,
                ValueJson.Canonical(_codec.ReadJson(type, Utf8.Strict.GetBytes(text)))
            );
            js = text;
        }

        return new Case
        {
            Id = id,
            Kind = kind,
            Slot = slot,
            Expect = "golden",
            Rules = rules,
            Groups = groups ?? [],
            Value = value,
            MsgPack = mp,
            Json = js,
            Status = status,
            OpenPoint = openPoint,
        };
    }

    /// <summary>A MessagePack refusal: the reference reader must refuse with exactly the stated reason.</summary>
    public Case RefuseMp(
        string kind,
        string name,
        string hex,
        string reason,
        string[] rules,
        string[]? groups = null,
        string? slot = null,
        string? status = null,
        string? openPoint = null
    )
    {
        var id = $"{kind}.refuse.{name}";
        ExpectRefusal(
            id,
            reason,
            () => _codec.ReadMsgPack(TypeRef.Parse(slot ?? kind), Hex.Decode(hex))
        );
        return new Case
        {
            Id = id,
            Kind = kind,
            Slot = slot,
            Expect = "refuse",
            Rules = rules,
            Groups = groups ?? [],
            Wire = "msgpack",
            Input = hex,
            Reason = reason,
            Status = status,
            OpenPoint = openPoint,
        };
    }

    /// <summary>A JSON refusal; <paramref name="text"/> is the exact input.</summary>
    public Case RefuseJs(
        string kind,
        string name,
        string text,
        string reason,
        string[] rules,
        string[]? groups = null,
        string? slot = null,
        string? status = null,
        string? openPoint = null
    )
    {
        var id = $"{kind}.refuse.{name}";
        ExpectRefusal(
            id,
            reason,
            () => _codec.ReadJson(TypeRef.Parse(slot ?? kind), Utf8.Strict.GetBytes(text))
        );
        return new Case
        {
            Id = id,
            Kind = kind,
            Slot = slot,
            Expect = "refuse",
            Rules = rules,
            Groups = groups ?? [],
            Wire = "json",
            Input = text,
            Reason = reason,
            Status = status,
            OpenPoint = openPoint,
        };
    }

    /// <summary>A JSON refusal whose input is not text (invalid UTF-8).</summary>
    public Case RefuseJsBytes(
        string kind,
        string name,
        string hex,
        string reason,
        string[] rules,
        string[]? groups = null
    )
    {
        var id = $"{kind}.refuse.{name}";
        ExpectRefusal(id, reason, () => _codec.ReadJson(TypeRef.Parse(kind), Hex.Decode(hex)));
        return new Case
        {
            Id = id,
            Kind = kind,
            Expect = "refuse",
            Rules = rules,
            Groups = groups ?? [],
            Wire = "json",
            InputHex = hex,
            Reason = reason,
        };
    }

    public Case WriteRefuse(
        string kind,
        string name,
        V value,
        string reason,
        string[] rules,
        string[]? groups = null,
        string? slot = null
    )
    {
        var id = $"{kind}.write-refuse.{name}";
        var type = TypeRef.Parse(slot ?? kind);
        ExpectRefusal(id + " (msgpack)", reason, () => _codec.WriteMsgPack(type, value));
        ExpectRefusal(id + " (json)", reason, () => _codec.WriteJson(type, value));
        return new Case
        {
            Id = id,
            Kind = kind,
            Slot = slot,
            Expect = "write-refuse",
            Rules = rules,
            Groups = groups ?? [],
            Value = value,
            Reason = reason,
        };
    }

    public Case WriteFold(
        string kind,
        string name,
        V value,
        V folded,
        string[] rules,
        string[]? groups = null
    )
    {
        var id = $"{kind}.write-fold.{name}";
        var type = TypeRef.Parse(kind);
        var bytes = _codec.WriteMsgPack(type, value);
        var text = _codec.WriteJson(type, value);
        Expect(
            id,
            "msgpack fold",
            ValueJson.Canonical(folded),
            ValueJson.Canonical(_codec.ReadMsgPack(type, bytes))
        );
        Expect(
            id,
            "json fold",
            ValueJson.Canonical(folded),
            ValueJson.Canonical(_codec.ReadJson(type, Utf8.Strict.GetBytes(text)))
        );
        return new Case
        {
            Id = id,
            Kind = kind,
            Expect = "write-fold",
            Rules = rules,
            Groups = groups ?? [],
            Value = value,
            FoldedValue = folded,
            MsgPack = Hex.Encode(bytes),
            Json = text,
        };
    }

    private static void Expect(string id, string what, string expected, string actual)
    {
        if (expected != actual)
        {
            throw new InvalidOperationException(
                $"{id}: {what} differs: expected {expected}, got {actual}"
            );
        }
    }

    private static void ExpectRefusal(string id, string reason, Action read)
    {
        try
        {
            read();
        }
        catch (Refusal refusal)
        {
            if (refusal.Reason != reason)
            {
                throw new InvalidOperationException(
                    $"{id}: expected refusal '{reason}', the reference codec refused '{refusal.Reason}'"
                );
            }

            return;
        }

        throw new InvalidOperationException(
            $"{id}: expected refusal '{reason}', the reference codec accepted the input"
        );
    }
}
