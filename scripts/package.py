#!/usr/bin/env python3
"""Package an RID-specific dotnet publish directory; no third-party dependencies."""
import argparse
import hashlib
from pathlib import Path
import plistlib
import re
import shlex
import shutil
import stat
import tarfile
import tempfile
import xml.etree.ElementTree as ET
import zipfile

ROOT = Path(__file__).resolve().parents[1]
RUNTIMES = ("win-x64", "win-arm64", "win-x86", "linux-x64", "linux-arm64", "osx-x64", "osx-arm64")
MAC_LAUNCH_MESSAGES = ("MacLaunchPermissionPrompt", "MacLaunchNeedsTerminal", "MacLaunchCanceled",
                       "MacLaunchPreparationFailed", "MacLaunchInvalidSignature", "MacLaunchReadme")


def macos_messages():
    result = {}
    for language, filename in (("en", "UiText.resx"), ("sr", "UiText.sr-Latn.resx")):
        root = ET.parse(ROOT / "src/BookProof.App/Localization" / filename)
        values = {item.attrib["name"]: item.findtext("value") for item in root.findall("data")}
        result[language] = {key: values[key] for key in MAC_LAUNCH_MESSAGES}
    return result


def macos_launcher(messages):
    script = (ROOT / "scripts/packaging/macos-launcher.sh").read_text(encoding="utf-8")
    for language, values in messages.items():
        for key, value in values.items():
            script = script.replace(f"@{key}_{language}@", shlex.quote(value))
    return script


