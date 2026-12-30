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
  'get-state')
    if [[ $BOOKPROOF_SMOKE_TEST == 'device-unauthorized' ]]; then
      printf 'error: device unauthorized.\n' >&2
      exit 1
    fi
    printf '%s\n' "$ANDROID_SERIAL" >"$TMPDIR/evidence/serial"
    printf 'device\r\n' ;;
  'shell cmd package list packages --user 0 org.bookproof.app')
    [[ $BOOKPROOF_SMOKE_TEST != 'device-offline' ]] || { printf 'adb: device offline\n' >&2; exit 1; }
    printf 'package:org.bookproof.app.other\r\n'
    [[ $BOOKPROOF_SMOKE_TEST != 'device-in-use' ]] || printf 'package:org.bookproof.app\r\n' ;;
  'shell input keyevent KEYCODE_WAKEUP') touch "$TMPDIR/sim-dialog" ;;
  'shell getprop ro.product.manufacturer') printf 'Fairphone\r\n' ;;
  'shell getprop ro.product.model') printf 'FP5\r\n' ;;
  'shell getprop ro.build.display.id') printf 'FP5.TT4S\r\n' ;;
  'uninstall org.bookproof.app') printf 'Success\n'; echo uninstalled >>"$TMPDIR/evidence/uninstalled" ;;
  'shell getprop sys.boot_completed')
    if [[ $BOOKPROOF_SMOKE_TEST != 'emulator-exited' ]]; then
      printf '1\r\n'
    fi ;;
  'shell getprop ro.build.fingerprint') printf 'android/aosp_x86_64\n' ;;
  'shell getprop ro.build.version.sdk') printf '%s\r\n' "$BOOKPROOF_TEST_API" ;;
  'shell getprop ro.build.version.release') printf '%s\r\n' "$BOOKPROOF_TEST_RELEASE" ;;
  'shell dumpsys meminfo org.bookproof.app') printf ' App Summary\r\n         Native Heap:   201000   202000\r\n  TOTAL PSS:   612000   TOTAL RSS:   790000\r\n' ;;
  'shell getconf PAGE_SIZE') printf '%s\r\n' "$BOOKPROOF_TEST_PAGE_SIZE" ;;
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
    [[ -f $TMPDIR/home ]] || exit 1
    rm "$TMPDIR/home"
    if [[ $BOOKPROOF_SMOKE_TEST == cold-* ]]; then
      [[ ! -e $TMPDIR/launched ]] || exit 1
      touch "$TMPDIR/launched"
      printf 'Status: timeout\r\nLaunchState: UNKNOWN (-1)\r\nActivity: org.bookproof.app/.MainActivity\r\nWaitTime: 10056\r\nComplete\r\n'
      exit 0
    fi
    if [[ $BOOKPROOF_SMOKE_TEST == 'launch-timeout' ]]; then
      printf 'Status: timeout\n'
      exit 0
    fi
    printf 'Status: ok\n' ;;
  'shell am force-stop org.bookproof.app') touch "$TMPDIR/stopped" ;;
  'shell am start -W -n org.bookproof.app/.MainActivity --ez org.bookproof.app.smokefiles true')
    rm -f "$TMPDIR/home"
    printf files >"$TMPDIR/check"
    printf 'Status: ok\n' ;;
  'shell am start -W -n org.bookproof.app/.MainActivity --ez org.bookproof.app.smokerestart true')
    printf restart >"$TMPDIR/check"
    printf 'Status: ok\n' ;;
  'exec-out uiautomator dump /dev/tty')
    if [[ $BOOKPROOF_SMOKE_TEST == 'picker-missing' ]]; then
      echo missing >>"$TMPDIR/evidence/polls"
      exit 1
    fi
    printf '<node text="" content-desc="Preview the file copy.epub" bounds="[403,610][529,736]"/><node text="copy.epub" bounds="[196,1096][497,1147]"/><node content-desc="SAVE" bounds="[100,200][300,400]"/>' ;;
  'shell input tap '*) printf '%s\n' "$*" >>"$TMPDIR/taps" ;;
  'shell am start'*) printf 'Error: demo launch was not requested\n' ;;
  'shell pidof -s org.bookproof.app')
    if [[ $BOOKPROOF_SMOKE_TEST == 'exited' ]]; then
      exit 1
    fi
    printf '42\n' ;;
  'shell dumpsys activity activities')
    # #675, run 2754. HOME resumes the launcher until the next activity starts.
    if [[ -f $TMPDIR/home ]]; then
      printf "mResumedActivity: ActivityRecord{a1 u0 com.android.launcher3/.QuickstepLauncher}\n"
      exit 0
    fi
    if [[ $BOOKPROOF_SMOKE_TEST == cold-background && ! -e $TMPDIR/stopped ]] ||
       [[ $BOOKPROOF_SMOKE_TEST == restart-background && -e $TMPDIR/stopped ]]; then
      printf 'mResumedActivity: ActivityRecord{a1 u0 org.bookproof.app/.OtherActivity}\n'
      exit 0
    fi
    printf 'mResumedActivity: ActivityRecord{a1 u0 org.bookproof.app/.MainActivity}\n' ;;
  'shell dumpsys window windows')
    printf '  Window #0 Window{aa u0 org.bookproof.app/.MainActivity}:\n'
    if [[ $BOOKPROOF_SMOKE_TEST == cold-undrawn && ! -e $TMPDIR/stopped ]]; then
      printf '    mDrawState=DRAW_PENDING\n  Window #1 Window{bb u0 other/.Activity}:\n'
    fi
    printf '    mDrawState=HAS_DRAWN\n' ;;
  'logcat -d --pid=42')
    report() { printf 'I mono-stdout: BookProof smoke %s\n' "$@"; }
    taps=$(cat "$TMPDIR/taps" "$TMPDIR/person" 2>/dev/null | wc -l)
    case $(cat "$TMPDIR/check" 2>/dev/null) in
      files)
        report 'asks: save'
        (( taps > 0 )) || exit 0
        report 'passed: save: phone.bookproof' 'passed: save again: done' 'asks: save'
        (( taps > 1 )) || exit 0
        report 'passed: export: done' 'asks: open epub'
        (( taps > 2 )) || exit 0
        report 'passed: open: copy.epub' 'passed: leave: done' 'completed.'
        exit 0 ;;
      restart)
        if [[ $BOOKPROOF_SMOKE_TEST == 'recovery-lost' ]]; then
          report 'passed: preference: dark' 'failed: recovery: not offered'
        else
          report 'passed: preference: dark' 'passed: recovery: done' 'passed: save: done' 'passed: reopen: done' 'completed.'
        fi
        exit 0 ;;
    esac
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
  'logcat -d -t 2000') printf 'I another.application: private\nI org.bookproof.app: started\n' ;;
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
  echo "emulator started $*"
  if [[ $BOOKPROOF_SMOKE_TEST == 'emulator-stuck' ]]; then
    trap '' TERM
    for _ in {1..300}; do /bin/sleep 0.1; done
  fi
