// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
// Independent cross-check of the vector texts with Java 21 (java.math, Float, Double).
// Input lines (tab separated, every field after the first two hex-encoded UTF-8):
//   id, kind, mode, token-hex, expected-hex     mode "read": the JSON number token and the verdict the case expects
//   id, "decimal128", "arith", op, mode, operands, expected      mode "arith": operands joined with ';'
// Output lines: id, verdict ("skip" or the verdict this program computed, in the same syntax as expected).
import java.io.*;
import java.math.*;
import java.nio.charset.StandardCharsets;
import java.nio.file.*;
import java.util.*;

public final class Check {
    static String dec(String hex) {
        byte[] b = new byte[hex.length() / 2];
        for (int i = 0; i < b.length; i++) b[i] = (byte) Integer.parseInt(hex.substring(2 * i, 2 * i + 2), 16);
        return new String(b, StandardCharsets.UTF_8);
    }

    static final Map<String, int[]> INT_BITS = new HashMap<>();
    static {
        INT_BITS.put("int8", new int[] {8, 1});
        INT_BITS.put("int16", new int[] {16, 1});
        INT_BITS.put("int32", new int[] {32, 1});
        INT_BITS.put("int64", new int[] {64, 1});
        INT_BITS.put("int128", new int[] {128, 1});
        INT_BITS.put("uint8", new int[] {8, 0});
        INT_BITS.put("uint16", new int[] {16, 0});
        INT_BITS.put("uint32", new int[] {32, 0});
        INT_BITS.put("uint64", new int[] {64, 0});
        INT_BITS.put("uint128", new int[] {128, 0});
        INT_BITS.put("duration", new int[] {64, 1});
    }
    static final Map<String, int[]> INT_MAX_TEXT = new HashMap<>();
    static {
        INT_MAX_TEXT.put("int8", new int[] {4});
        INT_MAX_TEXT.put("int16", new int[] {6});
        INT_MAX_TEXT.put("int32", new int[] {11});
        INT_MAX_TEXT.put("int64", new int[] {20});
        INT_MAX_TEXT.put("int128", new int[] {40});
        INT_MAX_TEXT.put("uint8", new int[] {3});
        INT_MAX_TEXT.put("uint16", new int[] {5});
        INT_MAX_TEXT.put("uint32", new int[] {10});
        INT_MAX_TEXT.put("uint64", new int[] {20});
        INT_MAX_TEXT.put("uint128", new int[] {39});
        INT_MAX_TEXT.put("duration", new int[] {20});
    }

    static String readInt(String kind, String token) {
        if (token.length() > INT_MAX_TEXT.get(kind)[0]) return "reason:too-long";
        BigInteger v;
        try {
            v = new BigInteger(token);
        } catch (NumberFormatException e) {
            return "skip";
        }
        if (!v.toString().equals(token)) return "reason:non-canonical-text";
        int[] spec = INT_BITS.get(kind);
        BigInteger min = spec[1] == 1 ? BigInteger.ONE.shiftLeft(spec[0] - 1).negate() : BigInteger.ZERO;
        BigInteger max = spec[1] == 1 ? BigInteger.ONE.shiftLeft(spec[0] - 1).subtract(BigInteger.ONE) : BigInteger.ONE.shiftLeft(spec[0]).subtract(BigInteger.ONE);
        if (v.compareTo(min) < 0 || v.compareTo(max) > 0) return "reason:range";
        return "int:" + v;
    }

    static String readDecimal(String kind, String token) {
        int digits = kind.equals("decimal32") ? 7 : kind.equals("decimal64") ? 16 : 34;
        int qmin = kind.equals("decimal32") ? -101 : kind.equals("decimal64") ? -398 : -6176;
        int qmax = kind.equals("decimal32") ? 90 : kind.equals("decimal64") ? 369 : 6111;
        int bound = kind.equals("decimal32") ? 15 : kind.equals("decimal64") ? 24 : 42;
        if (token.length() > bound) return "reason:too-long";
        BigDecimal v;
        try {
            v = new BigDecimal(token);
        } catch (NumberFormatException e) {
            return "skip";
        }
        if (token.startsWith("+") || token.matches("-?0[0-9].*")) return "skip";
        BigInteger unscaled = v.unscaledValue().abs();
        int q = -v.scale();
        if ((unscaled.signum() == 0 ? 0 : unscaled.toString().length()) > digits || q < qmin || q > qmax) return "reason:range";
        if (token.startsWith("-") && unscaled.signum() == 0) return "reason:negative-zero";
        if (!v.toString().equals(token)) return "reason:non-canonical-text";
        return "dec:" + (v.signum() < 0 ? 1 : 0) + "," + unscaled + "," + q;
    }

