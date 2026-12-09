"""Check the Android emulator smoke test with simulated SDK command responses."""

import os
from pathlib import Path
import subprocess
from tempfile import TemporaryDirectory
import unittest


SCRIPT = Path(__file__).resolve().parents[2] / 'scripts' / 'smoke_android.sh'

ADB = """#!/usr/bin/env bash
case "$*" in
  'devices') printf 'List of devices attached\n' ;;
  'shell getprop sys.boot_completed') printf '1\r\n' ;;
  'shell getprop ro.build.fingerprint') printf 'android/aosp_x86_64\n' ;;
  'shell pm path com.google.android.gms')
    if [[ $BOOKPROOF_SMOKE_TEST == 'google-play' ]]; then
      printf 'package:/system/GoogleServices.apk\n'
    fi ;;
  install*) printf 'Success\n' ;;
  'shell cmd package resolve-activity'*) printf 'org.bookproof.app/.MainActivity\n' ;;
  'shell am start'*) printf 'Status: ok\n' ;;
  'shell pidof -s org.bookproof.app')
    if [[ $BOOKPROOF_SMOKE_TEST == 'exited' ]]; then
      exit 1
    fi
    printf '42\n' ;;
  'shell dumpsys activity activities')
    printf 'mResumedActivity: ActivityRecord{a1 u0 org.bookproof.app/.MainActivity}\n' ;;
  'exec-out screencap -p') printf 'screenshot fixture' ;;
  'logcat -d -t 600') printf 'application logs\n' ;;
esac
"""


class AndroidEmulatorSmokeTests(unittest.TestCase):
    def run_smoke(self, scenario):
        with TemporaryDirectory() as directory:
            root = Path(directory)
            output = root / 'evidence'
            commands = {
                'adb': ADB,
                'avdmanager': '#!/usr/bin/env bash\nprintf "%s\\n" "$*"\n',
                'emulator': '#!/usr/bin/env bash\nexit 0\n',
                'sdkmanager': '#!/usr/bin/env bash\nprintf "%s\\n" "$*"\n',
                'sleep': '#!/usr/bin/env bash\nexit 0\n',
            }
            for name, content in commands.items():
                command = root / name
                command.write_text(content, encoding='utf-8')
                command.chmod(0o755)
            apk = root / 'BookProof.apk'
            apk.touch()
            env = {**os.environ, 'ANDROID_HOME': '', 'PATH': str(root) + os.pathsep + os.environ['PATH'], 'BOOKPROOF_SMOKE_TEST': scenario}
            result = subprocess.run(['bash', str(SCRIPT), str(apk), str(output)], capture_output=True, text=True, env=env, timeout=15)
            return result, {path.name: path.read_text(encoding='utf-8') for path in output.iterdir()}

    # Issue #575 requires the installable APK to start on Android without Google Play services and publish a
    # screenshot and logs. The device image is Android 12 AOSP and a foreground app is a required check.
    def test_launches_the_built_apk_on_aosp_and_retains_evidence(self):
        result, artifacts = self.run_smoke('running')
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertIn('system-images;android-31;default;x86_64', artifacts['sdk.log'])
        self.assertIn('system-images;android-31;default;x86_64', artifacts['avd.log'])
        self.assertIn('Status: ok', artifacts['launch.log'])
        self.assertIn('org.bookproof.app/.MainActivity', artifacts['activities.txt'])
        self.assertIn('application logs', artifacts['logcat.txt'])
        self.assertIn('workspace.png', artifacts)

    # Issue #575 requires startup on a Play-services-free device. An image with GMS or an app that exits
    # must fail while preserving log evidence for diagnosis.
    def test_rejects_google_play_services_and_early_exit(self):
        for scenario, message in [('google-play', 'Google Play services'), ('exited', 'exited')]:
            with self.subTest(scenario=scenario):
                result, artifacts = self.run_smoke(scenario)
                self.assertNotEqual(result.returncode, 0)
                self.assertIn(message, result.stderr)
                self.assertIn('logcat.txt', artifacts)
                self.assertNotIn('workspace.png', artifacts)

    # Issue #575 runs the smoke test on the published APK. Publishing writes an unsigned package and its signed
    # copy, and mobile 101 and 102 failed with a usage error because a plain *.apk glob passed both to the script.
    def test_the_workflow_passes_only_the_signed_package(self):
        workflow = (SCRIPT.parents[1] / '.github' / 'workflows' / 'mobile.yml').read_text(encoding='utf-8')
        self.assertIn('scripts/smoke_android.sh artifacts/android/*-Signed.apk ', workflow)
        self.assertNotIn('scripts/smoke_android.sh artifacts/android/*.apk ', workflow)


if __name__ == '__main__':
    unittest.main()
