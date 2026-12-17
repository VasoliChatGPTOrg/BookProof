---
name: semantic-tooling-first
description: Prefer semantic, structural, and deterministic developer tooling over broad source reads, speculative reasoning, and manual mechanical edits. Apply during everyday software development, codebase exploration, implementation, debugging, refactoring, migrations, architecture review, testing, and build or CI maintenance in any programming language, especially when working in large repositories or across modules.
---

# Semantic tooling first

Use the model to decide what needs to change and why. Delegate formally specified operations to existing reliable tools rather than reconstructing their results from source text in the model context.

## Investigate

- Read applicable repository instructions, the actual requirement, and the relevant module or project boundaries first.
- Discover available compiler, language-server, IDE, code index, dependency graph, build-system, debugger, profiler and static-analysis capabilities. Prefer already available, version-compatible tooling and repository-native commands. Do not assume a tool is installed, licensed, or supports an operation.
- Prefer symbol definitions and references, implementations, call hierarchies, type information, diagnostics, evaluated build/dependency graphs and structural queries to reading every matching source file. Examples include language-server navigation, compiler semantic APIs, AST-based search, cross-reference indexes and typed package graphs. Use indexed code graphs where available and relevant; verify their freshness.
- Start within the responsible module and expand only along relevant dependencies. Request bounded results (symbols, paths, ranges, signatures, relevant edges and counts), then read the smallest relevant source spans plus sufficient surrounding contracts. Avoid recursively dumping unrelated code or full logs.
- Text search remains useful for discovery, documentation, configuration, and languages without semantic tooling. Treat its matches as textual evidence, not resolved references.

## Examples by language

Treat this list as illustrative and self-extending, never a whitelist or an exhaustive catalog. The transferable principle is to query or manipulate a machine-readable model of the relevant artifact (symbols, syntax trees, types, graphs, schemas, or build state) using deterministic operations, rather than reconstructing that model from text inside the LLM. For every language, framework, DSL, or artifact type, including unlisted ones, independently discover its compiler/interpreter APIs, language servers, IDE integrations, structural parsers, analyzers, build and test ecosystem, and relevant standard tools. Verify actual availability, capabilities, compatibility, and cost; apply newly discovered suitable tools immediately within the task and repository permissions. Extend the project’s reusable tooling guidance when discovery yields a repeatable benefit and the task authorizes such changes; record the verified command, use case, limitations, and fallback rather than repeatedly rediscovering it. Do not wait for this skill’s examples to be updated. Prefer semantic tools over syntax-only tools for cross-file changes.

| Ecosystem | Semantic navigation and transformation | Standard verification and maintenance |
| --- | --- | --- |
| C# / .NET | Roslyn, C# language server, Rider; symbol references, semantic rename, code fixes | .NET SDK analyzers, MSBuild, NuGet, dotnet format/test |
| C / C++ | clangd, Clang tooling/AST Matchers; references, rename, AST rewrites with compile commands | clang-tidy, clang-format, CMake/CTest, compiler diagnostics |
| Java / Kotlin | Eclipse JDT Language Server or IntelliJ/Kotlin IDE tooling; usages, type-aware refactoring | javac/Kotlin compiler, Gradle/Maven, JUnit, existing static analyzers |
| JavaScript / TypeScript | TypeScript language service/tsserver, IDE refactorings, AST codemods | tsc, ESLint, project formatter, existing test runner |
| Python | Pyright-based language tooling, Jedi or IDE refactoring; LibCST for structural rewrites | Ruff, mypy/Pyright, pytest |
| Rust | rust-analyzer; symbol queries, assisted refactoring and code actions | Cargo, rustc, Clippy, rustfmt, cargo test |
| Go | gopls, go/ast and go/types; semantic references, rename and transformations | go test, go vet, gofmt, module tooling |
| Swift | SourceKit-LSP, compiler and SwiftSyntax; symbol navigation and syntax transformations | Swift Package Manager, compiler diagnostics, Swift Testing/XCTest |
| Haskell | Haskell Language Server, GHC API; typed navigation and code actions | GHC, HLint, Cabal/Stack, existing test framework |
| SQL and schemas | Database catalog/schema inspection, query plans, dialect-aware parsers | Migration tools and schema/constraint validation |

For instance, locate a C++ virtual method's callers via clangd rather than searching every header; perform a TypeScript symbol rename using its language service rather than replacing equal strings; inspect a Rust trait's implementations before changing its contract. Syntax-only rewrites (such as AST codemods) need separate type/configuration verification. Conform to repository restrictions on allowed languages and dependencies.

## Implement

- Prefer supported semantic rename, safe refactoring, code fixes, compiler-backed transformations, AST-aware rewriting, schema migrations, formatters and generators over repetitive manual edits or regex transformations of structured code.
- Use a transformation tool only when its preconditions and scope match the intended change. Preview or dry-run broad changes where available; inspect the actual diff. Preserve unrelated files, comments, trivia, formatting, behavior and test provenance. Do not modify generated, vendored or external code unless the task expressly requires it.
- Use the simplest standard command, SDK facility, analyzer, test framework, package manager, build target, CI action or established library that meets the requirement. Eliminate duplicate infrastructure rather than porting it to another language. Create a small reusable deterministic tool for genuinely repeated domain-specific operations only if existing tools cannot express them adequately; keep its interface bounded, typed or structured, testable and documented.
- Reuse compatible evaluated workspaces, indexes, incremental builds and caches when available; invalidate them when relevant inputs change. Avoid loading or rebuilding an entire repository for each trivial lookup. Balance setup costs against the size and repetition of the task.

## Verify

- Check changed symbols, affected callers, project configurations and diagnostics; use existing formatters, analyzers, targeted tests, build and integration gates as the repository requires. Inspect the relevant failures instead of reading complete logs.
- Treat semantic analysis as evidence about the analyzed configuration, not proof of every runtime behavior. Account for generated code, macros, dynamic dispatch, reflection, dependency injection, markup bindings, configuration, cross-language FFI and external consumers where relevant. Read actual behavior and requirements before changing semantics.
- If a semantic operation is unavailable or unreliable, fall back to focused reads and precise edits rather than blocking the work or pretending it was performed. Do not add expensive dependencies or infrastructure solely to satisfy this skill; respect repository language, security, licensing and approval policies.
- When optimizing an ongoing development workflow, measure tool setup and query time, source/context tokens consumed, implementation/verification time, correctness and actual affected scope against representative tasks. Do not infer savings just from adopting a tool.

Apply this throughout development, not merely during testing or final review. Keep the reasoning context focused on design choices and domain behavior; let exact tools supply exact facts and execute mechanical operations.
