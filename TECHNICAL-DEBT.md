# BookProof technical debt register

## Current status

Verified source `d91f737`. This register lists only open debt. Resolved items
and findings are removed; their history remains in git and in the
[verification checkpoint](docs/design/LOOP-STATUS.md), which also records test
counts, packages and GitHub Actions status.

TD-13 and TD-17 are open. TD-01 through TD-12 and TD-14 through TD-16 are
resolved. TD-12 was accepted with its visual sign-off deferred to a human
review.

| ID | Status | Remaining work |
| --- | --- | --- |
| TD-13 | Open | Remove at least 19,000 application syntax tokens through the ten-step plan; GitHub measures every tested commit. |
| TD-17 | Open | Generate Avalonia styled-property registration and CLR accessors at build time. |

## Open findings

### TD-13 Size target

The target is the reduction plan below: at least 19,000 application syntax
tokens fewer than the plan's starting commit `5c2a070`. The test job's
measurement step reports that commit as its baseline on every tested commit.
The earlier goal of at most 173,474 tokens, 20% below the 216,843 measured at
`b83bfb6`, is retired because no further reduction keeps the code clear. Committed source counts,
including RESX/JSON and any generated file checked into the repository; code a
build-time generator emits into `obj` does not, while the generator itself
does. Measure actual removal of duplicated behavior, simpler branches and
methods split along responsibility boundaries; identifier length, moving data
to resources and minification do not count. Reproduce with
`python3 scripts/measure_codebase.py --baseline b83bfb6`.

Reduction plan. Each step removes repeated behavior or boilerplate and must
leave the code at least as clear; measure each step in GitHub before the next:

| Order | Step | Estimate |
| --- | --- | --- |
| 1 | One command definition carries id, title, icon, group and handler family; ribbon placement becomes `Cmd( id )` and owners register their families | 1,500–2,500 |
| 2 | One source-edit transaction (capture context, ask, revalidate, apply) shared by format, cleanup, structure, replace and language edits | 1,000–2,000 |
| 3 | Fixed dialog and panel structure in AXAML, geometry in `StudioLayout.axaml`; pilot one dialog and measure before continuing, since AXAML elements and attributes count too | 3,000–8,000 |
| 4 | Primary constructors for owners and services without constructor invariants | 1,000–1,500 |
| 5 | Per-side loops where Original and Revision follow the same rule | 300–1,000 |
| 6 | Remove unreferenced catalog keys, merge only entries with the same meaning, skip accessors for dynamically resolved inspection rules while a test checks every rule key | 500–1,000 |
| 7 | Named helpers for the unavailable-command guard (14 sites) and grammar name sets; compose profile sets from grammar groups only where the profile means that group | 800–1,300 |
| 8 | Typed per-field normalization for restored workspace settings, without reflection | 300–500 |
| 9 | Remove members that analyzers report as unused | Measure |
| 10 | Replace the committed `UiText.g.cs` and `ErrorText.g.cs` (1,368 accessors) with an incremental source generator over the RESX files; keep compile-time keys, drop the regeneration script's C# output and its CI check | 10,000–11,000 net |

Together these remove about 19,000–29,000 tokens.
Excluded because they change encoding or measurement rather than code, or make
it worse: RESX to JSON, dropping `xml:space`, string-key lookups, sentences assembled from
fragments or merged by parameter (they break Serbian agreement), exception
factories, a generic guarded-subscription wrapper, optional braces, and merging
delegate overloads. A default profile moved to JSON may be a design choice, but
moving data to resources does not count.

### TD-17 Avalonia styled-property generation

Use an incremental Roslyn generator to emit the public `<Name>Property`
field and the `GetValue` and `SetValue` accessors for attributed partial
properties. Start with `DesignParagraphTextBox` and `DesignParagraphPresenter`,
where `InlineStyles` and `TextDecorations` exercise new registration and
shared ownership. See the [paragraph controls](src/BookProof.App/Documents/DesignParagraphTextBox.cs).

Support `AvaloniaProperty.Register` and `AddOwner` with their existing owner
types, property identity, nullable annotations and metadata. Use typed
members for defaults such as an empty collection. Keep layout invalidation
and property change handlers in the controls.

Verify that AXAML `TemplateBinding`, styled and local values, typed defaults,
and shared property ownership behave as before. Run the C# and AXAML build,
formatter and headless GUI tests. Measure the change in hand-written syntax
tokens including the generator before migrating more controls.
