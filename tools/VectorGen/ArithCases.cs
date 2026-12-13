// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;

namespace VectorGen;

/// <summary>decimal-arith.json: exact conversions and arithmetic on decimal128 data.</summary>
internal static class ArithCases
{
    private static readonly string[] Rules = ["OT-WIRE-700"];
    private static readonly Codec Reader = new(new Catalog([]));

    public static List<Case> Build()
    {
        var cases = new List<Case>();
        Arithmetic(cases);
        Conversions(cases);
        return cases;
    }

    private static VDec P(string text) =>
        (VDec)Reader.ReadJson(new KindRef("decimal128"), Encoding.UTF8.GetBytes(text));

    private static string Text(V v) => DecimalFormat.Text((VDec)v);

    private static Case Golden(
        string name,
        string op,
        V[] operands,
        string expected,
        string? mode = null,
        string? from = null,
        string? to = null
    )
    {
        var result = Evaluate(op, operands, mode, from, to);
        var text = result is VInt i ? Big.Str(i.Value) : Text(result);
        if (text != expected)
        {
            throw new System.InvalidOperationException(
                $"decimal128.golden.{name}: the reference gives {text}, the table says {expected}"
            );
        }

        return new Case
        {
            Id = $"decimal128.golden.{name}",
            Kind = "decimal128",
            Expect = "golden",
            Rules = Rules,
            Arith = new Arithmetic
            {
                Op = op,
                Operands = operands,
                Mode = mode,
                From = from,
                To = to,
                Result = result,
            },
        };
    }

    private static Case Refuse(
        string name,
        string op,
        V[] operands,
        string reason,
        string? mode = null,
        string? from = null,
        string? to = null
    )
    {
        try
        {
            Evaluate(op, operands, mode, from, to);
        }
        catch (Refusal refusal) when (refusal.Reason == reason)
        {
            return new Case
            {
                Id = $"decimal128.write-refuse.{name}",
                Kind = "decimal128",
                Expect = "write-refuse",
                Rules = Rules,
                Reason = reason,
                Arith = new Arithmetic
                {
                    Op = op,
                    Operands = operands,
                    Mode = mode,
                    From = from,
                    To = to,
                },
            };
        }
        catch (Refusal refusal)
        {
            throw new System.InvalidOperationException(
                $"{name}: expected {reason}, the reference refused {refusal.Reason}"
            );
        }

        throw new System.InvalidOperationException(
            $"{name}: expected refusal {reason}, the reference computed a result"
        );
    }

    /// <summary>The result of an operation; conversions and compare follow decimal.md section 4.</summary>
    public static V Evaluate(
        string op,
        IReadOnlyList<V> operands,
        string? mode,
        string? from,
        string? to
    )
    {
        VDec A(int i) => (VDec)operands[i];
        switch (op)
        {
            case "add":
                return Arith.Add(A(0), A(1));
            case "subtract":
                return Arith.Subtract(A(0), A(1));
            case "multiply":
                return Arith.Multiply(A(0), A(1));
            case "divide":
                return Arith.Divide(A(0), A(1), A(2).Exponent, mode!);
            case "quantize":
                return Arith.Quantize(A(0), A(1).Exponent, mode!);
            case "round":
                return Arith.Round(A(0), (int)((VInt)operands[1]).Value, mode!);
            case "compare":
                return new VInt(Arith.Compare(A(0), A(1)));
            default:
                return Convert(from!, to!, operands[0]);
        }
    }

    private static VDec Convert(string from, string to, V operand)
    {
        if (operand is VInt n)
        {
            var c = BigInteger.Abs(n.Value);
            return Big.Digits(c) > 34
                ? throw new Refusal("range")
                : new VDec(n.Value.Sign < 0 ? 1 : 0, c, 0);
        }

        var d = (VDec)operand;
        switch (to)
        {
            case "decimal128":
                return d;
            case "decimal64" or "decimal32":
                var format = DecimalFormat.ForKind(to);
                return
                    d.Coefficient >= format.CoefficientLimit
                    || d.Exponent < format.MinExponent
                    || d.Exponent > format.MaxExponent
                    ? throw new Refusal("range")
                    : d;
            default: // fixed96: a 96-bit coefficient and a scale of 0 to 28
                return d.Coefficient >= Big.Pow2(96) || d.Exponent > 0 || d.Exponent < -28
                    ? throw new Refusal("range")
                    : d;
        }
    }

