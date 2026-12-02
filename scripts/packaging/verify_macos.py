"""Exercise the released macOS launcher's quarantine flow on a native macOS runner."""
import argparse
import json
import os
from pathlib import Path
import platform
import plistlib
import subprocess
import tempfile
import time

PROCESS_TIMEOUT_SECONDS = 45


def has_quarantine(app):
    result = subprocess.run(["xattr", "-pr", "com.apple.quarantine", str(app)], capture_output=True,
                            text=True, timeout=PROCESS_TIMEOUT_SECONDS)
    return bool(result.stdout.strip())


def distribution_report(path, directory, version):
    report = json.loads(path.read_text())
    if report["Version"] != version:
        raise RuntimeError("Native managed version differs from the release")
    if Path(report["ApplicationDirectory"]).resolve() != directory:
        raise RuntimeError("Native crash reports would not be beside BookProof.app")
    return report


def interactive_launch(command, answer, *, env=None, timeout=PROCESS_TIMEOUT_SECONDS):
    master, slave = os.openpty()
    with os.fdopen(master, "wb") as console, os.fdopen(slave, "rb") as terminal:
        console.write((answer + "\n").encode("utf-8"))
        console.flush()
        return subprocess.run(command, stdin=terminal, env=env, capture_output=True,
                              encoding="utf-8", timeout=timeout)


def verify(directory, version):
    if platform.system() != "Darwin":
        raise RuntimeError("Native macOS is required for distribution verification")
    directory = directory.resolve()
    app = directory / "BookProof.app"
    launcher = directory / "BookProof.sh"
    # Mach-O has no Windows PE version resource; the bundle and managed versions own this contract.
    metadata_path = app / "Contents/Info.plist"
    metadata_source = metadata_path.read_bytes()
    metadata = plistlib.loads(metadata_source)
    if metadata["BookProofBuildVersion"] != version or \
            metadata["CFBundleShortVersionString"] + "." + metadata["CFBundleVersion"] != version:
        raise RuntimeError("Native bundle version differs from the release")
    quarantine = f"0083;{int(time.time()):x};BookProof verification;"
    subprocess.run(["xattr", "-wr", "com.apple.quarantine", quarantine, str(app)], check=True, timeout=PROCESS_TIMEOUT_SECONDS)
    with tempfile.TemporaryDirectory(prefix="bookproof-native-report-") as temporary:
        report_path = Path(temporary) / "verification.json"
        command = ["/bin/sh", str(launcher), "--verify-distribution", str(report_path)]
        try:
            metadata_path.write_bytes(metadata_source + b"\n")
            tampered = interactive_launch(command, "y")
            if tampered.returncode == 0 or report_path.exists() or not has_quarantine(app):
                raise RuntimeError("A modified bundle was allowed despite its integrity failure")
        finally:
            metadata_path.write_bytes(metadata_source)
        blocked = subprocess.run(command, stdin=subprocess.DEVNULL, capture_output=True, text=True,
                                 timeout=PROCESS_TIMEOUT_SECONDS)
        if blocked.returncode == 0 or report_path.exists() or not has_quarantine(app):
            raise RuntimeError("A quarantined copy launched without interactive consent")
        allowed = interactive_launch(command, "y")
        print(allowed.stdout)
        if allowed.returncode != 0 or not report_path.is_file():
            raise RuntimeError("Approved native launch did not produce its report: " + allowed.stderr)
        distribution_report(report_path, directory, version)
        if has_quarantine(app):
            raise RuntimeError("The approved app still has quarantined files")
        report_path.unlink()
        repeated = subprocess.run(command, stdin=subprocess.DEVNULL, capture_output=True, text=True,
                                  timeout=PROCESS_TIMEOUT_SECONDS)
        if repeated.returncode != 0 or not report_path.exists():
            raise RuntimeError("An approved copy could not launch again without a terminal: " + repeated.stderr)
        distribution_report(report_path, directory, version)
        report_path.unlink()
        opened = subprocess.run(["open", "-W", "-n", str(app), "--args", "--verify-distribution", str(report_path)],
                                capture_output=True, text=True, timeout=PROCESS_TIMEOUT_SECONDS)
        if opened.returncode != 0 or not report_path.exists():
            raise RuntimeError("The approved app bundle did not launch through Launch Services: " + opened.stderr)
        return distribution_report(report_path, directory, version)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path)
    parser.add_argument("--version", required=True)
    args = parser.parse_args()
    print(json.dumps(verify(args.directory, args.version), indent=2))
