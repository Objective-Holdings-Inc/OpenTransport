// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
// The document text box, read and written outside Blazor's event path. A lone surrogate in a JavaScript string
// would reach .NET as an escape that the event reader refuses, and the event would be dropped without a word.
// Here the UTF-16 code units cross as bytes, so the validator sees exactly what the box holds and refuses it
// with a finding.
window.openTransportDocument = {
  // the value of the box as little-endian UTF-16 code units
  read: (id) => {
    const value = document.getElementById(id).value;
    const bytes = new Uint8Array(value.length * 2);
    const view = new DataView(bytes.buffer);
    for (let i = 0; i < value.length; i++) {
      view.setUint16(i * 2, value.charCodeAt(i), true);
    }
    return bytes;
  },
  write: (id, text) => {
    document.getElementById(id).value = text;
  },
  // tells .NET that the text changed, with no payload, so the old result is not left beside new text
  watch: (id, listener) => {
    document.getElementById(id).addEventListener('input', () => listener.invokeMethodAsync('TextChanged'));
  },
};
