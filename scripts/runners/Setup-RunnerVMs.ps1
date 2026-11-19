#Requires -Version 5.1
#Requires -RunAsAdministrator
[CmdletBinding()]
param(
    [string]$Root = 'C:\GitHub-Runner-VMs',
    [ValidatePattern('^https://github\.com/[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$')]
    [string]$RepositoryUrl = 'https://github.com/VasoliChatGPTOrg/BookProof',
    [ValidateRange(4096,65536)][int]$WindowsMemoryMB = 6144,
    [ValidateRange(2048,65536)][int]$LinuxMemoryMB = 4096,
    [ValidateRange(1,16)][int]$Processors = 2,
    [ValidateRange(40,512)][int]$DiskGB = 80,
    [ValidateRange(1,16)][int]$WindowsImageIndex = 2,
    [uri]$WindowsIsoUrl = 'https://go.microsoft.com/fwlink/?clcid=0x409&country=us&culture=en-us&linkid=2345730',
    [ValidatePattern('^$|^[a-fA-F0-9]{64}$')][string]$WindowsIsoSha256 = '',
    [string]$VMwareDirectory = ''
)
$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$utf8 = New-Object Text.UTF8Encoding($false)
$Root = [IO.Path]::GetFullPath($Root)
if ($Root -notmatch '^[A-Za-z]:\\' -or $Root -match '["\r\n]') { throw 'Use a local drive path without quotes or newlines.' }
$drive = [IO.DriveInfo]::new([IO.Path]::GetPathRoot($Root))
if ($drive.AvailableFreeSpace -lt 60GB) { throw 'At least 60 GB of free space is required; reserve more for build caches.' }
$vmWindows = Join-Path $Root 'Windows'
$vmLinux = Join-Path $Root 'Ubuntu'
if ((Test-Path $vmWindows) -or (Test-Path $vmLinux)) { throw 'A target VM directory exists. Choose a new -Root; existing VMs are never overwritten.' }
$candidates = @($VMwareDirectory,"${env:ProgramFiles(x86)}\VMware\VMware Workstation","$env:ProgramFiles\VMware\VMware Workstation") | Where-Object { $_ }
$VMwareDirectory = $candidates | Where-Object { Test-Path (Join-Path $_ 'vmware-vdiskmanager.exe') } | Select-Object -First 1
if (-not $VMwareDirectory) { throw 'Install VMware Workstation Pro first, or supply -VMwareDirectory.' }
$diskManager = Join-Path $VMwareDirectory 'vmware-vdiskmanager.exe'
$vmrun = Join-Path $VMwareDirectory 'vmrun.exe'
if (-not (Test-Path $vmrun)) { throw 'vmrun.exe is missing from the Workstation Pro installation.' }
$cache = Join-Path $Root 'Downloads'
$media = Join-Path $Root 'SetupMedia'
New-Item -ItemType Directory -Force $Root,$cache,$media | Out-Null
# Setup media contains a temporary guest password, never GitHub credentials.
$identity = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
& icacls.exe $Root /inheritance:r /grant:r "*${identity}:(OI)(CI)F" '*S-1-5-18:(OI)(CI)F' '*S-1-5-32-544:(OI)(CI)F' | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Could not restrict access to the VM directory.' }
function Write-Utf8([string]$Path,[string]$Content) { [IO.File]::WriteAllText($Path,$Content.Replace("`r`n","`n"),$utf8) }
function Get-Download([uri]$Url,[string]$Path) {
    if ($Url.Scheme -ne 'https') { throw 'Only HTTPS downloads are allowed.' }
    if (Test-Path $Path) { return }
    Write-Host "Downloading $Url"
    Invoke-WebRequest $Url -UseBasicParsing -OutFile ($Path + '.partial')
    Move-Item ($Path + '.partial') $Path
}
function Get-Sha256FromManifest([string]$Path,[string]$Name) {
    # Windows PowerShell may expose Invoke-WebRequest.Content as bytes. Always parse the downloaded file as text.
    $hashes = @()
    foreach ($line in [IO.File]::ReadAllLines([IO.Path]::GetFullPath($Path),[Text.Encoding]::UTF8)) {
        $entry = [regex]::Match($line,'^([a-fA-F0-9]{64})[ \t]+\*?(?:\./)?([^ \t\r\n]+)[ \t]*$')
        if ($entry.Success -and $entry.Groups[2].Value -ceq $Name) { $hashes += $entry.Groups[1].Value.ToLowerInvariant() }
    }
    if ($hashes.Count -ne 1) { throw "Expected exactly one SHA-256 entry for '$Name' in '$Path'; found $($hashes.Count). Inspect the saved manifest; checksum validation was not bypassed." }
    return $hashes[0]
}
function Invoke-VMware([string]$Tool,[string[]]$Arguments) {
    & $Tool @Arguments
    if ($LASTEXITCODE -ne 0) { throw "VMware command failed: $Tool (exit $LASTEXITCODE)" }
}
# IMAPI is built into Windows; no host runner or ISO utility is installed.
Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
public static class RunnerIsoWriter {
    public static void Save(object source, string destination) {
        var input = (IStream)source;
        var buffer = new byte[1024 * 1024];
        var read = Marshal.AllocHGlobal(4);
        try {
            using (var output = new FileStream(destination, FileMode.Create)) {
                while (true) {
                    input.Read(buffer, buffer.Length, read);
                    int count = Marshal.ReadInt32(read);
                    if (count == 0) break;
                    output.Write(buffer, 0, count);
                }
            }
        } finally { Marshal.FreeHGlobal(read); }
    }
}
'@
function New-SeedIso([string]$Directory,[string]$Destination,[string]$Label) {
    $image = New-Object -ComObject IMAPI2FS.MsftFileSystemImage
    $image.FileSystemsToCreate = 3
    $image.VolumeName = $Label
    $image.Root.AddTree($Directory,$false)
    $result = $image.CreateResultImage()
    [RunnerIsoWriter]::Save($result.ImageStream,$Destination)
}
$guestWindows = @'
#Requires -RunAsAdministrator
$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$setupRoot = 'C:\RunnerSetup'
New-Item -ItemType Directory -Force $setupRoot | Out-Null
Start-Transcript -Path "$setupRoot\setup.log" -Append
try {
    $source = Split-Path -Parent $PSCommandPath
    Copy-Item "$source\Register-Windows.ps1" "$setupRoot\Register-Windows.ps1" -Force
    $winlogon = 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon'
    Set-ItemProperty $winlogon AutoAdminLogon '0'
    Remove-ItemProperty $winlogon DefaultPassword -ErrorAction SilentlyContinue
    function Get-VerifiedAsset([string]$Repository, [string]$Pattern, [string]$Destination) {
        $release = Invoke-RestMethod "https://api.github.com/repos/$Repository/releases/latest" -Headers @{'User-Agent'='BookProof-runner-setup'}
        $assets = @($release.assets | Where-Object name -Match $Pattern)
        if ($assets.Count -ne 1 -or $assets[0].digest -notmatch '^sha256:([a-f0-9]{64})$') { throw "Missing unique asset/SHA-256 digest for $Repository" }
        $expected = $Matches[1]
        if (-not $assets[0].browser_download_url.StartsWith("https://github.com/$Repository/releases/download/")) { throw 'Unexpected asset download origin.' }
        Invoke-WebRequest $assets[0].browser_download_url -UseBasicParsing -OutFile $Destination
        if ((Get-FileHash $Destination -Algorithm SHA256).Hash -ne $expected) { throw "Checksum mismatch: $Destination" }
    }
    function Invoke-Installer([string]$File, [string]$Arguments) {
        $process = Start-Process -FilePath $File -ArgumentList $Arguments -Wait -PassThru
        if ($process.ExitCode -notin @(0,3010)) { throw "Installer failed ($($process.ExitCode)): $File" }
    }
    Get-VerifiedAsset 'git-for-windows/git' '^Git-[0-9.]+-64-bit\.exe$' "$setupRoot\git.exe"
    Invoke-Installer "$setupRoot\git.exe" '/VERYSILENT /NORESTART /SP-'
    Get-VerifiedAsset 'PowerShell/PowerShell' '^PowerShell-[0-9.]+-win-x64\.zip$' "$setupRoot\powershell.zip"
    Expand-Archive "$setupRoot\powershell.zip" 'C:\Tools\PowerShell'
    $listing = (Invoke-WebRequest 'https://www.python.org/ftp/python/' -UseBasicParsing).Content
    $pythonVersion = @([regex]::Matches($listing,'href="(3\.14\.\d+)/"') | ForEach-Object { [version]$_.Groups[1].Value } | Sort-Object -Descending)[0].ToString()
    if (-not $pythonVersion) { throw 'Could not select a maintained Python 3.14 installer.' }
    Invoke-WebRequest "https://www.python.org/ftp/python/$pythonVersion/python-$pythonVersion-amd64.exe" -UseBasicParsing -OutFile "$setupRoot\python.exe"
    if ((Get-AuthenticodeSignature "$setupRoot\python.exe").Status -ne 'Valid') { throw 'Python installer signature validation failed.' }
    Invoke-Installer "$setupRoot\python.exe" '/quiet InstallAllUsers=1 TargetDir=C:\Tools\Python PrependPath=1 Include_test=0'
    Invoke-WebRequest 'https://dot.net/v1/dotnet-install.ps1' -UseBasicParsing -OutFile "$setupRoot\dotnet-install.ps1"
    & "$setupRoot\dotnet-install.ps1" -Channel '10.0' -InstallDir 'C:\Tools\dotnet'
    & "$setupRoot\dotnet-install.ps1" -Version '11.0.100' -InstallDir 'C:\Tools\dotnet'
    if (-not (Test-Path 'C:\Tools\dotnet\dotnet.exe')) { throw '.NET SDK installation failed.' }
    foreach ($architecture in @('x64','x86')) {
        $redist = "$setupRoot\vc-redist-$architecture.exe"
        Invoke-WebRequest "https://aka.ms/vs/17/release/vc_redist.$architecture.exe" -UseBasicParsing -OutFile $redist
        $signature = Get-AuthenticodeSignature $redist
        if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch 'Microsoft Corporation') { throw 'Visual C++ installer signature validation failed.' }
        Invoke-Installer $redist '/install /quiet /norestart'
    }
    Get-VerifiedAsset 'actions/runner' '^actions-runner-win-x64-[0-9.]+\.zip$' "$setupRoot\runner.zip"
    New-Item -ItemType Directory -Force 'C:\actions-runner','C:\ci-work','C:\Builds','C:\Tools\dotnet','C:\Tools\Python' | Out-Null
    Expand-Archive "$setupRoot\runner.zip" 'C:\actions-runner'
    foreach ($directory in @('C:\actions-runner','C:\ci-work','C:\Builds')) {
        & icacls.exe $directory /grant '*S-1-5-20:(OI)(CI)M' | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "Could not grant the runner service access to $directory" }
    }
    $path = [Environment]::GetEnvironmentVariable('Path','Machine')
    [Environment]::SetEnvironmentVariable('Path',"C:\Tools\dotnet;C:\Tools\Python;C:\Tools\Python\Scripts;C:\Program Files\Git\cmd;C:\Tools\PowerShell;$path",'Machine')
    [Environment]::SetEnvironmentVariable('DOTNET_ROOT','C:\Tools\dotnet','Machine')
    Set-Content "$setupRoot\READY.txt" 'Preparation complete. Run C:\RunnerSetup\Register-Windows.ps1 as Administrator after restarting.'
    $shell = New-Object -ComObject WScript.Shell
    $shortcut = $shell.CreateShortcut('C:\Users\Public\Desktop\Register GitHub runner.lnk')
    $shortcut.TargetPath = 'powershell.exe'
    $shortcut.Arguments = '-NoProfile -ExecutionPolicy Bypass -File C:\RunnerSetup\Register-Windows.ps1'
    $shortcut.Save()
    Remove-Item "$setupRoot\runner.zip" -Force
} catch {
    Write-Error $_
    throw
} finally { Stop-Transcript }
Write-Host 'Preparation complete. Restarting the guest so services inherit the tool paths.'
Restart-Computer -Force
'@

