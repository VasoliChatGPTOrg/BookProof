'use strict';

// #518. What Google Play and the App Store require of the content of a package, apart from signing. docs/PLATFORMS.md names the sources.
const {execFileSync} = require('node:child_process');
const {existsSync, globSync, readFileSync, readdirSync, writeFileSync} = require('node:fs');
const {basename, join} = require('node:path');

const PAGE = 0x4000;
const LOWEST_TARGET = 36;
const ABIS = ['arm64-v8a', 'x86_64'];
const PRIVACY = ['FileTimestamp', 'SystemBootTime', 'DiskSpace', 'ActiveKeyboards'].map(name => 'NSPrivacyAccessedAPICategory' + name);

const read = (command, args, encoding = 'utf8') => execFileSync(command, args, {encoding, maxBuffer: 512 * 1024 * 1024});

/** The minimum that a head states is the one that its package has to carry. */
function minimum(head) {
  const project = readFileSync(join(__dirname, '../src', head, head + '.csproj'), 'utf8');
  return /<SupportedOSPlatformVersion>([\d.]+)</.exec(project)[1];
}

/** The alignments of the segments of a 64-bit ELF file that the system maps into memory. */
function alignments(library) {
  const segments = Number(library.readBigUInt64LE(32));
  return Array.from({length: library.readUInt16LE(56)}, (_, index) => segments + index * library.readUInt16LE(54))
    .filter(offset => library.readUInt32LE(offset) === 1)
    .map(offset => Number(library.readBigUInt64LE(offset + 48)));
}

function android(apk, run = read) {
  const badging = run('aapt2', ['dump', 'badging', apk]);
  const value = pattern => pattern.exec(badging)?.[1];
  const permissions = [...badging.matchAll(/^uses-permission[^:]*: name='([^']+)'/gm)].map(match => match[1]);
  const libraries = run('unzip', ['-Z1', apk]).split('\n').filter(name => name.endsWith('.so'));
  const names = abi => libraries.filter(name => name.startsWith('lib/' + abi + '/')).map(name => basename(name)).sort();
  const facts = {
    application: value(/^package: name='([^']+)'/m), minimum: value(/^(?:minSdkVersion|sdkVersion):'(\d+)'/m),
    target: value(/^targetSdkVersion:'(\d+)'/m), icon: value(/^application: .*icon='([^']+)'/m), permissions, libraries
  };
  const problems = [];
  if (facts.minimum !== minimum('BookProof.Android')) problems.push('The lowest API level is ' + facts.minimum);
  if (!(Number(facts.target) >= LOWEST_TARGET)) problems.push('The target API level is ' + facts.target);
  if (!facts.icon) problems.push('The application has no icon');
  // The application asks the person for each file through the system, so it needs no permission of the system.
  for (const name of permissions.filter(name => !name.startsWith(facts.application + '.'))) problems.push('Unexpected permission ' + name);
  if (!libraries.length || libraries.some(name => !ABIS.includes(name.split('/')[1])) || new Set(ABIS.map(abi => names(abi).join())).size !== 1) {
    problems.push('The processors do not have the same libraries: ' + libraries.join(', '));
  }
  for (const name of ABIS.flatMap(abi => names(abi).map(file => `lib/${abi}/${file}`))) {
    const smallest = Math.min(...alignments(run('unzip', ['-p', apk, name], 'buffer')));
    if (!(smallest >= PAGE && smallest < Infinity)) problems.push(name + ' is not aligned to pages of 16 KB');
  }
  try {
    run('zipalign', ['-c', '-P', '16', '4', apk]);
  } catch {
    problems.push('The archive is not aligned to pages of 16 KB');
  }
  return {facts, problems};
}

function ios(app, run = read) {
  const plist = file => JSON.parse(run('plutil', ['-convert', 'json', '-o', '-', file]));
  const info = plist(join(app, 'Info.plist'));
  const manifest = join(app, 'PrivacyInfo.xcprivacy');
  const declared = existsSync(manifest) ? plist(manifest).NSPrivacyAccessedAPITypes ?? [] : [];
  const frameworks = globSync(join(app, 'Frameworks/*.framework')).sort().map(folder => {
    const {CFBundleExecutable: executable, MinimumOSVersion: lowest} = plist(join(folder, 'Info.plist'));
    return {name: basename(folder), minimum: lowest, processors: run('lipo', ['-archs', join(folder, executable)]).trim()};
  });
  const facts = {
    application: info.CFBundleIdentifier, minimum: info.MinimumOSVersion, platform: info.DTPlatformVersion, xcode: info.DTXcode,
    icon: info.CFBundleIcons?.CFBundlePrimaryIcon?.CFBundleIconName, privacy: declared.map(entry => entry.NSPrivacyAccessedAPIType),
    processors: run('lipo', ['-archs', join(app, info.CFBundleExecutable)]).trim(), frameworks
  };
  const problems = [];
  if (facts.minimum !== minimum('BookProof.iOS')) problems.push('The lowest iOS version is ' + facts.minimum);
  if (!facts.icon || !readdirSync(app).includes('Assets.car')) problems.push('The application has no icon in an asset catalog');
  for (const category of PRIVACY.filter(name => !declared.some(entry => entry.NSPrivacyAccessedAPIType === name && entry.NSPrivacyAccessedAPITypeReasons?.length))) {
    problems.push('The privacy manifest gives no reason for ' + category);
  }
  for (const {name, minimum: lowest, processors} of [{name: 'BookProof.iOS', ...facts}, ...frameworks]) {
    if (!processors.split(' ').includes('arm64')) problems.push(name + ' is built for ' + processors);
    if (!(Number.parseFloat(lowest) <= Number.parseFloat(facts.minimum))) problems.push(name + ' needs iOS ' + lowest);
  }
  return {facts, problems};
}

/** Keeps what the package contains as evidence and refuses one that a store would refuse. */
function verify(check, path, evidence) {
  const result = check(path);
  writeFileSync(evidence, JSON.stringify(result, null, 2));
  if (result.problems.length) throw new Error(result.problems.join('\n'));
}

module.exports = {alignments, android, ios, verify};
if (require.main === module) verify(android, process.argv[2], process.argv[3]);
