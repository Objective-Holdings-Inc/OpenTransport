# UriHoldCheck

Checks that the platform URI types hold every text of the grammar of the `uri` kind
(`spec/number-text.md` section 9): `System.Uri`, `java.net.URI` and Dart `Uri.parse`, by the pass test
of `vectors/README.md`. When a platform does not hold an accepted text, the grammar is narrowed by a
shape or by a scheme name (point P82), and this tool is run again until no text fails.

```text
dotnet run --project tools/UriHoldCheck -- --count 1000000 --result tools/UriHoldCheck/RESULT.md
```

- `iana-uri-schemes.txt`: the scheme names of the IANA registry, vendored (source, retrieval date and
  Last-Modified are in its header). Nothing is fetched at run time.
- `platforms/Hold.java` and `platforms/hold.dart`: build each text and write what the platform holds.
- `RESULT.md`: the output of the last run, with the platform versions.
- Exit codes: 0 every platform held every text and every exclusion has a platform that fails on it; 1 a text not
  held, or an exclusion that no platform needs (relax the grammar); 2 usage, or a platform that did not run.
- The grammar is `tools/VectorGen/UriText.cs`, compiled into this tool, so the tool tests the grammar that
  generates the vectors.