$registerWindows = @'
#Requires -RunAsAdministrator
$ErrorActionPreference = 'Stop'
Set-Location 'C:\actions-runner'
if (Test-Path '.runner') { throw 'This VM already has a configured runner. Remove it through GitHub and config.cmd remove before registering again.' }
$secure = Read-Host 'Paste a fresh Windows registration token from GitHub Settings > Actions > Runners > New self-hosted runner' -AsSecureString
$pointer = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
try {
    $registration = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($pointer)
    & .\config.cmd --unattended --url '__REPO_URL__' --token $registration --name 'bookproof-windows-vm' --labels 'bookproof-windows' --work 'C:\ci-work' --runasservice --windowslogonaccount 'NT AUTHORITY\NETWORK SERVICE'
    if ($LASTEXITCODE -ne 0) { throw 'Runner registration failed. Generate a new token and retry.' }
} finally {
    $registration = $null
    [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($pointer)
    $secure.Dispose()
}
Get-Service 'actions.runner.*' | Start-Service
Write-Host 'Windows VM runner registered. Verify that GitHub shows it as Idle.'
'@

$guestLinux = @'
#!/usr/bin/env bash
set -euo pipefail
exec > >(tee -a /var/log/bookproof-runner-setup.log) 2>&1
export DEBIAN_FRONTEND=noninteractive NEEDRESTART_MODE=a
apt-get update
apt-get install -y ca-certificates curl git python3 python3-venv python-is-python3 jq unzip tar gzip open-vm-tools libicu74 libssl3t64 libfontconfig1 libx11-6 libice6 libsm6 libxrandr2 libxi6 libxcursor1 libxrender1 libxext6 fonts-dejavu-core
mkdir -p /srv/tmp
export TMPDIR=/srv/tmp
mkdir -p /srv/tools/dotnet /srv/actions-runner /srv/ci-work /srv/builds /srv/runner-setup
curl --fail --show-error --location --proto '=https' https://dot.net/v1/dotnet-install.sh -o /srv/runner-setup/dotnet-install.sh
bash /srv/runner-setup/dotnet-install.sh --channel 10.0 --install-dir /srv/tools/dotnet
bash /srv/runner-setup/dotnet-install.sh --version 11.0.100 --install-dir /srv/tools/dotnet
ln -sfn /srv/tools/dotnet/dotnet /usr/local/bin/dotnet
release=$(curl --fail --show-error --location --proto '=https' https://api.github.com/repos/actions/runner/releases/latest)
asset=$(jq -ce '[.assets[] | select(.name | test("^actions-runner-linux-x64-[0-9.]+\\.tar\\.gz$"))] | if length == 1 then .[0] else error("Expected one Linux runner asset") end' <<< "$release")
url=$(jq -r .browser_download_url <<< "$asset")
digest=$(jq -r '.digest // empty' <<< "$asset")
[[ "$url" == https://github.com/actions/runner/releases/download/* && "$digest" =~ ^sha256:[a-f0-9]{64}$ ]] || { echo 'Missing official runner URL/SHA-256 digest.'; exit 1; }
curl --fail --show-error --location --proto '=https' "$url" -o /srv/runner-setup/runner.tar.gz
printf '%s  %s\n' "${digest#sha256:}" /srv/runner-setup/runner.tar.gz | sha256sum --check -
tar -xzf /srv/runner-setup/runner.tar.gz -C /srv/actions-runner
/srv/actions-runner/bin/installdependencies.sh
install -m 0755 /root/bookproof-register-linux.sh /srv/runner-setup/register-runner.sh
chown -R runner:runner /srv/actions-runner /srv/ci-work /srv/builds /srv/tools /srv/runner-setup
printf '\ncd /srv/actions-runner\n/srv/runner-setup/register-runner.sh\n' > /home/runner/REGISTER-RUNNER.txt
chown runner:runner /home/runner/REGISTER-RUNNER.txt
apt-get clean
rm -f /srv/runner-setup/runner.tar.gz
printf '\nVM preparation finished. Log in as runner and run /srv/runner-setup/register-runner.sh\n'
touch /srv/runner-setup/READY
'@

$registerLinux = @'
#!/usr/bin/env bash
set -euo pipefail
cd /srv/actions-runner
if [[ -f .runner ]]; then
    echo 'This VM already has a configured runner. Remove it before registering again.' >&2
    exit 1
fi
read -r -s -p 'Paste a fresh Linux registration token from GitHub Settings > Actions > Runners > New self-hosted runner: ' registration
printf '\n'
trap 'unset registration' EXIT
./config.sh --unattended --url '__REPO_URL__' --token "$registration" --name bookproof-linux-vm --labels bookproof-linux --work /srv/ci-work
unset registration
sudo ./svc.sh install runner
sudo ./svc.sh start
printf 'Linux VM runner registered. Verify that GitHub shows it as Idle.\n'
'@

$unattend = @'
<?xml version="1.0" encoding="utf-8"?>
<unattend xmlns="urn:schemas-microsoft-com:unattend">
  <settings pass="windowsPE">
    <component name="Microsoft-Windows-International-Core-WinPE" processorArchitecture="amd64" publicKeyToken="31bf3856ad364e35" language="neutral" versionScope="nonSxS">
      <SetupUILanguage><UILanguage>en-US</UILanguage></SetupUILanguage><InputLocale>en-US</InputLocale><SystemLocale>en-US</SystemLocale><UILanguage>en-US</UILanguage><UserLocale>en-US</UserLocale>
    </component>
    <component name="Microsoft-Windows-Setup" processorArchitecture="amd64" publicKeyToken="31bf3856ad364e35" language="neutral" versionScope="nonSxS" xmlns:wcm="http://schemas.microsoft.com/WMIConfig/2002/State">
      <DiskConfiguration><Disk wcm:action="add"><DiskID>0</DiskID><WillWipeDisk>true</WillWipeDisk>
        <CreatePartitions><CreatePartition wcm:action="add"><Order>1</Order><Type>EFI</Type><Size>260</Size></CreatePartition><CreatePartition wcm:action="add"><Order>2</Order><Type>MSR</Type><Size>16</Size></CreatePartition><CreatePartition wcm:action="add"><Order>3</Order><Type>Primary</Type><Extend>true</Extend></CreatePartition></CreatePartitions>
        <ModifyPartitions><ModifyPartition wcm:action="add"><Order>1</Order><PartitionID>1</PartitionID><Format>FAT32</Format><Label>System</Label></ModifyPartition><ModifyPartition wcm:action="add"><Order>2</Order><PartitionID>3</PartitionID><Format>NTFS</Format><Label>Windows</Label><Letter>C</Letter></ModifyPartition></ModifyPartitions>
      </Disk><WillShowUI>OnError</WillShowUI></DiskConfiguration>
      <ImageInstall><OSImage><InstallFrom><MetaData wcm:action="add"><Key>/IMAGE/INDEX</Key><Value>__IMAGE_INDEX__</Value></MetaData></InstallFrom><InstallTo><DiskID>0</DiskID><PartitionID>3</PartitionID></InstallTo><WillShowUI>OnError</WillShowUI></OSImage></ImageInstall>
      <UserData><AcceptEula>true</AcceptEula><FullName>Runner administrator</FullName><Organization>BookProof</Organization></UserData>
    </component>
  </settings>
  <settings pass="specialize">
    <component name="Microsoft-Windows-Shell-Setup" processorArchitecture="amd64" publicKeyToken="31bf3856ad364e35" language="neutral" versionScope="nonSxS"><ComputerName>bp-win-runner</ComputerName><TimeZone>UTC</TimeZone></component>
  </settings>
  <settings pass="oobeSystem">
    <component name="Microsoft-Windows-International-Core" processorArchitecture="amd64" publicKeyToken="31bf3856ad364e35" language="neutral" versionScope="nonSxS"><InputLocale>en-US</InputLocale><SystemLocale>en-US</SystemLocale><UILanguage>en-US</UILanguage><UserLocale>en-US</UserLocale></component>
    <component name="Microsoft-Windows-Shell-Setup" processorArchitecture="amd64" publicKeyToken="31bf3856ad364e35" language="neutral" versionScope="nonSxS" xmlns:wcm="http://schemas.microsoft.com/WMIConfig/2002/State">
      <OOBE><HideEULAPage>true</HideEULAPage><HideWirelessSetupInOOBE>true</HideWirelessSetupInOOBE><ProtectYourPC>3</ProtectYourPC></OOBE>
      <UserAccounts><AdministratorPassword><Value>__PASSWORD_XML__</Value><PlainText>true</PlainText></AdministratorPassword></UserAccounts>
      <AutoLogon><Username>Administrator</Username><Enabled>true</Enabled><LogonCount>1</LogonCount><Password><Value>__PASSWORD_XML__</Value><PlainText>true</PlainText></Password></AutoLogon>
      <FirstLogonCommands><SynchronousCommand wcm:action="add"><Order>1</Order><Description>Prepare the isolated Windows runner</Description><CommandLine>powershell.exe -NoProfile -ExecutionPolicy Bypass -Command &quot;$d = Get-Volume | Where-Object { $_.DriveLetter -and (Test-Path ($_.DriveLetter + ':\Guest-Windows.ps1')) } | Select-Object -First 1; if (!$d) { throw 'Runner setup media missing' }; &amp; ($d.DriveLetter + ':\Guest-Windows.ps1')&quot;</CommandLine></SynchronousCommand></FirstLogonCommands>
    </component>
  </settings>
</unattend>
'@

$securePassword = Read-Host 'Choose a temporary guest password, at least 14 characters with upper/lowercase, digit and punctuation' -AsSecureString
$pointer = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($securePassword)
try {
    $guestPassword = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($pointer)
    if ($guestPassword.Length -lt 14 -or $guestPassword -cnotmatch '[A-Z]' -or $guestPassword -cnotmatch '[a-z]' -or $guestPassword -notmatch '\d' -or $guestPassword -notmatch '[^A-Za-z0-9]') { throw 'The guest password does not satisfy the stated requirements.' }
    $windowsSeed = Join-Path $media 'Windows'
    $linuxSeed = Join-Path $media 'Linux'
    New-Item -ItemType Directory -Force $windowsSeed,$linuxSeed | Out-Null
    Write-Utf8 (Join-Path $windowsSeed 'Guest-Windows.ps1') $guestWindows
    Write-Utf8 (Join-Path $windowsSeed 'Register-Windows.ps1') $registerWindows.Replace('__REPO_URL__',$RepositoryUrl)
    Write-Utf8 (Join-Path $windowsSeed 'Autounattend.xml') $unattend.Replace('__IMAGE_INDEX__',[string]$WindowsImageIndex).Replace('__PASSWORD_XML__',[Security.SecurityElement]::Escape($guestPassword))
    $bootstrap64 = [Convert]::ToBase64String($utf8.GetBytes($guestLinux.Replace("`r`n","`n")))
    $registration64 = [Convert]::ToBase64String($utf8.GetBytes($registerLinux.Replace('__REPO_URL__',$RepositoryUrl).Replace("`r`n","`n")))
    $passwordYaml = ConvertTo-Json $guestPassword -Compress
    Write-Utf8 (Join-Path $linuxSeed 'meta-data') "instance-id: bookproof-$([guid]::NewGuid().ToString('N'))`nlocal-hostname: bp-linux-runner`n"
    Write-Utf8 (Join-Path $linuxSeed 'user-data') @"
#cloud-config
users:
  - name: runner
    groups: [adm, sudo]
    shell: /bin/bash
    sudo: 'ALL=(ALL) NOPASSWD:ALL'
    lock_passwd: false
chpasswd:
  expire: false
  users:
    - name: runner
      password: $passwordYaml
      type: text
ssh_pwauth: false
growpart:
  mode: auto
  devices: ['/']
resize_rootfs: true
write_files:
  - path: /root/bookproof-bootstrap-linux.sh
    permissions: '0700'
    encoding: b64
    content: $bootstrap64
  - path: /root/bookproof-register-linux.sh
    permissions: '0755'
    encoding: b64
    content: $registration64
runcmd:
  - [bash, /root/bookproof-bootstrap-linux.sh]
"@
} finally {
    $guestPassword = $null
    [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($pointer)
    $securePassword.Dispose()
}
$windowsSeedIso = Join-Path $media 'windows-seed.iso'
$linuxSeedIso = Join-Path $media 'linux-seed.iso'
New-SeedIso $windowsSeed $windowsSeedIso 'RUNNERSETUP'
New-SeedIso $linuxSeed $linuxSeedIso 'CIDATA'
$windowsIso = Join-Path $cache 'Windows-Server-2025-Evaluation.iso'
Get-Download $WindowsIsoUrl $windowsIso
if ($WindowsIsoSha256 -and (Get-FileHash $windowsIso -Algorithm SHA256).Hash -ne $WindowsIsoSha256) { throw 'Windows ISO checksum mismatch.' }
Write-Host "Windows ISO SHA-256: $((Get-FileHash $windowsIso -Algorithm SHA256).Hash)"
$ubuntuBase = 'https://cloud-images.ubuntu.com/noble/current'
$ubuntuName = 'noble-server-cloudimg-amd64.vmdk'
$ubuntuDisk = Join-Path $cache $ubuntuName
$ubuntuSums = Join-Path $cache 'Ubuntu-SHA256SUMS'
Invoke-WebRequest "$ubuntuBase/SHA256SUMS" -UseBasicParsing -OutFile ($ubuntuSums + '.partial')
Move-Item ($ubuntuSums + '.partial') $ubuntuSums -Force
$expected = Get-Sha256FromManifest $ubuntuSums $ubuntuName
Get-Download "$ubuntuBase/$ubuntuName" $ubuntuDisk
if ((Get-FileHash $ubuntuDisk -Algorithm SHA256).Hash -ne $expected) { throw "Ubuntu VMDK checksum mismatch. Remove only the cached '$ubuntuDisk' and rerun with the same -Root to download it again. Keep the Windows ISO." }
New-Item -ItemType Directory $vmWindows,$vmLinux | Out-Null
Invoke-VMware $diskManager @('-c','-s',"${DiskGB}GB",'-a','lsilogic','-t','0',(Join-Path $vmWindows 'system.vmdk'))
Invoke-VMware $diskManager @('-r',$ubuntuDisk,'-t','0',(Join-Path $vmLinux 'system.vmdk'))
Invoke-VMware $diskManager @('-x',"${DiskGB}GB",(Join-Path $vmLinux 'system.vmdk'))
function New-RunnerVmx([string]$Directory,[string]$Name,[string]$GuestOS,[int]$Memory,[string]$Seed,[string]$InstallIso) {
    $config = @"
.encoding = "UTF-8"
config.version = "8"
virtualHW.version = "20"
displayName = "$Name"
guestOS = "$GuestOS"
memsize = "$Memory"
numvcpus = "$Processors"
firmware = "efi"
uefi.secureBoot.enabled = "FALSE"
pciBridge0.present = "TRUE"
pciBridge4.present = "TRUE"
pciBridge4.virtualDev = "pcieRootPort"
pciBridge4.functions = "8"
pciBridge5.present = "TRUE"
pciBridge5.virtualDev = "pcieRootPort"
pciBridge5.functions = "8"
pciBridge6.present = "TRUE"
pciBridge6.virtualDev = "pcieRootPort"
pciBridge6.functions = "8"
pciBridge7.present = "TRUE"
pciBridge7.virtualDev = "pcieRootPort"
pciBridge7.functions = "8"
ethernet0.present = "TRUE"
ethernet0.connectionType = "nat"
ethernet0.virtualDev = "e1000e"
ethernet0.addressType = "generated"
scsi0.present = "TRUE"
scsi0.virtualDev = "lsisas1068"
scsi0:0.present = "TRUE"
scsi0:0.fileName = "system.vmdk"
sata0.present = "TRUE"
sata0:1.present = "TRUE"
sata0:1.deviceType = "cdrom-image"
sata0:1.fileName = "$Seed"
isolation.tools.copy.disable = "TRUE"
isolation.tools.paste.disable = "TRUE"
isolation.tools.dnd.disable = "TRUE"
isolation.tools.hgfs.disable = "TRUE"
sharedFolder.maxNum = "0"
sound.present = "FALSE"
usb.present = "FALSE"
bios.bootDelay = "3000"
"@
    if ($InstallIso) { $config += "`nsata0:0.present = `"TRUE`"`nsata0:0.deviceType = `"cdrom-image`"`nsata0:0.fileName = `"$InstallIso`"`n" }
    $path = Join-Path $Directory 'runner.vmx'
    Write-Utf8 $path $config
    return $path
}
$windowsVmx = New-RunnerVmx $vmWindows 'BookProof Windows runner' 'windows2022srv-64' $WindowsMemoryMB $windowsSeedIso $windowsIso
$linuxVmx = New-RunnerVmx $vmLinux 'BookProof Linux runner' 'ubuntu-64' $LinuxMemoryMB $linuxSeedIso ''
Invoke-VMware $vmrun @('-T','ws','start',$windowsVmx,'gui')
Invoke-VMware $vmrun @('-T','ws','start',$linuxVmx,'gui')
Write-Host 'Both VMs started. No host runner, service, task, shared folder, or build tool was installed.'
Write-Host 'Windows: press a key if the installation ISO asks. Preparation installs tools, then reboots the guest.'
Write-Host 'Log in as Administrator. Check C:\RunnerSetup\READY.txt; run C:\RunnerSetup\Register-Windows.ps1 as Administrator.'
Write-Host 'Linux: log in as runner. Wait for /srv/runner-setup/READY; run /srv/runner-setup/register-runner.sh.'
Write-Host 'Use your chosen guest password for these logins. Obtain a separate fresh GitHub registration token for each OS.'
Write-Host 'After preparation, disconnect setup CDs, change the temporary guest passwords, and delete SetupMedia (contains the temporary password).'
Write-Host 'Windows Server Evaluation expires in 180 days. Activate it online within 10 days and apply Windows Updates.'
