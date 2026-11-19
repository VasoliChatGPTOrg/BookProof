# Verification and architecture checkpoint

| Item | Current state |
|---|---|
| Features | 131 of 191 completed. 60 remain. Next full feature checkpoint 141. |
| Verified source | `3f7c027` |
| Compiler | SDK 11.0.100, C# 15, net10.0, nullable enabled and warnings as errors |
| Release build | Zero warnings and errors |
| Tests | 146 Core, 245 GUI, four packaging and 25 CI policy, measurement and style checks passed |
| Other checks | Formatter, typed resources, icons and feature checklist passed. The runner parser and actionlint were not run because PowerShell and actionlint were unavailable. Runner scripts and the manifest test changed through the separate merge of `4bf0419` and remain unverified here. |
| Distribution | Source `dcbb346` passed standalone Linux execution and Windows x64 cross-publishing. Native Windows launch is pending. |
| GitHub Actions | Hosted jobs are not started because account payments failed or the spending limit is exhausted (GitHub Billing & plans message). [Run 44437428542](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/44437428542) for `8c364a3` still ran with `ubuntu-latest` labels, so `BOOKPROOF_SELF_HOSTED` is not yet `true`. Both VMware runners report Idle with the `bookproof-linux` and `bookproof-windows` labels. |
| Feature batch | Technical-debt pass with zero new features |

Named styles have one identity owner in Core. The desktop gallery,
inspector and editor reuse the default style for a tag, created style
classes and shared CSS weight and slant presentation. Inspector and
style editor text use resources, and editor choices carry typed values.
The style gallery retires the command controls of the gallery it
replaces. Comparison options use one command table and localized
labels, help and summaries. Find controls, review states and Explorer
resource roles, groups and descriptions use resources. Find statuses
and match locations use resources, and search settings are described
in the App rather than Core. The language dialog uses typed modes.

TD-05, TD-06 and TD-08 are addressed. Workspace tabs are typed and keep
the numeric saved format. View preferences have one normalizer, and
behavioral limits are named at their owners. Format and markup
vocabulary lives in Core/Markup. Every desktop caption comes from a
catalog, and templates present domain enums by localized captions.

Regression checks cover default identity per tag, replacement of a
created style's managed class, numeric weight and oblique rendering in
the gallery and editor, typed inherit and keep-tag choices, localized
inspector text, gallery control retirement, comparison captions and
summaries per scope, Find help from the regex timeout, Explorer labels,
the review toggle, typed language modes, presentation field names,
Find statuses, workspace tab defaults and persisted numbers, view
normalizers, named limits in error messages, inferred media types, XML
markers around IDs, CSS reference kinds, localized Core captions and
book-wide display locations, enum presentation in templates, the typed
split layout choice and PDF region labels.

This environment did not retain logs or measurements outside the session.
See the [debt register](../../TECHNICAL-DEBT.md),
[architecture review](../ARCHITECTURE-REVIEW.md) and
[runner handoff](../RUNNER-HANDOFF.md).
