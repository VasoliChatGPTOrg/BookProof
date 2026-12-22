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

## Workspace bootstrap

- Run `node scripts/preflight.cjs` before starting work in every new workspace,
  worktree, container, VM or cloud session, and again when the environment changes.
  Use `--task gui` (or `browser`, `android`, `ios`) for that kind of work. Never
  assume a tool from another session or the owner's workstation is available here.
- When it prints USER ACTION REQUIRED, ask the user for each listed capability with
  the printed request, purpose and cost before depending on it. Report optional
  missing tools and request them only when the assigned work needs them. Obtain
  approval before paid tools or privileged installation; never commit credentials.
- State capabilities as the report gives them: working, unverified, misconfigured or
  unavailable. Do not claim visual verification that was not performed. Continue
  independent work with the free headless alternatives while a request is pending.
- For GUI changes follow the `bookproof-gui-workflow` skill and
  [agent tooling](docs/AGENT-TOOLING.md): build, run the relevant GUI checks, render
  with `dotnet run --project tests/BookProof.App.Tests -c Release -- --capture-gui`, inspect the captures and control reports,
  correct and repeat. Compiling is not completion; a person approves subjective design.

## C# conventions

- Use the pinned .NET 11 SDK and C# 15, including earlier language features where
  they improve the code. The application targets the .NET 11 runtime.
- Keep nullable analysis enabled and all build warnings treated as errors through
  Directory.Build.props, including tests and repository tools. Fix warnings rather
  than suppressing them or overriding the shared policy.
- Modernization includes explicit state ownership, typed domain models, immutable
  data at concurrency boundaries and cancellable asynchronous work. Select language
  features for clarity and simpler design rather than version novelty.
- Place braces on new lines. Control-flow bodies require braces except a single
  simple return, break or continue; keep else-if chains flat. Automatic properties
  stay on one line. Simple expression bodies and using declarations remain appropriate.
- Use target-typed `new()` wherever the declaration, signature or return type states the created type.
  Local functions follow the method's last statement, after an explicit `return` or `continue`.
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
- Keep HTML/CSS/XML vocabulary and structural groups in `src/BookProof.Markup`. Compose shared
  groups while retaining different editing, rendering and completion boundaries. Protocol
  names remain invariant; user-facing errors belong in the owning localization catalog.
