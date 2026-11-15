# External EPUBCheck workflow

BookProof Validation is an internal editorial/profile check. Its current result
scope explicitly says **BookProof internal checks · EPUBCheck not run**. Export
gating uses that internal result; exporting a file does not run or imply an
EPUBCheck pass. BookProof does not bundle, invoke or import results from EPUBCheck.

| Check | Purpose | Input |
|---|---|---|
| BookProof Validation | Active profile, selected semantic relationships and original/revision editorial audit | Committed revision and optional original |
| EPUBCheck | EPUB package and content conformance under that tool's supported EPUB specifications | Final exported `.epub` |
| Human proofreading / PDF verification | Text correctness, layout and correspondence to a scan | Books and actual reference PDF |

## Check the final exported EPUB

1. Resolve intended drafts and run BookProof Validation. Its caption identifies
   whether drafts remain outside the committed check.
2. Use **Export EPUB** to write a separate reviewed `.epub`. A saved `.bookproof`
   project is not the input to EPUBCheck.
3. Obtain EPUBCheck from the [official project](https://github.com/w3c/epubcheck),
   unpack its distribution, and install the Java runtime required by that release.
   Retain the full distribution and its supporting libraries. Use its documented
   release instructions rather than assuming a standalone downloaded JAR is enough.
4. Run the distribution's main JAR against the exported EPUB. Replace every example
   path below with the actual local path. Keep the result and the EPUB together.

Linux/macOS shell:

```sh
java -jar "/path/to/epubcheck/epubcheck.jar" "/path/to/reviewed.epub" > "/path/to/reviewed.epubcheck.txt" 2>&1
epubcheck_exit_code=$?
cat "/path/to/reviewed.epubcheck.txt"
printf 'EPUBCheck exit code: %s\n' "$epubcheck_exit_code"
```

Windows PowerShell:

```powershell
java -jar "C:\Tools\epubcheck\epubcheck.jar" "C:\Books\reviewed.epub" *> "C:\Books\reviewed.epubcheck.txt"
$epubcheckExitCode = $LASTEXITCODE
Get-Content "C:\Books\reviewed.epubcheck.txt"
Write-Output "EPUBCheck exit code: $epubcheckExitCode"
```

The JAR path/name can differ by distribution. Record the EPUBCheck and Java
versions used, preserve the full output, inspect errors and warnings, and interpret
the exit code according to that EPUBCheck release. A missing Java/JAR/library or
an unreadable input is a failed invocation, not a conforming EPUB result.

After a book correction, export again and rerun EPUBCheck on the new file. A report
belongs to those exact exported bytes; it does not certify a newer draft/project.
A successful conformance check does not establish OCR accuracy, visual fidelity,
editorial correctness, full accessibility or equivalence to the original PDF.
External findings do not automatically become BookProof Problems or PDF review
flags. Fix them deliberately through the appropriate book/source workflow.

This page documents the external step. The automated BookProof suites verify the
internal scope label; they do not claim that EPUBCheck itself was executed here.
