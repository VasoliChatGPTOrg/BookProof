# Klingon (tlhIngan Hol): notes for the translators

No expert has read this text. It is written from knowledge of the published lexicon (TKD, KGT, HolQeD, qep'a' lists), without a copy of
the books at hand. Words marked (?) should be looked up first by a reviewer.

## Orthography

- Okrand's transcription with its exact capitals: `D H I S Q` against `q`; `tlh`, `ch`, `gh`, `ng` are single letters; the letter `'` is the plain ASCII apostrophe.
- A sentence begins with the letter the word has: *paq yIpoSmoH*, never *Paq*. There are no capitals for headings.
- Quotation marks are “…”. The full stop, colon, comma, semicolon and `…` are used as in English, without a space before them.

## Form of commands

- A command or a button is an imperative: `yI-` for no object or a singular object, `tI-` for a plural object: *yIchoq* (Save), *choHmey tIlaj* (Accept the changes).
- *Hoch* alone counts as singular: *Hoch yIlaj*. The negative imperative takes `-Qo'`: *yIlajQo'* (Reject).
- Titles and names of panels are nouns, or a purpose clause with a noun: *'olmeH mIw* (Validation).
- The reader is one person: `bI-` and `Da-`. "Undo reverses it / restores them" is *Data'Ha'laH* (you can undo it).
- What happened is told with `-lu'pu'`: *paq choqlu'pu'* (the book was saved). What could not be done: *paq choqlaHbe' BookProof*, or *DachoqlaHbe'*.
  `-lu'` and `-laH` are both type 5 and never stand together: *lo'laHlu'* is wrong.

## Joining the arguments {0}

- A **count** stands before the noun, and the noun has no plural suffix: *{0} choH*. This is right for 0, 1, 2, 5 and 21. In a summary: *choHmey: {0}*.
  The verb of a counted noun stays without `lu-`: *{0} choH lo'lu'pu'*.
- A **number that names** a thing stands after it: *tlhegh {0}* (line 3), *tenwal {0}* (page 12), *mIw {0}* (stage 2).
- A **name** gets no suffix. Put a noun behind it that carries the suffix: *{0} ghItlhDaq* (in the document {0}), *{0} taDaq* (to the file {0}), or put it after a colon.
- The reason of an error follows a colon: *ta poSmoHlaHbe' BookProof: {0}*.
- Foreign words (EPUB, PDF, CSS, XHTML) take no Klingon suffix either: *EPUB paqDaq*, *CSS tIghmey*.

## Grammar that is easily wrong

- Object, verb, subject. Suffixes in the order 1 to 9: `-nIS` (2), `-choH -qa'` (3), `-moH` (4), `-lu' -laH` (5), `-chu' -law'` (6), `-pu' -ta' -taH` (7), `-DI' -chugh -pa' -vIS -mo' -bogh -meH -wI' -ghach` (9).
- `-vIS` always follows `-taH`. `-ghach` only after another suffix: *motlhmoHghach*, never *motlhghach*.
- With `-lu'` the thing is the object and stands first, also in a relative clause: *choH chuplu'bogh* (a proposed change), *choHmey lulajlu'pu'bogh* (the accepted changes, `lu-` for a plural object). *tu'lu'* is always without `lu-`.
- Adjectives follow the noun, and `-Daq`, `-mo'`, `-vaD` go on the adjective: *paq chu'Daq*.
- "Current" is `-vam`: *ghItlhvam* (the current document).

## Words with a fixed special meaning here

