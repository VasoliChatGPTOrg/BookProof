# VMware Workstation Pro runners

This guide documents the former private-repository runner setup. BookProof now
uses standard GitHub-hosted runners; personal runners are not needed for CI.

`scripts/runners/Setup-RunnerVMs.ps1` is one self-contained Windows PowerShell
5.1+ script. Install and open VMware Workstation Pro first, then run the script
from an elevated PowerShell console. It creates two new guest VMs, not host runners:

- Windows Server 2025 Standard Evaluation with Desktop Experience (ISO index 2).
- Ubuntu 24.04 LTS from Canonical's cloud VMDK, converted and expanded by VMware.

Defaults: `D:\vmware` as the data root, 24 GB RAM per guest, two vCPUs each, and
one growable 80 GB disk per guest. Reserve at least 60 GB currently free on that
drive, with further space for build caches/download history; running both guests
needs more than 48 GB host RAM plus headroom for the host. RAM, CPU, disk,
root directory, repository URL, ISO URL/hash and Windows image index are parameters.
Existing VM target directories are never overwritten. Workstation's vmrun and
vmware-vdiskmanager must exist; Player is not supported by this script.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\runners\Setup-RunnerVMs.ps1
```

Windows uses the [official Microsoft evaluation ISO](https://www.microsoft.com/en-us/evalcenter/download-windows-server-2025).
Its evaluation expires after 180 days and must activate online within the first ten
days; apply Windows Updates. This is not a permanent Windows license. An optional
`-WindowsIsoSha256` verifies an owner-supplied expected ISO hash. Ubuntu's download
is checked against Canonical's HTTPS SHA256SUMS. GitHub release installers/runner
archives require their published SHA-256 digest; Python and Visual C++ installers
also receive Windows signature checks. No GitHub PAT or runner registration token
is embedded in either setup ISO.

If an older script stops with `Ubuntu did not publish the expected VMDK checksum`,
use the [in-place PowerShell repair](RUNNER-MANIFEST-REPAIR.md), or
update the script and rerun with the **same Root**. The failure occurs before VM
directories are created. Keep `Downloads` and the Windows ISO: existing downloads
are reused. The updated script saves `Downloads/Ubuntu-SHA256SUMS` and reads UTF-8
text explicitly, avoiding PowerShell byte-array `.Content` responses. It requires
exactly one checksum for the requested filename and never skips hash validation.
If the moving Ubuntu `current` image changed since a cached VMDK was downloaded,
remove only that cached VMDK and rerun; retain the Windows ISO. Do not remove or
overwrite already-created VM directories.

Run the portable parser/manifest regression check without provisioning:

```powershell
powershell.exe -NoProfile -File .\tests\runners\Test-ImageManifest.ps1
```

## Guest preparation and registration

A temporary guest password is requested securely, then necessarily written into
the unattended setup media. The VM directory ACL is restricted to the current
user, Administrators and SYSTEM. Disconnect installation/setup CDs after preparation,
change the temporary guest passwords, and delete `SetupMedia`. Both guests use NAT;
VMware shared folders, clipboard integration and drag-and-drop are disabled. No
host runner service, scheduled task or build tooling is installed.

Windows may ask for a key at initial ISO boot. Installation/preparation then runs
automatically and reboots once. Log in as **Administrator** with the chosen guest
password. Check `C:\RunnerSetup\READY.txt`, then run an elevated PowerShell:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File C:\RunnerSetup\Register-Windows.ps1
```

Ubuntu prepares automatically through a NoCloud CIDATA ISO. Log in as **runner**
with the chosen password, wait for `/srv/runner-setup/READY`, then run:

```bash
/srv/runner-setup/register-runner.sh
```

Obtain a **separate fresh token for each OS** from repository Settings → Actions →
Runners → New self-hosted runner. Paste just the registration token into the guest's
prompt. Do not paste a PAT. Registration installs autostart guest services. The
Windows service uses NETWORK SERVICE; Linux runs as runner. The guests receive the
custom labels `bookproof-windows` and `bookproof-linux` and keep the default
self-hosted/OS/X64 labels. Linux jobs require `bookproof-linux`; Windows jobs require
only the default labels. Verify both runners show Idle before enabling their workflow mode.

Guest setup logs: `C:\RunnerSetup\setup.log` and
`/var/log/bookproof-runner-setup.log`. Failed preparation does not create READY.
The script was checked with the PowerShell parser (including embedded Windows
scripts), Bash syntax checks, generated XML/YAML/base64 and VMX checks, compilation
of the ISO writer, and actionlint for workflow expressions. A complete VMware
Windows/Ubuntu installation was not executed in the Linux development environment.

## Select the runners in GitHub Actions

The public repository uses GitHub-hosted runners unconditionally. The former
`BOOKPROOF_SELF_HOSTED` Actions variable has no effect. Remove repository-level
personal runner registrations and exclude this repository from any organization
self-hosted runner group before exposing personal machines to public workflows.
The provisioning scripts below remain available for a separate private setup.

In the former self-hosted mode prepare/tests and Linux/macOS cross-publishes use the Linux VM. Windows
publishes and x64/x86 executable checks run on any self-hosted Windows X64 runner
available to the repository: the Windows VM or the organization runner `BP-WIN-RUNNER`
that replaces it while the VM is offline. Such a runner needs the guest's preinstalled
.NET SDKs, Python and PowerShell 7, which replace hosted setup actions. Only trusted main/tag runs are eligible;
pull requests and arbitrary branch pushes do not execute on personal VMs.
One active workflow still finishes while the newest pending run batches pushes.

Guests need .NET SDK 11.0.100 for the pinned C# 15 compiler and the .NET 10 SDK/runtime
for the application/tests. The provisioning script installs both. Existing guests
must add SDK 11.0.100 before running the updated workflow; keep both on the guest,
never install runner tooling on the Windows host.

Guests keep no packages. Each desktop job uploads its verified package from the
job workspace straight to the draft GitHub Release, and the final release job
publishes the complete set or discards an incomplete draft. The job summaries
link to the published release. Folders under `C:\Builds` or `/srv/builds` left
by earlier workflow versions are unused and can be deleted. [Release and retention policy](CI-ARTIFACTS.md)
