// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
// Builds each text with dart:core Uri.parse and writes what the platform holds: one line per input line.
// Input line: id TAB text. Output line: id TAB built TAB roundTrip TAB scheme TAB host TAB port TAB query TAB fragment TAB (empty).
// Run: dart run hold.dart <input> <output>
import 'dart:io';

void main(List<String> args) {
  final out = File(args[1]).openWrite();
  for (final line in File(args[0]).readAsLinesSync()) {
    final tab = line.indexOf('\t');
    final id = line.substring(0, tab);
    final text = line.substring(tab + 1);
    var built = '0';
    var roundTrip = '0';
    var scheme = '<null>';
    var host = '<null>';
    var port = '-1';
    var query = '';
    var fragment = '';
    try {
      final uri = Uri.parse(text);
      built = '1';
      roundTrip = uri.toString() == text ? '1' : '0';
      scheme = uri.scheme;
      host = uri.host;
      port = uri.port.toString();
      query = uri.query;
      fragment = uri.fragment;
    } on FormatException {
      // not built: the line says so
    }
    out.write('$id\t$built\t$roundTrip\t$scheme\t$host\t$port\t$query\t$fragment\t\n');
  }
  out.close();
}