    /** The digits and decimal point position n of Java's shortest text (x = 0.d1..dk * 10^n). */
    static String[] shortest(String javaText) {
        String t = javaText.startsWith("-") ? javaText.substring(1) : javaText;
        int e = 0;
        int idx = t.indexOf('E');
        if (idx >= 0) {
            e = Integer.parseInt(t.substring(idx + 1));
            t = t.substring(0, idx);
        }
        int dot = t.indexOf('.');
        String intPart = dot < 0 ? t : t.substring(0, dot);
        String frac = dot < 0 ? "" : t.substring(dot + 1);
        String all = intPart + frac;
        int point = intPart.length() + e;
        int lead = 0;
        while (lead < all.length() - 1 && all.charAt(lead) == '0') lead++;
        all = all.substring(lead);
        point -= lead;
        int end = all.length();
        while (end > 1 && all.charAt(end - 1) == '0') end--;
        all = all.substring(0, end);
        return new String[] {all, Integer.toString(point)};
    }

    static String layout(String digits, int n) {
        int k = digits.length();
        if (k <= n && n <= 21) return digits + "0".repeat(n - k);
        if (0 < n && n <= 21) return digits.substring(0, n) + "." + digits.substring(n);
        if (-6 < n && n <= 0) return "0." + "0".repeat(-n) + digits;
        String m = k > 1 ? digits.charAt(0) + "." + digits.substring(1) : digits;
        int ex = n - 1;
        return m + "e" + (ex < 0 ? "-" : "+") + Math.abs(ex);
    }

    /** The shortest digits that parse back to the value: the least precision whose correctly rounded decimal round-trips
     *  (Double.toString and Float.toString always print at least two digits, so they are not used). */
    static String shortestText(BigDecimal exact, boolean isFloat, double target) {
        for (int digits = 1; digits <= 20; digits++) {
            BigDecimal rounded = exact.round(new MathContext(digits, RoundingMode.HALF_EVEN));
            boolean same = isFloat ? Float.parseFloat(rounded.toString()) == (float) target : Double.parseDouble(rounded.toString()) == target;
            if (same) {
                String[] s = shortest(rounded.stripTrailingZeros().toString().replace("E+", "E"));
                return layout(s[0], Integer.parseInt(s[1]));
            }
        }
        throw new IllegalStateException("no shortest text");
    }

    static String text64(double x) {
        if (x == 0) return (Double.doubleToRawLongBits(x) < 0) ? "-0" : "0";
        return (x < 0 ? "-" : "") + shortestText(new BigDecimal(Math.abs(x)), false, Math.abs(x));
    }

    static String text32(float x) {
        if (x == 0) return (Float.floatToRawIntBits(x) < 0) ? "-0" : "0";
        return (x < 0 ? "-" : "") + shortestText(new BigDecimal((double) Math.abs(x)), true, Math.abs(x));
    }

    static String readFloat(String kind, String token) {
        int bound = kind.equals("binary16") ? 11 : kind.equals("binary32") ? 22 : 25;
        if (token.length() > bound) return "reason:too-long";
        if (kind.equals("binary64")) {
            double d;
            try {
                d = Double.parseDouble(token);
            } catch (NumberFormatException e) {
                return "skip";
            }
            if (Double.isInfinite(d) || Double.isNaN(d)) return "reason:range";
            if (!text64(d).equals(token)) return "reason:non-canonical-text";
            return "bits:" + String.format("%016x", Double.doubleToRawLongBits(d));
        }
        if (kind.equals("binary32")) {
            float f;
            try {
                f = Float.parseFloat(token);
            } catch (NumberFormatException e) {
                return "skip";
            }
            if (Float.isInfinite(f) || Float.isNaN(f)) return "reason:range";
            if (!text32(f).equals(token)) return "reason:non-canonical-text";
            return "bits:" + String.format("%08x", Float.floatToRawIntBits(f));
        }
        // binary16: the value only (Java has no shortest text for half precision)
        float f;
        try {
            f = Float.parseFloat(token);
        } catch (NumberFormatException e) {
            return "skip";
        }
        short h = Float.floatToFloat16(f);
        if ((h & 0x7c00) == 0x7c00) return "reason:range";
        return "value:" + String.format("%04x", h & 0xffff);
    }

    static BigDecimal ofDatum(String s) {
        String[] p = s.substring(4).split(",");
        BigInteger c = new BigInteger(p[1]);
        if (p[0].equals("1")) c = c.negate();
        return new BigDecimal(c, -Integer.parseInt(p[2]));
    }

    static String datum(BigDecimal v) {
        return "dec:" + (v.signum() < 0 ? 1 : 0) + "," + v.unscaledValue().abs() + "," + (-v.scale());
    }

    static final int D_DIGITS = 34, D_QMIN = -6176, D_QMAX = 6111;