| English | Klingon | Parts |
| --- | --- | --- |
| Original | mung paq | *mung* origin + *paq* book |
| Revision | paq chu' | *paq* + *chu'* be new |
| Draft | ghItlhHom | *ghItlh* manuscript + `-Hom` minor |
| Document | ghItlh | manuscript |
| File | ta | record |
| Folder | buq | bag |
| Resource | jo | resources |
| Source | Hal | source |
| Code (view) | ngoq | code |
| Design (view) | HaSta | visual display |
| Split (view) | wavlu' | it is divided; in a sentence *jIH wavlu'bogh* |
| View | jIH | viewing screen |
| Panel / pane | SeHlaw / Qorwagh 'ay' | control panel / part of a window |
| Tab | 'echletHom | card |
| Ribbon | Ha'quj | sash |
| Workspace | vummeH pa' | room for working |
| Dialog | ghelmeH Qorwagh | window for asking |
| Comparison | cha' paq nuDmeH mIw | procedure for examining two books |
| Synchronization | tay'taHghach | staying together |
| Page | tenwal | page of a book (?) |
| Character, letter | ngutlh | written character |
| Paragraph | mu'tlhegh meS | published word: knot of sentences |
| Block | ngogh | block, lump |
| Element, item | Doch | thing |
| Tag | Doch per | label of a thing |
| Attribute | Doch De' | data of a thing |
| Property | Dotlh | state |
| Value | lo'laHghach | value |
| Class (CSS) | buv | classification; *Segh* is a type or category |
| Selector | wIvwI' | chooser |
| Style / formatting | tIgh / ngutlh tIgh | custom, manner / manner of the letters |
| Direct formatting | ngutlh tIgh mob | formatting that stands alone, without a name |
| Named style | tIgh pong ghajbogh | style that has a name |
| Style sheet | tIgh tetlh | list of styles |
| Colour / palette / theme | rItlh / rItlh tetlh / rItlh ghom | pigment / list / group of pigments |
| Contrast | rItlh chuq | distance between colours |
| Font | ngutlh tu'qom | published word: form of the letters |
| Size / zoom | juvmeH mI' / tInmoHmeH mI' | number for measuring / for enlarging |
| Width / height | chuq SaS / chuq chong | horizontal / vertical distance |
| Space, spacing | Daq chIm; ngutlh chIm | empty place; empty character |
| Margin / border | HeH / veH | edge / boundary |
| Layout | nab | plan |
| Alignment | mu'mey lurgh | direction of the words |
| Pixel | HaStay' | published word |
| Table / row / column / cell | wa'chaw / wev / war / pa'Hom | published words for table, row and column; little room |
| Column of text, column position in source code | tut | column, pillar |
| Software, script | nIqHom | published word: software |
| Contents (name, heading) | paq 'ay'mey | published term: parts of the book |
| Contents (in a sentence or compound), outline | 'ay' tetlh | list of sections; *paq 'ay'mey* would read as chapters there |
| Chapter / section | paq 'ay' / 'ay' | part of the book / part |
| Heading | 'ay' pong | name of a section |
| Reading order (spine) | laDmeH mIr | chain for reading |
| Manifest | jo tetlh | list of resources |
| Page break / section break | tenwal wavwI' / 'ay' wavwI' | divider |
| Marker, symbol | Degh | emblem, symbol |
| Anchor | Daq pong | name of a place |
| Link, reference | rarwI' | connector |
| Target / destination | DoS / ghoch | target / destination |
| Navigation document | chIjmeH ghItlh | manuscript for navigating |
| Package / container (EPUB) | EPUB ngaSwI' / EPUB ngaSwI'a' | container / great container |
| Metadata | paq De' | data of the book |
| Prefix (names) | moHaq | prefix |
| Namespace | pong ghom | group of names |
| File extension | pong bertlham | end of the name |
| Note / footnote / endnote | QInHom / bIng QInHom / bertlham QInHom | small message / below / at the end |
| Annotation | laDwI' QIn | reader's message |
| Highlight | wewmoH | make glow |
| Ink / stroke | ghItlhmeH rItlh / rItlh tlhegh | pigment for writing / line of pigment |
| Rule / stage / operation | chut / mIw / Qu' | law / step / task |
| Automation | De'wI' Qu' | task of the computer |
| Dry run | waHmeH mIw; verb *waH* | procedure for trying out |
| Preview | nungbogh jIH; command *choHpa' yIlegh* | preceding view; look before you change |
| Match | verb *rur*; counts *tu'lu'pu': {0}* | resemble; found |
| Regular expression / pattern | nejmeH nab / nejmeH chovnatlh | plan / specimen for searching |
| Replacement | tamwI' | substitute |
| Validation / finding | 'olmeH mIw / 'olwI' QIn | procedure for verifying / message of the verifier |
| Problem / error / warning / suggestion | Seng / Qagh / ghuH / qeS | trouble / error / alert / advice |
| Severity / category | Seng patlh / Segh | level of the trouble / kind |
| Current / stale (result) | chu' / ngo' | new / old |
| Proofing | Hol nuDmeH mIw | procedure for examining the language |
| Accessibility | laDlaHghach | ability to read |
| Alternative text | mIllogh luDelbogh mu'mey | words that describe the picture |
| Normalization | motlhmoHghach | making usual |
| Optimization / cleanup | nIvmoHghach / Say'moHghach | making superior / clean |
| Print | navDaq ghItlh | write on paper |
| Import / export | lI' / lab | transmit data to / away from a place |
| Copy / cut / paste | velqa' tlhap / pe' / velqa' lan | take a replica / cut / place the replica |
| Clipboard | velqa' buq | bag of the replica |
| Publish, declare | maq | proclaim |
| Settings, options | DuHmey | possibilities, options |
| Profile | DuH ghom | group of options |
| Browser (web) | De' leghwI' | viewer of data |
| Disk | De' jengva' | data plate |
| Encoding | ngutlh ngoq | code of the letters |
| Hexadecimal / decimal | 16 pat mI' / 10 pat mI' | number of the system of 16 / 10 |
| Upper case / lower case | ngutlh tIn / ngutlh mach | big / small letter |
| Bold / italic | ngutlh pI' / tlhe'bogh ngutlh | fat letter / letter that turns |
| Dash / hyphen / soft hyphen | tlheghHom / rarbogh tlheghHom / tlheghHom So'lu'bogh | small line / that connects / that is hidden |
| Quotation marks | jatlhmeH Deghmey | symbols for speaking |
| English language | DIvI' Hol | language of the Federation, the canon name |

