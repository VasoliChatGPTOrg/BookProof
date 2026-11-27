"""Exercise the released macOS launcher's quarantine flow on a native macOS runner."""
import argparse
import json
from pathlib import Path
import platform
import subprocess
import tempfile
import time

PROCESS_TIMEOUT_SECONDS = 45


def has_quarantine(app):
    result = subprocess.run(["xattr", "-pr", "com.apple.quarantine", str(app)], capture_output=True,
                            text=True, timeout=PROCESS_TIMEOUT_SECONDS)
    return bool(result.stdout.strip())


def verify(directory, version):
    if platform.system() != "Darwin":
        raise RuntimeError("Native macOS is required for distribution verification")
    directory = directory.resolve()
    app = directory / "BookProof.app"
    executable = app / "Contents/MacOS/BookProof"
    launcher = directory / "BookProof.sh"
    subprocess.run(["codesign", "--verify", "--strict", str(executable)], check=True, timeout=PROCESS_TIMEOUT_SECONDS)
    quarantine = f"0083;{int(time.time()):x};BookProof verification;"
    subprocess.run(["xattr", "-wr", "com.apple.quarantine", quarantine, str(app)], check=True, timeout=PROCESS_TIMEOUT_SECONDS)
    with tempfile.TemporaryDirectory(prefix="bookproof-native-report-") as temporary:
        report_path = Path(temporary) / "verification.json"
        command = ["/bin/sh", str(launcher), "--verify-distribution", str(report_path)]
        blocked = subprocess.run(command, stdin=subprocess.DEVNULL, capture_output=True, text=True,
                                 timeout=PROCESS_TIMEOUT_SECONDS)
        if blocked.returncode == 0 or report_path.exists() or not has_quarantine(app):
            raise RuntimeError("A quarantined copy launched without interactive consent")
        allowed = subprocess.run(["/usr/bin/script", "-q", "/dev/null", *command], input="y\n",
                                 capture_output=True, text=True, timeout=PROCESS_TIMEOUT_SECONDS)
        print(allowed.stdout)
        if not report_path.is_file():
            raise RuntimeError("Approved native launch did not produce its report: " + allowed.stderr)
        report = json.loads(report_path.read_text())
        if report["Version"] != version or report["FileVersion"] != version:
            raise RuntimeError("Native distribution version metadata differs from the release")
        if Path(report["ApplicationDirectory"]).resolve() != directory:
            raise RuntimeError("Native crash reports would not be beside BookProof.app")
        if has_quarantine(app):
            raise RuntimeError("The approved app still has quarantined files")
        report_path.unlink()
        repeated = subprocess.run(command, stdin=subprocess.DEVNULL, capture_output=True, text=True,
                                  timeout=PROCESS_TIMEOUT_SECONDS)
        if repeated.returncode != 0 or not report_path.exists():
            raise RuntimeError("An approved copy could not launch again without a terminal: " + repeated.stderr)
        return report


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path)
    parser.add_argument("--version", required=True)
    args = parser.parse_args()
    print(json.dumps(verify(args.directory, args.version), indent=2))
