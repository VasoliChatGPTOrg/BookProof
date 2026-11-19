# VMware Workstation Pro runners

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
Windows service uses NETWORK SERVICE; Linux runs as runner. Expected custom labels
are `bookproof-windows` and `bookproof-linux`; default self-hosted/OS/X64 labels
are retained. Verify both runners show Idle before enabling their workflow mode.

Guest setup logs: `C:\RunnerSetup\setup.log` and
`/var/log/bookproof-runner-setup.log`. Failed preparation does not create READY.
The script was checked with the PowerShell parser (including embedded Windows
scripts), Bash syntax checks, generated XML/YAML/base64 and VMX checks, compilation
of the ISO writer, and actionlint for workflow expressions. A complete VMware
Windows/Ubuntu installation was not executed in the Linux development environment.

## Select the runners in GitHub Actions

Trusted main and tag builds run on the VMware guests by default. Create repository
Actions variable **BOOKPROOF_SELF_HOSTED** with value **false** under Settings →
Secrets and variables → Actions → Variables to restore hosted runner selection;
removing the variable returns to the guests.

In this mode prepare/tests and Linux/macOS cross-publishes use the Linux VM. Windows
publishes and x64/x86 executable checks use the Windows VM. Preinstalled guest
.NET/Python replace hosted setup actions. Only trusted main/tag runs are eligible;
pull requests and arbitrary branch pushes do not execute on personal VMs.
One active workflow still finishes while the newest pending run batches pushes.

Guests need .NET SDK 11.0.100 for the pinned C# 15 compiler and the .NET 10 SDK/runtime
for the application/tests. The provisioning script installs both. Existing guests
must add SDK 11.0.100 before running the updated workflow; keep both on the guest,
never install runner tooling on the Windows host.

Self-hosted execution does not eliminate GitHub's separate artifact storage quota.
This mode preserves downloads outside the checkout in each guest instead of
uploading Actions artifacts or publishing a tag release:

- Windows: `C:\Builds\BookProof\<four-part-version>\<runtime>`.
- Linux/macOS: `/srv/builds/BookProof/<four-part-version>/<runtime>`.

The job summary gives the exact local path. Manage older local build folders to
retain free guest disk space. A green self-hosted run confirms tests, publishing,
packaging and native dependency checks; it does not claim a GitHub download was
uploaded. To resume automatic GitHub artifacts/tag releases, return to hosted mode
when its storage/billing constraints have been resolved.

The runner services start when their guests boot; the host must be awake and both
VMs running for jobs to execute. After a host restart, use Workstation Pro to start
the VMs again or configure its VM autostart separately.
