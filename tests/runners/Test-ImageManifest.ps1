#Requires -Version 5.1
$ErrorActionPreference = 'Stop'
$scriptPath = Join-Path $PSScriptRoot '../../scripts/runners/Setup-RunnerVMs.ps1'
$tokens = $null
$errors = $null
$ast = [Management.Automation.Language.Parser]::ParseFile([IO.Path]::GetFullPath($scriptPath),[ref]$tokens,[ref]$errors)
if ($errors.Count) { throw ($errors | Out-String) }
# Load only the pure manifest reader, without running provisioning or requiring an administrator/VMware.
$reader = $ast.Find({ param($node) $node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq 'Get-Sha256FromManifest' },$false)
if (-not $reader) { throw 'Manifest reader was not found.' }
. ([scriptblock]::Create($reader.Extent.Text))
$directory = Join-Path ([IO.Path]::GetTempPath()) ('bookproof-manifest-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $directory | Out-Null
try {
    $path = Join-Path $directory 'SHA256SUMS'
    $name = 'noble-server-cloudimg-amd64.vmdk'
    $hash = '9a1e3959c9f4ad9d4752101fd4ff9a43191fb7d72e61fa20e033f9fd235ce794'
    $other = 'a' * 64
    $utf8 = New-Object Text.UTF8Encoding($false)
    $bom = New-Object Text.UTF8Encoding($true)
    foreach ($format in @("$hash *$name`n", "$($hash.ToUpperInvariant())  $name`r`n", "$hash`t./$name`t`n")) {
        [IO.File]::WriteAllBytes($path,$utf8.GetBytes("$other *noble-server-cloudimg-arm64.vmdk`n$format"))
        if ((Get-Sha256FromManifest $path $name) -cne $hash) { throw 'Wrong VMDK checksum selected.' }
    }
    [IO.File]::WriteAllText($path,"$hash *$name`r`n",$bom)
    if ((Get-Sha256FromManifest $path $name) -cne $hash) { throw 'UTF-8 BOM was not handled.' }
    foreach ($invalid in @("$other *noble-server-cloudimg-arm64.vmdk`n", "$hash *$name`n$hash *$name`n", '<html>Proxy response instead of a manifest</html>', "$hash *noble-server-cloudimg-amd64Xvmdk")) {
        [IO.File]::WriteAllText($path,$invalid,$utf8)
        $rejected = $false
        try { Get-Sha256FromManifest $path $name | Out-Null } catch { $rejected = $_.Exception.Message -like 'Expected exactly one SHA-256 entry*' }
        if (-not $rejected) { throw 'Missing, duplicate, HTML or wrong-filename manifest was not rejected.' }
    }
    Write-Host 'PASS manifest parsing: byte-written UTF-8, binary/text markers, CRLF, tabs, BOM, ./ prefix, exact architecture/name, missing/duplicate/HTML rejection; provisioning script parses.'
    # PCIe controllers (LSI SAS, e1000e, AHCI) need root ports; without them VMware reports "No PCIe slot available for SCSI0".
    $vmxWriter = $ast.Find({ param($node) $node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq 'New-RunnerVmx' },$false)
    if (-not $vmxWriter) { throw 'VMX writer was not found.' }
    $vmxTemplate = $vmxWriter.Extent.Text
    foreach ($port in 4..7) {
        foreach ($line in @("pciBridge$port.present = `"TRUE`"", "pciBridge$port.virtualDev = `"pcieRootPort`"", "pciBridge$port.functions = `"8`"")) {
            if (-not $vmxTemplate.Contains($line)) { throw "VMX template lacks '$line'." }
        }
    }
    if (-not $vmxTemplate.Contains('pciBridge0.present = "TRUE"')) { throw 'VMX template lacks the legacy PCI bridge.' }
    Write-Host 'PASS VMX template: PCI bridge 0 and PCIe root ports 4-7 are present for SCSI, SATA and network controllers.'
} finally { Remove-Item -LiteralPath $directory -Recurse -Force }
