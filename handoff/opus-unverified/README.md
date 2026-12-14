# Unverified Opus runner work (stopped on request, 2026-12-08)

The agents were stopped before their final report, so none of these patches has been reviewed by the runner, and none has been pushed to main. Each patch is one commit. Apply with `git am` onto current main, then rebuild and run the checks the commit message lists before pushing.

| Patch | Base (main) | Scope |
|---|---|---|
| 0001-Lay-the-shared-workspace-out-for-touch-tablets… | 6c7da4e3 | #573 touch tablet/phone layout. The agent last reported 2/3 failures in a test group that it says also fail on main; investigate them. |
| 0001-Run-the-trim-single-file-and-AOT-analyzers-on-the-te… | 6c7da4e3 | TD-75 #621, test-project analyzer sites. The agent was updating post-rebase counts in the message. |
| 0001-Route-focus-commands-explicitly-and-share-the-PDF-fo… | b0ff9ccf | TD-79 and TD-84 (proposed in #527). The agent was running the `view` GUI subset on the rebased build. |

TD-82 (proposed in #527) had only just started (one line in GuiSuite.cs) and was discarded.
