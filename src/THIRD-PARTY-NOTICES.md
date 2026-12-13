# Third-party notices

The artifacts built from this folder carry or depend on the third-party software below. The licence
texts are in `licenses/` next to this file, verbatim from the source commit named in each section.

| Artifact | Third-party software in it |
| --- | --- |
| `OpenTransport.Validation` package | `Schemas/openapi-3.2.schema.json`; `Spec/free-text-joiners.json` (data derived from the Unicode Character Database 17.0.0, below); depends on Corvus.Text.Json (NuGet dependency, not inside the package) |
| `OpenTransport.Validation.Testing` package | in `tasks/`: `OpenTransport.Validation` with `free-text-joiners.json` (below), Corvus.Text.Json, Corvus.Regex.Ecma262, NodaTime, Microsoft.Build.Framework, Microsoft.Build.Utilities.Core, Microsoft.NET.StringTools, System.Configuration.ConfigurationManager, System.Diagnostics.EventLog, System.Security.Cryptography.ProtectedData |
| `tools/ValidatorWeb` published site | `free-text-joiners.json` (below), Corvus.Text.Json, Corvus.Regex.Ecma262, NodaTime, the .NET runtime and libraries |

## Unicode Character Database 17.0.0

`spec/free-text-joiners.json`, packed as `OpenTransport.Validation.Spec.free-text-joiners.json`, lists code points of
Unicode 17.0.0 (the virama signs: Canonical_Combining_Class 9 of `UnicodeData.txt`; the Joining_Type values of
`extracted/DerivedJoiningType.txt`; the Extended_Pictographic values of `emoji/emoji-data.txt`). Copyright (c) 1991-2026
Unicode, Inc. Unicode License V3 (SPDX `Unicode-3.0`): `licenses/Unicode-3.0.txt`, the text of
<https://www.unicode.org/license.txt>, which also travels next to the file in the specification
(`spec/LICENSE-Unicode-3.0.txt`).

## Corvus.Text.Json 5.8.14

JSON Schema 2020-12 evaluation. Copyright (c) Endjin Limited 2023 (nuspec). Apache License 2.0:
`licenses/Apache-2.0.txt`, the `LICENSE` of <https://github.com/corvus-dotnet/Corvus.JsonSchema> at commit
3e78119adda435dc30dbad8a35dc0f3e09cc0c57 (tag 5.8.14). The copyright holders are the ones named in this
file; the copyright line of that file's appendix is its template.

Its own `THIRD-PARTY-NOTICES.txt` names the data compiled into its assemblies:

- Tables written from `src/unicodetables.rs` of the regress crate 0.12.0, Copyright (c) 2020
  ridiculous_fish, under the MIT licence or the Apache License 2.0 at the user's option:
  `licenses/MIT-regress.txt` is the `LICENSE-MIT` of <https://github.com/ridiculousfish/regress> at tag
  v0.12.0 (commit aae35dee1596cc9a9caaad2425b088081c09e5d5).
- Tables derived from the Unicode Character Database 17.0.0 under the Unicode License V3 (SPDX
  `Unicode-3.0`), whose notice, as that file reproduces it from <https://www.unicode.org/license.txt>, is:

