# ValidatorWeb

A static Blazor WebAssembly host for `OpenTransport.Validation`. There is no server: pick a local
file, paste JSON, or load a URL when CORS allows. Once the page has loaded, pasted and picked
documents are checked offline.

```text
dotnet publish tools/ValidatorWeb -c Release
```

The publish output under `wwwroot` (and `_framework`) is the static site.
