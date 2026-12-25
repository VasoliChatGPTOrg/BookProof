'use strict';

const {test} = require('node:test');
const assert = require('node:assert/strict');
const {spawnSync} = require('node:child_process');
const {existsSync, mkdtempSync, readFileSync, rmSync, writeFileSync} = require('node:fs');
const {tmpdir} = require('node:os');
const {join} = require('node:path');

// #575. Run the packaging smoke script against the SDK command protocol without a device.
const commands = {
  adb: String.raw`#!/usr/bin/env bash
case "$*" in
  'devices') printf 'List of devices attached\n' ;;
  'shell getprop sys.boot_completed')
    if [[ $BOOKPROOF_SMOKE_TEST != 'emulator-exited' ]]; then
      printf '1\r\n'
    fi ;;
  'shell getprop ro.build.version.sdk') printf '%s\r\n' "$BOOKPROOF_SMOKE_API" ;;
  'shell getconf PAGE_SIZE') printf '%s\r\n' "$BOOKPROOF_SMOKE_PAGE" ;;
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
    touch "$TMPDIR/installed"
    printf 'Success\n' ;;
  'shell am wait-for-broadcast-idle')
    [[ -f $TMPDIR/installed ]] || exit 1
    if [[ $BOOKPROOF_SMOKE_TEST == 'busy' ]]; then
      printf 'boot broadcast pending\n'
      exit 1
    fi
    touch "$TMPDIR/sim-dialog" ;;
  'shell input keyevent KEYCODE_HOME')
    [[ -f $TMPDIR/sim-dialog ]] || exit 1
    touch "$TMPDIR/home" ;;
  'shell cmd package resolve-activity'*) printf 'org.bookproof.app/.MainActivity\n' ;;
  'shell am start -W -n org.bookproof.app/.MainActivity --ez org.bookproof.app.smoke true')
    if [[ $BOOKPROOF_SMOKE_TEST == cold-* ]]; then
      [[ ! -e $TMPDIR/launched ]] || exit 1
      touch "$TMPDIR/launched"
      printf 'Status: timeout\r\nLaunchState: UNKNOWN (-1)\r\nActivity: org.bookproof.app/.MainActivity\r\nWaitTime: 10056\r\nComplete\r\n'
      exit 0
    fi
    if [[ ! -f $TMPDIR/home || $BOOKPROOF_SMOKE_TEST == 'launch-timeout' ]]; then
      printf 'Status: timeout\n'
      exit 0
    fi
    printf 'Status: ok\n' ;;
  'shell am start'*) printf 'Error: demo launch was not requested\n' ;;
  'shell pidof -s org.bookproof.app')
    if [[ $BOOKPROOF_SMOKE_TEST == 'exited' ]]; then
      exit 1
    fi
    printf '42\n' ;;
  'shell dumpsys activity activities')
    if [[ $BOOKPROOF_SMOKE_TEST == cold-background ]]; then
      printf 'mResumedActivity: ActivityRecord{a1 u0 org.bookproof.app/.OtherActivity}\n'
      exit 0
    fi
    printf 'mResumedActivity: ActivityRecord{a1 u0 org.bookproof.app/.MainActivity}\n' ;;
  'shell dumpsys window windows')
    printf '  Window #0 Window{aa u0 org.bookproof.app/.MainActivity}:\n'
    if [[ $BOOKPROOF_SMOKE_TEST == cold-undrawn ]]; then
      printf '    mDrawState=DRAW_PENDING\n  Window #1 Window{bb u0 other/.Activity}:\n'
    fi
    printf '    mDrawState=HAS_DRAWN\n' ;;
  'logcat -d --pid=42')
    if [[ $BOOKPROOF_SMOKE_TEST != 'demo-not-ready' ]]; then
      printf 'I mono-stdout: BookProof demo loaded.\n'
    fi
    [[ $BOOKPROOF_SMOKE_TEST == 'workflow-silent' ]] && exit 0
    printf 'I mono-stdout: BookProof smoke passed: demo: 3 documents\r\n'
    if [[ $BOOKPROOF_SMOKE_TEST == 'workflow-failed' ]]; then
      printf 'I mono-stdout: BookProof smoke failed: edit: no paragraph\n'
      exit 0
    fi
    for step in edit reason export reopen scan; do
      [[ $BOOKPROOF_SMOKE_TEST == 'workflow-incomplete' && $step == scan ]] || printf 'I mono-stdout: BookProof smoke passed: %s: done\n' "$step"
    done
    printf 'I mono-stdout: BookProof smoke completed.\n' ;;
  'exec-out screencap -p')
    if [[ $BOOKPROOF_SMOKE_TEST == 'bad-screenshot' ]]; then
      printf 'no framebuffer';
    else
      printf '\211PNG\r\n\032\nscreenshot fixture';
    fi ;;
  'logcat -d -t 600') printf 'application logs\n' ;;
esac
`,
  avdmanager: String.raw`#!/usr/bin/env bash
printf '%s\n' "$*"
if [[ $* == *'--device pixel'* && $* == *"--path $ANDROID_AVD_HOME/bookproof-smoke.avd"* &&
      $BOOKPROOF_SMOKE_TEST != 'missing-avd' ]]; then
  touch "$ANDROID_AVD_HOME/bookproof-smoke.ini"
fi
`,
  emulator: String.raw`#!/usr/bin/env bash
if [[ $1 == '-list-avds' ]]; then
  if [[ -f $ANDROID_AVD_HOME/bookproof-smoke.ini ]]; then
    printf 'bookproof-smoke\n'
  fi
else
  printf 'emulator started\n'
fi
`,
  sdkmanager: String.raw`#!/usr/bin/env bash
echo "$*"
if [[ $1 == --list ]]; then
  echo '  system-images;android-36;google_apis;x86_64 | 7 | Google APIs'
elif [[ $BOOKPROOF_SMOKE_TEST == 'missing-image' ]]; then
  exit 1
fi
`,
  // The package itself is checked in mobile-package.test.cjs.
  node: '#!/usr/bin/env bash\nprintf "%s\\n" "$*" >"$TMPDIR/package-check"\n[[ $BOOKPROOF_SMOKE_TEST != refused-package ]]\n',
  sleep: '#!/usr/bin/env bash\nexit 0\n'
};

