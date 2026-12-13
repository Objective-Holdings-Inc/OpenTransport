// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
// Builds each text with java.net.URI and writes what the platform holds: one line per input line.
// Input line: id TAB text. Output line: id TAB built TAB roundTrip TAB scheme TAB host TAB port TAB query TAB fragment TAB rawAuthority.
// Run: java Hold.java <input> <output>
import java.io.BufferedReader;
import java.io.BufferedWriter;
import java.nio.file.Files;
import java.nio.file.Path;

public class Hold {
    public static void main(String[] args) throws Exception {
        try (BufferedReader reader = Files.newBufferedReader(Path.of(args[0]));
                BufferedWriter writer = Files.newBufferedWriter(Path.of(args[1]))) {
            String line;
            while ((line = reader.readLine()) != null) {
                int tab = line.indexOf('\t');
                String id = line.substring(0, tab);
                String text = line.substring(tab + 1);
                String built = "0";
                String roundTrip = "0";
                String scheme = "<null>";
                String host = "<null>";
                String port = "-1";
                String query = "";
                String fragment = "";
                String authority = "";
                try {
                    java.net.URI uri = new java.net.URI(text);
                    built = "1";
                    roundTrip = uri.toString().equals(text) ? "1" : "0";
                    scheme = uri.getScheme() == null ? "<null>" : uri.getScheme();
                    host = uri.getHost() == null ? "<null>" : uri.getHost();
                    port = Integer.toString(uri.getPort());
                    query = uri.getRawQuery() == null ? "" : uri.getRawQuery();
                    fragment = uri.getRawFragment() == null ? "" : uri.getRawFragment();
                    authority = uri.getRawAuthority() == null ? "" : uri.getRawAuthority();
                } catch (java.net.URISyntaxException e) {
                    // not built: the line says so
                }
                writer.write(id + "\t" + built + "\t" + roundTrip + "\t" + scheme + "\t" + host + "\t" + port + "\t" + query + "\t" + fragment + "\t" + authority + "\n");
            }
        }
    }
}
