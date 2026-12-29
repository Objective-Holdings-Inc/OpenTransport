// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
// Independent cross-check of the vector texts with Node.js (BigInt, Number, JSON, Buffer, TextDecoder).
// Input lines (tab separated, fields after the first two hex-encoded UTF-8): id, kind, mode, then fields of the mode.
//   mode "read": token, expected      the JSON number token and the verdict the case expects
//   mode "string": jsonbytes          a JSON text for the string kind: the verdict is the decoded string or a reason
//   mode "base64": text               a base64 text for the bytes kind
//   mode "uri": text                  the text of a uri: the verdict is "uri:ok" or a reason (number-text.md section 9)
// Output lines: id, verdict ("skip" or the verdict computed here).
import { readFileSync, writeFileSync } from "node:fs";

const hex = (s) => Buffer.from(s, "hex").toString("utf8");
const INT = {
  int8: [8n, true], int16: [16n, true], int32: [32n, true], int64: [64n, true], int128: [128n, true],
  uint8: [8n, false], uint16: [16n, false], uint32: [32n, false], uint64: [64n, false], uint128: [128n, false],
  duration: [64n, true],
};
const MAX_TEXT = { int8: 4, int16: 6, int32: 11, int64: 20, int128: 40, uint8: 3, uint16: 5, uint32: 10, uint64: 20, uint128: 39, duration: 20 };

function readInt(kind, token) {
  if (token.length > MAX_TEXT[kind]) return "reason:too-long";
  if (!/^-?[0-9]+$/.test(token)) return "skip";
  const v = BigInt(token);
  if (v.toString() !== token) return "reason:non-canonical-text";
  const [bits, signed] = INT[kind];
  const min = signed ? -(1n << (bits - 1n)) : 0n;
  const max = signed ? (1n << (bits - 1n)) - 1n : (1n << bits) - 1n;
  if (v < min || v > max) return "reason:range";
  return "int:" + v.toString();
}

function readFloat(kind, token) {
  if (!/^-?[0-9]+(\.[0-9]+)?([eE][+-]?[0-9]+)?$/.test(token)) return "skip";
  const bound = { binary16: 11, binary32: 22, binary64: 25 }[kind];
  if (token.length > bound) return "reason:too-long";
  const x = Number(token);
  if (kind === "binary64") {
    if (!Number.isFinite(x)) return "reason:range";
    const text = Object.is(x, -0) ? "-0" : String(x);
    if (text !== token) return "reason:non-canonical-text";
    const buf = Buffer.alloc(8);
    buf.writeDoubleBE(x);
    return "bits:" + buf.toString("hex");
  }
  if (kind === "binary32") {
    const f = Math.fround(x);
    if (!Number.isFinite(f)) return "reason:range";
    const buf = Buffer.alloc(4);
    buf.writeFloatBE(f);
    return "bits32:" + buf.toString("hex");
  }
  return "skip";
}

function readString(jsonHex) {
  const bytes = Buffer.from(jsonHex, "hex");
  let text;
  try {
    text = new TextDecoder("utf-8", { fatal: true, ignoreBOM: true }).decode(bytes);
  } catch {
    return "reason:invalid-utf8";
  }
  let value;
  try {
    value = JSON.parse(text);
  } catch {
    return "skip";
  }
  if (typeof value !== "string") return "skip";
  // an unpaired surrogate (escaped or not) is refused by the specification; JSON.stringify would write it as \ud800
  if (/[\ud800-\udbff](?![\udc00-\udfff])|(?<![\ud800-\udbff])[\udc00-\udfff]/.test(value)) return "reason:non-canonical-text";
  // the canonical writer of the specification is the ECMAScript JSON.stringify (lone surrogates cannot occur here)
  if (JSON.stringify(value) !== text) return "reason:non-canonical-text";
  return "text:" + Buffer.from(value, "utf8").toString("hex");
}

function readBase64(textHex) {
  const text = hex(textHex);
  if (!/^[A-Za-z0-9+/]*={0,2}$/.test(text) || text.length % 4 !== 0) return "reason:non-canonical-text";
  const bytes = Buffer.from(text, "base64");
  return bytes.toString("base64") === text ? "bytes:" + bytes.toString("hex") : "reason:non-canonical-text";
}

import { PATTERN, uriAccepts } from "./uri-grammar.mjs";
import { readFileSync as readSlots } from "node:fs";

// The pattern of the OpenAPI schema of the kind must be the grammar, exactly (spec/slots.json), and must answer as the checker does.
const URI_MAX_BYTES = 8192;
const slotsUri = JSON.parse(readSlots(new URL("../../../spec/slots.json", import.meta.url), "utf8")).kinds.find((k) => k.id === "uri");
const PATTERN_OK = slotsUri.openapi.schema.pattern === PATTERN;
const PATTERN_RE = new RegExp(PATTERN);

function readUri(textHex) {
  if (textHex.length / 2 > URI_MAX_BYTES) return "reason:too-long";
  const text = hex(textHex);
  if (!PATTERN_OK) return "error:the pattern of spec/slots.json is not the grammar (node tools/VectorGen/crosscheck/uri-grammar.mjs prints it)";
  const accepted = uriAccepts(text);
  if (PATTERN_RE.test(text) !== accepted) return "error:the pattern and the checker disagree";
  return accepted ? "uri:ok" : "reason:non-canonical-text";
}

const lines = readFileSync(process.argv[2], "utf8").split("\n").filter((l) => l.length > 0);
const out = [];
for (const line of lines) {
  const f = line.split("\t");
  const [id, kind, mode] = f;
  let verdict = "skip";
  try {
    if (mode === "read") {
      const token = hex(f[3]);
      if (kind in INT) verdict = readInt(kind, token);
      else if (kind.startsWith("binary")) verdict = readFloat(kind, token);
    } else if (mode === "string") verdict = readString(f[3]);
    else if (mode === "base64") verdict = readBase64(f[3]);
    else if (mode === "uri") verdict = readUri(f[3]);
  } catch (e) {
    verdict = "error:" + e;
  }
  out.push(id + "\t" + verdict);
}
writeFileSync(process.argv[3], out.join("\n") + "\n");
