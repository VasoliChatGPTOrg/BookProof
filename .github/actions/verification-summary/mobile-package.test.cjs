'use strict';

const {test} = require('node:test');
const assert = require('node:assert/strict');
const {mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync} = require('node:fs');
const {tmpdir} = require('node:os');
const {basename, join} = require('node:path');
const {alignments, android, ios, verify} = require('../../../scripts/mobile-package.cjs');
const {inventory} = require('../../../scripts/ios-runtime.cjs');

function library(...segments) {
  const file = Buffer.alloc(64 + segments.length * 56);
  file.writeBigUInt64LE(64n, 32);
  file.writeUInt16LE(56, 54);
  file.writeUInt16LE(segments.length, 56);
  segments.forEach(([type, alignment], index) => {
    file.writeUInt32LE(type, 64 + index * 56);
    file.writeBigUInt64LE(BigInt(alignment), 64 + index * 56 + 48);
  });
  return file;
}

const BADGING = `package: name='org.bookproof.app' versionCode='1' versionName='0.3.0' platformBuildVersionName='17'
minSdkVersion:'31'
targetSdkVersion:'37'
uses-permission: name='org.bookproof.app.DYNAMIC_RECEIVER_NOT_EXPORTED_PERMISSION'
application: label='BookProof' icon='res/mipmap-anydpi-v26/ic_launcher.xml'
`;
const LIBRARIES = ['lib/arm64-v8a/libpdfium.so', 'lib/x86_64/libpdfium.so'];

function inspect({badging = BADGING, libraries = LIBRARIES, elf = library([1, 0x4000], [4, 4]), aligned = true} = {}) {
  return android('app.apk', (command, args) => {
    if (command === 'aapt2') return badging;
    if (command === 'zipalign' && !aligned) throw new Error('verification failed');
    return args[0] === '-Z1' ? ['classes.dex', ...libraries].join('\n') : elf;
  });
}

// #518. Codex read these values out of the package of run 2501 by hand (comment 8002459607); every package has to keep them.
test('the Android package meets the requirements of Google Play', () => {
  const {facts, problems} = inspect();
  assert.deepEqual(problems, []);
  assert.deepEqual([facts.minimum, facts.target, facts.permissions.length], ['31', '37', 1]);
  assert.deepEqual(alignments(library([1, 0x4000], [6, 8], [1, 0x1000])), [0x4000, 0x1000]);
});