fi
`,
  // The package itself is checked in mobile-package.test.cjs.
  node: '#!/usr/bin/env bash\n[[ $BOOKPROOF_SMOKE_TEST != refused-package ]] || { echo "The application has no icon" >&2; exit 1; }\n',
  sdkmanager: '#!/usr/bin/env bash\necho "$*"\n',
  // While the check waits, the owner of a real device answers its question.
  sleep: String.raw`#!/usr/bin/env bash
if [[ $BOOKPROOF_SMOKE_TEST == device && -f $TMPDIR/check ]]; then echo answer >>"$TMPDIR/person"; fi
`
};

function smoke(t, scenario, settings = {}) {
  const root = mkdtempSync(join(tmpdir(), 'android-smoke-'));
  t.after(() => rmSync(root, {recursive: true, force: true}));
  for (const [tool, body] of Object.entries(commands)) {
    writeFileSync(join(root, tool), body, {mode: 0o755});
  }
  const apk = join(root, 'BookProof.apk');
  writeFileSync(apk, '');
  const output = join(root, 'evidence');
  const result = spawnSync('bash', [join(__dirname, '../../../scripts/smoke_android.sh'), apk, output], {
    env: {...process.env, TMPDIR: root, ANDROID_HOME: '', PATH: root + ':' + process.env.PATH, BOOKPROOF_SMOKE_TEST: scenario,
      BOOKPROOF_TEST_PAGE_SIZE: '4096', BOOKPROOF_TEST_API: '31', BOOKPROOF_TEST_RELEASE: '12', ...settings},
    timeout: 15000, encoding: 'utf8'
  });
  assert.ifError(result.error);
  assert.equal(result.signal, null);
  return {
    status: result.status, error: result.stderr, report: result.stdout,
    taps: () => readFileSync(join(root, 'taps'), 'utf8').trim().split('\n'),
    tapped: () => existsSync(join(root, 'taps')),
    has: name => existsSync(join(output, name)),
    read: name => readFileSync(join(output, name), 'latin1')
  };
}

// #675. Reject invalid bounds before shell arithmetic or device startup.
test('Android refuses invalid workflow poll limits before launching an emulator', t => {
  for (const value of ['0', '08', '181', '1+1']) {
    const result = smoke(t, 'picker-missing', {BOOKPROOF_ANDROID_WORKFLOW_CHECKS: value});
    assert.equal(result.status, 2);
    assert.match(result.error, /BOOKPROOF_ANDROID_WORKFLOW_CHECKS/);
    assert.ok(!result.has('launch.log'));
  }
});

// #675, #575. In 2464 the device stopped waiting before the host deadline.
test('Android verifies the original cold launch after the device wait expires', t => {
  const {status, error, read, has} = smoke(t, 'cold-start');
  assert.equal(status, 0, error);
  assert.match(read('launch.log'), /Status: timeout/);
  assert.match(read('windows.txt'), /mDrawState=HAS_DRAWN/);
  assert.ok(has('workspace.png'));
});

test('Android 12 AOSP starts the demo without Play services and captures evidence', t => {
  const {status, error, read, taps, report} = smoke(t, 'running');
  assert.equal(status, 0, error);
  assert.match(report, /^PASS Android 12 AOSP startup and document workflow/m);
  // #708, acceptance 1. Both figures stand in the log and in the evidence.
  for (const place of ['on screen', 'in the background']) {
    assert.ok(read('memory.txt').includes(`Memory ${place}: Native Heap: 201000 202000 TOTAL PSS: 612000 TOTAL RSS: 790000`));
    assert.match(read(`memory-${place.replaceAll(' ', '-')}.txt`), /App Summary/);
  }
  for (const file of ['sdk.log', 'avd.log']) assert.match(read(file), /system-images;android-31;default;x86_64/);
  assert.match(read('avd.log'), /--device pixel/);
  // #518. Leave the minimum AOSP configuration unchanged.
  assert.doesNotMatch(read('emulator.log'), /-memory/);
  assert.equal(read('avd-list.log').trim(), 'bookproof-smoke');
  assert.ok(read('play-services.txt').includes('package:com.google.android.gms.test'));
  assert.match(read('launch.log'), /Status: ok/);
  assert.ok(read('demo.log').includes('BookProof demo loaded.'));
  // #575, acceptance 1: the packaged application edits, exports and reopens the demo and opens a scan.
  assert.equal(read('workflow.txt').match(/^BookProof smoke passed: (demo|edit|reason|export|reopen|scan): /gm).length, 6);
  // #575, acceptance 3: the pickers of the system are answered by taps, and the next process finds the edit, the appearance and the document.
  assert.equal(read('files.txt').match(/^BookProof smoke passed: (save|save again|export|open|leave): /gm).length, 5);
  assert.equal(read('restart.txt').match(/^BookProof smoke passed: (preference|recovery|save|reopen): /gm).length, 4);
  // #675, Android 2725. DocumentsUI lists the preview icon before the filename. Only the title selects the EPUB.
  assert.deepEqual(taps(), ['shell input tap 200 300', 'shell input tap 200 300', 'shell input tap 346 1121']);
  assert.ok(read('activities.txt').includes('org.bookproof.app/.MainActivity'));
  assert.match(read('logcat.txt'), /application logs/);
  assert.ok(read('workspace.png').startsWith('\x89PNG\r\n\x1a\n'));
});

// #518, review 8002241713, point 3: Android 16 and 17 and memory pages of 16 KB. Those images have Google APIs, which only the AOSP image must not have.
test('Android runs on a named image with 16 KB pages', t => {
  const image = 'system-images;android-37.0;google_apis_ps16k;x86_64';
  const settings = {BOOKPROOF_ANDROID_IMAGE: image, BOOKPROOF_TEST_PAGE_SIZE: '16384', BOOKPROOF_TEST_API: '37', BOOKPROOF_TEST_RELEASE: '17'};
  const {status, error, read, report} = smoke(t, 'google-play', settings);
  assert.equal(status, 0, error);
  for (const file of ['sdk.log', 'avd.log']) assert.ok(read(file).includes(image));
  // #518. DocumentsUI displaced the app on both 16 KB images in 52107945868.
  assert.match(read('emulator.log'), /-memory 6144/);
  // #708, acceptance 2. The same workflow can run with the memory at which the system ended the application.
  const small = smoke(t, 'google-play', {...settings, BOOKPROOF_ANDROID_MEMORY: '2560'});
  assert.equal(small.status, 0, small.error);
  assert.match(small.read('emulator.log'), /-memory 2560/);
  assert.match(read('device.txt'), /System: Android 17 google_apis_ps16k, API 37\nPage size: 16384/);
  assert.match(report, /^PASS Android 17 google_apis_ps16k startup and document workflow/m);
  // The evidence must come from the named system.
  for (const [setting, message] of [[{BOOKPROOF_TEST_PAGE_SIZE: '4096'}, '4096 bytes instead of 16384'], [{BOOKPROOF_TEST_API: '36'}, 'API 36 instead of 37']]) {
    const other = smoke(t, 'google-play', {...settings, ...setting});
    assert.notEqual(other.status, 0);
    assert.ok(other.error.includes(message), other.error);
    assert.ok(!other.has('install.log'));
  }
});

// #707, "The workflow of #575 runs on a real arm64 Android phone or tablet: open, edit, export, the file pickers of the system, restart". The phone belongs to a person:
// the check starts no emulator, taps on nothing, keeps no picture of the files that a picker lists and no log of other applications, and removes what it installed.
test('Android runs the workflow on a connected phone whose owner answers the pickers', t => {
  const {status, error, report, has, read, tapped} = smoke(t, 'device', {BOOKPROOF_ANDROID_DEVICE: 'R5CT1234', BOOKPROOF_TEST_API: '34', BOOKPROOF_TEST_RELEASE: '14'});
  assert.equal(status, 0, error);
  assert.equal(read('serial').trim(), 'R5CT1234');
  for (const file of ['sdk.log', 'avd.log', 'emulator.log', 'broadcasts.log']) assert.ok(!has(file), file);
  assert.equal(report.match(/^>>> On the device: /gm).length, 3);
  assert.ok(!tapped());
  for (const picture of [1, 2, 3]) assert.ok(!has(`files-picker-${picture}.png`));
  assert.equal(read('logcat.txt'), 'I org.bookproof.app: started\n');
  assert.equal(read('uninstalled').trim(), 'uninstalled');
  assert.match(read('device.txt'), /Build: FP5\.TT4S\nSystem: Android 14 on Fairphone FP5, API 34/);
  assert.match(report, /^PASS Android 14 on Fairphone FP5 startup and document workflow/m);
});

// #575, #675. In run 2890 the check had passed and the emulator then ignored every request to end. The script waited for it until the job was cancelled.
test('Android ends an emulator that ignores the request to stop', t => {
  const {status, error, report, has} = smoke(t, 'emulator-stuck');
  assert.equal(status, 0, error);
  assert.match(report, /^PASS Android 12 AOSP startup and document workflow/m);
  assert.ok(has('logcat.txt'));
});

// #707. An installation holds the work of the owner, so the check neither replaces nor removes it.
for (const [scenario, message] of [
  ['device-unauthorized', 'No phone or tablet R5CT1234 is ready'],
  ['device-offline', 'Could not verify whether BookProof is installed'],
  ['device-in-use', 'BookProof is already installed']
]) {
  test('Android leaves a phone alone: ' + scenario, t => {
    const {status, error, has} = smoke(t, scenario, {BOOKPROOF_ANDROID_DEVICE: 'R5CT1234'});
    assert.notEqual(status, 0);
    assert.ok(error.includes(message), error);
    for (const file of ['install.log', 'uninstalled', 'emulator.log']) assert.ok(!has(file), file);
  });
}

// #575. Preserve diagnostics and reject incomplete evidence at each startup stage.
for (const [scenario, message, file, detail] of [
  ['install-failed', 'failed to install', 'install.log', 'adb: install failed'],
  // #575, run 2390. The SIM dialog took focus before the demo could start.
  ['busy', 'broadcasts did not settle', 'broadcasts.log', 'boot broadcast pending'],
  ['launch-timeout', 'activity failed to start', 'launch.log', 'Status: timeout'],
  // #691, #675. After 1fcf69dd5, the second process could conceal a bad initial window (2727).
  ['restart-background', 'did not remain in the foreground', 'restart-activities.txt', 'OtherActivity'],
  ['cold-undrawn', 'did not draw its window', 'windows.txt', 'DRAW_PENDING'],
  ['cold-background', 'did not remain in the foreground', 'activities.txt', 'OtherActivity'],
  ['demo-not-ready', 'demo did not finish opening', 'launch.log', 'Status: ok'],
  // #575, acceptance 1. A failed step names its reason, and a silent or partial report is no success.
  ['workflow-failed', 'failed: edit: no paragraph', 'workflow.txt', 'passed: demo'],
  ['workflow-incomplete', 'did not report the step scan', 'workflow.log', 'completed'],
  ['workflow-silent', 'did not report the step demo', 'workflow.log', 'demo loaded'],
  // #575, acceptance 3.
  ['picker-missing', 'did not report the step save', 'files.log', 'asks: save'],
  ['recovery-lost', 'failed: recovery: not offered', 'restart.txt', 'passed: preference'],
  ['bad-screenshot', 'did not produce a PNG', 'workspace.png.partial', 'no framebuffer'],
  ['google-play', 'Google Play services'],
  ['exited', 'exited'],
  ['unavailable-package-list', 'Could not verify whether Google Play services are installed', 'play-services.txt', 'adb: device offline'],
  ['missing-avd', 'cannot find'],
  ['emulator-exited', 'did not boot']
]) {
  test('Android rejects ' + scenario, t => {
    // #675. Exhaust the real loop without 180 costly subprocess polls on the simulated device.
    const exhausted = ['picker-missing', 'workflow-silent'].includes(scenario);
    const {status, error, has, read} = smoke(t, scenario, exhausted ? {BOOKPROOF_ANDROID_WORKFLOW_CHECKS: '4'} : {});
    if (scenario === 'picker-missing') assert.equal(read('polls'), 'missing\n'.repeat(4));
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

// #518. A package that a store would refuse fails the job, after the workflow has left its evidence.
test('Android refuses the content of a package after the workflow', t => {
  const {status, error, has, report} = smoke(t, 'refused-package');
  assert.notEqual(status, 0);
  assert.ok(error.includes('The application has no icon'), error);
  assert.ok(has('workspace.png'));
  assert.doesNotMatch(report, /^PASS/m);
});

// #575. Runs 101 and 102 passed both the unsigned package and its signed copy.
test('Android launches only the signed package', () => {
  const workflow = readFileSync(join(__dirname, '../../workflows/build.yml'), 'utf8');
  assert.ok(workflow.includes('scripts/smoke_android.sh artifacts/android/*-Signed.apk '));
  assert.ok(!workflow.includes('scripts/smoke_android.sh artifacts/android/*.apk '));
});
