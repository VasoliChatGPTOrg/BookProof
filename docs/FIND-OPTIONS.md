# Find matching options

The bottom Find tool's **Options** menu exposes Match case, Whole word and Regular
expression (.NET). They work independently for Raw source and Rendered text.
The result caption identifies every active option. Changes retains its own
case-insensitive committed-excerpt filter; Options is disabled there and restored
when returning to a document target. These choices do not modify book content.

Literal search uses exact Unicode strings with ordinal matching (ordinal
case-insensitive matching by default). It never strips accents or normalizes
composed/decomposed text: `ć` and `c` plus a combining accent remain distinct.
Whole word rejects a match when an adjacent Unicode letter, combining mark,
number or underscore belongs to the same word. Boundary classification uses
Unicode scalar categories, including supplementary-plane characters. Punctuation
can delimit words. Whole word filters matches rather than rewriting a regex.

Regex uses culture-invariant .NET matching with multiline anchors. Dot excludes
newlines unless the pattern explicitly changes that option. Standard .NET CRLF
anchor behavior applies; patterns can explicitly match `\r?` when needed. Regex
positions and constructs use .NET UTF-16 semantics, not automatic grapheme matching.
The original pattern is compiled unchanged, so Whole word cannot accidentally
turn an invalid expression into a different valid expression. No accent stripping
or normalization is added around regex matching either.

Each regex match operation has a 250 ms engine timeout. Invalid expressions and
timeouts clear prior results and show **Search failed** with the actual error;
they never claim a zero-result successful search. Cancellation is observed between
matches. The existing cap bounds displayed results, including zero-length regex
matches. A zero-length raw or mapped rendered hit navigates a caret rather than
inventing selected characters. Search does not apply drafts. [Replacement tools](FIND-REPLACEMENT.md) use literal
replacement text even when the search pattern is a regex; unsupported .NET
capture/context substitution syntax is rejected explicitly.

Core regression covers Serbian Latin/Cyrillic case distinctions, combining marks,
underscores/numbers/punctuation, literal versus regex, combined whole-word regex,
invalid expressions, catastrophic-backtracking timeout and zero-length raw/rendered
ranges. Native regression exercises menu options, live counts/status, invalid
regex recovery, unchanged drafts and a readable result area at 980 × 680.
All 93 core checks and the focused native options check pass; the preceding full
GUI run passes 142 checks.
