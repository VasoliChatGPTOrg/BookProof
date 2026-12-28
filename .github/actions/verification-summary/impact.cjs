'use strict';

// #665. Compare complete batches. The package planner remains the only source of version hashes.
const {execFileSync} = require('node:child_process');
const {createHash} = require('node:crypto');
const {mkdirSync, readFileSync, writeFileSync} = require('node:fs');
const {posix: path} = require('node:path');
const {isDeepStrictEqual} = require('node:util');

const {editionModules} = require('./product.cjs');

const baseline = '.bookproof/last-composition.json';
const byId = (modules, field) => Object.fromEntries(modules.map(m => [m.id, m[field]]));

function snapshot(plan, commit, index) {
  const projects = [...plan.modules.flatMap(m => [m, ...m.tests]), ...plan.contracts];
  const roots = projects.map(item => path.dirname(item.project) + '/');
  const host = [];
  for (const entry of index.split('\0')) {
    if (!entry) continue;
    const tab = entry.indexOf('\t');
    const [mode, hash, stage] = entry.slice(0, tab).split(' ');
    if (tab < 0 || stage !== '0') throw new Error('Invalid or unmerged Git index entry');
    const file = entry.slice(tab + 1);
    if (file.startsWith('docs/') && file.endsWith('.md')) continue;
    if (!roots.some(root => file.startsWith(root))) host.push([file, [mode, hash]]);
  }
  // Git lists stage-zero paths in byte order. Preserve the existing ASCII JSON baseline.
  const json = JSON.stringify(Object.fromEntries(host)).replace(/[^ -~]/g,
    ch => '\\u' + ch.charCodeAt(0).toString(16).padStart(4, '0'));
  return {schema: 1, commit, versions: byId(plan.modules, 'version'),
    fingerprints: byId(plan.modules, 'fingerprint'),
    local: byId(plan.modules.filter(m => m.local), 'local'),
    contracts: Object.fromEntries(plan.contracts.map(c => [c.id, c.key])),
    integration: createHash('sha256').update(json).digest('hex')};
}

function changes(plan, current, previous) {
  const before = previous.versions ?? {};
  const changed = new Set(Object.keys(current.versions).filter(id => current.versions[id] !== before[id]));
  const roots = [], downstream = [];
  for (const entry of plan.modules) {
    if (!changed.has(entry.id)) continue;
    // #703. Earlier compositions know only the version graph. Keep that fallback for their first comparison.
    const oldLocal = previous.local?.[entry.id];
    const newLocal = current.local?.[entry.id];
    const localEdit = oldLocal && newLocal && oldLocal !== newLocal;
    const propagated = !localEdit && Object.hasOwn(before, entry.id) &&
      Object.keys(entry.resolved_dependencies).some(id => changed.has(id));
    (propagated ? downstream : roots).push(entry.id);
  }
  // Older baselines contain only versions. Do not infer test edits from missing evidence.
  const retests = plan.modules.filter(({id}) => !changed.has(id) && previous.fingerprints?.[id] &&
    current.fingerprints[id] !== previous.fingerprints[id]).map(m => m.id).sort();
  const removed = Object.keys(before).filter(id => !Object.hasOwn(current.versions, id));
  const contracts = Object.keys(current.contracts).filter(id => current.contracts[id] !== previous.contracts?.[id]);
  return {roots: roots.sort(), downstream: downstream.sort(), retests, removed: removed.sort(), contracts: contracts.sort(),
    unchanged: plan.modules.length - changed.size,
    integration: current.integration !== previous.integration || changed.size > 0 || removed.length > 0};
}

function readBaseline(file) {
  try {
    const value = JSON.parse(readFileSync(file, 'utf8'));
    if (value?.schema === 1 && /^(?:[a-f0-9]{40}|[a-f0-9]{64})$/.test(value.commit) &&
        value.versions?.constructor === Object && value.contracts?.constructor === Object &&
        typeof value.integration === 'string') return value;
  } catch (error) {
    if (error.code !== 'ENOENT' && !(error instanceof SyntaxError)) throw error;
  }
  return {};
}

// #665. Host inputs have one shared digest. Retired packages have no current membership.
function affectedProducts(result, hostChanged, registry) {
  const products = ['Desktop', 'Browser', 'Android', 'iOS', 'Reading.Contracts'];
  if (hostChanged || result.removed.length) return products;
  const changed = new Set([...result.roots, ...result.downstream]);
  const full = editionModules('Desktop', registry);
  if ([...changed].some(id => !full.has(id))) return products;
  return products.filter(platform => !editionModules(platform, registry).isDisjointFrom(changed));
}

async function compare(core, plan) {
  const previous = readBaseline(baseline);
  const index = execFileSync('git', ['ls-files', '-s', '-z'], {encoding: 'utf8', maxBuffer: 16777216});
  const current = snapshot(plan, process.env.GITHUB_SHA, index);
  core.setOutput('snapshot', current);
  const result = changes(plan, current, previous);
  const affected = affectedProducts(result, current.integration !== previous.integration,
    require('../../../build/modules.json'));
  const summary = core.summary.addHeading('Changes since the last verified package composition', 3)
    .addRaw(previous.commit ? 'Compared with ' + previous.commit + '.' : 'No previous composition available. All versions are candidates.', true)
    .addRaw('The cache and tested dependency hashes determine actual reuse. This comparison never skips verification.', true);
  const rows = [];
  for (const [field, label] of [['roots', 'New packages or changed local inputs'], ['downstream', 'Changed with upstream dependencies, no known local edit'],
    ['retests', 'Changed tests with unchanged package versions'], ['removed', 'Removed'], ['contracts', 'Changed contract inputs']]) {
    const ids = result[field];
    if (ids.length) rows.push([label, String(ids.length), ids.join(', ')]);
  }
  rows.push(['Unchanged package versions', result.unchanged + '/' + plan.modules.length, ''],
    ['Product integration inputs', result.integration ? 'Changed' : 'Unchanged', '']);
  rows.push(['Potentially affected products', String(affected.length), affected.join(', ') || 'None']);
  await summary.addTable(rows).write();
}

function record(current, lock, sha, file = baseline) {
  if (!sha || current.schema !== 1 || current.commit !== sha || lock.schema !== 1 ||
      lock.modules.length !== Object.keys(current.versions).length ||
      !isDeepStrictEqual(byId(lock.modules, 'version'), current.versions) ||
      !isDeepStrictEqual(byId(lock.modules, 'fingerprint'), current.fingerprints)) throw new Error('Incomplete or stale module composition');
  mkdirSync(path.dirname(file), {recursive: true});
  writeFileSync(file, JSON.stringify(current) + '\n');
}

module.exports = {snapshot, changes, affectedProducts, compare, readBaseline, record};
