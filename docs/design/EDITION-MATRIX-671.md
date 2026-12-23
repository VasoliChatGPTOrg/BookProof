# Product editions and verified targets (#671)

Full is the application on every supported platform. Selecting the Reading
workspace in Full keeps all installed packages. The separate Reading profile
is a trimmed Linux x64 composition test. No platform is designated Reading-only.

## Manifest schema 1

Each [product manifest](../../.github/actions/verification-summary/product.cjs)
records the edition, product version, platform, Git commit, .NET SDK, SHA-256
of the composition lock, restore targets and exact module versions, source
commits and archive hashes. Every target in a manifest must restore its own
complete package set. A generic framework target cannot replace a runtime.

| Edition and host | Required restore targets in each manifest | Package selection |
| --- | --- | --- |
| Full desktop | One `net11.0/<rid>` per [desktop runtime](../../build/desktop-runtimes.json) | All Full modules |
| Full Browser | `net11.0-browser` and `net11.0-browser/browser-wasm` | Bundled print engine, web Zotero, no native credential store |
| Full Android | `net11.0-android` and both `android-arm64` and `android-x64` under that framework | Print setup and web Zotero, no print engine or native credential store |
| Full iOS simulator | `net11.0-ios/iossimulator-arm64` | Same exclusions as Android |
| Reading contract | `net11.0/linux-x64` | Only the declared reader dependencies |

[The registry](../../build/modules.json) defines Full through the union of
functional owners and workspaces, less the platform exclusions. Reading takes
its dependencies from the `reading-edition` contract. Generators may be in the
restore as a build analyzer. [Release verification](../../.github/actions/verification-summary/release.cjs)
requires one Full manifest per desktop runtime and all three portable heads.
Cached Reading evidence retains its original version and commit and must still
match the current verified reader packages.

## Reading behavior and compatibility

[Reading.targets](../../build/editions/Reading.targets) selects the Reading
workspace at startup. The product uses its own `BookProof.Reading` directory
for language and appearance preferences. Its Reading, Annotations and View tabs
support EPUB reflow, cross-chapter navigation, text search, bookmarks, notes and
reading preferences. This profile excludes dictionary commands, editing,
comparison panels, print and PDF. Any future lexical or PDF variant needs its
own explicit package and capability checks before it can ship.

[Reading contracts](../../tests/BookProof.Reading.Contracts/ReadingContractSuite.cs)
check actual output files, registered commands and saved projects. On opening
a project with a Print layout, the reader displays Reading while preserving the
saved workspace. Book changes made through the reader preserve the source
XHTML, unknown module data, binary attachments and annotation selections.

To verify a target change, run
`node --test .github/actions/verification-summary/product.test.cjs .github/actions/verification-summary/release.test.cjs`.
Then check the trimmed reading-edition job and the ten Full manifests on
GitHub as described in [CI artifacts](../CI-ARTIFACTS.md).
