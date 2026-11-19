---
name: general-coding-style
description: Apply the user's programming style when writing, reviewing, or refactoring code in any language. Covers readability, naming, state ownership, duplication, configuration, localization, verification, and measuring code reduction.
---

# General coding style

Use these rules as the base for any programming task. Apply the repository's instructions and the relevant language, framework, and project skills when available.

## Readable changes

- Write identifiers, comments, documentation, and commit messages in English. Reply in the user's language. Preserve the intended language of localization strings, book content, and other data.
- Name variables, methods, and types after their meaning and role. Choose names that remain clear at the call site. Keep ordinary names short when their meaning is already evident.
- Give each module and method a clear responsibility. Group related files by ownership. Split a long method at changes in responsibility such as traversal, policy, and presentation. Give each extracted operation a name that explains what it does.
- Use guard clauses and keep the main path shallow. Separate logical phases and nontrivial declarations with blank lines. Wrap long expressions and fluent chains at meaningful boundaries.
- Consolidate duplicated rules, algorithms, and protocol vocabulary at the component that owns them. Preserve differences in behavior when two paths use different semantics. Add abstractions when they remove recurring work or make a real boundary clearer.
- Keep comments that explain constraints, design choices, and reasons the code cannot express directly. Delete stale comments and comments that just restate the implementation.

## State, defaults, and text

- Find the existing owner of each piece of state and reuse its API where practical. Prefer explicit domain types and dependencies. Preserve relevant state across retries, cancellation, and view changes.
- Use asynchronous operations for work that should not block its caller. Propagate cancellation where the operation can stop, and check that results still belong to the current request before applying them.
- Put adjustable defaults and policies in the existing configuration system, user-visible labels and error messages in localization resources, and fixed domain or protocol values in named constants. Reuse vocabulary and structural groups where their semantics match. Keep ordinary literals such as an empty string or an initial index inline when their meaning is clear.
- Use dependency injection wherever a component needs a service, a policy or an external effect such as dialogs, file access, clocks or rendering. Compose the graph at the application's composition root and pass dependencies through constructors. Avoid static mutable state, service locators and nullable test hooks; tests substitute dependencies through the same composition. Scope each registration to its actual lifetime, such as the application, one workspace or one window.
- Introduce injection once a responsibility has its own owner. A container does not reduce coupling while a registered object still depends on its whole host. Keep per-call values, view elements and closures over host state out of the container.

## Review and verification

- Read nearby code and repository instructions before editing. Trace the normal entry point and preserve existing callers, stored data, and regression coverage. Keep the edit focused on the requested behavior.
- Follow the repository's verification cadence. Add or adapt focused tests for changed behavior and specific regressions. Record which checks ran and which results are pending when reporting completion.
- When measuring a refactor, compare language syntax tokens against the agreed baseline using the same file scope and counting tool; the repetition-measurement skill explains what the count does and does not mean. Report nonblank lines and tokens per nonblank line as additional context. Longer descriptive names still count as one identifier token. Evaluate readability alongside the counts and keep long statements comfortably wrapped.
