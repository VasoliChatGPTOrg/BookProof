'use strict';

const {createHash, hash} = require('node:crypto');
const {createReadStream} = require('node:fs');
const {mkdir, readFile, writeFile} = require('node:fs/promises');
const {basename, dirname, join} = require('node:path');
const {isDeepStrictEqual} = require('node:util');
const desktops = require('../../../build/desktop-runtimes.json');

// #671. Browser and Android restore generic targets alongside their runtime-specific targets.
// The other hosts select one runtime when they read project.assets.json.
const targetSets = new Map([
  ['Android', ['net11.0-android', 'net11.0-android/android-arm64', 'net11.0-android/android-x64']],
  ['Browser', ['net11.0-browser', 'net11.0-browser/browser-wasm']],
  ['iOS', ['net11.0-ios/iossimulator-arm64']],
  ['Reading.Contracts', ['net11.0/linux-x64']]
]);

async function verifyArchive(feed, entry, library) {
  if (basename(entry.package) !== entry.package) throw new Error('Invalid archive name');
  const locked = createHash('sha256');
  const restored = createHash('sha512');
  for await (const chunk of createReadStream(join(feed, entry.package))) {
    locked.update(chunk);
    restored.update(chunk);
  }
  if (locked.digest('hex') !== entry.sha256) throw new Error(`Composition archive changed: ${entry.id}`);
  if (restored.digest('base64') !== library.sha512) throw new Error(`Restore used a different archive: ${entry.id}`);
}

// #664. Assets list both source projects and packages. Verify each archive once across RIDs.
async function resolve(assets, lock, registry, feed, runtime) {
  const projects = new Set(registry.modules.map(item => basename(item.project).toLowerCase()));
  const entries = new Map(lock.modules.map(item => [item.id.toLowerCase(), item]));
  const selected = new Map();
  const nuget = new Map();
  const targets = {};
  for (const target of Object.keys(assets.targets).sort()) {
    if (runtime && target.split('/')[1] !== runtime) continue;
    const names = [];
    for (const key of Object.keys(assets.targets[target])) {
      const library = assets.libraries[key];
      const project = (library.msbuildProject ?? library.path ?? '').replaceAll('\\', '/');
      if (library.type === 'project' && projects.has(basename(project).toLowerCase())) {
        throw new Error(`Module restored from source: ${project}`);
      }
      const [name, version] = key.split('/');
      if (!name.toLowerCase().startsWith('bookproof.module.')) {
        if (library.type === 'package') {
          const digest = Buffer.from(library.sha512 ?? '', 'base64');
          if (digest.length !== 64 || digest.toString('base64') !== library.sha512)
            throw new Error('Invalid NuGet digest for ' + key);
          nuget.set(key, {id: name, version, sha512: digest.toString('hex')});
        }
        continue;
      }
      const entry = entries.get(name.toLowerCase());
      if (!entry || library.type !== 'package' || entry.version !== version) {
        throw new Error(`Unverified module reference: ${key}`);
      }
      if (!selected.has(key)) {
        await verifyArchive(feed, entry, library);
        const {id, source_commit, sha256} = entry;
        selected.set(key, {id, version, source_commit, sha256});
      }
      names.push(entry.id);
    }
    if (!names.includes('BookProof.Module.Core')) throw new Error(`Target ${target} has no locked Core package`);
    targets[target] = names.sort();
  }
  if (!Object.keys(targets).length) throw new Error(`No restore target for ${runtime}`);
  return {targets, modules: [...selected.values()].sort((a, b) => a.id < b.id ? -1 : a.id > b.id ? 1 : 0),
    nuget: [...nuget.keys()].sort().map(key => nuget.get(key))};
}

function editionModules(platform, registry) {
  const expected = new Set(platform === 'Reading.Contracts'
    ? registry.contracts.find(item => item.id === 'reading-edition').dependencies
    : [...Object.values(registry.workspaces), ...Object.values(registry.functional_owners).flat()]);
  for (const name of registry.platform_exclusions[platform] ?? []) expected.delete(name);
  return expected;
}

