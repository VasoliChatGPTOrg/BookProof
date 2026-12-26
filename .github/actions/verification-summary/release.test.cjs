'use strict';

const {test} = require('node:test');
const assert = require('node:assert/strict');
const {hash} = require('node:crypto');
const {mkdtemp, readFile, rm, writeFile} = require('node:fs/promises');
const {join} = require('node:path');
const {tmpdir} = require('node:os');
const {components, record} = require('./release.cjs');
const registry = require('../../../build/modules.json');
const runtimes = require('../../../build/desktop-runtimes.json');
const version = '1.2.3.4';
const commit = 'b'.repeat(40);
const original = 'a'.repeat(40);

function targets() {
  const manifests = new Map();
  // #671. Real NuGet target names from the Full manifests of 2501.
  const portable = {
    Android: ['net11.0-android', 'net11.0-android/android-arm64', 'net11.0-android/android-x64'],
    Browser: ['net11.0-browser', 'net11.0-browser/browser-wasm'],
    iOS: ['net11.0-ios/iossimulator-arm64']
  };
  for (const key of [...runtimes, 'Android', 'Browser', 'iossimulator-arm64']) {
    const platform = runtimes.includes(key) ? 'App' : key === 'iossimulator-arm64' ? 'iOS' : key;
    const excluded = registry.platform_exclusions[platform] ?? [];
    const names = registry.modules.map(item => item.id).filter(id => !excluded.includes(id));
    manifests.set(key, {
      schema: 1, edition: 'Full', version, commit, platform, composition_sha256: 'c'.repeat(64),
      nuget: [{id: 'External', version: '1.0.0', sha512: 'e'.repeat(128)}],
      targets: Object.fromEntries((portable[platform] ?? ['net11.0/' + key]).map(target => [target, names])),
      modules: names.map(id => ({id, version: '1.0.0-ci.haa', sha256: 'd'.repeat(64), source_commit: original}))
    });
  }
  return manifests;
}

// #673 and #664. Desktop-only packages and shared modules coexist. A reused package keeps its own source SHA.
test('one release inventory contains each verified package once and hashes all evidence', async t => {
  const directory = await mkdtemp(join(tmpdir(), 'bp-release-'));
  t.after(() => rm(directory, {recursive: true, force: true}));
  const manifests = targets();
  for (const [key, item] of manifests) {
    await writeFile(join(directory, `BookProof-Full-${key}.json`), JSON.stringify(item));
  }
  const context = {sha: commit, serverUrl: 'https://github.com', repo: {owner: 'owner', repo: 'BookProof'}};
  const summary = {addHeading() { return this; }, addRaw() { return this; }, async write() {}};
  await record({context, core: {summary}}, version, directory);
  const bom = JSON.parse(await readFile(join(directory, `BookProof-${version}-Full-modules.cdx.json`)));
  assert.equal(bom.components.length, registry.modules.length + 1);
  const external = bom.components.find(entry => entry.name === 'External');
  assert.deepEqual(external.hashes, [{alg: 'SHA-512', content: 'e'.repeat(128)}]);
  assert.deepEqual(external.properties.map(item => item.value), [...manifests.keys()].sort());
  assert.ok(bom.components.find(entry => entry.name === 'BookProof.Module.Print'));
  assert.equal(bom.components[0].externalReferences[0].url, 'https://github.com/owner/BookProof/commit/' + original);
  const checksums = (await readFile(join(directory, 'SHA256SUMS'), 'utf8')).trim().split('\n');
  assert.equal(checksums.length, manifests.size + 1);
  for (const line of checksums) {
    const [digest, name] = line.split('  ');
    assert.equal(digest, hash('sha256', await readFile(join(directory, name))));
  }
});

// #675. A package identity must denote the same archive on every platform.
test('a conflicting NuGet restore blocks inventory publication', async t => {
  const directory = await mkdtemp(join(tmpdir(), 'bp-conflict-'));
  t.after(() => rm(directory, {recursive: true, force: true}));
  const manifests = targets();
  manifests.get('Browser').nuget[0].sha512 = 'f'.repeat(128);
  for (const [key, item] of manifests) {
    await writeFile(join(directory, `BookProof-Full-${key}.json`), JSON.stringify(item));
  }
  const context = {sha: commit, repo: {owner: 'owner', repo: 'BookProof'}};
  await assert.rejects(record({context}, version, directory), /Conflicting NuGet/);
});

// #673. A draft cannot promote missing targets or mixed evidence, even for the same product version.
test('mismatched evidence prevents promotion', () => {
  const manifests = targets();
  const validate = () => components(manifests, version, commit);
  const android = manifests.get('Android');
  for (const change of [{composition_sha256: 'e'.repeat(64)}, {commit: original}, {edition: 'Reading'},
    {targets: {}}, {modules: [...android.modules, android.modules[0]]}]) {
    manifests.set('Android', {...android, ...change});
    assert.throws(validate);
  }
  manifests.set('Android', android);
  android.modules[0].sha256 = 'b'.repeat(64);
  assert.throws(validate, /Conflicting/);
  android.modules[0].source_commit = 'invalid';
  assert.throws(validate, /Invalid provenance/);
  manifests.delete('Android');
  assert.throws(validate, /Missing platform/);
  manifests.set('win-x64', manifests.get('win-x86'));
  assert.throws(validate, /Wrong runtime/);
});

// #671. A complete package list for one RID cannot substitute for a missing sibling RID.
test('Full requires every declared restore target and rejects extra runtimes', () => {
  for (const key of ['Android', 'Browser', 'iossimulator-arm64', 'win-x64']) {
    const manifests = targets();
    const item = manifests.get(key);
    const validate = () => components(manifests, version, commit);
    const original = item.targets;
    for (const target of Object.keys(original)) {
      item.targets = {...original};
      delete item.targets[target];
      assert.throws(validate, /Wrong runtime/);
    }
    item.targets = {...original, 'net11.0/linux-x86': Object.values(original)[0]};
    assert.throws(validate, /Wrong runtime/);
  }
});
