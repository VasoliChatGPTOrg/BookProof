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
  'shell getprop sys.boot_completed')
    if [[ $BOOKPROOF_SMOKE_TEST != 'emulator-exited' ]]; then
      printf '1\r\n'
    fi ;;
  'shell getprop ro.build.fingerprint') printf 'android/aosp_x86_64\n' ;;
  'shell cmd package list packages --user 0 com.google.android.gms')
    if [[ $BOOKPROOF_SMOKE_TEST == 'google-play' ]]; then
      printf 'package:com.google.android.gms\r\n'
    elif [[ $BOOKPROOF_SMOKE_TEST == 'unavailable-package-list' ]]; then
      printf 'adb: device offline\n' >&2
      exit 1
    else
      printf 'package:com.google.android.gms.test\r\n'
    fi ;;
  install*)
    if [[ $BOOKPROOF_SMOKE_TEST == 'install-failed' ]]; then
      printf 'adb: install failed\n' >&2
      exit 1
    fi
    printf 'Success\n' ;;
  'shell cmd package resolve-activity'*) printf 'org.bookproof.app/.MainActivity\n' ;;
  'shell am start -W -n org.bookproof.app/.MainActivity --ez org.bookproof.app.demo true')
    printf 'Status: ok\n' ;;
  'shell am start'*) printf 'Error: demo launch was not requested\n' ;;
  'shell pidof -s org.bookproof.app')
    if [[ $BOOKPROOF_SMOKE_TEST == 'exited' ]]; then
      exit 1
    fi
    printf '42\n' ;;
  'shell dumpsys activity activities')
    printf 'mResumedActivity: ActivityRecord{a1 u0 org.bookproof.app/.MainActivity}\n' ;;
  'logcat -d --pid=42')
    if [[ $BOOKPROOF_SMOKE_TEST != 'demo-not-ready' ]]; then
      printf 'I mono-stdout: BookProof demo loaded.\n'
    fi ;;
  'exec-out screencap -p')
    if [[ $BOOKPROOF_SMOKE_TEST == 'bad-screenshot' ]]; then
      printf 'no framebuffer';
    else
      printf '\\211PNG\\r\\n\\032\\nscreenshot fixture';
    fi ;;
  'logcat -d -t 600') printf 'application logs\n' ;;
esac
"""

AVDMANAGER = """#!/usr/bin/env bash
printf '%s\n' "$*"
if [[ $* == *'--device pixel'* && $* == *"--path $ANDROID_AVD_HOME/bookproof-smoke.avd"* &&
      $BOOKPROOF_SMOKE_TEST != 'missing-avd' ]]; then
  touch "$ANDROID_AVD_HOME/bookproof-smoke.ini"
fi
"""

EMULATOR = """#!/usr/bin/env bash
if [[ $1 == '-list-avds' ]]; then
  if [[ -f $ANDROID_AVD_HOME/bookproof-smoke.ini ]]; then
    printf 'bookproof-smoke\n'
  fi
else
  printf 'emulator started\n'
fi
"""


class AndroidEmulatorSmokeTests(unittest.TestCase):
    def run_smoke(self, scenario):
        with TemporaryDirectory() as directory:
            root = Path(directory)
            output = root / 'evidence'
            commands = {
                'adb': ADB,
                'avdmanager': AVDMANAGER,
                'emulator': EMULATOR,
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
            return result, {path.name: path.read_bytes() if path.suffix == '.png' else path.read_text(encoding='utf-8')
                            for path in output.iterdir()}

    # Issue #575 requires the installable APK to start on Android without Google Play services and publish a
    # screenshot and logs. The launch must explicitly request the demo on the Android 12 AOSP image.
    def test_launches_the_built_apk_on_aosp_and_retains_evidence(self):
        result, artifacts = self.run_smoke('running')
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertIn('system-images;android-31;default;x86_64', artifacts['sdk.log'])
        self.assertIn('system-images;android-31;default;x86_64', artifacts['avd.log'])
        self.assertIn('--device pixel', artifacts['avd.log'])
        self.assertEqual(artifacts['avd-list.log'].strip(), 'bookproof-smoke')
        self.assertIn('package:com.google.android.gms.test', artifacts['play-services.txt'])
        self.assertIn('Status: ok', artifacts['launch.log'])
        self.assertIn('BookProof demo loaded.', artifacts['demo.log'])
        self.assertIn('org.bookproof.app/.MainActivity', artifacts['activities.txt'])
        self.assertIn('application logs', artifacts['logcat.txt'])
        self.assertTrue(artifacts['workspace.png'].startswith(b'\x89PNG\r\n\x1a\n'))

    # Issue #575 requires an installed APK, a loaded demo and a screenshot. Keep diagnostics when a step fails.
    def test_preserves_diagnostics_when_install_demo_or_capture_fails(self):
        for scenario, message, diagnostic, detail in (
                ('install-failed', 'failed to install', 'install.log', 'adb: install failed'),
                ('demo-not-ready', 'demo did not finish opening', 'launch.log', 'Status: ok'),
                ('bad-screenshot', 'did not produce a PNG', 'workspace.png.partial', 'no framebuffer')):
            with self.subTest(scenario=scenario):
                result, artifacts = self.run_smoke(scenario)
                self.assertNotEqual(result.returncode, 0)
                self.assertIn(message, result.stderr)
                self.assertIn(detail, artifacts[diagnostic])
                self.assertIn('logcat.txt', artifacts)
                self.assertNotIn('workspace.png', artifacts)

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

    # Issue #575: a failed device query is not evidence that the AOSP image has no Play services.
    def test_stops_before_install_when_play_services_cannot_be_checked(self):
        result, artifacts = self.run_smoke('unavailable-package-list')
        self.assertNotEqual(result.returncode, 0)
        self.assertIn('Could not verify whether Google Play services are installed', result.stderr)
        self.assertIn('adb: device offline', artifacts['play-services.txt'])
        self.assertIn('logcat.txt', artifacts)
        self.assertNotIn('install.log', artifacts)

    # Issue #575, mobile run 103: avdmanager stopped at a hardware prompt and the emulator never found an AVD.
    # An unregistered AVD must fail before launch, and an emulator that exits must fail before an ADB boot timeout.
    def test_reports_missing_avd_and_exited_emulator_before_install(self):
        for scenario, message in [('missing-avd', 'cannot find'), ('emulator-exited', 'did not boot')]:
            with self.subTest(scenario=scenario):
                result, artifacts = self.run_smoke(scenario)
                self.assertNotEqual(result.returncode, 0)
                self.assertIn(message, result.stderr)
                self.assertIn('avd-list.log', artifacts)
                self.assertNotIn('install.log', artifacts)

    # Issue #575 runs the smoke test on the published APK. Publishing writes an unsigned package and its signed
    # copy, and mobile 101 and 102 failed with a usage error because a plain *.apk glob passed both to the script.
    def test_the_workflow_passes_only_the_signed_package(self):
        workflow = (SCRIPT.parents[1] / '.github' / 'workflows' / 'build.yml').read_text(encoding='utf-8')
        self.assertIn('scripts/smoke_android.sh artifacts/android/*-Signed.apk ', workflow)
        self.assertNotIn('scripts/smoke_android.sh artifacts/android/*.apk ', workflow)


if __name__ == '__main__':
    unittest.main()