function smoke(t, scenario, image, api = '31', page = '4096') {
  const root = mkdtempSync(join(tmpdir(), 'android-smoke-'));
  t.after(() => rmSync(root, {recursive: true, force: true}));
  for (const [tool, body] of Object.entries(commands)) {
    writeFileSync(join(root, tool), body, {mode: 0o755});
  }
  const apk = join(root, 'BookProof.apk');
  writeFileSync(apk, '');
  const output = join(root, 'evidence');
  const result = spawnSync('bash', [join(__dirname, '../../../scripts/smoke_android.sh'), apk, output, ...image ? [image] : []], {
    env: {...process.env, TMPDIR: root, ANDROID_HOME: '', PATH: root + ':' + process.env.PATH, BOOKPROOF_SMOKE_TEST: scenario,
      BOOKPROOF_SMOKE_API: api, BOOKPROOF_SMOKE_PAGE: page},
    timeout: 15000, encoding: 'utf8'
  });
  assert.ifError(result.error);
  assert.equal(result.signal, null);
  return {
    status: result.status, error: result.stderr, output: result.stdout,
    has: name => existsSync(join(output, name)),
    read: name => readFileSync(join(output, name), 'latin1')
  };
}

// #675, #575. In 2464 the device stopped waiting before the host deadline.
test('Android verifies the original cold launch after the device wait expires', t => {
  const {status, error, read, has} = smoke(t, 'cold-start');
  assert.equal(status, 0, error);
  assert.match(read('launch.log'), /Status: timeout/);
  assert.match(read('windows.txt'), /mDrawState=HAS_DRAWN/);
  assert.ok(has('workspace.png'));
});

test('Android 12 AOSP starts the demo without Play services and captures evidence', t => {
  const {status, error, read} = smoke(t, 'running');
  assert.equal(status, 0, error);
  for (const file of ['sdk.log', 'avd.log']) assert.match(read(file), /system-images;android-31;default;x86_64/);
  assert.match(read('avd.log'), /--device pixel/);
  assert.equal(read('avd-list.log').trim(), 'bookproof-smoke');
  assert.ok(read('play-services.txt').includes('package:com.google.android.gms.test'));
  assert.match(read('launch.log'), /Status: ok/);
  assert.ok(read('demo.log').includes('BookProof demo loaded.'));
  // #575, acceptance 1: the packaged application edits, exports and reopens the demo and opens a scan.
  assert.equal(read('workflow.txt').match(/^BookProof smoke passed: (demo|edit|reason|export|reopen|scan): /gm).length, 6);
  assert.ok(read('activities.txt').includes('org.bookproof.app/.MainActivity'));
  assert.match(read('logcat.txt'), /application logs/);
  assert.ok(read('workspace.png').startsWith('\x89PNG\r\n\x1a\n'));
});

