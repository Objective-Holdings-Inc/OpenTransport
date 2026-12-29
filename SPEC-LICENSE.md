# Objective Holdings Specification License

Version 1.0 (`LicenseRef-Objective-Holdings-Spec-1.0`), effective 2026-12-29.

Copyright (c) 2026 Objective Holdings Inc. All rights reserved except as granted below.

## Plain-language summary

This summary is not part of the license and grants no rights; the legal text below controls.

- Anyone may read the specification and build their own implementation of it, in any language, under any license,
  commercial or not, for free. There is no revenue or funding test.
- Credit the specification, do not claim we endorse you, and only call your implementation "compatible" if it really
  implements the mandatory parts of a published version.
- This license covers the specification only. It gives no right to our code (libraries, generators, validators, tools,
  reference implementations), which stays under the Objective Holdings Source-Available License.

## 1. Definitions

1. **"Licensor"** means Objective Holdings Inc. and its successors and assigns.
2. **"Specification"** means the specification documents, and only those, that Licensor publishes and marks as licensed
   under this License, in each published version. For the OpenTransport specification, it means the text and data files
   (not executable code) in these folders of Licensor's official `OpenTransport` repository: `spec/`, `catalog/`,
   `vectors/`, `conformance/scenarios/`, `conformance/captures/` and `conformance/catalog/`, including the protocol text,
   wire-format definitions, JSON Schemas, examples, golden and refusal test vectors and conformance scenarios in them.
   For OpenProofs, it means only the evidence file format: the document `spec/evidence-format.md` of Licensor's official
   `OpenProofs` repository and the evidence file schemas and examples that document lists as licensed under this License, and no other part of that repository.
   A file that carries the Objective Holdings Source-Available License header, and every Third-Party Component, is not
   part of the Specification.
3. **"Code"** means all software and other material of Licensor that is not the Specification, including the source and
   binaries in `src/`, `tools/` and `Scripts/` of the `OpenTransport` repository, the conformance runner and, except for
   the Specification, everything in the `OpenTransport.NET`, `OpenTransport.Dart`, `OpenTransport.Quic`, `OpenProofs` and
   every other Licensor repository and package.
4. **"Implementation"** means software, hardware or a service, written by you or for you, that implements all or part of
   the Specification.
5. **"Mandatory Requirements"** means the requirements that a version of the Specification marks as required (for
   example with "MUST", "MUST NOT", "REQUIRED" or "SHALL" in the sense of RFC 2119 and RFC 8174) for the conformance
   level the Implementation claims.
6. **"Third-Party Component"** means material in or with the Specification that is identified as licensed by someone
   other than Licensor under another license; it remains under that license.
7. **"You"** means any individual or legal entity exercising rights under this License.

## 2. Grant

Subject to Sections 4 and 6, Licensor grants you a worldwide, non-exclusive, royalty-free, perpetual (for each version of
the Specification you received) license, with no revenue, funding or size limit, to:

1. read, copy and distribute unmodified copies of the Specification, with this License and its notices;
2. create, use, modify, reproduce, distribute, sell, license (under any terms you choose, including proprietary and open
   source terms) and otherwise exploit Implementations;
3. copy into an Implementation, and into its documentation and tests, the parts of the Specification needed to implement
   it, such as identifiers, field and message names, constants, error codes, schemas, examples and test vectors, and
   modify those copies as the Implementation needs; and
4. quote reasonable excerpts of the Specification in commentary, documentation, teaching and reviews, with attribution.

## 3. Patents

Licensor grants you a worldwide, non-exclusive, royalty-free, perpetual license under every patent claim owned or
licensable by Licensor that is necessarily infringed by implementing the Mandatory Requirements or optional features of
the Specification, to make, have made, use, sell, offer for sale, import and otherwise transfer Implementations, but only
for the parts that implement the Specification. If you, or anyone acting with you, start or join a lawsuit or
administrative proceeding alleging that the Specification or any Implementation of it infringes a patent, every license
granted to you under this License ends on the date that action is started.

## 4. Conditions

1. **Attribution.** An Implementation's documentation, notices or "about" information must state: "Implements the
   `<specification name>`, version `<version>`, copyright Objective Holdings Inc., used under the Objective
   Holdings Specification License 1.0." For example, the name is "OpenTransport Specification" or
   "OpenProofs evidence file format".