    private static void Arithmetic(List<Case> cases)
    {
        var even = "ToEven";
        (string Name, string Op, string A, string B, string Expected)[] simple =
        [
            ("add-cohort-takes-smaller-exponent", "add", "1.50", "1.5", "3.00"),
            ("add-zeros", "add", "0.00", "0", "0.00"),
            ("add-negative", "add", "-1.5", "0.25", "-1.25"),
            ("add-to-zero", "add", "1.5", "-1.5", "0.0"),
            ("add-exponent-gap", "add", "1E+10", "1", "10000000001"),
            (
                "add-thirty-four-digits",
                "add",
                "9999999999999999999999999999999998",
                "1",
                "9999999999999999999999999999999999"
            ),
            ("add-exponent-keeps-two-digits", "add", "5E+33", "5E+33", "1.0E+34"),
            (
                "add-max-value-and-zero",
                "add",
                "9.999999999999999999999999999999999E+6144",
                "0",
                "9.999999999999999999999999999999999E+6144"
            ),
            ("add-money", "add", "1234567.89", "0.11", "1234568.00"),
            ("add-two-negatives", "add", "-0.1", "-0.2", "-0.3"),
            (
                "add-thirty-four-digit-fraction",
                "add",
                "3.141592653589793238462643383279503",
                "1",
                "4.141592653589793238462643383279503"
            ),
            ("add-min-subnormal", "add", "1E-6176", "1E-6176", "2E-6176"),
            ("subtract-same-value-other-cohort", "subtract", "1.5", "1.50", "0.00"),
            ("subtract-money", "subtract", "10", "0.01", "9.99"),
            ("subtract-below-zero", "subtract", "0.1", "0.3", "-0.2"),
            (
                "subtract-max-value-from-itself",
                "subtract",
                "9.999999999999999999999999999999999E+6144",
                "9.999999999999999999999999999999999E+6144",
                "0E+6111"
            ),
            ("subtract-exponent-gap", "subtract", "1E+3", "1", "999"),
            ("subtract-from-zero", "subtract", "0", "1.5", "-1.5"),
            ("subtract-cents", "subtract", "100.00", "0.01", "99.99"),
            (
                "subtract-thirty-four-digits",
                "subtract",
                "9999999999999999999999999999999999",
                "1",
                "9999999999999999999999999999999998"
            ),
            ("multiply-keeps-sum-of-exponents", "multiply", "1.10", "3", "3.30"),
            ("multiply-two-places-each", "multiply", "1.00", "1.00", "1.0000"),
            ("multiply-negative", "multiply", "-2", "3.5", "-7.0"),
            ("multiply-fractions", "multiply", "0.1", "0.1", "0.01"),
            (
                "multiply-large-coefficient",
                "multiply",
                "12345678901234567",
                "2",
                "24691357802469134"
            ),
            ("multiply-by-zero", "multiply", "0", "5", "0"),
            ("multiply-tiny-exponents", "multiply", "1E-3000", "1E-3000", "1E-6000"),
            (
                "multiply-to-ten-pow-34",
                "multiply",
                "100000000000000000",
                "100000000000000000",
                "1.000000000000000000000000000000000E+34"
            ),
            ("multiply-decimal-places", "multiply", "1.5", "1.5", "2.25"),
            ("multiply-two-negatives", "multiply", "-1", "-1", "1"),
            ("multiply-large-exponents", "multiply", "1E+3000", "1E+3000", "1E+6000"),
            (
                "multiply-thirty-two-nines",
                "multiply",
                "99999999999999999999999999999999",
                "10",
                "999999999999999999999999999999990"
            ),
        ];
        foreach (var (name, op, a, b, expected) in simple)
        {
            cases.Add(Golden(name, op, [P(a), P(b)], expected));
        }

        (string Name, string A, string B, string Quantum, string Mode, string Expected)[] divide =
        [
            ("divide-ten-by-four", "10", "4", "0.01", even, "2.50"),
            ("divide-one-third", "1", "3", "0.0001", even, "0.3333"),
            ("divide-two-thirds", "2", "3", "0.0001", even, "0.6667"),
            ("divide-tie-to-even", "1", "8", "0.01", even, "0.12"),
            ("divide-tie-away-from-zero", "1", "8", "0.01", "AwayFromZero", "0.13"),
            ("divide-tie-toward-zero", "1", "8", "0.01", "ToZero", "0.12"),
            ("divide-tie-toward-positive-infinity", "1", "8", "0.01", "ToPositiveInfinity", "0.13"),
            (
                "divide-negative-toward-negative-infinity",
                "-1",
                "8",
                "0.01",
                "ToNegativeInfinity",
                "-0.13"
            ),
            ("divide-negative-tie-to-even", "-1", "8", "0.01", even, "-0.12"),
            ("divide-exact-three-places", "1", "8", "0.001", even, "0.125"),
            ("divide-to-integer-even-down", "5", "2", "1", even, "2"),
            ("divide-to-integer-even-up", "7", "2", "1", even, "4"),
            ("divide-hundred-by-three", "100", "3", "0.01", even, "33.33"),
            ("divide-by-million", "1", "1000000", "0.000001", even, "0.000001"),
        ];
        foreach (var (name, a, b, quantum, mode, expected) in divide)
        {
            cases.Add(Golden(name, "divide", [P(a), P(b), P(quantum)], expected, mode));
        }

        cases.Add(Golden("round-half-even-two-to-up", "round", [P("2.5"), new VInt(0)], "2", even));
        cases.Add(Golden("round-half-away", "round", [P("2.5"), new VInt(0)], "3", "AwayFromZero"));
        cases.Add(Golden("round-two-places", "round", [P("1.2345"), new VInt(2)], "1.23", even));
        cases.Add(Golden("round-never-extends", "round", [P("1.5"), new VInt(4)], "1.5", even));
        cases.Add(
            Golden("quantize-two-places", "quantize", [P("1.2345"), P("0.01")], "1.23", even)
        );
        cases.Add(
            Golden(
                "quantize-extends-with-zeros",
                "quantize",
                [P("1.5"), P("0.0001")],
                "1.5000",
                even
            )
        );
        cases.Add(
            Golden(
                "quantize-half-away",
                "quantize",
                [P("0.005"), P("0.01")],
                "0.01",
                "AwayFromZero"
            )
        );
        cases.Add(
            Golden(
                "quantize-to-positive-exponent",
                "quantize",
                [P("1234.5678"), P("1E+2")],
                "1.2E+3",
                even
            )
        );
        cases.Add(
            Golden("quantize-carries-to-hundred", "quantize", [P("99.5"), P("1")], "100", even)
        );
        cases.Add(
            Golden("quantize-ceiling", "quantize", [P("0.4"), P("1")], "1", "ToPositiveInfinity")
        );
        cases.Add(Golden("compare-cohort-members-equal", "compare", [P("1.50"), P("1.5")], "0"));
        cases.Add(Golden("compare-less", "compare", [P("1"), P("2")], "-1"));
        cases.Add(Golden("compare-negative-greater", "compare", [P("-1"), P("-2")], "1"));
        cases.Add(Golden("compare-zero-cohort", "compare", [P("0.00"), P("0")], "0"));

        // refusals: inexact results, overflow, underflow, division by zero
        cases.Add(Refuse("add-inexact-at-34-digits", "add", [P("1E+33"), P("0.5")], "range"));
        cases.Add(
            Refuse(
                "add-inexact-35-digits",
                "add",
                [P("9999999999999999999999999999999999"), P("0.5")],
                "range"
            )
        );
        cases.Add(
            Refuse(
                "add-overflow",
                "add",
                [
                    P("9.999999999999999999999999999999999E+6144"),
                    P("9.999999999999999999999999999999999E+6144"),
                ],
                "non-finite"
            )
        );
        cases.Add(Refuse("subtract-inexact", "subtract", [P("1E+34"), P("0.5")], "range"));
        cases.Add(
            Refuse(
                "multiply-inexact",
                "multiply",
                [P("9999999999999999999999999999999999"), P("9")],
                "range"
            )
        );
        cases.Add(
            Refuse(
                "multiply-overflow",
                "multiply",
                [P("9.999999999999999999999999999999999E+6144"), P("10")],
                "non-finite"
            )
        );
        cases.Add(Refuse("multiply-underflow", "multiply", [P("1E-6176"), P("0.1")], "range"));
        cases.Add(
            Refuse("divide-by-zero", "divide", [P("1"), P("0"), P("0.01")], "non-finite", even)
        );
        cases.Add(
            Refuse("divide-zero-by-zero", "divide", [P("0"), P("0"), P("0.01")], "non-finite", even)
        );
        cases.Add(
            Refuse(
                "divide-negative-by-zero",
                "divide",
                [P("-1"), P("0"), P("0.01")],
                "non-finite",
                even
            )
        );
        cases.Add(
            Refuse(
                "divide-quotient-too-wide",
                "divide",
                [P("1E+30"), P("3"), P("1E-10")],
                "range",
                even
            )
        );
        cases.Add(
            Refuse(
                "quantize-coefficient-too-wide",
                "quantize",
                [P("1E+30"), P("1E-10")],
                "range",
                even
            )
        );
    }

