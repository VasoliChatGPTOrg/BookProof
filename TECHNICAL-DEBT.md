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
| TD-13 | Open | Give every recurring pattern one owner and stop new duplicated blocks in CI; tokens are reported as context, not a target. |
| TD-17 | Open | Generate Avalonia styled-property registration and CLR accessors at build time. |

## Open findings

### TD-13 Repetition and boilerplate

The goal is less repeated behavior and clearer ownership, not a smaller code
base: features may add code, and splitting a method along a responsibility
boundary may add a signature. A change addresses TD-13 when a recurring
pattern gets one owner, table or generator, or when a duplicated block
disappears without hiding behavior. The test job reports application syntax
tokens against `5c2a070` as context only; density, renaming, minification and
moving data to resources never count as progress. Committed source counts,
including RESX/JSON and checked-in generated files; build output in `obj` does
not, while its generator does.

| Pattern | Owner | State |
| --- | --- | --- |
| Localization accessors | Build-time generator over the RESX catalogs | Done in `0f3f3d3`, about 12,000 tokens fewer |
| Refused-command guard | `Refused` and `CommandRefused` | Done in `853243d` |
| Grammar and profile name sets | Named groups and one set helper | Done in `ea4e444` |
| Unused catalog keys and vocabulary | Removed; a Core check proves every rule caption | Done in `fce5a09`, `91cb821` |
| New duplicated blocks | CI clone check over normalized tokens with a shrinking allowlist of existing clones | Open |
| Styled properties | Generator for attributed partial properties, see TD-17 | Open |
| Command catalog, placement and registration | One definition per command and registration per owning module | Open |
| Source edits that capture, ask, revalidate and apply | One source-edit transaction | Open |
| Fixed dialog and panel structure | AXAML with geometry in `StudioLayout.axaml`, where it removes construction boilerplate | Open |

Primary constructors and restored-setting normalization were examined: the
remaining explicit constructors carry invariants or would widen access, and
the restore fallbacks are already typed and explicit. Excluded because they
change encoding or measurement rather than code, or make it worse: RESX to
JSON, dropping `xml:space`, string-key lookups, sentences assembled from
fragments or merged by parameter (they break Serbian agreement), exception
factories, a generic guarded-subscription wrapper, optional braces, and merging
delegate overloads.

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