    /** Checks and normalises a result the way a decimal128 can hold it, or returns a reason. */
    static String finish(BigDecimal exact, BigDecimal rounded) {
        if (exact.signum() != 0 && exact.precision() - exact.scale() - 1 > D_QMAX + D_DIGITS - 1) return "reason:non-finite";
        if (exact.compareTo(rounded) != 0) return "reason:range";
        if (rounded.precision() > D_DIGITS) return "reason:range";
        int q = -rounded.scale();
        BigInteger c = rounded.unscaledValue().abs();
        int adjusted = q + (c.signum() == 0 ? 1 : c.toString().length()) - 1;
        if (adjusted > D_QMAX + D_DIGITS - 1) return "reason:non-finite";
        if (q > D_QMAX) {
            BigInteger scaled = c.multiply(BigInteger.TEN.pow(q - D_QMAX));
            if (scaled.compareTo(BigInteger.TEN.pow(D_DIGITS)) >= 0) return "reason:non-finite";
            return datum(new BigDecimal(rounded.signum() < 0 ? scaled.negate() : scaled, -D_QMAX));
        }
        if (q < D_QMIN) return "reason:range";
        return datum(rounded);
    }

    /** An exact conversion keeps the datum (sign, coefficient, exponent) or fails: the digits, exponent range and bit width decide. */
    static String convert(String fromTo, String operand) {
        String[] ft = fromTo.split(">");
        if (operand.startsWith("int:")) {
            BigInteger n = new BigInteger(operand.substring(4));
            if (n.abs().toString().length() > 34) return "reason:range";
            return "dec:" + (n.signum() < 0 ? 1 : 0) + "," + n.abs() + ",0";
        }
        BigDecimal v = ofDatum(operand);
        int digits = v.unscaledValue().signum() == 0 ? 0 : v.unscaledValue().abs().toString().length();
        int q = -v.scale();
        switch (ft[1]) {
            case "decimal64":
                return digits > 16 || q < -398 || q > 369 ? "reason:range" : operand;
            case "decimal32":
                return digits > 7 || q < -101 || q > 90 ? "reason:range" : operand;
            case "fixed96":
                return v.unscaledValue().abs().bitLength() > 96 || q > 0 || q < -28 ? "reason:range" : operand;
            default:
                return operand;
        }
    }

    static RoundingMode mode(String m) {
        switch (m) {
            case "ToEven": return RoundingMode.HALF_EVEN;
            case "AwayFromZero": return RoundingMode.HALF_UP;
            case "ToZero": return RoundingMode.DOWN;
            case "ToPositiveInfinity": return RoundingMode.CEILING;
            default: return RoundingMode.FLOOR;
        }
    }

    static String arith(String op, String mode, String operands) {
        String[] ops = operands.split(";");
        MathContext mc = MathContext.DECIMAL128;
        try {
            switch (op) {
                case "add": { BigDecimal a = ofDatum(ops[0]), b = ofDatum(ops[1]); return finish(a.add(b), a.add(b, mc)); }
                case "subtract": { BigDecimal a = ofDatum(ops[0]), b = ofDatum(ops[1]); return finish(a.subtract(b), a.subtract(b, mc)); }
                case "multiply": { BigDecimal a = ofDatum(ops[0]), b = ofDatum(ops[1]); return finish(a.multiply(b), a.multiply(b, mc)); }
                case "compare": return "int:" + ofDatum(ops[0]).compareTo(ofDatum(ops[1]));
                case "convert": return convert(mode, ops[0]);
                case "divide": {
                    BigDecimal a = ofDatum(ops[0]), b = ofDatum(ops[1]), qn = ofDatum(ops[2]);
                    if (b.signum() == 0) return "reason:non-finite";
                    BigDecimal r = a.divide(b, qn.scale(), mode(mode));
                    return finish(r, r);
                }
                case "quantize": {
                    BigDecimal a = ofDatum(ops[0]), qn = ofDatum(ops[1]);
                    BigDecimal r = a.setScale(qn.scale(), mode(mode));
                    return finish(r, r);
                }
                case "round": {
                    BigDecimal a = ofDatum(ops[0]);
                    int digits = Integer.parseInt(ops[1].substring(4));
                    BigDecimal r = a.scale() > digits ? a.setScale(digits, mode(mode)) : a;
                    return finish(r, r);
                }
                default: return "skip";
            }
        } catch (ArithmeticException e) {
            return "reason:non-finite";
        }
    }

    public static void main(String[] args) throws IOException {
        List<String> out = new ArrayList<>();
        for (String line : Files.readAllLines(Path.of(args[0]), StandardCharsets.UTF_8)) {
            if (line.isEmpty()) continue;
            String[] f = line.split("\t", -1);
            String id = f[0], kind = f[1], mode = f[2];
            String verdict = "skip";
            try {
                if (mode.equals("read")) {
                    String token = dec(f[3]);
                    if (INT_BITS.containsKey(kind)) verdict = readInt(kind, token);
                    else if (kind.startsWith("decimal")) verdict = readDecimal(kind, token);
                    else if (kind.equals("binary16") || kind.equals("binary32") || kind.equals("binary64")) verdict = readFloat(kind, token);
                } else if (mode.equals("arith")) {
                    verdict = arith(dec(f[3]), dec(f[4]), dec(f[5]));
                }
            } catch (RuntimeException e) {
                verdict = "error:" + e;
            }
            out.add(id + "\t" + verdict);
        }
        Files.write(Path.of(args[1]), out, StandardCharsets.UTF_8);
    }
}