def package(runtime: str, publish_dir: Path, output_dir: Path, version=None) -> Path:
    if runtime not in RUNTIMES:
        raise ValueError(f"Unsupported runtime: {runtime}")
    publish_dir, output_dir = publish_dir.resolve(), output_dir.resolve()
    base = ET.parse(ROOT / "src/BookProof.App/BookProof.App.csproj").findtext(".//Version")
    version = version or base + ".0"
    if not re.fullmatch(r"\d+\.\d+\.\d+\.\d+", version) or any(int(part) > 65534 for part in version.split('.')):
        raise ValueError("Distribution version must be major.minor.modification.build with .NET-compatible components")
    executable = "BookProof.exe" if runtime.startswith("win-") else "BookProof"
    name = f"BookProof-{version}-{runtime}"
    if runtime.startswith("win-"):
        binary = publish_dir / executable
        if not binary.is_file():
            raise ValueError(f"Incomplete single-file publish for {runtime}: missing Windows executable")
        with binary.open("rb") as stream:
            signature = stream.read(2)
        if signature != b"MZ":
            raise ValueError(f"Incomplete single-file publish for {runtime}: missing Windows executable")
        external = [file for file in publish_dir.rglob('*') if file.is_file() and (file.suffix.lower() == '.dll' or file.name.endswith(('.runtimeconfig.json', '.deps.json')))]
        if external:
            raise ValueError("Windows publish still requires external runtime files: " + ', '.join(file.name for file in external[:5]))
        output_dir.mkdir(parents=True, exist_ok=True)
        target = output_dir / (name + '.exe')
        shutil.copy2(binary, target)
        return target
    pdfium = "libpdfium.dylib" if runtime.startswith("osx-") else "libpdfium.so"
    skia = "libSkiaSharp.dylib" if runtime.startswith("osx-") else "libSkiaSharp.so"
    hostfxr = "libhostfxr.dylib" if runtime.startswith("osx-") else "libhostfxr.so"
    for required in (executable, "BookProof.dll", "BookProof.runtimeconfig.json", hostfxr, pdfium, skia, "samples/revision.epub"):
        if not (publish_dir / required).is_file():
            raise ValueError(f"Incomplete self-contained publish for {runtime}: missing {required}")
    output_dir.mkdir(parents=True, exist_ok=True)
    archive_path = output_dir / (name + (".tar.gz" if runtime.startswith("linux-") else ".zip"))
    mac_text = macos_messages() if runtime.startswith("osx-") else None
    with tempfile.TemporaryDirectory(prefix="bookproof-package-") as temp:
        staging = Path(temp) / name
        staging.mkdir()
        if runtime.startswith("osx-"):
            app = staging / "BookProof.app/Contents"
            binaries = app / "MacOS"
            shutil.copytree(publish_dir, binaries)
            (app / "Resources").mkdir()
            (app / "Info.plist").write_bytes(plistlib.dumps({
                "CFBundleName": "BookProof", "CFBundleDisplayName": "BookProof",
                "CFBundleIdentifier": "org.bookproof.desktop", "CFBundleExecutable": "BookProof",
                "CFBundlePackageType": "APPL", "CFBundleShortVersionString": ".".join(version.split(".")[:3]),
                "CFBundleVersion": version.split(".")[-1], "BookProofBuildVersion": version, "LSMinimumSystemVersion": "12.0",
                "NSHighResolutionCapable": True,
            }))
            (app / "PkgInfo").write_text("APPL????", encoding="ascii")
        else:
            binaries = staging
            shutil.copytree(publish_dir, binaries, dirs_exist_ok=True)
        for doc in ("LICENSE", "THIRD-PARTY-NOTICES.md", "README.md"):
            shutil.copy2(ROOT / doc, staging / doc)
        shutil.copy2(ROOT / "src/BookProof.App/Assets/Fonts/LICENSE.txt", staging / "FONT-LICENSE.txt")
        (binaries / executable).chmod(0o755)
        launcher = staging / "BookProof.sh"
        script = macos_launcher(mac_text) if mac_text is not None else '#!/bin/sh\nset -eu\ncd "$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)"\nexec "./BookProof" "$@"\n'
        launcher.write_text(script, encoding="utf-8")
        launcher.chmod(0o755)
        (staging / "START-HERE.txt").write_text(
            f"BookProof {version} - {runtime}\n\nExtract the entire archive before starting. .NET installation is not required.\n"
            + (mac_text["en"]["MacLaunchReadme"] + "\n\n" + mac_text["sr"]["MacLaunchReadme"] + "\n" if mac_text is not None else
               "Run ./BookProof.sh on an X11/XWayland desktop (glibc, fontconfig and X11 libraries required).\n")
            + "This build opens the new workspace UI by default; no preview flag is required.\n"
            + "Use --demo to load the included samples. See README.md for editing and workspace controls.\n"
            + "After a managed crash, look for BookProof-crash-*.txt beside the application; errors BookProof recovered from are counted in BookProof-error-*.txt. If this folder is not writable, reports use the local BookProof/CrashReports data folder.\n",
            encoding="utf-8")
        if archive_path.suffix == ".gz":
            with tarfile.open(archive_path, "w:gz") as archive:
                archive.add(staging, arcname=name)
        else:
            with zipfile.ZipFile(archive_path, "w", compression=zipfile.ZIP_DEFLATED) as archive:
                for file in sorted(staging.rglob("*")):
                    if file.is_file():
                        info = zipfile.ZipInfo.from_file(file, arcname=str(file.relative_to(staging.parent)))
                        info.create_system = 3
                        info.external_attr = (stat.S_IFREG | file.stat().st_mode & 0o777) << 16
                        archive.writestr(info, file.read_bytes(), compress_type=zipfile.ZIP_DEFLATED)
    with archive_path.open("rb") as stream:
        checksum = hashlib.file_digest(stream, "sha256").hexdigest()
    archive_path.with_name(archive_path.name + ".sha256").write_text(f"{checksum}  {archive_path.name}\n", encoding="ascii")
    return archive_path


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--runtime", required=True, choices=RUNTIMES)
    parser.add_argument("--publish-dir", required=True, type=Path)
    parser.add_argument("--output-dir", default=Path("artifacts/downloads"), type=Path)
    parser.add_argument("--version")
    args = parser.parse_args()
    print(package(args.runtime, args.publish_dir, args.output_dir, args.version))
