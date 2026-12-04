# Third-Party Licenses

PeachPDF is BSD 3-Clause-licensed (see [LICENSE](LICENSE)), but it embeds and adapts a small number of third-party components directly in its source tree, each carrying its own license terms. This document collects those licenses, alongside where each component lives in the repo, so they aren't just scattered `LICENSE`/`license.txt` files a reader has to go hunting for.

## PdfSharpCore (embedded fork)

- **Location:** [`src/drawing/PeachDrawing.PDF/Engine/`](src/drawing/PeachDrawing.PDF/Engine/)
- **License file:** [`src/drawing/PeachDrawing.PDF/Engine/LICENSE.md`](src/drawing/PeachDrawing.PDF/Engine/LICENSE.md)
- **License:** MIT

```
## MIT License

Copyright (c) 2001-2024 empira Software GmbH, Troisdorf (Cologne Area), Germany
Copyright (c) 2017-2026 Justin Haygood

http://docs.pdfsharp.net

MIT License

Permission is hereby granted, free of charge, to any person obtaining a
copy of this software and associated documentation files (the "Software"),
to deal in the Software without restriction, including without limitation
the rights to use, copy, modify, merge, publish, distribute, sublicense,
and/or sell copies of the Software, and to permit persons to whom the
Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included
in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL
THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING
FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER
DEALINGS IN THE SOFTWARE.
```

## ExCSS (CSS parser, adapted in-tree)

- **Location:** [`src/engine/PeachBrackets/CSS/`](src/engine/PeachBrackets/CSS/)
- **License file:** [`src/engine/PeachBrackets/CSS/license.txt`](src/engine/PeachBrackets/CSS/license.txt)
- **License:** MIT

```
The MIT License (MIT)

Copyright (c) 2024 Tyler Brinks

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

## Bundled font assets

- **Location:** [`assets/fonts/`](assets/fonts/) — shared by the test suite, the showcase harness, and the browser demo; each font's own license notice sits beside it as a `.LICENSE.txt`
- **License:** varies per font (SIL OFL 1.1, 3-Clause BSD, or CC0 for the hand-authored test fixtures)

None of these fonts ships in the PeachPDF library or its NuGet package. See [docs/license.md's "Font assets" table](docs/license.md#font-assets) for the full list, what each one is used for, and its specific license.

## PeachDrawing.Text

Portions of this software are copyright © 1996-2026 The FreeType Project (https://freetype.org). All rights reserved. This software is based in part on the work of the FreeType Team: the TrueType bytecode interpreter and Adobe's CFF engine that grid-fit glyph outlines are ported from FreeType and used under the FreeType Project License (Adobe's files add a patent licence grant, described in the package's notices), whose text ([`FTL.TXT`](src/drawing/PeachDrawing.Text/Internal/Hinting/FreeType/FTL.TXT)) ships with the source, in the `PeachDrawing.Text` package and in the `peachpdf` command-line tool's `--credits` output.

The font and text engine lives in its own package, [`PeachDrawing.Text`](src/drawing/PeachDrawing.Text/). Its own third-party components (PDFsharp-derived font readers, the ported FreeType interpreter and CFF engine, the ported HarfBuzz algorithms, and the WOFF2 glyph-table reconstruction that follows fontTools) are documented in [`src/drawing/PeachDrawing.Text/THIRD-PARTY-LICENSES.md`](src/drawing/PeachDrawing.Text/THIRD-PARTY-LICENSES.md); the Unicode Character Database tables, ICU's Thai, Lao, Khmer and Burmese word lists and the hyphenation patterns live in its own dependency, [`PeachDrawing.Text.Data`](src/drawing/PeachDrawing.Text.Data/), and are documented in [`src/drawing/PeachDrawing.Text.Data/THIRD-PARTY-LICENSES.md`](src/drawing/PeachDrawing.Text.Data/THIRD-PARTY-LICENSES.md). Both ship inside their respective packages and are printed after this document by the `peachpdf` command-line tool's `--credits`.

## PeachDrawing

The software rasterizer lives in its own package, [`PeachDrawing`](src/drawing/PeachDrawing/). Its `feTurbulence` noise generator ([`Filters/Turbulence.cs`](src/drawing/PeachDrawing/Filters/Turbulence.cs)) is a C# transliteration of the reference implementation in the W3C Filter Effects Module Level 1, copyright © 2018 W3C® (MIT, ERCIM, Keio, Beihang), used under the W3C permissive document license; the notice is in [`src/drawing/PeachDrawing/THIRD-PARTY-LICENSES.md`](src/drawing/PeachDrawing/THIRD-PARTY-LICENSES.md).

## PeachDrawing.Core

The barcode encoders (QR code, Data Matrix, Code 128 and GS1-128, EAN-13, EAN-8, UPC-A) in [`PeachDrawing.Core`](src/drawing/PeachDrawing.Core/Barcodes/) are ported from [FreePDF](https://github.com/io7/FreePDF), MIT licensed, Copyright (c) 2001-2026 empira Software GmbH. The full notice is in [`src/drawing/PeachDrawing.Core/THIRD-PARTY-LICENSES.md`](src/drawing/PeachDrawing.Core/THIRD-PARTY-LICENSES.md).

# Third-Party Licenses (PeachBrackets)

PeachBrackets is BSD 3-Clause-licensed (see [LICENSE](../../LICENSE)). The source it is built from includes the following
third-party work, which carries its own terms. The notices ship inside the NuGet package.

## HtmlRenderer (the layout engine's lineage)

The box model, layout and paint pipeline descend from [HtmlRenderer](https://github.com/ArthurHub/HTML-Renderer) by José Manuel
Menéndez Poo and Arthur Teplitzki, released under the BSD 3-Clause license reproduced in [LICENSE](../../LICENSE).

## ExCSS (CSS parser, adapted in-tree)

- **Location:** [`CSS/`](CSS/)
- **License file:** [`CSS/license.txt`](CSS/license.txt)
- **License:** MIT

```
The MIT License (MIT)

Copyright (c) 2024 Tyler Brinks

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

## PeachDrawing.Text

The font and text engine this package depends on ports parts of FreeType; its notices, including the FreeType Project License, are in
the `PeachDrawing.Text` package and in `FTL.TXT` here.

## XHTML character entity names

