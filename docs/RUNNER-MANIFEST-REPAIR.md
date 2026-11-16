# Repair an existing runner setup script

Use this if `Setup-RunnerVMs.ps1` stops with:

```text
Ubuntu did not publish the expected VMDK checksum.
```

Canonical still publishes the requested VMDK in its
[SHA256SUMS](https://cloud-images.ubuntu.com/noble/current/SHA256SUMS).
An older script reads `Invoke-WebRequest.Content` directly. That response can be
bytes instead of text in Windows PowerShell. The repair downloads the checksum
manifest to a temporary file and reads UTF-8 text explicitly. The original SHA-256
verification remains in place.

The repository's main setup script is already fixed. The following block patches
an older local copy in place, preserving its paths, guest configuration and cached
downloads. It makes a uniquely named backup and checks the repaired script's
syntax before writing. It refuses to change the file unless exactly one matching
download line exists.

Open an **Administrator PowerShell** console. If your prompt is Command Prompt
(`C:\Windows\System32>`), enter `powershell.exe -NoProfile` first. Paste this block,
adjusting only `$scriptPath` if necessary:

```powershell
$ErrorActionPreference = 'Stop'
$scriptPath = 'E:\Vaso\Projects\Scripts\Setup-RunnerVMs.ps1'
$text = [IO.File]::ReadAllText($scriptPath)
$pattern = '(?im)^[ \t]*\$(\w+)[ \t]*=[ \t]*\(Invoke-WebRequest[ \t]+([^\r\n]*SHA256SUMS[^\r\n]*)\)\.Content[ \t]*\r?$'
$found = [regex]::Matches($text,$pattern)
if ($found.Count -ne 1) {
    throw 'Expected one SHA256SUMS .Content line. No files changed. Check whether this copy was already repaired.'
}
$match = $found[0]
$replacement = @'
$checksumFile = [IO.Path]::GetTempFileName()
try {
    Invoke-WebRequest __REQUEST__ -OutFile $checksumFile
    $__VARIABLE__ = [IO.File]::ReadAllText($checksumFile,[Text.Encoding]::UTF8)
} finally {
    Remove-Item -LiteralPath $checksumFile -ErrorAction SilentlyContinue
}
'@
$replacement = $replacement.Replace('__REQUEST__',$match.Groups[2].Value).Replace('__VARIABLE__',$match.Groups[1].Value)
$updated = $text.Remove($match.Index,$match.Length).Insert($match.Index,$replacement)
$tokens = $null
$parseErrors = $null
[Management.Automation.Language.Parser]::ParseInput($updated,[ref]$tokens,[ref]$parseErrors) | Out-Null
if ($parseErrors.Count) { throw ($parseErrors | Out-String) }
$backup = $scriptPath + '.backup-' + [guid]::NewGuid().ToString('N')
Copy-Item -LiteralPath $scriptPath -Destination $backup
[IO.File]::WriteAllText($scriptPath,$updated,(New-Object Text.UTF8Encoding($true)))
Write-Host "Repaired $scriptPath. Backup: $backup"
```

After the repair succeeds, run the same original command:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File E:\Vaso\Projects\Scripts\Setup-RunnerVMs.ps1
```

Keep the same `-Root` if you supplied one originally. Do not delete `Downloads`
or the Windows ISO: the setup reuses the cached ISO. You will enter the temporary
guest password again. At this checksum failure, VM creation has not started yet.
If either VM directory already exists, stop rather than delete or overwrite a VM.

If a later error explicitly reports **Ubuntu VMDK checksum mismatch**, the cached
Ubuntu image may predate Canonical's moving `current` manifest. Remove only the
cached Ubuntu VMDK and retry; retain the Windows ISO and checksum verification.

The repository fix includes portable manifest/parser checks and a Windows
PowerShell CI check. Actual VMware guest installation must still complete on the
Windows host; the Linux development environment cannot verify that installation.