Names of languages without a canon word stay in their own form: *srpski Hol*; its scripts are *ćirilica* and *latinica*.

## More words, from blocks 01 to 05

| English | Klingon | Parts |
| --- | --- | --- |
| Wrap / unwrap | vel / velHa' | cover / uncover |
| Override | jey | defeat |
| Inherited | SoSvo' Suqlu'pu' | acquired from the mother, the parent element |
| Root element | Doch'a' | the main thing |
| Scope | yoS | district |
| Confidence | DIch | certainty |
| Heuristic | loymeH chut | rule for guessing |
| Dependency / capability / module | wuv (verb) / laH / bobcho' | depend on / ability / module |
| Pin / unpin | ngaDmoH / ngaDHa'moH | make stable / unstable |
| Float, undock / redock | tlhabmoH / cheghmoH | set free / return |
| Source overview (line map) | Hal pu'jIn | map of the source |
| Serif / sans-serif | qamHom ghaj / qamHom Hutlh | has / lacks little feet |
| Monospace | ngutlh chuq rap | letters with the same distance |
| Ruler | juvwI' | measurer |
| Eraser | teqwI' | remover |
| Book design | paq HaSta | appearance of the book |
| Style library | tIgh tetlh | list of styles, the same word as style sheet and gallery |
| Em dash / en dash | tlheghHom tIq / tlheghHom ngaj | long / short small line |
| Nonbreaking space | rarbogh ngutlh chIm | empty character that connects |
| Unused / selected | lo'be'lu'bogh / wIvlu'pu'bogh | |

## More words, from blocks 07 to 12

| English | Klingon | Parts |
| --- | --- | --- |
| Print, print output (noun) | nav paq | paper book |
| Sheet side | nav Dop | side of the paper |
| Print diagnostics | nuDmeH De' | data for examining |
| Print engine, printer | ghItlhmeH jan | device for writing |
| PDF calibration anchor / calibrate | tenwal rarwI' / rar | connector of pages / connect |
| Reference rectangle | chovmeH meyrI' | square for assessing |
| Manual verification | 'olta'ghach | having verified |
| Fallback offset | chuq motlh | usual distance |
| Ambiguous | DuH law' (ghaj) | has many possibilities |
| Scene break | lut 'ay' wavwI' | divider of the parts of a story |
| Page map | tenwal pu'jIn | map of the pages |
| Duplicate, repeated passage | qaSqa'bogh mu'mey | words that occur again; the subject stands after the verb |
| Fold (paper) | wolmoH | crease, fold |
| Sort order | patlh | order, as of the alphabet |
| Prepare (the print) | chenmoH, choH | make, change; *ghuHmoH* means warn |
| Override of metadata | … tamwI' | substitute (author, title and so on) |
| Series | paq mIr | chain of books |
| Envelope | QIn buq | bag for a message |
| Trade convention | malja' tIgh | custom of business |
| Conformance (PDF/A) | pab | follow the rules |
| Script (writing) | ngutlh pat | system of letters |
| Ignore | buSHa' | disregard |
| Proofing provider | nuDwI' | examiner |
| Publication readiness | maqmeH Dotlh | state for proclaiming |
| Pencil / marker pen | ghItlhwI'Hom / wewmoHwI' | minor stylus / what makes glow |
| Blue / green / pink / yellow / amber | chal rItlh / Sor rItlh / Doq 'ej wov / SuD 'ej wov / Doq 'ej SuD | sky pigment / tree pigment / light red / light yellow-green / red and yellow |
| Pointer on the screen | jIH Degh | symbol on the screen |
| Reading progress | laDmeH Ser | progress for reading |
| Linked citation | Hal per rarlu'pu'bogh | citation that was connected |
| Reference scheme / coordinate | Quv pat / Quv | system of coordinates / coordinate |
| Observed / inferred / without provenance | leghlu'pu' / loylu'pu' / mung Sovbe'lu' | seen / guessed / the origin is unknown |
| Not placed | Daq Hutlh | lacks a place |
| Conflicting | ghoH | dispute |
| Correspondence (same passage in two schemes) | 'ay' rap | same section |
| Parallel (passage of another work) | rurbogh 'ay' | section that resembles |
| Reference scheme / reference systems | Hal Daq pat / Hal Daq patmey | system of source places |
| Decision (review) | wuqta'ghach | accomplished deciding (?) |
| Semantic, meaning | qech | idea |
| Punctuation | mu'tlhegh Deghmey | symbols of the sentence |
| Punctuation mark, plain | mu'tlhegh Degh motlh | usual symbol of the sentence |
| Backlink | cheghmeH rarwI' | connector for returning |
| Source fold | 'ay' SoQmoHghach | closing of a section |
| Limit | 'aqroS / rav | maximum / minimum |
| Leading pane | Devbogh Qorwagh 'ay' | part of the window that leads |
| Secure credential storage | pegh polmeH pat | system for keeping secrets |
| Demo | chovnatlh | specimen |
| Quarantine (macOS) | bot | block |
| Targets | ray' | irregular plural of DoS |
