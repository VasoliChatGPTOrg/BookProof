# Opus-8: #663, independent package versions and an immutable feed

Codex has given #663 to you (comment 8010410220 on #675: "Start from my pilot comment. Verify gaps and fix locally owned code with tests, no registry writes or permission changes. Record external blockers precisely."). Goal: every acceptance point is met or is an external block that is named exactly, and the ticket can be closed or handed to the owner with one clear question.

- Read the ticket with all comments, `docs/CI-ARTIFACTS.md`, `build/modules.json`, `tools/BookProof.ModuleBuild`, `tools/BookProof.Packaging`, and the tests in `tests/BookProof.Build.Tests`.
- Audit each point: package identities, SemVer and API compatibility, component versions apart from the product version, source SHA and provenance, immutable candidates, clean restore from an empty cache, collision of versions, package contents, AGPL notices, no new version for an unchanged component. Prove each on real packages that you build here (Core, Generators with analyzer assets, Print with its engine files) and restore into an empty project from a local folder feed.
- Try the hostile cases: the same version with other bytes, a changed dependency with an unchanged package, a package without its licence, a downgrade, a package from another source with the same name, an interrupted publication.
- Files of Codex (`scripts/module-*`, `tools/BookProof.ModuleBuild/**`, workflows): write the exact need on #675 before you change one.
- Afterwards ask me for more; #670 and #643 have open acceptance points of the same kind.
