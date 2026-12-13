// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
// The grammar of the uri kind (number-text.md section 9): an RFC 3986 URI with an authority, narrowed to what the platform URI
// types hold, composed from the ABNF as regular expressions. `uriAccepts` is the checker (regular expression plus the port value and
// the hostname length in code); `PATTERN` is the same grammar as one ECMA-262 pattern with no code, the pattern of the OpenAPI schema
// of the kind (spec/slots.json). `node uri-grammar.mjs` prints the pattern.
const UNRESERVED = "A-Za-z0-9\\-._~";
const SUB_DELIMS = "!$&'()*+,;=";
const HEXDIG = "[0-9A-Fa-f]";
const PCT = `%${HEXDIG}${HEXDIG}`;
const PCHAR = `(?:[${UNRESERVED}${SUB_DELIMS}:@]|${PCT})`;
const DEC_OCTET = "(?:25[0-5]|2[0-4][0-9]|1[0-9]{2}|[1-9][0-9]|[0-9])";
const IPV4 = `${DEC_OCTET}(?:\\.${DEC_OCTET}){3}`;
const H16 = `${HEXDIG}{1,4}`;
const LS32 = `(?:${H16}:${H16}|${IPV4})`;
const IPV6 = [
  `(?:${H16}:){6}${LS32}`,
  `::(?:${H16}:){5}${LS32}`,
  `(?:${H16})?::(?:${H16}:){4}${LS32}`,
  `(?:(?:${H16}:){0,1}${H16})?::(?:${H16}:){3}${LS32}`,
  `(?:(?:${H16}:){0,2}${H16})?::(?:${H16}:){2}${LS32}`,
  `(?:(?:${H16}:){0,3}${H16})?::${H16}:${LS32}`,
  `(?:(?:${H16}:){0,4}${H16})?::${LS32}`,
  `(?:(?:${H16}:){0,5}${H16})?::${H16}`,
  `(?:(?:${H16}:){0,6}${H16})?::`,
].join("|");
const LABEL = "[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?";
const QUERY = `(?:${PCHAR}|[/?])*`;
const EXCLUDED = ["data", "file", "mailto", "net.pipe", "news", "uuid", "vsmacros"];
const caseless = (name) => [...name].map((c) => (/[a-z]/.test(c) ? `[${c.toUpperCase()}${c}]` : c === "." ? "\\." : c)).join("");
const SCHEME = `(?!(?:${EXCLUDED.map(caseless).join("|")}):)[A-Za-z][A-Za-z0-9+\\-.]{1,63}`;
const TAIL = `(?:/${PCHAR}*)*(?:\\?${QUERY})?(?:#${QUERY})?$`;
const PORT_VALUE = "0+|0*(?:[1-9][0-9]{0,3}|[1-5][0-9]{4}|6[0-4][0-9]{3}|65[0-4][0-9]{2}|655[0-2][0-9]|6553[0-5])";
const URI = new RegExp(`^${SCHEME}://(?:\\[(?:${IPV6})\\]|${LABEL}(?:\\.${LABEL})*)(?::[0-9]+)?${TAIL}`);
export const PATTERN = `^(?![\\s\\S]*\\n)${SCHEME}://(?:\\[(?:${IPV6})\\]|(?![A-Za-z0-9.-]{254})${LABEL}(?:\\.${LABEL})*)(?::(?:${PORT_VALUE}))?${TAIL}`;

export function uriAccepts(text) {
  if (!URI.test(text)) return false;
  const m = /^[A-Za-z][A-Za-z0-9+\-.]*:\/\/(\[[^\]]*\]|[^:\/?#]*)(?::([0-9]*))?/.exec(text);
  if (m[1][0] !== "[" && m[1].length > 253) return false;
  return m[2] === undefined || Number(m[2]) <= 65535;
}

if (process.argv[1]?.endsWith("uri-grammar.mjs")) console.log(PATTERN);
