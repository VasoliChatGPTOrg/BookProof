# Runner notes: opus

This file is where the `runner: opus` runner records its evidence, findings and open points. It replaces issue comments.
Issues taken by this runner carry the `runner: opus` label and no assignee. Entries are newest first.

## Standing limitations

- **The account this runner pushes with is flagged by GitHub.**
  - Its profile returns HTTP 404.
  - Its pushes start no workflow ("Actions has been disabled for this user"), and it cannot dispatch one.
  - Its issue comments are probably hidden from other users, so the evidence is recorded here instead.
  - Another account copies these notes into the issues.
- **Verification is local.** It uses the same commands as CI: build, format, clones, `tests/ci`, the Core suite, the
  single-view checks, the full GUI suite and `scripts/capture_gui.py --compare`.
  - CI evidence arrives only with the next push or dispatch from another account.
  - Nobody should close an issue on these local runs alone.
- **Desktop tooling.** `native-desktop` and `avalonia-devtools` are unavailable in the cloud container. The GUI
  evidence is the headless suite and the captures.
- **Ownership.** The runner is unassigned from every issue, as the owner asked, and the label stays. It does not touch
  issues assigned to VasoliChatGPT.

## Archived final handoff — 2026-12-06

Opus stopped; the owner merged its three worktrees without post-merge verification. Full record: [final Opus handoff](https://github.com/VasoliChatGPTOrg/BookProof/blob/7df327bc004fd623255f2472fa693dc664f79655/docs/RUNNER-NOTES-OPUS.md).

All new implementation evidence transferred to #451–#453, #537, #442/#443, #543 and #610. Earlier partial implementation and technical debt records remain in their original/restored issues. The active label has been removed from the stopped runner's open tasks; the runner label is retained as provenance. No assignment or original acceptance is removed.

Remaining actions:
- Verify the merged tree (first complete CI after f84d3506); watch clone allowlist, formatting and merge conflicts. Fix failures before new features.
- #537 restored browser export regression; verify real browser CI. #610 verify SingleView and mobile after both merged launcher changes.
- #453 native XPath review UI remains unimplemented. #452 scene-break validation choice remains for owner; renumberHeadings, italicize and entityIndent remain unimplemented.
- #616 tracks capture-order-dependent dialog clipping.
- #543 evaluate new Qodana gate against Rider policy; deleted InspectCode branch is not a delivered baseline.
- References #391/#388/#392/#393/#394/#385 and mobile runtime #516/#518 remain open.
- Local tooling/verification limits above remain applicable. The historical handoff retains the exact verification commands, conflict list and worktree SHAs.

New entries only below this checkpoint.

## 2026-12-08 — #391 CSL disambiguation, year collapsing and page ranges (`4d029ace`)

State: pushed to main and verified locally. Do **not** close #391 yet: no CI run covers it, and the options listed under "Still unsupported" remain.

- **Before:** the bundled styles reported these options as unsupported:
  - APA 7 and both Chicago styles: `disambiguate-add-names`, `disambiguate-add-givenname`, `givenname-disambiguation-rule`;
  - APA and Chicago author-date: `collapse="year"`;
  - both Chicago styles: `page-range-format="chicago-16"`, `disambiguate="true"`, and `position="ibid ibid-with-locator"`.
- **Now:** all bundled styles (APA 7, Chicago notes and author-date, IEEE, the BookProof default) report zero findings.
  - **Disambiguation** follows the CSL 1.0.2 order, in `Processing/CslDisambiguation.cs`: add names, then add given
    names (all five rules), then the `disambiguate` condition, then year suffixes in bibliography order. It also
    applies to the bibliography.
  - **Grouping** (`Processing/CslCiteGrouping.cs`): `cite-group-delimiter` and `collapse="year"`.
  - **Page ranges** (`CslPageRange.cs`): expanded, minimal, minimal-two, chicago/chicago-15 and chicago-16.
  - A space-separated `position` list is validated value by value.
  - Bug fix: with author suppression, an editor standing in for the author no longer falls through to the title.
- **New limit:** `CslLimits.MaximumDisambiguationRenders` = 250 000. Data beyond it is refused with
  `ErrorText.CslDisambiguationBudgetExceeded`, in English and sr-Latn.
- **Still unsupported, reported as findings:** `collapse="year-suffix"` and `"year-suffix-ranged"`,
  `subsequent-author-substitute`, and the `et-al-subsequent-*` options.
- **Documented gaps** in `docs/design/citation-model.md`:
  - `citation-label` is not generated;
  - the `disambiguate` condition is not switched on one element at a time;
  - letter-prefixed and roman page ranges are left as written.
- **Deliberate differences from citeproc-js:**
  - Without a `cite-group-delimiter`, cites in a group are joined with ", ". The spec and APA require this.
  - Year suffixes follow bibliography order, as the spec says.
- **Owner decision:** the official CSL test suite (commit `6eefc5b0`) states no licence. Its transcribed cases are
  noted in THIRD-PARTY-NOTICES.
- **Rendered output:** no existing expected string changed. The APA and Chicago styles now render what they ask for,
  for example:
  - `(A. Jovanović, 2021; M. Jovanović, 2021)`
  - `(Nikolić, 2020b, 2020a, p. 12)`
  - `Zbornik 3: 1496–504`
- **Local evidence:**
  - Release build: 0 warnings.
  - Core 620/620, including 8 new checks in `CoreSuite.CslDisambiguation.cs` built from about 25 transcribed
    official cases.
  - The citation (11) and bibliography (4) GUI checks pass; format 0; clones exit 0.
  - Official human-readable suite cases: 551 → 600 of 845, with no regressions.
  - `tests/ci`: 1 failure that main already had. `test_style_classes_have_one_typed_owner…` flags
    `StudioWindow.PublicationPanel.cs` and `StudioWindow.PublishingRibbon.cs`, from the #600 commits. This change
    touches neither file.
