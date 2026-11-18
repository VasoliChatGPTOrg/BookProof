# Repository instructions

- Write code, comments, commit messages and Markdown in English; speak Serbian to
  the user. Preserve the actual language of book/localization/test data.
- StudioWindow is the only production UI. Normal startup and --demo use it;
  --mockup is a fixture in the same UI, never a separate production requirement.
  The retired MainWindow and its styles must not return.
- Preserve originals/PDF bytes, valid and invalid drafts, unrelated edits,
  selections and reading positions while changing features or views.
- Read docs/RUNNER-HANDOFF.md and docs/design/LOOP-STATUS.md on continuation.
  During test-only refactors leave src unchanged. Measure actual reduction without
  minification, and preserve regression coverage.

## C# conventions

- Use the pinned .NET 11 SDK and C# 15, including earlier language features where
  they improve the code. The application still targets the .NET 10 runtime.
- Keep nullable analysis enabled and all build warnings treated as errors through
  Directory.Build.props, including tests and repository tools. Fix warnings rather
  than suppressing them or overriding the shared policy.
- Modernization includes explicit state ownership, typed domain models, immutable
  data at concurrency boundaries and cancellable asynchronous work. Select language
  features for clarity and simpler design rather than version novelty.
- Place braces on new lines. Control-flow bodies require braces except a single
  simple return, break or continue; keep else-if chains flat. Automatic properties
  stay on one line. Simple expression bodies and using declarations remain appropriate.
- Short array/collection initializers may share one line. Prefer collection
  expressions such as `List<int> positions = [ 0 ];` when the target type is clear.
- Common UI framework imports live in BookProof.App/GlobalUsings.cs. Keep native
  editor aliases explicit where they distinguish AvaloniaEdit from the Core editor.
- Put spaces inside nonempty parentheses and square brackets; empty pairs are
  `()` and `[]`. Space binary/assignment/ternary operators and lambda/expression
  arrows. Logical negation and null-forgiving `!` attach to their operand.
  Member-access dots, pointer arrows and namespace alias separators `::` remain
  unspaced. Both `?` and `:` in conditional expressions have surrounding spaces;
  other colons follow normal C# formatting (for example, `name: value`).
- Name behavioral limits, retention budgets and timing policies; keep them with
  the component that owns the policy. Use shared constants for shared limits.
- Prefer guard clauses and shallow nesting. Choose descriptive domain names;
  reasonable longer names are encouraged, not penalized by size metrics.
- Prefer `is null`/`is not null` checks when they preserve semantics. Review
  overloaded equality and dynamic operands before replacing existing comparisons.
- Keep methods focused on one responsibility. Separate traversal, ordering and
  annotation policy; make shared mutable accumulation state an explicit small owner.
- Separate logical work phases and nontrivial members with blank lines. Keep
  automatic properties compact; put custom accessors on separate lines. Use `field`
  for ordinary property storage where useful, never to bypass Avalonia styled properties.
- Load application defaults through .NET configuration and inject application services
  at the startup composition root. Put user-facing text in localization resources;
  use typed options for adjustable policies and named constants for fixed contracts.
- Keep HTML/CSS/XML vocabulary and structural groups in Core/Markup. Compose shared
  groups while retaining different editing, rendering and completion boundaries. Protocol
  names remain invariant; user-facing errors belong in the owning localization catalog.
- Put dialog and shared-control geometry in Themes/StudioLayout.axaml. Resource defaults
  must yield to explicit user/saved sizes; main-window startup geometry uses typed options.
- Group files by responsibility. StudioWindow partial declarations keep their common
  namespace; other desktop components use the namespace of their owning module.
- Split long LINQ chains into one operation per line with one continuation indent.
  Keep short chains inline when they are easy to read.
- Apply .editorconfig and the repository style command before committing C#.
  IDE settings cover supported rules; the style command covers the remaining
  operator spacing and exact brace exceptions.
- Measure reduction with language syntax tokens, not identifier length, byte
  count or formatting compression. Report nonblank lines and token density too.

## Feature delivery

Implement docs/design/FEATURES.md one item at a time and write meaningful tests.
Commit and push each implementation to main without per-feature builds/tests/checks.
Preserve its ID in COMPLETED.md with verification explicitly pending until the
checkpoint. Keep both generated full checkbox tables, including completed items.
After ten features run the complete local build/test/check suite, fix all failures
and update LOOP-STATUS.md/evidence before another batch. This replaces older
per-feature and fifteen-feature rules. Push after every commit.

Track GitHub CI by SHA; use connector GET fetch for runs/jobs/logs when gh is blocked.
Do not claim remote verification without results. Continue local work when runners
are unavailable. Artifact storage quota alone may block uploads after passing tests;
keep that delivery failure visible. Fix code/build/test/packaging failures before
continuing. Enable self-hosted mode only after the user's VMware guest runners are ready.