// #518. Each rule of docs/PLATFORMS.md, store submission readiness, refuses the package that breaks it.
for (const [message, change] of [
  ['The lowest API level is 24', {badging: BADGING.replace("'31'", "'24'")}],
  ['The target API level is 35', {badging: BADGING.replace("'37'", "'35'")}],
  ['The application has no icon', {badging: BADGING.replace(/ icon='[^']+'/, " icon=''")}],
  ['Unexpected permission android.permission.INTERNET', {badging: BADGING + "uses-permission: name='android.permission.INTERNET'\n"}],
  ['lib/x86_64/libpdfium.so is not aligned', {elf: library([1, 0x4000], [1, 0x1000])}],
  ['The archive is not aligned', {aligned: false}],
  ['do not have the same libraries', {libraries: LIBRARIES.slice(1)}],
  ['do not have the same libraries', {libraries: [...LIBRARIES, 'lib/x86/libpdfium.so']}],
  ['do not have the same libraries', {libraries: []}]
]) {
  test('the Android package is refused: ' + message, () => {
    const {problems} = inspect(change);
    assert.ok(problems.some(problem => problem.includes(message)), problems.join('\n'));
  });
}

const REASONS = readFileSync(join(__dirname, '../../../src/BookProof.iOS/Resources/PrivacyInfo.xcprivacy'), 'utf8');
const PRIVACY = {NSPrivacyAccessedAPITypes: [...REASONS.matchAll(/Type<\/key>\s*<string>([^<]+)<[\s\S]*?<string>([^<]+)</g)]
  .map(([, type, reason]) => ({NSPrivacyAccessedAPIType: type, NSPrivacyAccessedAPITypeReasons: [reason]}))};

function bundle(t, {info = {}, framework = {}, privacy = PRIVACY, processors = 'arm64', files = ['PrivacyInfo.xcprivacy', 'Assets.car']} = {}) {
  const app = mkdtempSync(join(tmpdir(), 'mobile-package-'));
  t.after(() => rmSync(app, {recursive: true, force: true}));
  mkdirSync(join(app, 'Frameworks/pdfium.framework'), {recursive: true});
  for (const file of files) writeFileSync(join(app, file), '');
  return ios(app, (command, args) => {
    if (command === 'lipo') return args[1].includes('Frameworks') ? 'x86_64 arm64\n' : processors + '\n';
    const file = args.at(-1);
    if (basename(file) === 'PrivacyInfo.xcprivacy') return JSON.stringify(privacy);
    return JSON.stringify(file.includes('pdfium') ? {CFBundleExecutable: 'pdfium', MinimumOSVersion: '17.0', ...framework}
      : {CFBundleExecutable: 'BookProof.iOS', MinimumOSVersion: '17.0', CFBundleIcons: {CFBundlePrimaryIcon: {CFBundleIconName: 'AppIcon'}}, ...info});
  });
}

// #518. The App Store refuses an upload without an icon or without the reasons for the listed functions.
test('the iOS application meets the requirements of the App Store', t => {
  const {facts, problems} = bundle(t);
  assert.deepEqual(problems, []);
  assert.deepEqual([facts.icon, facts.privacy.length, facts.frameworks[0].name], ['AppIcon', 4, 'pdfium.framework']);
});

for (const [message, change] of [
  ['The lowest iOS version is 26.0', {info: {MinimumOSVersion: '26.0'}}],
  ['no icon in an asset catalog', {info: {CFBundleIcons: undefined}}],
  ['no icon in an asset catalog', {files: ['PrivacyInfo.xcprivacy']}],
  ['no reason for NSPrivacyAccessedAPICategoryDiskSpace', {files: ['Assets.car']}],
  ['no reason for NSPrivacyAccessedAPICategoryFileTimestamp', {privacy: {}}],
  ['BookProof.iOS is built for x86_64', {processors: 'x86_64'}],
  // The PDFium package of 5 December stated iOS 26 (#518, comment 7432110011).
  ['pdfium.framework needs iOS 26.0', {framework: {MinimumOSVersion: '26.0'}}],
  ['pdfium.framework needs iOS undefined', {framework: {MinimumOSVersion: undefined}}]
]) {
  test('the iOS application is refused: ' + message, t => {
    const {problems} = bundle(t, change);
    assert.ok(problems.some(problem => problem.includes(message)), problems.join('\n'));
  });
}

// #518. A failure on a runner has to be explained by its artifact, because the package itself is not at hand.
test('a refused package leaves its content as evidence', t => {
  const folder = mkdtempSync(join(tmpdir(), 'mobile-package-'));
  t.after(() => rmSync(folder, {recursive: true, force: true}));
  const evidence = join(folder, 'package.json');
  assert.throws(() => verify(() => ({facts: {target: '35'}, problems: ['The target API level is 35']}), 'app.apk', evidence), /API level is 35/);
  assert.equal(JSON.parse(readFileSync(evidence, 'utf8')).facts.target, '35');
});

function simulator({installed = true, devices = [], available = true} = {}) {
  const old = {platform: 'iOS', version: '17.5', identifier: 'iOS-17-5', supportedDeviceTypes: [
    {productFamily: 'iPhone', name: 'iPhone 15', identifier: 'type-15'}, {productFamily: 'iPhone', name: 'iPhone SE (3rd generation)', identifier: 'type-se'},
    {productFamily: 'iPad', name: 'iPad Pro', identifier: 'type-pro'}]};
  const runtimes = [{platform: 'iOS', version: '27.2', identifier: 'iOS-27-2'}, {platform: 'tvOS', version: '17.5', identifier: 'tvOS-17-5'}, ...installed ? [old] : []];
  const calls = [];
  return {
    calls,
    simctl: (...args) => {
      calls.push(args.join(' '));
      if (args[0] === 'create') devices.push({name: args[1], udid: args[2], isAvailable: true});
      return JSON.stringify(args[1] === 'runtimes' ? {runtimes} : {devices: {'iOS-27-2': [{name: 'iPhone 18'}], 'iOS-17-5': devices}});
    },
    install: version => {
      calls.push('install ' + version);
      if (available) runtimes.push(old);
    }
  };
}

// #518. iOS 17 is the stated minimum and was only a build setting: the smoke test took the newest simulator.
test('a requested iOS version excludes every other simulator', () => {
  const {simctl, install, calls} = simulator();
  assert.deepEqual(inventory('17', ['iPhone', 'iPad'], simctl, install),
    {devices: {'iOS-17-5': [{name: 'iPhone SE (3rd generation)', udid: 'type-se', isAvailable: true}, {name: 'iPad Pro', udid: 'type-pro', isAvailable: true}]}});
  assert.ok(!calls.some(call => call.startsWith('install')));
});

// #518. No runner image carries iOS 17, so the first use has to install it and say when it cannot.
test('a missing iOS version is installed once, and a device that exists is used', () => {
  const {simctl, install, calls} = simulator({installed: false, devices: [{name: 'iPhone 15'}]});
  assert.deepEqual(inventory('17.5', ['iPhone'], simctl, install), {devices: {'iOS-17-5': [{name: 'iPhone 15'}]}});
  assert.deepEqual(calls.filter(call => /^(?:install|create)/.test(call)), ['install 17.5']);
  const missing = simulator({installed: false, available: false});
  assert.throws(() => inventory('17.5', ['iPhone'], missing.simctl, missing.install), /iOS 17\.5 was not installed/);
});
