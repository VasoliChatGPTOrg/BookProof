# Desktop builds and releases

GitHub Actions runs the build, Core and headless GUI tests, style and CI checks
and packaging for Windows x64/ARM64/x86, Linux x64/ARM64 and macOS x64/ARM64.
All jobs use the same commit. Per branch or tag, the active run finishes and the
newest pending run picks up accumulated pushes. Use the run's SHA when reporting
results. Windows x64/x86 execute the single EXE in isolation. Linux x64 also
checks native dependencies. The other architectures are cross-published.

## Download a build

Every successful main build and explicit `vM.m.p` build publishes a
[GitHub Release](https://github.com/VasoliChatGPTOrg/BookProof/releases). Download the
versioned Windows EXE directly, or the Linux/macOS archive and checksum.
The version is `major.minor.modification.build`. The first three components come
from the app project or version tag. The build number is the workflow run number
and is stable across reruns. The main release tag is `build-<four-part-version>`.

The workflow opens a draft after tests and all seven packages pass, uploads
the files, verifies the seven packages and four checksum files, then makes the
release public. A failed upload leaves a draft that the same run can resume.
The release links back to its build and commit. Pull requests and ordinary
branches cannot publish. Follow the final **release** job and the release page
to confirm delivery.

The default VMware runners transfer packages from their guest disks directly
to GitHub Releases. Hosted runners use same-run Actions artifacts as temporary
transport with seven-day retention. GitHub accounts for Actions artifact storage
separately and may take 6–12 hours to reflect deletions. Keep any quota failure
visible. The [runner guide](SELF-HOSTED-RUNNERS.md) lists guest paths and labels.

## Keep or delete a build

**Clean desktop build history** runs at 00:17, 06:17, 12:17 and 18:17 UTC.
It retains six newest completed runs of **Build desktop apps**, every active
run and every marked run. Older unmarked runs are deleted regardless of outcome,
including their logs and Actions artifacts. Published releases and guest-disk
copies have independent lifetimes.

To keep an existing run, copy the numeric ID at the end of its Actions URL.
In **Settings → Secrets and variables → Actions → Variables**, add that ID to
the repository variable `BOOKPROOF_KEEP_RUNS`. Separate multiple IDs with
commas or spaces. Set the variable before cleanup starts. For a manual build,
select **Keep this run during scheduled cleanup** to add `[keep]` to its title.
An invalid ID stops cleanup before it can delete anything.

For a preview, select **Actions → Clean desktop build history → Run workflow**
and leave deletion unchecked. Select deletion to apply the same policy immediately.