2. **No endorsement.** You must not state or imply that Licensor sponsors, endorses, certifies, supports or is affiliated
   with you or your Implementation, or that it is "official", "reference" or "certified", unless Licensor has agreed in
   writing.
3. **Conformance naming.**
   1. You may describe an Implementation as "compatible with", "conforming to" or "implementing" a named version of the
      Specification (for example "implements OpenTransport 1.0") only if it implements every Mandatory Requirement of
      that version for the conformance level claimed, and, where Licensor publishes conformance test vectors or
      scenarios for that version, passes all of them.
   2. A partial Implementation must say that it is partial and list the parts it does not implement.
   3. You must not use the Specification's name (such as "OpenTransport") or any other name or mark of Licensor as or
      in the name of your Implementation, product, package or library identifier, namespace, organization, domain name
      or logo. Descriptive use in text, such as "a Rust client for OpenTransport", is allowed in descriptions and
      documentation.
4. **No modified specifications.** You must not publish a modified version of the Specification, or any document that
   presents itself as a version, profile, edition or successor of it, other than verbatim copies under Section 2.1.
   You may publish your own documents describing extensions, provided each states clearly that it is not part of the
   Specification and is not published by Licensor.

## 5. No right to the Code

This License grants no right, license or permission of any kind in the Code. The Code is licensed only under the
Objective Holdings Source-Available License (or another license that Licensor grants in writing). Using the Code,
including copying, translating or porting it, or using it as a reference, a template or input to any person, tool or
artificial intelligence system, to make an Implementation is governed by that license and is not permitted by this
one. An Implementation made from the Specification alone, under this License, is not a Fork, Derivative Work or
Competing Offering under the Objective Holdings Source-Available License (its Section 4.5).

## 6. Termination

If you breach Section 4 and do not cure the breach within 30 days after Licensor gives you written notice of it, the
licenses granted to you under this License end at the end of that period. Licenses that you granted to others in your
Implementations before the end remain in effect. Sections 5, 7 and 8 survive.

## 7. Trademarks

Apart from the descriptive uses that Section 4 allows, this License grants no right to use any name, trademark or logo
of Licensor.

## 8. No warranty; limitation of liability

1. THE SPECIFICATION IS PROVIDED "AS IS", WITHOUT WARRANTY OR CONDITION OF ANY KIND, EXPRESS, IMPLIED OR STATUTORY,
   INCLUDING ANY WARRANTY OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE, TITLE, NON-INFRINGEMENT OR ACCURACY.
2. TO THE MAXIMUM EXTENT PERMITTED BY LAW, LICENSOR WILL NOT BE LIABLE FOR ANY INDIRECT, INCIDENTAL, SPECIAL,
   CONSEQUENTIAL, EXEMPLARY OR PUNITIVE DAMAGES, OR FOR ANY LOSS OF PROFITS, REVENUE, DATA OR GOODWILL, AND ITS TOTAL
   LIABILITY ARISING OUT OF OR RELATING TO THIS LICENSE OR THE SPECIFICATION WILL NOT EXCEED US$100.
3. In jurisdictions that do not allow these exclusions or limits, they apply to the greatest extent the law allows.

## 9. General

1. **Versions.** Each version of the Specification is licensed under the license that accompanies it. Licensor may
   change future versions and their license; rights already granted in a version you received are not affected.
2. **Contributions** to the Specification are accepted only under the Objective Holdings Contributor License Agreement.
3. **Governing law and venue.** This License is governed by the laws of the State of New Hampshire, United States of America,
   excluding its conflict-of-laws rules and the United Nations Convention on Contracts for the International Sale of
   Goods. The state and federal courts located in the State of New Hampshire have exclusive jurisdiction over any
   dispute arising out of or relating to this License, and each party consents to their jurisdiction, except that
   Licensor may seek injunctive relief in any court of competent jurisdiction.
4. **Severability.** An unenforceable term is enforced to the maximum extent permissible; the rest stays in effect.
5. **Entire agreement.** This License is the entire agreement about the Specification, except a written agreement signed
   by Licensor. All rights not expressly granted are reserved.
6. **Notices** to Licensor: `licensing@git.objective.holdings`.

End of the Objective Holdings Specification License, Version 1.0.
