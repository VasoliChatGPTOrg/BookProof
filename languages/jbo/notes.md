# Lojban (jbo): notes

## Orthography

- Latin letters of the CLL in lower case, with `'` inside words and `.` only for the pause: before a word that begins with a vowel (`.i`, `.e`, `.a`, `.ei`) and around names. No capitals. No English full stop, comma, colon or question mark.
- Sentences follow each other with `.i`. The first sentence has no `.i`. A line break is kept.
- `·`, `→`, `+`, `—`, `(…)` in pure data rows (`{0} · {1}`) are layout, not Lojban, and stay. Inside Lojban text a bracket is `to … toi`.
- `…` at the end of a caption is the software sign for "opens a dialog" or "is running" and stays.

## Grammar conventions

- **Commands and buttons**: a bare selbri whose x1 is the agent; the object follows as x2: `kargau lo cukta`. No `ko` in captions.
- **Instructions in sentences**: `ko` + selbri. "First do X" is `ko pamoi …`, "again" is `krefu …`.
- **What the program did**: `pu` + selbri without x1: `pu rejgau lo selgu'a`. "Cannot" is `na ka'e`, "need" is `sarcu` or `.ei`.
- **Labels**: a short selbri (`papri liste`), or a sumti with `lo` where a part has to be tied on with `pe`.
- **Numbers**: number directly before the selbri, right for every number: `{0} srera`, `{0} da`. Ordinals: `lo {0} moi linji`. A lone number is `li {0}`. Digits count as PA.
- **Names** (formats, files, programs): `la'o gy. EPUB .gy.` in sentences; the bare name in captions of a few words, after the selbri: `kargau EPUB`.
- **Inserted text**: file and style names `la'o gy. {0} .gy.`; literal text `zoi gy. {0} .gy.`; an inserted sentence, such as a reason, follows `.i`.
- **Languages and scripts**: `glico`, `dotco`, `fraso`, `latmo`, `slovo lerfu` (Cyrillic), `la .srpskis.` (Serbian).

## Lujvo

| Word | From | Meaning and places |
| --- | --- | --- |
| kargau | kalri gasnu | x1 opens x2 |
| ga'orgau | ganlo gasnu | x1 closes x2 |
| rejgau | vreji gasnu | x1 saves x2 (usual in Lojban computing) |
| gafygau | galfi gasnu | x1 edits x2 into x3 |
| basygau | basti gasnu | x1 puts x2 in the place of x3 |
| fukygau | fukpi gasnu | x1 makes the copy x2 of x3; so "copy X" is `fukygau fi X` |
| fukyvi'u | fukpi vimcu | x1 cuts x2 out of x3 and keeps a copy |
| fukse'a | fukpi setca | x1 pastes x2 into x3 |
| tolgau | to'e gasnu | x1 undoes the action x2 |
| refygau | krefu gasnu | x1 does x2 once more, redo |
| muvgau | muvdu gasnu | x1 moves x2 to x3 from x4 |
| cmegau | cmene gasnu | x1 gives the name x2 to x3; "rename X" is `cmegau fi X` |
| ningau | cnino gasnu | x1 updates, refreshes x2 |
| nerbei | nenri bevri | x1 imports x2 to x3 from x4 |
| barbei | bartu bevri | x1 exports x2 to x3 from x4 |
| purja'o | purci jarco | x1 previews x2 (shows it beforehand) to x3 |
| prigau | prina gasnu | x1 prints |
| gubgau | gubni gasnu | x1 publishes x2; also the publisher |
| rangau | ranji gasnu | x1 continues x2 |
| jongau | jorne gasnu | x1 joins, merges x2 with x3 |
| sepygau | sepli gasnu | x1 detaches x2 from x3; undock |
| sirgau | sirji gasnu | x1 aligns x2 |
| tamgau | tarmi gasnu | x1 gives the form x2 to x3; `se tamgau` is formatting |
| fadgau | fadni gasnu | x1 normalizes x2 |
| zengau, jdikygau | zenba / jdika gasnu | x1 increases / decreases x2 |
| stogau, tolstogau | stodi gasnu, to'e | x1 pins / unpins x2 |
| tolzanru | to'e zanru | x1 rejects x2 |
| zmanei | zmadu nelci | x1 prefers x2; `se zmanei` is a preference |
| datnyvei | datni vreji | file |
| datnyvau | datni vasru | folder |
| kracku | krasi cukta | "source book": the Original |
| gafcku | galfi cukta | "modified book": the Revision |
| zaslerpoi | zasni lerfu porsi | "temporary text": the Draft |
| cmacku | cmalu cukta | booklet |
| ckupau | cukta pagbu | chapter |
| ckusro | cukta sorcu | library |
| vlaste | valsi liste | dictionary |
| ckuvlaste | cukta valsi liste | index at the end of a book |
| selci'a | se ciska | document (written thing) |
| selgu'a | se gunka | project (thing worked on) |
| selcmi | se cmima | set, collection |
| lerpoi | lerfu porsi | text, string of characters |
| jufpoi | jufra porsi | paragraph |
| lertai | lerfu tarmi | font |
| nunpri | nu prina | edition, printing |
| nuncne | nu cenba | a change |
| nilbra | ni barda | size |
| korcanlu | korbi canlu | margin |
| cfacanlu | cfari canlu | indent, space at the start |
| samjo'e | skami jorne | x1 is a link to x2 |
| ci'astu | ciska stuzi | caret, the place where writing happens |
| cu'avla | cuxna valsi | CSS selector |
| tcitypau | tcita pagbu | element (part with a tag) |
| selkai | se ckaji | property |
| pirtcidu | pixra tcidu | x1 reads x2 from a picture: OCR; `se pirtcidu` is OCR text |
| vlajo'e | valsi jorne | hyphen |
| samselpla | skami se platu | program, script |
| bivmei | bi mei | byte, eight bits |
| cfagau | cfari gasnu | x1 starts x2 |
| tolgacri | to'e gacri | x1 no longer covers x2; unwrap |
| bragau, cmagau | barda / cmalu gasnu | x1 enlarges / compresses x2 |
| xagzengau | xamgu zenba gasnu | x1 improves, optimizes x2 |
| tolpolje | to'e polje | x1 is unfolded; expand, against `polje` collapse |
| milsnidu | milti snidu | x1 lasts x2 milliseconds |
| ricfoi | tricu foldi | forest |
| labyxu'e | blabi xunre | pink |

