# BookProof technical debt register

## Current status

Verified source `698359b`. This register lists open debt and the owners that
keep resolved repetition from returning. Resolved findings are otherwise
removed; their history remains in git and in the
[verification checkpoint](docs/design/LOOP-STATUS.md), which also records test
counts, packages and GitHub Actions status.

No debt item is open. TD-01 through TD-17 are resolved. TD-12 was accepted
with its visual sign-off deferred to a human review.

## Repetition guard

TD-13 and TD-17 are resolved: each recurring pattern below has one owner, and
CI keeps new copies out. The goal is less repeated behavior and clearer
ownership, not a smaller code base: features may add code, and splitting a
method along a responsibility boundary may add a signature. A change reduces
repetition when a recurring pattern gets one owner, table or generator, or
when a duplicated block disappears without hiding behavior. The test job
reports application syntax tokens against `5c2a070` as context only; density,
renaming, minification and moving data to resources never count as progress.
Committed source counts, including RESX/JSON and checked-in generated files;
build output in `obj` does not, while its generator does.

The **Check duplicated code blocks** step runs `scripts/check_clones.py`. It
fails when a run of at least 40 syntax tokens in `src` occurs in two places,
with identifiers compared exactly and literals as placeholders, and when a
clone listed in `scripts/clone-allowlist.json` disappears or shrinks without
the list being updated. The two listed pairs are the shared optional
parameters of the raw and rendered search entry points, which keep one public
call shape, and the CSS declarations of the default body and heading styles,
which are data. A clone recorded with `--accept-new` is listed here with its
reason.

Application syntax tokens moved from 223,376 at `7cecd3a` to 224,056 at
`ba91227` (+680, 0.3%) with p95 tokens per line unchanged at 24. The
styled-property generator, startup checks for repeated IDs and shortcuts, the
snapshot owner and the clone check's regression tests add behavior; the
removed accessors, clones and repeated condition chains offset most of it.

| Pattern | Owner | Commit |
| --- | --- | --- |
| Localization accessors | Build-time generator over the RESX catalogs | `0f3f3d3`, about 12,000 tokens fewer |
| Styled properties | `[ StyledProperty ]` partial properties; `BookProof.Generators` emits registration, shared ownership and accessors | `eef8f74`, `e01d2ab` |
| Duplicated blocks | CI clone check with a list that may only shrink | `808e592`, `a1ea09c` |
| Command definitions | One catalog definition per command with title, category, shortcut and tone; one handler registration in the owning module; startup verification of IDs, shortcuts, handlers and placements | `917ab29` |
| Source edits that capture, ask, revalidate and apply | `SourceSnapshot` with `SourceLive` and `OwnsSource` | `87afc8c` |
| Dialog headings and explanations | `DialogTitle` and `WrappedText` | `2bfba61` |
| Refused-command guard | `Refused` and `CommandRefused` | `853243d` |
| Grammar and profile name sets | Named groups and one set helper | `ea4e444` |
| Unused catalog keys and vocabulary | Removed; a Core check proves every rule caption | `fce5a09`, `91cb821` |

Command placements keep their own labels because the ribbon, inspector and
placeholders name the same command differently, and command IDs stay stable
protocol strings that startup verification checks. Dialogs and panels stay
built from shared C# factories: their text is localized and often conditional,
and markup would repeat the field structure that `Pair`, `Row`, `Number` and
the factories above own. AXAML holds templates, styles and geometry in
`StudioLayout.axaml` and `StudioStyles.axaml`.

Primary constructors and restored-setting normalization were examined: the
remaining explicit constructors carry invariants or would widen access, and
the restore fallbacks are already typed and explicit. Excluded because they
change encoding or measurement rather than code, or make it worse: RESX to
JSON, dropping `xml:space`, string-key lookups, sentences assembled from
fragments or merged by parameter (they break Serbian agreement), exception
factories, a generic guarded-subscription wrapper, optional braces, and merging
delegate overloads.