> UNICODE LICENSE V3
>
> COPYRIGHT AND PERMISSION NOTICE
>
> Copyright © 1991-2026 Unicode, Inc.
>
> NOTICE TO USER: Carefully read the following legal agreement. BY DOWNLOADING, INSTALLING, COPYING
> OR OTHERWISE USING DATA FILES, AND/OR SOFTWARE, YOU UNEQUIVOCALLY ACCEPT, AND AGREE TO BE BOUND BY,
> ALL OF THE TERMS AND CONDITIONS OF THIS AGREEMENT. IF YOU DO NOT AGREE, DO NOT DOWNLOAD, INSTALL,
> COPY, DISTRIBUTE OR USE THE DATA FILES OR SOFTWARE.
>
> Permission is hereby granted, free of charge, to any person obtaining a copy of data files and any
> associated documentation (the "Data Files") or software and any associated documentation (the
> "Software") to deal in the Data Files or Software without restriction, including without
> limitation the rights to use, copy, modify, merge, publish, distribute, and/or sell copies of the
> Data Files or Software, and to permit persons to whom the Data Files or Software are furnished to
> do so, provided that either (a) this copyright and permission notice appear with all copies of the
> Data Files or Software, or (b) this copyright and permission notice appear in associated
> Documentation.
>
> THE DATA FILES AND SOFTWARE ARE PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED,
> INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND
> NONINFRINGEMENT OF THIRD PARTY RIGHTS.
>
> IN NO EVENT SHALL THE COPYRIGHT HOLDER OR HOLDERS INCLUDED IN THIS NOTICE BE LIABLE FOR ANY CLAIM,
> OR ANY SPECIAL INDIRECT OR CONSEQUENTIAL DAMAGES, OR ANY DAMAGES WHATSOEVER RESULTING FROM LOSS OF
> USE, DATA OR PROFITS, WHETHER IN AN ACTION OF CONTRACT, NEGLIGENCE OR OTHER TORTIOUS ACTION,
> ARISING OUT OF OR IN CONNECTION WITH THE USE OR PERFORMANCE OF THE DATA FILES OR SOFTWARE.
>
> Except as contained in this notice, the name of a copyright holder shall not be used in
> advertising or otherwise to promote the sale, use or other dealings in these Data Files or
> Software without prior written authorization of the copyright holder.

## Corvus.Regex.Ecma262 1.0.15

ECMA-262 regular expressions, a dependency of Corvus.Text.Json. Copyright (c) Endjin Limited 2023
(nuspec). Apache License 2.0 (`licenses/Apache-2.0.txt`; the `LICENSE` of
<https://github.com/corvus-dotnet/Corvus.Regex.Ecma262> at commit b76d5073a0e538c3c99720685d6e40ca3f836c02
is the same text).

## NodaTime 3.3.1

Date and time types, a dependency of Corvus.Text.Json. Copyright the Noda Time Authors. Apache
License 2.0 (`licenses/Apache-2.0.txt`; the `LICENSE.txt` of <https://github.com/nodatime/nodatime> at
commit 832acdf7e040478d0a2105f577884c97cb245d10 is the same licence). Its `NOTICE.txt` (Apache License
2.0, section 4(d)), reproduced:

> This product includes ports of software developed by Joda.org (<http://www.joda.org/>).
>
> (Portions of Noda Time were derived from Joda Time 1.6.0; Joda Time 1.6.0 is copyright 2001-2009
> Stephen Colebourne.)

## MSBuild 18.12.2

Microsoft.Build.Framework, Microsoft.Build.Utilities.Core and Microsoft.NET.StringTools, the MSBuild
task host of the Testing package. Copyright (c) .NET Foundation and contributors. MIT licence:
`licenses/MIT-msbuild.txt`, the `LICENSE` of <https://github.com/dotnet/msbuild> at commit
9912e17e0219fc85d99d8d2c6d8a48b4481a974b.

## .NET libraries and runtime

System.Configuration.ConfigurationManager, System.Diagnostics.EventLog and
System.Security.Cryptography.ProtectedData 10.0.10 (dependencies of MSBuild in the Testing package), and
the .NET runtime and libraries of the WebAssembly site. Copyright (c) .NET Foundation and Contributors.
MIT licence: `licenses/MIT-dotnet-runtime.txt`, `src/runtime/LICENSE.TXT` of
<https://github.com/dotnet/dotnet> at commit f7d90799ce4ef09a0bb257852a57248d2a8fb8dd. Each of those
packages carries its own `THIRD-PARTY-NOTICES.TXT`.

## OpenAPI 3.2 JSON Schema

`Schemas/openapi-3.2.schema.json` is the official schema at
<https://spec.openapis.org/oas/3.2/schema/2025-09-17>, retrieved 2026-12-04. Copyright the OpenAPI
Initiative. Licensed under the Apache License 2.0; `Schemas/LICENSE-Apache-2.0.txt` in the
`OpenTransport.Validation` package is the licence file of the OpenAPI Initiative (its appendix names The
Linux Foundation).