## Choices without a new word

- *Code* is `mifra` (encoded text of a plain text), *Design* is `se platu`, *Split* is `fendi`. `krasi` is the source text and also a cited source.
- *Style* is `tarmi`, *formatting* `se tamgau`, *theme* `skari morna`, *layout* `stuzi morna`, *structure* `stura`.
- *Rule* is `javni`; *profile* is `javni selcmi`, a set of rules. *Setting* is `se stika`, what is adjusted; *option* is `te cuxna`, what one chooses from.
- *Dry run* is `cipra gasnu`, *validation* `drani cipra`. *Stage* is `ve pruce`; the automation *plan* is `pruce liste`.
- *Resource* is `cukta datnyvei`, *manifest* `datnyvei liste`, *spine* `tcidu porsi`.
- *Tab* is `karda`, *window* `canko`, *ribbon* `dasri`, *panel* `tanbo`.
- *Typography* is `lerfu tadji`, *nonbreaking* `na'e porpi`, *hexadecimal* `paxamei ciste`, *encoding* `lerfu mifra`, *paste target* `te fukse'a`, *destination* `te muvgau` / `te barbei`.
- *OK* is the acknowledgement `je'e`, *Yes* `go'i`, *No* `na go'i`.
- *Applied* and *committed* are `se pilno`; *Undo* is `tolgau`, *Restore* `xruti`.

Written from memory of the CLL and the gismu list, without a parser and without a dictionary at hand. No fluent speaker has reviewed it.

| snigau | sinxa gasnu | x1 marks x2 with the sign x3 (blocks 13 to 18) |
| jisygau | jinsa gasnu | x1 cleans up x2 (blocks 13 to 18) |
| nacygau | namcu gasnu | x1 gives numbers to x2; `krefu nacygau` is "renumber" (blocks 13 to 18) |
| maptygau | mapti gasnu | x1 matches x2 to x3, calibrates (blocks 13 to 18) |
| bregau | bredi gasnu | x1 prepares x2 (blocks 13 to 18) |
| mulgau | mulno gasnu | x1 completes x2 (blocks 13 to 18) |
| plogau, tolplogau | polje gasnu, to'e | x1 folds / unfolds x2 (blocks 13 to 18) |
| tolmifygau | to'e mifra gasnu | x1 decodes x2 (blocks 13 to 18) |
| toljundi | to'e jundi | x1 ignores x2 (blocks 13 to 18) |
| cibmei, relmei | ci mei, re mei | threesome, pair; three-way, two-way (blocks 13 to 18) |
| jetycipra | jetnu cipra | x1 verifies x2 by x3; `se jetycipra` is verified (blocks 07 and 12) |
| cargau | carna gasnu | x1 turns x2 over (blocks 07 to 11) |
| matygau | mapti gasnu | the short form of maptygau, x1 matches x2 to x3, calibrates (blocks 07 to 12) |