- Apply Avalonia style classes only through `src/BookProof.UI/Themes/StudioClasses.cs` (TD-30, #529): a member there
  needs a theme selector, a marker needs a GUI test or behavior that reads it, and no class literal
  appears elsewhere. Verify the selector or reader when changing a class.
- Put shared-control geometry and the geometry of the application's own dialogs in
  Themes/StudioLayout.axaml. A module states the looks and the geometry of the controls and dialogs
  it owns, with their touch and phone values, in its own `Themes` file and gives it to the host
  through `IStyledModule` (#677, #649). Resource defaults must yield to explicit user/saved sizes;
  main-window startup geometry uses typed options.
- Group files by responsibility. StudioWindow partial declarations keep their common
  namespace; other desktop components use the namespace of their owning module.
- Every first-party namespace starts with `Vipl.` (`Vipl.BookProof.Core`, `Vipl.BookProof.App`, …).
  Directory.Build.props sets `RootNamespace` to `Vipl.$(MSBuildProjectName)`; a new project, namespace
  or generator inherits or states the prefix. Assembly, package, executable and project file names,
  `avares://BookProof/` URIs and embedded resource names keep the product name. Only top-level program
  files stay in the global namespace. Run `dotnet test tests/BookProof.Build.Tests --filter FullyQualifiedName~NamespaceTests` to check this.
- Split long LINQ chains into one operation per line with one continuation indent.
  Keep short chains inline when they are easy to read.
- Apply .editorconfig when editing C#. GitHub runs the repository style check.
  IDE settings cover supported rules; the style command covers the remaining
  operator spacing and exact brace exceptions.
- Measure reduction with language syntax tokens, not identifier length, byte
  count or formatting compression. Report nonblank lines and token density too.

## Architecture and agent context locality

- Treat modularity as an optimization of agent context and token consumption,
  parallel development capacity, and the marginal cost of future maintenance.
  Minimize the context needed to understand, change and verify one responsibility.
- Keep commands horizontally independent and vertically dependent on explicit,
  cohesive domain contracts. A command should not need to know how unrelated
  commands are implemented. Share document transactions, state ownership, undo,
  validation and persistence through their appropriate owners rather than through
  other handlers or ambient mutable state.
- Judge a boundary by the knowledge, components, invariants and tests affected by
  a representative change, not by line count, file count or formal separation
  alone. Avoid speculative abstractions, god services and artificial independence
  that duplicates domain policy. Accept necessary domain dependencies explicitly.
- Use architecture review to reduce accidental coupling and the cost of future
  diagnosis, correction and verification within finite human and AI resources.
  Prefer evidence-backed, incremental improvements over perfection or blanket
  rewrites. Audit this principle in periodic quality reviews (initial audit #527).

## Semantic C# investigation and refactoring

- Follow the repository-local [semantic-tooling-first skill](.agents/skills/semantic-tooling-first/SKILL.md) throughout development, including languages and tooling beyond C#.

- Prefer symbol-aware IDE/LSP tools and Roslyn-based queries to reading large
  sets of C# files into agent context. Start from the owning module/project and
  relevant specification, then obtain declarations, references, implementations,
  callers, overrides, type/dependency relationships and diagnostics as needed.
  Use concise results with symbol names, paths and line ranges; read the relevant
  bodies and surrounding contracts rather than dumping unrelated files. Text search
  is useful for discovery, but is not a substitute for symbol resolution.
- When a supported semantic rename, reference update, move or code fix is
  available, use it instead of manually replacing text across files. Prefer
  existing IDE/LSP refactoring, standard compiler analyzers and code fixes;
  use Roslyn's syntax and semantic models for otherwise unsupported mechanical
  transformations. Verify the diff, resolved symbols, affected project/target
  configurations, diagnostics and relevant tests. Preserve unrelated source,
  trivia, comments, formatting, behavior and test provenance.
- Reuse version-compatible, free, existing tooling. If no semantic tool is
  available, continue with focused source reads/edits and record the limitation;
  implement only the missing reusable capabilities under #670, not a new
  general-purpose framework, regex C# parser or Python script. A repository tool
  must support project/module-scoped queries, bounded output and reviewable
  changes, and must not silently modify generated or external sources.
- Semantic results guide, but do not replace, reasoning about domain behavior,
  reflection, DI, XAML bindings, generated code, conditional configurations,
  external consumers and runtime contracts. Inspect the relevant non-C# sources
  where static C# references cannot establish correctness. No full-solution load
  or compilation per trivial query when a narrower, reusable workspace suffices.
  Measure the effect on agent context, tool latency and correctness.

## Module changes

- #643, #666, #667 and #670 prohibit new first-party Python, including temporary
  CI glue. Run `node --test .github/actions/verification-summary/toolchain.test.cjs`
  to check tracked scripts, dependencies and build entry points. Use standard SDK,
  MSBuild, Roslyn, xUnit and GitHub Actions capabilities before writing custom
  tooling. Use GitHub Script for Actions API and job summaries. Preserve test
  provenance and negative cases, and verify equivalent coverage before removal.
- Run `dotnet test` on the affected project during development. The shared test
  host promotes xUnit2022, xUnit2024 and xUnit2025 to compiler diagnostics so
  assertion mistakes from #670 surface locally before CI inspection.

- Use [the module inventory](docs/design/MODULE-INVENTORY-644.md) and
  [CI and composition guide](docs/CI-ARTIFACTS.md) to identify owners.
  Keep feature implementation dependencies out of Shell. Register installed
  capabilities through the shared command and session contracts.
- Declare production and test package dependencies in `build/modules.json`.
  Refresh the generated workflow with `node scripts/module-matrix.cjs --write`
  after graph changes. Record the exact tested SHA. A package job verifies
  its own scope. Full application and platform behavior require integration
  evidence from a run that actually executed those stages.

## Continuous execution and stopping conditions

- When assigned an ongoing implementation batch, epic or backlog, treat the
  completion of an individual issue as a checkpoint, not the end of the
  assignment. After recording its implementation and verification state,
  automatically select the next actionable issue within the assigned scope,
  respecting priorities, dependencies and other agents' ownership.
- Continue working on independent tasks while CI, release verification or a
  blocked issue is pending. A blocker affecting one task is not a reason to
  stop the entire batch if other authorized work remains available.
- Before ending a session, recheck the current GitHub backlog, assigned epics,
  unfinished work and pending verification results. If another actionable task
  remains within scope, continue immediately instead of giving a terminal
  summary or asking for permission to proceed.
- Stop only when the assigned scope is exhausted, the user explicitly requests
  a stop, all remaining work is genuinely blocked, an essential decision or
  approval cannot be deferred, or an actual session, tool or resource limit
  prevents further work. Do not expand a narrowly scoped assignment into
  unrelated repository work. Follow existing approval and safety boundaries.
- If stopping is unavoidable, record the concrete reason, last completed issue
  and commit, pending CI run links, unfinished work, blockers and next actionable
  issue in the appropriate issue or handoff document. Do not describe a batch
  as complete while actionable work or required verification remains.
  Progress reports and checkpoints are not stopping conditions.

## Feature delivery and verification

- Select one open [design issue](https://github.com/VasoliChatGPTOrg/BookProof/issues?q=is%3Aissue+is%3Aopen+label%3Adesign) from its area epic. The issue owns its stable ID, requirements and completion evidence.
  Implement one feature at a time and write the regression tests it needs.
  Commit and push each completed change to main. Record its SHA on the issue, then close it with the passing GitHub test job. Add new design issues to the appropriate epic and area label.
- Track technical debt as `technical-debt` issues with a `TD-NN` ID in the
  [code quality epic](https://github.com/VasoliChatGPTOrg/BookProof/issues/611), one finding per issue,
  closed like a feature. The monthly `code-quality-review` issue lists what to inspect across the whole code base.
- GitHub Actions owns routine verification, including builds, formatting, tests
  and packaging. While it runs or waits for a runner, start the next independent
  task. Avoid local test runs, duplicate builds and repeated polling. Inspect the
  failing step and its relevant log lines when GitHub reports a failure.
- Treat existing tests as executable specifications, not obstacles to a passing build.
  Before changing, weakening, skipping or deleting a test (including its assertions,
  fixtures, parameters, timeouts, platform coverage or CI invocation), trace the
  tested behavior to its original requirement: issue and acceptance criteria,
  approved design/specification, documented contract, regression report, or the
  introducing commit and its history. Inspect the actual specification and relevant
  history; do not infer the intended behavior solely from the current implementation.
  Identify which invariant the test protects and whether that invariant still holds.
- A behavioral test change requires an explicit, applicable specification change
  or evidence that the test itself misrepresents the existing specification.
  Identify the exact old and new requirement, why the change is authorized, and
  why the revised test is correct. A failing test, implementation refactoring,
  a dependency upgrade, or a desire for green CI is not evidence of a changed
  specification. If the requirement is unchanged, fix the implementation or repair
  the test mechanics while preserving the original behavioral assertions and coverage.
  For redundant tests, demonstrate equivalent retained coverage, including negative
  cases, boundaries and regression scenarios, before removing them.
- Record this traceability and justification in the owning issue or commit message
  for every substantive test modification or removal, with links/IDs for the source
  specification and relevant evidence. New regression tests must also identify the
  requirement or defect they protect. If the original requirement cannot be recovered,
  is ambiguous or conflicts with the proposed behavior, preserve the test and request
  clarification from the user before weakening or removing its coverage. An agent
  must not silently redefine acceptance criteria to make its implementation pass.
- Keep specification provenance next to the executable test itself, not only in
  an issue, commit message or external registry. Every new test must carry a concise
  English comment or equivalent local test metadata identifying the originating
  GitHub issue(s) by number, the specific acceptance criterion or documented
  requirement, and why the test exists (the behavior, invariant or regression it
  protects). For requirements without an issue, cite the exact specification
  location or introducing commit; never invent a reference. A shared annotation
  is acceptable for a group of tests only when its applicability is unambiguous.
  Whenever investigating, repairing, refactoring or reviewing an existing test,
  backfill missing provenance and correct stale references using the verified
  specification history, even if the test's behavioral assertions do not change.
  Preserve original provenance when requirements evolve and add the superseding
  issue and rationale. When merging or replacing tests, transfer the provenance
  of every retained requirement to the surviving test. Future agents should be
  able to find the governing requirement and understand the test's purpose directly
  from the test source, without repeating the historical search. Do not guess
  missing provenance; mark unresolved references explicitly and retain coverage.
  Apply this incrementally as tests are touched; do not rewrite unrelated tests
  solely to add annotations.
- Fix a regression as soon as its failure is available and push the correction.
  For coalesced pushes, check that the passing SHA contains the implementation.
  Retain the actual tested SHA, run link and test job result as evidence. At each
  ten-feature checkpoint reconcile pending results before closing the batch.
- Track distribution through the final release job. Check the published release,
  its version and direct assets. Record tests and delivery separately if a runner,
  quota or publication error blocks either. Local reproduction is reserved for an
  explicit user request. Work on independent tasks while runners are unavailable.
- All builds and scheduled CI jobs use standard GitHub-hosted runners. The GitHub
  connector can read runs, jobs and errors for an exact SHA. Keep personal runners
  unavailable to the public repository.