`Html/Core/Parse/Xhtml/xhtml-entities.dtd` lists the named character entities of XHTML 1.0 (the HTML 4 set that the W3C's `xhtml-lat1.ent`, `xhtml-symbol.ent` and `xhtml-special.ent` declare) as `<!ENTITY>` declarations with numeric references. The names and code points are the W3C's, published under the [W3C Software and Document License](https://www.w3.org/copyright/software-license/); the declarations are generated, not copied.

# Third-Party Licenses (PeachDrawing)

PeachDrawing is BSD 3-Clause-licensed (see [LICENSE](../../LICENSE)). The source it is built from includes the following third-party work, which carries its own terms. The notice ships inside the NuGet package so it travels with the binaries.

## W3C Filter Effects Module Level 1 (feTurbulence reference implementation)

- **Location:** [`Filters/Turbulence.cs`](Filters/Turbulence.cs): a C# transliteration of the reference implementation of the `feTurbulence` Perlin noise published in the specification. Its constants, seeding, lattice and gradient set-up, noise function and stitching logic are the specification's, so a given seed, frequency and octave count gives the same picture as every conforming renderer.
- **Upstream source:** [Filter Effects Module Level 1](https://www.w3.org/TR/filter-effects-1/), the `feTurbulence` reference code
- **Copyright:** Copyright © 2018 W3C® (MIT, ERCIM, Keio, Beihang)
- **License:** the W3C permissive document license that the specification states it is published under (see <https://www.w3.org/copyright/>)

Everything else in this package is original PeachPDF code or follows other public specifications (W3C Compositing and Blending Level 1, Filter Effects Level 1) without reproducing code.

# Third-Party Licenses (PeachDrawing.Core)

PeachDrawing.Core is BSD 3-Clause-licensed (see [LICENSE](../../LICENSE)). The drawing abstraction itself is original PeachPDF code. The one part that carries third-party code is the barcode encoders in the `Barcodes` folder.

## FreePDF barcode encoders

The encoders for QR codes (`QrEncoder.cs`), Data Matrix (`DataMatrixEncoder.cs`), Code 128 and GS1-128 (`Code128.cs`) and EAN-13, EAN-8 and UPC-A (`EanUpcSymbology.cs`), and the shape of the public barcode API built on them (`Barcode`, `BarcodeOptions`, the quiet-zone defaults and the human-readable digit layout), are ported to this package from [FreePDF](https://github.com/io7/FreePDF) (`PdfSharp.BarCodes`), an MIT-licensed continuation of PDFsharp. Each ported file carries a header naming its origin. FreePDF states that these encoders were written from ISO/IEC 18004:2015 (QR code), ISO/IEC 16022:2006 (Data Matrix), ISO/IEC 15417 (Code 128), ISO/IEC 15420 (EAN and UPC) and the GS1 General Specifications, and that no source from another barcode library was read or reused. Its Data Matrix encoder replaced an earlier GPL-derived file; the replacement was written from the standard and does not follow the structure of the file it replaced.

```
Copyright (c) 2001-2026 empira Software GmbH, Troisdorf (Cologne Area), Germany

http://docs.pdfsharp.net

MIT License

Permission is hereby granted, free of charge, to any person obtaining a
copy of this software and associated documentation files (the "Software"),
to deal in the Software without restriction, including without limitation
the rights to use, copy, modify, merge, publish, distribute, sublicense,
and/or sell copies of the Software, and to permit persons to whom the
Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included
in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL
THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING
FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER
DEALINGS IN THE SOFTWARE.
```

The package depends on [PeachDrawing.Text](https://www.nuget.org/packages/PeachDrawing.Text), which carries its own notices.

# Third-Party Licenses (PeachDrawing.Text)

PeachDrawing.Text is BSD 3-Clause-licensed (see [LICENSE](../../LICENSE)), but the source it is built from includes third-party work, each part carrying its own license terms. This document collects those licenses, alongside where each component lives, and ships inside the NuGet package so the notices travel with the binaries.

The Unicode Character Database tables, the ICU word lists and the `hyph-utf8` hyphenation patterns PeachDrawing.Text reads at runtime moved into their own package, `PeachDrawing.Text.Data` (a dependency of this one, so it is always installed alongside it) — see [that package's own THIRD-PARTY-LICENSES.md](../PeachDrawing.Text.Data/THIRD-PARTY-LICENSES.md) for their notices.

## PDFsharp (derived font-file readers)

- **Location:** [`Internal/Fonts/`](Internal/Fonts/) and [`Internal/Fonts/OpenType/`](Internal/Fonts/OpenType/): the OpenType/TrueType table readers, the font resolver contracts and the subsetting writer derive from the PDFsharp project's font code. The 22 files that derive from it carry the PDFsharp header (copyright, authors, project URL and the full MIT permission notice) unchanged at the top of the file.
- **License file:** [`Internal/Fonts/OpenType/LICENSE.md`](Internal/Fonts/OpenType/LICENSE.md)
- **License:** MIT

```
## MIT License

Copyright (c) 2001-2024 empira Software GmbH, Troisdorf (Cologne Area), Germany
Copyright (c) 2017-2026 Justin Haygood

http://docs.pdfsharp.net

MIT License

Permission is hereby granted, free of charge, to any person obtaining a
copy of this software and associated documentation files (the "Software"),
to deal in the Software without restriction, including without limitation
the rights to use, copy, modify, merge, publish, distribute, sublicense,
and/or sell copies of the Software, and to permit persons to whom the
Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included
in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL
THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING
FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER
DEALINGS IN THE SOFTWARE.
```

## FreeType (ported TrueType bytecode interpreter and CFF loader)

Portions of this software are copyright © 1996-2026 The FreeType Project (https://freetype.org). All rights reserved.

This software is based in part on the work of the FreeType Team.

- **Location:** [`Internal/Hinting/FreeType/`](Internal/Hinting/FreeType/): the TrueType bytecode interpreter and glyph loader used for grid-fitting (hinting) outlines, ported to C# from FreeType 2.14.3 (`ttinterp`, `ttobjs`, `ttgload`, `ttpload`, `ttgxvar`, `ftcalc` and the part of `fttrigon` those need). Nothing derived from FreeType lives anywhere else in the package. Each ported file begins with the header of the FreeType file it derives from, unchanged, followed by a line saying it was ported to C# and modified.
- **License file:** [`Internal/Hinting/FreeType/FTL.TXT`](Internal/Hinting/FreeType/FTL.TXT), the FreeType Project License exactly as distributed by FreeType (it ships in this package unaltered)
- **Changes from the original:** recorded, per file, in [`Internal/Hinting/FreeType/PORTING-NOTES.md`](Internal/Hinting/FreeType/PORTING-NOTES.md), which also names the FreeType release ported (VER-2-14-3)
- **License:** the FreeType Project License (FTL), a permissive BSD-style license with a credit clause. FreeType is dual-licensed under the FTL or the GNU GPL version 2; PeachDrawing.Text uses it under the FTL only. The FTL does not restrict the license of the rest of this package, and does not permit using the names of the FreeType authors or contributors to promote a product without their written permission.

An application that redistributes this package in binary form has to say, in its documentation, that its software is based in part on the work of the FreeType Team. The credit line above is the text FreeType suggests for it.

### Adobe's CFF engine (part of FreeType)

- **Location:** the `Ps*.cs` files of [`Internal/Hinting/FreeType/`](Internal/Hinting/FreeType/), the C# port of the `psaux` module of FreeType 2.14.3 (`psarrst`, `psblues`, `psfixed`, `psfont`, `psft`, `pshints`, `psintrp`, `psstack`, `psglue`, `pserror`, `psread`), which Adobe Systems Incorporated contributed to FreeType. It grid-fits CFF (PostScript) outlines. The files that load a CFF font around it (`Cff*.cs`) derive from FreeType's own `cff` module.
- **Copyright:** Copyright 2006-2014 Adobe Systems Incorporated (the years differ by file; each ported file begins with the header of the C file it derives from, unchanged).
- **License:** the FreeType Project License (`FTL.TXT`, above), with an additional patent licence grant. The header says that the work is made available under the FreeType Project License, and that each contributor grants everyone who exercises the permissions of that licence a perpetual, worldwide, non-exclusive, no-charge, royalty-free, irrevocable patent licence to make, have made, use, offer to sell, sell, import and otherwise transfer the work, for the patent claims the contributor can license that its contribution necessarily infringes; and that the patent licences a licensee holds terminate as of the date on which the licensee starts patent litigation against any entity alleging that the work or a contribution in it infringes a patent. Using, modifying or distributing the work means accepting the FreeType Project License and that grant.
- **Changes from the original:** recorded, per file, in [`Internal/Hinting/FreeType/PORTING-NOTES.md`](Internal/Hinting/FreeType/PORTING-NOTES.md). Only the parts for CFF and CFF2 (variable CFF) fonts were ported; the parts for Type 1 fonts were not.

## HarfBuzz (ported Arabic/Syriac joining state machine)

- **Location:** [`src/drawing/PeachDrawing.Text/Internal/Text/Shaping/Arabic/ArabicJoiningStateTable.cs`](Internal/Text/Shaping/Arabic/ArabicJoiningStateTable.cs), [`src/drawing/PeachDrawing.Text/Internal/Text/Shaping/Arabic/ArabicJoiningShaper.cs`](Internal/Text/Shaping/Arabic/ArabicJoiningShaper.cs) — a line-by-line C# port of the cursive-joining state machine (`arabic_state_table`/`arabic_joining`), not merely inspired by it
- **Upstream source:** [HarfBuzz](https://github.com/harfbuzz/harfbuzz), `src/hb-ot-shaper-arabic.cc`, retrieved 2026-09-04 from the `main` branch
- **License:** the "Old MIT" license HarfBuzz is licensed under project-wide (see HarfBuzz's own [`COPYING`](https://github.com/harfbuzz/harfbuzz/blob/main/COPYING)) — functionally MIT-equivalent, reproduced in full below

Each ported file's header reproduces this exact notice (as it appeared in the original `hb-ot-shaper-arabic.cc`), plus a comment naming the specific upstream function it was ported from:

```
Copyright © 2010,2012  Google, Inc.

 This is part of HarfBuzz, a text shaping library.

Permission is hereby granted, without written agreement and without
license or royalty fees, to use, copy, modify, and distribute this
software and its documentation for any purpose, provided that the
above copyright notice and the following two paragraphs appear in
all copies of this software.

IN NO EVENT SHALL THE COPYRIGHT HOLDER BE LIABLE TO ANY PARTY FOR
DIRECT, INDIRECT, SPECIAL, INCIDENTAL, OR CONSEQUENTIAL DAMAGES
ARISING OUT OF THE USE OF THIS SOFTWARE AND ITS DOCUMENTATION, EVEN
IF THE COPYRIGHT HOLDER HAS BEEN ADVISED OF THE POSSIBILITY OF SUCH
DAMAGE.

THE COPYRIGHT HOLDER SPECIFICALLY DISCLAIMS ANY WARRANTIES, INCLUDING,
BUT NOT LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND
FITNESS FOR A PARTICULAR PURPOSE.  THE SOFTWARE PROVIDED HEREUNDER IS
ON AN "AS IS" BASIS, AND THE COPYRIGHT HOLDER HAS NO OBLIGATION TO
PROVIDE MAINTENANCE, SUPPORT, UPDATES, ENHANCEMENTS, OR MODIFICATIONS.

Google Author(s): Behdad Esfahbod
```

Everything else in `src/drawing/PeachDrawing.Text/Internal/Text/Shaping/Arabic/` (`ArabicJoiningForm.cs`) is original PeachPDF code (BSD 3-Clause, the project's own license) written to consume the ported state machine — not itself derived from HarfBuzz, so it carries no HarfBuzz notice.


## HarfBuzz (ported GPOS cursive attachment formula)

- **Location:** [`src/drawing/PeachDrawing.Text/Internal/Text/GposPositioner.cs`](Internal/Text/GposPositioner.cs) — the `TryApplyCursivePair` method's main-direction (X) correction only (the surrounding dispatch/iteration and the cross-direction Y correction are original PeachPDF code)
- **Upstream source:** [HarfBuzz](https://github.com/harfbuzz/harfbuzz), `src/OT/Layout/GPOS/CursivePosFormat1.hh` (`CursivePosFormat1::apply`, the `HB_DIRECTION_RTL` branch of its main-direction adjustment), retrieved 2026-09-04 from the `main` branch
- **License:** the "Old MIT" license HarfBuzz is licensed under project-wide (see HarfBuzz's own [`COPYING`](https://github.com/harfbuzz/harfbuzz/blob/main/COPYING)) — functionally MIT-equivalent. This specific file carries no individual per-file header (true of most files under `src/OT/Layout/`), so the notice below is HarfBuzz's own project-wide one from `COPYING`, naming every contributor `COPYING` lists rather than one individual file's own (narrower) header:

```
Copyright © 2010-2022  Google, Inc.
Copyright © 2015-2020  Ebrahim Byagowi
Copyright © 2019,2020  Facebook, Inc.
Copyright © 2012,2015  Mozilla Foundation
Copyright © 2011  Codethink Limited
Copyright © 2008,2010  Nokia Corporation and/or its subsidiary(-ies)
Copyright © 2009  Keith Stribley
Copyright © 2011  Martin Hosken and SIL International
Copyright © 2007  Chris Wilson
Copyright © 2005,2006,2020,2021,2022,2023  Behdad Esfahbod
Copyright © 2004,2007,2008,2009,2010,2013,2021,2022,2023  Red Hat, Inc.
Copyright © 1998-2005  David Turner and Werner Lemberg
Copyright © 2016  Igalia S.L.
Copyright © 2022  Matthias Clasen
Copyright © 2018,2021  Khaled Hosny
Copyright © 2018,2019,2020  Adobe, Inc
Copyright © 2013-2015  Alexei Podtelezhnikov

For full copyright notices consult the individual files in the package.

Permission is hereby granted, without written agreement and without
license or royalty fees, to use, copy, modify, and distribute this
software and its documentation for any purpose, provided that the
above copyright notice and the following two paragraphs appear in
all copies of this software.

IN NO EVENT SHALL THE COPYRIGHT HOLDER BE LIABLE TO ANY PARTY FOR
DIRECT, INDIRECT, SPECIAL, INCIDENTAL, OR CONSEQUENTIAL DAMAGES
ARISING OUT OF THE USE OF THIS SOFTWARE AND ITS DOCUMENTATION, EVEN
IF THE COPYRIGHT HOLDER HAS BEEN ADVISED OF THE POSSIBILITY OF SUCH
DAMAGE.

THE COPYRIGHT HOLDER SPECIFICALLY DISCLAIMS ANY WARRANTIES, INCLUDING,
BUT NOT LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND
FITNESS FOR A PARTICULAR PURPOSE.  THE SOFTWARE PROVIDED HEREUNDER IS
ON AN "AS IS" BASIS, AND THE COPYRIGHT HOLDER HAS NO OBLIGATION TO
PROVIDE MAINTENANCE, SUPPORT, UPDATES, ENHANCEMENTS, OR MODIFICATIONS.
```

A first implementation of this method derived its own formula directly from the OpenType spec's prose
instead of porting HarfBuzz's real algorithm, and was wrong against a real font (see this fix's own
recent-fixes entry) — replaced with this direct port once the divergence was found.


## HarfBuzz (ported Universal Shaping Engine algorithm)

- **Location:** [`src/drawing/PeachDrawing.Text/Internal/Text/Shaping/Use/UseSyllableScanner.cs`](Internal/Text/Shaping/Use/UseSyllableScanner.cs) (a hand-written scanner implementing the same grammar as the ported `.rl` source below, standing in for HarfBuzz's own Ragel-generated state machine since this repo has no Ragel toolchain) and [`src/drawing/PeachDrawing.Text/Internal/Text/Shaping/Use/UseReorderer.cs`](Internal/Text/Shaping/Use/UseReorderer.cs) (`ReorderSyllable`, a line-by-line port of `reorder_syllable_use`)
- **Upstream source:** [HarfBuzz](https://github.com/harfbuzz/harfbuzz) — the syllable grammar from `src/hb-ot-shaper-use-machine.rl`, the reorder algorithm from `src/hb-ot-shaper-use.cc` (`reorder_syllable_use`), both retrieved 2026-09-05 from the `main` branch
- **License:** the "Old MIT" license HarfBuzz is licensed under project-wide (see HarfBuzz's own [`COPYING`](https://github.com/harfbuzz/harfbuzz/blob/main/COPYING)) — functionally MIT-equivalent, reproduced below

Both upstream files carry the same header notice, reproduced in each ported file:

```
Copyright © 2015  Mozilla Foundation.
Copyright © 2015  Google, Inc.

 This is part of HarfBuzz, a text shaping library.

Permission is hereby granted, without written agreement and without
license or royalty fees, to use, copy, modify, and distribute this
software and its documentation for any purpose, provided that the
above copyright notice and the following two paragraphs appear in
all copies of this software.

IN NO EVENT SHALL THE COPYRIGHT HOLDER BE LIABLE TO ANY PARTY FOR
DIRECT, INDIRECT, SPECIAL, INCIDENTAL, OR CONSEQUENTIAL DAMAGES
ARISING OUT OF THE USE OF THIS SOFTWARE AND ITS DOCUMENTATION, EVEN
IF THE COPYRIGHT HOLDER HAS BEEN ADVISED OF THE POSSIBILITY OF SUCH
DAMAGE.

THE COPYRIGHT HOLDER SPECIFICALLY DISCLAIMS ANY WARRANTIES, INCLUDING,
BUT NOT LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND
FITNESS FOR A PARTICULAR PURPOSE.  THE SOFTWARE PROVIDED HEREUNDER IS
ON AN "AS IS" BASIS, AND THE COPYRIGHT HOLDER HAS NO OBLIGATION TO
PROVIDE MAINTENANCE, SUPPORT, UPDATES, ENHANCEMENTS, OR MODIFICATIONS.

Mozilla Author(s): Jonathan Kew
Google Author(s): Behdad Esfahbod
```

`UseCategoryClassifier.cs` ports the category-derivation *algorithm* from HarfBuzz's build-time
generator script (`src/gen-use-table.py`, same upstream project/license) rather than any single
runtime `.cc`/`.hh` file — that script's own predicates are what this class's
`is_BASE`/`is_VOWEL`/etc.-equivalent branches are ported from, since the runtime category lookup
itself (`hb-ot-shaper-use-table.hh`) is a bit-packed lookup trie with no human-readable per-codepoint
mapping to port from directly (see that class's own remarks). `gen-use-table.py` carries no individual
per-file header (true of most build-time/tooling scripts under `src/`), so - same as the cursive
attachment port above - it falls under HarfBuzz's own project-wide notice from `COPYING`, naming every
contributor `COPYING` lists rather than one individual file's own (narrower) header; see that section
above for the full text (identical here). Everything else in `src/drawing/PeachDrawing.Text/Internal/Text/Shaping/Use/`
(`UseCategory.cs`, `UseSyllableType.cs`, `UseSyllable.cs`) is original PeachPDF code (BSD 3-Clause, the
project's own license) written to consume the ported algorithm — not itself derived from HarfBuzz, so
it carries no HarfBuzz notice.

## HarfBuzz (ported Khmer shaper)

- **Location:** [`src/drawing/PeachDrawing.Text/Internal/Text/Shaping/Khmer/KhmerSyllableScanner.cs`](Internal/Text/Shaping/Khmer/KhmerSyllableScanner.cs) (a hand-written scanner implementing the same grammar as the ported `.rl` source below, standing in for HarfBuzz's own Ragel-generated state machine, the same reason `UseSyllableScanner.cs` above is hand-written) and [`src/drawing/PeachDrawing.Text/Internal/Text/Shaping/Khmer/KhmerReorderer.cs`](Internal/Text/Shaping/Khmer/KhmerReorderer.cs) (`ReorderSyllable`, a line-by-line port of `reorder_consonant_syllable`/`reorder_syllable_khmer`)
- **Upstream source:** [HarfBuzz](https://github.com/harfbuzz/harfbuzz) — the syllable grammar from `src/hb-ot-shaper-khmer-machine.rl`, the reorder algorithm from `src/hb-ot-shaper-khmer.cc` (`reorder_consonant_syllable`/`reorder_syllable_khmer`), both retrieved 2026-09-27 from commit `409c467b8259ad5fcc3fdcc477a1796fec256853` of the `main` branch (see [`PORTING-NOTES.md`](Internal/Text/Shaping/Khmer/PORTING-NOTES.md) alongside these files)
- **License:** the "Old MIT" license HarfBuzz is licensed under project-wide (see HarfBuzz's own [`COPYING`](https://github.com/harfbuzz/harfbuzz/blob/main/COPYING)) — functionally MIT-equivalent, reproduced below

Both upstream files carry the same header notice, reproduced in each ported file:

```
Copyright © 2011,2012  Google, Inc.

 This is part of HarfBuzz, a text shaping library.

Permission is hereby granted, without written agreement and without
license or royalty fees, to use, copy, modify, and distribute this
software and its documentation for any purpose, provided that the
above copyright notice and the following two paragraphs appear in
all copies of this software.

IN NO EVENT SHALL THE COPYRIGHT HOLDER BE LIABLE TO ANY PARTY FOR
DIRECT, INDIRECT, SPECIAL, INCIDENTAL, OR CONSEQUENTIAL DAMAGES
ARISING OUT OF THE USE OF THIS SOFTWARE AND ITS DOCUMENTATION, EVEN
IF THE COPYRIGHT HOLDER HAS BEEN ADVISED OF THE POSSIBILITY OF SUCH
DAMAGE.

THE COPYRIGHT HOLDER SPECIFICALLY DISCLAIMS ANY WARRANTIES, INCLUDING,
BUT NOT LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND
FITNESS FOR A PARTICULAR PURPOSE.  THE SOFTWARE PROVIDED HEREUNDER IS
ON AN "AS IS" BASIS, AND THE COPYRIGHT HOLDER HAS NO OBLIGATION TO
PROVIDE MAINTENANCE, SUPPORT, UPDATES, ENHANCEMENTS, OR MODIFICATIONS.

Google Author(s): Behdad Esfahbod
```

`KhmerCategoryClassifier.cs` ports the category-derivation *algorithm* from HarfBuzz's build-time
generator script (`src/gen-indic-table.py`, same upstream project/license) rather than any single
runtime `.cc`/`.hh` file — that script's own `category_map`/`category_overrides`/`position_map`
tables and its Khmer-block matra-to-position-category rewrite are what this class's own
category-derivation logic is ported from (see that class's own remarks and `PORTING-NOTES.md`).
`gen-indic-table.py` carries no individual per-file header (true of most build-time/tooling scripts
under `src/`), so it falls under HarfBuzz's own project-wide notice from `COPYING`, naming every
contributor `COPYING` lists rather than one individual file's own (narrower) header; see the cursive
attachment section above for the full text (identical here). Everything else in
`src/drawing/PeachDrawing.Text/Internal/Text/Shaping/Khmer/` (`KhmerSyllableType.cs`, `KhmerSyllable.cs`, and
`src/drawing/PeachDrawing.Text/Unicode/KhmerCategory.cs`) is original PeachPDF code (BSD 3-Clause, the
project's own license) written to consume the ported algorithm — not itself derived from HarfBuzz, so
it carries no HarfBuzz notice.


## fontTools (WOFF2 glyph-table reconstruction)

- **Location:** [`Internal/Fonts/Woff2Converter.cs`](Internal/Fonts/Woff2Converter.cs): the reconstruction of the transformed `glyf` table (the triplet decoding and its sign helper, the 4-byte-aligned bounding-box bitmap size and the separate instruction stream) follows fontTools' `WOFF2GlyfTable`. The rest of the file (the WOFF2 header and table directory, the known-tag list, the `loca` reconstruction and the OpenType file rebuild) is written to the W3C WOFF2 specification.
- **Upstream source:** [fontTools](https://github.com/fonttools/fonttools), `Lib/fontTools/ttLib/woff2.py` (`WOFF2GlyfTable._decodeTriplets` and its nested `withSign`)
- **License:** MIT

```
MIT License

Copyright (c) 2017 Just van Rossum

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

The FreeType Project LICENSE
                    ----------------------------

                            2006-Jan-27

                    Copyright 1996-2002, 2006 by
          David Turner, Robert Wilhelm, and Werner Lemberg



Introduction
============

  The FreeType  Project is distributed in  several archive packages;
  some of them may contain, in addition to the FreeType font engine,
  various tools and  contributions which rely on, or  relate to, the
  FreeType Project.

  This  license applies  to all  files found  in such  packages, and
  which do not  fall under their own explicit  license.  The license
  affects  thus  the  FreeType   font  engine,  the  test  programs,
  documentation and makefiles, at the very least.

  This  license   was  inspired  by  the  BSD,   Artistic,  and  IJG
  (Independent JPEG  Group) licenses, which  all encourage inclusion
  and  use of  free  software in  commercial  and freeware  products
  alike.  As a consequence, its main points are that:

    o We don't promise that this software works. However, we will be
      interested in any kind of bug reports. (`as is' distribution)

    o You can  use this software for whatever you  want, in parts or
      full form, without having to pay us. (`royalty-free' usage)

    o You may not pretend that  you wrote this software.  If you use
      it, or  only parts of it,  in a program,  you must acknowledge
      somewhere  in  your  documentation  that  you  have  used  the
      FreeType code. (`credits')

  We  specifically  permit  and  encourage  the  inclusion  of  this
  software, with  or without modifications,  in commercial products.
  We  disclaim  all warranties  covering  The  FreeType Project  and
  assume no liability related to The FreeType Project.


  Finally,  many  people  asked  us  for  a  preferred  form  for  a
  credit/disclaimer to use in compliance with this license.  We thus
  encourage you to use the following text:

   """
    Portions of this software are copyright © <year> The FreeType
    Project (https://freetype.org).  All rights reserved.
   """

  Please replace <year> with the value from the FreeType version you
  actually use.


Legal Terms
===========

0. Definitions
--------------

  Throughout this license,  the terms `package', `FreeType Project',
  and  `FreeType  archive' refer  to  the  set  of files  originally
  distributed  by the  authors  (David Turner,  Robert Wilhelm,  and
  Werner Lemberg) as the `FreeType Project', be they named as alpha,
  beta or final release.

  `You' refers to  the licensee, or person using  the project, where
  `using' is a generic term including compiling the project's source
  code as  well as linking it  to form a  `program' or `executable'.
  This  program is  referred to  as  `a program  using the  FreeType
  engine'.

  This  license applies  to all  files distributed  in  the original
  FreeType  Project,   including  all  source   code,  binaries  and
  documentation,  unless  otherwise  stated   in  the  file  in  its
  original, unmodified form as  distributed in the original archive.
  If you are  unsure whether or not a particular  file is covered by
  this license, you must contact us to verify this.

  The FreeType  Project is copyright (C) 1996-2000  by David Turner,
  Robert Wilhelm, and Werner Lemberg.  All rights reserved except as
  specified below.

1. No Warranty
--------------

  THE FREETYPE PROJECT  IS PROVIDED `AS IS' WITHOUT  WARRANTY OF ANY
  KIND, EITHER  EXPRESS OR IMPLIED,  INCLUDING, BUT NOT  LIMITED TO,
  WARRANTIES  OF  MERCHANTABILITY   AND  FITNESS  FOR  A  PARTICULAR
  PURPOSE.  IN NO EVENT WILL ANY OF THE AUTHORS OR COPYRIGHT HOLDERS
  BE LIABLE  FOR ANY DAMAGES CAUSED  BY THE USE OR  THE INABILITY TO
  USE, OF THE FREETYPE PROJECT.

2. Redistribution
-----------------

  This  license  grants  a  worldwide, royalty-free,  perpetual  and
  irrevocable right  and license to use,  execute, perform, compile,
  display,  copy,   create  derivative  works   of,  distribute  and
  sublicense the  FreeType Project (in  both source and  object code
  forms)  and  derivative works  thereof  for  any  purpose; and  to
  authorize others  to exercise  some or all  of the  rights granted
  herein, subject to the following conditions:

    o Redistribution of  source code  must retain this  license file
      (`FTL.TXT') unaltered; any  additions, deletions or changes to
      the original  files must be clearly  indicated in accompanying
      documentation.   The  copyright   notices  of  the  unaltered,
      original  files must  be  preserved in  all  copies of  source
      files.

    o Redistribution in binary form must provide a  disclaimer  that
      states  that  the software is based in part of the work of the
      FreeType Team,  in  the  distribution  documentation.  We also
      encourage you to put an URL to the FreeType web page  in  your
      documentation, though this isn't mandatory.

  These conditions  apply to any  software derived from or  based on
  the FreeType Project,  not just the unmodified files.   If you use
  our work, you  must acknowledge us.  However, no  fee need be paid
  to us.

3. Advertising
--------------

  Neither the  FreeType authors and  contributors nor you  shall use
  the name of the  other for commercial, advertising, or promotional
  purposes without specific prior written permission.

  We suggest,  but do not require, that  you use one or  more of the
  following phrases to refer  to this software in your documentation
  or advertising  materials: `FreeType Project',  `FreeType Engine',
  `FreeType library', or `FreeType Distribution'.

  As  you have  not signed  this license,  you are  not  required to
  accept  it.   However,  as  the FreeType  Project  is  copyrighted
  material, only  this license, or  another one contracted  with the
  authors, grants you  the right to use, distribute,  and modify it.
  Therefore,  by  using,  distributing,  or modifying  the  FreeType
  Project, you indicate that you understand and accept all the terms
  of this license.

4. Contacts
-----------

  There are two mailing lists related to FreeType:

    o freetype@nongnu.org

      Discusses general use and applications of FreeType, as well as
      future and  wanted additions to the  library and distribution.
      If  you are looking  for support,  start in  this list  if you
      haven't found anything to help you in the documentation.

    o freetype-devel@nongnu.org

      Discusses bugs,  as well  as engine internals,  design issues,
      specific licenses, porting, etc.

  Our home page can be found at

    https://freetype.org


--- end of FTL.TXT ---

# Third-Party Licenses (PeachDrawing.Text.Data)

PeachDrawing.Text.Data is BSD 3-Clause-licensed (see [LICENSE](../../LICENSE)), the same as PeachDrawing.Text and PeachPDF, but the data it embeds carries its own, separate license terms. This document collects those licenses, alongside where each component lives, and ships inside the NuGet package so the notices travel with the binaries.

This package holds the data half of what used to be embedded directly in PeachDrawing.Text; the reader classes that consume it (`BidiClassTable`, `WordDictionary`, `HyphenationEngine`, and so on) still live in `PeachDrawing.Text`, under `PeachDrawing.Text.Internal.Text`, and are named where relevant below. See `PeachDrawing.Text`'s own [THIRD-PARTY-LICENSES.md](../PeachDrawing.Text/THIRD-PARTY-LICENSES.md) for the code-level third-party notices (PDFsharp, FreeType, HarfBuzz) that stayed with that package.

## Unicode Character Database (text-processing data tables)

- **Location:** [`Internal/Text/Resources/Bidi/`](Internal/Text/Resources/Bidi/) — `DerivedBidiClass.txt.br`, `BidiBrackets.txt.br`, `BidiMirroring.txt.br` (consumed by `PeachDrawing.Text.Internal.Text.Bidi.BidiClassTable`/`BidiBrackets`/`BidiMirroring`); [`Internal/Text/Resources/VerticalOrientation/`](Internal/Text/Resources/VerticalOrientation/) — `VerticalOrientation.txt.br` (`PeachDrawing.Text.Internal.Text.VerticalOrientationTable`); [`Internal/Text/Resources/Script/`](Internal/Text/Resources/Script/) — `Scripts.txt.br` (`PeachDrawing.Text.Internal.Text.ScriptTable`); [`Internal/Text/Resources/ArabicJoining/`](Internal/Text/Resources/ArabicJoining/) — `DerivedJoiningType.txt.br` (`PeachDrawing.Text.Internal.Text.ArabicShapingTable`); [`Internal/Text/Resources/Use/`](Internal/Text/Resources/Use/) — `IndicSyllabicCategory.txt.br`/`IndicPositionalCategory.txt.br` (`PeachDrawing.Text.Internal.Text.IndicSyllabicCategoryTable`/`IndicPositionalCategoryTable`). All Brotli-compressed. The line and text segmentation tables (UAX #14 and #29) are generated C# source instead, kept in `PeachDrawing.Text` itself (`Internal/Text/Segmentation/SegmentationData.g.cs`), since a WebAssembly host with no Brotli decoder still needs them.
- **Upstream source:** the Unicode Character Database (UCD), version 18.0.0, mirrored unmodified at [`assets/unicode/DerivedBidiClass.txt`](../../assets/unicode/DerivedBidiClass.txt), [`assets/unicode/BidiBrackets.txt`](../../assets/unicode/BidiBrackets.txt), [`assets/unicode/BidiMirroring.txt`](../../assets/unicode/BidiMirroring.txt), [`assets/unicode/VerticalOrientation.txt`](../../assets/unicode/VerticalOrientation.txt), [`assets/unicode/Scripts.txt`](../../assets/unicode/Scripts.txt), [`assets/unicode/DerivedJoiningType.txt`](../../assets/unicode/DerivedJoiningType.txt), [`assets/unicode/LineBreak.txt`](../../assets/unicode/LineBreak.txt), [`assets/unicode/EastAsianWidth.txt`](../../assets/unicode/EastAsianWidth.txt), [`assets/unicode/DerivedCoreProperties.txt`](../../assets/unicode/DerivedCoreProperties.txt), [`assets/unicode/GraphemeBreakProperty.txt`](../../assets/unicode/GraphemeBreakProperty.txt), [`assets/unicode/WordBreakProperty.txt`](../../assets/unicode/WordBreakProperty.txt), [`assets/unicode/SentenceBreakProperty.txt`](../../assets/unicode/SentenceBreakProperty.txt), [`assets/unicode/emoji-data.txt`](../../assets/unicode/emoji-data.txt), [`assets/unicode/emoji-variation-sequences.txt`](../../assets/unicode/emoji-variation-sequences.txt), [`assets/unicode/IndicSyllabicCategory.txt`](../../assets/unicode/IndicSyllabicCategory.txt), [`assets/unicode/IndicPositionalCategory.txt`](../../assets/unicode/IndicPositionalCategory.txt) — see [`assets/unicode/UnicodeCharacterDatabase.LICENSE.txt`](../../assets/unicode/UnicodeCharacterDatabase.LICENSE.txt)
- **Generation scripts:** [`assets/unicode/generate_bidi_tables.py`](../../assets/unicode/generate_bidi_tables.py), [`assets/unicode/generate_vertical_orientation_table.py`](../../assets/unicode/generate_vertical_orientation_table.py), [`assets/unicode/generate_script_table.py`](../../assets/unicode/generate_script_table.py), [`assets/unicode/generate_arabic_joining_table.py`](../../assets/unicode/generate_arabic_joining_table.py), [`assets/unicode/generate_segmentation_tables.py`](../../assets/unicode/generate_segmentation_tables.py) — each reparses its own UCD source file(s) above into the compact per-codepoint-range records the embedded resources actually ship, and each writes its output straight into this package's `Internal/Text/Resources/` rather than `PeachDrawing.Text`'s
- **Also present, not shipped:** `assets/unicode/BidiCharacterTest.txt`, the Unicode Consortium's own bidi conformance test suite, used only by `PeachDrawing.Text.Tests` to verify the Unicode Bidirectional Algorithm (UAX #9) implementation against real test vectors, as are `assets/unicode/LineBreakTest.txt`, `GraphemeBreakTest.txt`, `WordBreakTest.txt` and `SentenceBreakTest.txt` for UAX #14 and #29; `assets/unicode/ArabicShaping.txt`, kept alongside `DerivedJoiningType.txt` as the normative source that file is itself derived from, for provenance — neither is ever embedded in this package or its NuGet package
- **License:** [Unicode License v3](https://www.unicode.org/license.txt) ("Unicode® License Agreement — Data Files and Software")

Each UCD source file carries this notice in its own header, reproduced here rather than the full license text (see the license file linked above for that):

> © 2026 Unicode®, Inc. Unicode and the Unicode Logo are registered trademarks of Unicode, Inc. in the U.S. and other countries. For terms of use and license, see https://www.unicode.org/terms_of_use.html


## ICU word lists (Thai, Lao, Khmer and Burmese line breaking)

- **Location:** [`Internal/Text/Resources/Dictionaries/`](Internal/Text/Resources/Dictionaries/) — `thai.dict.br`, `lao.dict.br`, `khmer.dict.br` and `burmese.dict.br`, one embedded resource per script, read by `PeachDrawing.Text.Internal.Text.Segmentation.WordDictionary` (Brotli-compressed, like the other Unicode resources above; see that package's `Compression.BrotliDecompression` for the pluggable decoder on a host with no Brotli decoder of its own). Each is the word list of the break-iterator dictionary of the same script in ICU (`thaidict.txt`, `laodict.txt`, `khmerdict.txt`, `burmesedict.txt`), normalized (NFC, without zero width joiners), deduplicated and stored as a sorted, prefix-compressed list. They let the line breaking algorithm allow a break between the words of scripts that are written without spaces.
- **Upstream source:** [`icu4c/source/data/brkitr/dictionaries/`](https://github.com/unicode-org/icu/tree/release-78.3/icu4c/source/data/brkitr/dictionaries) of the ICU repository at the release tag `release-78.3`. The four files are not vendored: the generator downloads them from that tag and checks a SHA-256 for each.
- **Generation script:** [`assets/unicode/generate_dictionary_breaking.py`](../../assets/unicode/generate_dictionary_breaking.py)
- **Not used:** ICU's `cjdict.txt` (Chinese and Japanese break by the rules of the algorithm itself).

The ICU repository's `LICENSE` file, at that tag, puts the Thai and Khmer lists under the Unicode License v3 (they are ICU data: the header of each names Unicode, Inc., IBM and, for the Thai list, Apple), and gives the Lao and Burmese lists licenses of their own, reproduced below. Each license is reproduced in full for the list it covers.

### Thai and Khmer word lists: Unicode License v3

```
# Copyright (C) 2016 and later: Unicode, Inc. and others.
# License & terms of use: http://www.unicode.org/copyright.html
# Copyright (c) 2006-2015 International Business Machines Corporation,
# Apple Inc., and others. All Rights Reserved.       (thaidict.txt)

# Copyright (C) 2016 and later: Unicode, Inc. and others.
# License & terms of use: http://www.unicode.org/copyright.html
# Copyright (c) 2011-2015 International Business Machines Corporation
# and others. All Rights Reserved.                   (khmerdict.txt)
```

```
UNICODE LICENSE V3

COPYRIGHT AND PERMISSION NOTICE

Copyright © 2016-2025 Unicode, Inc.

NOTICE TO USER: Carefully read the following legal agreement. BY
DOWNLOADING, INSTALLING, COPYING OR OTHERWISE USING DATA FILES, AND/OR
SOFTWARE, YOU UNEQUIVOCALLY ACCEPT, AND AGREE TO BE BOUND BY, ALL OF THE
TERMS AND CONDITIONS OF THIS AGREEMENT. IF YOU DO NOT AGREE, DO NOT
DOWNLOAD, INSTALL, COPY, DISTRIBUTE OR USE THE DATA FILES OR SOFTWARE.

Permission is hereby granted, free of charge, to any person obtaining a
copy of data files and any associated documentation (the "Data Files") or
software and any associated documentation (the "Software") to deal in the
Data Files or Software without restriction, including without limitation
the rights to use, copy, modify, merge, publish, distribute, and/or sell
copies of the Data Files or Software, and to permit persons to whom the
Data Files or Software are furnished to do so, provided that either (a)
this copyright and permission notice appear with all copies of the Data
Files or Software, or (b) this copyright and permission notice appear in
associated Documentation.

THE DATA FILES AND SOFTWARE ARE PROVIDED "AS IS", WITHOUT WARRANTY OF ANY
KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF
MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT OF
THIRD PARTY RIGHTS.

IN NO EVENT SHALL THE COPYRIGHT HOLDER OR HOLDERS INCLUDED IN THIS NOTICE
BE LIABLE FOR ANY CLAIM, OR ANY SPECIAL INDIRECT OR CONSEQUENTIAL DAMAGES,
OR ANY DAMAGES WHATSOEVER RESULTING FROM LOSS OF USE, DATA OR PROFITS,
WHETHER IN AN ACTION OF CONTRACT, NEGLIGENCE OR OTHER TORTIOUS ACTION,
ARISING OUT OF OR IN CONNECTION WITH THE USE OR PERFORMANCE OF THE DATA
FILES OR SOFTWARE.

Except as contained in this notice, the name of a copyright holder shall
not be used in advertising or otherwise to promote the sale, use or other
dealings in these Data Files or Software without prior written
authorization of the copyright holder.

SPDX-License-Identifier: Unicode-3.0
```

### Lao word list (laodict.txt): BSD-style license

The list is by Brian Eugene Wilson and Robert Martin Campbell, from <https://github.com/rober42539/lao-dictionary>, with special thanks to Erik Mundall, Arlyta Keosamone and Bualong Nyoukmai; ICU derived its file from the version of that dictionary of November 22, 2020, and modified the header. The notice, conditions and disclaimer of its license:

```
Copyright (C) 2013 Brian Eugene Wilson, Robert Martin Campbell.
All rights reserved.

Redistribution and use in source and binary forms, with or without modification,
are permitted provided that the following conditions are met:

	Redistributions of source code must retain the above copyright notice, this
	list of conditions and the following disclaimer. Redistributions in binary
	form must reproduce the above copyright notice, this list of conditions and
	the following disclaimer in the documentation and/or other materials
	provided with the distribution.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND
ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE FOR
ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON
ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
```

### Burmese word list (burmesedict.txt): BSD-style license

The list is by LeRoy Benjamin Sharon, with special thanks to Robert Martin Campbell, from the Myanmar Karen Word Lists project (<https://github.com/kanyawtech/myanmar-karen-word-lists>); ICU modified the header, deleted duplicate entries and some entries with unusual characters. The notice, conditions and disclaimer of its license:

```
Copyright (c) 2013, LeRoy Benjamin Sharon
All rights reserved.

Redistribution and use in source and binary forms, with or without modification,
are permitted provided that the following conditions are met:

  Redistributions of source code must retain the above copyright notice, this
  list of conditions and the following disclaimer.

  Redistributions in binary form must reproduce the above copyright notice, this
  list of conditions and the following disclaimer in the documentation and/or
  other materials provided with the distribution.

  Neither the name Myanmar Karen Word Lists, nor the names of its
  contributors may be used to endorse or promote products derived from
  this software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND
ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE FOR
ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON
ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
```

## Hyphenation patterns (hyph-utf8 / CTAN)

- **Location:** [`Internal/Text/Resources/Patterns/`](Internal/Text/Resources/Patterns/) — one Brotli-compressed `hyph-<tag>.txt.br` file per language (73 files)
- **Upstream source:** the `hyph-utf8` package from CTAN, mirrored at [github.com/hyphenation/tex-hyphen](https://github.com/hyphenation/tex-hyphen), at commit [`5684c0f51c0b81133db2efbe60a408b4155a3ff5`](https://github.com/hyphenation/tex-hyphen/tree/5684c0f51c0b81133db2efbe60a408b4155a3ff5) (named in each file's header)
- **Modifications:** a file is not the upstream file byte for byte. It holds the pattern lines of upstream `hyph-utf8/tex/generic/hyph-utf8/patterns/txt/hyph-<tag>.pat.txt`, unchanged and in their order with blank lines dropped, under a comment header written in place of the `.tex` source's own: the title, copyright line, license notice and hyphenation minimums read from `patterns/tex/hyph-<tag>.tex`, the source, the retrieval date and the commit. The result is Brotli-compressed. No pattern is added, removed or changed. The minimums are the source's typesetting ones; `sh-cyrl`'s header said `left=1` (its generation minimum) because the script missed the typesetting value behind a trailing comment, and that one line was corrected to `left=2 right=2`, as `hyph-sh-cyrl.tex` states.
- **Regeneration/provenance script:** [`tools/Update-HyphenationPatterns.ps1`](../../tools/Update-HyphenationPatterns.ps1), pinned to that upstream commit for reproducibility; pass this package's `Internal/Text/Resources/Patterns/` as its `-OutputDirectory` (its default still names the folder's earlier place under `PeachDrawing.Text`)

Each language's original `hyph-<tag>.tex` source carries its own copyright and license notice (these patterns are contributed independently, by different authors, over several decades). `tools/Update-HyphenationPatterns.ps1` bundles **only permissively-licensed pattern sets** (MIT/LPPL/BSD-style/public-domain) and skips any whose resolved license is GPL/LGPL-family or unstated (see the script's `Test-PermissiveLicense` function) — consistent with this package's own BSD 3-Clause license. Each compressed pattern file also carries this same notice inline in its decompressed text header, alongside its title, copyright holder, and a source/retrieval-date/commit stamp.

The table below groups the 73 bundled languages by their exact license text, so each distinct notice is reproduced once rather than 73 times. Language tags correspond to `hyph-<tag>.txt.br` in the Patterns directory above.

> This is a point-in-time snapshot of what the pinned upstream commit contained when generated. If `tools/Update-HyphenationPatterns.ps1` is re-run against a newer commit, upstream files may have changed license text (or license status), and this section should be regenerated to match.

### MIT (standard boilerplate)

26 languages: `as, be, bn, cu, cy, da, et, fr, fur, ga, gu, hi, it, kn, la-x-classic, la-x-liturgic, lt, ml, mn-cyrl, mr, pms, rm, sl, ta, te, tk`

> Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions: The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software. THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

### MIT (standard boilerplate, typographic quotation marks around "AS IS" only)

2 languages: `af, es`

> Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions: The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software. THE SOFTWARE IS PROVIDED “AS IS”, WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

### MIT (standard boilerplate, typographic quotation marks)

12 languages: `cop, de-1901, de-1996, de-ch-1901, en-gb, la, oc, or, pa, pi, sq, zh-latn-pinyin`

> Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the “Software”), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions: The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software. THE SOFTWARE IS PROVIDED “AS IS”, WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

### MIT (by reference)

6 languages: `el-monoton, el-polyton, fi-x-school, grc, ka, nl`

> MIT — https://opensource.org/licenses/MIT

1 language: `sk`

> MIT — http://www.opensource.org/licenses/MIT

1 language: `mul-ethi`

> This file is available under the terms of the MIT licence. Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the “Software”), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions: The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software. THE SOFTWARE IS PROVIDED “AS IS”, WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

### LaTeX Project Public License (LPPL)

4 languages: `ca, eo, sh-cyrl, sh-latn`

> LPPL 1 or later — https://latex-project.org/lppl/

1 language: `tr`

> LPPL 1 or later — https://latex-project.org/lppl/lppl-1-0.html

1 language: `uk`

> LPPL — https://latex-project.org/lppl/

1 language: `sv`

> LPPL 1.2 or later

1 language: `ru`

> LPPL 1.2 or later — https://latex-project.org/lppl/

1 language: `is`

> LPPL 1.2 or later — http://www.latex-project.org/lppl.txt

1 language: `ia`

> LPPL 1.3 — https://latex-project.org/lppl/

1 language: `kmr`

> LPPL 1.3 — https://latex-project.org/lppl/lppl-1-3.html

1 language: `th`

> LPPL 1.3 or later — https://latex-project.org/lppl/

1 language: `hsb`

> LPPL 1.3 or later — http://www.latex-project.org/lppl.txt

### BSD-style "Data Files" license

2 languages: `eu, hr`

> Permission is hereby granted, free of charge, to any person obtaining a copy of this file and any associated documentation (the "Data Files") to deal in the Data Files without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, and/or sell copies of the Data Files, and to permit persons to whom the Data Files are furnished to do so, provided that (a) this copyright and permission notice appear with all copies of the Data Files, (b) this copyright and permission notice appear in associated documentation, and (c) there is clear notice in each modified Data File as well as in the documentation associated with the Data File(s) that the data has been modified. THE DATA FILES ARE PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT OF THIRD PARTY RIGHTS. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR HOLDERS INCLUDED IN THIS NOTICE BE LIABLE FOR ANY CLAIM, OR ANY SPECIAL INDIRECT OR CONSEQUENTIAL DAMAGES, OR ANY DAMAGES WHATSOEVER RESULTING FROM LOSS OF USE, DATA OR PROFITS, WHETHER IN AN ACTION OF CONTRACT, NEGLIGENCE OR OTHER TORTIOUS ACTION, ARISING OUT OF OR IN CONNECTION WITH THE USE OR PERFORMANCE OF THE DATA FILES. Except as contained in this notice, the name of a copyright holder shall not be used in advertising or otherwise to promote the sale, use or other dealings in these Data Files without prior written authorization of the copyright holder.

1 language: `pt`

> Redistribution and use in source and binary forms, with or without modification, are permitted provided that the following conditions are met: * Redistributions of source code must retain the above copyright notice, this list of conditions and the following disclaimer. * Redistributions in binary form must reproduce the above copyright notice, this list of conditions and the following disclaimer in the documentation and/or other materials provided with the distribution. * Neither the name of the University of Campinas, of the University of Minho nor the names of its contributors may be used to endorse or promote products derived from this software without specific prior written permission. THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE DISCLAIMED. IN NO EVENT SHALL PEDRO J. DE REZENDE OR J.JOAO DIAS ALMEIDA BE LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.

1 language: `bg`

> This software may be used, modified, copied, distributed, and sold, both in source and binary form provided that the above copyright notice and these terms are retained. The name of the author may not be used to endorse or promote products derived from this software without prior permission. THIS SOFTWARE IS PROVIDES "AS IS" AND ANY EXPRESS OR IMPLIED WARRANTIES ARE DISCLAIMED. IN NO EVENT SHALL THE AUTHOR BE LIABLE FOR ANY DAMAGES ARISING IN ANY WAY OUT OF THE USE OF THIS SOFTWARE.

### Public domain / unlicensed / freely-distributable

2 languages: `nb, nn`

> Copying and distribution of this file, with or without modification, are permitted in any medium without royalty, provided the copyright notice and this notice are preserved.

1 language: `en-us`

> Copying and distribution of this file, with or without modification, are permitted in any medium without royalty provided the copyright notice and this notice are preserved.

1 language: `pl`

> This macro file belongs to the public domain under the conditions specified by the author of TeX: “Macro files like PLAIN.TEX should not be changed in any way, except with respect to preloaded fonts, unless the changes are authorized by the authors of the macros.” — Donald E. Knuth

1 language: `kk`

> Public domain

1 language: `fi`

> Patterns may be freely distributed

1 language: `gl`

> Unlicence — https://unlicense.org/

1 language: `sa`

> You may freely use, copy, modify and/or distribute this file.

# Third-Party Licenses (PeachDrawing.PDF)

PeachDrawing.PDF is BSD 3-Clause-licensed (see [LICENSE](../../LICENSE)). The source it is built from includes the following third-party work, which carries its own terms. The notice ships inside the NuGet package so it travels with the binaries.

## PDFsharp (the PDF writing engine, adapted in-tree)

- **Location:** [`Engine/`](Engine/)
- **License file:** [`Engine/LICENSE.md`](Engine/LICENSE.md)
- **License:** MIT

The full text is in the license file above:

> Copyright (c) 2001-2024 empira Software GmbH, Troisdorf (Cologne Area), Germany
> Copyright (c) 2017-2026 Justin Haygood

## sRGB IEC61966-2.1 color profile (`Engine/Resources/ColorProfiles/sRGB2014.icc`)

Embedded as the output intent PDF/A and PDF/X documents require; its license text is `Engine/Resources/ColorProfiles/sRGB2014.LICENSE.txt` beside it.

## Adobe CMap resources (`Import/CMaps/PdfCMaps.bin`)

- **Source:** https://github.com/adobe-type-tools/cmap-resources
- **License:** BSD-3-Clause

The predefined CMaps of ISO 32000 (Japan1, GB1, CNS1 and Korea1) and the CID-to-Unicode tables derived from their Unicode CMaps, compiled into one embedded resource by the generator test in `PeachDrawing.PDF.Tests`:

> Copyright 1990-2023 Adobe. All rights reserved.
>
> Redistribution and use in source and binary forms, with or without
> modification, are permitted provided that the following conditions are
> met:
>
> Redistributions of source code must retain the above copyright notice,
> this list of conditions and the following disclaimer.
>
> Redistributions in binary form must reproduce the above copyright
> notice, this list of conditions and the following disclaimer in the
> documentation and/or other materials provided with the distribution.
>
> Neither the name of Adobe nor the names of its contributors may be
> used to endorse or promote products derived from this software without
> specific prior written permission.
>
> THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS
> "AS IS" AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT
> LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR
> A PARTICULAR PURPOSE ARE DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT
> HOLDER OR CONTRIBUTORS BE LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL,
> SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT
> LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE,
> DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY
> THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
> (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
> OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
