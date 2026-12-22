'use strict';

// #703. A cached inspection is evidence about one Debug source model, never about the resulting archive.
const {createHash} = require('node:crypto');
const {appendFileSync, mkdirSync, readFileSync, writeFileSync} = require('node:fs');
const {join} = require('node:path');
const {digest} = require('./module-plan.cjs');
const {analyze} = require('../.github/actions/verification-summary/sarif.cjs');

const sha256 = value => createHash('sha256').update(value).digest('hex');
const hex = value => typeof value === 'string' && /^[a-f0-9]{64}$/.test(value);
const prefix = owner => 'bookproof-symbols-v1-' + owner + '-';

// Direction is consumer -> declarations. Combining indexes adds cross-module edges without reloading projects.
function affected(before, after) {
  const map = indexes => new Map(indexes.flatMap(index => index.symbols.map(symbol => [symbol.id, symbol])));
  const previous = map(before);
  const next = map(after);
  const reverse = new Map();
  const changes = new Set();
  for (const [id, symbol] of [...previous, ...next]) {
    for (const dependency of symbol.dependencies) {
      if (!reverse.has(dependency)) reverse.set(dependency, new Set());
      reverse.get(dependency).add(id);
    }
    if (!previous.has(id) || !next.has(id) || digest(previous.get(id)) !== digest(next.get(id))) changes.add(id);
  }
  for (const id of changes) for (const consumer of reverse.get(id) ?? []) changes.add(consumer);
  return changes;
}

function keys(entry, index, tool) {
  const signatures = index.symbols.map(({id, accessibility, contract}) => [id, accessibility, contract]);
  const model = digest({source: entry.local, context: index.context, symbols: index.symbols});
  // Runtime tests and packaging keep their exact input keys.
  return {inspect: digest({model, tool}), api: digest(signatures), compile: model,
    package: entry.binary, tests: entry.fingerprint};
}

function clean(sarif) {
  return analyze(JSON.parse(sarif.replace(/^\uFEFF/, ''))).results.length === 0;
}

function trusted(bytes, matched, owner) {
  if (matched !== prefix(owner) + sha256(bytes)) throw new Error('cache integrity or scope mismatch');
  const record = JSON.parse(bytes);
  if (record.owner !== owner || record.ref !== 'refs/heads/main' || record.success !== true ||
      !/^[a-f0-9]{40}$/.test(record.commit) || !hex(record.archive) || !hex(record.keys.inspect) ||
      record.index.fallback.length || !clean(record.report)) throw new Error('unverified previous analysis');
  return record;
}

function impact(root, entry, env, tool, compile) {
  if (!['observe', 'reuse'].includes(env.BOOKPROOF_IMPACT) || env.GITHUB_REF !== 'refs/heads/main' ||
      env.GITHUB_EVENT_NAME !== 'push' || !hex(entry.local)) return null;

  const owner = entry.id;
  const directory = join(root, '.bookproof/impact');
  const cache = join(root, '.bookproof/semantic-cache');
  const path = join(cache, 'inspection.json');
  const capture = {BookProofIndexProject: join(root, entry.project), BookProofIndexDirectory: directory,
    CustomAfterMicrosoftCommonTargets: join(root, 'tools/BookProof.ModuleBuild/Analysis/CompilerInputs.targets')};
  let index, inputs, report, equivalent = false;
  let reason = 'cold cache';
  let changed;
  const run = Number(env.GITHUB_RUN_NUMBER);
  const audit = !Number.isSafeInteger(run) || run % 20 === 0;
  let previous, qodana, reusedQodana = false;
  function prepare() {
    try {
      compile();
      index = JSON.parse(readFileSync(join(directory, 'index.json'), 'utf8'));
      if (!hex(index.context) || !index.symbols.length || index.fallback.length) {
        reason = index.fallback.join(', ') || 'incomplete compiler context';
        return;
      }
      inputs = keys(entry, index, sha256(readFileSync(tool)));
      if (!env.IMPACT_MATCH) return;
      previous = trusted(readFileSync(path), env.IMPACT_MATCH, owner);
      changed = affected([previous.index], [index]).size;
      equivalent = previous.keys.inspect === inputs.inspect;
      if (!equivalent) reason = 'source, tool, declarations or reference context changed';
      else if (env.BOOKPROOF_IMPACT === 'observe') reason = 'matching cached evidence, fresh comparison required';
      else if (audit) reason = 'periodic full comparison';
      else {
        reason = 'identical source and compiler reference contracts';
        report = previous.report;
      }
    } catch (error) {
      reason = 'unavailable or invalid evidence';
      console.warn('InspectCode will run: ' + error.message);
    }
  }

  function scanQodana(image, policy, file, scan) {
    if (!inputs || !image) return scan();
    inputs.qodana = digest({model: inputs.compile, image, policy: sha256(readFileSync(policy))});
    if (!audit && env.BOOKPROOF_IMPACT === 'reuse' && previous?.keys.qodana === inputs.qodana) {
      try { reusedQodana = clean(previous.qodana); } catch { reusedQodana = false; }
    }
    if (reusedQodana) {
      writeFileSync(file, previous.qodana);
    } else scan();
    qodana = readFileSync(file, 'utf8');
  }
  function finish(output, archive, elapsed) {
    const decisions = {owner, head: env.GITHUB_SHA, base: previous?.commit, inspect: report ? 'skip' : 'run',
      qodana: reusedQodana ? 'skip' : 'run', reason, changed};
    const folder = join(root, '.bookproof/module-cache');
    mkdirSync(folder, {recursive: true});
    writeFileSync(join(folder, owner + '.impact.json'), JSON.stringify(decisions));
    const message = ['### Scoped InspectCode', '', (report ? 'Restored' : 'Executed') + ' — ' + reason + '.',
      (index?.symbols?.length ?? 0) + ' declarations. ' + (changed === undefined ? 'No comparable index.' :
        changed + ' declarations changed or depend on changes.'),
      (equivalent && !report ? 'Matching result verified again in ' + (elapsed / 1000).toFixed(2) + ' s. ' : '') +
      'Scoped Qodana: ' + (reusedQodana ? 'restored' : 'executed') + '.',
      'Mandatory cleanup, CodeQL, compilation, package verification and tests retain their exact inputs.', ''];
    if (env.GITHUB_STEP_SUMMARY) appendFileSync(env.GITHUB_STEP_SUMMARY, '\n' + message.join('\n'));
    if (!inputs || (equivalent && reusedQodana) || !hex(archive) || !env.GITHUB_OUTPUT) return;
    const result = readFileSync(output, 'utf8');
    if (!clean(result)) throw new Error('Inspection evidence contains findings');
    const record = JSON.stringify({owner, ref: env.GITHUB_REF, commit: env.GITHUB_SHA, archive,
      success: true, index, keys: inputs, report: result, qodana});
    mkdirSync(cache, {recursive: true});
    writeFileSync(path, record);
    appendFileSync(env.GITHUB_OUTPUT, 'semantic=' + prefix(owner) + sha256(record) + '\n');
  }
  return {capture, prepare, finish, scanQodana, restore(output) {
    if (!report) return false;
    writeFileSync(output, report);
    return true;
  }};
}

module.exports = {affected, impact, keys, prefix, trusted};
