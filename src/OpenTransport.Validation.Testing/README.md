# OpenTransport.Validation.Testing

Assertions and an MSBuild target that fail a test or a build when an OpenTransport catalog, an
OpenAPI 3.2 document, or a merged document is invalid. There is no test-framework dependency.

See `docs/validation.md` in the spec repository for copy-paste examples.

## License

`OpenTransport.Validation.Testing` is **source-available** under the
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

The package carries the `OpenTransport.Validation` assembly in its `tasks` folder, which embeds one file of the OpenTransport specification: `catalog.schema.json`, the catalog JSON Schema. It is licensed under the [Objective Holdings Specification License 1.0](https://github.com/Objective-Holdings-Inc/OpenTransport/blob/main/SPEC-LICENSE.md) (`LicenseRef-Objective-Holdings-Spec-1.0`), which is `SPEC-LICENSE.md` in this package. The Apache-2.0 and MIT components listed in `THIRD-PARTY-NOTICES.md` keep their own licenses.
