import hashlib
import importlib.util
import os
from pathlib import Path
import plistlib
import stat
import subprocess
import tarfile
import tempfile
import unittest
import zipfile

spec = importlib.util.spec_from_file_location("packaging_script", Path(__file__).resolve().parents[2] / "scripts/package.py")
packaging = importlib.util.module_from_spec(spec)
spec.loader.exec_module(packaging)


class PackageTests(unittest.TestCase):
    def test_archives_are_launchable_and_complete_for_every_runtime(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            for runtime in packaging.RUNTIMES:
                with self.subTest(runtime=runtime):
                    publish = root / runtime
                    publish.mkdir()
                    (publish / "samples").mkdir()
                    if runtime.startswith("win-"):
                        payload = b"MZ" + b"standalone executable fixture"
                        (publish / "BookProof.exe").write_bytes(payload)
                        target = packaging.package(runtime, publish, root / "downloads", "1.2.3.45")
                        self.assertEqual(target.name, f"BookProof-1.2.3.45-{runtime}.exe")
                        self.assertEqual(target.read_bytes(), payload)
                        self.assertFalse(target.with_name(target.name + '.sha256').exists())
                        continue
                    for file in ("BookProof", "BookProof.exe", "BookProof.dll", "BookProof.runtimeconfig.json", "libhostfxr.so", "hostfxr.dll", "libhostfxr.dylib", "pdfium.dll", "libpdfium.so", "libpdfium.dylib", "libSkiaSharp.dll", "libSkiaSharp.so", "libSkiaSharp.dylib", "samples/revision.epub"):
                        (publish / file).write_bytes(b"test fixture")
                    archive = packaging.package(runtime, publish, root / "downloads")
                    digest, name = archive.with_name(archive.name + ".sha256").read_text().split()
                    self.assertEqual(name, archive.name)
                    self.assertEqual(digest, hashlib.sha256(archive.read_bytes()).hexdigest())
                    if runtime.startswith("linux-"):
                        with tarfile.open(archive) as tar:
                            start = next(x for x in tar.getmembers() if x.name.endswith("/START-HERE.txt"))
                            self.assertIn(b"new workspace UI by default", tar.extractfile(start).read())
                            launcher = next(x for x in tar.getmembers() if x.name.endswith("/BookProof.sh"))
                            self.assertTrue(launcher.mode & stat.S_IXUSR)
                            self.assertIn(b'exec "./BookProof" "$@"', tar.extractfile(launcher).read())
                    else:
                        with zipfile.ZipFile(archive) as z:
                            start = next(p for p in z.namelist() if p.endswith("/START-HERE.txt"))
                            self.assertIn(b"new workspace UI by default", z.read(start))
                            if runtime.startswith("osx-"):
                                binary = next(x for x in z.infolist() if x.filename.endswith("/Contents/MacOS/BookProof"))
                                self.assertTrue((binary.external_attr >> 16) & stat.S_IXUSR)
                                plist = plistlib.loads(z.read(next(p for p in z.namelist() if p.endswith("/Contents/Info.plist"))))
                                self.assertEqual(plist["CFBundleExecutable"], "BookProof")
                                launcher = next(x for x in z.infolist() if x.filename.endswith("/BookProof.sh"))
                                self.assertTrue((launcher.external_attr >> 16) & stat.S_IXUSR)
                                self.assertNotIn(b"@Mac", z.read(launcher))
                                manifest = next(p for p in z.namelist() if p.endswith("/" + packaging.MACOS_INTEGRITY_MANIFEST))
                                self.assertIn(hashlib.sha256(z.read(manifest)).hexdigest().encode(), z.read(launcher))
                                prefix = manifest.rsplit("/", 1)[0] + "/"
                                recorded = {name: digest for digest, name in
                                            (line.split("  ", 1) for line in z.read(manifest).decode().splitlines())}
                                payload = {name[len(prefix):]: z.read(name) for name in z.namelist()
                                           if name.startswith(prefix + "BookProof.app/")}
                                self.assertEqual(set(recorded), set(payload))
                                for name, contents in payload.items():
                                    self.assertEqual(recorded[name], hashlib.sha256(contents).hexdigest(), name)
                                self.assertIn(packaging.macos_messages()["sr"]["MacLaunchReadme"].encode(), z.read(start))
                            else:
                                self.assertTrue(any(p.endswith("/BookProof.cmd") for p in z.namelist()))

    def test_windows_publish_cannot_silently_lose_external_native_dependencies(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            (root / 'BookProof.exe').write_bytes(b'MZapphost')
            (root / 'pdfium.dll').write_bytes(b'native dependency')
            with self.assertRaisesRegex(ValueError, 'external runtime files'):
                packaging.package('win-x64', root, root / 'downloads', '1.2.3.4')

    def test_invalid_filename_version_is_rejected(self):
        with tempfile.TemporaryDirectory() as temp:
            with self.assertRaisesRegex(ValueError, 'version'):
                packaging.package('win-x64', Path(temp), Path(temp) / 'downloads', '../unsafe')

    def test_incomplete_publish_is_rejected(self):
        with tempfile.TemporaryDirectory() as temp:
            with self.assertRaisesRegex(ValueError, "Incomplete self-contained publish"):
                packaging.package("linux-x64", Path(temp), Path(temp) / "downloads")


@unittest.skipUnless(os.name == "posix", "The macOS launcher requires a POSIX shell")
class MacLauncherTests(unittest.TestCase):
    PROCESS_TIMEOUT_SECONDS = 10

    def setUp(self):
        temporary = tempfile.TemporaryDirectory(prefix="bookproof-mac-launch-")
        self.addCleanup(temporary.cleanup)
        self.root = Path(temporary.name) / "package with spaces"
        self.root.mkdir()
        self.app = self.root / "BookProof.app"
        self.binary = self.app / "Contents/MacOS/BookProof"
        self.binary.parent.mkdir(parents=True)
        self.log = self.root / "launch.log"
        self.log.write_text("", encoding="utf-8")
        self.messages = packaging.macos_messages()
        self.launcher = self.root / "BookProof.sh"
        self.write_executable(self.binary, 'printf "app:%s\\n" "$*" >> "$BOOKPROOF_TEST_LOG"\nprintf "%s\\n" "$@"\n')
        self.metadata = self.app / "Contents/Info.plist"
        self.metadata.write_bytes(plistlib.dumps({"CFBundleExecutable": "BookProof"}))
        for name in ("BookProof.dll", "libhostfxr.dylib", "files/Čitanje with spaces.txt", "files/back\\slash.txt", "files/line\nbreak.txt"):
            file = self.binary.parent / name
            file.parent.mkdir(parents=True, exist_ok=True)
            file.write_bytes(b"packaged payload")
        self.manifest = packaging.write_macos_manifest(self.root)
        self.launcher.write_text(packaging.macos_launcher(self.messages, self.manifest), encoding="utf-8")
        self.tools = self.root / "tools"
        self.tools.mkdir()
        self.write_executable(self.tools / "uname", 'printf "Darwin\\n"\n')
        self.write_executable(self.tools / "codesign",
                              'printf "codesign:%s\\n" "$*" >> "$BOOKPROOF_TEST_LOG"\n'
                              'printf "code has no resources but signature indicates they must be present\\n" >&2\n'
                              'exit 1\n')
        self.write_executable(self.tools / "xattr",
                              'printf "xattr:%s\\n" "$*" >> "$BOOKPROOF_TEST_LOG"\n'
                              'case "$1" in\n'
                              '  -pr) test "$BOOKPROOF_TEST_QUARANTINED" = 1 && printf "0083;downloaded-copy\\n" ;;\n'
                              '  -dr) test "$BOOKPROOF_TEST_PREPARE_FAIL" = 0 ;;\n'
                              '  *) exit 2 ;;\n'
                              'esac\n')

    @staticmethod
    def write_executable(path, body):
        path.write_text("#!/bin/sh\n" + body, encoding="utf-8")
        path.chmod(0o755)

    def run_launcher(self, answer=None, **settings):
        environment = dict(os.environ, PATH=str(self.tools) + os.pathsep + os.defpath,
                           LC_ALL="en_US.UTF-8", BOOKPROOF_TEST_LOG=str(self.log), BOOKPROOF_TEST_QUARANTINED="0",
                           BOOKPROOF_TEST_PREPARE_FAIL="0")
        environment.update(settings)
        arguments = ["/bin/sh", str(self.launcher), "--demo", "source with spaces.xhtml"]
        if answer is None:
            return subprocess.run(arguments, env=environment, stdin=subprocess.DEVNULL,
                                  capture_output=True, text=True, encoding="utf-8", timeout=self.PROCESS_TIMEOUT_SECONDS)
        import pty
        master, slave = pty.openpty()
        try:
            with subprocess.Popen(arguments, env=environment, stdin=slave, stdout=subprocess.PIPE,
                                  stderr=subprocess.PIPE, text=True, encoding="utf-8") as process:
                os.write(master, (answer + "\n").encode())
                try:
                    stdout, stderr = process.communicate(timeout=self.PROCESS_TIMEOUT_SECONDS)
                except subprocess.TimeoutExpired:
                    process.kill()
                    process.communicate()
                    raise
                return subprocess.CompletedProcess(arguments, process.returncode, stdout, stderr)
        finally:
            os.close(master)
            os.close(slave)

    def assert_not_allowed_or_started(self, result, message):
        self.assertNotEqual(result.returncode, 0)
        self.assertIn(message, result.stderr)
        actions = self.log.read_text(encoding="utf-8")
        self.assertNotIn("xattr:-dr", actions)
        self.assertNotIn("app:", actions)

    def test_valid_unquarantined_copy_runs_without_a_prompt(self):
        result = self.run_launcher()
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertEqual(result.stdout.splitlines(), ["--demo", "source with spaces.xhtml"])
        self.assertEqual(result.stderr, "")
        self.assertNotIn("xattr:-dr", self.log.read_text())

    def test_quarantined_copy_requires_an_interactive_terminal(self):
        result = self.run_launcher(BOOKPROOF_TEST_QUARANTINED="1")
        self.assert_not_allowed_or_started(result, self.messages["en"]["MacLaunchNeedsTerminal"])

    def test_declining_keeps_quarantine_and_cancels_launch(self):
        result = self.run_launcher("n", BOOKPROOF_TEST_QUARANTINED="1")
        self.assert_not_allowed_or_started(result, self.messages["en"]["MacLaunchCanceled"])

    def test_approval_is_localized_and_only_allows_this_app(self):
        for language, answer in (("en", "y"), ("sr", "d")):
            with self.subTest(language=language):
                self.log.write_text("")
                result = self.run_launcher(answer, BOOKPROOF_TEST_QUARANTINED="1", LC_ALL=language + "_RS.UTF-8")
                self.assertEqual(result.returncode, 0, result.stderr)
                self.assertIn(self.messages[language]["MacLaunchPermissionPrompt"], result.stderr)
                actions = self.log.read_text().splitlines()
                self.assertEqual([line for line in actions if line.startswith("xattr:-dr")],
                                 [f"xattr:-dr com.apple.quarantine {self.app}"])
                self.assertEqual(result.stdout.splitlines(), ["--demo", "source with spaces.xhtml"])

    def test_changed_bundle_files_are_never_allowed(self):
        for file in (self.binary, self.metadata, self.binary.parent / "BookProof.dll", self.binary.parent / "libhostfxr.dylib"):
            with self.subTest(file=file.name):
                original = file.read_bytes()
                try:
                    file.write_bytes(original + b"changed bytes")
                    result = self.run_launcher("y", BOOKPROOF_TEST_QUARANTINED="1")
                    self.assert_not_allowed_or_started(result, self.messages["en"]["MacLaunchIntegrityFailed"])
                    self.assertIn(file.name, result.stdout + result.stderr)
                finally:
                    file.write_bytes(original)

    def test_a_missing_manifest_is_never_allowed(self):
        self.manifest.unlink()
        result = self.run_launcher("y", BOOKPROOF_TEST_QUARANTINED="1")
        self.assert_not_allowed_or_started(result, self.messages["en"]["MacLaunchIntegrityFailed"])

    def test_a_missing_bundle_file_is_never_allowed(self):
        (self.binary.parent / "BookProof.dll").unlink()
        result = self.run_launcher("y", BOOKPROOF_TEST_QUARANTINED="1")
        self.assert_not_allowed_or_started(result, self.messages["en"]["MacLaunchIntegrityFailed"])

    def test_a_truncated_manifest_is_never_allowed(self):
        self.manifest.write_bytes(self.manifest.read_bytes().splitlines(keepends=True)[0])
        result = self.run_launcher("y", BOOKPROOF_TEST_QUARANTINED="1")
        self.assert_not_allowed_or_started(result, self.messages["en"]["MacLaunchIntegrityFailed"])

    def test_an_empty_or_malformed_manifest_is_never_allowed(self):
        original = self.manifest.read_bytes()
        for contents in (b"", original + b"not a checksum line\n"):
            with self.subTest(contents=contents[-30:]):
                self.manifest.write_bytes(contents)
                result = self.run_launcher("y", BOOKPROOF_TEST_QUARANTINED="1")
                self.assert_not_allowed_or_started(result, self.messages["en"]["MacLaunchIntegrityFailed"])

    def test_failed_preparation_does_not_launch_the_app(self):
        result = self.run_launcher("y", BOOKPROOF_TEST_QUARANTINED="1", BOOKPROOF_TEST_PREPARE_FAIL="1")
        self.assertNotEqual(result.returncode, 0)
        self.assertIn(self.messages["en"]["MacLaunchPreparationFailed"], result.stderr)
        self.assertNotIn("app:", self.log.read_text())


if __name__ == "__main__":
    unittest.main()
