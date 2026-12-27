'use strict';

const {hash} = require('node:crypto');
const {readdir, readFile, writeFile} = require('node:fs/promises');
const {join} = require('node:path');
const {isDeepStrictEqual} = require('node:util');
const runtimes = require('../../../build/desktop-runtimes.json');
const {verifyEdition} = require('./product.cjs');
const registry = require('../../../build/modules.json');
const sha256 = /^[0-9a-f]{64}$/;
const platforms = new Map(runtimes.map(rid => [rid, 'App']));
platforms.set('Android', 'Android').set('Browser', 'Browser').set('iossimulator-arm64', 'iOS');

// #673. Validate every target and the shared package identities before writing promotion evidence.
function components(manifests, version, commit) {
  const packages = new Map();
  let lock;
  for (const [key, platform] of platforms) {
    const item = manifests.get(key);
    if (!item) throw new Error(`Missing platform manifest: ${key}`);
    if (item.schema !== 1 || item.edition !== 'Full' || item.platform !== platform ||
        item.version !== version || item.commit !== commit) throw new Error(`Wrong product or source for ${key}`);
    lock ??= item.composition_sha256;
    if (!sha256.test(lock) || item.composition_sha256 !== lock) throw new Error(`Inconsistent composition lock for ${key}`);
    verifyEdition(platform, item.targets, registry, key);
    const selected = new Set(Object.values(item.targets).flat());
    const supplied = new Set(item.modules.map(entry => entry.id));
    if (!selected.has('BookProof.Module.Core') || supplied.size !== item.modules.length || !isDeepStrictEqual(selected, supplied)) {
      throw new Error(`Incomplete package list for ${key}`);
    }
    for (const entry of item.modules) {
      if (!/^[0-9a-f]{40}(?:[0-9a-f]{24})?$/.test(entry.source_commit) || !sha256.test(entry.sha256)) {
        throw new Error(`Invalid provenance for ${entry.id}`);
      }
      if (packages.has(entry.id) && !isDeepStrictEqual(packages.get(entry.id), entry)) {
        throw new Error(`Conflicting platform packages for ${entry.id}`);
      }
      packages.set(entry.id, entry);
    }
  }
  if (manifests.size !== platforms.size) throw new Error('Unexpected platform manifests');
  return [...packages.keys()].sort().map(name => packages.get(name));
}

// #675. The NuGet graph includes build tools too. Record restore scope without claiming every DLL ships.
function restoredPackages(manifests) {
  const packages = new Map();
  for (const [platform, {nuget}] of manifests) {
    if (!Array.isArray(nuget) || !nuget.length) throw new Error('Missing NuGet inventory for ' + platform);
    for (const {id, version, sha512} of nuget) {
      if (!id || !version || /^bookproof\.module\./i.test(id) || !/^[0-9a-f]{128}$/.test(sha512))
        throw new Error('Invalid NuGet inventory for ' + platform);
      const key = id.toLowerCase() + '@' + version;
      const entry = packages.get(key) ?? {id, version, sha512, platforms: new Set()};
      if (entry.sha512 !== sha512) throw new Error('Conflicting NuGet restore for ' + key);
      entry.platforms.add(platform);
      packages.set(key, entry);
    }
  }
  return [...packages.keys()].sort().map(key => {
    const entry = packages.get(key);
    return {type: 'library', name: entry.id, version: entry.version,
      purl: 'pkg:nuget/' + entry.id + '@' + encodeURIComponent(entry.version),
      hashes: [{alg: 'SHA-512', content: entry.sha512}],
      properties: [...entry.platforms].sort().map(value => ({name: 'bookproof:restored-on', value}))};
  });
}

function inventory(entries, version, commit, repository, manifests) {
  const source = sha => [{type: 'vcs', url: `${repository}/commit/${sha}`}];
  return {
    bomFormat: 'CycloneDX', specVersion: '1.6', version: 1,
    metadata: {component: {type: 'application', name: 'BookProof Full', version, externalReferences: source(commit)}},
    components: entries.map(entry => ({
      type: 'library', name: entry.id, version: entry.version, purl: `pkg:nuget/${entry.id}@${entry.version}`,
      hashes: [{alg: 'SHA-256', content: entry.sha256}], externalReferences: source(entry.source_commit)
    })).concat(restoredPackages(manifests))
  };
}

async function record({context, core}, version, directory = 'artifacts/release-composition') {
  const manifests = new Map();
  const prefix = 'BookProof-Full-';
  for (const name of await readdir(directory)) {
    if (name.startsWith(prefix) && name.endsWith('.json')) {
      manifests.set(name.slice(prefix.length, -5), JSON.parse(await readFile(join(directory, name), 'utf8')));
    }
  }
  const entries = components(manifests, version, context.sha);
  const repository = `${context.serverUrl}/${context.repo.owner}/${context.repo.repo}`;
  const bom = inventory(entries, version, context.sha, repository, manifests);
  await writeFile(join(directory, `BookProof-${version}-Full-modules.cdx.json`), JSON.stringify(bom, null, 2) + '\n');
  const checksums = [];
  for (const file of (await readdir(directory)).filter(name => name.endsWith('.json')).sort()) {
    checksums.push(hash('sha256', await readFile(join(directory, file))) + '  ' + file);
  }
  await writeFile(join(directory, 'SHA256SUMS'), checksums.join('\n') + '\n');
  await core.summary.addHeading('Release composition', 3)
    .addRaw(`Verified ${manifests.size} platform manifests and ${entries.length} modules. CycloneDX includes ${bom.components.length - entries.length} external NuGet packages.`, true).write();
}

module.exports = {components, inventory, record};
