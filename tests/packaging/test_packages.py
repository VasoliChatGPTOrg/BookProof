import hashlib
import importlib.util
from pathlib import Path
import plistlib
import stat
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


if __name__ == "__main__":
    unittest.main()
