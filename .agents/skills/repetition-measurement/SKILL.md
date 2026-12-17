---
name: repetition-measurement
description: Explains how to read and use syntax-token counts as a proxy for repeated code and boilerplate, so that changes improve structure instead of gaming a number. Use whenever you write, refactor or review code in a repository that measures syntax tokens (BookProof's clone check and CI measurement step), when you are about to write a second or third copy of a pattern, when you report code size, reduction or growth, or when someone asks whether a change made the code smaller, better or more repetitive.
---

# Repetition measurement

Coding agents drift toward verbose, repeated code. With limited context it is
easier to write another variant of a helper than to find the existing one, to
copy the pattern from the neighbouring file than to abstract it, and to build
user interfaces element by element. A syntax-token count is a cheap, objective
signal for that drift. It is a proxy for repetition and boilerplate, not a
size target: the goal is that every recurring pattern has one owner and that
the architecture makes the next change short.

## Why syntax tokens

The measurement counts language syntax tokens: keywords, identifiers, literals,
operators and punctuation, as the compiler sees them. XML-based files (AXAML,
RESX) count element names, attributes and values; JSON counts names, values
and separators.

- **Not characters or bytes.** Counting characters would reward short,
  cryptic names. An identifier is one token whatever its length, so a
  descriptive name costs nothing. Keep names clear.
- **Not lines.** Counting lines would reward cramming several statements or a
  long expression onto one line. Tokens are the same however the code is
  wrapped, and the tokens-per-line figures (p95 and maximum) expose code that
  was compressed instead of simplified.
- **Comments and whitespace are free.** Summaries that explain intent never
  hurt the count, so do not remove them to look smaller.

What lowers the count honestly is having less to say: one owner instead of
several copies, a table instead of a ladder of near-identical statements, a
generator instead of committed derived code.

## Growth is expected

New features, new localized text, new tests, error handling a feature really
needs, and splitting a long method along a responsibility boundary all add
tokens. That growth is fine when it buys behavior or a clearer structure for
future work. A rising total is not a failure; a feature that arrives with
avoidable boilerplate is.

Judge a change by its kind:

- **Feature:** it may grow. Keep its repetition low: reuse existing owners,
  and if it introduces a pattern that later code will copy, give the pattern
  an owner now.
- **Refactor:** it should remove repeated behavior or make ownership clearer.
  Usually that lowers the count; when a split along a real boundary adds a
  little, say so and name the boundary.

## What counts as progress

- A duplicated block disappears because both callers use one owner.
- A recurring pattern gets one helper, table, data definition or generator,
  so the next occurrence is short and cannot drift.
- Committed code that is a pure derivation of another source is generated at
  build time; the generator's own code is counted, its output in `obj` is not.
- Dead code, unused members and unreferenced resources are removed.
- Long uniform lists become composed groups that share meaning, without
  coupling things that only happen to look alike.

## What does not count, or makes things worse

- Shorter names, removed blank lines or braces, longer lines, minified or
  densely packed expressions.
- Moving logic or data into resources, JSON or strings only to leave the
  measured scope, or re-encoding the same data in a cheaper format.
- String-key lookups that drop compile-time checks.
- Assembling sentences from fragments or merging messages by parameter; it
  breaks translation, for example Serbian case and gender agreement.
- Generic wrappers that hide different semantics behind flags, factories that
  hide the exception type at the throw site, or abstractions with one caller.
- Removing tests, behavior, validation or documentation comments.
- Widening access or dropping invariants to use a shorter construct.

## Before writing code

1. Search for an existing owner of the behavior: a helper, extension, policy
   class, table or generator. The repository's skills and its list of
   established owners name them.
2. On the second copy of a pattern, stop and consider extracting it. On the
   third, extract it unless the copies only look alike and have different
   reasons to change.
3. Prefer data over code for long uniform definitions such as commands,
   vocabularies and options, and build-time generation for code derived from
   another source.
4. Keep checks where the invariant lives instead of repeating them at every
   caller.

## Reporting

When a change is meant to affect structure, report the measured numbers from
the same tool and file scope as the baseline:

```
Syntax tokens: 229,956 → 217,945 (−12,011); nonblank lines −1,394; p95 tokens/line 23 → 24.
Kind: refactor. Consolidated: localization accessors into a build-time generator.
```

Name the pattern that gained an owner. For a feature, report its growth and
any pattern it introduced. Do not present a number as progress when it came
from density, renaming or moving data.

## BookProof

- The GitHub test job's **Measure application syntax tokens** step prints
  JSON for `application` and `tests`, each with `before` (the baseline commit)
  and `after` (the tested commit). Read `syntax_tokens`, `nonblank_lines` and
  `p95_tokens_per_line`. The current baseline is `5c2a070`, defined in the
  step's `SIZE_BASELINE`.
- The measured application scope is committed `src/**` C#, AXAML, RESX and
  JSON; `bin`, `obj` and `Assets` are excluded. Generated files are counted
  only when they are committed.
- Locally, `dotnet run --project tools/BookProof.CodeMetrics -c Release -- report --baseline <commit>` gives the
  same report but needs the .NET SDK; follow `AGENTS.md`, which reserves local
  builds for an explicit request, and read the CI step instead.
- The **Check duplicated code blocks** step runs `dotnet run --project tools/BookProof.CodeMetrics -c Release -- clones`. It
  fails when a run of 40 or more syntax tokens in `src` appears in two places,
  comparing identifiers exactly and literals as placeholders, so a copy with
  changed messages or numbers still counts. Existing clones are listed in
  `scripts/clone-allowlist.json`. When one disappears or shrinks, run
  `dotnet run --project tools/BookProof.CodeMetrics -c Release -- clones --write`; it never records a new clone.
  Fix a new clone by giving the behavior one owner. `--accept-new` is for a
  clone that must stay, with the reason recorded among the established owners.
- The established owners section of `docs/ARCHITECTURE-REVIEW.md` lists the
  recurring patterns and their owners, the clones still listed and why, and
  proposals already rejected. Look there before writing a pattern again and
  add a row when a pattern gets an owner. Open repetition findings are
  `technical-debt` issues in the code quality epic; close one with the tested
  SHA and the measurement.
- Features from the design issues are expected to grow the count; they are
  reviewed for repetition, not for size.