// #675. A complete RID must not mask missing or additional packages in another target.
function verifyEdition(platform, targets, registry, runtime) {
  const required = platform === 'App' && desktops.includes(runtime) ? ['net11.0/' + runtime] : targetSets.get(platform);
  const actualTargets = Object.keys(targets).sort();
  if (!isDeepStrictEqual(actualTargets, required)) {
    throw Error(`Wrong runtime for ${platform}: expected ${required ?? runtime}, got ${actualTargets}`);
  }
  const expected = editionModules(platform, registry);
  for (const [target, names] of Object.entries(targets)) {
    const actual = new Set(names);
    actual.delete('BookProof.Module.Generators');
    const missing = expected.difference(actual);
    const unexpected = actual.difference(expected);
    if (missing.size || unexpected.size) {
      throw new Error(`${platform} ${target}: missing modules ${[...missing].sort()}, unexpected modules ${[...unexpected].sort()}`);
    }
  }
}

// #675. A cached Reading run can predate unrelated Full changes. Keep its original commit and
// lock digest, but require every restored Reading package to match the current verified feed.
function verifyReadingReceipt(receipt, modules, registry) {
  if (receipt.schema !== 1 || receipt.edition !== 'Reading' || receipt.platform !== 'Reading.Contracts' ||
      !receipt.commit || !receipt.version) {
    throw Error('Invalid Reading contract evidence');
  }
  verifyEdition(receipt.platform, receipt.targets, registry);
  const packages = new Map(modules.map(entry => [entry.id, entry]));
  const required = new Set(Object.values(receipt.targets).flat());
  for (const entry of receipt.modules) {
    const current = packages.get(entry.id);
    if (!required.delete(entry.id) || !current || current.sha256 !== entry.sha256 || current.version !== entry.version) {
      throw Error('Reading receipt mismatch for ' + entry.id);
    }
  }
  if (required.size) throw Error('Incomplete Reading receipt');
}

async function publish({core, exec}, {PLATFORM: platform, RUNTIME: runtime, BUILD_VERSION: version}) {
  if (!['App', 'Browser', 'Android', 'iOS', 'Reading.Contracts'].includes(platform)) throw new Error('Unknown platform');
  const reading = platform === 'Reading.Contracts';
  const root = '.bookproof/modules';
  // #675. Hash the immutable producer artifact. System.Text.Json uses CRLF on Windows restores.
  const lock = await readFile('.bookproof/incoming/composition.lock.json');
  const restored = await readFile(join(root, 'composition.lock.json'), 'utf8');
  if (!lock.equals(Buffer.from(restored.replaceAll('\r\n', '\n')))) {
    throw new Error('Composition lock changed during restore');
  }
  const registry = JSON.parse(await readFile('build/modules.json', 'utf8'));
  const path = join(reading ? 'tests' : 'src', 'BookProof.' + platform, 'obj/project.assets.json');
  const assets = JSON.parse((await readFile(path, 'utf8')).replace(/^\uFEFF/, ''));
  const {targets, modules, nuget} = await resolve(assets, JSON.parse(lock), registry, join(root, 'feed'), runtime);
  verifyEdition(platform, targets, registry, runtime);
  const manifest = {
    schema: 1, edition: reading ? 'Reading' : 'Full', platform, version,
    commit: (await exec.getExecOutput('git', ['rev-parse', 'HEAD'])).stdout.trim(),
    dotnet_sdk: (await exec.getExecOutput('dotnet', ['--version'])).stdout.trim(),
    composition_sha256: hash('sha256', lock), targets, modules, nuget
  };
  const output = reading ? 'artifacts/reading-composition.json' : `artifacts/composition/BookProof-Full-${runtime || platform}.json`;
  await mkdir(dirname(output), {recursive: true});
  await writeFile(output, JSON.stringify(manifest, null, 2) + '\n');
  await core.summary.addHeading(`${manifest.edition} · ${platform}`, 3)
    .addTable([['Verified target', 'Packages'].map(data => ({data, header: true})),
      ...Object.entries(targets).map(([target, names]) => [target, String(names.length)])]).write();
}

module.exports = {resolve, editionModules, verifyEdition, verifyReadingReceipt, publish};