// #575. Preserve diagnostics and reject incomplete evidence at each startup stage.
for (const [scenario, message, file, detail] of [
  ['install-failed', 'failed to install', 'install.log', 'adb: install failed'],
  // #575, run 2390. The SIM dialog took focus before the demo could start.
  ['busy', 'broadcasts did not settle', 'broadcasts.log', 'boot broadcast pending'],
  ['launch-timeout', 'activity failed to start', 'launch.log', 'Status: timeout'],
  ['cold-undrawn', 'did not draw its window', 'windows.txt', 'DRAW_PENDING'],
  ['cold-background', 'did not remain in the foreground', 'activities.txt', 'OtherActivity'],
  ['demo-not-ready', 'demo did not finish opening', 'launch.log', 'Status: ok'],
  // #575, acceptance 1. A failed step names its reason, and a silent or partial report is no success.
  ['workflow-failed', 'failed: edit: no paragraph', 'workflow.txt', 'passed: demo'],
  ['workflow-incomplete', 'did not report the step scan', 'workflow.log', 'completed'],
  ['workflow-silent', 'did not report the step demo', 'workflow.log', 'demo loaded'],
  ['bad-screenshot', 'did not produce a PNG', 'workspace.png.partial', 'no framebuffer'],
  ['google-play', 'Google Play services'],
  ['exited', 'exited'],
  ['unavailable-package-list', 'Could not verify whether Google Play services are installed', 'play-services.txt', 'adb: device offline'],
  ['missing-avd', 'cannot find'],
  ['emulator-exited', 'did not boot']
]) {
  test('Android rejects ' + scenario, t => {
    const {status, error, has, read} = smoke(t, scenario);
    assert.notEqual(status, 0);
    assert.ok(error.includes(message), error);
    if (file) assert.ok(read(file).includes(detail));
    if (scenario === 'busy') assert.ok(!has('launch.log'));
    if (scenario !== 'missing-avd') assert.ok(has('logcat.txt'));
    if (['missing-avd', 'emulator-exited', 'unavailable-package-list', 'google-play'].includes(scenario)) {
      assert.ok(has('avd-list.log'));
      assert.ok(!has('install.log'));
    }
    assert.ok(!has('workspace.png'));
  });
}

// #518. The application targets API 37, so it has to start on Android 16 and 17 and on memory pages of 16 KB too.
for (const [image, api, page, services] of [
  ['system-images;android-36;default;x86_64', '36', '4096', 'running'],
  ['system-images;android-37.0;google_apis;x86_64', '37', '4096', 'google-play'],
  ['system-images;android-36;google_apis_ps16k;x86_64', '36', '16384', 'google-play']
]) {
  test('Android starts on ' + image, t => {
    const {status, error, read, output} = smoke(t, services, image, api, page);
    assert.equal(status, 0, error);
    for (const file of ['sdk.log', 'avd.log']) assert.ok(read(file).includes(image));
    assert.match(read('device.txt'), new RegExp(`API ${api}, pages of ${page} bytes`));
    assert.ok(output.includes('PASS ' + image));
  });
}

// #518. Evidence for one Android version or page size must not come from another one.
for (const [scenario, message, image, api, page] of [
  ['running', 'Expected API 36 with pages of 16384 bytes. The emulator has API 36 and 4096 bytes.', 'system-images;android-36;google_apis_ps16k;x86_64', '36', '4096'],
  ['running', 'Expected API 37 with pages of 4096 bytes. The emulator has API 36 and 4096 bytes.', 'system-images;android-37.0;default;x86_64', '36', '4096'],
  ['running', 'Not an x86_64 system image', 'system-images;android-36;default;arm64-v8a'],
  ['google-play', 'Use the AOSP system image', 'system-images;android-36;default;x86_64', '36'],
  ['missing-image', 'Could not install system-images;android-36;default;x86_64', 'system-images;android-36;default;x86_64', '36']
]) {
  test('Android refuses ' + image + ' for ' + message, t => {
    const {status, error, has, read} = smoke(t, scenario, image, api, page);
    assert.notEqual(status, 0);
    assert.ok(error.includes(message), error);
    assert.ok(!has('install.log'));
    if (scenario === 'missing-image') assert.match(read('images.txt'), /android-36;google_apis;x86_64/);
  });
}

// #518. A package that a store would refuse is not started.
test('Android does not start a refused package', t => {
  const {status, has} = smoke(t, 'refused-package');
  assert.notEqual(status, 0);
  assert.ok(!has('sdk.log'));
});

// #575. Runs 101 and 102 passed both the unsigned package and its signed copy.
test('Android launches only the signed package', () => {
  const workflow = readFileSync(join(__dirname, '../../workflows/build.yml'), 'utf8');
  assert.ok(workflow.includes('scripts/smoke_android.sh artifacts/android/*-Signed.apk '));
  assert.ok(!workflow.includes('scripts/smoke_android.sh artifacts/android/*.apk '));
});
