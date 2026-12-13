# OpenTransport.Validation

Validates an OpenTransport catalog (format 1.0), an OpenAPI 3.2 document, or the merged output of
several of either. The core API has no file-system or process dependency: pass a string, UTF-8
bytes or a stream, and receive a deterministic list of findings with JSON pointers and OT-CAT /
OT-OAS ids.

```csharp
var result = new SpecValidator().Validate(json);
if (!result.IsValid)
{
    foreach (var finding in result.Findings)
    {
        Console.WriteLine(finding); // /types/0: invalid-position: ...
    }
}
```

`tools/CatalogCheck` is a thin console over this library. Tests of a generated document can use
`OpenTransport.Validation.Testing` (`SpecAssert.IsValid` and the `OpenTransportValidateSpec`
MSBuild target).

The catalog JSON Schema is packed as a resource. The OpenAPI 3.2 schema is the official document
at `https://spec.openapis.org/oas/3.2/schema/2025-09-17`, vendored with provenance in
`Schemas/PROVENANCE.md`.

## License

`OpenTransport.Validation` is **source-available** under the
[Objective Holdings Source-Available License 1.0](https://github.com/Objective-Holdings-Inc/OpenTransport/blob/main/LICENSE.md) (`LicenseRef-Objective-Holdings-SAL-1.0`). It is not open
source.

- **Free to use** as a dependency of your own product or service, for individuals and for organizations whose group
  (the organization plus every company it controls, is controlled by, or shares control with), in its last completed
  fiscal year, had gross revenue of US$30 million or less **and** raised US$30 million or less in equity or debt
  financing.
- **Commercial license required** if either figure is above US$30 million. You have 90 days after the end of the fiscal
  year in which you crossed it. Contact `licensing@<DOMAIN — PLACEHOLDER, James to fill>`.
- **No forks, ports or competing libraries**, for anyone, except a temporary fork used only to send us a pull request.
- **Contributions welcome** under our [Contributor License Agreement](https://github.com/Objective-Holdings-Inc/OpenTransport/blob/main/CLA.md). See [CONTRIBUTING.md](https://github.com/Objective-Holdings-Inc/OpenTransport/blob/main/CONTRIBUTING.md).

This summary is not the license. [LICENSE.md](https://github.com/Objective-Holdings-Inc/OpenTransport/blob/main/LICENSE.md) is the binding text.

The package also holds one file of the OpenTransport specification: `catalog.schema.json`, the catalog JSON Schema embedded as a resource. It is licensed under the [Objective Holdings Specification License 1.0](https://github.com/Objective-Holdings-Inc/OpenTransport/blob/main/SPEC-LICENSE.md) (`LicenseRef-Objective-Holdings-Spec-1.0`), which is `SPEC-LICENSE.md` in this package. The Apache-2.0 and MIT components listed in `THIRD-PARTY-NOTICES.md` keep their own licenses.
