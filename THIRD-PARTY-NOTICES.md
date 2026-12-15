# Third-party components

BookProof uses the following open-source components. Their licenses remain applicable to those components.

| Component | License | Upstream |
|---|---|---|
| Avalonia / Avalonia themes / Inter font integration | MIT (font: SIL OFL) | https://github.com/AvaloniaUI/Avalonia |
| AvaloniaEdit | MIT | https://github.com/AvaloniaUI/AvaloniaEdit |
| AngleSharp | MIT | https://github.com/AngleSharp/AngleSharp |
| AngleSharp.Css | MIT | https://github.com/AngleSharp/AngleSharp.Css |
| DiffPlex | Apache-2.0 | https://github.com/mmanela/diffplex |
| PDFtoImage | MIT | https://github.com/sungaila/PDFtoImage |
| PDFium binaries | BSD-style; bundled third-party notices | https://github.com/bblanchon/pdfium-binaries; browser WebAssembly build: https://github.com/sungaila/pdfium-binaries |
| Svg.Skia and its SVG model components | MIT | https://github.com/wieslawsoltes/Svg.Skia |
| ExCSS | MIT | https://github.com/TylerBrinks/ExCSS |
| SkiaSharp | MIT; native Skia: BSD-style and bundled notices | https://github.com/mono/SkiaSharp |
| HarfBuzzSharp | MIT; native HarfBuzz license | https://github.com/mono/SkiaSharp |
| DejaVu Serif / DejaVu Sans Mono | Bitstream Vera / DejaVu license | https://dejavu-fonts.github.io/ |
| Tmds.DBus.Protocol | MIT | https://github.com/tmds/Tmds.DBus |
| Microsoft.Extensions configuration, dependency injection and options | MIT | https://github.com/dotnet/runtime |
| CSL locale files en-US, sr-Latn-RS and sr-Cyrl-RS (unmodified) | CC BY-SA 3.0 | https://github.com/citation-style-language/locales |
| CSL styles APA 7th edition, Chicago 18th edition (notes and bibliography, author-date) and IEEE (unmodified) | CC BY-SA 3.0 | https://github.com/citation-style-language/styles |
| PeachPDF (BookProof fork: PeachBrackets, PeachDrawing libraries) | BSD-3-Clause; embedded components: see `PEACHPDF-THIRD-PARTY-LICENSES.md` | https://github.com/VasoliChatGPTOrg/PeachPDF |
| TeX hyphenation patterns (hyph-utf8), in PeachDrawing.Text.Data | LPPL and other permissive licences per language; patterns unmodified | https://github.com/hyphenation/tex-hyphen |
| MimeKit.Core | MIT | https://github.com/jstedfast/MimeKit |
| PeachImage | MIT | https://github.com/jhaygood86/PeachImage |
| System.Security.Cryptography.Pkcs | MIT | https://github.com/dotnet/runtime |

The citation processor bundles locale files of the Citation Style Language (CSL) project, https://citationstyles.org/,
unmodified in `src/BookProof.References/Csl/Locales/` (from the locales repository at commit 1d8cae8d), under the
Creative Commons Attribution-ShareAlike 3.0 Unported license (https://creativecommons.org/licenses/by-sa/3.0/); each file
names its translators and rights. The citation style settings offer the unmodified CSL styles `apa.csl`,
`chicago-notes-bibliography.csl`, `chicago-author-date.csl` and `ieee.csl` (styles repository commit f7085cfc) in
`src/BookProof.References/Csl/Styles/`, under the same license; each file names its authors and contributors. The test
suite keeps its own copy of `ieee.csl` by Michael Berkowitz and its contributors (same commit and license) in
`tests/BookProof.References.Tests/Fixtures/Csl/`. The References tests also transcribe the styles, items and expected output of named cases
of the CSL processor test suite (https://github.com/citation-style-language/test-suite, commit 6eefc5b0), whose repository
states no license of its own; `tests/BookProof.References.Tests/ReferenceSuite.CslDisambiguation.cs` names each case.

The DejaVu font license is included in `src/BookProof.App/Assets/Fonts/LICENSE.txt`. The PeachPDF fork's licence and the notices of the components its libraries embed, among them the hyphenation patterns with each language's own licence, ship as `PEACHPDF-LICENSE.txt` and `PEACHPDF-THIRD-PARTY-LICENSES.md`, taken unchanged from the `external/PeachPDF` submodule. The binary distribution includes the license/readme files supplied in the restored NuGet packages under `licenses/`; those are authoritative for the bundled components and their native dependencies.

## Earlier BookProof contributions

BookProof incorporates code and assets released under these terms before the switch to AGPL-3.0-only.

```text
MIT License

Copyright (c) 2026 BookProof contributors

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```