    private static void Conversions(List<Case> cases)
    {
        void G(string name, string from, string to, V operand, string expected) =>
            cases.Add(Golden(name, "convert", [operand], expected, null, from, to));
        void R(string name, string from, string to, V operand) =>
            cases.Add(Refuse(name, "convert", [operand], "range", null, from, to));

        G("to-decimal64-simple", "decimal128", "decimal64", P("1.5"), "1.5");
        G(
            "to-decimal64-sixteen-digits",
            "decimal128",
            "decimal64",
            P("9999999999999999"),
            "9999999999999999"
        );
        G("to-decimal64-max-exponent", "decimal128", "decimal64", P("1E+369"), "1E+369");
        G("to-decimal64-min-exponent", "decimal128", "decimal64", P("1E-398"), "1E-398");
        G("to-decimal32-cohort-kept", "decimal128", "decimal32", P("1.50"), "1.50");
        G("to-decimal32-seven-digits", "decimal128", "decimal32", P("9999999"), "9999999");
        G("to-decimal32-min-exponent", "decimal128", "decimal32", P("1E-101"), "1E-101");
        G("from-decimal64-simple", "decimal64", "decimal128", new VDec(0, 15, -1), "1.5");
        G(
            "from-decimal64-max-value",
            "decimal64",
            "decimal128",
            new VDec(0, Big.Parse("9999999999999999"), 369),
            "9.999999999999999E+384"
        );
        G("from-decimal64-min-value", "decimal64", "decimal128", new VDec(0, 1, -398), "1E-398");
        G("from-decimal32-cohort-kept", "decimal32", "decimal128", new VDec(0, 150, -2), "1.50");
        G(
            "from-decimal32-max-value",
            "decimal32",
            "decimal128",
            new VDec(0, 9999999, 90),
            "9.999999E+96"
        );
        G("to-fixed96-cohort-kept", "decimal128", "fixed96", P("1.50"), "1.50");
        G(
            "to-fixed96-max-coefficient",
            "decimal128",
            "fixed96",
            P("79228162514264337593543950335"),
            "79228162514264337593543950335"
        );
        G(
            "to-fixed96-min-value",
            "decimal128",
            "fixed96",
            P("-79228162514264337593543950335"),
            "-79228162514264337593543950335"
        );
        G("to-fixed96-scale-28", "decimal128", "fixed96", P("1E-28"), "1E-28");
        G("to-fixed96-negative", "decimal128", "fixed96", P("-123.45"), "-123.45");
        G(
            "from-fixed96-max-coefficient",
            "fixed96",
            "decimal128",
            new VDec(0, Big.Parse("79228162514264337593543950335"), 0),
            "79228162514264337593543950335"
        );
        G("from-fixed96-scale-28", "fixed96", "decimal128", new VDec(0, 1, -28), "1E-28");
        G("from-fixed96-zero", "fixed96", "decimal128", new VDec(0, 0, 0), "0");
        G("from-fixed96-negative-zero", "fixed96", "decimal128", new VDec(1, 0, 0), "-0");
        G(
            "from-fixed96-min-value",
            "fixed96",
            "decimal128",
            new VDec(1, Big.Parse("79228162514264337593543950335"), 0),
            "-79228162514264337593543950335"
        );
        G("from-fixed96-cohort-kept", "fixed96", "decimal128", new VDec(0, 150, -2), "1.50");
        G("from-int128-zero", "int128", "decimal128", new VInt(0), "0");
        G(
            "from-int128-thirty-four-digits",
            "int128",
            "decimal128",
            new VInt(Big.Pow10(34) - 1),
            "9999999999999999999999999999999999"
        );
        G(
            "from-int128-negative-thirty-four-digits",
            "int128",
            "decimal128",
            new VInt(-(Big.Pow10(34) - 1)),
            "-9999999999999999999999999999999999"
        );
        G(
            "from-uint64-max",
            "uint64",
            "decimal128",
            new VInt(ulong.MaxValue),
            "18446744073709551615"
        );
        G("from-uint64-zero", "uint64", "decimal128", new VInt(0), "0");

        R("to-decimal64-seventeen-digits", "decimal128", "decimal64", P("12345678901234567"));
        R("to-decimal64-exponent-too-high", "decimal128", "decimal64", P("1E+370"));
        R("to-decimal64-exponent-too-low", "decimal128", "decimal64", P("1E-399"));
        R(
            "to-decimal64-thirty-four-digits",
            "decimal128",
            "decimal64",
            P("1234567890123456789012345678901234")
        );
        R("to-decimal32-eight-digits", "decimal128", "decimal32", P("12345678"));
        R("to-decimal32-exponent-too-high", "decimal128", "decimal32", P("1E+91"));
        R("to-decimal32-exponent-too-low", "decimal128", "decimal32", P("1E-102"));
        R("to-decimal32-ten-digits", "decimal128", "decimal32", P("1234567890"));
        R("to-fixed96-positive-exponent", "decimal128", "fixed96", P("1E+3"));
        R("to-fixed96-scale-29", "decimal128", "fixed96", P("1E-29"));
        R(
            "to-fixed96-coefficient-2-pow-96",
            "decimal128",
            "fixed96",
            P("79228162514264337593543950336")
        );
        R(
            "to-fixed96-coefficient-ten-pow-29",
            "decimal128",
            "fixed96",
            P("100000000000000000000000000000")
        );
        R(
            "to-fixed96-negative-coefficient-2-pow-96",
            "decimal128",
            "fixed96",
            P("-79228162514264337593543950336")
        );
        R("from-int128-ten-pow-34", "int128", "decimal128", new VInt(Big.Pow10(34)));
        R("from-int128-maximum", "int128", "decimal128", new VInt(Big.Pow2(127) - 1));
        R("from-int128-minimum", "int128", "decimal128", new VInt(-Big.Pow2(127)));
        R("from-int128-negative-ten-pow-34", "int128", "decimal128", new VInt(-Big.Pow10(34)));
        R("from-int128-ten-pow-35", "int128", "decimal128", new VInt(Big.Pow10(35)));
    }
}
